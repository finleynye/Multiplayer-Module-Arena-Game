using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    [System.Serializable]
    public class SplineNode
    {
        public Vector3 position;
        public Quaternion rotation = Quaternion.identity;
        public bool hasCustomRotation;
        public Vector3 normal = Vector3.up;
        public float widthMultiplier = 1.0f;
        public bool hasPinnedFace;
        public bool useWorldSpacePath;
        public GameObject pinnedFaceTile;
        public int pinnedFaceTriangle = -1;
        public List<int> pinnedFaceTriangles = new();
        public List<Vector3> pinnedFaceCorners = new();
        public List<int> pinnedFaceVertexIndices = new();
        public int pinnedFaceIndexCount;

        public List<int> GetPinnedFaceTriangles()
        {
            return pinnedFaceTriangles != null && pinnedFaceTriangles.Count > 0
                ? new List<int>(pinnedFaceTriangles)
                : hasPinnedFace && pinnedFaceTriangle >= 0 ? new List<int> { pinnedFaceTriangle } : new List<int>();
        }

        public void ClearPinnedFaces()
        {
            hasPinnedFace = false;
            pinnedFaceTile = null;
            pinnedFaceTriangle = -1;
            pinnedFaceTriangles = new List<int>();
            pinnedFaceCorners = new List<Vector3>();
            pinnedFaceVertexIndices = new List<int>();
            pinnedFaceIndexCount = 0;
        }

        public SplineNode CopyForPath()
        {
            return new SplineNode(position, normal, widthMultiplier)
            {
                rotation = rotation,
                hasCustomRotation = hasCustomRotation,
                hasPinnedFace = hasPinnedFace,
                useWorldSpacePath = useWorldSpacePath,
                pinnedFaceTile = pinnedFaceTile,
                pinnedFaceTriangle = pinnedFaceTriangle,
                pinnedFaceTriangles = GetPinnedFaceTriangles(),
                pinnedFaceCorners = pinnedFaceCorners != null ? new List<Vector3>(pinnedFaceCorners) : new List<Vector3>(),
                pinnedFaceVertexIndices = pinnedFaceVertexIndices != null ? new List<int>(pinnedFaceVertexIndices) : new List<int>(),
                pinnedFaceIndexCount = pinnedFaceIndexCount
            };
        }

        public SplineNode(Vector3 pos, Vector3 norm, float width = 1.0f)
        {
            position = pos;
            normal = norm;
            widthMultiplier = width;
            rotation = norm.sqrMagnitude > 0.001f ? Quaternion.FromToRotation(Vector3.up, norm) : Quaternion.identity;
        }
    }

    public enum SplineSculptMode
    {
        GradeAndLevel,
        RaiseEmbankment,
        CarveTrench,
        SmoothCorridor,
        Steps
    }
    public enum SplineCrossSection
    {
        Flat,
        Crowned,
        CurvedTrench
    }
    public static partial class DPT_SurfaceSplineUtility
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static double s_LastSphereCheckTime = -999.0;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3 s_CachedPlanetCenter;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static float s_CachedPlanetRadius;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool s_CachedIsPlanetoid;

        public static void ClearPlanetoidSphereCache()
        {
            s_LastSphereCheckTime = -999.0;
        }

        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterSplineLifecycle()
        {
            UnityEditor.EditorApplication.playModeStateChanged -= HandleSplinePlayModeChanged;
            UnityEditor.EditorApplication.playModeStateChanged += HandleSplinePlayModeChanged;
        }

        private static void HandleSplinePlayModeChanged(UnityEditor.PlayModeStateChange change)
        {
            ClearPlanetoidSphereCache();
        }

        public static float GetCatmullRomScalar(float t, float p0, float p1, float p2, float p3)
        {
            float a = 2f * p1;
            float b = p2 - p0;
            float c = (2f * p0) - (5f * p1) + (4f * p2) - p3;
            float d = -p0 + (3f * p1) - (3f * p2) + p3;
            return 0.5f * (a + (b * t) + (c * (t * t)) + (d * (t * t * t)));
        }

        private static bool TryRayRayIntersection(Vector3 p1, Vector3 d1, Vector3 p2, Vector3 d2, out Vector3 midPoint, out float separation)
        {
            midPoint = Vector3.zero;
            separation = float.MaxValue;

            Vector3 w0 = p1 - p2;
            float a = Vector3.Dot(d1, d1);
            float b = Vector3.Dot(d1, d2);
            float c = Vector3.Dot(d2, d2);
            float d = Vector3.Dot(d1, w0);
            float e = Vector3.Dot(d2, w0);

            float denom = (a * c) - (b * b);
            if (Mathf.Abs(denom) < 0.0001f)
            {
                return false;
            }

            float s = ((b * e) - (c * d)) / denom;
            float t = ((a * e) - (b * d)) / denom;

            if (s < 0f || t < 0f)
            {
                return false;
            }

            Vector3 pt1 = p1 + (d1 * s);
            Vector3 pt2 = p2 + (d2 * t);
            midPoint = (pt1 + pt2) * 0.5f;
            separation = Vector3.Distance(pt1, pt2);
            return true;
        }

        public static bool TryGetPlanetoidSphere(List<SplineNode> nodes, out Vector3 planetCenter, out float radius)
        {
            if (nodes != null && nodes.Count > 0 && nodes[0].useWorldSpacePath)
            {
                planetCenter = Vector3.zero;
                radius = 0f;
                return false;
            }
            double now = EditorApplication.timeSinceStartup;
            if (now - s_LastSphereCheckTime < 1.0)
            {
                planetCenter = s_CachedPlanetCenter;
                radius = s_CachedPlanetRadius;
                return s_CachedIsPlanetoid;
            }

            s_LastSphereCheckTime = now;
            planetCenter = Vector3.zero;
            radius = 0f;
            bool found = false;

            DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;
            if (ui != null)
            {
                GameObject target = ui.targetObject;
                if (target != null && DPT_SurfaceTileManager.IsPlanetoidTile(target))
                {
                    if (DPT_SurfaceTileManager.GetPlanetoidContext(target, out planetCenter, out radius, out _, out _, out _, out PlanetoidShapePreset preset, out _))
                    {
                        if (preset == PlanetoidShapePreset.Planetoid)
                        {
                            found = true;
                        }
                    }
                }

                if (!found && ui.targetTiles != null && ui.targetTiles.Count > 0)
                {
                    for (int i = 0; i < ui.targetTiles.Count; i++)
                    {
                        GameObject go = ui.targetTiles[i].tile;
                        if (go != null && DPT_SurfaceTileManager.IsPlanetoidTile(go))
                        {
                            if (DPT_SurfaceTileManager.GetPlanetoidContext(go, out planetCenter, out radius, out _, out _, out _, out PlanetoidShapePreset preset, out _))
                            {
                                if (preset == PlanetoidShapePreset.Planetoid)
                                {
                                    found = true;
                                    break;
                                }
                            }
                        }
                    }
                }
            }

            if (!found && nodes != null && nodes.Count >= 2)
            {
                List<(int pairIdx, Vector3 center, float radius)> sphereCandidates = new();

                for (int i = 0; i < nodes.Count - 1; i++)
                {
                    SplineNode nA = nodes[i];
                    SplineNode nB = nodes[i + 1];
                    if (nA.normal.sqrMagnitude > 0.5f && nB.normal.sqrMagnitude > 0.5f)
                    {
                        float angle = Vector3.Angle(nA.normal, nB.normal);
                        if (angle is >= 3.0f and <= 175.0f)
                        {
                            if (TryRayRayIntersection(nA.position, -nA.normal, nB.position, -nB.normal, out Vector3 center, out float rayDist))
                            {
                                float rA = Vector3.Distance(nA.position, center);
                                float rB = Vector3.Distance(nB.position, center);
                                const float MinPlanetoidRadius = 25.0f;
                                if (rayDist < Mathf.Max(0.5f, rA * 0.15f) && Mathf.Abs(rA - rB) < Mathf.Max(1.0f, rA * 0.1f) && rA >= MinPlanetoidRadius)
                                {
                                    sphereCandidates.Add((i, center, (rA + rB) * 0.5f));
                                }
                            }
                        }
                    }
                }
                for (int a = 0; a < sphereCandidates.Count && !found; a++)
                {
                    for (int b = a + 1; b < sphereCandidates.Count; b++)
                    {
                        if (Mathf.Abs(sphereCandidates[a].pairIdx - sphereCandidates[b].pairIdx) < 2)
                        {
                            continue;
                        }

                        Vector3 centerA = sphereCandidates[a].center;
                        Vector3 centerB = sphereCandidates[b].center;
                        float radiusA = sphereCandidates[a].radius;
                        float radiusB = sphereCandidates[b].radius;
                        float avgRadius = (radiusA + radiusB) * 0.5f;
                        float centerTolerance = Mathf.Max(2.0f, avgRadius * 0.2f);
                        float radiusTolerance = Mathf.Max(1.0f, avgRadius * 0.15f);

                        if (avgRadius >= 25.0f && Vector3.Distance(centerA, centerB) < centerTolerance && Mathf.Abs(radiusA - radiusB) < radiusTolerance)
                        {
                            planetCenter = (centerA + centerB) * 0.5f;
                            radius = avgRadius;
                            found = true;
                            break;
                        }
                    }
                }
            }

            if (!found)
            {
                List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                if (allTiles != null && allTiles.Count > 0)
                {
                    for (int i = 0; i < allTiles.Count; i++)
                    {
                        GameObject go = allTiles[i].gameObject;
                        if (go != null && DPT_SurfaceTileManager.IsPlanetoidTile(go))
                        {
                            if (DPT_SurfaceTileManager.GetPlanetoidContext(go, out planetCenter, out radius, out _, out _, out _, out PlanetoidShapePreset preset, out _))
                            {
                                if (preset == PlanetoidShapePreset.Planetoid)
                                {
                                    found = true;
                                    break;
                                }
                            }
                        }
                    }
                }
            }
            s_CachedPlanetCenter = planetCenter;
            s_CachedPlanetRadius = radius;
            s_CachedIsPlanetoid = found;
            return found;
        }

        public static Vector3 GetCatmullRomPosition(float t, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
        {
            Vector3 a = 2f * p1;
            Vector3 b = p2 - p0;
            Vector3 c = (2f * p0) - (5f * p1) + (4f * p2) - p3;
            Vector3 d = -p0 + (3f * p1) - (3f * p2) + p3;
            return 0.5f * (a + (b * t) + (c * (t * t)) + (d * (t * t * t)));
        }

        public static Vector3 EvaluatePath(float t, List<SplineNode> nodes, bool isClosed)
        {
            if (nodes == null || nodes.Count == 0)
            {
                return Vector3.zero;
            }

            if (nodes.Count == 1)
            {
                return nodes[0].position;
            }

            t = Mathf.Clamp01(t);

            bool isPlanetoid = TryGetPlanetoidSphere(nodes, out Vector3 planetCenter, out _);

            if (nodes.Count == 2 && !isClosed)
            {
                Vector3 chord = nodes[1].position - nodes[0].position;
                Vector3 rawPos = EvaluateDirectedSegment(t, nodes[0], nodes[1], chord, chord);
                if (isPlanetoid)
                {
                    Vector3 dir = rawPos - planetCenter;
                    float rawDist = dir.magnitude;
                    if (rawDist > 0.001f)
                    {
                        dir /= rawDist;
                        float r0 = Vector3.Distance(nodes[0].position, planetCenter);
                        float r1 = Vector3.Distance(nodes[1].position, planetCenter);
                        float targetR = Mathf.Lerp(r0, r1, t);
                        return planetCenter + (dir * targetR);
                    }
                }
                return rawPos;
            }

            int segments = isClosed ? nodes.Count : nodes.Count - 1;
            float floatIndex = t * segments;
            int idx = Mathf.FloorToInt(floatIndex);
            float segmentT = floatIndex - idx;

            if (idx >= segments)
            {
                return isClosed ? nodes[0].position : nodes[^1].position;
            }

            Vector3 p0, p1, p2, p3;

            if (isClosed)
            {
                p0 = nodes[(idx - 1 + nodes.Count) % nodes.Count].position;
                p1 = nodes[idx % nodes.Count].position;
                p2 = nodes[(idx + 1) % nodes.Count].position;
                p3 = nodes[(idx + 2) % nodes.Count].position;
            }
            else
            {
                p0 = nodes[Mathf.Max(idx - 1, 0)].position;
                p1 = nodes[idx].position;
                p2 = nodes[Mathf.Min(idx + 1, nodes.Count - 1)].position;
                p3 = nodes[Mathf.Min(idx + 2, nodes.Count - 1)].position;

                if (idx == 0)
                {
                    if (isPlanetoid)
                    {
                        Vector3 v1 = p1 - planetCenter;
                        Vector3 v2 = p2 - planetCenter;
                        float r1 = v1.magnitude;
                        float r2 = v2.magnitude;
                        Vector3 d1 = r1 > 0.001f ? v1 / r1 : Vector3.up;
                        Vector3 d2 = r2 > 0.001f ? v2 / r2 : Vector3.up;
                        Quaternion rot0 = Quaternion.FromToRotation(d2, d1);
                        Vector3 d0 = rot0 * d1;
                        float r0 = (2f * r1) - r2;
                        p0 = planetCenter + (d0 * Mathf.Max(0.1f, r0));
                    }
                    else
                    {
                        p0 = p1 - (p2 - p1);
                    }
                }

                if (idx == nodes.Count - 2)
                {
                    if (isPlanetoid)
                    {
                        Vector3 v1 = p1 - planetCenter;
                        Vector3 v2 = p2 - planetCenter;
                        float r1 = v1.magnitude;
                        float r2 = v2.magnitude;
                        Vector3 d1 = r1 > 0.001f ? v1 / r1 : Vector3.up;
                        Vector3 d2 = r2 > 0.001f ? v2 / r2 : Vector3.up;
                        Quaternion rot3 = Quaternion.FromToRotation(d1, d2);
                        Vector3 d3 = rot3 * d2;
                        float r3 = (2f * r2) - r1;
                        p3 = planetCenter + (d3 * Mathf.Max(0.1f, r3));
                    }
                    else
                    {
                        p3 = p2 + (p2 - p1);
                    }
                }
            }

            Vector3 catPos = EvaluateDirectedSegment(segmentT, nodes[idx], nodes[(idx + 1) % nodes.Count],
                0.5f * (p2 - p0), 0.5f * (p3 - p1));

            if (isPlanetoid)
            {
                Vector3 dir = catPos - planetCenter;
                float rawDist = dir.magnitude;
                if (rawDist > 0.001f)
                {
                    dir /= rawDist;
                    float r0 = Vector3.Distance(p0, planetCenter);
                    float r1 = Vector3.Distance(p1, planetCenter);
                    float r2 = Vector3.Distance(p2, planetCenter);
                    float r3 = Vector3.Distance(p3, planetCenter);
                    float targetR = GetCatmullRomScalar(segmentT, r0, r1, r2, r3);
                    return planetCenter + (dir * targetR);
                }
            }

            return catPos;
        }

        private static Vector3 EvaluateDirectedSegment(float t, SplineNode start, SplineNode end,
            Vector3 startTangent, Vector3 endTangent)
        {
            if (start.hasCustomRotation)
            {
                startTangent = start.rotation * Vector3.forward * startTangent.magnitude;
            }

            if (end.hasCustomRotation)
            {
                endTangent = end.rotation * Vector3.forward * endTangent.magnitude;
            }

            float t2 = t * t, t3 = t2 * t;
            return (((2f * t3) - (3f * t2) + 1f) * start.position) + ((t3 - (2f * t2) + t) * startTangent) +
                (((-2f * t3) + (3f * t2)) * end.position) + ((t3 - t2) * endTangent);
        }

        public static Quaternion GetNodeHandleRotation(int index, List<SplineNode> nodes, bool isClosed)
        {
            SplineNode node = nodes[index];
            if (node.hasCustomRotation || nodes.Count == 1)
            {
                return node.rotation;
            }

            float t = index / (float)Mathf.Max(1, isClosed ? nodes.Count : nodes.Count - 1);
            if (node.useWorldSpacePath)
            {
                return EvaluateWorldSpaceRotation(t, nodes, isClosed);
            }

            Vector3 tangent = EvaluateWorldSpaceTangent(t, nodes, isClosed);
            Vector3 up = Vector3.ProjectOnPlane(node.normal, tangent);
            return Quaternion.LookRotation(tangent, up.sqrMagnitude > 1e-6f ? up.normalized : GetStableWorldSpaceUp(tangent));
        }
        private static Vector3 EvaluateWorldSpaceTangent(float t, List<SplineNode> nodes, bool isClosed)
        {
            const float dt = 0.0025f;

            float tA;
            float tB;

            if (isClosed)
            {
                tA = Mathf.Repeat(t - dt, 1f);
                tB = Mathf.Repeat(t + dt, 1f);
            }
            else
            {
                tA = Mathf.Clamp01(t - dt);
                tB = Mathf.Clamp01(t + dt);

                if (Mathf.Abs(tB - tA) < 0.0001f)
                {
                    if (t <= 0.5f)
                    {
                        tA = 0f;
                        tB = Mathf.Min(1f, dt * 2f);
                    }
                    else
                    {
                        tA = Mathf.Max(0f, 1f - (dt * 2f));
                        tB = 1f;
                    }
                }
            }

            Vector3 tangent = EvaluatePath(tB, nodes, isClosed) - EvaluatePath(tA, nodes, isClosed);
            if (tangent.sqrMagnitude < 1e-8f)
            {
                int nearest = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(t) * (nodes.Count - 1)), 0, nodes.Count - 1);
                int before = Mathf.Max(0, nearest - 1);
                int after = Mathf.Min(nodes.Count - 1, nearest + 1);
                tangent = nodes[after].position - nodes[before].position;
            }

            return tangent.sqrMagnitude > 1e-8f ? tangent.normalized : Vector3.forward;
        }

        private static Vector3 GetStableWorldSpaceUp(Vector3 tangent)
        {
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, tangent);
            if (up.sqrMagnitude < 1e-6f)
            {
                up = Vector3.ProjectOnPlane(Vector3.forward, tangent);
            }
            if (up.sqrMagnitude < 1e-6f)
            {
                up = Vector3.ProjectOnPlane(Vector3.right, tangent);
            }

            return up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up;
        }
        private static Quaternion EvaluateTransportedRotation(float t, List<SplineNode> nodes, bool isClosed)
        {
            t = isClosed ? Mathf.Repeat(t, 1f) : Mathf.Clamp01(t);

            Vector3 tangent = EvaluateWorldSpaceTangent(0f, nodes, isClosed);
            Vector3 up = GetStableWorldSpaceUp(tangent);

            if (t <= 0.0001f)
            {
                return Quaternion.LookRotation(tangent, up);
            }

            int steps = Mathf.Clamp(Mathf.CeilToInt(nodes.Count * 16f * t), 1, 96);
            Vector3 previousTangent = tangent;

            for (int i = 1; i <= steps; i++)
            {
                float sampleT = t * (i / (float)steps);
                Vector3 nextTangent = EvaluateWorldSpaceTangent(sampleT, nodes, isClosed);

                Quaternion transport = Quaternion.FromToRotation(previousTangent, nextTangent);
                up = transport * up;
                up = Vector3.ProjectOnPlane(up, nextTangent);

                if (up.sqrMagnitude < 1e-6f)
                {
                    up = GetStableWorldSpaceUp(nextTangent);
                }
                else
                {
                    up.Normalize();
                }

                previousTangent = nextTangent;
            }

            return Quaternion.LookRotation(previousTangent, up);
        }

        private static float GetNodeRoll(int index, List<SplineNode> nodes, bool isClosed)
        {
            if (!nodes[index].hasCustomRotation)
            {
                return 0f;
            }

            float t = index / (float)Mathf.Max(1, isClosed ? nodes.Count : nodes.Count - 1);
            Quaternion basis = EvaluateTransportedRotation(t, nodes, isClosed);
            Vector3 tangent = basis * Vector3.forward;
            Vector3 desiredUp = Vector3.ProjectOnPlane(nodes[index].rotation * Vector3.up, tangent);
            return desiredUp.sqrMagnitude > 1e-6f
                ? Vector3.SignedAngle(basis * Vector3.up, desiredUp, tangent) : 0f;
        }

        private static Quaternion EvaluateWorldSpaceRotation(float t, List<SplineNode> nodes, bool isClosed)
        {
            t = isClosed ? Mathf.Repeat(t, 1f) : Mathf.Clamp01(t);
            Quaternion basis = EvaluateTransportedRotation(t, nodes, isClosed);
            int segments = isClosed ? nodes.Count : nodes.Count - 1;
            float f = t * segments;
            int index = Mathf.Min(Mathf.FloorToInt(f), segments - 1);
            int next = (index + 1) % nodes.Count;
            if (!nodes[index].hasCustomRotation && !nodes[next].hasCustomRotation)
            {
                return basis;
            }

            float roll = Mathf.LerpAngle(GetNodeRoll(index, nodes, isClosed), GetNodeRoll(next, nodes, isClosed), f - index);
            return basis * Quaternion.AngleAxis(roll, Vector3.forward);
        }

        public static Quaternion EvaluateRotation(float t, List<SplineNode> nodes, bool isClosed)
        {
            if (nodes == null || nodes.Count == 0)
            {
                return Quaternion.identity;
            }

            if (nodes.Count == 1)
            {
                return nodes[0].rotation;
            }

            if (nodes[0].useWorldSpacePath)
            {
                return EvaluateWorldSpaceRotation(t, nodes, isClosed);
            }

            int rotationSegments = isClosed ? nodes.Count : nodes.Count - 1;
            float rotationIndex = Mathf.Clamp01(t) * rotationSegments;
            int rotationStart = Mathf.Min(Mathf.FloorToInt(rotationIndex), rotationSegments - 1);
            int rotationEnd = (rotationStart + 1) % nodes.Count;
            if (nodes[rotationStart].hasCustomRotation || nodes[rotationEnd].hasCustomRotation)
            {
                Vector3 tangent = EvaluateWorldSpaceTangent(t, nodes, isClosed);
                Quaternion hint = Quaternion.Slerp(GetNodeHandleRotation(rotationStart, nodes, isClosed),
                    GetNodeHandleRotation(rotationEnd, nodes, isClosed), rotationIndex - rotationStart);
                Vector3 up = Vector3.ProjectOnPlane(hint * Vector3.up, tangent);
                return Quaternion.LookRotation(tangent, up.sqrMagnitude > 1e-6f ? up.normalized : GetStableWorldSpaceUp(tangent));
            }

            if (TryGetPlanetoidSphere(nodes, out Vector3 planetCenter, out _))
            {
                Vector3 spherePos = EvaluatePath(t, nodes, isClosed);
                Vector3 radialNormal = (spherePos - planetCenter).normalized;

                float dt = 0.005f;
                Vector3 pA = EvaluatePath(Mathf.Clamp01(t - dt), nodes, isClosed);
                Vector3 pB = EvaluatePath(Mathf.Clamp01(t + dt), nodes, isClosed);
                Vector3 tang = (pB - pA).normalized;
                if (tang.sqrMagnitude < 0.001f)
                {
                    tang = Vector3.forward;
                }

                Vector3 right = Vector3.Cross(radialNormal, tang).normalized;
                if (right.sqrMagnitude < 0.001f)
                {
                    right = Vector3.Cross(radialNormal, Vector3.up).normalized;
                    if (right.sqrMagnitude < 0.001f)
                    {
                        right = Vector3.Cross(radialNormal, Vector3.right).normalized;
                    }
                }
                radialNormal = Vector3.Cross(tang, right).normalized;
                return Quaternion.LookRotation(tang, radialNormal);
            }

            int segments = isClosed ? nodes.Count : nodes.Count - 1;
            float floatIndex = t * segments;
            int idx = Mathf.FloorToInt(floatIndex);
            float segmentT = floatIndex - idx;

            if (idx >= segments)
            {
                return isClosed ? nodes[0].rotation : nodes[^1].rotation;
            }

            int nextIdx = isClosed ? (idx + 1) % nodes.Count : Mathf.Min(idx + 1, nodes.Count - 1);
            return Quaternion.Slerp(nodes[idx].rotation, nodes[nextIdx].rotation, segmentT);
        }

        public static float EvaluateWidthMultiplier(float t, List<SplineNode> nodes, bool isClosed)
        {
            if (nodes == null || nodes.Count == 0)
            {
                return 1.0f;
            }

            if (nodes.Count == 1)
            {
                return Mathf.Max(0.05f, nodes[0].widthMultiplier);
            }

            int segments = isClosed ? nodes.Count : nodes.Count - 1;
            float floatIndex = Mathf.Clamp01(t) * segments;
            int idx = Mathf.FloorToInt(floatIndex);
            float segmentT = floatIndex - idx;

            if (idx >= segments)
            {
                return Mathf.Max(0.05f, isClosed ? nodes[0].widthMultiplier : nodes[^1].widthMultiplier);
            }

            int nextIdx = isClosed ? (idx + 1) % nodes.Count : Mathf.Min(idx + 1, nodes.Count - 1);
            float wA = Mathf.Max(0.05f, nodes[idx].widthMultiplier);
            float wB = Mathf.Max(0.05f, nodes[nextIdx].widthMultiplier);
            return Mathf.Lerp(wA, wB, Mathf.SmoothStep(0f, 1f, segmentT));
        }

        public static List<(float distance, float t, Vector3 pos)> BuildArcLengthLUT(List<SplineNode> nodes, bool isClosed, int samplesPerSegment)
        {
            if (nodes == null || nodes.Count < 2)
            {
                return new();
            }

            int segments = isClosed ? nodes.Count : nodes.Count - 1;
            int totalSamples = Mathf.Max(20, segments * samplesPerSegment);
            List<(float distance, float t, Vector3 pos)> lut = new(totalSamples + 1);

            Vector3 lastPos = EvaluatePath(0f, nodes, isClosed);
            float accumulatedDistance = 0f;
            lut.Add((0f, 0f, lastPos));

            for (int i = 1; i <= totalSamples; i++)
            {
                float t = (float)i / totalSamples;
                Vector3 curPos = EvaluatePath(t, nodes, isClosed);

                accumulatedDistance += Vector3.Distance(lastPos, curPos);
                lut.Add((accumulatedDistance, t, curPos));
                lastPos = curPos;
            }

            return lut;
        }

        public static List<(float distance, float t, Vector3 pos)> BuildStepRunLUT(
            List<SplineNode> nodes,
            bool isClosed,
            int samplesPerSegment)
        {
            if (nodes == null || nodes.Count < 2)
            {
                return new();
            }

            int segments = isClosed ? nodes.Count : nodes.Count - 1;
            int totalSamples = Mathf.Max(20, segments * samplesPerSegment);
            List<(float distance, float t, Vector3 pos)> lut = new(totalSamples + 1);

            bool isPlanetoid = TryGetPlanetoidSphere(nodes, out Vector3 planetCenter, out _);
            Vector3 lastPos = EvaluatePath(0f, nodes, isClosed);
            float accumulatedRun = 0f;
            lut.Add((0f, 0f, lastPos));

            for (int i = 1; i <= totalSamples; i++)
            {
                float t = (float)i / totalSamples;
                Vector3 curPos = EvaluatePath(t, nodes, isClosed);
                Vector3 delta = curPos - lastPos;

                Vector3 up = Vector3.up;
                if (isPlanetoid)
                {
                    Vector3 mid = (lastPos + curPos) * 0.5f;
                    Vector3 radial = mid - planetCenter;
                    if (radial.sqrMagnitude > 0.0001f)
                    {
                        up = radial.normalized;
                    }
                }

                accumulatedRun += Vector3.ProjectOnPlane(delta, up).magnitude;
                lut.Add((accumulatedRun, t, curPos));
                lastPos = curPos;
            }

            return lut;
        }

        private static float EvaluateStepRunAtT(
            float t,
            List<(float distance, float t, Vector3 pos)> stepRunLut)
        {
            if (stepRunLut == null || stepRunLut.Count < 2)
            {
                return 0f;
            }

            float scaled = Mathf.Clamp01(t) * (stepRunLut.Count - 1);
            int i0 = Mathf.Clamp(Mathf.FloorToInt(scaled), 0, stepRunLut.Count - 1);
            int i1 = Mathf.Min(i0 + 1, stepRunLut.Count - 1);
            float f = scaled - i0;

            return Mathf.Lerp(
                stepRunLut[i0].distance,
                stepRunLut[i1].distance,
                f);
        }

        private static float GetStairDirection(
            List<SplineNode> nodes,
            bool isClosed,
            List<(float distance, float t, Vector3 pos)> lut)
        {
            if (isClosed || lut == null || lut.Count < 2)
            {
                return 1f;
            }

            Vector3 start = lut[0].pos;
            Vector3 end = lut[^1].pos;
            float rise = TryGetPlanetoidSphere(nodes, out Vector3 stairPlanetCenter, out _)
                ? Vector3.Distance(end, stairPlanetCenter) -
                    Vector3.Distance(start, stairPlanetCenter)
                : end.y - start.y;
            return Mathf.Abs(rise) > 0.0001f
                ? Mathf.Sign(rise)
                : 1f;
        }

        private static float EvaluateStairLevel(
            float stepUnits,
            float riserBevel)
        {
            float nearestInt = Mathf.Round(stepUnits);
            if (Mathf.Abs(stepUnits - nearestInt) < 0.001f)
            {
                stepUnits = nearestInt;
            }

            float baseIdx = Mathf.Floor(stepUnits);
            float frac = stepUnits - baseIdx;
            float bevelRange = Mathf.Clamp01(riserBevel);
            bool hardRiser =
                bevelRange <=
                DPT_SurfaceMathUtility.HardRiserBevelThreshold;
            float treadLimit =
                hardRiser ? 1f : (1f - bevelRange);

            float nearestTread = baseIdx + treadLimit;
            if (!hardRiser &&
                Mathf.Abs(stepUnits - nearestTread) < 0.001f)
            {
                frac = treadLimit;
            }

            if (hardRiser || frac < treadLimit)
            {
                return baseIdx;
            }

            float riserT =
                Mathf.InverseLerp(treadLimit, 1f, frac);
            int bevelSegments =
                Mathf.Max(1, DPT_SurfaceMathUtility.StepBevelSegments);
            float scaled = Mathf.Clamp01(riserT) * bevelSegments;
            int segment = Mathf.Min(
                Mathf.FloorToInt(scaled),
                bevelSegments - 1);
            float localT = scaled - segment;

            float t0 = segment / (float)bevelSegments;
            float t1 = (segment + 1f) / bevelSegments;
            float y0 = t0 * t0 * (3f - (2f * t0));
            float y1 = t1 * t1 * (3f - (2f * t1));
            float roundedT = Mathf.Lerp(y0, y1, localT);

            return Mathf.Lerp(
                baseIdx,
                baseIdx + 1f,
                roundedT);
        }

        private static float EvaluateStairTargetElevationRelativeToSpline(
            float stepUnits,
            Vector3 cPos,
            List<SplineNode> nodes,
            bool isClosed,
            float stepHeight,
            float heightOffset,
            float riserBevel,
            float stairDirection)
        {
            float safeStepH = Mathf.Max(0.05f, stepHeight);
            float stairLevel =
                EvaluateStairLevel(stepUnits, riserBevel);

            Vector3 splineStartPos =
                EvaluatePath(0f, nodes, isClosed);

            float currentSplineRise =
                TryGetPlanetoidSphere(
                    nodes,
                    out Vector3 stepPlanetCenter,
                    out _)
                ? Vector3.Distance(cPos, stepPlanetCenter) -
                  Vector3.Distance(splineStartPos, stepPlanetCenter)
                : cPos.y - splineStartPos.y;

            float steppedElevGlobal =
                heightOffset +
                (stairDirection * stairLevel * safeStepH);

            return steppedElevGlobal - currentSplineRise;
        }

        public static Vector3 GetPointAtDistance(float distance, List<SplineNode> nodes, bool isClosed, float totalLength, List<(float distance, float t, Vector3 pos)> lut)
        {
            return lut == null || lut.Count == 0
                ? Vector3.zero
                : EvaluatePath(GetParameterAtDistance(distance, isClosed, totalLength, lut), nodes, isClosed);
        }

        public static float GetParameterAtDistance(float distance, bool isClosed, float totalLength, List<(float distance, float t, Vector3 pos)> lut)
        {
            if (lut == null || lut.Count == 0)
            {
                return 0f;
            }

            if (distance <= 0f)
            {
                return lut[0].t;
            }

            if (distance >= totalLength && !isClosed)
            {
                return lut[^1].t;
            }

            if (isClosed)
            {
                distance = Mathf.Repeat(distance, totalLength);
            }

            int low = 0;
            int high = lut.Count - 1;
            while (low <= high)
            {
                int mid = (low + high) / 2;
                if (lut[mid].distance < distance)
                {
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            int idx1 = Mathf.Clamp(low, 1, lut.Count - 1);
            int idx0 = idx1 - 1;

            float segDist = lut[idx1].distance - lut[idx0].distance;
            float factor = segDist > 0.0001f ? (distance - lut[idx0].distance) / segDist : 0f;
            float t = Mathf.Lerp(lut[idx0].t, lut[idx1].t, factor);

            return t;
        }
        public static void GetClosestPointOnSpline3D(
            Vector3 worldPos,
            List<SplineNode> nodes,
            bool isClosed,
            List<(float distance, float t, Vector3 pos)> lut,
            out float closestT,
            out Vector3 closestPos,
            out Vector3 tangent,
            out Vector3 right,
            out Vector3 up,
            out float distance3D)
        {
            closestT = 0f;
            closestPos = Vector3.zero;
            tangent = Vector3.forward;
            right = Vector3.right;
            up = Vector3.up;
            distance3D = float.MaxValue;

            if (lut == null || lut.Count < 2)
            {
                return;
            }

            float minSqrDist = float.MaxValue;
            int bestIdx = 0;

            for (int i = 0; i < lut.Count; i++)
            {
                float sqrD = (lut[i].pos - worldPos).sqrMagnitude;
                if (sqrD < minSqrDist)
                {
                    minSqrDist = sqrD;
                    bestIdx = i;
                }
            }

            int prevIdx = Mathf.Max(0, bestIdx - 1);
            int nextIdx = Mathf.Min(lut.Count - 1, bestIdx + 1);

            Vector3 segA = lut[prevIdx].pos;
            Vector3 segB = lut[bestIdx].pos;
            Vector3 v1 = segB - segA;
            float lenSq1 = v1.sqrMagnitude;
            float u1 = lenSq1 > 0.0001f ? Mathf.Clamp01(Vector3.Dot(worldPos - segA, v1) / lenSq1) : 0f;
            Vector3 proj1 = segA + (v1 * u1);
            float distSq1 = (worldPos - proj1).sqrMagnitude;

            Vector3 segC = lut[bestIdx].pos;
            Vector3 segD = lut[nextIdx].pos;
            Vector3 v2 = segD - segC;
            float lenSq2 = v2.sqrMagnitude;
            float u2 = lenSq2 > 0.0001f ? Mathf.Clamp01(Vector3.Dot(worldPos - segC, v2) / lenSq2) : 0f;
            Vector3 proj2 = segC + (v2 * u2);
            float distSq2 = (worldPos - proj2).sqrMagnitude;

            closestT = distSq1 < distSq2 ? Mathf.Lerp(lut[prevIdx].t, lut[bestIdx].t, u1) : Mathf.Lerp(lut[bestIdx].t, lut[nextIdx].t, u2);

            closestPos = EvaluatePath(closestT, nodes, isClosed);

            float dt = 0.005f;
            Vector3 pA = EvaluatePath(Mathf.Clamp01(closestT - dt), nodes, isClosed);
            Vector3 pB = EvaluatePath(Mathf.Clamp01(closestT + dt), nodes, isClosed);
            tangent = (pB - pA).normalized;
            if (tangent.sqrMagnitude < 0.001f)
            {
                tangent = Vector3.forward;
            }

            Quaternion curRot = EvaluateRotation(closestT, nodes, isClosed);
            Vector3 nodeUp = curRot * Vector3.up;
            right = Vector3.Cross(nodeUp, tangent).normalized;
            if (right.sqrMagnitude < 0.001f)
            {
                right = Vector3.Cross(Vector3.up, tangent).normalized;
            }
            up = Vector3.Cross(tangent, right).normalized;
        }
        public static void GetClosestPointOnSplinePlanar(
               Vector3 worldPos,
               List<SplineNode> nodes,
               bool isClosed,
               List<(float distance, float t, Vector3 pos)> lut,
               out float closestT,
               out Vector3 closestPos,
               out Vector3 tangent,
               out Vector3 right,
               out float planarDist)
        {
            GetClosestPointOnSplinePlanar(worldPos, nodes, isClosed, lut, out closestT, out closestPos, out tangent, out right, out _, out planarDist);
        }

        public static List<(float t, Vector3 pos, Vector3 tangent, Vector3 right, Vector3 up, float dist, float arcLen)> GetClosestPointsOnSplinePlanar(
             Vector3 worldPos,
             List<SplineNode> nodes,
             bool isClosed,
             List<(float distance, float t, Vector3 pos)> lut)
        {
            List<(float t, Vector3 pos, Vector3 tangent, Vector3 right, Vector3 up, float dist, float arcLen)> results = new();

            if (lut == null || lut.Count < 2)
            {
                return results;
            }

            Vector3 searchUp = Vector3.up;
            if (TryGetPlanetoidSphere(nodes, out Vector3 planetCenter, out _))
            {
                Vector3 radial = worldPos - planetCenter;
                if (radial.sqrMagnitude > 0.0001f)
                {
                    searchUp = radial.normalized;
                }
            }

            Vector3 ProjectPerp(Vector3 v)
            {
                return v - (searchUp * Vector3.Dot(v, searchUp));
            }

            Vector3 flatTarget = ProjectPerp(worldPos);
            int lutCount = lut.Count;
            List<int> localMinima = new(4);

            if (!isClosed)
            {
                if (lutCount == 1)
                {
                    localMinima.Add(0);
                }
                else
                {
                    float d0 = (ProjectPerp(lut[0].pos) - flatTarget).sqrMagnitude;
                    float d1 = (ProjectPerp(lut[1].pos) - flatTarget).sqrMagnitude;

                    if (d0 <= d1)
                    {
                        localMinima.Add(0);
                    }

                    for (int i = 1; i < lutCount - 1; i++)
                    {
                        float d2 = (ProjectPerp(lut[i + 1].pos) - flatTarget).sqrMagnitude;

                        if (d1 <= d0 && d1 <= d2)
                        {
                            localMinima.Add(i);
                        }

                        d0 = d1;
                        d1 = d2;
                    }

                    if (d1 <= d0)
                    {
                        localMinima.Add(lutCount - 1);
                    }
                }
            }
            else
            {
                int realCount = lutCount - 1;

                if (realCount <= 1)
                {
                    localMinima.Add(0);
                }
                else
                {
                    for (int i = 0; i < realCount; i++)
                    {
                        int prev = (i - 1 + realCount) % realCount;
                        int next = (i + 1) % realCount;

                        float prevDist =
                            (ProjectPerp(lut[prev].pos) - flatTarget).sqrMagnitude;

                        float curDist =
                            (ProjectPerp(lut[i].pos) - flatTarget).sqrMagnitude;

                        float nextDist =
                            (ProjectPerp(lut[next].pos) - flatTarget).sqrMagnitude;

                        if (curDist <= prevDist && curDist <= nextDist)
                        {
                            localMinima.Add(i);
                        }
                    }
                }
            }

            if (localMinima.Count == 0)
            {
                localMinima.Add(0);
            }
            foreach (int bestIdx in localMinima)
            {
                int realCount = isClosed ? lut.Count - 1 : lut.Count;

                int prevIdx;
                int nextIdx;

                if (isClosed)
                {
                    prevIdx = (bestIdx - 1 + realCount) % realCount;
                    nextIdx = (bestIdx + 1) % realCount;
                }
                else
                {
                    prevIdx = Mathf.Max(0, bestIdx - 1);
                    nextIdx = Mathf.Min(lut.Count - 1, bestIdx + 1);
                }

                Vector3 segA = ProjectPerp(lut[prevIdx].pos);
                Vector3 segB = ProjectPerp(lut[bestIdx].pos);

                Vector3 v1 = segB - segA;
                float lenSq1 = v1.sqrMagnitude;

                float u1 = lenSq1 > 0.0001f
                    ? Mathf.Clamp01(Vector3.Dot(flatTarget - segA, v1) / lenSq1)
                    : 0f;

                Vector3 proj1 = segA + (v1 * u1);
                float distSq1 = (flatTarget - proj1).sqrMagnitude;

                Vector3 segC = ProjectPerp(lut[bestIdx].pos);
                Vector3 segD = ProjectPerp(lut[nextIdx].pos);

                Vector3 v2 = segD - segC;
                float lenSq2 = v2.sqrMagnitude;

                float u2 = lenSq2 > 0.0001f
                    ? Mathf.Clamp01(Vector3.Dot(flatTarget - segC, v2) / lenSq2)
                    : 0f;

                Vector3 proj2 = segC + (v2 * u2);
                float distSq2 = (flatTarget - proj2).sqrMagnitude;

                float closestT;
                Vector3 closestPos;
                float closestArcLen;
                if (distSq1 < distSq2)
                {
                    closestPos = Vector3.Lerp(
                        lut[prevIdx].pos,
                        lut[bestIdx].pos,
                        u1);

                    if (isClosed && bestIdx == 0 && prevIdx == realCount - 1)
                    {
                        float wrappedT = Mathf.Lerp(
                            lut[prevIdx].t,
                            1f,
                            u1);

                        closestT = wrappedT;
                        closestArcLen = Mathf.Lerp(
                            lut[prevIdx].distance,
                            lut[realCount - 1].distance,
                            u1);
                    }
                    else
                    {
                        closestT = Mathf.Lerp(
                            lut[prevIdx].t,
                            lut[bestIdx].t,
                            u1);

                        closestArcLen = Mathf.Lerp(
                            lut[prevIdx].distance,
                            lut[bestIdx].distance,
                            u1);
                    }
                }
                else
                {
                    closestPos = Vector3.Lerp(
                        lut[bestIdx].pos,
                        lut[nextIdx].pos,
                        u2);

                    if (isClosed && bestIdx == realCount - 1 && nextIdx == 0)
                    {
                        closestT = Mathf.Lerp(
                            lut[bestIdx].t,
                            1f,
                            u2);

                        closestArcLen = Mathf.Lerp(
                            lut[bestIdx].distance,
                            lut[realCount - 1].distance,
                            u2);
                    }
                    else
                    {
                        closestT = Mathf.Lerp(
                            lut[bestIdx].t,
                            lut[nextIdx].t,
                            u2);

                        closestArcLen = Mathf.Lerp(
                            lut[bestIdx].distance,
                            lut[nextIdx].distance,
                            u2);
                    }
                }

                float dt = 0.005f;
                Vector3 pA = EvaluatePath(Mathf.Clamp01(closestT - dt), nodes, isClosed);
                Vector3 pB = EvaluatePath(Mathf.Clamp01(closestT + dt), nodes, isClosed);
                Vector3 tangent = (pB - pA).normalized;
                if (tangent.sqrMagnitude < 0.001f)
                {
                    tangent = Vector3.forward;
                }

                Quaternion curRot = EvaluateRotation(closestT, nodes, isClosed);
                Vector3 nodeUp = curRot * Vector3.up;
                Vector3 right = Vector3.Cross(nodeUp, tangent).normalized;
                if (right.sqrMagnitude < 0.001f)
                {
                    right = Vector3.Cross(Vector3.up, tangent).normalized;
                    if (right.sqrMagnitude < 0.001f)
                    {
                        right = Vector3.Cross(Vector3.right, tangent).normalized;
                    }
                }
                Vector3 up = Vector3.Cross(tangent, right).normalized;

                Vector3 diff = worldPos - closestPos;
                Vector3 surfDiff = diff - (up * Vector3.Dot(diff, up));

                bool isEndcap = false;
                if (!isClosed)
                {
                    if (closestT <= 0.0001f)
                    {
                        Vector3 startTang = (lut[1].pos - lut[0].pos).normalized;
                        if (Vector3.Dot(diff, -startTang) > 0f)
                        {
                            isEndcap = true;
                        }
                    }
                    else if (closestT >= 0.9999f)
                    {
                        Vector3 endTang = (lut[^1].pos - lut[^2].pos).normalized;
                        if (Vector3.Dot(diff, endTang) > 0f)
                        {
                            isEndcap = true;
                        }
                    }
                }

                float planarDist;
                if (isEndcap)
                {
                    planarDist = surfDiff.magnitude;
                }
                else
                {
                    Vector3 latVec = surfDiff - (tangent * Vector3.Dot(diff, tangent));
                    planarDist = latVec.magnitude;
                }

                results.Add((closestT, closestPos, tangent, right, up, planarDist, closestArcLen));
            }
            results.Sort((a, b) => a.dist.CompareTo(b.dist));
            List<(float t, Vector3 pos, Vector3 tangent, Vector3 right, Vector3 up, float dist, float arcLen)> deduped = new();
            const float dedupeTThreshold = 0.01f;
            foreach ((float t, Vector3 pos, Vector3 tangent, Vector3 right, Vector3 up, float dist, float arcLen) cand in results)
            {
                bool duplicate = false;
                foreach ((float t, Vector3 pos, Vector3 tangent, Vector3 right, Vector3 up, float dist, float arcLen) in deduped)
                {
                    if (Mathf.Abs(t - cand.t) < dedupeTThreshold)
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (!duplicate)
                {
                    deduped.Add(cand);
                }
            }

            return deduped;
        }
        public static void GetClosestPointOnSplinePlanar(
             Vector3 worldPos,
             List<SplineNode> nodes,
             bool isClosed,
             List<(float distance, float t, Vector3 pos)> lut,
             out float closestT,
             out Vector3 closestPos,
             out Vector3 tangent,
             out Vector3 right,
             out Vector3 up,
             out float planarDist)
        {
            List<(float t, Vector3 pos, Vector3 tangent, Vector3 right, Vector3 up, float dist, float arcLen)> candidates =
                GetClosestPointsOnSplinePlanar(worldPos, nodes, isClosed, lut);

            if (candidates.Count == 0)
            {
                closestT = 0f;
                closestPos = Vector3.zero;
                tangent = Vector3.forward;
                right = Vector3.right;
                up = Vector3.up;
                planarDist = float.MaxValue;
                return;
            }

            (closestT, closestPos, tangent, right, up, planarDist, _) = candidates[0];
        }
        public static int GetInsertionIndex(float t, int nodeCount, bool isClosed)
        {
            if (nodeCount < 2)
            {
                return nodeCount;
            }

            int segments = isClosed ? nodeCount : nodeCount - 1;
            float floatIndex = Mathf.Clamp01(t) * segments;
            int idx = Mathf.FloorToInt(floatIndex);
            return Mathf.Clamp(idx + 1, 1, isClosed ? nodeCount : nodeCount - 1);
        }
        public static bool TryGetSplinePointUnderCursor(
                    Vector2 mouseScreenPosition,
                    List<SplineNode> nodes,
                    bool isClosed,
                    float maxScreenDistancePixels,
                    out float pickT,
                    out Vector3 pickWorldPos)
        {
            pickT = 0f;
            pickWorldPos = Vector3.zero;

            if (nodes == null || nodes.Count < 2)
            {
                return false;
            }

            List<(float distance, float t, Vector3 pos)> lut = BuildArcLengthLUT(nodes, isClosed, 25);
            if (lut.Count < 2)
            {
                return false;
            }

            float minScreenDist = float.MaxValue;
            float bestT = 0f;
            Vector3 bestPos = Vector3.zero;

            for (int i = 0; i < lut.Count - 1; i++)
            {
                Vector3 p0 = lut[i].pos;
                Vector3 p1 = lut[i + 1].pos;

                Vector2 s0 = HandleUtility.WorldToGUIPoint(p0);
                Vector2 s1 = HandleUtility.WorldToGUIPoint(p1);

                float d = HandleUtility.DistancePointToLineSegment(mouseScreenPosition, s0, s1);
                if (d < minScreenDist)
                {
                    minScreenDist = d;
                    Vector2 seg = s1 - s0;
                    float segLenSq = seg.sqrMagnitude;
                    float factor = segLenSq > 0.0001f ? Mathf.Clamp01(Vector2.Dot(mouseScreenPosition - s0, seg) / segLenSq) : 0f;
                    bestT = Mathf.Lerp(lut[i].t, lut[i + 1].t, factor);
                    bestPos = Vector3.Lerp(p0, p1, factor);
                }
            }

            if (minScreenDist <= maxScreenDistancePixels)
            {
                pickT = bestT;
                pickWorldPos = bestPos;
                return true;
            }

            return false;
        }

        public static int InsertNodeAtT(List<SplineNode> nodes, float t, bool isClosed)
        {
            if (nodes == null || nodes.Count < 2)
            {
                return -1;
            }

            Vector3 pos = EvaluatePath(t, nodes, isClosed);
            Quaternion rot = EvaluateRotation(t, nodes, isClosed);
            Vector3 norm = rot * Vector3.up;
            float width = EvaluateWidthMultiplier(t, nodes, isClosed);

            SplineNode newNode = new(pos, norm, width)
            {
                rotation = rot
            };

            int insertIndex = GetInsertionIndex(t, nodes.Count, isClosed);
            nodes.Insert(insertIndex, newNode);
            return insertIndex;
        }

        public static int InsertMidpoint(List<SplineNode> nodes, int segmentIndex = 0, bool isClosed = false)
        {
            if (nodes == null || nodes.Count < 2)
            {
                return -1;
            }

            int segments = isClosed ? nodes.Count : nodes.Count - 1;
            segmentIndex = Mathf.Clamp(segmentIndex, 0, segments - 1);
            float t = (segmentIndex + 0.5f) / segments;
            return InsertNodeAtT(nodes, t, isClosed);
        }

        public static int InsertOrAppendNode(
            List<SplineNode> nodes,
            Vector3 worldPos,
            Vector3 normal,
            bool isClosed,
            float insertDistanceThreshold = 6.0f)
        {
            if (nodes == null)
            {
                return -1;
            }

            SplineNode newNode = new(worldPos, normal);

            if (nodes.Count < 2)
            {
                nodes.Add(newNode);
                return nodes.Count - 1;
            }

            List<(float distance, float t, Vector3 pos)> lut = BuildArcLengthLUT(nodes, isClosed, 20);
            GetClosestPointOnSpline3D(
                worldPos,
                nodes,
                isClosed,
                lut,
                out float closestT,
                out _,
                out _,
                out _,
                out _,
                out float distance3D);
            if (closestT > 0.02f && closestT < 0.98f && distance3D <= insertDistanceThreshold)
            {
                int insertIndex = GetInsertionIndex(closestT, nodes.Count, isClosed);
                nodes.Insert(insertIndex, newNode);
                return insertIndex;
            }

            nodes.Add(newNode);
            return nodes.Count - 1;
        }
        internal static float PathShoulderWeight(float distance, float halfWidth, float shoulderFraction)
        {
            if (shoulderFraction <= 0.01f)
            {
                return 0f;
            }

            float inner = halfWidth * Mathf.Clamp01(1f - shoulderFraction);
            if (distance <= inner)
            {
                return 0f;
            }

            return distance > halfWidth ? 1f : Mathf.SmoothStep(0f, 1f, (distance - inner) / Mathf.Max(0.001f, halfWidth - inner));
        }

        internal static float PathLateralInfluence(float distance, float halfWidth, float falloffWidth,
            BrushFalloffMode mode, float sharpness)
        {
            if (distance <= halfWidth)
            {
                return 1f;
            }

            if (distance > halfWidth + falloffWidth || falloffWidth <= 0.001f)
            {
                return 0f;
            }

            float t = (distance - halfWidth) / falloffWidth;
            float weight = mode switch
            {
                BrushFalloffMode.Hard => 1f,
                BrushFalloffMode.Linear => Mathf.Clamp01(1f - t),
                _ => Mathf.SmoothStep(1f, 0f, t)
            };
            if (sharpness > 0.5f)
            {
                weight = Mathf.Pow(weight, 1f + ((sharpness - 0.5f) * 2.5f));
            }
            else if (sharpness < 0.5f)
            {
                weight = Mathf.Pow(weight, 0.5f + sharpness);
            }

            return weight;
        }

        internal const float PathPreviewVisibility = 0.3f;

        internal static float PathVisibleHalfWidth(float halfWidth, float falloffWidth,
            BrushFalloffMode mode, float sharpness, float strength)
        {
            if (strength < PathPreviewVisibility)
            {
                return 0f;
            }

            if (falloffWidth <= 0.001f)
            {
                return halfWidth;
            }

            if (mode == BrushFalloffMode.Hard)
            {
                return halfWidth + falloffWidth;
            }

            float lower = halfWidth, upper = halfWidth + falloffWidth;
            for (int i = 0; i < 24; i++)
            {
                float middle = (lower + upper) * 0.5f;
                if (PathLateralInfluence(middle, halfWidth, falloffWidth, mode, sharpness) * strength >= PathPreviewVisibility)
                {
                    lower = middle;
                }
                else
                {
                    upper = middle;
                }
            }
            return lower;
        }

        internal static void PathPreviewBlendWeights(float distance, float halfWidth, float falloffWidth,
            bool shoulders, float shoulderFraction, BrushFalloffMode mode, float sharpness, float strength,
            out float roadWeight, out float shoulderWeight)
        {
            float influence = PathLateralInfluence(distance, halfWidth, falloffWidth, mode, sharpness) * strength;
            float bank = shoulders ? PathShoulderWeight(distance, halfWidth, shoulderFraction) : 0f;
            int a = 0, b = 1, c = 2;
            float wa = influence * (1f - bank), wb = influence * bank, wc = 1f - influence;
            DPT_GroundBrushUtility.CompactZeroWeightSlots(ref a, ref b, ref c, ref wa, ref wb, ref wc);
            roadWeight = (a == 0 ? wa : 0f) + (b == 0 ? wb : 0f) + (c == 0 ? wc : 0f);
            shoulderWeight = (a == 1 ? wa : 0f) + (b == 1 ? wb : 0f) + (c == 1 ? wc : 0f);
        }

        public static void PaintSplineBiome(
                             List<SplineNode> nodes,
                             bool isClosed,
                             float roadWidth,
                             float falloffWidth,
                             int targetGroundID,
                             List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
                             DPT_BiomeLibrary library,
                             GroundBrushSettings brushSettings,
                             float maxVerticalDistance = 6.0f,
                             bool useGradientRamp = false,
                             BiomeGradientRamp gradientRamp = null,
                             bool enableShoulderBiome = false,
                             int shoulderBiomeID = 0,
                             float shoulderWidthFraction = 0.35f,
                             bool allowSubdivision = true,
                             bool stairSurfaceMode = false,
                             float stairStepHeight = 0.3f,
                             float stairStepDepth = 0.6f,
                             float stairHeightOffset = 0f,
                             float stairRiserBevel = 0.2f)
        {
            using DPT_BiomeLibrary.BiomeQueryScope biomeQuery = library != null ? library.BeginBiomeQuery(brushSettings != null ? brushSettings.pipelineMode : SurfacePipelineMode.TerrainAtlas) : null;
            if (nodes == null || nodes.Count < 2 || tiles == null || tiles.Count == 0)
            {
                return;
            }

            List<(float distance, float t, Vector3 pos)> lut = BuildArcLengthLUT(nodes, isClosed, 25);
            if (lut == null || lut.Count < 2)
            {
                return;
            }

            List<(float distance, float t, Vector3 pos)> stairRunLut =
                stairSurfaceMode
                    ? BuildStepRunLUT(nodes, isClosed, 25)
                    : null;
            float stairDirection =
                stairSurfaceMode
                    ? GetStairDirection(nodes, isClosed, lut)
                    : 1f;
            float stairPaintProfileTolerance = Mathf.Clamp(
                brushSettings != null
                    ? brushSettings.maxEdgeLength * 0.35f
                    : 0.35f,
                0.2f,
                0.75f);

            float halfRoad = roadWidth * 0.5f;
            float maxNodeWidth = 1.0f;
            for (int n = 0; n < nodes.Count; n++)
            {
                if (nodes[n].widthMultiplier > maxNodeWidth)
                {
                    maxNodeWidth = nodes[n].widthMultiplier;
                }
            }
            float totalCorridor = (halfRoad * maxNodeWidth) + falloffWidth;

            Bounds splineBounds = new(nodes[0].position, Vector3.zero);
            for (int n = 1; n < nodes.Count; n++)
            {
                splineBounds.Encapsulate(nodes[n].position);
            }

            float paintVerticalReach = maxVerticalDistance;
            if (stairSurfaceMode && stairRunLut != null && stairRunLut.Count >= 2)
            {
                float totalStepRun = stairRunLut[^1].distance;
                float maxStepIndex =
                    Mathf.Ceil(totalStepRun / Mathf.Max(0.05f, stairStepDepth)) + 1f;
                float generatedStairReach =
                    Mathf.Abs(stairHeightOffset) +
                    (maxStepIndex * Mathf.Max(0.05f, stairStepHeight)) +
                    2f;
                paintVerticalReach =
                    Mathf.Max(paintVerticalReach, generatedStairReach);
            }

            Vector3 stairPaintPlanetCenter = Vector3.zero;
            bool stairPlanetoid =
                stairSurfaceMode &&
                TryGetPlanetoidSphere(
                    nodes,
                    out stairPaintPlanetCenter,
                    out _);
            float horizontalExpand =
                totalCorridor +
                (stairPlanetoid ? paintVerticalReach : maxVerticalDistance);
            splineBounds.Expand(new Vector3(
                horizontalExpand * 2f,
                (paintVerticalReach * 2f) + 4f,
                horizontalExpand * 2f));

            List<DPT_GroundBrushUtility.TerrainTileContext> affectedTiles = new(tiles.Count);
            for (int t = 0; t < tiles.Count; t++)
            {
                if (tiles[t].mesh != null)
                {
                    Bounds tileWorldBounds = DPT_MeshQueryCache.TransformBounds(tiles[t].mesh.bounds, tiles[t].transform.localToWorldMatrix);
                    if (tileWorldBounds.Intersects(splineBounds))
                    {
                        affectedTiles.Add(tiles[t]);
                    }
                }
            }

            if (affectedTiles.Count == 0)
            {
                return;
            }

            float rawSharpness = brushSettings != null ? brushSettings.blendSharpness : 0.3f;
            float sharpness = Mathf.Clamp01(rawSharpness) * 0.8f;
            if (brushSettings != null && brushSettings.isDustingMode)
            {
                sharpness = Mathf.Min(sharpness, 0.35f);
            }

            float rawStrength = brushSettings != null ? Mathf.Clamp01(brushSettings.strength) : 1.0f;
            float strokeStrength = Mathf.Pow(rawStrength, 1.3f);
            BrushFalloffMode falloffMode = brushSettings != null ? brushSettings.falloffMode : BrushFalloffMode.Smooth;
            bool isDusting = brushSettings != null && brushSettings.isDustingMode;
            bool isMultiBiome = brushSettings != null && brushSettings.enableMultiBiomeBrush &&
                                brushSettings.multiBiomeSelection != null && brushSettings.multiBiomeSelection.Count >= 2;

            DPT_UndoUtility.RecordTilesUndo(affectedTiles, "Paint Spline Road Biome");
            bool topologyChanged = false;
            if (allowSubdivision &&
                !stairSurfaceMode &&
                brushSettings != null &&
                brushSettings.enableDynamicTopology)
            {
                int maxPasses = 4;
                HashSet<int> modifiedTileIndices = new();

                for (int pass = 0; pass < maxPasses; pass++)
                {
                    bool anySubdivided = false;
                    for (int t = 0; t < affectedTiles.Count; t++)
                    {
                        if (DPT_SurfaceMathUtility.SubdivideSplineCorridor(affectedTiles[t].mesh, nodes, isClosed, totalCorridor, brushSettings.maxEdgeLength, affectedTiles[t].transform, maxVerticalDistance))
                        {
                            anySubdivided = true;
                            topologyChanged = true;
                            _ = modifiedTileIndices.Add(t);
                        }
                    }

                    if (!anySubdivided)
                    {
                        break;
                    }
                }

                foreach (int tIdx in modifiedTileIndices)
                {
                    if (affectedTiles[tIdx].gameObject != null)
                    {
                        DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(affectedTiles[tIdx].gameObject, affectedTiles[tIdx].mesh);
                    }
                    if (affectedTiles[tIdx].collider != null)
                    {
                        affectedTiles[tIdx].collider.sharedMesh = null;
                        affectedTiles[tIdx].collider.sharedMesh = affectedTiles[tIdx].mesh;
                    }
                }
            }

            List<Vector3> verts = new();
            List<Vector3> norms = new();
            List<int> tris = new();
            List<Color32> cols = new();
            List<Vector4> uv2 = new();

            for (int t = 0; t < affectedTiles.Count; t++)
            {
                DPT_GroundBrushUtility.TerrainTileContext tile = affectedTiles[t];
                Mesh mesh = tile.mesh;

                verts.Clear();
                norms.Clear();
                tris.Clear();
                cols.Clear();
                uv2.Clear();

                mesh.GetVertices(verts);
                mesh.GetNormals(norms);
                mesh.GetTriangles(tris, 0);
                mesh.GetColors(cols);
                mesh.GetUVs(2, uv2);

                int count = verts.Count;
                int triCount = tris.Count;
                DPT_BrushMeshCache.Data geometry = DPT_BrushMeshCache.Get(mesh);
                List<int> vertexCandidates = geometry != null ? DPT_MeshQueryCache.VerticesInWorldBounds(geometry, tile.transform, splineBounds) : null;
                List<int> candidateFaces = vertexCandidates != null ? geometry.IncidentTriangles(vertexCandidates) : null;

                if (cols.Count != count)
                {
                    cols.Clear();
                    for (int i = 0; i < count; i++)
                    {
                        cols.Add(new Color32(0, 0, 0, 255));
                    }
                    mesh.SetColors(cols);
                }

                if (uv2 == null || uv2.Count != count)
                {
                    uv2 = new List<Vector4>(count);
                    for (int i = 0; i < count; i++)
                    {
                        uv2.Add(new Vector4(1f, -99.0f, 0.0f, 0f));
                    }
                    mesh.SetUVs(2, uv2);
                }

                Matrix4x4 l2w = tile.transform.localToWorldMatrix;
                Color32[] origColors = cols.ToArray();
                Vector4[] origUV2 = uv2.ToArray();
                float[] vertInfluences = new float[count];
                float[] vertT = new float[count];
                float[] vertDist = new float[count];
                bool anyAffected = false;

                for (int candidate = 0; candidate < (vertexCandidates != null ? vertexCandidates.Count : count); candidate++)
                {
                    int i = vertexCandidates != null ? vertexCandidates[candidate] : candidate;
                    Vector3 wPos = l2w.MultiplyPoint3x4(verts[i]);
                    if (!splineBounds.Contains(wPos))
                    {
                        vertInfluences[i] = 0f;
                        continue;
                    }

                    Vector3 wNorm = (norms.Count == count) ? l2w.MultiplyVector(norms[i]).normalized : Vector3.up;

                    List<(float t, Vector3 pos, Vector3 tangent, Vector3 right, Vector3 up, float dist, float arcLen)> candidates =
                        GetClosestPointsOnSplinePlanar(wPos, nodes, isClosed, lut);

                    float cT = 0f, dist = float.MaxValue, cArcLen = 0f;
                    Vector3 cPos = Vector3.zero, cUp = Vector3.up;
                    bool foundCandidate = false;
                    float bestCandidateScore = float.MaxValue;
                    foreach ((float candT, Vector3 candPos, Vector3 candTangent, Vector3 candRight, Vector3 candUp, float candDist, float candArcLen) in candidates)
                    {
                        float candNodeWidthMul = EvaluateWidthMultiplier(candT, nodes, isClosed);
                        float candLocalTotalCorridor = (halfRoad * candNodeWidthMul) + falloffWidth;
                        if (candDist > candLocalTotalCorridor)
                        {
                            continue;
                        }

                        float candidateScore;

                        if (stairSurfaceMode)
                        {
                            if (Vector3.Dot(wNorm, candUp) < -0.1f)
                            {
                                continue;
                            }

                            Vector3 paintAxis = Vector3.up;
                            if (stairPlanetoid)
                            {
                                Vector3 radial =
                                    wPos - stairPaintPlanetCenter;
                                if (radial.sqrMagnitude > 0.0001f)
                                {
                                    paintAxis = radial.normalized;
                                }
                            }

                            float currentElevation =
                                Vector3.Dot(wPos - candPos, paintAxis);
                            float targetElevation =
                                EvaluateStairTargetElevationRelativeToSpline(
                                    EvaluateStepRunAtT(candT, stairRunLut) /
                                        Mathf.Max(0.05f, stairStepDepth),
                                    candPos,
                                    nodes,
                                    isClosed,
                                    stairStepHeight,
                                    stairHeightOffset,
                                    stairRiserBevel,
                                    stairDirection);
                            float profileError =
                                Mathf.Abs(currentElevation - targetElevation);

                            if (profileError > stairPaintProfileTolerance)
                            {
                                continue;
                            }

                            candidateScore =
                                (candDist * candDist) +
                                (profileError * profileError);
                        }
                        else
                        {
                            float verticalOffset =
                                Mathf.Abs(
                                    Vector3.Dot(
                                        wPos - candPos,
                                        candUp));
                            if (verticalOffset > maxVerticalDistance ||
                                Vector3.Dot(wNorm, candUp) < -0.1f)
                            {
                                continue;
                            }

                            candidateScore = candDist;
                        }

                        if (candidateScore < bestCandidateScore)
                        {
                            bestCandidateScore = candidateScore;
                            cT = candT;
                            cPos = candPos;
                            cUp = candUp;
                            dist = candDist;
                            cArcLen = candArcLen;
                            foundCandidate = true;

                            if (!stairSurfaceMode)
                            {
                                break;
                            }
                        }
                    }

                    if (!foundCandidate)
                    {
                        vertInfluences[i] = 0f;
                        continue;
                    }

                    vertT[i] = cT;
                    vertDist[i] = dist;

                    float longFactor = 1.0f;
                    if (!isClosed && lut.Count >= 2)
                    {
                        float totalPathLength = lut[^1].distance;
                        float capZone = Mathf.Max(falloffWidth, 0.01f);

                        if (cArcLen < capZone)
                        {
                            Vector3 startPos = lut[0].pos;
                            Vector3 startTang = (lut[1].pos - lut[0].pos).normalized;
                            float startPast = Vector3.Dot(wPos - startPos, -startTang);
                            if (startPast > 0f)
                            {
                                longFactor = falloffWidth > 0.001f ? Mathf.SmoothStep(1.0f, 0.0f, startPast / falloffWidth) : 0f;
                            }
                        }

                        if (totalPathLength - cArcLen < capZone)
                        {
                            Vector3 endPos = lut[^1].pos;
                            Vector3 endTang = (lut[^1].pos - lut[^2].pos).normalized;
                            float endPast = Vector3.Dot(wPos - endPos, endTang);
                            if (endPast > 0f)
                            {
                                longFactor = Mathf.Min(longFactor, falloffWidth > 0.001f ? Mathf.SmoothStep(1.0f, 0.0f, endPast / falloffWidth) : 0f);
                            }
                        }
                    }

                    if (longFactor <= 0.001f)
                    {
                        vertInfluences[i] = 0f;
                        continue;
                    }

                    float nodeWidthMul = EvaluateWidthMultiplier(cT, nodes, isClosed);
                    float localHalfRoad = halfRoad * nodeWidthMul;
                    float localTotalCorridor = localHalfRoad + falloffWidth;

                    float latFactor = PathLateralInfluence(dist, localHalfRoad, falloffWidth, falloffMode, rawSharpness);

                    float inf = latFactor * longFactor * strokeStrength;
                    vertInfluences[i] = inf;
                    if (inf > 0.001f)
                    {
                        anyAffected = true;
                    }
                }

                if (!anyAffected)
                {
                    continue;
                }
                HashSet<int> paintFaces = new();
                List<(int offset, int i0, int i1, int i2)> paintFaceSources = new();
                for (int candidate = 0; candidate < (candidateFaces != null ? candidateFaces.Count : triCount / 3); candidate++)
                {
                    int offset = candidateFaces != null ? candidateFaces[candidate] : candidate * 3;
                    int i0 = tris[offset], i1 = tris[offset + 1], i2 = tris[offset + 2];
                    if (vertInfluences[i0] <= 0.0001f && vertInfluences[i1] <= 0.0001f && vertInfluences[i2] <= 0.0001f)
                    {
                        continue;
                    }

                    _ = paintFaces.Add(offset / 3);
                    paintFaceSources.Add((offset, i0, i1, i2));
                }
                if (DPT_SurfaceVertexSharing.PrepareFaces(mesh, tile.transform, paintFaces))
                {
                    verts.Clear(); norms.Clear(); tris.Clear(); cols.Clear(); uv2.Clear();
                    mesh.GetVertices(verts); mesh.GetNormals(norms); mesh.GetTriangles(tris, 0);
                    mesh.GetColors(cols); mesh.GetUVs(2, uv2);
                    count = verts.Count;
                    System.Array.Resize(ref vertInfluences, count);
                    System.Array.Resize(ref vertT, count);
                    System.Array.Resize(ref vertDist, count);
                    HashSet<int> paintedVertices = new();
                    foreach ((int offset, int i0, int i1, int i2) in paintFaceSources)
                    {
                        void CopyInfluence(int corner, int original)
                        {
                            int vertex = tris[offset + corner];
                            vertInfluences[vertex] = vertInfluences[original];
                            vertT[vertex] = vertT[original];
                            vertDist[vertex] = vertDist[original];
                            _ = paintedVertices.Add(vertex);
                        }
                        CopyInfluence(0, i0); CopyInfluence(1, i1); CopyInfluence(2, i2);
                    }
                    vertexCandidates = new List<int>(paintedVertices);
                    candidateFaces = new List<int>(paintFaceSources.Count);
                    foreach ((int offset, int i0, int i1, int i2) in paintFaceSources)
                    {
                        candidateFaces.Add(offset);
                    }

                    origColors = cols.ToArray(); origUV2 = uv2.ToArray();
                }

                Dictionary<int, Dictionary<int, float>> vertBiomeVotes = new();
                for (int candidate = 0; candidate < (candidateFaces != null ? candidateFaces.Count : triCount / 3); candidate++)
                {
                    int tIdx = candidateFaces != null ? candidateFaces[candidate] : candidate * 3;
                    int i0 = tris[tIdx];
                    int i1 = tris[tIdx + 1];
                    int i2 = tris[tIdx + 2];

                    float inf0 = vertInfluences[i0];
                    float inf1 = vertInfluences[i1];
                    float inf2 = vertInfluences[i2];

                    if (inf0 <= 0.0001f && inf1 <= 0.0001f && inf2 <= 0.0001f)
                    {
                        continue;
                    }

                    Dictionary<int, float> triBiomeWeights = new();
                    void GatherVertBiomes(int vIdx)
                    {
                        Color32 c = origColors[vIdx];
                        Vector4 u = origUV2[vIdx];
                        float w0 = Mathf.Clamp01(u.x);
                        float w1 = Mathf.Clamp01(u.w);
                        float w2 = Mathf.Clamp01(1f - w0 - w1);

                        void AddW(int bID, float w)
                        {
                            if (w <= 0.005f)
                            {
                                return;
                            }

                            if (triBiomeWeights.ContainsKey(bID))
                            {
                                triBiomeWeights[bID] += w;
                            }
                            else
                            {
                                triBiomeWeights[bID] = w;
                            }
                        }
                        AddW(c.r, w0);
                        AddW(c.g, w1);
                        AddW(c.b, w2);
                    }
                    GatherVertBiomes(i0);
                    GatherVertBiomes(i1);
                    GatherVertBiomes(i2);

                    List<int> targetBiomes = new();
                    if (isMultiBiome)
                    {
                        Vector3 triCenterLocal = (verts[i0] + verts[i1] + verts[i2]) / 3f;
                        Vector3 triCenterWorld = l2w.MultiplyPoint3x4(triCenterLocal);
                        brushSettings.PickBiomeBlendAtWorldPos(triCenterWorld, out int bA, out int bB, out _);
                        targetBiomes.Add(bA);
                        if (bB != bA)
                        {
                            targetBiomes.Add(bB);
                        }
                    }
                    else if (useGradientRamp || enableShoulderBiome)
                    {
                        int coreA = targetGroundID, coreB = targetGroundID;
                        float coreWA = 1.0f, coreWB = 0.0f;

                        bool touchesCore = false;
                        bool touchesBank = false;

                        int[] triCorners = { i0, i1, i2 };
                        for (int c = 0; c < 3; c++)
                        {
                            int cVert = triCorners[c];
                            float cT = vertT[cVert];
                            float cDist = vertDist[cVert];
                            float cNodeWidth = EvaluateWidthMultiplier(cT, nodes, isClosed);
                            float cHalf = halfRoad * cNodeWidth;

                            if (useGradientRamp && gradientRamp != null && gradientRamp.stops.Count > 0)
                            {
                                gradientRamp.Evaluate(cT, sharpness, out coreA, out coreB, out coreWA, out coreWB);
                            }

                            if (enableShoulderBiome && shoulderWidthFraction > 0.01f)
                            {
                                float uStart = Mathf.Clamp01(1.0f - shoulderWidthFraction);
                                if (cDist <= cHalf * uStart)
                                {
                                    touchesCore = true;
                                }
                                else if (cDist <= cHalf + falloffWidth)
                                {
                                    touchesBank = true;
                                    if (cDist < cHalf)
                                    {
                                        touchesCore = true;
                                    }
                                }
                            }
                            else
                            {
                                if (cDist <= cHalf + falloffWidth)
                                {
                                    touchesCore = true;
                                }
                            }
                        }

                        if (touchesCore)
                        {
                            if (coreWA > 0.05f)
                            {
                                targetBiomes.Add(coreA);
                            }

                            if (coreWB > 0.05f && coreB != coreA)
                            {
                                targetBiomes.Add(coreB);
                            }
                        }
                        if (touchesBank)
                        {
                            targetBiomes.Add(shoulderBiomeID);
                        }
                    }
                    else
                    {
                        targetBiomes.Add(targetGroundID);
                    }

                    HashSet<int> selectedBiomes = new(targetBiomes);
                    List<int> sortedExisting = System.Linq.Enumerable.ToList(
                        System.Linq.Enumerable.Select(
                            System.Linq.Enumerable.OrderByDescending(triBiomeWeights, kv => kv.Value),
                            kv => kv.Key));

                    for (int s = 0; s < sortedExisting.Count && selectedBiomes.Count < 3; s++)
                    {
                        _ = selectedBiomes.Add(sortedExisting[s]);
                    }

                    DPT_GroundBrushUtility.CastTriangleBiomeVotes(selectedBiomes, i0, i1, i2, vertBiomeVotes);
                }

                DPT_GroundBrushUtility.ResolveBiomeSlotsAndRemapWeights(vertBiomeVotes, origColors, origUV2, library, cols, uv2);

                for (int candidate = 0; candidate < (vertexCandidates != null ? vertexCandidates.Count : count); candidate++)
                {
                    int i = vertexCandidates != null ? vertexCandidates[candidate] : candidate;
                    float inf = vertInfluences[i];
                    if (inf <= 0.0001f)
                    {
                        continue;
                    }

                    Color32 c = cols[i];
                    int id0 = c.r, id1 = c.g, id2 = c.b;

                    Vector4 uv = uv2[i];
                    float w0 = Mathf.Clamp01(uv.x);
                    float w1 = Mathf.Clamp01(uv.w);
                    float w2 = Mathf.Clamp01(1f - w0 - w1);

                    if (isMultiBiome)
                    {
                        Vector3 wPos = l2w.MultiplyPoint3x4(verts[i]);
                        brushSettings.PickBiomeBlendAtWorldPos(wPos, out int bA, out int bB, out float tw);

                        float target_w0 = (id0 == bA) ? (1f - tw) : ((id0 == bB) ? tw : 0f);
                        float target_w1 = (id1 == bA) ? (1f - tw) : ((id1 == bB) ? tw : 0f);
                        float target_w2 = (id2 == bA) ? (1f - tw) : ((id2 == bB) ? tw : 0f);

                        w0 = Mathf.Lerp(w0, target_w0, inf);
                        w1 = Mathf.Lerp(w1, target_w1, inf);
                        w2 = Mathf.Lerp(w2, target_w2, inf);
                    }
                    else if (isDusting)
                    {
                        int slot = (id0 == targetGroundID) ? 0 : (id1 == targetGroundID ? 1 : (id2 == targetGroundID ? 2 : -1));
                        if (slot != -1)
                        {
                            float targetDust = Mathf.Clamp01(brushSettings.dustingAmount);
                            float currentW = slot == 0 ? w0 : (slot == 1 ? w1 : w2);
                            float newW = Mathf.Lerp(currentW, targetDust, inf);

                            float remainingTarget = Mathf.Max(0.0001f, 1.0f - newW);
                            float otherSum = (slot == 0 ? 0f : w0) + (slot == 1 ? 0f : w1) + (slot == 2 ? 0f : w2);

                            if (otherSum > 0.0001f)
                            {
                                if (slot == 0)
                                {
                                    w0 = newW;
                                    w1 = w1 / otherSum * remainingTarget;
                                    w2 = w2 / otherSum * remainingTarget;
                                }
                                else if (slot == 1)
                                {
                                    w1 = newW;
                                    w0 = w0 / otherSum * remainingTarget;
                                    w2 = w2 / otherSum * remainingTarget;
                                }
                                else
                                {
                                    w2 = newW;
                                    w0 = w0 / otherSum * remainingTarget;
                                    w1 = w1 / otherSum * remainingTarget;
                                }
                            }
                            else
                            {
                                if (slot == 0) { w0 = newW; w1 = remainingTarget; w2 = 0f; }
                                else if (slot == 1) { w1 = newW; w0 = remainingTarget; w2 = 0f; }
                                else { w2 = newW; w0 = remainingTarget; w1 = 0f; }
                            }
                        }
                    }
                    else if (useGradientRamp || enableShoulderBiome)
                    {
                        float vCT = vertT[i];
                        float vDist = vertDist[i];
                        float vNodeWidth = EvaluateWidthMultiplier(vCT, nodes, isClosed);
                        float vHalfRoad = halfRoad * vNodeWidth;

                        int coreA = targetGroundID, coreB = targetGroundID;
                        float coreWA = 1.0f, coreWB = 0.0f;
                        if (useGradientRamp && gradientRamp != null && gradientRamp.stops.Count > 0)
                        {
                            gradientRamp.Evaluate(vCT, sharpness, out coreA, out coreB, out coreWA, out coreWB);
                        }

                        int tA = coreA, tB = coreB, tC = shoulderBiomeID;
                        float wTargetA = coreWA, wTargetB = coreWB, wTargetC = 0f;

                        if (enableShoulderBiome && shoulderWidthFraction > 0.01f)
                        {
                            float bankT = PathShoulderWeight(vDist, vHalfRoad, shoulderWidthFraction);
                            wTargetA = coreWA * (1.0f - bankT);
                            wTargetB = coreWB * (1.0f - bankT);
                            wTargetC = bankT;
                        }

                        float target_w0 = (id0 == tA ? wTargetA : 0f) + (id0 == tB ? wTargetB : 0f) + (id0 == tC ? wTargetC : 0f);
                        float target_w1 = (id1 == tA ? wTargetA : 0f) + (id1 == tB ? wTargetB : 0f) + (id1 == tC ? wTargetC : 0f);
                        float target_w2 = (id2 == tA ? wTargetA : 0f) + (id2 == tB ? wTargetB : 0f) + (id2 == tC ? wTargetC : 0f);

                        w0 = Mathf.Lerp(w0, target_w0, inf);
                        w1 = Mathf.Lerp(w1, target_w1, inf);
                        w2 = Mathf.Lerp(w2, target_w2, inf);
                    }
                    else
                    {
                        int slot = (id0 == targetGroundID) ? 0 : (id1 == targetGroundID ? 1 : (id2 == targetGroundID ? 2 : -1));
                        if (slot != -1)
                        {
                            w0 = Mathf.Lerp(w0, slot == 0 ? 1f : 0f, inf);
                            w1 = Mathf.Lerp(w1, slot == 1 ? 1f : 0f, inf);
                            w2 = Mathf.Lerp(w2, slot == 2 ? 1f : 0f, inf);
                        }
                    }
                    float sum = w0 + w1 + w2;
                    if (sum > 0.0001f) { w0 /= sum; w1 /= sum; } else { w0 = 1f; w1 = 0f; }

                    DPT_GroundBrushUtility.CompactZeroWeightSlots(ref id0, ref id1, ref id2, ref w0, ref w1, ref w2);
                    cols[i] = new Color32((byte)id0, (byte)id1, (byte)id2, c.a);

                    uv2[i] = new Vector4(w0, -99.0f, sharpness, w1);
                }

                HashSet<int> modifiedVertIndices = new(vertBiomeVotes.Keys);
                for (int candidate = 0; candidate < (candidateFaces != null ? candidateFaces.Count : triCount / 3); candidate++)
                {
                    int tri = candidateFaces != null ? candidateFaces[candidate] : candidate * 3;
                    int i0 = tris[tri], i1 = tris[tri + 1], i2 = tris[tri + 2];
                    bool touchesModified = modifiedVertIndices.Contains(i0) ||
                                           modifiedVertIndices.Contains(i1) ||
                                           modifiedVertIndices.Contains(i2);

                    if (!touchesModified && vertInfluences[i0] <= 0.0001f && vertInfluences[i1] <= 0.0001f && vertInfluences[i2] <= 0.0001f)
                    {
                        continue;
                    }

                    Vector4 u0 = uv2[i0]; u0.z = sharpness; uv2[i0] = u0;
                    Vector4 u1 = uv2[i1]; u1.z = sharpness; uv2[i1] = u1;
                    Vector4 u2 = uv2[i2]; u2.z = sharpness; uv2[i2] = u2;
                }

                DPT_GroundBrushUtility.PropagateHarmonizeBoundary(tris, cols, uv2, library, modifiedVertIndices);

                tile.mesh.SetColors(cols);
                tile.mesh.SetUVs(2, uv2);
                tile.mesh.UploadMeshData(false);
                EditorUtility.SetDirty(tile.mesh);
            }

            if (affectedTiles.Count > 1)
            {
                DPT_TileSeamLedger.EnsureSeamsForTileSet(affectedTiles);
                DPT_GroundBrushUtility.SynchronizeTileBoundaries(affectedTiles);
            }

            string seamFolder = affectedTiles[0].gameObject != null ? DPT_TileSeamLedger.GetTerrainFolderForTile(affectedTiles[0].gameObject) : null;
            if (!string.IsNullOrEmpty(seamFolder))
            {
                DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(seamFolder);
            }
            if (topologyChanged)
            {
                DPT_SurfaceMeshProcessor.RebakeWorldUVs(affectedTiles, null, brushSettings != null && brushSettings.isSmoothShaded, recalculateNormals: false);
            }
            else
            {
                DPT_SurfaceMeshProcessor.FinalizePaintedTiles(affectedTiles, null, brushSettings != null && brushSettings.isSmoothShaded);
            }
        }

        public static void SculptSplineTerrain(
                            List<SplineNode> nodes,
                            bool isClosed,
                            float roadWidth,
                            float falloffWidth,
                            float strength,
                            SplineSculptMode sculptMode,
                            float heightOffset,
                            SplineCrossSection crossSection,
                            float crownHeight,
                            float trenchDepth,
                            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
                            bool isSmooth = true,
                            bool enableDynamicTopology = false,
                            float maxEdgeLength = 2.0f,
                            float maxVerticalDistance = 6.0f,
                            float stepHeight = 0.3f,
                            float riserBevel = 0.2f,
                            BrushFalloffMode falloffMode = BrushFalloffMode.Smooth,
                            float edgeSmoothing = 0.5f,
                            float stepDepth = 0.6f)
        {
            if (nodes == null || nodes.Count < 2 || tiles == null || tiles.Count == 0)
            {
                return;
            }

            List<(float distance, float t, Vector3 pos)> lut = BuildArcLengthLUT(nodes, isClosed, 25);
            if (lut == null || lut.Count < 2)
            {
                return;
            }

            List<(float distance, float t, Vector3 pos)> stepRunLut =
                sculptMode == SplineSculptMode.Steps
                    ? BuildStepRunLUT(nodes, isClosed, 25)
                    : null;

            float stairDirection =
                sculptMode == SplineSculptMode.Steps
                    ? GetStairDirection(nodes, isClosed, lut)
                    : 1f;

            float halfRoad = roadWidth * 0.5f;
            float maxNodeWidth = 1.0f;
            for (int n = 0; n < nodes.Count; n++)
            {
                if (nodes[n].widthMultiplier > maxNodeWidth)
                {
                    maxNodeWidth = nodes[n].widthMultiplier;
                }
            }
            float totalCorridor = (halfRoad * maxNodeWidth) + falloffWidth;
            strength = Mathf.Clamp01(strength);

            Bounds splineBounds = new(nodes[0].position, Vector3.zero);
            for (int n = 1; n < nodes.Count; n++)
            {
                splineBounds.Encapsulate(nodes[n].position);
            }
            splineBounds.Expand(new Vector3((totalCorridor + maxVerticalDistance) * 2f, (maxVerticalDistance * 2f) + 2f, (totalCorridor + maxVerticalDistance) * 2f));

            List<DPT_GroundBrushUtility.TerrainTileContext> affectedTiles = new(tiles.Count);
            for (int t = 0; t < tiles.Count; t++)
            {
                if (tiles[t].mesh != null)
                {
                    Bounds tileWorldBounds = DPT_MeshQueryCache.TransformBounds(tiles[t].mesh.bounds, tiles[t].transform.localToWorldMatrix);
                    if (tileWorldBounds.Intersects(splineBounds))
                    {
                        affectedTiles.Add(tiles[t]);
                    }
                }
            }

            if (affectedTiles.Count == 0)
            {
                return;
            }

            string undoName = sculptMode switch
            {
                SplineSculptMode.RaiseEmbankment => "Raise Spline Embankment",
                SplineSculptMode.CarveTrench => "Carve Spline Trench",
                SplineSculptMode.SmoothCorridor => "Smooth Spline Corridor",
                SplineSculptMode.Steps => "Carve Spline Steps",
                _ => "Grade Spline Road Terrain"
            };

            DPT_UndoUtility.RecordTilesUndo(tiles, undoName);

            if (enableDynamicTopology || sculptMode == SplineSculptMode.Steps)
            {
                HashSet<int> subdividedTileIndices = new();

                if (sculptMode == SplineSculptMode.Steps)
                {
                    if (enableDynamicTopology)
                    {
                        const int densityPasses = 2;
                        for (int pass = 0; pass < densityPasses; pass++)
                        {
                            bool anyDensitySplit = false;

                            for (int t = 0; t < affectedTiles.Count; t++)
                            {
                                bool subdivided = DPT_SurfaceMathUtility.SubdivideSplineCorridor(
                                    affectedTiles[t].mesh,
                                    nodes,
                                    isClosed,
                                    totalCorridor,
                                    maxEdgeLength,
                                    affectedTiles[t].transform,
                                    maxVerticalDistance);

                                if (subdivided)
                                {
                                    anyDensitySplit = true;
                                    _ = subdividedTileIndices.Add(t);
                                }
                            }

                            if (!anyDensitySplit)
                            {
                                break;
                            }
                        }
                    }

                    DPT_SurfaceMathUtility.StepBoundaryParams stepBoundaryParams =
                        new(stepHeight, stepDepth, heightOffset, riserBevel);
                    float bevelRange = Mathf.Clamp01(riserBevel);
                    bool hardRiser =
                        bevelRange <=
                        DPT_SurfaceMathUtility.HardRiserBevelThreshold;
                    float safeStepDepth = Mathf.Max(0.05f, stepDepth);
                    float totalStepUnits =
                        stepRunLut != null && stepRunLut.Count > 1
                            ? stepRunLut[^1].distance / safeStepDepth
                            : 0f;

                    List<float> exactStepBoundaries = new();
                    const float boundaryEndEpsilon = 0.0005f;

                    void AddExactBoundary(float boundary)
                    {
                        if (boundary <= boundaryEndEpsilon ||
                            boundary >= totalStepUnits - boundaryEndEpsilon)
                        {
                            return;
                        }

                        for (int i = 0; i < exactStepBoundaries.Count; i++)
                        {
                            if (Mathf.Abs(exactStepBoundaries[i] - boundary) < 0.0001f)
                            {
                                return;
                            }
                        }

                        exactStepBoundaries.Add(boundary);
                    }

                    int stepCount = Mathf.CeilToInt(totalStepUnits) + 1;
                    float treadLimit = hardRiser ? 1f : (1f - bevelRange);
                    float bevelWidth = Mathf.Max(0f, 1f - treadLimit);

                    for (int step = 0; step < stepCount; step++)
                    {
                        if (!hardRiser)
                        {
                            AddExactBoundary(step + treadLimit);

                            for (int segment = 1;
                                 segment < DPT_SurfaceMathUtility.StepBevelSegments;
                                 segment++)
                            {
                                AddExactBoundary(
                                    step +
                                    treadLimit +
                                    (bevelWidth * segment /
                                     DPT_SurfaceMathUtility.StepBevelSegments));
                            }
                        }
                        AddExactBoundary(step + 1f);
                    }

                    exactStepBoundaries.Sort();

                    for (int t = 0; t < affectedTiles.Count; t++)
                    {
                        if (DPT_SurfaceMathUtility.SubdivideSplineCorridorAtStepBoundaries(
                                affectedTiles[t].mesh,
                                nodes,
                                isClosed,
                                stepRunLut,
                                totalCorridor,
                                maxEdgeLength,
                                affectedTiles[t].transform,
                                maxVerticalDistance,
                                stepBoundaryParams,
                                exactStepBoundaries))
                        {
                            _ = subdividedTileIndices.Add(t);
                        }
                    }
                }
                else
                {
                    const int normalPasses = 2;
                    for (int pass = 0; pass < normalPasses; pass++)
                    {
                        bool anySubdivided = false;

                        for (int t = 0; t < affectedTiles.Count; t++)
                        {
                            bool subdivided = DPT_SurfaceMathUtility.SubdivideSplineCorridor(
                                affectedTiles[t].mesh,
                                nodes,
                                isClosed,
                                totalCorridor,
                                maxEdgeLength,
                                affectedTiles[t].transform,
                                maxVerticalDistance);

                            if (subdivided)
                            {
                                anySubdivided = true;
                                _ = subdividedTileIndices.Add(t);
                            }
                        }

                        if (!anySubdivided)
                        {
                            break;
                        }
                    }
                }

                foreach (int tIdx in subdividedTileIndices)
                {
                    if (affectedTiles[tIdx].gameObject != null)
                    {
                        DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(affectedTiles[tIdx].gameObject, affectedTiles[tIdx].mesh);
                    }
                }
            }

            float invTol = 1000f;
            Vector3Int HashWorld(Vector3 wp)
            {
                return new(
                    Mathf.RoundToInt(wp.x * invTol),
                    Mathf.RoundToInt(wp.y * invTol),
                    Mathf.RoundToInt(wp.z * invTol));
            }

            Dictionary<Vector3Int, List<(int tileIdx, int vertIdx)>> worldGroups = new();
            List<List<Vector3>> tileVerts = new(affectedTiles.Count);
            List<List<Vector3>> tileNorms = new(affectedTiles.Count);
            List<List<int>> tileTris = new(affectedTiles.Count);

            for (int t = 0; t < affectedTiles.Count; t++)
            {
                DPT_GroundBrushUtility.TerrainTileContext tile = affectedTiles[t];
                Mesh mesh = tile.mesh;

                List<Vector3> verts = new(mesh.vertexCount);
                List<Vector3> norms = new(mesh.vertexCount);
                List<int> tris = new();

                mesh.GetVertices(verts);
                mesh.GetNormals(norms);
                mesh.GetTriangles(tris, 0);

                tileVerts.Add(verts);
                tileNorms.Add(norms);
                tileTris.Add(tris);
                Matrix4x4 l2w = tile.transform.localToWorldMatrix;

                int vertCount = verts.Count;
                DPT_BrushMeshCache.Data geometry = DPT_BrushMeshCache.Get(mesh);
                Bounds groupBounds = splineBounds; groupBounds.Expand(0.0021f);
                List<int> candidates = geometry != null ? DPT_MeshQueryCache.VerticesInWorldBounds(geometry, tile.transform, groupBounds) : null;
                for (int candidate = 0; candidate < (candidates != null ? candidates.Count : vertCount); candidate++)
                {
                    int i = candidates != null ? candidates[candidate] : candidate;
                    Vector3 wPos = l2w.MultiplyPoint3x4(verts[i]);
                    Vector3Int h = HashWorld(wPos);

                    if (!worldGroups.TryGetValue(h, out List<(int tileIdx, int vertIdx)> list))
                    {
                        list = new();
                        worldGroups[h] = list;
                    }
                    list.Add((t, i));
                }
            }

            Dictionary<(int along, int lateral), float> stairNearestSourceSeparation = null;
            float stairSurfaceBinSize = 0.5f;
            float stairSourceBandTolerance = 0.35f;

            if (sculptMode == SplineSculptMode.Steps)
            {
                stairSurfaceBinSize = Mathf.Clamp(
                    Mathf.Max(
                        0.35f,
                        Mathf.Min(
                            Mathf.Max(0.05f, stepDepth) * 0.75f,
                            Mathf.Max(0.5f, roadWidth) * 0.25f)),
                    0.35f,
                    1.25f);
                stairSourceBandTolerance = Mathf.Clamp(
                    stairSurfaceBinSize * 0.7f,
                    0.25f,
                    0.75f);
                stairNearestSourceSeparation = new();

                (int along, int lateral) StairFootprintKey(
                    float arcLen,
                    float lateral)
                {
                    return (
                        Mathf.RoundToInt(arcLen / stairSurfaceBinSize),
                        Mathf.RoundToInt(lateral / stairSurfaceBinSize));
                }

                foreach (KeyValuePair<Vector3Int, List<(int tileIdx, int vertIdx)>> sourceGroup in worldGroups)
                {
                    List<(int tileIdx, int vertIdx)> sourceList = sourceGroup.Value;
                    (int sourceTileIdx, int sourceVertIdx) = sourceList[0];
                    Matrix4x4 sourceL2W = affectedTiles[sourceTileIdx].transform.localToWorldMatrix;
                    Vector3 sourceWPos = sourceL2W.MultiplyPoint3x4(
                        tileVerts[sourceTileIdx][sourceVertIdx]);

                    if (!splineBounds.Contains(sourceWPos))
                    {
                        continue;
                    }

                    Vector3 sourceNorm =
                        tileNorms[sourceTileIdx] != null &&
                        sourceVertIdx < tileNorms[sourceTileIdx].Count
                            ? sourceL2W.MultiplyVector(
                                tileNorms[sourceTileIdx][sourceVertIdx]).normalized
                            : Vector3.up;

                    List<(float t, Vector3 pos, Vector3 tangent, Vector3 right, Vector3 up, float dist, float arcLen)> sourceCandidates =
                        GetClosestPointsOnSplinePlanar(
                            sourceWPos,
                            nodes,
                            isClosed,
                            lut);

                    float bestScore = float.MaxValue;
                    float bestVertical = 0f;
                    float bestArcLen = 0f;
                    float bestLateral = 0f;
                    bool foundSource = false;

                    foreach ((float candT, Vector3 candPos, Vector3 candTangent, Vector3 candRight, Vector3 candUp, float candDist, float candArcLen) in sourceCandidates)
                    {
                        if (Vector3.Dot(sourceNorm, candUp) < -0.1f)
                        {
                            continue;
                        }

                        float nodeWidthMul =
                            EvaluateWidthMultiplier(candT, nodes, isClosed);
                        float localCorridor =
                            (halfRoad * nodeWidthMul) + falloffWidth;
                        float vertical = Mathf.Abs(
                            Vector3.Dot(sourceWPos - candPos, candUp));

                        if (candDist > localCorridor ||
                            vertical > maxVerticalDistance)
                        {
                            continue;
                        }

                        float score =
                            (candDist * candDist) +
                            (vertical * vertical);

                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestVertical = vertical;
                            bestArcLen = candArcLen;
                            bestLateral = Vector3.Dot(
                                sourceWPos - candPos,
                                candRight);
                            foundSource = true;
                        }
                    }

                    if (!foundSource)
                    {
                        continue;
                    }

                    (int along, int lateral) key =
                        StairFootprintKey(bestArcLen, bestLateral);

                    if (!stairNearestSourceSeparation.TryGetValue(
                            key,
                            out float existing) ||
                        bestVertical < existing)
                    {
                        stairNearestSourceSeparation[key] = bestVertical;
                    }
                }
            }

            bool modified = false;

            foreach (KeyValuePair<Vector3Int, List<(int tileIdx, int vertIdx)>> kvp in worldGroups)
            {
                List<(int tileIdx, int vertIdx)> vertList = kvp.Value;
                (int tileIdx, int vertIdx) = vertList[0];
                Vector3 samplePos = tileVerts[tileIdx][vertIdx];
                Matrix4x4 l2w = affectedTiles[tileIdx].transform.localToWorldMatrix;
                Vector3 wPos = l2w.MultiplyPoint3x4(samplePos);

                Vector3 sampleNorm = (tileNorms[tileIdx] != null && vertIdx < tileNorms[tileIdx].Count) ? tileNorms[tileIdx][vertIdx] : Vector3.up;
                Vector3 wNorm = l2w.MultiplyVector(sampleNorm).normalized;
                if (!splineBounds.Contains(wPos))
                {
                    continue;
                }

                List<(float t, Vector3 pos, Vector3 tangent, Vector3 right, Vector3 up, float dist, float arcLen)> candidates =
                    GetClosestPointsOnSplinePlanar(wPos, nodes, isClosed, lut);

                float cT = 0f, dist = float.MaxValue, cArcLen = 0f;
                float bestCandidateScore = float.MaxValue;
                Vector3 cPos = Vector3.zero, tang = Vector3.forward, right = Vector3.right, up = Vector3.up;
                bool foundCandidate = false;
                foreach ((float candT, Vector3 candPos, Vector3 candTangent, Vector3 candRight, Vector3 candUp, float candDist, float candArcLen) in candidates)
                {
                    if (Vector3.Dot(wNorm, candUp) < -0.1f)
                    {
                        continue;
                    }

                    float candNodeWidthMul = EvaluateWidthMultiplier(candT, nodes, isClosed);
                    float candLocalTotalCorridor = (halfRoad * candNodeWidthMul) + falloffWidth;
                    float verticalSeparation = Mathf.Abs(Vector3.Dot(wPos - candPos, candUp));

                    if (candDist <= candLocalTotalCorridor && verticalSeparation <= maxVerticalDistance)
                    {
                        float candScore = sculptMode == SplineSculptMode.Steps
                            ? (candDist * candDist) + (verticalSeparation * verticalSeparation)
                            : candDist;

                        if (candScore < bestCandidateScore)
                        {
                            bestCandidateScore = candScore;
                            cT = candT;
                            cPos = candPos;
                            tang = candTangent;
                            right = candRight;
                            up = candUp;
                            dist = candDist;
                            cArcLen = candArcLen;
                            foundCandidate = true;
                        }
                    }
                }

                if (!foundCandidate)
                {
                    continue;
                }

                if (sculptMode == SplineSculptMode.Steps &&
                    stairNearestSourceSeparation != null)
                {
                    float sourceVerticalSeparation = Mathf.Abs(
                        Vector3.Dot(wPos - cPos, up));
                    float sourceLateral =
                        Vector3.Dot(wPos - cPos, right);
                    (int along, int lateral) sourceKey = (
                        Mathf.RoundToInt(cArcLen / stairSurfaceBinSize),
                        Mathf.RoundToInt(sourceLateral / stairSurfaceBinSize));

                    if (stairNearestSourceSeparation.TryGetValue(
                            sourceKey,
                            out float nearestSourceSeparation) &&
                        sourceVerticalSeparation >
                            nearestSourceSeparation + stairSourceBandTolerance)
                    {
                        continue;
                    }
                }

                if (sculptMode == SplineSculptMode.Steps)
                {
                    up = TryGetPlanetoidSphere(nodes, out Vector3 stairCenter, out _)
                        ? (wPos - stairCenter).normalized : Vector3.up;
                }
                float longFactor = 1.0f;
                if (!isClosed && lut.Count >= 2)
                {
                    float totalPathLength = lut[^1].distance;
                    float capZone = Mathf.Max(falloffWidth, 0.01f);

                    if (cArcLen < capZone)
                    {
                        Vector3 startPos = lut[0].pos;
                        Vector3 startTang = (lut[1].pos - lut[0].pos).normalized;
                        float startPast = Vector3.Dot(wPos - startPos, -startTang);
                        if (startPast > 0f)
                        {
                            float startNorm = falloffWidth > 0.001f ? startPast / falloffWidth : 1f;
                            longFactor = sculptMode == SplineSculptMode.Steps
                                ? Mathf.SmoothStep(1.0f, 0.0f, startNorm)
                                : falloffWidth <= 0.001f
                                    ? 0f
                                    : falloffMode switch
                                    {
                                        BrushFalloffMode.Hard => startNorm <= 1.0f ? 1.0f : 0f,
                                        BrushFalloffMode.Linear => Mathf.Clamp01(1.0f - startNorm),
                                        _ => Mathf.SmoothStep(1.0f, 0.0f, startNorm)
                                    };
                        }
                    }

                    if (totalPathLength - cArcLen < capZone)
                    {
                        Vector3 endPos = lut[^1].pos;
                        Vector3 endTang = (lut[^1].pos - lut[^2].pos).normalized;
                        float endPast = Vector3.Dot(wPos - endPos, endTang);
                        if (endPast > 0f)
                        {
                            float endNorm = falloffWidth > 0.001f ? endPast / falloffWidth : 1f;
                            float endF = sculptMode == SplineSculptMode.Steps
                                ? Mathf.SmoothStep(1.0f, 0.0f, endNorm)
                                : falloffWidth <= 0.001f
                                    ? 0f
                                    : falloffMode switch
                                    {
                                        BrushFalloffMode.Hard => endNorm <= 1.0f ? 1.0f : 0f,
                                        BrushFalloffMode.Linear => Mathf.Clamp01(1.0f - endNorm),
                                        _ => Mathf.SmoothStep(1.0f, 0.0f, endNorm)
                                    };
                            longFactor = Mathf.Min(longFactor, endF);
                        }
                    }
                }

                if (longFactor <= 0.001f)
                {
                    continue;
                }

                float nodeWidthMul = EvaluateWidthMultiplier(cT, nodes, isClosed);
                float localHalfRoad = halfRoad * nodeWidthMul;
                float localTotalCorridor = localHalfRoad + falloffWidth;

                if (dist <= localTotalCorridor && Mathf.Abs(Vector3.Dot(wPos - cPos, up)) <= maxVerticalDistance)
                {
                    float factor = longFactor;
                    if (dist > localHalfRoad && falloffWidth > 0.001f)
                    {
                        float normFalloff = (dist - localHalfRoad) / falloffWidth;
                        factor *= falloffMode switch
                        {
                            BrushFalloffMode.Hard => 1.0f,
                            BrushFalloffMode.Linear => Mathf.Clamp01(1.0f - normFalloff),
                            _ => Mathf.SmoothStep(1.0f, 0.0f, normFalloff)
                        };
                    }

                    float currentElevation = Vector3.Dot(wPos - cPos, up);
                    float profileOffset = 0f;

                    if (sculptMode != SplineSculptMode.Steps)
                    {
                        if (crossSection == SplineCrossSection.Crowned && dist <= localHalfRoad)
                        {
                            profileOffset = crownHeight * Mathf.Cos(dist / Mathf.Max(0.01f, localHalfRoad) * Mathf.PI * 0.5f);
                        }
                        else if (crossSection == SplineCrossSection.CurvedTrench)
                        {
                            profileOffset = -trenchDepth * Mathf.Cos(dist / Mathf.Max(0.01f, localTotalCorridor) * Mathf.PI * 0.5f);
                        }
                    }

                    float targetElevation = heightOffset + profileOffset;
                    float newElevation = currentElevation;
                    float delta = factor * strength;

                    switch (sculptMode)
                    {
                        case SplineSculptMode.GradeAndLevel:
                            newElevation = Mathf.Lerp(currentElevation, targetElevation, delta);
                            break;

                        case SplineSculptMode.RaiseEmbankment:
                            float desiredRaise = Mathf.Max(currentElevation, targetElevation);
                            newElevation = Mathf.Lerp(currentElevation, desiredRaise, delta);
                            break;

                        case SplineSculptMode.CarveTrench:
                            float trenchTarget = (crossSection == SplineCrossSection.CurvedTrench)
                                ? targetElevation
                                : (heightOffset - trenchDepth);
                            float desiredLower = Mathf.Min(currentElevation, trenchTarget);
                            newElevation = Mathf.Lerp(currentElevation, desiredLower, delta);
                            break;

                        case SplineSculptMode.SmoothCorridor:
                            break;

                        case SplineSculptMode.Steps:
                            {
                                float stepUnits =
                                    DPT_SurfaceMathUtility.ComputeStepUnitsAt(
                                        wPos,
                                        wNorm,
                                        nodes,
                                        isClosed,
                                        stepRunLut,
                                        stepHeight,
                                        stepDepth,
                                        heightOffset);
                                float steppedElev =
                                    EvaluateStairTargetElevationRelativeToSpline(
                                        stepUnits,
                                        cPos,
                                        nodes,
                                        isClosed,
                                        stepHeight,
                                        heightOffset,
                                        riserBevel,
                                        stairDirection);

                                newElevation =
                                    Mathf.Lerp(
                                        currentElevation,
                                        steppedElev,
                                        delta);

                                break;
                            }
                    }
                    Vector3 displacementAxis = up;

                    if (sculptMode == SplineSculptMode.Steps)
                    {
                        displacementAxis = up;
                        if (Vector3.Dot(displacementAxis, wNorm) < 0f)
                        {
                            displacementAxis = -displacementAxis;
                        }

                        displacementAxis.Normalize();
                    }

                    Vector3 targetPos =
                        wPos + (displacementAxis * (newElevation - currentElevation));

                    for (int v = 0; v < vertList.Count; v++)
                    {
                        (int tileIdx, int vertIdx) entry = vertList[v];
                        Vector3 localPos = affectedTiles[entry.tileIdx].transform.worldToLocalMatrix.MultiplyPoint3x4(targetPos);
                        tileVerts[entry.tileIdx][entry.vertIdx] = localPos;
                    }
                    modified = true;
                }
            }

            if (modified)
            {
                const float smoothMinDot = -1.0f;

                for (int t = 0; t < affectedTiles.Count; t++)
                {
                    DPT_GroundBrushUtility.TerrainTileContext tile = affectedTiles[t];
                    Mesh tileMesh = tile.mesh;
                    List<Vector3> currentVerts = tileVerts[t];
                    _ = tileTris[t];

                    tileMesh.SetVertices(currentVerts);
                    DPT_GroundBrushUtility.ClearMeshGeometryCache(tileMesh);

                }
                DPT_PathGeometry.SmoothTransition(affectedTiles, nodes, isClosed, roadWidth, falloffWidth,
                    maxVerticalDistance, sculptMode == SplineSculptMode.SmoothCorridor ? strength : edgeSmoothing * strength,
                    includeCore: sculptMode == SplineSculptMode.SmoothCorridor);

                for (int t = 0; t < affectedTiles.Count; t++)
                {
                    DPT_GroundBrushUtility.TerrainTileContext tile = affectedTiles[t];
                    Mesh tileMesh = tile.mesh;

                    DPT_SurfaceMathUtility.ApplyNormalsAndTangents(tileMesh, isSmooth, minSmoothDot: smoothMinDot);
                    tileMesh.UploadMeshData(false);

                    if (tile.collider != null)
                    {
                        tile.collider.sharedMesh = tileMesh;
                    }

                    EditorUtility.SetDirty(tileMesh);
                }
                if (tiles.Count > 1)
                {
                    DPT_TileSeamLedger.EnsureSeamsForTileSet(tiles);
                    DPT_GroundBrushUtility.SynchronizeTile3DPositionsAndNormals(tiles, isSmooth);
                }

                string seamFolder = tiles[0].gameObject != null ? DPT_TileSeamLedger.GetTerrainFolderForTile(tiles[0].gameObject) : null;
                if (!string.IsNullOrEmpty(seamFolder))
                {
                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(seamFolder);
                }

                DPT_SurfaceMeshProcessor.RebakeWorldUVs(tiles, null, isSmooth, minSmoothDot: smoothMinDot);
            }
        }
        public static void CarveSplineTerrain(
                     List<SplineNode> nodes,
                     bool isClosed,
                     float roadWidth,
                     float falloffWidth,
                     float flattenStrength,
                     bool isTrenchMode,
                     float trenchDepth,
                     List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
                     bool isSmooth = true,
                     float maxVerticalDistance = 6.0f)
        {
            SplineSculptMode mode = isTrenchMode ? SplineSculptMode.CarveTrench : SplineSculptMode.GradeAndLevel;
            SplineCrossSection cross = isTrenchMode ? SplineCrossSection.CurvedTrench : SplineCrossSection.Flat;
            SculptSplineTerrain(nodes, isClosed, roadWidth, falloffWidth, flattenStrength, mode, 0f, cross, 0.2f, trenchDepth, tiles, isSmooth, false, 2.0f, maxVerticalDistance);
        }
    
#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            UnityEditor.EditorApplication.playModeStateChanged -= HandleSplinePlayModeChanged;
        }
#endif
    }
}
