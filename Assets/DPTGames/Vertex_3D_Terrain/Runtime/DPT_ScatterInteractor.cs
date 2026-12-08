using UnityEngine;

namespace DPT.Vertex3DTerrain
{
    public partial class DPT_ScatterRenderer
    {
        const string InteractionSupport = "_DPT_ScatterInteractionSupport";
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        static readonly int InteractionID = Shader.PropertyToID("_DPT_ScatterInteraction");

        private const string WindFadeSupport = "_DPT_ScatterWindFadeSupport";
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly int WindFadeID = Shader.PropertyToID("_DPT_ScatterWindFade");
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly int WindCameraID = Shader.PropertyToID("_DPT_ScatterWindCamera");
        private Vector4 windFadeParameters, windFadeCamera;

        private void PrepareWindFade(Camera camera)
        {
            float end = profile.windFadeEnd;
            windFadeParameters = default;
            if (end > 0 && !float.IsInfinity(end))
            {
                float start = float.IsNaN(profile.windFadeStart) ? 0 :
                    Mathf.Clamp(profile.windFadeStart, 0, Mathf.Max(0, end - .001f));
                windFadeParameters = new Vector4(start, end, 1f / Mathf.Max(.001f, end - start), 1);
            }
            windFadeCamera = camera.transform.position;
        }

        private bool UsesWindFade(Batch batch) => windFadeParameters.w > 0 && batch.windEnabled &&
            batch.material != null && batch.material.HasProperty(WindFadeSupport) && batch.material.GetFloat(WindFadeSupport) > .5f;

        private void WindProperties(MaterialPropertyBlock properties, Batch batch)
        {
            properties.SetVector(WindFadeID, UsesWindFade(batch) ? windFadeParameters : Vector4.zero);
            properties.SetVector(WindCameraID, windFadeCamera);
        }

        private float InteractionDistance(Batch batch)
        {
            if (profile == null || batch.definitionIndex < 0 || batch.definitionIndex >= profile.scatterDefinitions.Count) return 0;
            var definition = profile.scatterDefinitions[batch.definitionIndex];
            return definition != null && definition.enablePlayerInteraction && batch.material != null &&
                batch.material.HasProperty(InteractionSupport) && batch.material.GetFloat(InteractionSupport) > 0.5f
                ? Mathf.Max(0, definition.interactionBendDistance) : 0;
        }

        private void InteractionProperties(MaterialPropertyBlock block, Batch batch, Mesh mesh)
        {
            Bounds bounds = mesh.bounds;
            block.SetVector(InteractionID, new Vector4(InteractionDistance(batch), bounds.min.y, Mathf.Max(0.001f, bounds.size.y), 0));
        }

        private MaterialPropertyBlock DrawProperties(Batch batch, Mesh mesh, bool far, int start = 0, int count = 0)
        {
            if (batch.shrinkRange <= 0 && InteractionDistance(batch) <= 0 && !UsesWindFade(batch) &&
                (far ? batch.farProperties : batch.nearProperties) == null)
            {
                if (!batch.staticScatter) return null;
                staticScatterProperties ??= new MaterialPropertyBlock();
                staticScatterProperties.SetFloat(EnableDynamic, 0);
                return staticScatterProperties;
            }
            var block = far ? batch.farProperties ??= new MaterialPropertyBlock() : batch.nearProperties ??= new MaterialPropertyBlock();
            if (batch.staticScatter) block.SetFloat(EnableDynamic, 0);
            block.SetFloat(FadeEnabledID, batch.shrinkRange > 0 ? 1 : 0);
            block.SetFloat(FadeFromDensityID, 0);
            if (batch.shrinkRange > 0 && count > 0)
            {
                batch.shrinkVisibility ??= new float[BatchSize];
                for (int i = 0; i < count; i++)
                    batch.shrinkVisibility[i] = Mathf.Clamp01((batch.shrinkDensity + batch.shrinkRange -
                        (start + i + 1f) / batch.matrices.Length) / batch.shrinkRange);
                block.SetFloatArray("_DPT_ScatterVisibility", batch.shrinkVisibility);
            }
            InteractionProperties(block, batch, mesh);
            WindProperties(block, batch);
            return block;
        }

        private float MaximumInteractionDistance()
        {
            float maximum = 0;
            if (profile != null && profile.scatterDefinitions != null)
                foreach (var definition in profile.scatterDefinitions)
                    if (definition?.enablePlayerInteraction == true) maximum = Mathf.Max(maximum, definition.interactionBendDistance);
            return maximum;
        }
    }
}
