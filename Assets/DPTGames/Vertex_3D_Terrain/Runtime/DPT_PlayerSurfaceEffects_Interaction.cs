using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DPT.Vertex3DTerrain
{
    public partial class DPT_PlayerSurfaceEffects
    {
        public const int MaximumInteractors = 8;
        [Tooltip("Enable nearby scatter bending and movement-triggered scatter particles and audio.")]
        public bool enableScatterInteraction = true;
        [Tooltip("Optional transform for the scatter interaction centre, such as a foot marker. Defaults to this player. The local Interaction Offset is measured from this transform.")]
        public Transform interactionOrigin;
        [Tooltip("Local offset from this transform to the interaction centre. Place it near the player's feet.")]
        public Vector3 centreOffset;
        [Tooltip("Horizontal interaction radius in world metres, measured in each scatter instance's surface plane.")]
        [Min(0.01f)] public float radius = 1f;
        [Tooltip("Maximum distance above or below the scatter instance's root position, measured in metres. Prevents interactions between vertically separated surfaces such as stacked floors.")]
        [Min(0.01f)] public float heightTolerance = 0.75f;
        [Tooltip("Push strength. Scatter Objects control their own maximum bend distance.")]
        [Range(0, 1)] public float strength = 1f;
        [Tooltip("Movement longer than this in one sample is treated as a teleport and does not emit movement particles.")]
        [Min(0.01f)] public float maximumInteractionMovementStep = 5f;
        [Tooltip("Show the interaction centre, radius and height tolerance in the Scene view when this player is selected.")]
        public bool showInteractionGizmo = true;

#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private
#endif
        static readonly List<DPT_PlayerSurfaceEffects> active = new();
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private
#endif
        static readonly Vector4[] positions = new Vector4[MaximumInteractors];
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private
#endif
        static readonly Vector4[] settings = new Vector4[MaximumInteractors];
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private
#endif
        static readonly int CountID = Shader.PropertyToID("_DPT_ScatterInteractorCount");
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private
#endif
        static readonly int PositionsID = Shader.PropertyToID("_DPT_ScatterInteractors");
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private
#endif
        static readonly int SettingsID = Shader.PropertyToID("_DPT_ScatterInteractorSettings");
        public Vector3 Centre => (interactionOrigin != null ? interactionOrigin : transform).TransformPoint(centreOffset);
        private Vector3 previousCentre, movementStart, movementEnd;
        private float movementDelta;
        private float heldMotionAge, smoothedSpeed;
        private Bounds sweptMovement;
        private const float MotionHoldSeconds = .12f;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private
#endif
        static readonly DPT_PlayerSurfaceEffects[] prepared = new DPT_PlayerSurfaceEffects[MaximumInteractors];
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private
#endif
        static readonly DPT_PlayerSurfaceEffects[] uploaded = new DPT_PlayerSurfaceEffects[MaximumInteractors];
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private
#endif
        static readonly float[] selectionDistance = new float[MaximumInteractors];
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private
#endif
        static int preparedCount, preparedFrame = -1;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private
#endif
        static int uploadedCount, uploadedFrame = -1;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private
#endif
        static Camera uploadedCamera;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private
#endif
        static bool uploadDirty = true;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private
#endif
        static Vector3 lastReference;
        private int movementFrame = -1;
        private double previousMovementTime;
#if UNITY_EDITOR
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        private
#endif
        static int editorMovementFrame;
        private static void SampleEditorMovement()
        {
            if (Application.isPlaying)
            {
                return;
            }

            editorMovementFrame++;
            foreach (DPT_PlayerSurfaceEffects interactor in active)
            {
                if (interactor != null && interactor.isActiveAndEnabled)
                {
                    interactor.SampleMovement();
                }
            }
        }
#endif
        private static int MovementFrame
        {
            get
            {
#if UNITY_EDITOR
                if (!Application.isPlaying)
                {
                    return editorMovementFrame;
                }
#endif
                return Time.frameCount;
            }
        }
        private bool IsInteracting => isActiveAndEnabled && enableScatterInteraction && strength > 0;

        private void SampleMovement()
        {
            if (movementFrame == MovementFrame)
            {
                return;
            }

            movementFrame = MovementFrame;
            double now = Time.realtimeSinceStartupAsDouble;
            RecordMovement(Application.isPlaying ? Time.deltaTime : (float)(now - previousMovementTime));
            previousMovementTime = now;
        }

        internal void RecordMovement(float delta)
        {
            movementFrame = MovementFrame;
            Vector3 next = Centre;
            Vector3 travel = next - previousCentre;
            previousCentre = next;
            delta = Mathf.Max(0f, delta);
            float squared = travel.sqrMagnitude;
            if (squared > maximumInteractionMovementStep * maximumInteractionMovementStep)
            {
                movementStart = movementEnd = next;
                movementDelta = smoothedSpeed = heldMotionAge = 0;
                return;
            }
            if (squared > .00000001f && delta > 0)
            {
                movementStart = next - travel;
                movementEnd = next;
                movementDelta = delta;
                float speed = Mathf.Sqrt(squared) / Mathf.Max(.0001f, delta);
                smoothedSpeed = smoothedSpeed <= 0 ? speed
                    : Mathf.Lerp(smoothedSpeed, speed, 1f - Mathf.Exp(-delta / .1f));
                heldMotionAge = 0;
                sweptMovement = new Bounds(movementStart, Vector3.zero);
                sweptMovement.Encapsulate(movementEnd);
                sweptMovement.Expand(2f * (Mathf.Max(.01f, radius) + Mathf.Max(.01f, heightTolerance)));
            }
            else
            {
                heldMotionAge += delta;
                if (heldMotionAge > MotionHoldSeconds)
                {
                    movementDelta = 0;
                    smoothedSpeed = 0;
                }
            }
        }
        private static int Select(DPT_PlayerSurfaceEffects[] output, Vector3 reference)
        {
            int count = 0;
            bool crowded = active.Count > MaximumInteractors;
            foreach (DPT_PlayerSurfaceEffects interactor in active)
            {
                if (interactor == null || !interactor.IsInteracting)
                {
                    continue;
                }

                if (!crowded) { output[count++] = interactor; continue; }
                float distance = (interactor.Centre - reference).sqrMagnitude;
                if (count < MaximumInteractors)
                {
                    output[count] = interactor; selectionDistance[count++] = distance;
                    continue;
                }
                int farthest = 0;
                for (int i = 1; i < count; i++)
                {
                    if (selectionDistance[i] > selectionDistance[farthest])
                    {
                        farthest = i;
                    }
                }

                if (distance < selectionDistance[farthest])
                {
                    output[farthest] = interactor; selectionDistance[farthest] = distance;
                }
            }
            return count;
        }
        internal static void PrepareMovement()
        {
            int frame = MovementFrame;
            if (preparedFrame == frame)
            {
                return;
            }

            preparedFrame = frame;
            preparedCount = Select(prepared, lastReference);
        }

        internal static float MovementInfluence(Vector3 root, Vector3 up, float minimumSpeed)
        {
            PrepareMovement();
            return MovementInfluencePrepared(root, up, minimumSpeed);
        }

        internal static float MovementInfluencePrepared(Vector3 root, Vector3 up, float minimumSpeed)
        {
            float strongest = 0;
            for (int i = 0; i < preparedCount; i++)
            {
                strongest = Mathf.Max(strongest, prepared[i].MovementInfluenceAt(root, up, minimumSpeed));
            }

            return strongest;
        }

        internal static bool MovementIntersects(Bounds roots, float minimumSpeed)
        {
            PrepareMovement();
            return MovementIntersectsPrepared(roots, minimumSpeed);
        }

        internal static bool MovementIntersectsPrepared(Bounds roots, float minimumSpeed)
        {
            for (int i = 0; i < preparedCount; i++)
            {
                DPT_PlayerSurfaceEffects interactor = prepared[i];
                if (interactor.movementDelta > 0 && interactor.smoothedSpeed >= Mathf.Max(.01f, minimumSpeed) &&
                    interactor.sweptMovement.Intersects(roots))
                {
                    return true;
                }
            }
            return false;
        }
        internal static bool MovementActivePrepared(float minimumSpeed)
        {
            float threshold = Mathf.Max(.01f, minimumSpeed);
            for (int i = 0; i < preparedCount; i++)
            {
                if (prepared[i].movementDelta > 0 && prepared[i].smoothedSpeed >= threshold)
                {
                    return true;
                }
            }

            return false;
        }

        internal float MovementInfluenceAt(Vector3 root, Vector3 up, float minimumSpeed)
        {
            if (movementDelta <= 0)
            {
                return 0;
            }

            up = up.sqrMagnitude > .0001f ? up.normalized : Vector3.up;
            Vector3 travel = movementEnd - movementStart;
            Vector3 lateralTravel = Vector3.ProjectOnPlane(travel, up);
            float magnitude = travel.magnitude;
            if (smoothedSpeed * (lateralTravel.magnitude / Mathf.Max(.0001f, magnitude)) < Mathf.Max(.01f, minimumSpeed))
            {
                return 0;
            }

            float t = Mathf.Clamp01(Vector3.Dot(root - movementStart, lateralTravel) / Mathf.Max(.000001f, lateralTravel.sqrMagnitude));
            Vector3 separation = root - (movementStart + (travel * t));
            float elevation = Mathf.Clamp01(1 - (Mathf.Abs(Vector3.Dot(separation, up)) / Mathf.Max(.01f, heightTolerance)));
            float radial = Mathf.Clamp01(1 - (Vector3.ProjectOnPlane(separation, up).magnitude / Mathf.Max(.01f, radius)));
            return radial * radial * (3 - (2 * radial)) * elevation * elevation * (3 - (2 * elevation)) * Mathf.Clamp01(strength);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private
#endif
        static void ResetState()
        {
            foreach (DPT_PlayerSurfaceEffects interactor in active)
            {
                if (interactor != null)
                {
                    interactor.ReleaseSurfaceEffects();
                }
            }

            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            Camera.onPreCull -= BeforeBuiltinCamera;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.update -= SampleEditorMovement;
            editorMovementFrame = 0;
#endif
            active.Clear();
            System.Array.Clear(prepared, 0, prepared.Length); System.Array.Clear(uploaded, 0, uploaded.Length);
            System.Array.Clear(positions, 0, positions.Length); System.Array.Clear(settings, 0, settings.Length);
            System.Array.Clear(selectionDistance, 0, selectionDistance.Length);
            lastReference = Vector3.zero;
            preparedFrame = -1; preparedCount = 0;
            uploadedFrame = -1; uploadedCount = 0; uploadedCamera = null; uploadDirty = true;
            Shader.SetGlobalInt(CountID, 0);
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterInteractionLifecycle()
        {
            UnityEditor.EditorApplication.playModeStateChanged -= HandleInteractionPlayModeChanged;
            UnityEditor.EditorApplication.playModeStateChanged += HandleInteractionPlayModeChanged;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= ResetState;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += ResetState;
            UnityEditor.EditorApplication.quitting -= ResetState;
            UnityEditor.EditorApplication.quitting += ResetState;
        }

        private static void HandleInteractionPlayModeChanged(UnityEditor.PlayModeStateChange change)
        {
            if (change is UnityEditor.PlayModeStateChange.ExitingEditMode or UnityEditor.PlayModeStateChange.ExitingPlayMode)
            {
                ResetState();
            }
            else if (change == UnityEditor.PlayModeStateChange.EnteredEditMode)
            {
                RestoreInteractors();
            }
        }
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RestoreInteractors()
        {
#if UNITY_6000_5_OR_NEWER
            DPT_PlayerSurfaceEffects[] interactors = FindObjectsByType<DPT_PlayerSurfaceEffects>();
#else
            var interactors = FindObjectsByType<DPT_PlayerSurfaceEffects>(FindObjectsSortMode.None);
#endif
            foreach (DPT_PlayerSurfaceEffects interactor in interactors)
            {
                if (interactor.isActiveAndEnabled)
                {
                    interactor.EnableInteraction();
                }
            }
        }

        private void EnableInteraction()
        {
            if (active.Contains(this))
            {
                return;
            }

            previousCentre = movementStart = movementEnd = Centre;
            movementDelta = smoothedSpeed = heldMotionAge = 0;
            movementFrame = -1;
            preparedFrame = -1;
            previousMovementTime = Time.realtimeSinceStartupAsDouble;
            if (active.Count == 0)
            {
                RenderPipelineManager.beginCameraRendering += BeforeCamera;
                Camera.onPreCull += BeforeBuiltinCamera;
#if UNITY_EDITOR
                UnityEditor.EditorApplication.update += SampleEditorMovement;
#endif
            }
            active.Add(this);
            RefreshUpload();
        }

        private void DisableInteraction()
        {
            active.Remove(this);
            preparedFrame = -1;
            if (active.Count == 0)
            {
                RenderPipelineManager.beginCameraRendering -= BeforeCamera;
                Camera.onPreCull -= BeforeBuiltinCamera;
#if UNITY_EDITOR
                UnityEditor.EditorApplication.update -= SampleEditorMovement;
#endif
            }
            RefreshUpload();
        }

        private static void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            _ = EnsureUploaded(camera);
        }

        private static void BeforeBuiltinCamera(Camera camera)
        {
            if (GraphicsSettings.currentRenderPipeline == null)
            {
                _ = EnsureUploaded(camera);
            }
        }
        private static void RefreshUpload()
        {
            uploadDirty = true;
            _ = EnsureUploaded(null);
        }
        private static int EnsureUploaded(Camera camera)
        {
            int frame = MovementFrame;
            if (Application.isPlaying && !uploadDirty && uploadedFrame == frame && uploadedCamera == camera)
            {
                return uploadedCount;
            }

            uploadedFrame = frame; uploadedCamera = camera; uploadDirty = false;
            Vector3 reference = camera != null ? camera.transform.position : lastReference;
            lastReference = reference;
            int count = Select(uploaded, reference);
            for (int i = 0; i < count; i++)
            {
                DPT_PlayerSurfaceEffects interactor = uploaded[i];
                Vector3 centre = interactor.Centre;
                positions[i] = new Vector4(centre.x, centre.y, centre.z, Mathf.Max(0.01f, interactor.radius));
                settings[i] = new Vector4(Mathf.Clamp01(interactor.strength), Mathf.Max(0.01f, interactor.heightTolerance), 0, 0);
            }
            Shader.SetGlobalVectorArray(PositionsID, positions);
            Shader.SetGlobalVectorArray(SettingsID, settings);
            Shader.SetGlobalInt(CountID, count);
            uploadedCount = count;
            return count;
        }
        internal static int UploadToCompute(ComputeShader compute, Camera camera)
        {
            int count = EnsureUploaded(camera);
            compute.SetVectorArray(PositionsID, positions);
            compute.SetVectorArray(SettingsID, settings);
            compute.SetInt(CountID, count);
            return count;
        }

        private void ValidateInteraction()
        {
            radius = Mathf.Max(0.01f, radius);
            heightTolerance = Mathf.Max(0.01f, heightTolerance);
            strength = Mathf.Clamp01(strength);
            maximumInteractionMovementStep = Mathf.Max(.01f, maximumInteractionMovementStep);
        }
        private void OnDrawGizmosSelected()
        {
            if (!showInteractionGizmo)
            {
                return;
            }

            Transform origin = interactionOrigin != null ? interactionOrigin : transform;
            Vector3 centre = Centre;
            Quaternion orientation = origin.rotation;
            float interactionRadius = Mathf.Max(.01f, radius);
            float tolerance = Mathf.Max(.01f, heightTolerance);
            bool enabled = isActiveAndEnabled && enableScatterInteraction && strength > 0f;

            Color previousColor = Gizmos.color;
            Matrix4x4 previousMatrix = Gizmos.matrix;
            Color outline = enabled
                ? new Color(.25f, .85f, 1f, .9f)
                : new Color(.6f, .6f, .6f, .65f);
            Color caps = enabled
                ? new Color(.25f, .85f, 1f, .45f)
                : new Color(.6f, .6f, .6f, .3f);
            Gizmos.color = caps;
            Gizmos.DrawLine(origin.position, centre);

            Gizmos.matrix = Matrix4x4.TRS(centre, orientation, Vector3.one);
            const int segments = 48;
            for (int i = 0; i < segments; i++)
            {
                float angleA = i * (Mathf.PI * 2f / segments);
                float angleB = (i + 1) * (Mathf.PI * 2f / segments);
                Vector3 a = new(Mathf.Cos(angleA) * interactionRadius, 0f, Mathf.Sin(angleA) * interactionRadius);
                Vector3 b = new(Mathf.Cos(angleB) * interactionRadius, 0f, Mathf.Sin(angleB) * interactionRadius);
                Gizmos.color = outline;
                Gizmos.DrawLine(a, b);
                Gizmos.color = caps;
                Gizmos.DrawLine(a + (Vector3.up * tolerance), b + (Vector3.up * tolerance));
                Gizmos.DrawLine(a - (Vector3.up * tolerance), b - (Vector3.up * tolerance));
                if (i % (segments / 4) == 0)
                {
                    Gizmos.DrawLine(a - (Vector3.up * tolerance), a + (Vector3.up * tolerance));
                }
            }

            Gizmos.color = outline;
            float markerSize = Mathf.Clamp(interactionRadius * .065f, .035f, .13f);
            Gizmos.DrawSphere(Vector3.zero, markerSize);
            Gizmos.DrawLine(Vector3.zero, Vector3.right * interactionRadius);
            float crossSize = Mathf.Clamp(interactionRadius * .2f, .08f, .25f);
            Gizmos.DrawLine(-Vector3.forward * crossSize, Vector3.forward * crossSize);

            Gizmos.matrix = previousMatrix;
            Gizmos.color = previousColor;

#if UNITY_EDITOR
            UnityEditor.Handles.Label(
                centre + (orientation * (Vector3.up * (tolerance + Mathf.Max(.1f, markerSize)))),
                $"Scatter interaction  |  Radius {interactionRadius:0.##} m  |  Height ±{tolerance:0.##} m" +
                (enabled ? "" : "  (inactive)"));
#endif
        }

#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            UnityEditor.EditorApplication.playModeStateChanged -= HandleInteractionPlayModeChanged;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= ResetState;
            UnityEditor.EditorApplication.quitting -= ResetState;
        }
#endif
    }

}
