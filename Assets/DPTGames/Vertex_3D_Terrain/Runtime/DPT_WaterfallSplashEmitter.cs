using UnityEngine;

namespace DPT.Vertex3DTerrain
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class DPT_WaterfallSplashEmitter : MonoBehaviour
    {
        public DPT_ParticlePreset particlePreset;
        public ParticleSystem particlePrefab;
        public DPT_ParticleNoiseQuality noiseQuality;
        public DPT_ParticleColorMode colorMode;
        public Color color = Color.white;
        public Color color2 = Color.white;
        [Min(0)] public float width = 3f;
        [Min(0)] public float depth = .5f;
        public Vector3 sprayDirection = Vector3.up;
        [Min(0)] public float emissionRate = 40f;
        [Min(1)] public int maximumParticles = 1000;
        [Min(0)] public float maximumDistance = 60f;
        public bool previewInEditor;
        public bool followLiveBiome;
        public Material terrainMaterial;
        [Range(0,255)] public int biomeID;
        public bool followFlowSpeed;
        [Min(.0001f)] public float fullEmissionFlowSpeed = .15f;
        private DPT_ParticleEffectPool pool;
        private double carry, lastPreview;
        private uint random = 24681357;
        private Camera[] cameras = new Camera[4];
        public int ParticleCount => pool?.ParticleCount ?? 0;

        private void OnEnable()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update += EditorUpdate;
#endif
        }
        private void OnDisable()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= EditorUpdate;
#endif
            Release();
        }
        private void Release() { pool?.Dispose(); pool = null; carry = 0; lastPreview = 0; }
        private void Update()
        {
            if (!Application.isPlaying) return;
            var camera = Camera.main;
            if (camera == null)
            {
                int count = Camera.allCamerasCount; if (count > cameras.Length) cameras = new Camera[count];
                if (Camera.GetAllCameras(cameras) > 0) camera = cameras[0];
            }
            TickEffect(Mathf.Min(.1f, Time.deltaTime), camera);
        }
#if UNITY_EDITOR
        private void Reset()
        {
            particlePreset = DPT_ParticlePreset.WaterfallSplash;
            particlePrefab = null;
        }
        private void EditorUpdate()
        {
            if (Application.isPlaying || UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode || !isActiveAndEnabled) return;
            if (!previewInEditor || UnityEditor.EditorApplication.isCompiling || UnityEditor.EditorApplication.isUpdating) { Release(); return; }
            double now = UnityEditor.EditorApplication.timeSinceStartup;
            float delta = lastPreview > 0 ? (float)System.Math.Min(.1, now - lastPreview) : 0; lastPreview = now;
            var sceneView = UnityEditor.SceneView.lastActiveSceneView;
            TickEffect(delta, sceneView != null ? sceneView.camera : null);
            if (pool != null) { UnityEditor.SceneView.RepaintAll(); UnityEditor.EditorApplication.QueuePlayerLoopUpdate(); }
        }
        private void OnDrawGizmosSelected()
        {
            var saved = Gizmos.matrix; Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(.3f,.8f,1,1); Gizmos.DrawWireCube(Vector3.zero,new Vector3(Mathf.Max(0,width),.05f,Mathf.Max(0,depth)));
            Gizmos.DrawRay(Vector3.zero,sprayDirection.normalized); Gizmos.matrix = saved;
        }
#endif
        internal float EmissionMultiplier()
        {
            if (!followLiveBiome || terrainMaterial == null) return 1;
            float result = DPT_ScatterRenderer.LiveScatterDensity(terrainMaterial, biomeID);
            if (!followFlowSpeed || !terrainMaterial.HasProperty("_Enable_Dynamic_Biomes") || terrainMaterial.GetFloat("_Enable_Dynamic_Biomes") <= .5f) return result;
            for (int i = 1; i <= 4; i++)
            {
                string slotName = "_Dynamic_Biome_Slot" + i;
                if (!terrainMaterial.HasProperty(slotName)) continue;
                Vector4 slot = terrainMaterial.GetVector(slotName);
                if (!DPT_ScatterRenderer.SlotContainsBiome(slot, biomeID) || !terrainMaterial.HasProperty(slotName + "_Flow")) continue;
                Vector4 flow = terrainMaterial.GetVector(slotName + "_Flow");
                if (flow.w <= .5f) continue;
                return flow.w > 2.5f ? 0 : result * Mathf.Clamp01(Mathf.Abs(flow.z) / Mathf.Max(.0001f, fullEmissionFlowSpeed));
            }
            return 0;
        }
        internal void TickEffect(float delta, Camera camera)
        {
            if (!isActiveAndEnabled || !DPT_ParticlePresets.HasEffect(particlePreset, particlePrefab) || (!Application.isPlaying && !previewInEditor)) { Release(); return; }
            if (pool != null && (!pool.IsValid || !pool.Matches(particlePreset, particlePrefab))) Release();
            Vector3 scale = transform.lossyScale;
            Vector3 boundsSize = new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z)) * Mathf.Max(width,depth);
            bool nearby = camera != null && maximumDistance > 0 && DPT_ScatterRenderer.IsSourceInCameraStage(gameObject, camera) &&
                new Bounds(transform.position, boundsSize).SqrDistance(camera.transform.position) <= maximumDistance * maximumDistance;
            float rate = nearby ? Mathf.Max(0, emissionRate) * EmissionMultiplier() : 0;
            if (rate > 0 && pool == null) pool = new DPT_ParticleEffectPool(particlePreset, particlePrefab, transform, maximumParticles);
            if (pool == null) return;
            pool.SetBudget(maximumParticles);
            pool.RefreshCounts();
            pool.SetNoiseQuality(noiseQuality);
            pool.SetColors(colorMode, color, color2);
            if (rate <= 0 || delta <= 0) carry = 0;
            else
            {
                carry += rate * Mathf.Min(.1f, delta);
                int count = (int)System.Math.Min(256, carry); carry -= System.Math.Floor(carry);
                var direction = sprayDirection.sqrMagnitude > .0001f ? sprayDirection.normalized : Vector3.up;
                Quaternion rotation = transform.rotation * Quaternion.FromToRotation(Vector3.forward, direction);
                for (int i = 0; i < count; i++)
                {
                    Vector3 point = new((DPT_ScatterSampling.Random01(ref random)-.5f)*Mathf.Max(0,width),0,
                        (DPT_ScatterSampling.Random01(ref random)-.5f)*Mathf.Max(0,depth));
                    Vector3 position = transform.TransformPoint(point);
                    if ((position - camera.transform.position).sqrMagnitude <= maximumDistance * maximumDistance)
                        pool.Emit(position, rotation, scale);
                }
            }
            if (!Application.isPlaying && delta > 0) pool.SimulatePreview(delta);
        }
    }
}
