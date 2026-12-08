using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static partial class DPT_MaskedFaceUtility
    {
        public sealed class FaceTransform
        {
            private sealed class TilePositions
            {
                public DPT_GroundBrushUtility.TerrainTileContext tile;
                public List<Vector3> vertices;
                public int[] indices;
                public Vector3[] origins;
            }

            private readonly List<TilePositions> positions = new();
            private readonly List<(TileSeam seam, SeamNode node, Vector3 origin)> nodes = new();
            private readonly string undoLabel;
            public Vector3 Pivot { get; private set; }
            public Vector3 Center { get; private set; }
            public List<GameObject> ChangedTiles { get; } = new();
            public bool IsValid => positions.All(p => p.tile.mesh != null && p.tile.transform != null &&
                p.tile.meshFilter != null && p.tile.meshFilter.sharedMesh == p.tile.mesh &&
                p.tile.mesh.vertexCount == p.vertices.Count);

            internal FaceTransform(List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
                Dictionary<Vector3Int, Vector3> selected, string label)
            {
                undoLabel = label;
                Dictionary<GameObject, List<Vector3>> snapshots = new();
                Dictionary<Vector3Int, Vector3Int> parents = new();
                HashSet<Vector3Int> blocked = new();
                HashSet<TileSeam> seams = new();
                List<(TileSeam seam, SeamNode node, Vector3Int key)> links = new();
                Vector3Int Root(Vector3Int key)
                {
                    if (!parents.TryGetValue(key, out var parent))
                    {
                        parents[key] = parent = key;
                    }

                    if (parent != key)
                    {
                        parents[key] = parent = Root(parent);
                    }

                    return parent;
                }
                void Join(Vector3Int a, Vector3Int b) { a = Root(a); b = Root(b); if (a != b) { parents[b] = a; } }
                var locks = DPT_EditingMaskUtility.GeometryLocks(tiles);
                for (int t = 0; t < tiles.Count; t++)
                {
                    var tile = tiles[t];
                    if (tile.gameObject == null || tile.mesh == null || tile.transform == null)
                    {
                        continue;
                    }

                    List<Vector3> verts = new(tile.mesh.vertexCount);
                    tile.mesh.GetVertices(verts);
                    snapshots[tile.gameObject] = verts;
                    bool sculptable = DPT_Vertex3DTerrainUI.IsTileSculptable(tile.gameObject);
                    for (int v = 0; v < verts.Count; v++)
                    {
                        if (!sculptable || (locks != null && locks[t].Contains(v)))
                        {
                            _ = blocked.Add(Key(tile.transform.TransformPoint(verts[v])));
                        }
                    }

                    foreach (var seam in DPT_TileSeamLedger.GetSeamsForTile(tile.gameObject))
                    {
                        _ = seams.Add(seam);
                    }
                }
                foreach (var seam in seams)
                {
                    if (seam.tileAGo == null || seam.tileBGo == null)
                    {
                        continue;
                    }

                    bool hasA = snapshots.TryGetValue(seam.tileAGo, out var a);
                    bool hasB = snapshots.TryGetValue(seam.tileBGo, out var b);
                    void Include(List<SeamNode> seamNodes)
                    {
                        if (seamNodes == null)
                        {
                            return;
                        }

                        foreach (var node in seamNodes)
                        {
                            if (node == null)
                            {
                                continue;
                            }

                            var key = Key(seam.tileAGo.transform.TransformPoint(node.localPosA));
                            Join(key, Key(seam.tileBGo.transform.TransformPoint(node.localPosB)));
                            if (!hasA || !hasB)
                            {
                                _ = blocked.Add(key);
                            }

                            if (hasA && node.vertIndicesA != null)
                            {
                                foreach (int v in node.vertIndicesA)
                                {
                                    if (v >= 0 && v < a.Count)
                                    {
                                        Join(key, Key(seam.tileAGo.transform.TransformPoint(a[v])));
                                    }
                                }
                            }

                            if (hasB && node.vertIndicesB != null)
                            {
                                foreach (int v in node.vertIndicesB)
                                {
                                    if (v >= 0 && v < b.Count)
                                    {
                                        Join(key, Key(seam.tileBGo.transform.TransformPoint(b[v])));
                                    }
                                }
                            }

                            links.Add((seam, node, key));
                        }
                    }
                    Include(seam.nodes); Include(seam.featureNodes);
                }
                HashSet<Vector3Int> blockedRoots = new(blocked.Select(Root));
                Dictionary<Vector3Int, Vector3> origins = new();
                foreach (var pair in selected)
                {
                    var root = Root(pair.Key);
                    if (!blockedRoots.Contains(root))
                    {
                        origins[root] = pair.Value;
                    }
                }
                if (origins.Count == 0)
                {
                    return;
                }

                Bounds bounds = new(origins.Values.First(), Vector3.zero);
                foreach (var p in origins.Values) { bounds.Encapsulate(p); Center += p; }
                Center /= origins.Count; Pivot = bounds.center;
                foreach (var tile in tiles)
                {
                    if (tile.gameObject == null || !snapshots.TryGetValue(tile.gameObject, out var verts) ||
                        !DPT_Vertex3DTerrainUI.IsTileSculptable(tile.gameObject))
                    {
                        continue;
                    }

                    List<int> indices = new(); List<Vector3> points = new();
                    for (int v = 0; v < verts.Count; v++)
                    {
                        if (origins.TryGetValue(Root(Key(tile.transform.TransformPoint(verts[v]))), out var p))
                        { indices.Add(v); points.Add(p); }
                    }

                    if (indices.Count > 0)
                    {
                        positions.Add(new TilePositions
                        { tile = tile, vertices = verts, indices = indices.ToArray(), origins = points.ToArray() });
                    }
                }
                foreach (var (seam, node, key) in links)
                {
                    if (origins.TryGetValue(Root(key), out var p))
                    {
                        nodes.Add((seam, node, p));
                    }
                }
            }

            public bool HasVertices => positions.Count > 0;

            public List<GameObject> Apply(Func<Vector3, Vector3> move, bool previewNormals = false)
            {
                List<GameObject> changed = new();
                if (!IsValid)
                {
                    return changed;
                }

                foreach (var data in positions)
                {
                    bool modified = false;
                    for (int i = 0; i < data.indices.Length; i++)
                    {
                        Vector3 p = move(data.origins[i]);
                        if (!float.IsFinite(p.x) || !float.IsFinite(p.y) || !float.IsFinite(p.z))
                        {
                            return changed;
                        }

                        int v = data.indices[i];
                        var local = data.tile.transform.InverseTransformPoint(p);
                        if ((data.vertices[v] - local).sqrMagnitude <= 1e-12f)
                        {
                            continue;
                        }

                        if (!modified)
                        {
                            DPT_UndoUtility.RecordTileUndo(data.tile.mesh, undoLabel, data.tile.gameObject);
                        }

                        data.vertices[v] = local; modified = true;
                    }
                    if (!modified)
                    {
                        continue;
                    }

                    data.tile.mesh.SetVertices(data.vertices);
                    data.tile.mesh.RecalculateBounds();
                    if (previewNormals)
                    {
                        data.tile.mesh.RecalculateNormals();
                        DPT_GroundBrushUtility.ClearMeshGeometryCache(data.tile.mesh);
                        data.tile.mesh.UploadMeshData(false);
                        UnityEditor.EditorUtility.SetDirty(data.tile.mesh);
                    }
                    else
                    {
                        Refresh(data.tile);
                    }

                    changed.Add(data.tile.gameObject);
                    if (!ChangedTiles.Contains(data.tile.gameObject))
                    {
                        ChangedTiles.Add(data.tile.gameObject);
                    }
                }
                foreach (var (seam, node, origin) in nodes)
                {
                    Vector3 p = move(origin);
                    node.localPosA = seam.tileAGo.transform.InverseTransformPoint(p);
                    node.localPosB = seam.tileBGo.transform.InverseTransformPoint(p);
                }
                return changed;
            }
        }

        public static FaceTransform CreateFaceTransform(List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Dictionary<GameObject, HashSet<int>> masks, string undoLabel)
        {
            Dictionary<GameObject, HashSet<int>> selection = new();
            foreach (var pair in masks)
            {
                if (DPT_Vertex3DTerrainUI.IsTileSculptable(pair.Key) && pair.Value != null)
                {
                    selection[pair.Key] = pair.Value;
                }
            }

            return new FaceTransform(tiles, SelectedPositions(tiles, ConstrainSelection(tiles, selection)), undoLabel);
        }

        public static bool TryGetSelectionPivot(List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Dictionary<GameObject, HashSet<int>> masks, out Vector3 pivot)
        {
            var selected = SelectedPositions(tiles, ConstrainSelection(tiles, masks));
            pivot = Vector3.zero;
            if (selected.Count == 0)
            {
                return false;
            }

            Bounds bounds = new(selected.Values.First(), Vector3.zero);
            foreach (var p in selected.Values)
            {
                bounds.Encapsulate(p);
            }

            pivot = bounds.center;
            return true;
        }

        public static List<GameObject> LevelFaces(List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Dictionary<GameObject, HashSet<int>> masks, Vector3 axis)
        {
            if (!float.IsFinite(axis.sqrMagnitude) || axis.sqrMagnitude < 1e-12f)
            {
                return new();
            }

            var transform = CreateFaceTransform(tiles, masks, "Level Mask Selection");
            axis.Normalize(); Vector3 center = transform.Center;
            return transform.Apply(p => p - (axis * Vector3.Dot(p - center, axis)));
        }
    }
}
