using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static partial class DPT_MaskedFaceUtility
    {
        private const float PositionPrecision = 10000f;
        private static Vector3Int Key(Vector3 p)
        {
            return new(
            Mathf.RoundToInt(p.x * PositionPrecision), Mathf.RoundToInt(p.y * PositionPrecision), Mathf.RoundToInt(p.z * PositionPrecision));
        }

        public readonly struct FaceKey : System.IEquatable<FaceKey>
        {
            private readonly Vector3Int a, b, c;
            public FaceKey(Vector3 p0, Vector3 p1, Vector3 p2)
            {
                Vector3Int x = Key(p0), y = Key(p1), z = Key(p2);
                static int Compare(Vector3Int first, Vector3Int second)
                {
                    return first.x != second.x ? first.x.CompareTo(second.x) :
                    first.y != second.y ? first.y.CompareTo(second.y) : first.z.CompareTo(second.z);
                }

                if (Compare(x, y) > 0)
                {
                    (x, y) = (y, x);
                }

                if (Compare(y, z) > 0)
                {
                    (y, z) = (z, y);
                }

                if (Compare(x, y) > 0)
                {
                    (x, y) = (y, x);
                }

                a = x; b = y; c = z;
            }
            public bool Equals(FaceKey other)
            {
                return a == other.a && b == other.b && c == other.c;
            }

            public override bool Equals(object other)
            {
                return other is FaceKey key && Equals(key);
            }

            public override int GetHashCode()
            {
                return unchecked((((a.GetHashCode() * 397) ^ b.GetHashCode()) * 397) ^ c.GetHashCode());
            }
        }

        private sealed class TileData
        {
            internal readonly DPT_GroundBrushUtility.TerrainTileContext tile;
            internal readonly Vector3[] vertices;
            internal readonly Vector3Int[] keys;
            internal readonly int[] triangles;
            internal readonly Color32[] colors;
            internal readonly List<Vector4> uv2 = new();
            internal readonly List<Vector4> uv3 = new();
            internal TileData(DPT_GroundBrushUtility.TerrainTileContext context)
            {
                tile = context; vertices = tile.mesh.vertices; triangles = tile.mesh.triangles;
                colors = tile.mesh.colors32;
                tile.mesh.GetUVs(2, uv2); tile.mesh.GetUVs(3, uv3);
                keys = vertices.Select(v => Key(context.transform.TransformPoint(v))).ToArray();
            }
            internal FaceKey Face(int t)
            {
                return new(tile.transform.TransformPoint(vertices[triangles[t]]),
                tile.transform.TransformPoint(vertices[triangles[t + 1]]), tile.transform.TransformPoint(vertices[triangles[t + 2]]));
            }
        }

        public static Dictionary<GameObject, HashSet<FaceKey>> CaptureUnselectedFaces(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles, Dictionary<GameObject, HashSet<int>> masks)
        {
            Dictionary<GameObject, HashSet<FaceKey>> result = new();
            foreach (var tile in tiles)
            {
                if (tile.gameObject == null || tile.mesh == null)
                {
                    continue;
                }

                TileData data = new(tile); HashSet<FaceKey> faces = new();
                _ = masks.TryGetValue(tile.gameObject, out var selection);
                for (int t = 0; t < data.triangles.Length; t += 3)
                {
                    if (selection == null || !selection.Contains(t / 3))
                    {
                        _ = faces.Add(data.Face(t));
                    }
                }

                result[tile.gameObject] = faces;
            }
            return result;
        }

        public static Dictionary<GameObject, HashSet<int>> GeneratedPaintFaces(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles, Dictionary<GameObject, HashSet<FaceKey>> before,
            int biome, SurfacePipelineMode mode, DPT_BiomeLibrary library)
        {
            Dictionary<GameObject, HashSet<int>> result = new();
            var preset = library != null ? library.GetBiomeByID(biome, mode) : null;
            foreach (var tile in tiles)
            {
                if (tile.gameObject == null || tile.mesh == null || !before.TryGetValue(tile.gameObject, out var unchanged))
                {
                    continue;
                }

                TileData data = new(tile); HashSet<int> selection = new();
                if (data.colors.Length != data.vertices.Length || data.uv2.Count != data.vertices.Length)
                {
                    continue;
                }

                for (int t = 0; t < data.triangles.Length; t += 3)
                {
                    if (unchanged.Contains(data.Face(t)))
                    {
                        continue;
                    }

                    bool painted = true;
                    for (int c = 0; c < 3; c++)
                    {
                        int v = data.triangles[t + c];
                        if (mode == SurfacePipelineMode.TerrainAtlas)
                        {
                            painted &= Decode(data.colors[v], data.uv2[v]).GetValueOrDefault(biome) > 0.999f;
                        }
                        else
                        {
                            Color32 expected = preset != null ? (Color32)preset.directBaseColor : default;
                            painted &= preset != null && data.colors[v].r == expected.r && data.colors[v].g == expected.g && data.colors[v].b == expected.b;
                        }
                    }
                    if (painted)
                    {
                        _ = selection.Add(t / 3);
                    }
                }
                if (selection.Count > 0)
                {
                    result[tile.gameObject] = selection;
                }
            }
            return result;
        }

        private static Dictionary<int, float> Decode(Color32 color, Vector4 uv)
        {
            Dictionary<int, float> result = new();
            void Add(int id, float w) { if (w > 0.00001f) { result[id] = result.GetValueOrDefault(id) + w; } }
            Add(color.r, Mathf.Clamp01(uv.x)); Add(color.g, Mathf.Clamp01(uv.w)); Add(color.b, Mathf.Max(0, 1 - uv.x - uv.w));
            float total = result.Values.Sum();
            if (total > 0)
            {
                foreach (int id in result.Keys.ToArray())
                {
                    result[id] /= total;
                }
            }

            return result;
        }
        public static List<GameObject> PaintFaces(List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Dictionary<GameObject, HashSet<int>> masks, int biome, bool blendEdges,
            SurfacePipelineMode mode, DPT_BiomeLibrary library)
        {
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            masks = ConstrainSelection(tiles, masks);
            biome = Mathf.Clamp(biome, 0, 255);
            List<TileData> data = tiles.Where(t => t.gameObject != null && t.mesh != null && t.gameObject.activeInHierarchy)
                .Select(t => new TileData(t)).Where(t => t.colors.Length == t.vertices.Length && t.uv2.Count == t.vertices.Length).ToList();
            HashSet<Vector3Int> selected = new();
            foreach (var d in data)
            {
                if (masks.TryGetValue(d.tile.gameObject, out var faces))
                {
                    foreach (int f in faces)
                    {
                        if (f >= 0 && f < d.triangles.Length / 3)
                        {
                            for (int c = 0; c < 3; c++)
                            {
                                _ = selected.Add(d.keys[d.triangles[(f * 3) + c]]);
                            }
                        }
                    }
                }
            }

            Dictionary<Vector3Int, Dictionary<int, float>> exterior = new();
            Dictionary<Vector3Int, (Color sum, int count)> exteriorColor = new();
            if (blendEdges)
            {
                foreach (var d in data)
                {
                    _ = masks.TryGetValue(d.tile.gameObject, out var faces);
                    for (int t = 0; t < d.triangles.Length; t += 3)
                    {
                        if (faces != null && faces.Contains(t / 3))
                        {
                            continue;
                        }

                        for (int c = 0; c < 3; c++)
                        {
                            int v = d.triangles[t + c]; var key = d.keys[v];
                            if (!selected.Contains(key))
                            {
                                continue;
                            }

                            if (!exterior.TryGetValue(key, out var weights))
                            {
                                exterior[key] = weights = new();
                            }

                            foreach (var w in Decode(d.colors[v], d.uv2[v]))
                            {
                                weights[w.Key] = weights.GetValueOrDefault(w.Key) + w.Value;
                            }

                            var (sum, count) = exteriorColor.GetValueOrDefault(key);
                            exteriorColor[key] = (sum + (Color)d.colors[v], count + 1);
                        }
                    }
                }
            }

            Dictionary<Vector3Int, Dictionary<int, float>> target = new();
            foreach (var key in selected)
            {
                Dictionary<int, float> weights = new();
                if (exterior.TryGetValue(key, out var old))
                {
                    float total = old.Values.Sum();
                    foreach (var w in old)
                    {
                        weights[w.Key] = w.Value / total * 0.5f;
                    }

                    weights[biome] = weights.GetValueOrDefault(biome) + 0.5f;
                }
                else
                {
                    weights[biome] = 1;
                }

                target[key] = weights;
            }
            List<GameObject> changed = new();
            var preset = library != null ? library.GetBiomeByID(biome, mode) : null;
            foreach (var original in data)
            {
                _ = masks.TryGetValue(original.tile.gameObject, out var faces);
                HashSet<int> affected = new();
                for (int t = 0; t < original.triangles.Length; t += 3)
                {
                    bool inside = faces != null && faces.Contains(t / 3);
                    if (inside || (blendEdges && Enumerable.Range(0, 3).Any(c => exterior.ContainsKey(original.keys[original.triangles[t + c]]))))
                    {
                        _ = affected.Add(t / 3);
                    }
                }
                if (affected.Count == 0 || (mode == SurfacePipelineMode.DirectVertexColor && preset == null))
                {
                    continue;
                }

                DPT_UndoUtility.RecordTileUndo(original.tile.mesh, "Paint Mask Selection", original.tile.gameObject);
                _ = DPT_SurfaceVertexSharing.PrepareFaces(original.tile.mesh, original.tile.transform, affected);
                TileData d = new(original.tile);
                foreach (int f in affected)
                {
                    bool inside = faces != null && faces.Contains(f);
                    Dictionary<int, float>[] maps = new Dictionary<int, float>[3];
                    for (int c = 0; c < 3; c++)
                    {
                        int v = d.triangles[(f * 3) + c]; var key = d.keys[v];
                        maps[c] = (inside || (blendEdges && exterior.ContainsKey(key))) && target.TryGetValue(key, out var weights)
                            ? weights : Decode(d.colors[v], d.uv2[v]);
                    }
                    List<int> palette = maps.SelectMany(m => m).GroupBy(w => w.Key).OrderByDescending(g => g.Sum(w => w.Value))
                        .ThenBy(g => g.Key).Take(3).Select(g => g.Key).OrderBy(id => id).ToList();
                    while (palette.Count < 3)
                    {
                        palette.Add(palette[0]);
                    }

                    for (int c = 0; c < 3; c++)
                    {
                        int v = d.triangles[(f * 3) + c]; var key = d.keys[v]; var uv = d.uv2[v];
                        bool painted = inside || (blendEdges && exterior.ContainsKey(key));
                        if (mode == SurfacePipelineMode.DirectVertexColor)
                        {
                            if (!painted)
                            {
                                continue;
                            }

                            Color color = preset.directBaseColor;
                            if (blendEdges && exteriorColor.TryGetValue(key, out var old))
                            {
                                color = Color.Lerp(old.sum / old.count, color, 0.5f);
                            }

                            Color32 next = color; next.a = d.colors[v].a; d.colors[v] = next;
                            d.uv2[v] = new Vector4(preset.ambientOcclusion, preset.featureID, 0, 0);
                            while (d.uv3.Count < d.vertices.Length)
                            {
                                d.uv3.Add(Vector4.zero);
                            }

                            d.uv3[v] = new Vector4(preset.metallic, Mathf.Floor(preset.tilingScale * 10f) + Mathf.Clamp(preset.roughness, 0, 0.999f), 0, 0);
                            continue;
                        }
                        var map = maps[c];
                        float w0 = map.GetValueOrDefault(palette[0]);
                        float w1 = palette[1] != palette[0] ? map.GetValueOrDefault(palette[1]) : 0;
                        float w2 = palette[2] != palette[0] && palette[2] != palette[1] ? map.GetValueOrDefault(palette[2]) : 0;
                        float sum = w0 + w1 + w2;
                        d.colors[v] = new Color32((byte)palette[0], (byte)palette[1], (byte)palette[2], d.colors[v].a);
                        d.uv2[v] = new Vector4(sum > 0 ? w0 / sum : 1, uv.y, painted ? 0 : uv.z, sum > 0 ? w1 / sum : 0);
                    }
                }
                // UNT0042: This writes the completed color buffer.
#pragma warning disable UNT0042
                d.tile.mesh.colors32 = d.colors; d.tile.mesh.SetUVs(2, d.uv2);
#pragma warning restore UNT0042
                if (mode == SurfacePipelineMode.DirectVertexColor)
                {
                    d.tile.mesh.SetUVs(3, d.uv3);
                }

                _ = DPT_SurfaceVertexSharing.CompactMesh(d.tile.mesh, d.tile.transform);
                Refresh(d.tile); changed.Add(d.tile.gameObject);
            }
            return changed;
        }

        private static void Refresh(DPT_GroundBrushUtility.TerrainTileContext tile)
        {
            DPT_GroundBrushUtility.ClearMeshGeometryCache(tile.mesh);
            DPT_SurfaceSculptUtility.ClearBoundaryCategoryCache(tile.mesh);
            if (tile.collider != null) { tile.collider.sharedMesh = null; tile.collider.sharedMesh = tile.mesh; }
            tile.mesh.UploadMeshData(false); EditorUtility.SetDirty(tile.mesh);
        }

        private static Dictionary<GameObject, HashSet<int>> ConstrainSelection(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles, Dictionary<GameObject, HashSet<int>> masks)
        {
            if (!DPT_EditingMaskUtility.Active) return masks;
            var result = new Dictionary<GameObject, HashSet<int>>();
            foreach (var tile in tiles)
                if (tile.gameObject != null && tile.mesh != null && masks.TryGetValue(tile.gameObject, out var faces))
                    result[tile.gameObject] = DPT_EditingMaskUtility.ConstrainFaces(tile.mesh, faces);
            return result;
        }

        public static List<GameObject> ScaleFaces(List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Dictionary<GameObject, HashSet<int>> masks, Vector3 scale)
        {
            masks = ConstrainSelection(tiles, masks);
            if (!float.IsFinite(scale.x) || !float.IsFinite(scale.y) || !float.IsFinite(scale.z) ||
                scale.x <= 0 || scale.y <= 0 || scale.z <= 0 || scale == Vector3.one)
            {
                return new();
            }

            var selected = SelectedPositions(tiles, masks);
            if (selected.Count == 0)
            {
                return new();
            }

            Bounds bounds = new(selected.Values.First(), Vector3.zero);
            foreach (Vector3 p in selected.Values)
            {
                bounds.Encapsulate(p);
            }

            Vector3 pivot = bounds.center;
            return MoveSelectedPositions(tiles, selected, p => pivot + Vector3.Scale(p - pivot, scale), "Scale Mask Selection");
        }

        public static List<GameObject> FlattenFaces(List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Dictionary<GameObject, HashSet<int>> masks)
        {
            masks = ConstrainSelection(tiles, masks);
            Vector3 normal = Vector3.zero, center = Vector3.zero;
            float totalArea = 0;
            foreach (var tile in tiles)
            {
                if (tile.gameObject == null || tile.mesh == null || !masks.TryGetValue(tile.gameObject, out var faces))
                {
                    continue;
                }

                // UNT0042: Read each tile once before iterating its selected faces.
#pragma warning disable UNT0042
                var verts = tile.mesh.vertices; var tris = tile.mesh.triangles;
#pragma warning restore UNT0042
                foreach (int f in faces)
                {
                    if (f < 0 || f >= tris.Length / 3)
                    {
                        continue;
                    }

                    Vector3 a = tile.transform.TransformPoint(verts[tris[f * 3]]);
                    Vector3 b = tile.transform.TransformPoint(verts[tris[(f * 3) + 1]]);
                    Vector3 c = tile.transform.TransformPoint(verts[tris[(f * 3) + 2]]);
                    Vector3 cross = Vector3.Cross(b - a, c - a);
                    float area = cross.magnitude;
                    normal += cross; center += (a + b + c) * (area / 3f); totalArea += area;
                }
            }
            if (totalArea <= 1e-12f)
            {
                return new();
            }

            if (normal.magnitude <= totalArea * 1e-5f)
            {
                Debug.LogWarning("The selected faces do not define a consistent flattening plane. Select a smaller surface patch.");
                return new();
            }
            center /= totalArea; normal.Normalize();
            return MoveSelectedPositions(tiles, SelectedPositions(tiles, masks),
                p => p - (normal * Vector3.Dot(p - center, normal)), "Flatten Mask to Surface");
        }

        private static Dictionary<Vector3Int, Vector3> SelectedPositions(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles, Dictionary<GameObject, HashSet<int>> masks)
        {
            Dictionary<Vector3Int, Vector3> selected = new();
            foreach (var tile in tiles)
            {
                if (tile.gameObject == null || tile.mesh == null || !masks.TryGetValue(tile.gameObject, out var faces))
                {
                    continue;
                }

                // UNT0042: Read each tile once before iterating its selected faces.
#pragma warning disable UNT0042
                var verts = tile.mesh.vertices; var tris = tile.mesh.triangles;
#pragma warning restore UNT0042
                foreach (int f in faces)
                {
                    if (f >= 0 && f < tris.Length / 3)
                    {
                        for (int c = 0; c < 3; c++) { Vector3 p = tile.transform.TransformPoint(verts[tris[(f * 3) + c]]); selected[Key(p)] = p; }
                    }
                }
            }
            return selected;
        }

        private static List<GameObject> MoveSelectedPositions(List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Dictionary<Vector3Int, Vector3> selected, System.Func<Vector3, Vector3> move, string undoLabel)
        {
            return new FaceTransform(tiles, selected, undoLabel).Apply(move);
        }

        public static void UpdateMaskWorklight(SceneView sceneView, bool hasHit, Vector3 position, Vector3 normal)
        {
            if (!hasHit && sceneView != null && sceneView.camera != null)
            { position = sceneView.camera.transform.position + (sceneView.camera.transform.forward * 3); normal = -sceneView.camera.transform.forward; }
            DPT_GroundBrushUtility.UpdateWorklight(position, normal, DPT_Vertex3DTerrainUI.IsWorklightActive);
        }
    }
}
