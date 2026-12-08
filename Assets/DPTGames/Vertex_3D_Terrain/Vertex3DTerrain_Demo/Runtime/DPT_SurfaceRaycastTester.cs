using System;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace DPT.Vertex3DTerrain.Demo
{
    public enum SurfaceRaycastMode
    {
        DownwardProbe,
        TransformForward,
        MouseCursor
    }

    [ExecuteAlways]
    [AddComponentMenu("DPT/Surface Raycast Tester")]
    public class DPT_SurfaceRaycastTester : MonoBehaviour
    {
        [Header("Raycast Setup")]
        [Tooltip("DownwardProbe: Casts down from this object (e.g. footsteps).\nTransformForward: Casts forward from this object.\nMouseCursor: Casts from the camera through the mouse pointer.")]
        public SurfaceRaycastMode raycastMode = SurfaceRaycastMode.DownwardProbe;

        [Tooltip("Max distance for the raycast.")]
        [Range(1f, 500f)]
        public float maxRayDistance = 50f;

        [Tooltip("Physics layer mask to filter raycasts.")]
        public LayerMask raycastLayers = ~0;

        [Header("Surface Data Sources (Optional)")]
        [Tooltip("Reads each hit terrain's Surface Target automatically. Optionally add multiple baked data assets here for mesh-matched fallback detection.")]
        public DPT_TerrainSurfaceData[] surfaceDataSources = Array.Empty<DPT_TerrainSurfaceData>();
        [SerializeField, HideInInspector, UnityEngine.Serialization.FormerlySerializedAs("overrideSurfaceData")]
        private DPT_TerrainSurfaceData previousOverrideSurfaceData;

        private void OnEnable()
        {
            UpgradeSurfaceDataSources();
        }

        private void OnValidate()
        {
            UpgradeSurfaceDataSources();
        }

        private void UpgradeSurfaceDataSources()
        {
            if (previousOverrideSurfaceData == null)
            {
                return;
            }

            surfaceDataSources ??= Array.Empty<DPT_TerrainSurfaceData>();
            if (Array.IndexOf(surfaceDataSources, previousOverrideSurfaceData) < 0)
            {
                Array.Resize(ref surfaceDataSources, surfaceDataSources.Length + 1);
                surfaceDataSources[^1] = previousOverrideSurfaceData;
            }
            previousOverrideSurfaceData = null;
        }

        [Header("Display & Debug")]
        public bool showSceneGizmos = true;
        public bool showGameHUD = true;
        public bool logClicksToConsole = true;

        [Header("Live Detection Results (Read-Only)")]
        [SerializeField] private bool isHittingSurface;
        [SerializeField] private string hitObjectName = "None";
        [SerializeField] private int hitTriangleIndex = -1;
        [SerializeField] private int detectedBiomeID = -1;
        [SerializeField] private string detectedBiomeName = "None";
        [SerializeField] private Vector3 hitPoint;
        [SerializeField] private Vector3 hitNormal;
        [SerializeField] private float hitDistance;

        private Ray lastRay;
        private RaycastHit lastHit;

        private void Update()
        {
            PerformRaycast();

            if (logClicksToConsole && WasLeftMouseButtonPressed())
            {
                if (isHittingSurface)
                {
                    Debug.Log($"[SurfaceRaycastTester] Hit: '{hitObjectName}' | Tri: #{hitTriangleIndex} | Biome: <b>{detectedBiomeName}</b> (ID: {detectedBiomeID}) | Normal: {hitNormal}");
                }
            }
        }

        public void PerformRaycast()
        {
            lastRay = CalculateRay();
            isHittingSurface = Physics.Raycast(lastRay, out lastHit, maxRayDistance, raycastLayers);

            if (isHittingSurface)
            {
                hitPoint = lastHit.point;
                hitNormal = lastHit.normal;
                hitDistance = lastHit.distance;
                hitObjectName = lastHit.collider.gameObject.name;
                hitTriangleIndex = lastHit.triangleIndex;

                if (DPT_TerrainSurfaceTarget.TryGetHitBiome(lastHit, surfaceDataSources, out int bID, out string bName))
                {
                    detectedBiomeID = bID;
                    detectedBiomeName = bName;
                }
                else
                {
                    detectedBiomeID = -1;
                    detectedBiomeName = "(No SurfaceTarget or SurfaceData found)";
                }
            }
            else
            {
                hitObjectName = "None";
                hitTriangleIndex = -1;
                detectedBiomeID = -1;
                detectedBiomeName = "None";
                hitDistance = 0f;
            }
        }

        private Ray CalculateRay()
        {
            switch (raycastMode)
            {
                case SurfaceRaycastMode.DownwardProbe:
                    return new Ray(transform.position, Vector3.down);

                case SurfaceRaycastMode.TransformForward:
                    return new Ray(transform.position, transform.forward);

                case SurfaceRaycastMode.MouseCursor:
                    Camera cam = Camera.main;
#if UNITY_EDITOR
                    if (cam == null && SceneView.lastActiveSceneView != null)
                    {
                        cam = SceneView.lastActiveSceneView.camera;
                    }
#endif
                    if (cam != null)
                    {
                        Vector3 mousePos = GetMouseScreenPosition();
                        return cam.ScreenPointToRay(mousePos);
                    }
                    return new Ray(transform.position, Vector3.down);

                default:
                    return new Ray(transform.position, Vector3.down);
            }
        }

        private void OnDrawGizmos()
        {
            if (!showSceneGizmos)
            {
                return;
            }

            Ray ray = CalculateRay();

            if (isHittingSurface)
            {
                Gizmos.color = Color.green;
                Gizmos.DrawLine(ray.origin, hitPoint);
                Gizmos.DrawWireSphere(hitPoint, 0.15f);

                Gizmos.color = Color.cyan;
                Gizmos.DrawRay(hitPoint, hitNormal * 0.75f);

#if UNITY_EDITOR
                string label = $"Biome: {detectedBiomeName} (ID: {detectedBiomeID})\nTri: #{hitTriangleIndex} | Dist: {hitDistance:F2}m";
                GUIStyle style = new(EditorStyles.boldLabel)
                {
                    normal = { textColor = Color.yellow }
                };
                Handles.Label(hitPoint + (Vector3.up * 0.35f), label, style);
#endif
            }
            else
            {
                Gizmos.color = Color.red;
                Gizmos.DrawRay(ray.origin, ray.direction * maxRayDistance);
            }
        }

        private void OnGUI()
        {
            if (!showGameHUD)
            {
                return;
            }

            float scale = Mathf.Max(1f, Screen.height / 1080f);

            float margin = 15f * scale;
            float width = 360f * scale;
            float height = 205f * scale;

            GUIStyle boxStyle = new(GUI.skin.box)
            {
                padding = new RectOffset(
                    Mathf.RoundToInt(8f * scale),
                    Mathf.RoundToInt(8f * scale),
                    Mathf.RoundToInt(8f * scale),
                    Mathf.RoundToInt(8f * scale))
            };

            GUIStyle headerStyle = GetHeaderStyle(scale);
            GUIStyle labelStyle = GetRichLabelStyle(scale);

            GUILayout.BeginArea(
                new Rect(margin, margin, width, height),
                boxStyle);

            GUILayout.Label(
                "<b>DPT Surface Raycast Tester</b>",
                headerStyle);

            GUILayout.Space(4f * scale);

            GUILayout.Label(
                $"<b>Mode:</b> {raycastMode}  (Max: {maxRayDistance}m)",
                labelStyle);

            string statusText = isHittingSurface
                ? "<color=#00FF66>SURFACE HIT</color>"
                : "<color=#FF4444>NO HIT</color>";

            GUILayout.Label(
                $"<b>Status:</b> {statusText}",
                labelStyle);

            if (isHittingSurface)
            {
                GUILayout.Label(
                    $"<b>Target:</b> {hitObjectName}",
                    labelStyle);

                GUILayout.Label(
                    $"<b>Triangle Index:</b> #{hitTriangleIndex}",
                    labelStyle);

                GUILayout.Label(
                    $"<b>Detected Biome:</b> <color=#FFE600><b>{detectedBiomeName}</b></color> (ID: {detectedBiomeID})",
                    labelStyle);

                GUILayout.Label(
                    $"<b>Distance:</b> {hitDistance:F2}m | <b>Normal:</b> ({hitNormal.x:F2}, {hitNormal.y:F2}, {hitNormal.z:F2})",
                    labelStyle);
            }
            else
            {
                GUILayout.Label(
                    "Point raycast at a terrain with MeshCollider and SurfaceTarget.",
                    labelStyle);
            }

            GUILayout.EndArea();
        }

        private static GUIStyle GetHeaderStyle(float scale)
        {
            return new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(14f * scale),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                richText = true
            };
        }

        private static GUIStyle GetRichLabelStyle(float scale)
        {
            return new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(12f * scale),
                richText = true
            };
        }

        private bool WasLeftMouseButtonPressed()
        {
#if ENABLE_INPUT_SYSTEM
            return UnityEngine.InputSystem.Mouse.current != null && UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetMouseButtonDown(0);
#else
            return false;
#endif
        }

        private Vector3 GetMouseScreenPosition()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Mouse.current != null)
            {
                Vector2 pos = UnityEngine.InputSystem.Mouse.current.position.ReadValue();
                return new Vector3(pos.x, pos.y);
            }
            return Vector3.zero;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.mousePosition;
#else
            return Vector3.zero;
#endif
        }
    }
}
