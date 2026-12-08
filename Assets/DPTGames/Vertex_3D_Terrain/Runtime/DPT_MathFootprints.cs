using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DPT.Vertex3DTerrain
{
    public enum DPT_FootprintShape { Shoe = 0, [InspectorName("Bare Foot")] BareFoot = 1 }
    [Serializable]
    public sealed class DPT_FootprintSettings
    {
        public bool enabled;
        public DPT_FootprintShape shape;
        public Vector2 size = new(.12f, .32f);
        public Color color = new(.12f, .09f, .06f, .6f);
        [Min(.1f)] public float lifetime = 20;
        [Min(0)] public float fadeDuration = 5;
        [Min(.0001f)] public float surfaceOffset = .003f;
    }
    internal sealed class DPT_MathFootprintPool : IDisposable
    {
        struct Print
        {
            internal Matrix4x4 matrix;
            internal Color color;
            internal Vector4 data;
            internal float born, lifetime;
            internal Vector3 centre;
            internal Bounds bounds;
        }
        readonly List<Print> prints = new();
        readonly Transform owner;
        readonly Mesh mesh;
        readonly Material material;
        readonly MaterialPropertyBlock properties = new();
        Matrix4x4[] matrices = Array.Empty<Matrix4x4>();
        Vector4[] colours = Array.Empty<Vector4>(), data = Array.Empty<Vector4>();
        readonly Plane[] planes = new Plane[6];
        int version, preparedVersion = -1, preparedCount;
        Camera preparedCamera;
        Matrix4x4 preparedCull;
        Vector3 preparedPosition;
        float preparedRange;
        Bounds preparedBounds;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        static readonly int TimeID = Shader.PropertyToID("_FootprintTime");
        int limit;
        float age, range;
        bool disposed;
        internal int Layer { get; set; }
        internal int Count => prints.Count;
        internal int LastDrawnCount { get; private set; }
        internal DPT_MathFootprintPool(Transform owner, int limit, float range)
        {
            this.owner = owner; SetLimits(limit, range);
            var shader = Resources.Load<Shader>("DPT_ProceduralParticle");
            if (shader == null) return;
            material = new Material(shader) { enableInstancing = true, hideFlags = HideFlags.HideAndDontSave };
            material.SetFloat("_FootprintMode", 1);
            material.SetFloat("_DepthOffset", -1);
            mesh = new Mesh { name = "DPT Mathematical Footprint", hideFlags = HideFlags.HideAndDontSave,
                vertices = new[] { new Vector3(-.5f, -.5f, 0), new Vector3(.5f, -.5f, 0), new Vector3(.5f, .5f, 0), new Vector3(-.5f, .5f, 0) },
                uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up }, triangles = new[] { 0, 1, 2, 0, 2, 3 } };
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
        }
        private void AttachRenderingCallbacks()
        {
            Camera.onPreCull -= Builtin;
            Camera.onPreCull += Builtin;
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
        }
        internal void SetLimits(int maximum, float distance)
        {
            limit = Mathf.Clamp(maximum, 1, 2048); range = Mathf.Max(0, distance);
            if (prints.Capacity < limit) prints.Capacity = limit;
            if (prints.Count > limit) { prints.RemoveRange(0, prints.Count - limit); version++; }
            int capacity = Mathf.Min(511, Mathf.NextPowerOfTwo(limit));
            if (matrices.Length != capacity)
            {
                matrices = new Matrix4x4[capacity]; colours = new Vector4[capacity]; data = new Vector4[capacity];
                properties.Clear(); preparedVersion = -1;
                properties.SetVectorArray("_FootprintColor", colours);
                properties.SetVectorArray("_FootprintData", data);
            }
        }
        internal void Tick(float delta)
        {
            age += Mathf.Max(0, delta);
            int alive = 0;
            for (int i = 0; i < prints.Count; i++)
                if (age - prints[i].born < prints[i].lifetime) { if (alive != i) prints[alive] = prints[i]; alive++; }
            if (alive < prints.Count) { prints.RemoveRange(alive, prints.Count - alive); version++; }
        }
        internal bool Add(RaycastHit hit, Vector3 forward, bool left, DPT_FootprintSettings settings)
        {
            if (disposed || mesh == null || material == null || settings == null || !settings.enabled) return false;
            if (prints.Count == 0) AttachRenderingCallbacks();
            Vector3 direction = Vector3.ProjectOnPlane(forward, hit.normal).normalized;
            if (direction.sqrMagnitude < .5f) direction = Vector3.Cross(hit.normal, Mathf.Abs(hit.normal.y) < .9f ? Vector3.up : Vector3.forward).normalized;
            Quaternion rotation = Quaternion.LookRotation(hit.normal, direction);
            Vector3 position = hit.point + hit.normal * Mathf.Max(.0001f, settings.surfaceOffset);
            if (prints.Count >= limit) prints.RemoveAt(0);
            var matrix = Matrix4x4.TRS(position, rotation, new Vector3((left ? -1 : 1) * Mathf.Max(.01f, settings.size.x), Mathf.Max(.01f, settings.size.y), 1));
            Vector3 x = matrix.GetColumn(0), y = matrix.GetColumn(1);
            Vector3 size = new(Mathf.Abs(x.x) + Mathf.Abs(y.x), Mathf.Abs(x.y) + Mathf.Abs(y.y), Mathf.Abs(x.z) + Mathf.Abs(y.z));
            prints.Add(new Print { matrix = matrix, centre = position, bounds = new Bounds(position, size + Vector3.one * .02f), color = settings.color,
                data = new Vector4((int)settings.shape, age, Mathf.Max(.1f, settings.lifetime), Mathf.Max(0, settings.fadeDuration)), born = age,
                lifetime = Mathf.Max(.1f, settings.lifetime) });
            version++;
            return true;
        }
        void Builtin(Camera camera) { if (GraphicsSettings.currentRenderPipeline == null) Draw(camera); }
        void BeforeCamera(ScriptableRenderContext context, Camera camera) => Draw(camera);
        internal void Draw(Camera camera)
        {
            LastDrawnCount = 0;
            if (disposed || owner == null || material == null || camera == null || prints.Count == 0 || range <= 0 ||
                (camera.cullingMask & (1 << Layer)) == 0 || !DPT_ScatterRenderer.IsSourceInCameraStage(owner.gameObject, camera)) return;
            var position = camera.transform.position; var culling = camera.cullingMatrix;
            if (prints.Count <= matrices.Length && preparedCamera == camera && preparedVersion == version &&
                preparedCull == culling && preparedPosition == position && preparedRange == range)
            {
                if (preparedCount > 0) Submit(preparedCount, preparedBounds, camera, false);
                return;
            }
            GeometryUtility.CalculateFrustumPlanes(culling, planes);
            int count = 0; Bounds bounds = default; float rangeSquared = range * range;
            bool singleBatch = prints.Count <= matrices.Length;
            foreach (var print in prints)
            {
                if (print.color.a <= 0 || (print.centre - position).sqrMagnitude > rangeSquared || !GeometryUtility.TestPlanesAABB(planes, print.bounds)) continue;
                matrices[count] = print.matrix; colours[count] = print.color; data[count] = print.data;
                if (count == 0) bounds = print.bounds; else bounds.Encapsulate(print.bounds);
                if (++count == matrices.Length && !singleBatch) { Submit(count, bounds, camera, true); count = 0; }
            }
            if (singleBatch)
            {
                preparedCamera = camera; preparedVersion = version; preparedCull = culling;
                preparedPosition = position; preparedRange = range; preparedCount = count; preparedBounds = bounds;
            }
            else preparedVersion = -1;
            if (count > 0) Submit(count, bounds, camera, true);
        }
        void Submit(int count, Bounds bounds, Camera camera, bool upload)
        {
            LastDrawnCount += count;
            if (upload) { properties.SetVectorArray("_FootprintColor", colours); properties.SetVectorArray("_FootprintData", data); }
            properties.SetFloat(TimeID, age);
            Graphics.RenderMeshInstanced(new RenderParams(material) { camera = camera, layer = Layer, worldBounds = bounds,
                matProps = properties, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true }, mesh, 0, matrices, count);
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true; Camera.onPreCull -= Builtin; RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            prints.Clear(); Destroy(mesh); Destroy(material);
        }
        static void Destroy(UnityEngine.Object value)
        { if (value == null) return; if (Application.isPlaying) UnityEngine.Object.Destroy(value); else UnityEngine.Object.DestroyImmediate(value); }
    }
}
