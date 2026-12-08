using System.Collections.Generic;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static class DPT_ArchTileUtility
    {
        private static IEnumerable<SeamNode> GetAllNodes(TileSeam seam)
        {
            if (seam.nodes != null) foreach (SeamNode node in seam.nodes) if (node != null) yield return node;
            if (seam.featureNodes != null) foreach (SeamNode node in seam.featureNodes) if (node != null) yield return node;
        }

        public static bool Generate(Dictionary<GameObject, HashSet<int>> masks,
            List<GameObject> changedTiles, ArchExtrudeSettings settings, GroundBrushSettings brush)
        {
            List<GameObject> tiles = new();
            foreach (GameObject tile in changedTiles)
            {
                if (tile != null && tile.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null &&
                    masks.TryGetValue(tile, out HashSet<int> selection) && selection.Count > 0)
                {
                    tiles.Add(tile);
                }
            }

            if (tiles.Count == 0)
            {
                return false;
            }

            int selectedCount = tiles.Count;
            for (int depth = 0; depth < 2; depth++)
            {
                int count = tiles.Count;
                for (int i = 0; i < count; i++)
                {
                    foreach (TileSeam seam in DPT_TileSeamLedger.GetSeamsForTile(tiles[i]))
                    {
                        GameObject other = seam.tileAGo == tiles[i] ? seam.tileBGo : seam.tileAGo;
                        if (other != null && !tiles.Contains(other) && other.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
                        {
                            tiles.Add(other);
                        }
                    }
                }
            }
            List<Vector3> vertices = new(); List<Color32> colors = new(); List<Vector2> uv0 = new();
            List<Vector4> uv2 = new(), uv3 = new(); List<int> triangles = new(); HashSet<int> selectionAll = new();
            Dictionary<GameObject, int> offsets = new();
            DPT_ArchFootprintTopology.Context context = new();
            bool hasUV3 = false;
            for (int owner = 0; owner < tiles.Count; owner++)
            {
                GameObject tile = tiles[owner]; Mesh source = tile.GetComponent<MeshFilter>().sharedMesh;
                int offset = vertices.Count; offsets[tile] = offset;
#pragma warning disable UNT0042
                Vector3[] sourceVertices = source.vertices; Color32[] sourceColors = source.colors32; Vector2[] sourceUV = source.uv;
#pragma warning restore UNT0042
                List<Vector4> sourceUV2 = new(), sourceUV3 = new(); source.GetUVs(2, sourceUV2); source.GetUVs(3, sourceUV3);
                hasUV3 |= sourceUV3.Count > 0;
                for (int v = 0; v < sourceVertices.Length; v++)
                {
                    vertices.Add(tile.transform.TransformPoint(sourceVertices[v]));
                    colors.Add(v < sourceColors.Length ? sourceColors[v] : new Color32(255, 255, 255, 255));
                    uv0.Add(v < sourceUV.Length ? sourceUV[v] : Vector2.zero);
                    uv2.Add(v < sourceUV2.Count ? sourceUV2[v] : new Vector4(1f, -99f, 0f, 0f));
                    uv3.Add(v < sourceUV3.Count ? sourceUV3[v] : Vector4.zero);
                }
                int[] sourceTriangles = source.triangles;
                for (int i = 0; i < sourceTriangles.Length; i += 3)
                {
                    if (owner < selectedCount && masks[tile].Contains(i / 3))
                    {
                        _ = selectionAll.Add(triangles.Count / 3);
                    }

                    triangles.Add(offset + sourceTriangles[i]); triangles.Add(offset + sourceTriangles[i + 1]); triangles.Add(offset + sourceTriangles[i + 2]);
                    context.triangleOwners.Add(owner);
                }
            }
            HashSet<TileSeam> seams = new();
            foreach (GameObject tile in tiles)
            {
                foreach (TileSeam seam in DPT_TileSeamLedger.GetSeamsForTile(tile))
                {
                    _ = seams.Add(seam);
                }
            }

            foreach (TileSeam seam in seams)
            {
                if (seam.tileAGo == null || seam.tileBGo == null || !offsets.TryGetValue(seam.tileAGo, out int offsetA) || !offsets.TryGetValue(seam.tileBGo, out int offsetB))
                {
                    continue;
                }

                foreach (SeamNode node in GetAllNodes(seam))
                {
                    if (node.vertIndicesA == null || node.vertIndicesA.Count == 0 || node.vertIndicesB == null)
                    {
                        continue;
                    }

                    Vector3 canonical = seam.tileAGo.transform.TransformPoint(node.localPosA);
                    int countA = seam.tileAGo.GetComponent<MeshFilter>().sharedMesh.vertexCount;
                    int countB = seam.tileBGo.GetComponent<MeshFilter>().sharedMesh.vertexCount;
                    foreach (int v in node.vertIndicesA)
                    {
                        if (v >= 0 && v < countA)
                        {
                            vertices[offsetA + v] = canonical;
                        }
                    }

                    foreach (int v in node.vertIndicesB)
                    {
                        if (v >= 0 && v < countB)
                        {
                            vertices[offsetB + v] = canonical;
                        }
                    }
                }
            }
            Mesh working = new() { name = "Arch working surface", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            try
            {
                working.SetVertices(vertices); working.SetColors(colors); working.SetUVs(0, uv0); working.SetUVs(2, uv2);
                if (hasUV3)
                {
                    working.SetUVs(3, uv3);
                }

                working.SetTriangles(triangles, 0);
                HashSet<int> arch = DPT_SurfaceSculptUtility.ExtrudeArch(null, working, selectionAll, settings, brush, context);
                if (arch.Count == 0)
                {
                    return false;
                }

                vertices = new(working.vertices); colors = new(working.colors32); uv0 = new(working.uv);
                working.GetUVs(2, uv2); working.GetUVs(3, uv3); triangles = new(working.triangles);
                List<int>[] byOwner = new List<int>[tiles.Count];
                for (int i = 0; i < tiles.Count; i++)
                {
                    byOwner[i] = new();
                }

                for (int i = 0; i < triangles.Count / 3; i++)
                {
                    byOwner[context.triangleOwners[i]].Add(i);
                }
                HashSet<Vector3Int> featureKeys = new();
                foreach (int face in arch)
                    for (int corner = 0; corner < 3; corner++)
                        featureKeys.Add(DPT_ArchFootprintTopology.PositionKey(vertices[triangles[face * 3 + corner]]));
                Dictionary<Vector3Int, HashSet<int>> ownersAtPosition = new();
                Dictionary<Vector3Int, Vector3> connectionPositions = new();
                for (int face = 0; face < triangles.Count / 3; face++)
                    for (int corner = 0; corner < 3; corner++)
                    {
                        Vector3 p = vertices[triangles[face * 3 + corner]];
                        Vector3Int key = DPT_ArchFootprintTopology.PositionKey(p);
                        if (!featureKeys.Contains(key)) continue;
                        if (!ownersAtPosition.TryGetValue(key, out HashSet<int> owners))
                            ownersAtPosition[key] = owners = new();
                        owners.Add(context.triangleOwners[face]);
                        connectionPositions[key] = p;
                    }
                Dictionary<(int, int), List<Vector3>> connections = new();
                foreach (KeyValuePair<Vector3Int, HashSet<int>> entry in ownersAtPosition)
                    foreach (int a in entry.Value)
                        foreach (int b in entry.Value)
                        {
                            if (a >= b) continue;
                            if (!connections.TryGetValue((a, b), out List<Vector3> positions))
                                connections[(a, b)] = positions = new();
                            positions.Add(connectionPositions[entry.Key]);
                        }

                HashSet<string> ledgerFolders = new();
                foreach (GameObject tile in tiles)
                {
                    string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(tile);
                    if (!string.IsNullOrEmpty(folder) && ledgerFolders.Add(folder))
                        DPT_TileSeamLedger.RecordLedgerUndo(folder, "Generate Arch");
                }


                foreach (GameObject tile in tiles)
                {
                    DPT_UndoUtility.RecordTileUndo(tile.GetComponent<MeshFilter>().sharedMesh, "Generate Arch", tile);
                }

                foreach (TileSeam seam in seams)
                {
                    if (seam.tileAGo == null || seam.tileBGo == null)
                    {
                        continue;
                    }

                    foreach (SeamNode node in GetAllNodes(seam))
                    {
                        Vector3 a = seam.tileAGo.transform.TransformPoint(node.localPosA), b = seam.tileBGo.transform.TransformPoint(node.localPosB);
                        if (context.movedVertices.TryGetValue(DPT_ArchFootprintTopology.PositionKey(a), out Vector3 moved) ||
                            context.movedVertices.TryGetValue(DPT_ArchFootprintTopology.PositionKey(b), out moved))
                        {
                            node.localPosA = seam.tileAGo.transform.InverseTransformPoint(moved);
                            node.localPosB = seam.tileBGo.transform.InverseTransformPoint(moved);
                        }
                    }
                }
                masks.Clear(); changedTiles.Clear();
                for (int owner = 0; owner < tiles.Count; owner++)
                {
                    GameObject tile = tiles[owner]; Mesh target = tile.GetComponent<MeshFilter>().sharedMesh;
                    List<Vector3> targetVertices = new(); List<Color32> targetColors = new(); List<Vector2> targetUV = new();
                    List<Vector4> targetUV2 = new(), targetUV3 = new(); List<int> targetTriangles = new(); HashSet<int> targetMask = new();
                    foreach (int face in byOwner[owner])
                    {
                        if (arch.Contains(face))
                        {
                            _ = targetMask.Add(targetTriangles.Count / 3);
                        }

                        for (int corner = 0; corner < 3; corner++)
                        {
                            int v = triangles[(face * 3) + corner]; targetTriangles.Add(targetVertices.Count);
                            targetVertices.Add(tile.transform.InverseTransformPoint(vertices[v])); targetColors.Add(colors[v]); targetUV.Add(uv0[v]); targetUV2.Add(uv2[v]);
                            if (hasUV3)
                            {
                                targetUV3.Add(uv3[v]);
                            }
                        }
                    }
                    int[] oldTriangles = target.triangles;
                    // UNT0042: Snapshot this target before comparison and rebuilding.
#pragma warning disable UNT0042
                    Vector3[] oldVertices = target.vertices;
#pragma warning restore UNT0042
                    // UNT0042: Cache this target's colors once before the comparison loop.
#pragma warning disable UNT0042
                    Color32[] oldColors = target.colors32;
#pragma warning restore UNT0042
                    bool unchanged = targetMask.Count == 0 && oldTriangles.Length == targetTriangles.Count;
                    for (int i = 0; unchanged && i < oldTriangles.Length; i++)
                    {
                        int old = oldTriangles[i];
                        unchanged = (oldVertices[old] - targetVertices[i]).sqrMagnitude < 1e-10f &&
                            (oldColors.Length == 0 || oldColors[old].Equals(targetColors[i]));
                    }
                    if (unchanged)
                    {
                        continue;
                    }

                    target.Clear(); target.indexFormat = targetVertices.Count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                    target.SetVertices(targetVertices); target.SetColors(targetColors); target.SetUVs(0, targetUV); target.SetUVs(2, targetUV2);
                    if (hasUV3)
                    {
                        target.SetUVs(3, targetUV3);
                    }

                    target.SetTriangles(targetTriangles, 0);
                    changedTiles.Add(tile); if (targetMask.Count > 0)
                    {
                        masks[tile] = targetMask;
                    }
                }
                foreach (KeyValuePair<(int, int), List<Vector3>> connection in connections)
                    DPT_TileSeamLedger.RegisterFeatureConnection(
                        tiles[connection.Key.Item1], tiles[connection.Key.Item2], connection.Value);

                foreach (GameObject tile in changedTiles)
                {
                    Mesh mesh = tile.GetComponent<MeshFilter>().sharedMesh;
                    DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(tile, mesh);
                    DPT_SurfaceSculptUtility.FinalizeMeshTopology(mesh, tile.transform, brush == null || brush.isSmoothShaded);
                }
                foreach (string folder in ledgerFolders)
                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                return true;
            }
            finally { Object.DestroyImmediate(working); }
        }
    }
}
