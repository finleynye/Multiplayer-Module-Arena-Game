using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DPT.Vertex3DTerrain
{
    public partial class DPT_ScatterRenderer
    {
        private readonly Dictionary<Mesh, Mesh> twoSidedShadowMeshes = new();
        private void ReleaseShadowMeshes()
        {
            foreach (var mesh in twoSidedShadowMeshes.Values) DestroyTransientMesh(mesh);
            twoSidedShadowMeshes.Clear();
        }
        private void PruneShadowMeshes()
        {
            if (twoSidedShadowMeshes.Count == 0) return;
            if (shadows != ShadowCastingMode.TwoSided) { ReleaseShadowMeshes(); return; }
            var alive = new HashSet<Mesh>();
            var seen = new HashSet<(DPT_ScatterProfile.Variant, bool, int)>();
            foreach (Tile tile in tiles)
            {
                foreach (Batch batch in tile.batches)
                {
                    var variant = batch.variant;
                    int biome = Mathf.Clamp(batch.biomeID, 0, 255);
                    if (variant == null || !seen.Add((variant, batch.windEnabled, biome))) continue;
                    if (variant.meshSource == DPT_ScatterProfile.ScatterMeshSource.BuiltInPreset)
                    {
                        if (s_BuiltInVariantMeshCache.TryGetValue((variant, batch.windEnabled, biome), out var cached))
                        { alive.Add(cached.nearMesh); alive.Add(cached.farMesh); }
                    }
                    else if (batch.windEnabled)
                    {
                        if (variant.mesh != null && s_CustomConfiguredMeshCache.TryGetValue((variant.mesh, true, biome), out var near)) alive.Add(near);
                        if (variant.farMesh != null && s_CustomConfiguredMeshCache.TryGetValue((variant.farMesh, true, biome), out var far)) alive.Add(far);
                    }
                    else { alive.Add(variant.mesh); alive.Add(variant.farMesh); }
                }
            }
            var dead = new List<Mesh>();
            foreach (var pair in twoSidedShadowMeshes)
            {
                if (pair.Key != null && alive.Contains(pair.Key)) continue;
                DestroyTransientMesh(pair.Value); dead.Add(pair.Key);
            }
            foreach (Mesh source in dead) twoSidedShadowMeshes.Remove(source);
        }
        private Mesh ShadowMesh(Mesh source)
        {
            if (shadows != ShadowCastingMode.TwoSided) return source;
            if (twoSidedShadowMeshes.TryGetValue(source, out var cached) && cached != null) return cached;
            var mesh = Object.Instantiate(source); mesh.name = source.name + " Two Sided Shadows"; mesh.hideFlags = HideFlags.HideAndDontSave;
            for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
            {
                if (mesh.GetTopology(submesh) != MeshTopology.Triangles) continue;
                var sourceIndices = mesh.GetIndices(submesh); var indices = new int[sourceIndices.Length * 2];
                System.Array.Copy(sourceIndices, indices, sourceIndices.Length);
                for (int i = 0; i < sourceIndices.Length; i += 3)
                { indices[sourceIndices.Length + i] = sourceIndices[i]; indices[sourceIndices.Length + i + 1] = sourceIndices[i + 2]; indices[sourceIndices.Length + i + 2] = sourceIndices[i + 1]; }
                mesh.SetIndices(indices, MeshTopology.Triangles, submesh, false);
            }
            twoSidedShadowMeshes[source] = mesh; return mesh;
        }

        private int DrawBatchShadows(Batch batch, Mesh near, Mesh far, int submesh, int nearCount, int farCount,
            float distance, RenderParams parameters, bool submit)
        {
            var definition = profile.scatterDefinitions[batch.definitionIndex];
            float range = definition.shadowDistance > 0 ? Mathf.Min(profile.maximumDistance, definition.shadowDistance) : profile.maximumDistance;
            float density = Mathf.Clamp01(definition.shadowDensity);
            if (shadows == ShadowCastingMode.Off || distance > range || density <= 0) return 0;
            bool distant = far != null && definition.shadowMesh == DPT_ScatterProfile.ShadowMeshMode.DistantMesh;
            int farStart = 0, nearStart = farCount;
            int shadowFar = Mathf.FloorToInt((distant ? nearCount + farCount : farCount) * density);
            int shadowNear = distant ? 0 : Mathf.FloorToInt(nearCount * density);
            int calls = (shadowFar > 0 ? 1 : 0) + (shadowNear > 0 ? 1 : 0);
            if (!submit) return calls;
            parameters.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            if (shadowFar > 0)
            {
                parameters.matProps = DrawProperties(batch, far, true, farStart, shadowFar);
                Graphics.RenderMeshInstanced(parameters, ShadowMesh(far), submesh, batch.matrices, shadowFar, farStart);
#if UNITY_EDITOR
                if (editorRenderRecording) RecordEditorCpuDraw(batch, ShadowMesh(far), batch.material, true, true, shadowFar);
#endif
            }
            if (shadowNear > 0)
            {
                parameters.matProps = DrawProperties(batch, near, false, nearStart, shadowNear);
                Graphics.RenderMeshInstanced(parameters, ShadowMesh(near), submesh, batch.matrices, shadowNear, nearStart);
#if UNITY_EDITOR
                if (editorRenderRecording) RecordEditorCpuDraw(batch, ShadowMesh(near), batch.material, false, true, shadowNear);
#endif
            }
            return calls;
        }
    }
}
