using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DPT.Vertex3DTerrain
{
    public partial class DPT_ScatterRenderer
    {
        private sealed class SharedMesh
        {
            internal Mesh mesh;
            internal int key, references;
        }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<int, List<SharedMesh>> sharedMeshBuckets = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<Mesh, SharedMesh> sharedMeshOwners = new();

        private static Mesh ShareConfiguredMesh(Mesh mesh, int key)
        {
            if (!sharedMeshBuckets.TryGetValue(key, out var bucket)) sharedMeshBuckets.Add(key, bucket = new());
            foreach (var owner in bucket)
            {
                if (owner.mesh != null && EqualMeshData(owner.mesh, mesh))
                {
                    owner.references++; DestroyTransientMesh(mesh); return owner.mesh;
                }
            }
            var created = new SharedMesh { mesh = mesh, key = key, references = 1 };
            bucket.Add(created); sharedMeshOwners.Add(mesh, created); return mesh;
        }
        private static bool ReleaseSharedMesh(Mesh mesh)
        {
            if (!sharedMeshOwners.TryGetValue(mesh, out var owner)) return false;
            if (--owner.references > 0) return true;
            sharedMeshOwners.Remove(mesh);
            var bucket = sharedMeshBuckets[owner.key]; bucket.Remove(owner);
            if (bucket.Count == 0) sharedMeshBuckets.Remove(owner.key);
            return false;
        }
        private static bool EqualMeshData(Mesh a, Mesh b)
        {
            if (a.vertexCount != b.vertexCount || a.subMeshCount != b.subMeshCount ||
                !EqualArray(a.vertices, b.vertices) || !EqualArray(a.normals, b.normals) ||
                !EqualArray(a.tangents, b.tangents) || !EqualArray(a.colors, b.colors)) return false;
            for (int submesh = 0; submesh < a.subMeshCount; submesh++)
                if (a.GetTopology(submesh) != b.GetTopology(submesh) || !EqualArray(a.GetIndices(submesh), b.GetIndices(submesh))) return false;
            List<Vector4> left = new(), right = new();
            for (int channel = 0; channel < 8; channel++)
            {
                var attribute = (VertexAttribute)((int)VertexAttribute.TexCoord0 + channel);
                if (a.GetVertexAttributeDimension(attribute) != b.GetVertexAttributeDimension(attribute)) return false;
                a.GetUVs(channel, left); b.GetUVs(channel, right);
                if (left.Count != right.Count) return false;
                for (int i = 0; i < left.Count; i++) if (!left[i].Equals(right[i])) return false;
            }
            return true;
        }
        private static bool EqualArray<T>(T[] a, T[] b)
        {
            if (a.Length != b.Length) return false;
            var comparer = EqualityComparer<T>.Default;
            for (int i = 0; i < a.Length; i++) if (!comparer.Equals(a[i], b[i])) return false;
            return true;
        }
    }
}
