using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DPT.Vertex3DTerrain.Editor
{
    internal static class DPT_BrushMeshCache
    {
        internal sealed class Data
        {
            internal readonly Mesh mesh;
            internal readonly List<Vector3> vertices = new();
            internal readonly List<int> triangles = new();
            internal readonly List<Vector3> normals = new();
            internal readonly List<Vector4> tangents = new();
            internal readonly List<Vector2> uv = new();
            internal readonly int[] starts, incident;
            internal readonly HashSet<int> dirty = new();
            internal readonly HashSet<int> recentPositions = new();
            internal int[] charts;
            internal Matrix4x4 chartTransform;
            internal long lastUse;
            internal int surfaceVertex = -1;
            internal Vector3 surfaceCenter;
            private readonly Vector3 origin;
            private readonly float cellSize;
            private readonly int nx, ny, nz;
            private readonly int[] heads, next, previous, cells;

            internal Data(Mesh mesh)
            {
                this.mesh = mesh;
                mesh.GetVertices(vertices); mesh.GetTriangles(triangles, 0);
                mesh.GetNormals(normals); mesh.GetTangents(tangents);
                starts = new int[vertices.Count + 1];
                foreach (int v in triangles) starts[v + 1]++;
                for (int v = 1; v < starts.Length; v++) starts[v] += starts[v - 1];
                int[] cursor = (int[])starts.Clone();
                incident = new int[triangles.Count];
                for (int t = 0; t < triangles.Count; t += 3)
                    for (int c = 0; c < 3; c++) incident[cursor[triangles[t + c]]++] = t;
                Bounds bounds = mesh.bounds;
                origin = bounds.min;
                Vector3 size = bounds.size;
                int divisions = Mathf.Clamp(Mathf.CeilToInt(Mathf.Pow(vertices.Count / 24f, 1f / 3f)), 4, 48);
                cellSize = Mathf.Max(0.0001f, Mathf.Max(size.x, Mathf.Max(size.y, size.z)) / divisions);
                nx = Mathf.Clamp(Mathf.FloorToInt(size.x / cellSize) + 1, 1, divisions + 1);
                ny = Mathf.Clamp(Mathf.FloorToInt(size.y / cellSize) + 1, 1, divisions + 1);
                nz = Mathf.Clamp(Mathf.FloorToInt(size.z / cellSize) + 1, 1, divisions + 1);
                heads = new int[nx * ny * nz]; Array.Fill(heads, -1);
                next = new int[vertices.Count]; previous = new int[vertices.Count]; cells = new int[vertices.Count];
                for (int v = 0; v < vertices.Count; v++) Insert(v, Cell(vertices[v]));
            }

            private int Cell(Vector3 p)
            {
                p = (p - origin) / cellSize;
                return Mathf.Clamp(Mathf.FloorToInt(p.x), 0, nx - 1) + nx *
                    (Mathf.Clamp(Mathf.FloorToInt(p.y), 0, ny - 1) + ny * Mathf.Clamp(Mathf.FloorToInt(p.z), 0, nz - 1));
            }

            private void Insert(int v, int cell)
            {
                cells[v] = cell; previous[v] = -1; next[v] = heads[cell];
                if (next[v] >= 0) previous[next[v]] = v;
                heads[cell] = v;
            }

            internal List<int> Query(Bounds bounds, bool ignoreY = false)
            {
                Vector3 lo = (bounds.min - origin) / cellSize, hi = (bounds.max - origin) / cellSize;
                int x0 = Mathf.Clamp(Mathf.FloorToInt(lo.x), 0, nx - 1), x1 = Mathf.Clamp(Mathf.FloorToInt(hi.x), 0, nx - 1);
                int y0 = Mathf.Clamp(Mathf.FloorToInt(lo.y), 0, ny - 1), y1 = Mathf.Clamp(Mathf.FloorToInt(hi.y), 0, ny - 1);
                if (ignoreY) { y0 = 0; y1 = ny - 1; }
                int z0 = Mathf.Clamp(Mathf.FloorToInt(lo.z), 0, nz - 1), z1 = Mathf.Clamp(Mathf.FloorToInt(hi.z), 0, nz - 1);
                var result = new List<int>();
                for (int z = z0; z <= z1; z++) for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                    for (int v = heads[x + nx * (y + ny * z)]; v >= 0; v = next[v])
                        if (ignoreY ? vertices[v].x >= bounds.min.x && vertices[v].x <= bounds.max.x && vertices[v].z >= bounds.min.z && vertices[v].z <= bounds.max.z : bounds.Contains(vertices[v])) result.Add(v);
                result.Sort();
                return result;
            }

            internal List<int> IncidentTriangles(IEnumerable<int> vertices)
            {
                var seen = new HashSet<int>();
                foreach (int v in vertices)
                    for (int i = starts[v]; i < starts[v + 1]; i++) seen.Add(incident[i]);
                var result = new List<int>(seen); result.Sort(); return result;
            }

            internal void PositionsChanged(IEnumerable<int> changed)
            {
                DPT_MeshQueryCache.Invalidate(mesh);
                Bounds bounds = mesh.bounds;
                recentPositions.Clear();
                foreach (int v in changed)
                {
                    int cell = Cell(vertices[v]);
                    if (cell != cells[v])
                    {
                        if (previous[v] >= 0) next[previous[v]] = next[v]; else heads[cells[v]] = next[v];
                        if (next[v] >= 0) previous[next[v]] = previous[v];
                        Insert(v, cell);
                    }
                    bounds.Encapsulate(vertices[v]); dirty.Add(v); recentPositions.Add(v);
                }
                mesh.bounds = bounds;
                MarkStrokeDirty(mesh);
            }

            internal void EnsureCharts(Transform transform)
            {
                if (charts != null) return;
                chartTransform = transform != null ? transform.localToWorldMatrix : Matrix4x4.identity;
                charts = new int[vertices.Count]; Array.Fill(charts, -1);
                for (int t = 0; t < triangles.Count; t += 3)
                {
                    int chart = FaceChart(chartTransform.MultiplyPoint3x4(vertices[triangles[t]]),
                        chartTransform.MultiplyPoint3x4(vertices[triangles[t + 1]]), chartTransform.MultiplyPoint3x4(vertices[triangles[t + 2]]));
                    for (int c = 0; c < 3; c++)
                    {
                        int v = triangles[t + c];
                        if (charts[v] == -1) charts[v] = chart;
                        else if (charts[v] != chart) charts[v] = -2;
                    }
                }
            }
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<Mesh, Data> cache = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly HashSet<Mesh> strokeMeshes = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<Mesh, (Vector3 center, Vector3 point)> surfaceAnchors = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        internal static bool StrokeActive { get; private set; }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool fullStrokeRebuild;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static long clock;
        private const int MaxEntries = 4, VertexBudget = 2000000;

        internal static Data Get(Mesh mesh, Transform transform = null)
        {
            if (mesh == null || mesh.vertexCount == 0 || mesh.subMeshCount != 1) return null;
            if (!cache.TryGetValue(mesh, out Data data) || data.vertices.Count != mesh.vertexCount || data.triangles.Count != (int)mesh.GetIndexCount(0))
            {
                Invalidate(mesh);
                Prune();
                int retained = mesh.vertexCount;
                foreach (Data entry in cache.Values) retained += entry.vertices.Count;
                while (cache.Count > 0 && (cache.Count >= MaxEntries || retained > VertexBudget))
                {
                    Data oldest = null;
                    foreach (Data entry in cache.Values) if (oldest == null || entry.lastUse < oldest.lastUse) oldest = entry;
                    RememberSurface(oldest);
                    retained -= oldest.vertices.Count; cache.Remove(oldest.mesh);
                }
                data = new Data(mesh); cache[mesh] = data;
                if (StrokeActive && surfaceAnchors.TryGetValue(mesh, out var anchor))
                    foreach (int v in data.Query(new Bounds(anchor.point, Vector3.one * .002f)))
                        if ((data.vertices[v] - anchor.point).sqrMagnitude < 1e-8f)
                        { data.surfaceVertex = v; data.surfaceCenter = anchor.center; break; }
            }
            data.lastUse = ++clock;
            if (transform != null) data.EnsureCharts(transform);
            return data;
        }

        internal static void BeginStroke()
        {
            StrokeActive = true; surfaceAnchors.Clear();
            DPT_PaintStrokeCache.Begin();
            strokeMeshes.Clear(); fullStrokeRebuild = false;
            foreach (Data data in cache.Values) { data.dirty.Clear(); data.recentPositions.Clear(); data.surfaceVertex = -1; }
        }

        internal static void EndStroke()
        {
            StrokeActive = false; surfaceAnchors.Clear();
            DPT_PaintStrokeCache.End();
            strokeMeshes.Clear(); fullStrokeRebuild = false;
            foreach (Data data in cache.Values) { data.dirty.Clear(); data.recentPositions.Clear(); data.surfaceVertex = -1; }
            Prune();
        }

        internal static void MarkStrokeDirty(Mesh mesh) => strokeMeshes.Add(mesh);

        internal static void SeamPositionsChanged(Mesh mesh, Vector3[] positions, Vector3[] normals, IEnumerable<int> indices)
        {
            if (!cache.TryGetValue(mesh, out Data data)) { if (strokeMeshes.Count > 0) fullStrokeRebuild = true; return; }
            if (positions.Length != data.vertices.Count) { Invalidate(mesh); return; }
            var moved = new HashSet<int>();
            foreach (int v in indices)
            {
                if (v < 0 || v >= positions.Length) continue;
                if (data.vertices[v] != positions[v]) { data.vertices[v] = positions[v]; moved.Add(v); }
                if (normals != null && data.normals.Count == normals.Length && data.normals[v] != normals[v])
                { data.normals[v] = normals[v]; data.dirty.Add(v); if (strokeMeshes.Count > 0) MarkStrokeDirty(mesh); }
            }
            if (moved.Count > 0) data.PositionsChanged(moved);
        }

        private static void RememberSurface(Data data)
        {
            if (StrokeActive && data.surfaceVertex >= 0 && data.surfaceVertex < data.vertices.Count)
                surfaceAnchors[data.mesh] = (data.surfaceCenter, data.vertices[data.surfaceVertex]);
        }

        internal static void Invalidate(Mesh mesh = null)
        {
            DPT_MeshQueryCache.Invalidate(mesh);
            DPT_PaintStrokeCache.Invalidate(mesh);
            if (mesh == null)
            {
                if (strokeMeshes.Count > 0) fullStrokeRebuild = true;
                foreach (Data data in cache.Values) RememberSurface(data);
                cache.Clear();
            }
            else
            {
                if (strokeMeshes.Count > 0) fullStrokeRebuild = true;
                if (cache.TryGetValue(mesh, out Data data)) RememberSurface(data);
                cache.Remove(mesh);
            }
        }

        internal static void Prune()
        {
            DPT_MeshQueryCache.Prune();
            var dead = new List<Mesh>();
            foreach (var entry in cache) if (entry.Key == null) dead.Add(entry.Key);
            foreach (Mesh mesh in dead) { cache.Remove(mesh); strokeMeshes.Remove(mesh); }
        }

        internal static bool CanFinalizeLocally
        {
            get
            {
                if (fullStrokeRebuild || strokeMeshes.Count == 0) return false;
                foreach (Mesh mesh in strokeMeshes) if (mesh == null || !cache.ContainsKey(mesh)) return false;
                return true;
            }
        }
        internal static bool TryGetDirty(Mesh mesh, out Data data) => cache.TryGetValue(mesh, out data) && strokeMeshes.Contains(mesh);

        internal static int FaceChart(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 face = Vector3.Cross(b - a, c - a).normalized;
            if (face.sqrMagnitude < 0.001f) face = Vector3.up;
            float x = Mathf.Abs(face.x), y = Mathf.Abs(face.y), z = Mathf.Abs(face.z);
            return y >= x && y >= z ? (face.y >= 0f ? 0 : 1) : x >= z ? (face.x >= 0f ? 2 : 3) : (face.z >= 0f ? 4 : 5);
        }
        internal static bool UploadRanges<T>(Mesh mesh, List<T> values, VertexAttribute attribute, int dimension, IEnumerable<int> changed) where T : struct
        {
            if (!mesh.HasVertexAttribute(attribute) || mesh.GetVertexAttributeFormat(attribute) != VertexAttributeFormat.Float32 ||
                mesh.GetVertexAttributeDimension(attribute) != dimension || mesh.GetVertexAttributeOffset(attribute) != 0) return false;
            int stream = mesh.GetVertexAttributeStream(attribute);
            if (mesh.GetVertexBufferStride(stream) != dimension * 4) return false;
            var indices = new List<int>(changed); indices.Sort();
            var flags = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
            for (int i = 0; i < indices.Count;)
            {
                int start = indices[i], end = start;
                while (++i < indices.Count && indices[i] <= end + 8) end = indices[i];
                mesh.SetVertexBufferData(values, start, start, end - start + 1, stream, flags);
            }
            return true;
        }
    }
}
