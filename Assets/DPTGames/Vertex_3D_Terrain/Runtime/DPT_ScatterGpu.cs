using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace DPT.Vertex3DTerrain
{
    public partial class DPT_ScatterRenderer
    {
        [Tooltip("Use persistent GPU instance buffers and GPU visibility/LOD in URP. Materials without the scatter vertex hook use CPU instancing automatically.")]
        public bool gpuRendering = true;
        [Tooltip("Keep scatter attached when terrain moves rigidly, without regenerating it. Scaling or changes to an independent up reference still regenerate placement.")]
        public bool followTerrainMotion = true;
        public int GpuGroupCount { get; private set; }
        public long GpuBufferBytes { get; private set; }

        [StructLayout(LayoutKind.Sequential)]
        private struct GpuInstance
        {
            internal Vector4 objectToSource0, objectToSource1, objectToSource2;
            internal Vector4 sourceToObject0, sourceToObject1, sourceToObject2;
            internal Vector4 sphere, random;
        }

        private const int GpuInstanceStride = 128, GpuBlockSize = 128, GpuSpatialMinimum = 131072;
        private const int GpuUploadInstances = 3968;

        private sealed class GpuGroup : IDisposable
        {
            internal Material sourceMaterial;
            internal Mesh near, far;
            internal int biome, count;
            internal List<Batch> batches;
            internal bool supported = true;
            internal bool staticScatter;
            internal Bounds localBounds;
            internal GraphicsBuffer instances;
            internal GraphicsBuffer blocks, selectedBlocks, cullArgs;
            internal long StorageBytes => ((long)(instances != null ? instances.count : count) * (GpuInstanceStride + 16)) +
                (4 * GraphicsBuffer.IndirectDrawIndexedArgs.size) + (blocks != null ? ((long)blocks.count * 20) + 12 : 0);
            internal GraphicsBuffer pushes;
            internal int pushStride;
            internal bool computedPush;
            internal double pushUnusedSince = -1;
            internal Matrix4x4 previousInverse;
            internal readonly GraphicsBuffer[] visible = new GraphicsBuffer[4], args = new GraphicsBuffer[4];
            internal readonly MaterialPropertyBlock[] properties = new MaterialPropertyBlock[4];
            internal Matrix4x4 previousSource, currentSource;
            internal int motionFrame = -1;
            public void Dispose()
            {
                instances?.Dispose(); instances = null;
                blocks?.Dispose(); selectedBlocks?.Dispose(); cullArgs?.Dispose();
                blocks = selectedBlocks = cullArgs = null;
                pushes?.Dispose(); pushes = null;
                for (int i = 0; i < 4; i++) { visible[i]?.Dispose(); args[i]?.Dispose(); visible[i] = args[i] = null; }
            }
        }

#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly int InstancesID = Shader.PropertyToID("_DPT_ScatterInstances"), VisibleID = Shader.PropertyToID("_DPT_ScatterVisible"),
            SourceID = Shader.PropertyToID("_DPT_ScatterSourceToWorld"), InverseID = Shader.PropertyToID("_DPT_ScatterWorldToSource"),
            PreviousID = Shader.PropertyToID("_DPT_ScatterPreviousSourceToWorld"), PreviousInverseID = Shader.PropertyToID("_DPT_ScatterPreviousWorldToSource");
        private readonly Dictionary<Material, Material> gpuMaterials = new();
        private readonly HashSet<Material> refreshedGpuMaterials = new();
        private readonly Vector4[] gpuPlanes = new Vector4[6];
        private ComputeShader gpuCull;
        private GraphicsBuffer emptyGpuPush;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly int PushesID = Shader.PropertyToID("_DPT_ScatterPushes"), ComputedInteractionID = Shader.PropertyToID("_DPT_ScatterComputedInteraction"), FarInteractionID = Shader.PropertyToID("_DPT_ScatterFarInteraction");
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly int PushStrideID = Shader.PropertyToID("_DPT_ScatterPushStride");
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly int FadeEnabledID = Shader.PropertyToID("_DPT_ScatterFadeEnabled");
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly int FadeFromDensityID = Shader.PropertyToID("_DPT_ScatterFadeFromDensity");
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly int FadeDensityID = Shader.PropertyToID("_DPT_ScatterFadeDensity");
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly int FadeRangeID = Shader.PropertyToID("_DPT_ScatterFadeRange");
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly int FadeSupportID = Shader.PropertyToID("_DPT_ScatterFadeSupport"), ScatterIndirectID = Shader.PropertyToID("_DPT_ScatterIndirect"),
            FadeCameraID = Shader.PropertyToID("_DPT_ScatterFadeCamera"), FadeDistancesID = Shader.PropertyToID("_DPT_ScatterFadeDistances"), FadeBoundsID = Shader.PropertyToID("_DPT_ScatterFadeBounds");
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly int CullPlanesID = Shader.PropertyToID("_Planes"), CullSourceToWorldID = Shader.PropertyToID("_SourceToWorld"),
            CullRadiusScaleID = Shader.PropertyToID("_RadiusScale"), CullCameraID = Shader.PropertyToID("_Camera"), CullDistancesID = Shader.PropertyToID("_Distances"),
            CullShadowsID = Shader.PropertyToID("_Shadows"), CullInteractionPaddingID = Shader.PropertyToID("_InteractionPadding"),
            CullShadowSettingsID = Shader.PropertyToID("_ShadowSettings"), CullCalculatePushID = Shader.PropertyToID("_CalculatePush"),
            CullPushStrideID = Shader.PropertyToID("_PushStride"), CullRootHeightsID = Shader.PropertyToID("_RootHeights"), CullPushesID = Shader.PropertyToID("_Pushes"),
            CullDensityID = Shader.PropertyToID("_Density"), CullCountID = Shader.PropertyToID("_Count"), CullHasNearID = Shader.PropertyToID("_HasNear"),
            CullHasFarID = Shader.PropertyToID("_HasFar"), CullInstancesID = Shader.PropertyToID("_Instances"), CullNearID = Shader.PropertyToID("_Near"),
            CullFarID = Shader.PropertyToID("_Far"), CullShadowNearID = Shader.PropertyToID("_ShadowNear"), CullShadowFarID = Shader.PropertyToID("_ShadowFar");
        private const double PushReleaseDelay = 10.0;
        private bool gpuPushFailed;
        private int gpuKernel;
        private int gpuSelectBlocksKernel = -1, gpuCullBlocksKernel = -1;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly int CullBlocksID = Shader.PropertyToID("_BlockBounds"),
            CullSelectedBlocksID = Shader.PropertyToID("_SelectedBlocks"),
            CullSelectedBlockIndicesID = Shader.PropertyToID("_SelectedBlockIndices"),
            CullBlockCountID = Shader.PropertyToID("_BlockCount");
        private bool gpuLoadAttempted;
        private bool gpuFailed;

        private bool GpuAvailable(Camera camera = null)
        {
            if (!gpuRendering || gpuFailed || shadows == ShadowCastingMode.TwoSided || !SystemInfo.supportsComputeShaders || !SystemInfo.supportsInstancing ||
                (camera != null && camera.stereoEnabled))
            {
                return false;
            }

            RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline;
            return pipeline != null && pipeline.GetType().FullName == "UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset";
        }
#if !UNITY_EDITOR
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
#endif
        private static readonly Dictionary<Material, (bool supported, double expires)> gpuSupportCache = new();
#endif
        private static bool GpuMaterialSupported(Material material)
        {
            if (material == null)
            {
                return false;
            }
#if UNITY_EDITOR
            return EvaluateGpuMaterial(material);
#else
            double now = Time.realtimeSinceStartupAsDouble;
            if (gpuSupportCache.TryGetValue(material, out var entry) && now < entry.expires)
            {
                return entry.supported;
            }

            if (gpuSupportCache.Count > 256)
            {
                gpuSupportCache.Clear();
            }

            bool supported = EvaluateGpuMaterial(material);
            gpuSupportCache[material] = (supported, now + 0.5);
            return supported;
#endif
        }
        private static bool EvaluateGpuMaterial(Material material)
        {
            return material.shader != null &&
            material.renderQueue <= (int)RenderQueue.GeometryLast &&
            material.HasProperty(ScatterIndirectID) && material.GetFloat(ScatterIndirectID) > 0.5f &&
            material.shader.keywordSpace.FindKeyword("PROCEDURAL_INSTANCING_ON").isValid;
        }

        private void ReleaseTileGpu(Tile tile)
        {
            CancelWork(tile.gpuWork);
            if (tile.gpuGroups != null)
            {
                foreach (GpuGroup group in tile.gpuGroups) { GpuGroupCount--; GpuBufferBytes -= group.StorageBytes + (group.pushes != null ? (long)group.pushes.count * 16 : 0); group.Dispose(); }
            }

            tile.gpuGroups = null; tile.gpuBatches = null;
            tile.gpuMotionMaterials = null;
        }
        private void ReleaseGpu()
        {
            ReleaseShadowMeshes();
            foreach (Tile tile in tiles)
            {
                ReleaseTileGpu(tile);
            }

            foreach (Material material in gpuMaterials.Values)
            {
                DestroyOwnedMaterial(material);
            }

            gpuMaterials.Clear(); refreshedGpuMaterials.Clear(); GpuGroupCount = 0; GpuBufferBytes = 0;
            emptyGpuPush?.Dispose(); emptyGpuPush = null;
        }
        private static void DestroyOwnedMaterial(Material material)
        {
            if (material == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(material);
            }
            else
            {
                DestroyImmediate(material);
            }
        }
        private void PruneGpuMaterials()
        {
            PruneShadowMeshes();
            HashSet<Material> alive = new();
            foreach (Tile tile in tiles)
            {
                foreach (Batch batch in tile.batches)
                {
                    if (batch.material != null)
                    {
                        _ = alive.Add(batch.material);
                    }
                }
            }

            List<Material> dead = new();
            foreach (KeyValuePair<Material, Material> pair in gpuMaterials)
            {
                if (pair.Key == null || !alive.Contains(pair.Key)) { DestroyOwnedMaterial(pair.Value); dead.Add(pair.Key); }
            }

            foreach (Material material in dead)
            {
                _ = gpuMaterials.Remove(material);
            }
        }

        private void PrepareTileGpu(Tile tile) { RunToCompletion(PrepareTileGpuRoutine(tile)); }
        private IEnumerator<object> PrepareTileGpuRoutine(Tile tile)
        {
            int workCursor = 0;
            if (tile.gpuGroups != null)
            {
                yield break;
            }

            tile.gpuGroups = new(); tile.gpuBatches = new();
            Dictionary<(Mesh near, Mesh far, Material material, int submesh, bool wind, int biome, bool staticScatter, float bend, float shadowDistance, float shadowDensity, DPT_ScatterProfile.ShadowMeshMode shadowMesh), List<Batch>> groups = new();
            foreach (Batch batch in tile.meshBatches)
            {
                if (YieldRuntimeWork(++workCursor))
                {
                    yield return null;
                }

                if (!BatchHasMeshes(batch) || !GpuMaterialSupported(batch.material))
                {
                    continue;
                }

                Mesh near = ResolveNearMesh(batch.variant, batch.windEnabled, batch.biomeID, variantSignatures), far = ResolveFarMesh(batch.variant, batch.windEnabled, batch.biomeID, variantSignatures);
                int submesh = ResolveSubmesh(batch.variant);
                if (!Valid(batch.variant, near, batch.material, submesh))
                {
                    near = null;
                }

                if (!Valid(batch.variant, far, batch.material, submesh))
                {
                    far = null;
                }

                if (near == null && far == null)
                {
                    continue;
                }

                DPT_ScatterProfile.ScatterDefinition definition = ParticleDefinitionAt(batch.definitionIndex);
                if (definition == null)
                {
                    continue;
                }

                (Mesh near, Mesh far, Material material, int submesh, bool windEnabled, int biomeID, bool staticScatter, float, float shadowDistance, float shadowDensity, DPT_ScatterProfile.ShadowMeshMode shadowMesh) key = (near, far, batch.material, submesh, batch.windEnabled, batch.biomeID, batch.staticScatter, InteractionDistance(batch), definition.shadowDistance, definition.shadowDensity, definition.shadowMesh);
                if (!groups.TryGetValue(key, out List<Batch> list))
                {
                    groups.Add(key, list = new());
                }

                list.Add(batch);
            }
            foreach (KeyValuePair<(Mesh near, Mesh far, Material material, int submesh, bool wind, int biome, bool staticScatter, float bend, float shadowDistance, float shadowDensity, DPT_ScatterProfile.ShadowMeshMode shadowMesh), List<Batch>> pair in groups)
            {
                (Mesh near, Mesh far, Material material, int submesh, bool wind, int biome, bool staticScatter, float bend, float shadowDistance, float shadowDensity, DPT_ScatterProfile.ShadowMeshMode shadowMesh) key = pair.Key;
                Mesh near = key.near, far = key.far;
                int submesh = key.submesh;
                if (tile.gpuLoadView && pair.Value.Count > 1)
                {
                    var nearest = new List<(Batch batch, float distance, int order)>(pair.Value.Count);
                    for (int b = 0; b < pair.Value.Count; b++)
                    {
                        if (YieldRuntimeWork(++workCursor)) yield return null;
                        nearest.Add((pair.Value[b], pair.Value[b].bounds.SqrDistance(tile.gpuLoadPosition), b));
                    }
                    nearest.Sort((a, b) => { int order = a.distance.CompareTo(b.distance); return order != 0 ? order : a.order.CompareTo(b.order); });
                    for (int b = 0; b < nearest.Count; b++) pair.Value[b] = nearest[b].batch;
                }
                GpuGroup group = new() { sourceMaterial = key.material, near = near, far = far, biome = key.biome, staticScatter = key.staticScatter, batches = pair.Value, currentSource = tile.matrix, previousSource = tile.matrix };
                foreach (Batch batch in pair.Value)
                {
                    group.count += batch.matrices.Length;
                }

                if (group.count == 0)
                {
                    continue;
                }

                int total = group.count;
                GpuInstance[] data = new GpuInstance[Mathf.Min(GpuUploadInstances, total)];
                Vector4[] blockData = group.count >= GpuSpatialMinimum ? new Vector4[GpuUploadInstances / GpuBlockSize] : null;
                Bounds meshBounds = near != null ? near.bounds : far.bounds;
                if (far != null)
                {
                    meshBounds.Encapsulate(far.bounds);
                }

                Matrix4x4 inverse = tile.matrix.inverse;
                float windPadding = key.wind ? Mathf.Max(0, profile.windBoundsPadding) * 2 * MaximumScale(inverse) : 0f;
                int index = 0, uploaded = 0, buffered = 0, bufferedBlocks = 0;
                Bounds blockBounds = default;
                bool attached = false;
                try
                {
                    AllocateGpuBuffers(group, near, far, submesh);
                    group.count = 0;
                    foreach (Batch batch in pair.Value)
                    {
                        foreach (Matrix4x4 matrix in batch.matrices)
                        {
                            if (YieldRuntimeWork(++workCursor))
                            {
                                yield return null;
                            }

                            Matrix4x4 local = inverse * matrix, localInverse = local.inverse;
                            Bounds sphereBounds = TransformBounds(meshBounds, local);
                            if (key.wind)
                            {
                                sphereBounds.Expand(windPadding);
                            }

                            float radius = sphereBounds.extents.magnitude;
                            uint random = DPT_ScatterSampling.Hash((uint)profile.seed ^ ((uint)group.biome * 16777619u));
                            random = DPT_ScatterSampling.Hash(random ^ (uint)BitConverter.SingleToInt32Bits(local.m03));
                            random = DPT_ScatterSampling.Hash(random ^ (uint)BitConverter.SingleToInt32Bits(local.m13));
                            random = DPT_ScatterSampling.Hash(random ^ (uint)BitConverter.SingleToInt32Bits(local.m23));
                            data[buffered++] = new GpuInstance
                            {
                                objectToSource0 = local.GetRow(0),
                                objectToSource1 = local.GetRow(1),
                                objectToSource2 = local.GetRow(2),
                                sourceToObject0 = localInverse.GetRow(0),
                                sourceToObject1 = localInverse.GetRow(1),
                                sourceToObject2 = localInverse.GetRow(2),
                                sphere = new Vector4(sphereBounds.center.x, sphereBounds.center.y, sphereBounds.center.z, radius),
                                random = new Vector4(DPT_ScatterSampling.Random01(ref random), DPT_ScatterSampling.Random01(ref random), 0, 0)
                            };
                            if (index == 0)
                            {
                                group.localBounds = sphereBounds;
                            }
                            else
                            {
                                group.localBounds.Encapsulate(sphereBounds);
                            }

                            if (blockData != null)
                            {
                                Bounds sphereCube = new(sphereBounds.center, Vector3.one * (radius * 2));
                                if (index % GpuBlockSize == 0)
                                {
                                    blockBounds = sphereCube;
                                }
                                else
                                {
                                    blockBounds.Encapsulate(sphereCube);
                                }

                                if (index % GpuBlockSize == GpuBlockSize - 1 || index == total - 1)
                                {
                                    blockData[bufferedBlocks++] = new Vector4(blockBounds.center.x, blockBounds.center.y, blockBounds.center.z, blockBounds.extents.magnitude + 0.001f);
                                }
                            }
                            index++;
                            if (buffered == data.Length || index == total)
                            {
                                int bytes = (buffered * GpuInstanceStride) + (bufferedBlocks * 16);
                                while (!TryAcquireRuntimeUpload(bytes))
                                {
                                    yield return null;
                                }

                                group.instances.SetData(data, 0, uploaded, buffered);
                                if (bufferedBlocks > 0)
                                {
                                    group.blocks.SetData(blockData, 0, uploaded / GpuBlockSize, bufferedBlocks);
                                }

                                uploaded += buffered; buffered = bufferedBlocks = 0;
                                group.count = uploaded;
                                if (!attached)
                                {
                                    tile.gpuGroups.Add(group);
                                    foreach (Batch member in pair.Value) _ = tile.gpuBatches.Add(member);
                                    GpuGroupCount++; GpuBufferBytes += group.StorageBytes;
                                    attached = true;
                                }
                                if (YieldRuntimeWork(0))
                                {
                                    yield return null;
                                }
                            }
                        }
                    }

                }
                finally
                {
                    if (!attached)
                    {
                        group.Dispose();
                    }
                }
            }
        }
        private void AllocateGpuBuffers(GpuGroup group, Mesh near, Mesh far, int submesh)
        {
            group.instances = new GraphicsBuffer(GraphicsBuffer.Target.Structured, group.count, GpuInstanceStride);
            if (group.count >= GpuSpatialMinimum)
            {
                int blocks = (group.count + GpuBlockSize - 1) / GpuBlockSize;
                group.blocks = new GraphicsBuffer(GraphicsBuffer.Target.Structured, blocks, 16);
                group.selectedBlocks = new GraphicsBuffer(GraphicsBuffer.Target.Append, blocks, 4);
                group.cullArgs = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 3, 4);
                group.cullArgs.SetData(new uint[] { 0, 1, 1 });
            }
            for (int i = 0; i < 4; i++)
            {
                group.visible[i] = new GraphicsBuffer(GraphicsBuffer.Target.Append, group.count, 4);
                group.args[i] = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 1, GraphicsBuffer.IndirectDrawIndexedArgs.size);
                Mesh mesh = (i & 1) == 0 ? near : far;
                group.args[i].SetData(new[]{new GraphicsBuffer.IndirectDrawIndexedArgs{indexCountPerInstance=mesh!=null?mesh.GetIndexCount(submesh):0,
                    startIndex=mesh!=null?mesh.GetIndexStart(submesh):0,baseVertexIndex=mesh!=null?mesh.GetBaseVertex(submesh):0}});
                group.properties[i] = new MaterialPropertyBlock(); group.properties[i].SetBuffer(InstancesID, group.instances); group.properties[i].SetBuffer(VisibleID, group.visible[i]);
                group.properties[i].SetBuffer(PushesID, emptyGpuPush);
                group.properties[i].SetFloat(ComputedInteractionID, 0);
                group.properties[i].SetFloat(FarInteractionID, (i & 1) != 0 ? 1 : 0);
                group.properties[i].SetFloat(PushStrideID, 1);
                if (group.staticScatter)
                {
                    group.properties[i].SetFloat(EnableDynamic, 0f);
                }
            }
        }

        private static float MaximumScale(Matrix4x4 m)
        {
            float x = m.GetColumn(0).sqrMagnitude, y = m.GetColumn(1).sqrMagnitude, z = m.GetColumn(2).sqrMagnitude;
            Vector3 a = m.GetColumn(0), b = m.GetColumn(1), c = m.GetColumn(2);
            return Mathf.Abs(Vector3.Dot(a, b)) + Mathf.Abs(Vector3.Dot(a, c)) + Mathf.Abs(Vector3.Dot(b, c)) < 0.00001f
                ? Mathf.Sqrt(Mathf.Max(x, Mathf.Max(y, z)))
                : Mathf.Sqrt(x + y + z);
        }
        private int GpuDrawPassMask(GpuGroup group, DPT_ScatterProfile.ScatterDefinition definition)
        {
            float width = Mathf.Max(0, profile.lodTransitionDistance);
            float farStart = profile.lodDistance - (width > 0.0001f ? width * 0.5f : 0);
            bool near = group.near != null;
            bool far = group.far != null && (!near || profile.maximumDistance >= farStart);
            int mask = shadows == ShadowCastingMode.ShadowsOnly ? 0 : (near ? 1 : 0) | (far ? 2 : 0);
            if (shadows != ShadowCastingMode.Off && definition.shadowDensity > 0)
            {
                bool distantShadows = definition.shadowMesh == DPT_ScatterProfile.ShadowMeshMode.DistantMesh && group.far != null;
                if (near && !distantShadows)
                {
                    mask |= 4;
                }

                if (far || distantShadows)
                {
                    mask |= 8;
                }
            }
            return mask;
        }

        private bool DirectCullCoversGroup(Bounds bounds, Vector3 cameraPosition, bool cast,
            DPT_ScatterProfile.ScatterDefinition definition)
        {
            Vector3 delta = bounds.center - cameraPosition;
            Vector3 farthest = new Vector3(Mathf.Abs(delta.x), Mathf.Abs(delta.y), Mathf.Abs(delta.z)) + bounds.extents;
            if (farthest.sqrMagnitude > profile.maximumDistance * profile.maximumDistance) return false;
            float shadowRange = definition.shadowDistance > 0 ? Mathf.Min(profile.maximumDistance, definition.shadowDistance) : profile.maximumDistance;
            if (cast && definition.shadowDensity > 0 && farthest.sqrMagnitude <= shadowRange * shadowRange) return true;
            foreach (Plane plane in planes)
            {
                Vector3 normal = plane.normal, extents = bounds.extents;
                float radius = Mathf.Abs(normal.x) * extents.x + Mathf.Abs(normal.y) * extents.y + Mathf.Abs(normal.z) * extents.z;
                if (plane.GetDistanceToPoint(bounds.center) < radius) return false;
            }
            return true;
        }

        private struct GpuDrawContext
        {
            internal ComputeShader interactorShader;
            internal int interactorCount;
        }

        private void AgeUnusedPush(GpuGroup group, double now)
        {
            if (group.pushes == null) return;
            if (group.pushUnusedSince < 0) { group.pushUnusedSince = now; return; }
            if (now - group.pushUnusedSince < PushReleaseDelay) return;
            GpuBufferBytes -= (long)group.pushes.count * 16;
            group.pushes.Dispose(); group.pushes = null;
            group.pushUnusedSince = -1; group.computedPush = false;
            foreach (MaterialPropertyBlock properties in group.properties)
            {
                properties.SetFloat(ComputedInteractionID, 0);
                properties.SetBuffer(PushesID, emptyGpuPush);
            }
        }

        private static Matrix4x4 PreviousSourceInverse(Tile tile, Matrix4x4 matrix)
        {
            if (tile.gpuSourceCached && tile.gpuSourceMatrix.Equals(matrix)) return tile.gpuSourceInverse;
            if (!tile.gpuPreviousCached || !tile.gpuPreviousMatrix.Equals(matrix))
            {
                tile.gpuPreviousMatrix = matrix;
                tile.gpuPreviousInverse = matrix.inverse;
                tile.gpuPreviousCached = true;
            }
            return tile.gpuPreviousInverse;
        }

        private int DrawTileGpu(Tile tile, Camera camera, ref GpuDrawContext context)
        {
            if (gpuFailed)
            {
                return 0;
            }

            try
            {
                if (!gpuLoadAttempted)
                {
                    gpuCull = Resources.Load<ComputeShader>("DPT_ScatterCull"); gpuLoadAttempted = true;
                    if (gpuCull == null || !gpuCull.HasKernel("Cull"))
                    {
                        throw new InvalidOperationException("The scatter culling kernel is missing or did not compile.");
                    }

                    gpuKernel = gpuCull.FindKernel("Cull");
                    if (!gpuCull.IsSupported(gpuKernel))
                    {
                        throw new InvalidOperationException("The scatter culling kernel is unsupported on this graphics device.");
                    }

                    if (gpuCull.HasKernel("SelectBlocks") && gpuCull.HasKernel("CullBlocks"))
                    {
                        int select = gpuCull.FindKernel("SelectBlocks"), cull = gpuCull.FindKernel("CullBlocks");
                        if (gpuCull.IsSupported(select) && gpuCull.IsSupported(cull))
                        { gpuSelectBlocksKernel = select; gpuCullBlocksKernel = cull; }
                    }
                }
#if UNITY_EDITOR
                if (!Application.isPlaying && (gpuCull == null || !gpuCull.HasKernel("Cull") || !gpuCull.IsSupported(gpuKernel)))
                {
                    throw new InvalidOperationException("The scatter culling kernel did not compile or is unsupported on this graphics device.");
                }
#endif
                emptyGpuPush ??= new GraphicsBuffer(GraphicsBuffer.Target.Structured, 1, 16);
                if (Application.isPlaying)
                {
                    if (tile.gpuGroups == null && tile.gpuWork == null)
                    {
                        tile.gpuLoadPosition = camera.transform.position; tile.gpuLoadView = true;
                        tile.gpuWork = QueueRuntimeWork(RuntimeWorkKind.Gpu, PrepareTileGpuRoutine(tile), tile);
                    }
                }
                else
                {
                    PrepareTileGpu(tile);
                }
            }
            catch (Exception error)
            {
                ReleaseGpu(); gpuFailed = true;
                Debug.LogWarning("GPU scatter is unavailable; using CPU instancing. " + error.Message, this);
                return 0;
            }
            if (tile.gpuGroups == null)
            {
                return 0;
            }

            Matrix4x4 source = tile.source.transform.localToWorldMatrix;
            if (!tile.gpuSourceCached || !tile.gpuSourceMatrix.Equals(source))
            {
                tile.gpuSourceMatrix = source; tile.gpuSourceInverse = source.inverse;
                tile.gpuSourceScale = MaximumScale(source); tile.gpuSourceCached = true;
            }
            Matrix4x4 inverse = tile.gpuSourceInverse;
            float sourceScale = tile.gpuSourceScale;
            Vector3 cameraPosition = camera.transform.position;
            Vector4 distances = new(profile.maximumDistance, profile.lodDistance, Mathf.Max(0, profile.lodTransitionDistance), Mathf.Clamp01(profile.farDensity));
            gpuCull.SetVectorArray(CullPlanesID, gpuPlanes); gpuCull.SetMatrix(CullSourceToWorldID, source);
            gpuCull.SetFloat(CullRadiusScaleID, sourceScale); gpuCull.SetVector(CullCameraID, cameraPosition);
            gpuCull.SetVector(CullDistancesID, distances);
            bool cast = shadows != ShadowCastingMode.Off;
            gpuCull.SetInt(CullShadowsID, cast ? 1 : 0);
            int calls = 0;
            double now = Time.realtimeSinceStartupAsDouble;
            foreach (GpuGroup group in tile.gpuGroups)
            {
                bool supported = GpuMaterialSupported(group.sourceMaterial);
                if (supported != group.supported)
                {
                    foreach (Batch batch in group.batches)
                    {
                        _ = supported ? tile.gpuBatches.Add(batch) : tile.gpuBatches.Remove(batch);
                    }
                    group.supported = supported;
                }
                if (!supported)
                {
                    AgeUnusedPush(group, now);
                    continue;
                }

                DPT_ScatterProfile.ScatterDefinition definition = ParticleDefinitionAt(group.batches[0].definitionIndex);
                if (definition == null)
                {
                    continue;
                }

                int passMask = GpuDrawPassMask(group, definition);
                if (passMask == 0)
                {
                    AgeUnusedPush(group, now);
                    continue;
                }

                float interactionDistance = InteractionDistance(group.batches[0]);
                Bounds bounds = TransformBounds(group.localBounds, source);
                bounds.Expand(interactionDistance * 2);
                if (bounds.SqrDistance(cameraPosition) > profile.maximumDistance * profile.maximumDistance ||
                    (!cast && !GeometryUtility.TestPlanesAABB(planes, bounds)))
                {
                    AgeUnusedPush(group, now);
                    continue;
                }
                (Material material, int biome) densityKey = (material: tile.renderer.sharedMaterial, group.biome);
                if (!drawDensities.TryGetValue(densityKey, out float density)) { density = LiveScatterDensity(densityKey.material, densityKey.biome); drawDensities.Add(densityKey, density); }
                if (group.staticScatter)
                {
                    density = 1f;
                }
                bool fadeSupported = group.sourceMaterial.HasProperty(FadeSupportID) &&
                    group.sourceMaterial.GetFloat(FadeSupportID) > 0.5f;
                bool liveFade = profile.fadeLiveScatter && !group.staticScatter && fadeSupported;
                float fadeRange = Mathf.Clamp(profile.liveScatterFadeRange, 0.01f, 1f);
                float visibleDensity = Mathf.Clamp01(density);
                float activeFadeRange = Mathf.Min(fadeRange, Mathf.Min(visibleDensity, 1f - visibleDensity));
                float cullDensity = liveFade
                    ? Mathf.Clamp01(visibleDensity + activeFadeRange)
                    : visibleDensity;
                if (visibleDensity <= 0f)
                {
                    AgeUnusedPush(group, now);
                    continue;
                }

                if (interactionDistance > 0 && context.interactorShader != gpuCull)
                {
                    context.interactorCount = DPT_PlayerSurfaceEffects.UploadToCompute(gpuCull, camera);
                    context.interactorShader = gpuCull;
                }
                int interactorCount = interactionDistance > 0 ? context.interactorCount : 0;
                int vertexCount = Mathf.Max(group.near != null ? group.near.vertexCount : 0, group.far != null ? group.far.vertexCount : 0);
                bool calculatePush = interactionDistance > 0 && !gpuPushFailed && vertexCount >= 64 &&
                    interactorCount >= (group.computedPush ? 3 : 4);
                bool rebindPush = false;
                if (calculatePush)
                {
                    group.pushUnusedSince = -1;
                    if (group.pushes == null)
                    {
                        group.pushStride = group.near != null && group.far != null && group.near.bounds.min.y != group.far.bounds.min.y ? 2 : 1;
                        try
                        {
                            group.pushes = new GraphicsBuffer(GraphicsBuffer.Target.Structured, group.instances.count * group.pushStride, 16);
                            GpuBufferBytes += (long)group.pushes.count * 16;
                        }
                        catch (Exception error)
                        {
                            group.pushes = null; calculatePush = false; gpuPushFailed = true;
                            Debug.LogWarning("GPU scatter push buffers are unavailable; using per-vertex interaction. " + error.Message, this);
                        }
                    }
                }
                else if (group.pushes != null)
                {
                    if (group.pushUnusedSince < 0)
                    {
                        group.pushUnusedSince = now;
                    }
                    else if (now - group.pushUnusedSince >= PushReleaseDelay)
                    {
                        GpuBufferBytes -= (long)group.pushes.count * 16; group.pushes.Dispose(); group.pushes = null;
                        group.pushUnusedSince = -1; rebindPush = true;
                    }
                }
                if (rebindPush || group.computedPush != calculatePush)
                {
                    group.computedPush = calculatePush;
                    foreach (MaterialPropertyBlock properties in group.properties)
                    {
                        properties.SetFloat(ComputedInteractionID, calculatePush ? 1 : 0);
                        properties.SetFloat(PushStrideID, Mathf.Max(1, group.pushStride));
                        properties.SetBuffer(PushesID, group.pushes ?? emptyGpuPush);
                    }
                }
                Material material = group.sourceMaterial;
                if (!material.enableInstancing)
                {
                    if (!gpuMaterials.TryGetValue(group.sourceMaterial, out material) || material == null || material.shader != group.sourceMaterial.shader)
                    {
                        if (material != null)
                        {
                            DestroyOwnedMaterial(material);
                        }

                        gpuMaterials[group.sourceMaterial] = material = new Material(group.sourceMaterial) { name = group.sourceMaterial.name + " (GPU Scatter)", hideFlags = HideFlags.HideAndDontSave };
                    }
                    if (refreshedGpuMaterials.Add(group.sourceMaterial))
                    {
                        material.CopyPropertiesFromMaterial(group.sourceMaterial);
                        material.enableInstancing = true;
                    }
                }
                gpuCull.SetFloat(CullInteractionPaddingID, interactionDistance);
                gpuCull.SetVector(CullShadowSettingsID, new Vector4(definition.shadowDistance > 0 ? Mathf.Min(profile.maximumDistance, definition.shadowDistance) : profile.maximumDistance,
                    Mathf.Clamp01(definition.shadowDensity), definition.shadowMesh == DPT_ScatterProfile.ShadowMeshMode.DistantMesh ? 1 : 0, 0));
                gpuCull.SetInt(CullCalculatePushID, calculatePush ? 1 : 0);
                if (calculatePush)
                {
                    gpuCull.SetInt(CullPushStrideID, Mathf.Max(1, group.pushStride));
                    gpuCull.SetVector(CullRootHeightsID, new Vector4(group.near != null ? group.near.bounds.min.y : 0, group.far != null ? group.far.bounds.min.y : 0, 0, 0));
                }
                bool spatial = group.count >= GpuSpatialMinimum && group.blocks != null && gpuSelectBlocksKernel >= 0 && gpuCullBlocksKernel >= 0 &&
                    !DirectCullCoversGroup(bounds, cameraPosition, cast, definition);
                int kernel = spatial ? gpuCullBlocksKernel : gpuKernel;
                gpuCull.SetBuffer(kernel, CullPushesID, group.pushes ?? emptyGpuPush);
                gpuCull.SetFloat(CullDensityID, cullDensity); gpuCull.SetInt(CullCountID, group.count); gpuCull.SetInt(CullHasNearID, group.near != null ? 1 : 0); gpuCull.SetInt(CullHasFarID, group.far != null ? 1 : 0);
                gpuCull.SetBuffer(kernel, CullInstancesID, group.instances);
                for (int i = 0; i < 4; i++)
                {
                    group.visible[i].SetCounterValue(0);
                }

                gpuCull.SetBuffer(kernel, CullNearID, group.visible[0]); gpuCull.SetBuffer(kernel, CullFarID, group.visible[1]);
                gpuCull.SetBuffer(kernel, CullShadowNearID, group.visible[2]); gpuCull.SetBuffer(kernel, CullShadowFarID, group.visible[3]);
                if (spatial)
                {
                    group.selectedBlocks.SetCounterValue(0);
                    int activeBlocks = (group.count + GpuBlockSize - 1) / GpuBlockSize;
                    gpuCull.SetInt(CullBlockCountID, activeBlocks);
                    gpuCull.SetBuffer(gpuSelectBlocksKernel, CullBlocksID, group.blocks);
                    gpuCull.SetBuffer(gpuSelectBlocksKernel, CullSelectedBlocksID, group.selectedBlocks);
                    gpuCull.Dispatch(gpuSelectBlocksKernel, (activeBlocks + 127) / 128, 1, 1);
                    GraphicsBuffer.CopyCount(group.selectedBlocks, group.cullArgs, 0);
                    gpuCull.SetBuffer(kernel, CullSelectedBlockIndicesID, group.selectedBlocks);
                    gpuCull.DispatchIndirect(kernel, group.cullArgs);
                }
                else
                {
                    gpuCull.Dispatch(kernel, (group.count + 127) / 128, 1, 1);
                }
#if UNITY_EDITOR
                if (editorRenderRecording)
                {
                    RecordEditorGpuCull(tile, group);
                }
#endif
                if (group.motionFrame != Time.frameCount)
                {
                    group.previousSource = group.currentSource; group.currentSource = source;
                    group.previousInverse = PreviousSourceInverse(tile, group.previousSource); group.motionFrame = Time.frameCount;
                }
                Vector4 fadeBounds = new(sourceScale, interactionDistance, 0, 0);
                for (int i = 0; i < 4; i++)
                {
                    if ((passMask & (1 << i)) == 0)
                    {
                        continue;
                    }

                    Mesh mesh = (i & 1) == 0 ? group.near : group.far; if (mesh == null)
                    {
                        continue;
                    }

                    GraphicsBuffer.CopyCount(group.visible[i], group.args[i], sizeof(uint));
                    MaterialPropertyBlock properties = group.properties[i]; properties.SetMatrix(SourceID, source); properties.SetMatrix(InverseID, inverse);
                    properties.SetFloat(FadeEnabledID, liveFade ? 1f : 0f);
                    properties.SetFloat(FadeFromDensityID, liveFade ? 1f : 0f);
                    properties.SetFloat(FadeDensityID, visibleDensity);
                    properties.SetFloat(FadeRangeID, fadeRange);
                    properties.SetVector(FadeCameraID, cameraPosition);
                    properties.SetVector(FadeDistancesID, distances);
                    properties.SetVector(FadeBoundsID, fadeBounds);
                    InteractionProperties(properties, group.batches[0], mesh);
                    WindProperties(properties, group.batches[0]);
                    properties.SetMatrix(PreviousID, group.previousSource); properties.SetMatrix(PreviousInverseID, group.previousInverse);
                    RenderParams parameters = new(material)
                    {
                        camera = camera,
                        worldBounds = bounds,
                        layer = tile.source.gameObject.layer,
                        renderingLayerMask = tile.renderer.renderingLayerMask,
                        shadowCastingMode = i >= 2 ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.Off,
                        receiveShadows = receiveShadows,
                        lightProbeUsage = LightProbeUsage.Off,
                        matProps = properties
                    };
                    Graphics.RenderMeshIndirect(parameters, mesh, group.args[i]); calls++;
#if UNITY_EDITOR
                    if (editorRenderRecording)
                    {
                        RecordEditorGpuDraw(tile, group, i, material);
                    }
#endif
                }
            }
            return calls;
        }

        private static bool MatrixClose(Matrix4x4 a, Matrix4x4 b)
        { for (int i = 0; i < 16; i++) { if (Mathf.Abs(a[i] - b[i]) > 0.0001f) { return false; } } return true; }
        private bool CanFollowMotion(Tile tile)
        {
            if (!followTerrainMotion || !GpuAvailable() || tile.batches.Count == 0)
            {
                return false;
            }

            if (tile.gpuMotionMaterials == null)
            {
                tile.gpuMotionMaterials = new();
                foreach (Batch batch in tile.batches)
                {
                    if (!tile.gpuMotionMaterials.Contains(batch.material))
                    {
                        tile.gpuMotionMaterials.Add(batch.material);
                    }
                }
            }
            foreach (Material material in tile.gpuMotionMaterials)
            {
                if (!GpuMaterialSupported(material))
                {
                    return false;
                }
            }

            Matrix4x4 delta = tile.source.transform.localToWorldMatrix * tile.matrix.inverse;
            Vector3 x = delta.GetColumn(0), y = delta.GetColumn(1), z = delta.GetColumn(2);
            if (Mathf.Abs(x.sqrMagnitude - 1) > 0.0001f || Mathf.Abs(y.sqrMagnitude - 1) > 0.0001f || Mathf.Abs(z.sqrMagnitude - 1) > 0.0001f ||
                Mathf.Abs(Vector3.Dot(x, y)) + Mathf.Abs(Vector3.Dot(x, z)) + Mathf.Abs(Vector3.Dot(y, z)) > 0.0001f)
            {
                return false;
            }

            Transform root = terrainRoot != null ? terrainRoot : transform, reference = upReference != null ? upReference : root;
            return (slopeUp == UpMode.WorldUp || MatrixClose(tile.referenceRelative, tile.source.transform.worldToLocalMatrix * reference.localToWorldMatrix)) && (!HasMinimumSpacing() || MatrixClose(tile.rootRelative, root.worldToLocalMatrix * tile.source.transform.localToWorldMatrix));
        }
        private void RebaseSpacingPlacements() { RunToCompletion(RebaseSpacingRoutine()); }
        private IEnumerator<object> RebaseSpacingRoutine(List<Tile> spacingTiles = null)
        {
            foreach (Tile tile in spacingTiles ?? tiles)
            {
                if (tile.source == null || tile.spacingPlacements == null || tile.matrix == tile.source.transform.localToWorldMatrix)
                {
                    continue;
                }

                Matrix4x4 current = tile.source.transform.localToWorldMatrix, delta = current * tile.matrix.inverse;
                for (int i = 0; i < tile.spacingPlacements.Count; i++)
                {
                    if (YieldRuntimeWork(0))
                    {
                        yield return null;
                    }

                    PendingInstance p = tile.spacingPlacements[i];
                    tile.spacingPlacements[i] = new PendingInstance(p.cell, p.variant, p.material, p.windEnabled, p.biomeID, delta * p.matrix, p.triangle, p.definition);
                }
                tile.matrix = current; tile.forceFull = true;
            }
        }
    }
}
