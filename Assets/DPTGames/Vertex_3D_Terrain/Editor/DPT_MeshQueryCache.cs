using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    internal static partial class DPT_MeshQueryCache
    {
        internal sealed class Data
        {
            internal readonly Vector3[] vertices, normals;
            internal readonly int[] triangles;
            internal readonly Bounds bounds;
            internal long lastUse;
            private readonly int[] order;
            private Bounds[] faceBounds;
            private readonly List<Node> nodes = new();
            private Task build;
            private struct Node { internal Bounds bounds; internal int start, count, left, right; }

            internal Data(Vector3[] vertices, int[] triangles, Vector3[] normals = null)
            {
                this.vertices = vertices; this.triangles = triangles; this.normals = normals;
                order = new int[triangles.Length / 3];
                if (vertices.Length > 0)
                {
                    var b = new Bounds(vertices[0], Vector3.zero);
                    foreach (Vector3 vertex in vertices) b.Encapsulate(vertex);
                    b.Expand(0.00002f); bounds = b;
                }
            }

            private void EnsureTree()
            {
                if (faceBounds != null) return;
                faceBounds = new Bounds[order.Length];
                for (int f = 0; f < order.Length; f++)
                {
                    order[f] = f;
                    var b = new Bounds(vertices[triangles[f * 3]], Vector3.zero);
                    b.Encapsulate(vertices[triangles[f * 3 + 1]]); b.Encapsulate(vertices[triangles[f * 3 + 2]]);
                    b.Expand(0.00002f); faceBounds[f] = b;
                }
                if (order.Length > 0) Build(0, order.Length);
            }

            private bool Ready()
            {
                if (build == null)
                {
                    if (Interlocked.Increment(ref buildsInFlight) > 2) { Interlocked.Decrement(ref buildsInFlight); return false; }
                    build = Task.Run(() => { try { EnsureTree(); } finally { Interlocked.Decrement(ref buildsInFlight); } });
                    pendingBuilds.RemoveWhere(task => task.IsCompleted);
                    pendingBuilds.Add(build);
                }
                if (build.IsFaulted) { _ = build.Exception; return false; }
                return build.Status == TaskStatus.RanToCompletion;
            }

            private int Build(int start, int count)
            {
                Bounds b = faceBounds[order[start]];
                for (int i = start + 1; i < start + count; i++) b.Encapsulate(faceBounds[order[i]]);
                int id = nodes.Count; nodes.Add(default);
                var node = new Node { bounds = b, start = start, count = count, left = -1, right = -1 };
                if (count > 12)
                {
                    int axis = b.size.x >= b.size.y && b.size.x >= b.size.z ? 0 : b.size.y >= b.size.z ? 1 : 2;
                    float split = b.center[axis]; int lo = start, hi = start + count - 1;
                    while (lo <= hi)
                    {
                        if (faceBounds[order[lo]].center[axis] < split) lo++;
                        else { int temp = order[lo]; order[lo] = order[hi]; order[hi--] = temp; }
                    }
                    int half = lo - start;
                    if (half > 0 && half < count)
                    { node.left = Build(start, half); node.right = Build(start + half, count - half); }
                }
                nodes[id] = node; return id;
            }

            internal List<int> Query(Bounds region)
            {
                if (!Ready()) return null;
                var result = new List<int>();
                if (nodes.Count > 0) QueryBounds(0, region, result);
                result.Sort(); return result;
            }
            private void QueryBounds(int id, Bounds region, List<int> result)
            {
                Node n = nodes[id]; if (!n.bounds.Intersects(region)) return;
                if (n.left >= 0) { QueryBounds(n.left, region, result); QueryBounds(n.right, region, result); }
                else for (int i = n.start; i < n.start + n.count; i++)
                    if (faceBounds[order[i]].Intersects(region)) result.Add(order[i] * 3);
            }
            internal List<int> Query(Ray ray)
            {
                if (!Ready()) return null;
                var result = new List<int>();
                if (nodes.Count > 0) QueryRay(0, ray, result);
                result.Sort(); return result;
            }
            private void QueryRay(int id, Ray ray, List<int> result)
            {
                Node n = nodes[id]; if (!n.bounds.IntersectRay(ray)) return;
                if (n.left >= 0) { QueryRay(n.left, ray, result); QueryRay(n.right, ray, result); }
                else for (int i = n.start; i < n.start + n.count; i++)
                    if (faceBounds[order[i]].IntersectRay(ray)) result.Add(order[i] * 3);
            }
        }

        private sealed class Entry { internal Data local, world; internal Matrix4x4 matrix; }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
        #endif
        private static readonly Dictionary<Mesh, Entry> cache = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static long clock;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static int buildsInFlight;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly HashSet<Task> pendingBuilds = new();
        internal static void CompletePendingBuilds()
        {
            foreach (Task task in pendingBuilds)
            {
                try { task.GetAwaiter().GetResult(); }
                catch (Exception) { _ = task.Exception; }
            }
            pendingBuilds.Clear();
        }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        internal static long Revision { get; private set; }
        internal static Data Get(Mesh mesh)
        {
            if (mesh == null || mesh.vertexCount == 0 || mesh.subMeshCount != 1) return null;
            if (!cache.TryGetValue(mesh, out Entry entry) || entry.local.vertices.Length != mesh.vertexCount || entry.local.triangles.Length != (int)mesh.GetIndexCount(0))
            {
                if (entry != null) Invalidate(mesh);
                Prune();
                int retained = mesh.vertexCount;
                foreach (Entry value in cache.Values) retained += value.local.vertices.Length;
                while (cache.Count > 0 && (cache.Count >= 8 || retained > 1000000))
                {
                    Mesh oldest = null; long time = long.MaxValue;
                    foreach (var item in cache) if (item.Value.local.lastUse < time) { oldest = item.Key; time = item.Value.local.lastUse; }
                    retained -= cache[oldest].local.vertices.Length; cache.Remove(oldest);
                }
                entry = new Entry { local = new Data(mesh.vertices, mesh.triangles, mesh.normals) }; cache[mesh] = entry;
            }
            entry.local.lastUse = ++clock; return entry.local;
        }
        internal static Data GetWorld(Mesh mesh, Matrix4x4 matrix)
        {
            Data local = Get(mesh); if (local == null) return null;
            Entry entry = cache[mesh];
            if (entry.world == null || entry.matrix != matrix)
            {
                var vertices = new Vector3[local.vertices.Length];
                for (int i = 0; i < vertices.Length; i++) vertices[i] = matrix.MultiplyPoint3x4(local.vertices[i]);
                entry.world = new Data(vertices, local.triangles); entry.matrix = matrix;
            }
            return entry.world;
        }
        internal static void Invalidate(Mesh mesh = null)
        {
            DPT_ScatterRenderer.NotifyMeshChanged(mesh);
            Revision++;
            if (mesh == null) cache.Clear(); else cache.Remove(mesh);
        }
        internal static void Prune()
        {
            var dead = new List<Mesh>(); foreach (Mesh mesh in cache.Keys) if (mesh == null) dead.Add(mesh);
            foreach (Mesh mesh in dead) cache.Remove(mesh);
        }
        internal static Bounds TransformBounds(Bounds bounds, Matrix4x4 matrix)
        {
            Vector3 extents = bounds.extents;
            Vector3 transformed = new(
                Mathf.Abs(matrix.m00) * extents.x + Mathf.Abs(matrix.m01) * extents.y + Mathf.Abs(matrix.m02) * extents.z,
                Mathf.Abs(matrix.m10) * extents.x + Mathf.Abs(matrix.m11) * extents.y + Mathf.Abs(matrix.m12) * extents.z,
                Mathf.Abs(matrix.m20) * extents.x + Mathf.Abs(matrix.m21) * extents.y + Mathf.Abs(matrix.m22) * extents.z);
            return new Bounds(matrix.MultiplyPoint3x4(bounds.center), transformed * 2f);
        }
        internal static List<int> VerticesInWorldBounds(DPT_BrushMeshCache.Data data, Transform transform, Bounds bounds)
        {
            return data.Query(TransformBounds(bounds, transform != null ? transform.worldToLocalMatrix : Matrix4x4.identity));
        }
        internal static (List<int> vertices, List<int> triangles) BrushRegion(DPT_BrushMeshCache.Data data, Transform transform, Vector3 center, float radius)
        {
            Matrix4x4 matrix = transform != null ? transform.localToWorldMatrix : Matrix4x4.identity;
            var region = new Bounds(center, Vector3.one * (radius * 2f));
            var seed = VerticesInWorldBounds(data, transform, region);
            seed.RemoveAll(v => (matrix.MultiplyPoint3x4(data.vertices[v]) - center).sqrMagnitude > radius * radius);
            var faces = data.IncidentTriangles(seed);
            foreach (int t in faces) for (int c = 0; c < 3; c++) region.Encapsulate(matrix.MultiplyPoint3x4(data.vertices[data.triangles[t + c]]));
            region.Expand(0.0021f);
            return (VerticesInWorldBounds(data, transform, region), faces);
        }
    }
}
