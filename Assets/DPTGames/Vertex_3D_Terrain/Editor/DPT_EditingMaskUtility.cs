using System.Collections.Generic;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static partial class DPT_EditingMaskUtility
    {
        public static bool Active
        {
            get
            {
                DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;

                if (ui == null || ui.faceMaskTool == null)
                    return false;

                return ui.faceMaskTool.EditingMaskEnabled;
            }
        }
        public static HashSet<int> Faces(Mesh mesh)
        {
            if (!Active) return null;
            foreach (var entry in DPT_Vertex3DTerrainUI.Instance.faceMaskTool.editingFacesByTile)
                if (entry.Key != null && entry.Key.TryGetComponent(out MeshFilter filter) && DPT_SurfaceGradientUtility.OriginalGradientMesh(filter.sharedMesh) == DPT_SurfaceGradientUtility.OriginalGradientMesh(mesh))
                    return entry.Value;
            return new HashSet<int>();
        }

        public static HashSet<int> ConstrainFaces(Mesh mesh, HashSet<int> selection)
        {
            var editable = Faces(mesh);
            if (editable == null) return selection;
            var result = new HashSet<int>(selection);
            result.IntersectWith(editable);
            return result;
        }
        public static void PreparePaint(Mesh mesh, Transform transform)
        {
            var faces = Faces(mesh);
            if (faces != null && faces.Count > 0)
                DPT_SurfaceVertexSharing.PrepareFaces(mesh, transform, faces);
        }

        public static bool[] PaintVertices(Mesh mesh)
        {
            var faces = Faces(mesh);
            if (faces == null) return null;
            var allowed = new bool[mesh.vertexCount];
            var protectedVertices = new bool[mesh.vertexCount];
            int[] triangles = DPT_GroundBrushUtility.GetCachedTriangles(mesh);
            for (int t = 0; t < triangles.Length; t += 3)
                for (int c = 0; c < 3; c++)
                    if (faces.Contains(t / 3)) allowed[triangles[t + c]] = true;
                    else protectedVertices[triangles[t + c]] = true;
            for (int i = 0; i < allowed.Length; i++) allowed[i] &= !protectedVertices[i];
            return allowed;
        }

        public static List<int> PaintCandidates(Mesh mesh, List<int> candidates)
        {
            bool[] allowed = PaintVertices(mesh);
            if (allowed == null) return candidates;
            var result = new List<int>();
            if (candidates != null)
            {
                foreach (int i in candidates) if (i >= 0 && i < allowed.Length && allowed[i]) result.Add(i);
            }
            else for (int i = 0; i < allowed.Length; i++) if (allowed[i]) result.Add(i);
            return result;
        }

        private static Vector3Int Key(Vector3 p) => new(Mathf.RoundToInt(p.x * 1000f),
            Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));

        public static HashSet<int>[] GeometryLocks(List<DPT_GroundBrushUtility.TerrainTileContext> tiles)
        {
            if (!Active) return null;
            var all = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            foreach (var tile in tiles)
                if (!all.Exists(t => t.gameObject == tile.gameObject)) all.Add(tile);
            var selectedPositions = new HashSet<Vector3Int>();
            var protectedPositions = new HashSet<Vector3Int>();
            var vertices = new Dictionary<Mesh, List<Vector3>>();
            foreach (var tile in all)
            {
                if (tile.mesh == null || tile.transform == null) continue;
                if (!vertices.TryGetValue(tile.mesh, out var v))
                {
                    v = new List<Vector3>(tile.mesh.vertexCount);
                    tile.mesh.GetVertices(v);
                    vertices.Add(tile.mesh, v);
                }
                var faces = Faces(tile.mesh); int[] tr = DPT_GroundBrushUtility.GetCachedTriangles(tile.mesh);
                foreach (int f in faces)
                    if (f >= 0 && f < tr.Length / 3)
                        for (int c = 0; c < 3; c++) selectedPositions.Add(Key(tile.transform.TransformPoint(v[tr[f * 3 + c]])));
            }
            foreach (var tile in all)
            {
                if (tile.mesh == null || tile.transform == null || !vertices.TryGetValue(tile.mesh, out var v)) continue;
                var faces = Faces(tile.mesh); int[] tr = DPT_GroundBrushUtility.GetCachedTriangles(tile.mesh);
                for (int t = 0; t < tr.Length; t += 3)
                    if (!faces.Contains(t / 3))
                        for (int c = 0; c < 3; c++)
                        {
                            var key = Key(tile.transform.TransformPoint(v[tr[t + c]]));
                            if (selectedPositions.Contains(key)) protectedPositions.Add(key);
                        }
            }
            var result = new HashSet<int>[tiles.Count];
            for (int t = 0; t < tiles.Count; t++)
            {
                result[t] = new HashSet<int>();
                var tile = tiles[t];
                if (tile.mesh == null) continue;
                if (tile.transform == null || !vertices.TryGetValue(tile.mesh, out var v))
                {
                    for (int i = 0; i < tile.mesh.vertexCount; i++) result[t].Add(i);
                    continue;
                }
                for (int i = 0; i < v.Count; i++)
                {
                    var key = Key(tile.transform.TransformPoint(v[i]));
                    if (!selectedPositions.Contains(key) || protectedPositions.Contains(key)) result[t].Add(i);
                }
            }
            return result;
        }

        public static void ProtectEdges(Mesh mesh, int[] triangles, int[] representatives, HashSet<long> forbidden)
        {
            var faces = Faces(mesh);
            if (faces == null) return;
            var locked = new bool[mesh.vertexCount];
            var contexts = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            var owner = contexts.Find(t => t.mesh == mesh);
            if (owner.mesh != null)
                foreach (int i in GeometryLocks(new List<DPT_GroundBrushUtility.TerrainTileContext> { owner })[0]) locked[representatives[i]] = true;
            for (int t = 0; t < triangles.Length; t += 3)
                if (!faces.Contains(t / 3))
                    for (int c = 0; c < 3; c++) locked[representatives[triangles[t + c]]] = true;
            for (int t = 0; t < triangles.Length; t += 3)
                for (int c = 0; c < 3; c++)
                {
                    int a = representatives[triangles[t + c]], b = representatives[triangles[t + (c + 1) % 3]];
                    if (locked[a] || locked[b]) forbidden.Add(((long)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b));
                }
        }

        public static void Remap(Mesh mesh, int[] parents)
        {
            DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;

            if (ui == null || ui.faceMaskTool == null)
                return;

            ui.faceMaskTool.RemapEditingFaces(mesh, parents);
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static int paintScopeDepth;
        internal static void ResetTransientState() => paintScopeDepth = 0;
        public sealed class PaintProtection : System.IDisposable
        {
            private sealed class Snapshot
            {
                internal DPT_GroundBrushUtility.TerrainTileContext tile;
                internal DPT_SurfaceVertexSharing.Buffers data;
                internal readonly Dictionary<DPT_MaskedFaceUtility.FaceKey, int[]> faces = new();
            }
            private readonly List<Snapshot> snapshots;
            private readonly bool entered;
            private bool disposed;
            internal PaintProtection(Mesh extra = null, Transform transform = null)
            {
                if (!Active) return;
                entered = true;
                if (paintScopeDepth++ > 0) return;
                snapshots = new();
                var tiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                if (extra != null && transform != null && !tiles.Exists(t => t.mesh == extra))
                    tiles.Add(new DPT_GroundBrushUtility.TerrainTileContext { mesh = extra, transform = transform, gameObject = transform.gameObject });
                foreach (var tile in tiles)
                {
                    if (tile.mesh == null || !DPT_SurfaceVertexSharing.Supports(tile.mesh)) continue;
                    var faces = Faces(tile.mesh);
                    if (faces.Count == DPT_GroundBrushUtility.GetCachedTriangles(tile.mesh).Length / 3) continue;
                    var snapshot = new Snapshot { tile = tile, data = new(tile.mesh) };
                    int face = 0;
                    foreach (var tr in snapshot.data.triangles)
                        for (int t = 0; t < tr.Count; t += 3, face++)
                            if (!faces.Contains(face))
                                snapshot.faces[new(snapshot.data.vertices[tr[t]], snapshot.data.vertices[tr[t + 1]], snapshot.data.vertices[tr[t + 2]])] = new[] { tr[t], tr[t + 1], tr[t + 2] };
                    if (snapshot.faces.Count > 0) snapshots.Add(snapshot);
                }
            }
            public void Dispose()
            {
                if (disposed || !entered) return;
                disposed = true; paintScopeDepth--;
                if (snapshots == null) return;
                foreach (var snapshot in snapshots)
                {
                    Mesh mesh = snapshot.tile.mesh;
                    if (mesh == null) continue;
                    var current = new DPT_SurfaceVertexSharing.Buffers(mesh);
                    var restore = new HashSet<int>(); int face = 0;
                    foreach (var tr in current.triangles)
                        for (int t = 0; t < tr.Count; t += 3, face++)
                            if (snapshot.faces.TryGetValue(new(current.vertices[tr[t]], current.vertices[tr[t + 1]], current.vertices[tr[t + 2]]), out var original))
                                for (int c = 0; c < 3; c++)
                                {
                                    int dest = tr[t + c];
                                    foreach (int source in original)
                                        if (Key(snapshot.data.vertices[source]) == Key(current.vertices[dest]) && PaintChanged(snapshot.data, source, current, dest))
                                        { restore.Add(face); break; }
                                }
                    if (restore.Count == 0) continue;
                    DPT_SurfaceVertexSharing.PrepareFaces(mesh, snapshot.tile.transform, restore);
                    current = new(mesh);
                    foreach (var tr in current.triangles)
                        for (int t = 0; t < tr.Count; t += 3)
                            if (snapshot.faces.TryGetValue(new(current.vertices[tr[t]], current.vertices[tr[t + 1]], current.vertices[tr[t + 2]]), out var original))
                                for (int c = 0; c < 3; c++)
                                {
                                    int dest = tr[t + c], source = -1;
                                    foreach (int candidate in original)
                                        if (Key(snapshot.data.vertices[candidate]) == Key(current.vertices[dest])) { source = candidate; break; }
                                    if (source < 0) continue;
                                    if (snapshot.data.hasColors && current.hasColors)
                                    {
                                        if (snapshot.data.colorsAreFloat && current.colorsAreFloat) current.floatColors[dest] = snapshot.data.floatColors[source];
                                        else if (!snapshot.data.colorsAreFloat && !current.colorsAreFloat) current.colors[dest] = snapshot.data.colors[source];
                                    }
                                    for (int channel = 1; channel < 8; channel++)
                                        if (snapshot.data.uvDimensions[channel] > 0 && current.uvDimensions[channel] == snapshot.data.uvDimensions[channel])
                                            current.uv[channel][dest] = snapshot.data.uv[channel][source];
                                }
                    current.Compact(); current.Commit(mesh);
                    DPT_SurfaceVertexSharing.LayoutChanged(mesh, snapshot.tile.transform);
                }
            }
            private static bool PaintChanged(DPT_SurfaceVertexSharing.Buffers before, int source, DPT_SurfaceVertexSharing.Buffers after, int dest)
            {
                if (before.hasColors && after.hasColors)
                {
                    if (before.colorsAreFloat && after.colorsAreFloat && !before.floatColors[source].Equals(after.floatColors[dest])) return true;
                    if (!before.colorsAreFloat && !after.colorsAreFloat && !before.colors[source].Equals(after.colors[dest])) return true;
                }
                for (int channel = 1; channel < 8; channel++)
                    if (before.uvDimensions[channel] > 0 && before.uvDimensions[channel] == after.uvDimensions[channel] &&
                        !before.uv[channel][source].Equals(after.uv[channel][dest])) return true;
                return false;
            }
        }
        public static PaintProtection ProtectPaint(Mesh extra = null, Transform transform = null) => new(extra, transform);
    }
}
