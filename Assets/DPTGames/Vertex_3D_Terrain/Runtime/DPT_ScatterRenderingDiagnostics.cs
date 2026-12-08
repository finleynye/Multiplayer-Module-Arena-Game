#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DPT.Vertex3DTerrain
{
    public partial class DPT_ScatterRenderer
    {
        [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
        public enum EditorRenderOperation { Culling, NearMesh, FarMesh, NearShadows, FarShadows }

        [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
        public struct EditorRenderRow
        {
            public MeshFilter source;
            public Mesh mesh;
            public Material material;
            public string sourceName, scatterName, meshName, materialName;
            public int biome;
            public bool gpu, instancesKnown;
            public EditorRenderOperation operation;
            public int submissions, emptySubmissions;
            public long instances;
        }

        [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
        public struct EditorSceneRenderState
        {
            public int renderers, sources, gpuGroups, queuedJobs, preparingRenderers, preparingGpuSources;
            public long placements, gpuBufferBytes;
            public bool preparationPending;

            public override readonly string ToString() =>
                $"Scene scatter: {renderers:N0} active renderers, {sources:N0} sources, {placements:N0} stored placements, {gpuGroups:N0} GPU groups. " +
                $"Tracked GPU scatter buffers: {gpuBufferBytes / (1024d * 1024d):N1} MiB. " +
                (preparationPending ? $"Preparation pending: {queuedJobs:N0} queued/active jobs, {preparingRenderers:N0} renderers awaiting placement/spacing, {preparingGpuSources:N0} sources preparing GPU data."
                    : "Scatter preparation complete at capture.");
        }

        private static EditorSceneRenderState CaptureEditorSceneState()
        {
            var state = new EditorSceneRenderState { queuedJobs = runtimeQueue.Count, preparationPending = HasPendingRuntimeWork };
            foreach (DPT_ScatterRenderer renderer in s_ActiveRenderers)
            {
                if (renderer == null || !renderer.isActiveAndEnabled || renderer.profile == null) continue;
                state.renderers++; state.sources += renderer.TileCount;
                state.placements += renderer.InstanceCount; state.gpuGroups += renderer.GpuGroupCount;
                state.gpuBufferBytes += renderer.GpuBufferBytes;
                if (renderer.PlacementPending) state.preparingRenderers++;
                foreach (Tile tile in renderer.tiles) if (tile.gpuWork != null) state.preparingGpuSources++;
            }
            return state;
        }

        private List<EditorRenderRow> editorRenderRows;
        private Dictionary<(MeshFilter, string, int, Mesh, Material, bool, EditorRenderOperation), int> editorRenderRowIndices;
        private Dictionary<GpuGroup, string> editorRenderGroupNames;
        private List<int> editorRenderCounterRows;
        private GraphicsBuffer editorRenderCounters;
        private AsyncGPUReadbackRequest editorRenderReadback;
        private bool editorRenderArmed, editorRenderRecording, editorRenderReading;
        private Camera editorRenderRequestedCamera;
        private Tile editorRenderTile;
        private int editorRenderVersion;

        public IReadOnlyList<EditorRenderRow> EditorRenderingRows => editorRenderRows;
        public Camera EditorRenderingCamera { get; private set; }
        public EditorSceneRenderState EditorRenderingSceneState { get; private set; }
        public int EditorRenderingFrame { get; private set; } = -1;
        public bool EditorRenderingPending => editorRenderArmed || editorRenderReading;
        public string EditorRenderingStatus { get; private set; }

        public bool RequestEditorRenderingCapture(Camera camera = null)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || editorRenderReading) return false;
            editorRenderRequestedCamera = camera;
            editorRenderArmed = true;
            EditorRenderingStatus = "Waiting for the Game camera. Turn off Frame Debugger while capturing.";
            return true;
        }

        private void BeginEditorRenderingCapture(Camera camera, bool submit)
        {
            editorRenderRecording = false;
            if (!editorRenderArmed || !submit || camera.cameraType != CameraType.Game ||
                (editorRenderRequestedCamera != null && camera != editorRenderRequestedCamera)) return;
            editorRenderArmed = false;
            editorRenderVersion++;
            editorRenderCounters?.Dispose(); editorRenderCounters = null;
            editorRenderRows ??= new(); editorRenderRows.Clear();
            editorRenderRowIndices ??= new(); editorRenderRowIndices.Clear();
            editorRenderGroupNames ??= new(); editorRenderGroupNames.Clear();
            editorRenderCounterRows ??= new(); editorRenderCounterRows.Clear();
            EditorRenderingCamera = camera;
            EditorRenderingFrame = Time.frameCount;
            EditorRenderingStatus = "Captured scatter submissions.";
            editorRenderRecording = true;
            if (GpuGroupCount > 0 && SystemInfo.supportsAsyncGPUReadback)
            {
                try { editorRenderCounters = new GraphicsBuffer(GraphicsBuffer.Target.Raw, checked(GpuGroupCount * 4), sizeof(uint)); }
                catch (Exception) { EditorRenderingStatus = "Captured submissions; GPU instance counts are unavailable."; }
            }
        }

        private string EditorGroupName(GpuGroup group)
        {
            if (editorRenderGroupNames.TryGetValue(group, out string name)) return name;
            var seen = new HashSet<int>();
            foreach (Batch batch in group.batches)
            {
                if (!seen.Add(batch.definitionIndex)) continue;
                string next = ParticleDefinitionAt(batch.definitionIndex)?.name ?? "Scatter";
                name = name == null ? next : name + ", " + next;
            }
            editorRenderGroupNames.Add(group, name);
            return name;
        }

        private int AddEditorRenderRow(Tile tile, string name, int biome, Mesh mesh, Material material,
            bool gpu, EditorRenderOperation operation, long instances, bool known)
        {
            var key = (tile.source, name, biome, mesh, material, gpu, operation);
            if (!editorRenderRowIndices.TryGetValue(key, out int index))
            {
                index = editorRenderRows.Count;
                editorRenderRowIndices.Add(key, index);
                editorRenderRows.Add(new EditorRenderRow {
                    source = tile.source, sourceName = tile.source.name, scatterName = name, biome = biome,
                    mesh = mesh, meshName = mesh != null ? mesh.name : string.Empty,
                    material = material, materialName = material != null ? material.name : string.Empty,
                    gpu = gpu, operation = operation, instancesKnown = known
                });
            }
            EditorRenderRow row = editorRenderRows[index];
            row.submissions++; row.instances += instances; row.instancesKnown &= known;
            editorRenderRows[index] = row;
            return index;
        }

        private void RecordEditorGpuCull(Tile tile, GpuGroup group)
        {
            if (!editorRenderRecording) return;
            AddEditorRenderRow(tile, EditorGroupName(group), group.biome, null, group.sourceMaterial,
                true, EditorRenderOperation.Culling, group.count, true);
        }

        private void RecordEditorGpuDraw(Tile tile, GpuGroup group, int pass, Material material)
        {
            if (!editorRenderRecording) return;
            Mesh mesh = (pass & 1) == 0 ? group.near : group.far;
            int index = AddEditorRenderRow(tile, EditorGroupName(group), group.biome, mesh, material,
                true, (EditorRenderOperation)(pass + 1), 0, false);
            if (editorRenderCounters == null || editorRenderCounterRows.Count >= editorRenderCounters.count) return;
            try
            {
                GraphicsBuffer.CopyCount(group.visible[pass], editorRenderCounters, editorRenderCounterRows.Count * sizeof(uint));
                editorRenderCounterRows.Add(index);
            }
            catch (Exception) { EditorRenderingStatus = "Captured submissions; some GPU instance counts are unavailable."; }
        }

        private void RecordEditorCpuDraw(Batch batch, Mesh mesh, Material material, bool far, bool shadow, int count)
        {
            if (!editorRenderRecording) return;
            var operation = shadow ? (far ? EditorRenderOperation.FarShadows : EditorRenderOperation.NearShadows)
                : (far ? EditorRenderOperation.FarMesh : EditorRenderOperation.NearMesh);
            AddEditorRenderRow(editorRenderTile, ParticleDefinitionAt(batch.definitionIndex)?.name ?? "Scatter",
                batch.biomeID, mesh, material, false, operation, count, true);
        }

        private void EndEditorRenderingCapture()
        {
            if (!editorRenderRecording) return;
            editorRenderRecording = false; editorRenderTile = null;
            editorRenderGroupNames?.Clear(); editorRenderRowIndices?.Clear(); editorRenderRequestedCamera = null;
            EditorRenderingSceneState = CaptureEditorSceneState();
            if (editorRenderCounters == null) { editorRenderCounterRows?.Clear(); return; }
            GraphicsBuffer buffer = editorRenderCounters;
            int[] indices = editorRenderCounterRows.ToArray(); editorRenderCounterRows.Clear();
            if (indices.Length == 0) { buffer.Dispose(); editorRenderCounters = null; return; }
            int version = editorRenderVersion;
            editorRenderReading = true;
            EditorRenderingStatus = "Reading GPU instance counts.";
            try
            {
                editorRenderReadback = AsyncGPUReadback.Request(buffer, indices.Length * sizeof(uint), 0, request =>
                {
                    try
                    {
                        if (this == null || version != editorRenderVersion) return;
                        editorRenderReading = false;
                        if (request.hasError) { EditorRenderingStatus = "Captured submissions; GPU instance counts are unavailable."; return; }
                        var counts = request.GetData<uint>();
                        var readsPerRow = new int[editorRenderRows.Count];
                        for (int i = 0; i < indices.Length; i++)
                        {
                            EditorRenderRow row = editorRenderRows[indices[i]];
                            row.instances += counts[i]; readsPerRow[indices[i]]++;
                            if (counts[i] == 0) row.emptySubmissions++;
                            editorRenderRows[indices[i]] = row;
                        }
                        bool complete = true;
                        for (int i = 0; i < editorRenderRows.Count; i++)
                        {
                            EditorRenderRow row = editorRenderRows[i];
                            if (!row.gpu || row.operation == EditorRenderOperation.Culling) continue;
                            row.instancesKnown = readsPerRow[i] == row.submissions;
                            complete &= row.instancesKnown; editorRenderRows[i] = row;
                        }
                        EditorRenderingStatus = complete ? "Captured scatter submissions and GPU instance counts."
                            : "Captured submissions; some GPU instance counts are unavailable.";
                    }
                    finally
                    {
                        buffer.Dispose();
                        if (this != null && ReferenceEquals(editorRenderCounters, buffer)) editorRenderCounters = null;
                    }
                });
            }
            catch (Exception)
            {
                editorRenderReading = false; buffer.Dispose(); editorRenderCounters = null;
                EditorRenderingStatus = "Captured submissions; GPU instance counts are unavailable.";
            }
        }

        private void CancelEditorRenderingCapture()
        {
            editorRenderVersion++; editorRenderArmed = false; editorRenderRecording = false;
            if (editorRenderReading && !editorRenderReadback.done) editorRenderReadback.WaitForCompletion();
            editorRenderCounters?.Dispose(); editorRenderCounters = null;
            editorRenderReading = false; editorRenderTile = null;
            editorRenderGroupNames?.Clear(); editorRenderRowIndices?.Clear(); editorRenderCounterRows?.Clear();
            editorRenderRows?.Clear(); editorRenderRequestedCamera = null; EditorRenderingCamera = null;
            EditorRenderingFrame = -1;
        }
    }
}
#endif
