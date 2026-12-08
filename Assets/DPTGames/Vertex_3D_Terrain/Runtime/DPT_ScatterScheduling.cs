using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace DPT.Vertex3DTerrain
{
    internal static partial class DPT_RuntimeWarmupBudget
    {
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static int lastFrame = -1;

        internal static bool TryAcquire()
        {
            if (!Application.isPlaying)
            {
                return true;
            }

            int frame = Time.frameCount;
            if (lastFrame == frame)
            {
                return false;
            }

            lastFrame = frame;
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
#endif
        private static void Reset() { lastFrame = -1; }
    }

    public partial class DPT_ScatterRenderer
    {
        private const double RuntimeWorkMilliseconds = 4;
        private enum RuntimeWorkKind { Placement, Spacing, Particles, Audio, Gpu }
        private sealed class RuntimeWork
        {
            internal DPT_ScatterRenderer owner;
            internal Tile tile;
            internal RuntimeWorkKind kind;
            internal IEnumerator routine;
            internal DPT_ScatterProfile profile;
            internal int revision, settingsHash;
            internal Mesh mesh;
            internal Matrix4x4 matrix, rootRelative, referenceRelative;
            internal int vertices, materialHash;
            internal uint indices;
        }

#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<RuntimeWork> runtimeQueue = new();
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static RuntimeWork runtimeActive;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static Camera[] runtimeCameras = new Camera[4];
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static int runtimeFrame = -1;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static long runtimeDeadline;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static bool runtimeSlicing;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static int runtimeUploadFrame = -1;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static int runtimeUploadBytes;
        private const int RuntimeUploadBytesPerFrame = 1024 * 1024;
        private RuntimeWork particleIndexWork, audioIndexWork, spacingWork;

        private static bool TryAcquireRuntimeUpload(int bytes)
        {
            if (!runtimeSlicing || !Application.isPlaying)
            {
                return true;
            }

            if (runtimeUploadFrame != Time.frameCount)
            { runtimeUploadFrame = Time.frameCount; runtimeUploadBytes = 0; }
            if (runtimeUploadBytes + bytes > RuntimeUploadBytesPerFrame)
            {
                return false;
            }

            runtimeUploadBytes += bytes;
            return true;
        }

        private static bool HasPendingRuntimeWork
        {
            get
            {
                if (runtimeQueue.Count > 0)
                {
                    return true;
                }

                foreach (DPT_ScatterRenderer renderer in s_ActiveRenderers)
                {
                    if (renderer != null && renderer.profile != null && renderer.PlacementPending)
                    {
                        return true;
                    }
                }

                return false;
            }
        }
        private bool PlacementPending
        {
            get
            {
                if (spacingWork != null)
                {
                    return true;
                }

                foreach (Tile tile in tiles)
                {
                    if (tile.source != null && tile.source.sharedMesh != null && tile.renderer != null &&
                        tile.source.gameObject.activeInHierarchy && tile.renderer.enabled &&
                        (tile.placementWork != null || tile.dirtySince >= 0))
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        private static bool YieldRuntimeWork(int cursor)
        {
            return runtimeSlicing && (cursor & 63) == 0 &&
                System.Diagnostics.Stopwatch.GetTimestamp() >= runtimeDeadline;
        }

        private static void RunToCompletion(IEnumerator routine)
        {
            bool previous = runtimeSlicing;
            runtimeSlicing = false;
            try { while (routine.MoveNext()) { } }
            finally { (routine as IDisposable)?.Dispose(); runtimeSlicing = previous; }
        }

        private void LateUpdate()
        {
            if (Application.isPlaying)
            {
                ProcessRuntimeWorkQueue();
            }
        }

        private static void ProcessRuntimeWorkQueue()
        {
            if (!Application.isPlaying || runtimeFrame == Time.frameCount)
            {
                return;
            }

            runtimeFrame = Time.frameCount;
            runtimeDeadline = System.Diagnostics.Stopwatch.GetTimestamp() +
                (long)(System.Diagnostics.Stopwatch.Frequency * RuntimeWorkMilliseconds / 1000);
            if (runtimeCameras.Length < Camera.allCamerasCount)
            {
                runtimeCameras = new Camera[Mathf.NextPowerOfTwo(Camera.allCamerasCount)];
            }

            int cameraCount = Camera.GetAllCameras(runtimeCameras);
            runtimeSlicing = true;
            try
            {
                while (runtimeQueue.Count > 0 && System.Diagnostics.Stopwatch.GetTimestamp() < runtimeDeadline)
                {
                    if (runtimeActive == null)
                    {
                        float closest = float.PositiveInfinity;
                        foreach (RuntimeWork work in runtimeQueue)
                        {
                            float distance = work.owner != null ? work.owner.RuntimeWorkDistance(work.tile, cameraCount) : 0;
                            if (runtimeActive == null || distance < closest)
                            { runtimeActive = work; closest = distance; }
                        }
                    }
                    RuntimeWork current = runtimeActive;
                    if (current.owner == null || !current.owner.isActiveAndEnabled || current.owner.profile != current.profile ||
                        current.profile == null || current.profile.revision != current.revision)
                    { CancelWork(current); continue; }
                    bool more;
                    try { more = current.routine.MoveNext(); }
                    catch (Exception exception)
                    {
                        CancelWork(current);
                        if (current.kind == RuntimeWorkKind.Gpu)
                        {
                            current.owner.ReleaseGpu(); current.owner.gpuFailed = true;
                            Debug.LogWarning("GPU scatter is unavailable; using CPU instancing. " + exception.Message, current.owner);
                        }
                        else
                        {
                            Debug.LogException(exception, current.owner);
                        }

                        continue;
                    }
                    if (more)
                    {
                        break;
                    }

                    _ = runtimeQueue.Remove(current);
                    runtimeActive = null;
                    (current.routine as IDisposable)?.Dispose();
                    current.owner.CompleteRuntimeWork(current);
                }
            }
            finally
            {
                runtimeSlicing = false;
                Array.Clear(runtimeCameras, 0, runtimeCameras.Length);
            }
        }

        private float RuntimeWorkDistance(Tile requested, int cameraCount)
        {
            float closest = float.PositiveInfinity;
            foreach (Tile tile in tiles)
            {
                if (requested != null && requested != tile)
                {
                    continue;
                }

                if (tile.renderer == null || tile.source == null)
                {
                    continue;
                }

                Bounds bounds = tile.renderer.bounds;
                for (int i = 0; i < cameraCount; i++)
                {
                    Camera camera = runtimeCameras[i];
                    if (camera != null && camera.isActiveAndEnabled && camera.cameraType == CameraType.Game &&
                        (camera.cullingMask & (1 << tile.source.gameObject.layer)) != 0)
                    {
                        closest = Mathf.Min(closest, bounds.SqrDistance(camera.transform.position));
                    }
                }
            }
            return closest;
        }

        private RuntimeWork QueueRuntimeWork(RuntimeWorkKind kind, IEnumerator routine, Tile tile = null, int settingsHash = 0)
        {
            RuntimeWork work = new()
            {
                owner = this,
                tile = tile,
                kind = kind,
                routine = routine,
                profile = profile,
                revision = profile.revision,
                settingsHash = settingsHash
            };
            if (tile != null)
            {
                work.mesh = tile.source.sharedMesh;
                work.vertices = work.mesh.vertexCount; work.indices = IndexCount(work.mesh);
                work.matrix = tile.source.transform.localToWorldMatrix;
                work.materialHash = MaterialHash(tile.renderer.sharedMaterial);
                Transform root = terrainRoot != null ? terrainRoot : transform;
                Transform reference = upReference != null ? upReference : root;
                work.rootRelative = root.worldToLocalMatrix * work.matrix;
                work.referenceRelative = work.matrix.inverse * reference.localToWorldMatrix;
            }
            runtimeQueue.Add(work);
            return work;
        }

        private bool PendingPlacementMatches(Tile tile)
        {
            RuntimeWork work = tile.placementWork;
            if (work == null)
            {
                return false;
            }

            Mesh mesh = tile.source.sharedMesh;
            if (mesh != work.mesh || mesh.vertexCount != work.vertices || IndexCount(mesh) != work.indices ||
                MaterialHash(tile.renderer.sharedMaterial) != work.materialHash)
            {
                return false;
            }

            Matrix4x4 matrix = tile.source.transform.localToWorldMatrix;
            if (matrix == work.matrix)
            {
                return true;
            }

            if (!followTerrainMotion || !GpuAvailable())
            {
                return false;
            }

            Transform root = terrainRoot != null ? terrainRoot : transform;
            Transform reference = upReference != null ? upReference : root;
            if (HasMinimumSpacing() && !MatrixClose(work.rootRelative, root.worldToLocalMatrix * matrix))
            {
                return false;
            }

            if (slopeUp != UpMode.WorldUp)
            {
                return MatrixClose(work.referenceRelative, matrix.inverse * reference.localToWorldMatrix);
            }

            Matrix4x4 delta = matrix * work.matrix.inverse;
            delta.SetColumn(3, new Vector4(0, 0, 0, 1));
            return MatrixClose(delta, Matrix4x4.identity);
        }

        private void QueuePlacement(Tile tile)
        {
            if (tile.placementWork != null)
            {
                return;
            }

            CancelWork(particleIndexWork); CancelWork(audioIndexWork); CancelWork(spacingWork);
            tile.placementWork = QueueRuntimeWork(RuntimeWorkKind.Placement, RuntimePlacementRoutine(tile), tile);
            Status = "Preparing scatter...";
        }

        private void QueueSpacing()
        {
            if (PlacementPending)
            {
                return;
            }

            CancelWork(particleIndexWork); CancelWork(audioIndexWork);
            spacingWork = QueueRuntimeWork(RuntimeWorkKind.Spacing, RuntimeSpacingRoutine());
        }

        private sealed class PlacementGeometry
        {
            internal Vector3[] vertices, normals;
            internal int[] triangles;
            internal Color32[] colors;
            internal List<Vector4> uv;
            internal bool valid;
        }

        private readonly struct FloatMeshAttribute
        {
            private readonly NativeArray<float> values;
            private readonly int offset, stride, dimension;
            internal FloatMeshAttribute(Mesh.MeshData data, VertexAttribute attribute)
            {
                dimension = data.HasVertexAttribute(attribute) ? data.GetVertexAttributeDimension(attribute) : 0;
                if (dimension == 0) { values = default; offset = stride = 0; return; }
                int stream = data.GetVertexAttributeStream(attribute);
                values = data.GetVertexData<float>(stream);
                offset = data.GetVertexAttributeOffset(attribute) / 4;
                stride = data.GetVertexBufferStride(stream) / 4;
            }
            internal Vector4 Read(int vertex)
            {
                if (dimension == 0)
                {
                    return Vector4.zero;
                }

                int i = (vertex * stride) + offset;
                return new Vector4(values[i], dimension > 1 ? values[i + 1] : 0,
                    dimension > 2 ? values[i + 2] : 0, dimension > 3 ? values[i + 3] : 0);
            }
        }

        private static bool FloatMeshAttributeSupported(Mesh.MeshData data, VertexAttribute attribute)
        {
            if (!data.HasVertexAttribute(attribute))
            {
                return true;
            }

            int stream = data.GetVertexAttributeStream(attribute);
            return data.GetVertexAttributeFormat(attribute) == VertexAttributeFormat.Float32 &&
                data.GetVertexBufferStride(stream) % 4 == 0 && data.GetVertexAttributeOffset(attribute) % 4 == 0;
        }

        private static bool PlacementSnapshotSupported(Mesh.MeshData data)
        {
            if (!data.HasVertexAttribute(VertexAttribute.Position) ||
                !FloatMeshAttributeSupported(data, VertexAttribute.Position) ||
                !FloatMeshAttributeSupported(data, VertexAttribute.Normal) ||
                !FloatMeshAttributeSupported(data, VertexAttribute.TexCoord2))
            {
                return false;
            }

            if (data.HasVertexAttribute(VertexAttribute.Color))
            {
                int stream = data.GetVertexAttributeStream(VertexAttribute.Color);
                if (data.GetVertexAttributeFormat(VertexAttribute.Color) != VertexAttributeFormat.UNorm8 ||
                    data.GetVertexAttributeDimension(VertexAttribute.Color) != 4 ||
                    data.GetVertexAttributeOffset(VertexAttribute.Color) % 4 != 0 || data.GetVertexBufferStride(stream) % 4 != 0)
                {
                    return false;
                }
            }
            for (int i = 0; i < data.subMeshCount; i++)
            {
                if (data.GetSubMesh(i).topology != MeshTopology.Triangles)
                {
                    return false;
                }
            }

            return true;
        }

        private IEnumerator<object> ReadPlacementGeometry(Tile tile, Mesh mesh, PlacementGeometry output)
        {
            if (mesh.isReadable)
            {
                if (runtimeSlicing && Application.isPlaying)
                {
                    using Mesh.MeshDataArray snapshots = Mesh.AcquireReadOnlyMeshData(mesh);

                    Mesh.MeshData data = snapshots[0];
                    if (PlacementSnapshotSupported(data))
                    {
                        int count = data.vertexCount, cursor = 0;
                        output.vertices = new Vector3[count];
                        if (YieldRuntimeWork(0))
                        {
                            yield return null;
                        }

                        bool normals = data.HasVertexAttribute(VertexAttribute.Normal);
                        output.normals = normals ? new Vector3[count] : Array.Empty<Vector3>();
                        if (YieldRuntimeWork(0))
                        {
                            yield return null;
                        }

                        bool colors = data.HasVertexAttribute(VertexAttribute.Color);
                        output.colors = colors ? new Color32[count] : Array.Empty<Color32>();
                        if (YieldRuntimeWork(0))
                        {
                            yield return null;
                        }

                        bool uv = data.HasVertexAttribute(VertexAttribute.TexCoord2);
                        output.uv = new List<Vector4>(uv ? count : 0);
                        if (YieldRuntimeWork(0))
                        {
                            yield return null;
                        }

                        FloatMeshAttribute positions = new(data, VertexAttribute.Position);
                        FloatMeshAttribute normal = new(data, VertexAttribute.Normal);
                        FloatMeshAttribute biome = new(data, VertexAttribute.TexCoord2);
                        NativeArray<Color32> packedColors = default;
                        int colorOffset = 0, colorStride = 0;
                        if (colors)
                        {
                            int stream = data.GetVertexAttributeStream(VertexAttribute.Color);
                            packedColors = data.GetVertexData<Color32>(stream);
                            colorOffset = data.GetVertexAttributeOffset(VertexAttribute.Color) / 4;
                            colorStride = data.GetVertexBufferStride(stream) / 4;
                        }
                        for (int i = 0; i < count; i++)
                        {
                            if (YieldRuntimeWork(++cursor))
                            {
                                yield return null;
                            }

                            output.vertices[i] = positions.Read(i);
                            if (normals)
                            {
                                output.normals[i] = normal.Read(i);
                            }

                            if (colors)
                            {
                                output.colors[i] = packedColors[(i * colorStride) + colorOffset];
                            }

                            if (uv)
                            {
                                output.uv.Add(biome.Read(i));
                            }
                        }
                        int indices = 0;
                        for (int sub = 0; sub < data.subMeshCount; sub++)
                        {
                            indices = checked(indices + data.GetSubMesh(sub).indexCount);
                        }

                        output.triangles = new int[indices];
                        if (YieldRuntimeWork(0))
                        {
                            yield return null;
                        }

                        bool wide = data.indexFormat == IndexFormat.UInt32;
                        NativeArray<uint> index32 = wide ? data.GetIndexData<uint>() : default;
                        NativeArray<ushort> index16 = wide ? default : data.GetIndexData<ushort>();
                        int dest = 0;
                        for (int sub = 0; sub < data.subMeshCount; sub++)
                        {
                            SubMeshDescriptor descriptor = data.GetSubMesh(sub);
                            for (int i = 0; i < descriptor.indexCount; i++)
                            {
                                if (YieldRuntimeWork(++cursor))
                                {
                                    yield return null;
                                }

                                int index = descriptor.indexStart + i;
                                output.triangles[dest++] = checked((int)(wide ? index32[index] : index16[index]) + descriptor.baseVertex);
                            }
                        }
                        output.valid = true;
                        yield break;
                    }
                }

                output.vertices = mesh.vertices;
                output.normals = mesh.normals;
                output.triangles = mesh.triangles;
                output.colors = mesh.colors32;
                output.uv = new List<Vector4>(); mesh.GetUVs(2, output.uv);
                if (YieldRuntimeWork(0))
                {
                    yield return null;
                }

                output.valid = true;
                yield break;
            }
            _ = tile.source.TryGetComponent<DPT_TerrainSurfaceTarget>(out DPT_TerrainSurfaceTarget target);
            DPT_TerrainSurfaceData baked = tile.surfaceData = target != null ? target.surfaceData : null;
            if (baked == null || !baked.HasScatterDataLayoutFor(mesh) || baked.scatterTriangles.LongLength != tile.indices)
            {
                yield break;
            }

            output.vertices = baked.scatterVertices; output.normals = baked.scatterNormals;
            output.triangles = baked.scatterTriangles; output.colors = baked.scatterColors;
            int workCursor = 0;
            for (int i = 0; i < output.triangles.Length; i++)
            {
                if (YieldRuntimeWork(++workCursor))
                {
                    yield return null;
                }

                if ((uint)output.triangles[i] >= (uint)output.vertices.Length)
                {
                    yield break;
                }
            }
            output.uv = new List<Vector4>(baked.scatterUV.Length);
            if (YieldRuntimeWork(0))
            {
                yield return null;
            }

            for (int i = 0; i < baked.scatterUV.Length; i++)
            {
                if (YieldRuntimeWork(++workCursor))
                {
                    yield return null;
                }

                output.uv.Add(baked.scatterUV[i]);
            }
            output.valid = true;
        }

        private IEnumerator RuntimePlacementRoutine(Tile tile)
        {
            Tile replacement = tile.CopyPlacementState();
            List<Tile> replacements = null;

            if (HasMinimumSpacing())
            {
                replacements = new(tiles.Count);
                foreach (Tile source in tiles)
                {
                    replacements.Add(source == tile ? replacement : source.CopyPlacementState());
                }
            }

            {
                using IEnumerator<object> work = BuildRoutine(replacement, true, replacements);
                while (work.MoveNext())
                {
                    yield return work.Current;
                }
            }

            if (replacements != null)
            {
                using IEnumerator<object> commit = CommitRuntimePlacements(replacements);
                while (commit.MoveNext())
                {
                    yield return commit.Current;
                }
            }
            else
            {
                ReleaseTileGpu(tile);
                tile.CommitPlacement(replacement);
            }
        }
        private IEnumerator RuntimeSpacingRoutine()
        {
            List<Tile> replacements = new(tiles.Count);
            foreach (Tile source in tiles)
            {
                replacements.Add(source.CopyPlacementState());
            }

            {
                using IEnumerator<object> work = SpacingRoutine(replacements);
                while (work.MoveNext())
                {
                    yield return work.Current;
                }
            }

            using IEnumerator<object> commit = CommitRuntimePlacements(replacements);
            while (commit.MoveNext())
            {
                yield return commit.Current;
            }
        }

        private IEnumerator<object> CommitRuntimePlacements(List<Tile> replacements)
        {
            bool[] reuse = new bool[tiles.Count];
            int cursor = 0;
            for (int t = 0; t < tiles.Count; t++)
            {
                Tile original = tiles[t], replacement = replacements[t];
                bool same = !original.forceFull && original.mesh == replacement.mesh &&
                    original.matrix.Equals(replacement.matrix) && original.vertices == replacement.vertices &&
                    original.indices == replacement.indices && original.materialHash == replacement.materialHash &&
                    original.batches.Count == replacement.batches.Count;
                for (int b = 0; same && b < original.batches.Count; b++)
                {
                    Batch a = original.batches[b], c = replacement.batches[b];
                    same = a.cell == c.cell && ReferenceEquals(a.variant, c.variant) && a.material == c.material &&
                        a.windEnabled == c.windEnabled && a.definitionIndex == c.definitionIndex &&
                        a.staticScatter == c.staticScatter && a.biomeID == c.biomeID &&
                        a.bounds.Equals(c.bounds) && a.matrices.Length == c.matrices.Length;
                    for (int i = 0; same && i < a.matrices.Length; i++)
                    {
                        if (YieldRuntimeWork(++cursor))
                        {
                            yield return null;
                        }

                        same = a.matrices[i].Equals(c.matrices[i]);
                    }
                }
                reuse[t] = same;
            }
            for (int t = 0; t < tiles.Count; t++)
            {
                Tile original = tiles[t], replacement = replacements[t];
                if (reuse[t])
                {
                    replacement.batches = original.batches;
                    replacement.meshBatches = original.meshBatches;
                    replacement.bounds = original.bounds;
                }
                else
                {
                    ReleaseTileGpu(original);
                }

                original.CommitPlacement(replacement);
            }
        }

        private void RecountInstances()
        {
            InstanceCount = 0;
            foreach (Tile tile in tiles)
            {
                foreach (Batch batch in tile.batches)
                {
                    InstanceCount += batch.matrices.Length;
                }
            }
        }

        private void CompleteRuntimeWork(RuntimeWork work)
        {
            if (work.kind == RuntimeWorkKind.Placement)
            {
                work.tile.placementWork = null; work.tile.dirtySince = -1;
                RecountInstances(); PruneMeshCaches(); PruneGpuMaterials(); PreviewChanged?.Invoke();
            }
            else if (work.kind == RuntimeWorkKind.Spacing)
            {
                spacingWork = null;
                RecountInstances(); PreviewChanged?.Invoke();
            }
            else if (work.kind == RuntimeWorkKind.Particles)
            {
                particleIndexWork = null; particleSettingsHash = work.settingsHash;
                particleWarmupQueueDirty = true;
            }
            else if (work.kind == RuntimeWorkKind.Gpu)
            {
                work.tile.gpuWork = null;
            }
            else
            {
                audioIndexWork = null; audioHash = work.settingsHash;
            }
        }

        private static void CancelWork(RuntimeWork work)
        {
            if (work == null)
            {
                return;
            }

            _ = runtimeQueue.Remove(work);
            if (runtimeActive == work)
            {
                runtimeActive = null;
            }

            (work.routine as IDisposable)?.Dispose();
            if (work.owner == null)
            {
                return;
            }

            if (work.kind == RuntimeWorkKind.Placement)
            { work.tile.placementWork = null; work.tile.forceFull = true; }
            else if (work.kind == RuntimeWorkKind.Spacing)
            {
                work.owner.spacingWork = null;
            }
            else if (work.kind == RuntimeWorkKind.Particles)
            {
                work.owner.particleIndexWork = null;
            }
            else if (work.kind == RuntimeWorkKind.Gpu)
            { work.tile.gpuWork = null; work.owner.ReleaseTileGpu(work.tile); }
            else
            {
                work.owner.audioIndexWork = null;
            }
        }

        private void CancelRuntimeWork()
        {
            for (int i = runtimeQueue.Count - 1; i >= 0; i--)
            {
                if (runtimeQueue[i].owner == this)
                {
                    CancelWork(runtimeQueue[i]);
                }
            }
        }

        private static void ResetRuntimeScheduling()
        {
            while (runtimeQueue.Count > 0)
            {
                CancelWork(runtimeQueue[^1]);
            }

            runtimeActive = null; runtimeFrame = -1; runtimeDeadline = 0; runtimeSlicing = false;
            runtimeUploadFrame = -1; runtimeUploadBytes = 0;
            Array.Clear(runtimeCameras, 0, runtimeCameras.Length);
        }
    }
}
