using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace DPT.Vertex3DTerrain.Editor
{
    internal static class DPT_PaintStrokeCache
    {
        internal sealed class Data
        {
            internal readonly Color32[] colors;
            internal readonly List<Vector4> uv2 = new();
            internal readonly float[] deltas;
            internal readonly List<int> previous = new();
            private readonly Dictionary<int, byte[]> streams = new();
            private readonly int colorStream, weightStream, colorOffset, weightOffset;
            private readonly int colorStride, weightStride;
            private readonly uint indexCount;
            private bool geometryStreamsDirty;
            internal Data(Mesh mesh)
            {
                indexCount = mesh.GetIndexCount(0);
                colors = mesh.colors32; mesh.GetUVs(2, uv2); deltas = new float[mesh.vertexCount];
                if (mesh.HasVertexAttribute(VertexAttribute.Color) && mesh.GetVertexAttributeFormat(VertexAttribute.Color) == VertexAttributeFormat.UNorm8 &&
                    mesh.GetVertexAttributeDimension(VertexAttribute.Color) == 4 && mesh.HasVertexAttribute(VertexAttribute.TexCoord2) &&
                    mesh.GetVertexAttributeFormat(VertexAttribute.TexCoord2) == VertexAttributeFormat.Float32 && mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord2) == 4)
                {
                    colorStream = mesh.GetVertexAttributeStream(VertexAttribute.Color); weightStream = mesh.GetVertexAttributeStream(VertexAttribute.TexCoord2);
                    colorOffset = mesh.GetVertexAttributeOffset(VertexAttribute.Color); weightOffset = mesh.GetVertexAttributeOffset(VertexAttribute.TexCoord2);
                    colorStride = mesh.GetVertexBufferStride(colorStream); weightStride = mesh.GetVertexBufferStride(weightStream);
                    using Mesh.MeshDataArray snapshot = Mesh.AcquireReadOnlyMeshData(mesh);
                    streams[colorStream] = snapshot[0].GetVertexData<byte>(colorStream).ToArray();
                    if (weightStream != colorStream)
                    {
                        streams[weightStream] = snapshot[0].GetVertexData<byte>(weightStream).ToArray();
                    }
                }
            }
            internal bool MatchesLayout(Mesh mesh)
            {
                if (deltas.Length != mesh.vertexCount || indexCount != mesh.GetIndexCount(0)) return false;
                if (streams.Count == 0) return true;
                return mesh.HasVertexAttribute(VertexAttribute.Color) && mesh.GetVertexAttributeFormat(VertexAttribute.Color) == VertexAttributeFormat.UNorm8 &&
                    mesh.GetVertexAttributeDimension(VertexAttribute.Color) == 4 && mesh.GetVertexAttributeStream(VertexAttribute.Color) == colorStream &&
                    mesh.GetVertexAttributeOffset(VertexAttribute.Color) == colorOffset && mesh.GetVertexBufferStride(colorStream) == colorStride &&
                    mesh.HasVertexAttribute(VertexAttribute.TexCoord2) && mesh.GetVertexAttributeFormat(VertexAttribute.TexCoord2) == VertexAttributeFormat.Float32 &&
                    mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord2) == 4 && mesh.GetVertexAttributeStream(VertexAttribute.TexCoord2) == weightStream &&
                    mesh.GetVertexAttributeOffset(VertexAttribute.TexCoord2) == weightOffset && mesh.GetVertexBufferStride(weightStream) == weightStride;
            }
            internal void GeometryChanged()
            {
                foreach (int stream in streams.Keys)
                {
                    int paintBytes = (stream == colorStream ? 4 : 0) + (stream == weightStream ? 16 : 0);
                    if ((stream == colorStream ? colorStride : weightStride) != paintBytes) geometryStreamsDirty = true;
                }
            }
            internal void ResetDeltas() { foreach (int v in previous) { deltas[v] = 0f; } previous.Clear(); }
            internal bool Upload(Mesh mesh, IEnumerable<int> changed)
            {
                if (streams.Count == 0 || !MatchesLayout(mesh))
                {
                    return false;
                }

                var indices = new List<int>(new HashSet<int>(changed)); indices.Sort();
                if (indices.Count == 0) return true;
                if (geometryStreamsDirty)
                {
                    using Mesh.MeshDataArray snapshot = Mesh.AcquireReadOnlyMeshData(mesh);
                    foreach (KeyValuePair<int, byte[]> stream in streams)
                        snapshot[0].GetVertexData<byte>(stream.Key).CopyTo(stream.Value);
                    geometryStreamsDirty = false;
                }
                int colorStride = mesh.GetVertexBufferStride(colorStream), weightStride = mesh.GetVertexBufferStride(weightStream);
                byte[] colorBytes = streams[colorStream], weightBytes = streams[weightStream];
                foreach (int v in indices)
                {
                    Color32 color = colors[v];
                    Vector4 weight = uv2[v];
                    MemoryMarshal.Write(colorBytes.AsSpan((v * colorStride) + colorOffset, 4), ref color);
                    MemoryMarshal.Write(weightBytes.AsSpan((v * weightStride) + weightOffset, 16), ref weight);
                }
                foreach (KeyValuePair<int, byte[]> stream in streams)
                {
                    int stride = mesh.GetVertexBufferStride(stream.Key);
                    for (int i = 0; i < indices.Count;)
                    {
                        int start = indices[i], end = start;
                        while (++i < indices.Count && indices[i] <= end + 8)
                        {
                            end = indices[i];
                        }

                        mesh.SetVertexBufferData(stream.Value, start * stride, start * stride, (end - start + 1) * stride, stream.Key,
                            MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
                    }
                }
                DPT_ScatterRenderer.NotifyMeshChanged(mesh);
                return true;
            }
        }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<Mesh, Data> cache = new();
        private struct PreparedRegion
        {
            internal Vector3 center;
            internal float radius;
            internal Matrix4x4 matrix;
            internal int vertices;
            internal uint indices;
        }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<Mesh, PreparedRegion> prepared = new();

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        internal static bool IsActive { get; private set; }
        internal static void Begin() { cache.Clear(); prepared.Clear(); IsActive = true; }
        internal static void End() { foreach (Mesh mesh in cache.Keys) DPT_ScatterRenderer.NotifyMeshChanged(mesh); cache.Clear(); prepared.Clear(); IsActive = false; }
        internal static void Invalidate(Mesh mesh = null)
        {
            DPT_ScatterRenderer.NotifyMeshChanged(mesh);
            if (mesh == null) { cache.Clear(); prepared.Clear(); }
            else { _ = cache.Remove(mesh); _ = prepared.Remove(mesh); }
        }
        internal static void GeometryChanged(Mesh mesh)
        {
            if (mesh == null) { Invalidate(); return; }
            DPT_ScatterRenderer.NotifyMeshChanged(mesh);
            _ = prepared.Remove(mesh);
            if (cache.TryGetValue(mesh, out Data data))
            {
                if (data.MatchesLayout(mesh)) data.GeometryChanged();
                else _ = cache.Remove(mesh);
            }
        }
        internal static bool CoversPreparation(Mesh mesh, Transform transform, Vector3 center, float radius)
        {
            return prepared.TryGetValue(mesh, out PreparedRegion region) && region.vertices == mesh.vertexCount &&
                region.indices == mesh.GetIndexCount(0) && region.matrix == (transform != null ? transform.localToWorldMatrix : Matrix4x4.identity) &&
                (region.center - center).magnitude + radius <= region.radius;
        }
        internal static void RememberPreparation(Mesh mesh, Transform transform, Vector3 center, float radius)
        {
            if (prepared.Count >= 4 && !prepared.ContainsKey(mesh))
            {
                prepared.Clear();
            }

            prepared[mesh] = new PreparedRegion
            {
                center = center,
                radius = radius,
                matrix = transform != null ? transform.localToWorldMatrix : Matrix4x4.identity,
                vertices = mesh.vertexCount,
                indices = mesh.GetIndexCount(0)
            };
        }
        internal static Data Get(Mesh mesh, bool continuous)
        {
            if (!IsActive || DPT_Vertex3DTerrainUI.Instance != null && DPT_Vertex3DTerrainUI.Instance.isGradientMode)
            {
                return null;
            }

            if (!continuous)
            {
                _ = cache.Remove(mesh);
            }

            if (!cache.TryGetValue(mesh, out Data data) || !data.MatchesLayout(mesh))
            {
                if (cache.Count >= 4)
                {
                    cache.Clear();
                }

                data = new Data(mesh);
                if (data.colors.Length != mesh.vertexCount || data.uv2.Count != mesh.vertexCount)
                {
                    return null;
                }

                cache[mesh] = data;
            }
            data.ResetDeltas(); return data;
        }
    }
}
