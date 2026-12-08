using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DPT.Vertex3DTerrain
{
    public partial class DPT_ScatterRenderer
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Mesh s_BuiltInGrassSmoothMesh;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Mesh s_BuiltInGrassSharpMesh;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Mesh s_BuiltInGrassSmoothFarMesh;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Mesh s_BuiltInGrassSharpFarMesh;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Mesh s_BuiltInFlowerSmoothMesh;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Mesh s_BuiltInFlowerSharpMesh;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Mesh s_BuiltInFlowerSmoothFarMesh;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Mesh s_BuiltInFlowerSharpFarMesh;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Mesh s_BuiltInMushroomSmoothMesh;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Mesh s_BuiltInMushroomSharpMesh;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Mesh s_BuiltInMushroomSmoothFarMesh;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Mesh s_BuiltInMushroomSharpFarMesh;

        #region Built-in Grass Mesh
        private static Mesh BuiltInGrassMesh(DPT_ScatterProfile.BuiltInGrassShading shading, bool far)
        {
            bool smooth = shading == DPT_ScatterProfile.BuiltInGrassShading.Smooth;

            if (far)
            {
                if (smooth)
                {
                    if (s_BuiltInGrassSmoothFarMesh == null)
                    {
                        s_BuiltInGrassSmoothFarMesh = CreateBuiltInGrassMesh(6, "DPT Built-in Grass LOD Smooth", true, true);
                    }
                    return s_BuiltInGrassSmoothFarMesh;
                }

                if (s_BuiltInGrassSharpFarMesh == null)
                {
                    s_BuiltInGrassSharpFarMesh = CreateBuiltInGrassMesh(6, "DPT Built-in Grass LOD Sharp", false, true);
                }
                return s_BuiltInGrassSharpFarMesh;
            }

            if (smooth)
            {
                if (s_BuiltInGrassSmoothMesh == null)
                {
                    s_BuiltInGrassSmoothMesh = CreateBuiltInGrassMesh(9, "DPT Built-in Grass Smooth", true, false);
                }
                return s_BuiltInGrassSmoothMesh;
            }

            if (s_BuiltInGrassSharpMesh == null)
            {
                s_BuiltInGrassSharpMesh = CreateBuiltInGrassMesh(9, "DPT Built-in Grass Sharp", false, false);
            }
            return s_BuiltInGrassSharpMesh;
        }

        private static Mesh CreateBuiltInGrassMesh(int bladeCount, string meshName, bool smoothShading, bool far, int seed = 0)
        {
            List<Vector3> vertices = new();
            List<Vector2> uv = new();
            List<int> triangles = new();
            List<float> localHeight01 = new();
            System.Random random = new(unchecked((far ? 733 : 301) + (seed * 104729)));
            int ringCount = far ? 3 : 4;
            const float GoldenAngle = 137.507764f;

            for (int blade = 0; blade < bladeCount; blade++)
            {
                int bladeVertexStart = vertices.Count;
                float angle = (blade * GoldenAngle) + (((float)random.NextDouble() - 0.5f) * 18f);
                Quaternion turn = Quaternion.Euler(0f, angle, 0f);

                float rootRadius = blade == 0
                    ? 0.018f
                    : Mathf.Lerp(0.025f, 0.115f, (float)random.NextDouble());

                Vector3 root = turn * new Vector3(rootRadius, 0f, 0f);
                float radius01 = Mathf.Clamp01(rootRadius / 0.115f);

                float height = Mathf.Lerp(0.34f, 0.62f, (float)random.NextDouble());
                height *= Mathf.Lerp(1.08f, 0.82f, radius01);
                if (blade == 0)
                {
                    height = 0.60f;
                }

                float fullWidth = Mathf.Lerp(0.042f, 0.068f, (float)random.NextDouble());
                fullWidth *= Mathf.Lerp(1.04f, 0.88f, radius01);
                float fullThickness = Mathf.Max(0.006f, fullWidth * 0.14f);

                float lean = Mathf.Lerp(0.045f, 0.155f, (float)random.NextDouble());
                lean += rootRadius * 0.22f;
                float sidewaysCurve = Mathf.Lerp(-0.055f, 0.055f, (float)random.NextDouble());
                Vector3[] points = new Vector3[(ringCount * 4) + 1];
                for (int ring = 0; ring < ringCount; ring++)
                {
                    float t = ring / (float)ringCount;
                    float bend = (0.12f * t) + (0.88f * t * t);
                    float halfWidth = fullWidth * 0.5f * Mathf.Pow(1f - t, 0.72f);
                    float halfThickness = fullThickness * 0.5f * Mathf.Lerp(1f, 0.42f, t);

                    Vector3 centre = root + (turn * new Vector3(
                        lean * bend,
                        height * t,
                        sidewaysCurve * Mathf.Sin(t * Mathf.PI) * 0.8f));

                    int first = ring * 4;
                    points[first + 0] = centre + (turn * new Vector3(-halfThickness, 0f, -halfWidth));
                    points[first + 1] = centre + (turn * new Vector3(halfThickness, 0f, -halfWidth));
                    points[first + 2] = centre + (turn * new Vector3(halfThickness, 0f, halfWidth));
                    points[first + 3] = centre + (turn * new Vector3(-halfThickness, 0f, halfWidth));
                }

                int tipIndex = ringCount * 4;
                points[tipIndex] = root + (turn * new Vector3(
                    lean,
                    height,
                    sidewaysCurve * 0.12f));

                void Face(int a, int b, int c)
                {
                    int first = vertices.Count;
                    int[] indices = { a, b, c };
                    for (int i = 0; i < indices.Length; i++)
                    {
                        int index = indices[i];
                        vertices.Add(points[index]);

                        float v = height > 0.0001f
                            ? Mathf.Clamp01((points[index].y - root.y) / height)
                            : 0f;
                        float u = index == tipIndex ? 0.5f : ((index & 1) == 0 ? 0f : 1f);
                        uv.Add(new Vector2(u, v));
                    }
                    triangles.Add(first);
                    triangles.Add(first + 1);
                    triangles.Add(first + 2);
                }
                Face(0, 1, 2);
                Face(0, 2, 3);
                for (int ring = 0; ring < ringCount - 1; ring++)
                {
                    int lower = ring * 4;
                    int upper = (ring + 1) * 4;
                    for (int corner = 0; corner < 4; corner++)
                    {
                        int next = (corner + 1) & 3;
                        Face(lower + corner, upper + corner, lower + next);
                        Face(lower + next, upper + corner, upper + next);
                    }
                }
                int last = (ringCount - 1) * 4;
                for (int corner = 0; corner < 4; corner++)
                {
                    int next = (corner + 1) & 3;
                    Face(last + corner, tipIndex, last + next);
                }

                AppendLocalHeight01(vertices, bladeVertexStart, vertices.Count, localHeight01);
            }

            Mesh mesh = new()
            {
                name = meshName,
                hideFlags = HideFlags.HideAndDontSave
            };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);

            if (smoothShading)
            {
                ApplySmoothGrassNormals(mesh, vertices, triangles);
            }
            else
            {
                mesh.RecalculateNormals();
            }

            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            RegisterBuiltInLocalHeight01(mesh, localHeight01);
            return mesh;
        }

        private static void ApplySmoothGrassNormals(Mesh mesh, List<Vector3> vertices, List<int> triangles)
        {
            Dictionary<Vector3, Vector3> sumsByPosition = new();
            Dictionary<int, Vector3> flatNormals = new();

            for (int t = 0; t + 2 < triangles.Count; t += 3)
            {
                int ia = triangles[t];
                int ib = triangles[t + 1];
                int ic = triangles[t + 2];
                Vector3 face = Vector3.Cross(vertices[ib] - vertices[ia], vertices[ic] - vertices[ia]);
                if (face.sqrMagnitude <= 0.0000000001f)
                {
                    continue;
                }
                if (vertices[ia].y <= 0.000001f &&
                    vertices[ib].y <= 0.000001f &&
                    vertices[ic].y <= 0.000001f)
                {
                    Vector3 flat = face.normalized;
                    flatNormals[ia] = flat;
                    flatNormals[ib] = flat;
                    flatNormals[ic] = flat;
                    continue;
                }

                Accumulate(vertices[ia], face);
                Accumulate(vertices[ib], face);
                Accumulate(vertices[ic], face);
            }

            Vector3[] normals = new Vector3[vertices.Count];
            for (int i = 0; i < vertices.Count; i++)
            {
                if (flatNormals.TryGetValue(i, out Vector3 flat))
                {
                    normals[i] = flat;
                    continue;
                }

                Vector3 sum = sumsByPosition.TryGetValue(vertices[i], out Vector3 value)
                    ? value
                    : Vector3.up;

                Vector3 normal = sum.sqrMagnitude > 0.0000000001f
                    ? sum.normalized
                    : Vector3.up;
                float height01 = Mathf.Clamp01(vertices[i].y / 0.65f);
                float upwardBias = Mathf.Lerp(0.38f, 0.56f, height01);
                normals[i] = Vector3.Slerp(normal, Vector3.up, upwardBias).normalized;
            }

            mesh.SetNormals(normals);

            void Accumulate(Vector3 position, Vector3 face)
            {
                if (sumsByPosition.TryGetValue(position, out Vector3 current))
                {
                    sumsByPosition[position] = current + face;
                }
                else
                {
                    sumsByPosition.Add(position, face);
                }
            }
        }
        #endregion


        #region Built-in Flower Mesh
        private static Mesh BuiltInFlowerMesh(
            DPT_ScatterProfile.BuiltInGrassShading shading,
            bool far)
        {
            bool smooth =
                shading == DPT_ScatterProfile.BuiltInGrassShading.Smooth;

            if (far)
            {
                if (smooth)
                {
                    if (s_BuiltInFlowerSmoothFarMesh == null)
                    {
                        s_BuiltInFlowerSmoothFarMesh =
                            CreateBuiltInFlowerMesh(
                                "DPT Built-in Flower LOD Smooth",
                                true,
                                true);
                    }

                    return s_BuiltInFlowerSmoothFarMesh;
                }

                if (s_BuiltInFlowerSharpFarMesh == null)
                {
                    s_BuiltInFlowerSharpFarMesh =
                        CreateBuiltInFlowerMesh(
                            "DPT Built-in Flower LOD Sharp",
                            true,
                            false);
                }

                return s_BuiltInFlowerSharpFarMesh;
            }

            if (smooth)
            {
                if (s_BuiltInFlowerSmoothMesh == null)
                {
                    s_BuiltInFlowerSmoothMesh =
                        CreateBuiltInFlowerMesh(
                            "DPT Built-in Flower Smooth",
                            false,
                            true);
                }

                return s_BuiltInFlowerSmoothMesh;
            }

            if (s_BuiltInFlowerSharpMesh == null)
            {
                s_BuiltInFlowerSharpMesh =
                    CreateBuiltInFlowerMesh(
                        "DPT Built-in Flower Sharp",
                        false,
                        false);
            }

            return s_BuiltInFlowerSharpMesh;
        }

        private static Mesh CreateBuiltInFlowerMesh(
            string meshName,
            bool far,
            bool smoothShading, int seed = 0)
        {
            List<Vector3> vertices = new();
            List<Vector2> uvCoords = new();
            List<int> triangles = new();
            List<float> localHeight01 = new();
            System.Random random = new(unchecked((far ? 892 : 417) + (seed * 104729)));

            int flowerCount = far ? 2 : 3;
            const float GoldenAngle = 137.507764f;

            void AddVertex(
                Vector3 position,
                Vector2 uv,
                float rampPosition)
            {
                vertices.Add(position);
                uvCoords.Add(uv);
                localHeight01.Add(Mathf.Clamp01(rampPosition));
            }

            void AddDoubleSidedLeaf(
                Vector3 inner,
                Vector3 left,
                Vector3 ridge,
                Vector3 right,
                Vector3 tip,
                float innerRamp,
                float middleRamp,
                float tipRamp)
            {
                int front = vertices.Count;
                AddVertex(inner, new Vector2(0.5f, 0f), innerRamp);
                AddVertex(left, new Vector2(0f, 0.55f), middleRamp);
                AddVertex(ridge, new Vector2(0.5f, 0.58f), middleRamp);
                AddVertex(right, new Vector2(1f, 0.55f), middleRamp);
                AddVertex(tip, new Vector2(0.5f, 1f), tipRamp);

                triangles.Add(front + 0);
                triangles.Add(front + 1);
                triangles.Add(front + 2);

                triangles.Add(front + 0);
                triangles.Add(front + 2);
                triangles.Add(front + 3);

                triangles.Add(front + 1);
                triangles.Add(front + 4);
                triangles.Add(front + 2);

                triangles.Add(front + 2);
                triangles.Add(front + 4);
                triangles.Add(front + 3);

                int back = vertices.Count;
                AddVertex(inner, new Vector2(0.5f, 0f), innerRamp);
                AddVertex(left, new Vector2(0f, 0.55f), middleRamp);
                AddVertex(ridge, new Vector2(0.5f, 0.58f), middleRamp);
                AddVertex(right, new Vector2(1f, 0.55f), middleRamp);
                AddVertex(tip, new Vector2(0.5f, 1f), tipRamp);

                triangles.Add(back + 0);
                triangles.Add(back + 2);
                triangles.Add(back + 1);

                triangles.Add(back + 0);
                triangles.Add(back + 3);
                triangles.Add(back + 2);

                triangles.Add(back + 1);
                triangles.Add(back + 2);
                triangles.Add(back + 4);

                triangles.Add(back + 2);
                triangles.Add(back + 3);
                triangles.Add(back + 4);
            }

            for (int f = 0; f < flowerCount; f++)
            {
                float baseAngle =
                    (f * GoldenAngle) +
                    (((float)random.NextDouble() - 0.5f) * 24f);

                float dist =
                    f == 0
                        ? 0f
                        : Mathf.Lerp(
                            0.035f,
                            0.085f,
                            (float)random.NextDouble());

                Quaternion spread =
                    Quaternion.Euler(0f, baseAngle, 0f);

                Vector3 rootOffset =
                    spread * new Vector3(dist, 0f, 0f);

                float stemHeight =
                    Mathf.Lerp(
                        far ? 0.16f : 0.17f,
                        far ? 0.30f : 0.36f,
                        (float)random.NextDouble());

                float stemRadius =
                    Mathf.Lerp(
                        far ? 0.0052f : 0.0055f,
                        far ? 0.0064f : 0.0072f,
                        (float)random.NextDouble());

                float leanAngle =
                    baseAngle +
                    Mathf.Lerp(
                        -55f,
                        55f,
                        (float)random.NextDouble());

                Vector3 leanDirection =
                    Quaternion.Euler(0f, leanAngle, 0f) *
                    Vector3.right;

                float leanDistance =
                    stemHeight *
                    Mathf.Lerp(
                        far ? 0.025f : 0.035f,
                        far ? 0.065f : 0.085f,
                        (float)random.NextDouble());

                float sideCurveAmplitude =
                    stemHeight *
                    Mathf.Lerp(
                        -0.018f,
                        0.018f,
                        (float)random.NextDouble());

                Vector3 StemCentre(float t)
                {
                    t = Mathf.Clamp01(t);
                    float bend = t * t;
                    float sideCurve =
                        Mathf.Sin(t * Mathf.PI) *
                        sideCurveAmplitude;

                    Vector3 sideDirection =
                        Vector3.Cross(Vector3.up, leanDirection).normalized;

                    return
                        rootOffset +
                        (Vector3.up * (stemHeight * t)) +
                        (leanDirection * (leanDistance * bend)) +
                        (sideDirection * sideCurve);
                }
                int stemSegments = far ? 4 : 6;
                int stemRingCount = far ? 2 : 3;
                int[] stemRingStarts = new int[stemRingCount];

                for (int ring = 0; ring < stemRingCount; ring++)
                {
                    float t =
                        stemRingCount <= 1
                            ? 0f
                            : ring / (float)(stemRingCount - 1);

                    Vector3 centre = StemCentre(t);
                    float radius =
                        stemRadius *
                        Mathf.Lerp(1f, 0.58f, t);

                    stemRingStarts[ring] = vertices.Count;

                    for (int seg = 0; seg < stemSegments; seg++)
                    {
                        float a =
                            2f * Mathf.PI * seg / stemSegments;

                        AddVertex(
                            centre +
                            new Vector3(
                                Mathf.Cos(a) * radius,
                                0f,
                                Mathf.Sin(a) * radius),
                            new Vector2(
                                (float)seg / stemSegments,
                                t),
                            Mathf.Lerp(0f, 0.48f, t));
                    }
                }

                for (int ring = 0; ring < stemRingCount - 1; ring++)
                {
                    int lower = stemRingStarts[ring];
                    int upper = stemRingStarts[ring + 1];

                    for (int seg = 0; seg < stemSegments; seg++)
                    {
                        int next = (seg + 1) % stemSegments;

                        triangles.Add(lower + seg);
                        triangles.Add(upper + next);
                        triangles.Add(lower + next);

                        triangles.Add(lower + seg);
                        triangles.Add(upper + seg);
                        triangles.Add(upper + next);
                    }
                }
                int leafCount = far ? 1 : 2;
                for (int leaf = 0; leaf < leafCount; leaf++)
                {
                    float stemT =
                        leafCount == 1
                            ? 0.46f
                            : (leaf == 0 ? 0.34f : 0.58f);

                    Vector3 leafBase = StemCentre(stemT);

                    float leafAngle =
                        baseAngle +
                        (leaf * 155f) +
                        55f +
                        (((float)random.NextDouble() - 0.5f) * 28f);

                    Quaternion leafRotation =
                        Quaternion.Euler(0f, leafAngle, 0f);

                    float leafLength =
                        Mathf.Lerp(
                            far ? 0.038f : 0.045f,
                            far ? 0.055f : 0.075f,
                            (float)random.NextDouble());

                    float leafWidth =
                        leafLength *
                        Mathf.Lerp(
                            0.34f,
                            0.48f,
                            (float)random.NextDouble());

                    float leafLift =
                        leafLength *
                        Mathf.Lerp(
                            0.10f,
                            0.22f,
                            (float)random.NextDouble());

                    Vector3 inner =
                        leafBase +
                        (leafRotation *
                         new Vector3(stemRadius * 0.65f, 0f, 0f));

                    Vector3 left =
                        leafBase +
                        (leafRotation *
                         new Vector3(
                             leafLength * 0.52f,
                             leafLift * 0.62f,
                             leafWidth * 0.5f));

                    Vector3 ridge =
                        leafBase +
                        (leafRotation *
                         new Vector3(
                             leafLength * 0.56f,
                             leafLift,
                             0f));

                    Vector3 right =
                        leafBase +
                        (leafRotation *
                         new Vector3(
                             leafLength * 0.52f,
                             leafLift * 0.62f,
                             -leafWidth * 0.5f));

                    Vector3 tip =
                        leafBase +
                        (leafRotation *
                         new Vector3(
                             leafLength,
                             leafLift * 0.30f,
                             0f));

                    float leafInnerRamp =
                        Mathf.Lerp(0.16f, 0.28f, stemT);

                    AddDoubleSidedLeaf(
                        inner,
                        left,
                        ridge,
                        right,
                        tip,
                        leafInnerRamp,
                        Mathf.Min(0.42f, leafInnerRamp + 0.10f),
                        0.50f);
                }

                Vector3 stemTop = StemCentre(1f);
                Quaternion headTilt =
                    Quaternion.Euler(
                        Mathf.Lerp(
                            far ? -5f : -9f,
                            far ? 5f : 9f,
                            (float)random.NextDouble()),
                        0f,
                        Mathf.Lerp(
                            far ? -5f : -9f,
                            far ? 5f : 9f,
                            (float)random.NextDouble()));
                int petalCount = far ? 5 : 6;
                int samplesPerPetal = 4;
                int ringSamples = petalCount * samplesPerPetal;

                float petalLength =
                    Mathf.Lerp(
                        far ? 0.036f : 0.042f,
                        far ? 0.052f : 0.066f,
                        (float)random.NextDouble());

                float centreRadius =
                    petalLength *
                    Mathf.Lerp(
                        0.28f,
                        0.34f,
                        (float)random.NextDouble());

                float cupHeight =
                    petalLength *
                    Mathf.Lerp(
                        0.08f,
                        0.14f,
                        (float)random.NextDouble());

                float headYaw =
                    Mathf.Lerp(
                        0f,
                        360f,
                        (float)random.NextDouble());

                float[] lobeLengthScale =
                    new float[petalCount];

                float[] lobeTipLift =
                    new float[petalCount];

                for (int petal = 0; petal < petalCount; petal++)
                {
                    lobeLengthScale[petal] =
                        Mathf.Lerp(
                            0.90f,
                            1.08f,
                            (float)random.NextDouble());

                    lobeTipLift[petal] =
                        petalLength *
                        Mathf.Lerp(
                            -0.045f,
                            0.035f,
                            (float)random.NextDouble());
                }

                float innerPetalRadius =
                    centreRadius * 0.58f;

                float valleyRadius =
                    centreRadius +
                    (petalLength * 0.48f);

                float baseTipRadius =
                    centreRadius +
                    petalLength;

                int topInnerStart = vertices.Count;
                for (int sample = 0; sample < ringSamples; sample++)
                {
                    float angle =
                        headYaw +
                        (360f * sample / ringSamples);

                    float radians =
                        angle * Mathf.Deg2Rad;

                    Vector3 local =
                        new(
                            Mathf.Cos(radians) * innerPetalRadius,
                            cupHeight * 0.10f,
                            Mathf.Sin(radians) * innerPetalRadius);

                    Vector3 point =
                        stemTop +
                        (headTilt * local);

                    AddVertex(
                        point,
                        new Vector2(
                            0.5f + (Mathf.Cos(radians) * 0.18f),
                            0.5f + (Mathf.Sin(radians) * 0.18f)),
                        0.68f);
                }

                int topOuterStart = vertices.Count;
                for (int sample = 0; sample < ringSamples; sample++)
                {
                    int petal =
                        sample / samplesPerPetal;

                    float phase =
                        sample % samplesPerPetal /
                        (float)samplesPerPetal;
                    float lobe =
                        Mathf.Pow(
                            Mathf.Max(
                                0f,
                                Mathf.Sin(phase * Mathf.PI)),
                            0.58f);

                    float tipRadius =
                        baseTipRadius *
                        lobeLengthScale[petal];

                    float radius =
                        Mathf.Lerp(
                            valleyRadius,
                            tipRadius,
                            lobe);

                    float y =
                        (cupHeight *
                         Mathf.Lerp(0.24f, 0.82f, lobe)) +
                        (lobeTipLift[petal] *
                         lobe *
                         lobe);

                    float angle =
                        headYaw +
                        (360f * sample / ringSamples);

                    float radians =
                        angle * Mathf.Deg2Rad;

                    Vector3 local =
                        new(
                            Mathf.Cos(radians) * radius,
                            y,
                            Mathf.Sin(radians) * radius);

                    Vector3 point =
                        stemTop +
                        (headTilt * local);

                    float uvRadius =
                        Mathf.Max(
                            0.0001f,
                            baseTipRadius * 1.12f);

                    AddVertex(
                        point,
                        new Vector2(
                            0.5f +
                            (Mathf.Cos(radians) * radius /
                             (uvRadius * 2f)),
                            0.5f +
                            (Mathf.Sin(radians) * radius /
                             (uvRadius * 2f))),
                        Mathf.Lerp(0.76f, 0.92f, lobe));
                }

                for (int sample = 0; sample < ringSamples; sample++)
                {
                    int next =
                        (sample + 1) % ringSamples;
                    triangles.Add(topInnerStart + sample);
                    triangles.Add(topInnerStart + next);
                    triangles.Add(topOuterStart + sample);

                    triangles.Add(topInnerStart + next);
                    triangles.Add(topOuterStart + next);
                    triangles.Add(topOuterStart + sample);
                }
                int backInnerStart = vertices.Count;
                for (int sample = 0; sample < ringSamples; sample++)
                {
                    int source =
                        topInnerStart + sample;

                    AddVertex(
                        vertices[source],
                        uvCoords[source],
                        localHeight01[source]);
                }

                int backOuterStart = vertices.Count;
                for (int sample = 0; sample < ringSamples; sample++)
                {
                    int source =
                        topOuterStart + sample;

                    AddVertex(
                        vertices[source],
                        uvCoords[source],
                        localHeight01[source]);
                }

                for (int sample = 0; sample < ringSamples; sample++)
                {
                    int next =
                        (sample + 1) % ringSamples;

                    triangles.Add(backInnerStart + sample);
                    triangles.Add(backOuterStart + sample);
                    triangles.Add(backInnerStart + next);

                    triangles.Add(backInnerStart + next);
                    triangles.Add(backOuterStart + sample);
                    triangles.Add(backOuterStart + next);
                }
                int undersideCentre =
                    vertices.Count;

                AddVertex(
                    stemTop +
                    (headTilt *
                     new Vector3(
                         0f,
                         -petalLength * 0.012f,
                         0f)),
                    new Vector2(0.5f, 0.5f),
                    0.68f);

                for (int sample = 0; sample < ringSamples; sample++)
                {
                    int next =
                        (sample + 1) % ringSamples;

                    triangles.Add(undersideCentre);
                    triangles.Add(backInnerStart + sample);
                    triangles.Add(backInnerStart + next);
                }
                int discSegments = far ? 7 : 12;
                float centreHeight =
                    centreRadius *
                    Mathf.Lerp(
                        0.46f,
                        0.66f,
                        (float)random.NextDouble());

                int centreApex = vertices.Count;
                AddVertex(
                    stemTop +
                    (headTilt *
                     new Vector3(0f, centreHeight, 0f)),
                    new Vector2(0.5f, 0.5f),
                    1f);

                int centreRing = vertices.Count;
                for (int seg = 0; seg < discSegments; seg++)
                {
                    float a =
                        2f * Mathf.PI * seg / discSegments;

                    Vector3 local =
                        new(
                            Mathf.Cos(a) * centreRadius,
                            centreHeight * 0.18f,
                            Mathf.Sin(a) * centreRadius);

                    AddVertex(
                        stemTop + (headTilt * local),
                        new Vector2(
                            0.5f + (Mathf.Cos(a) * 0.45f),
                            0.5f + (Mathf.Sin(a) * 0.45f)),
                        0.97f);
                }

                for (int seg = 0; seg < discSegments; seg++)
                {
                    int next = (seg + 1) % discSegments;
                    triangles.Add(centreApex);
                    triangles.Add(centreRing + next);
                    triangles.Add(centreRing + seg);
                }
            }

            if (!smoothShading)
            {
                MakeGeometrySharp(
                    vertices,
                    uvCoords,
                    triangles,
                    localHeight01);
            }

            Mesh mesh =
                new()
                {
                    name = meshName,
                    hideFlags = HideFlags.HideAndDontSave
                };

            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvCoords);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();

            RegisterBuiltInLocalHeight01(
                mesh,
                localHeight01);

            return mesh;
        }

        #endregion

        #region Built-in Mushroom Mesh
        private static Mesh BuiltInMushroomMesh(
            DPT_ScatterProfile.BuiltInGrassShading shading,
            bool far)
        {
            bool smooth =
                shading == DPT_ScatterProfile.BuiltInGrassShading.Smooth;

            if (far)
            {
                if (smooth)
                {
                    if (s_BuiltInMushroomSmoothFarMesh == null)
                    {
                        s_BuiltInMushroomSmoothFarMesh =
                            CreateBuiltInMushroomMesh(
                                "DPT Built-in Mushroom LOD Smooth",
                                true,
                                true);
                    }

                    return s_BuiltInMushroomSmoothFarMesh;
                }

                if (s_BuiltInMushroomSharpFarMesh == null)
                {
                    s_BuiltInMushroomSharpFarMesh =
                        CreateBuiltInMushroomMesh(
                            "DPT Built-in Mushroom LOD Sharp",
                            true,
                            false);
                }

                return s_BuiltInMushroomSharpFarMesh;
            }

            if (smooth)
            {
                if (s_BuiltInMushroomSmoothMesh == null)
                {
                    s_BuiltInMushroomSmoothMesh =
                        CreateBuiltInMushroomMesh(
                            "DPT Built-in Mushroom Smooth",
                            false,
                            true);
                }

                return s_BuiltInMushroomSmoothMesh;
            }

            if (s_BuiltInMushroomSharpMesh == null)
            {
                s_BuiltInMushroomSharpMesh =
                    CreateBuiltInMushroomMesh(
                        "DPT Built-in Mushroom Sharp",
                        false,
                        false);
            }

            return s_BuiltInMushroomSharpMesh;
        }

        private static Mesh CreateBuiltInMushroomMesh(
            string meshName,
            bool far,
            bool smoothShading, int seed = 0)
        {
            List<Vector3> vertices = new();
            List<Vector2> uvCoords = new();
            List<int> triangles = new();
            List<float> localHeight01 = new();
            System.Random random = new(unchecked((far ? 1601 : 1109) + (seed * 104729)));

            int mushroomCount = far ? 2 : 3;
            int segments = far ? 6 : 12;

            for (int m = 0; m < mushroomCount; m++)
            {
                int mushroomVertexStart = vertices.Count;
                float angle = (m * 120f) + (((float)random.NextDouble() - 0.5f) * 30f);
                float dist = m == 0 ? 0f : Mathf.Lerp(0.03f, 0.07f, (float)random.NextDouble());
                Quaternion spread = Quaternion.Euler(0, angle, 0);
                Vector3 rootOffset = spread * new Vector3(dist, 0, 0);

                float stipeHeight = Mathf.Lerp(0.06f, 0.14f, (float)random.NextDouble());
                float stipeRadius = Mathf.Lerp(0.008f, 0.015f, (float)random.NextDouble());
                float capRadius = Mathf.Lerp(0.025f, 0.05f, (float)random.NextDouble());
                float capHeight = capRadius * Mathf.Lerp(0.45f, 0.7f, (float)random.NextDouble());

                Quaternion tilt = Quaternion.Euler(
                    ((float)random.NextDouble() - 0.5f) * 8f,
                    0,
                    ((float)random.NextDouble() - 0.5f) * 8f);

                Vector3 stipeBase = rootOffset;
                Vector3 stipeTop = rootOffset + (tilt * new Vector3(0, stipeHeight, 0));
                Vector3 capCentre = stipeTop;
                Vector3 capApex = stipeTop + (tilt * new Vector3(0, capHeight, 0));
                int stipeBaseStart = vertices.Count;
                for (int seg = 0; seg < segments; seg++)
                {
                    float a = 2f * Mathf.PI * seg / segments;
                    vertices.Add(stipeBase + (tilt * new Vector3(Mathf.Cos(a) * stipeRadius, 0, Mathf.Sin(a) * stipeRadius)));
                    uvCoords.Add(new Vector2((float)seg / segments, 0f));
                }

                int stipeTopStart = vertices.Count;
                float stipeV = Mathf.Clamp01(stipeHeight / 0.2f) * 0.4f;
                for (int seg = 0; seg < segments; seg++)
                {
                    float a = 2f * Mathf.PI * seg / segments;
                    vertices.Add(stipeTop + (tilt * new Vector3(Mathf.Cos(a) * stipeRadius * 0.85f, 0, Mathf.Sin(a) * stipeRadius * 0.85f)));
                    uvCoords.Add(new Vector2((float)seg / segments, stipeV));
                }

                for (int seg = 0; seg < segments; seg++)
                {
                    int next = (seg + 1) % segments;
                    triangles.Add(stipeBaseStart + seg);
                    triangles.Add(stipeTopStart + next);
                    triangles.Add(stipeBaseStart + next);

                    triangles.Add(stipeBaseStart + seg);
                    triangles.Add(stipeTopStart + seg);
                    triangles.Add(stipeTopStart + next);
                }

                int capEdgeStart = vertices.Count;
                for (int seg = 0; seg < segments; seg++)
                {
                    float a = 2f * Mathf.PI * seg / segments;
                    Vector3 edge = capCentre + (tilt * new Vector3(Mathf.Cos(a) * capRadius, -capHeight * 0.1f, Mathf.Sin(a) * capRadius));
                    vertices.Add(edge);
                    uvCoords.Add(new Vector2(0.5f + (Mathf.Cos(a) * 0.3f), stipeV + 0.1f));
                }

                int capMidStart = vertices.Count;
                float midRadius = capRadius * 0.6f;
                float midHeight = capHeight * 0.55f;
                for (int seg = 0; seg < segments; seg++)
                {
                    float a = 2f * Mathf.PI * seg / segments;
                    Vector3 mid = capCentre + (tilt * new Vector3(Mathf.Cos(a) * midRadius, midHeight, Mathf.Sin(a) * midRadius));
                    vertices.Add(mid);
                    float v = (Mathf.Clamp01((stipeHeight + midHeight) / 0.2f) * 0.4f) + 0.1f;
                    uvCoords.Add(new Vector2(0.5f + (Mathf.Cos(a) * 0.2f), v));
                }

                int apexIndex = vertices.Count;
                vertices.Add(capApex);
                uvCoords.Add(new Vector2(0.5f, 1f));

                for (int seg = 0; seg < segments; seg++)
                {
                    int next = (seg + 1) % segments;
                    triangles.Add(capEdgeStart + seg);
                    triangles.Add(capMidStart + seg);
                    triangles.Add(capEdgeStart + next);

                    triangles.Add(capEdgeStart + next);
                    triangles.Add(capMidStart + seg);
                    triangles.Add(capMidStart + next);
                }

                for (int seg = 0; seg < segments; seg++)
                {
                    int next = (seg + 1) % segments;
                    triangles.Add(capMidStart + seg);
                    triangles.Add(apexIndex);
                    triangles.Add(capMidStart + next);
                }
                int undersideCentre = vertices.Count;
                vertices.Add(capCentre);
                uvCoords.Add(new Vector2(0.5f, 0.5f));
                for (int seg = 0; seg < segments; seg++)
                {
                    int next = (seg + 1) % segments;
                    triangles.Add(undersideCentre);
                    triangles.Add(capEdgeStart + seg);
                    triangles.Add(capEdgeStart + next);
                }

                AppendLocalHeight01(vertices, mushroomVertexStart, vertices.Count, localHeight01);
            }

            if (!smoothShading)
            {
                MakeGeometrySharp(vertices, uvCoords, triangles, localHeight01);
            }

            Mesh mesh = new() { name = meshName, hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvCoords);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            RegisterBuiltInLocalHeight01(mesh, localHeight01);
            return mesh;
        }
        #endregion

        #region Normal Utilities
        private static void ApplySmoothingAngle(Mesh mesh, float angle)
        {
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            bool split = angle < 180 && vertices.Length != triangles.Length;
            for (int i = 0; angle < 180 && !split && i < triangles.Length; i++)
            {
                split = triangles[i] != i;
            }

            if (split)
            {
                Color[] colours = mesh.colors;
                List<Vector4> uv0 = new(); mesh.GetUVs(0, uv0);
                List<Vector4> uv2 = new(); mesh.GetUVs(2, uv2);
                List<Vector4> uv3 = new(); mesh.GetUVs(3, uv3);
                Vector3[] positions = new Vector3[triangles.Length];
                Color[] flatColours = new Color[triangles.Length];
                Vector4[] flatUV0 = new Vector4[triangles.Length];
                Vector4[] flatUV2 = new Vector4[triangles.Length];
                Vector4[] flatUV3 = new Vector4[triangles.Length];
                for (int i = 0; i < triangles.Length; i++)
                {
                    int source = triangles[i];
                    positions[i] = vertices[source]; flatColours[i] = colours[source];
                    flatUV0[i] = uv0[source]; flatUV2[i] = uv2[source]; flatUV3[i] = uv3[source];
                    triangles[i] = i;
                }
                mesh.Clear(); mesh.SetVertices(positions); mesh.SetColors(flatColours);
                mesh.SetUVs(0, flatUV0); mesh.SetUVs(2, flatUV2); mesh.SetUVs(3, flatUV3);
                mesh.SetTriangles(triangles, 0); vertices = positions;
            }
            int faces = triangles.Length / 3;
            Vector3[] faceNormals = new Vector3[faces];
            var cornerWeights = new float[triangles.Length];
            Dictionary<Vector3, List<int>> cornersByPosition = new();
            for (int face = 0; face < faces; face++)
            {
                int first = face * 3;
                Vector3 a = vertices[triangles[first]], b = vertices[triangles[first + 1]], c = vertices[triangles[first + 2]];
                Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                faceNormals[face] = normal.sqrMagnitude > .5f ? normal : Vector3.up;
                for (int corner = 0; corner < 3; corner++)
                {
                    int index = first + corner;
                    Vector3 position = vertices[triangles[index]];
                    Vector3 edgeA = vertices[triangles[first + ((corner + 1) % 3)]] - position;
                    Vector3 edgeB = vertices[triangles[first + ((corner + 2) % 3)]] - position;
                    cornerWeights[index] = Mathf.Atan2(Vector3.Cross(edgeA, edgeB).magnitude, Vector3.Dot(edgeA, edgeB));
                    if (!cornersByPosition.TryGetValue(position, out var corners))
                    {
                        cornersByPosition[position] = corners = new List<int>();
                    }

                    corners.Add(index);
                }
            }
            Vector3[] normals = new Vector3[vertices.Length];
            float threshold = Mathf.Cos(Mathf.Clamp(angle, 0, 180) * Mathf.Deg2Rad) - .000001f;
            for (int corner = 0; corner < triangles.Length; corner++)
            {
                Vector3 reference = faceNormals[corner / 3], sum = Vector3.zero;
                if (angle > 0)
                {
                    foreach (int neighbour in cornersByPosition[vertices[triangles[corner]]])
                    {
                        Vector3 candidate = faceNormals[neighbour / 3];
                        if (Vector3.Dot(reference, candidate) >= threshold)
                        {
                            sum += candidate * cornerWeights[neighbour];
                        }
                    }
                }

                normals[triangles[corner]] = sum.sqrMagnitude > .0000000001f ? sum.normalized : reference;
            }
            mesh.SetNormals(normals); mesh.RecalculateTangents();
            ShareBuiltInVertices(mesh);
            mesh.RecalculateBounds();
        }
        private static void ShareBuiltInVertices(Mesh mesh)
        {
            Vector3[] positions = mesh.vertices, normals = mesh.normals;
            Color[] colours = mesh.colors;
            Vector4[] tangents = mesh.tangents;
            var uv = new List<Vector4>[8];
            var dimensions = new int[8];
            for (int channel = 0; channel < uv.Length; channel++)
            {
                uv[channel] = new(); mesh.GetUVs(channel, uv[channel]);
                if (uv[channel].Count == positions.Length)
                    dimensions[channel] = mesh.GetVertexAttributeDimension((VertexAttribute)((int)VertexAttribute.TexCoord0 + channel));
            }

            var comparer = new BuiltInVertexComparer(positions, normals, colours, tangents, uv);
            var shared = new Dictionary<int, int>(positions.Length, comparer);
            var sources = new List<int>(positions.Length);
            var remap = new int[positions.Length];
            for (int source = 0; source < positions.Length; source++)
            {
                if (!shared.TryGetValue(source, out int destination))
                {
                    destination = sources.Count;
                    shared.Add(source, destination); sources.Add(source);
                }
                remap[source] = destination;
            }
            if (sources.Count == positions.Length) return;

            var submeshes = new int[mesh.subMeshCount][];
            for (int submesh = 0; submesh < submeshes.Length; submesh++)
            {
                submeshes[submesh] = mesh.GetTriangles(submesh);
                for (int index = 0; index < submeshes[submesh].Length; index++)
                    submeshes[submesh][index] = remap[submeshes[submesh][index]];
            }
            var outputPositions = new Vector3[sources.Count];
            var outputNormals = new Vector3[sources.Count];
            var outputColours = colours.Length == positions.Length ? new Color[sources.Count] : null;
            for (int index = 0; index < sources.Count; index++)
            {
                int source = sources[index];
                outputPositions[index] = positions[source]; outputNormals[index] = normals[source];
                if (outputColours != null) outputColours[index] = colours[source];
            }
            mesh.Clear(); mesh.SetVertices(outputPositions); mesh.SetNormals(outputNormals);
            if (outputColours != null) mesh.SetColors(outputColours);
            for (int channel = 0; channel < uv.Length; channel++)
            {
                if (dimensions[channel] == 0) continue;
                if (dimensions[channel] == 2)
                {
                    var values = new List<Vector2>(sources.Count);
                    foreach (int source in sources) values.Add(uv[channel][source]);
                    mesh.SetUVs(channel, values);
                }
                else if (dimensions[channel] == 3)
                {
                    var values = new List<Vector3>(sources.Count);
                    foreach (int source in sources) values.Add(uv[channel][source]);
                    mesh.SetUVs(channel, values);
                }
                else
                {
                    var values = new List<Vector4>(sources.Count);
                    foreach (int source in sources) values.Add(uv[channel][source]);
                    mesh.SetUVs(channel, values);
                }
            }
            mesh.subMeshCount = submeshes.Length;
            for (int submesh = 0; submesh < submeshes.Length; submesh++) mesh.SetTriangles(submeshes[submesh], submesh, false);
            mesh.RecalculateTangents();
            if (tangents.Length == positions.Length)
            {
                Vector4[] outputTangents = mesh.tangents;
                for (int index = 0; index < sources.Count; index++) outputTangents[index].w = tangents[sources[index]].w;
                mesh.SetTangents(outputTangents);
            }
        }

        private sealed class BuiltInVertexComparer : IEqualityComparer<int>
        {
            private readonly Vector3[] positions, normals;
            private readonly Color[] colours;
            private readonly Vector4[] tangents;
            private readonly List<Vector4>[] uv;
            internal BuiltInVertexComparer(Vector3[] positions, Vector3[] normals, Color[] colours,
                Vector4[] tangents, List<Vector4>[] uv)
            { this.positions = positions; this.normals = normals; this.colours = colours; this.tangents = tangents; this.uv = uv; }

            public bool Equals(int a, int b)
            {
                if (!positions[a].Equals(positions[b]) || !normals[a].Equals(normals[b]) ||
                    (colours.Length == positions.Length && !colours[a].Equals(colours[b])) ||
                    (tangents.Length == positions.Length && !tangents[a].w.Equals(tangents[b].w))) return false;
                foreach (var channel in uv)
                    if (channel.Count == positions.Length && !channel[a].Equals(channel[b])) return false;
                return true;
            }

            public int GetHashCode(int vertex)
            {
                unchecked
                {
                    int hash = positions[vertex].GetHashCode();
                    hash = hash * 31 + normals[vertex].GetHashCode();
                    if (colours.Length == positions.Length) hash = hash * 31 + colours[vertex].GetHashCode();
                    if (tangents.Length == positions.Length) hash = hash * 31 + tangents[vertex].w.GetHashCode();
                    foreach (var channel in uv)
                        if (channel.Count == positions.Length) hash = hash * 31 + channel[vertex].GetHashCode();
                    return hash;
                }
            }
        }

        private static void MakeGeometrySharp(
            List<Vector3> vertices,
            List<Vector2> uvCoords,
            List<int> triangles,
            List<float> localHeight01)
        {
            if (vertices == null ||
                uvCoords == null ||
                triangles == null ||
                localHeight01 == null ||
                vertices.Count == 0 ||
                triangles.Count == 0)
            {
                return;
            }

            if (uvCoords.Count != vertices.Count ||
                localHeight01.Count != vertices.Count)
            {
                return;
            }

            List<Vector3> sharpVertices = new(triangles.Count);
            List<Vector2> sharpUV = new(triangles.Count);
            List<int> sharpTriangles = new(triangles.Count);
            List<float> sharpLocalHeight01 = new(triangles.Count);

            for (int i = 0; i < triangles.Count; i++)
            {
                int sourceIndex = triangles[i];
                if (sourceIndex < 0 || sourceIndex >= vertices.Count)
                {
                    return;
                }

                sharpVertices.Add(vertices[sourceIndex]);
                sharpUV.Add(uvCoords[sourceIndex]);
                sharpLocalHeight01.Add(localHeight01[sourceIndex]);
                sharpTriangles.Add(i);
            }

            vertices.Clear();
            vertices.AddRange(sharpVertices);

            uvCoords.Clear();
            uvCoords.AddRange(sharpUV);

            triangles.Clear();
            triangles.AddRange(sharpTriangles);

            localHeight01.Clear();
            localHeight01.AddRange(sharpLocalHeight01);
        }

        private static void AppendLocalHeight01(
            List<Vector3> vertices,
            int startIndex,
            int endIndex,
            List<float> destination)
        {
            if (vertices == null || destination == null || startIndex < 0 || endIndex <= startIndex)
            {
                return;
            }

            float minY = float.PositiveInfinity;
            float maxY = float.NegativeInfinity;
            int safeEnd = Mathf.Min(endIndex, vertices.Count);

            for (int i = startIndex; i < safeEnd; i++)
            {
                float y = vertices[i].y;
                minY = Mathf.Min(minY, y);
                maxY = Mathf.Max(maxY, y);
            }

            float range = maxY - minY;
            for (int i = startIndex; i < safeEnd; i++)
            {
                destination.Add(
                    range > 0.000001f
                        ? Mathf.Clamp01((vertices[i].y - minY) / range)
                        : 0f);
            }
        }
        #endregion

        #region Built-in Stone Meshes
        private static Mesh CreateBuiltInStoneMesh(bool angular, int seed, bool far, out List<float> heights)
        {
            List<Vector3> vertices = new(); List<Vector2> uv = new(); List<int> triangles = new();
            heights = new();
            for (int stone = 0; stone < (angular ? 3 : 4); stone++)
            {
                System.Random random = new(unchecked(5719 + seed * 104729 + stone * 7919));
                float R(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
                float radiusX = R(.04f, .07f), radiusZ = R(.035f, .062f);
                float radiusY = angular ? R(.035f, .068f) : R(.021f, .036f);
                float angle = stone * 137.50776f + R(-10, 10);
                float distance = stone == 0 ? 0 : R(.095f, .14f);
                Vector3 centre = Quaternion.Euler(0, angle, 0) * new Vector3(distance, 0, 0);
                Quaternion orientation = Quaternion.Euler(0, R(0, 360), 0);
                float phase = R(0, Mathf.PI * 2), skew = R(-.18f, .18f), slope = R(-.2f, .2f);
                List<Vector3> points = new(); List<int> faces = new();
                if (!angular)
                {
                    int rings = far ? 3 : 6, sides = far ? 7 : 10;
                    Vector3 Point(float phi, float theta)
                    {
                        float y = Mathf.Cos(phi), radial = Mathf.Sin(phi);
                        float bulge = 1 + .1f * Mathf.Sin(theta * 2 + phase) * radial
                            + .065f * Mathf.Cos(theta * 3 - phase) * radial * radial;
                        return new Vector3(radiusX * (Mathf.Cos(theta) * radial * bulge + skew * (1 - y * y)),
                            radiusY * Mathf.Max(0, y + .83f), radiusZ * Mathf.Sin(theta) * radial * bulge);
                    }
                    points.Add(Point(0, 0));
                    for (int ring = 1; ring < rings; ring++)
                        for (int side = 0; side < sides; side++) points.Add(Point(Mathf.PI * ring / rings, Mathf.PI * 2 * side / sides));
                    int bottom = points.Count; points.Add(Point(Mathf.PI, 0));
                    for (int side = 0; side < sides; side++)
                    {
                        int next = (side + 1) % sides;
                        faces.AddRange(new[] { 0, 1 + next, 1 + side });
                        for (int ring = 0; ring < rings - 2; ring++)
                        {
                            int a = 1 + ring * sides + side, b = 1 + ring * sides + next;
                            faces.AddRange(new[] { a, b, a + sides, b, b + sides, a + sides });
                        }
                        faces.AddRange(new[] { bottom, 1 + (rings - 2) * sides + side, 1 + (rings - 2) * sides + next });
                    }
                }
                else
                {
                    float golden = (1 + Mathf.Sqrt(5)) * .5f;
                    points.AddRange(new[] { new Vector3(-1,golden,0), new Vector3(1,golden,0), new Vector3(-1,-golden,0), new Vector3(1,-golden,0),
                        new Vector3(0,-1,golden), new Vector3(0,1,golden), new Vector3(0,-1,-golden), new Vector3(0,1,-golden),
                        new Vector3(golden,0,-1), new Vector3(golden,0,1), new Vector3(-golden,0,-1), new Vector3(-golden,0,1) });
                    for (int i = 0; i < points.Count; i++) points[i] = points[i].normalized;
                    faces.AddRange(new[] { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                        3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 });
                    if (!far)
                    {
                        var mids = new Dictionary<(int, int), int>(); List<int> subdivided = new();
                        int Mid(int a, int b)
                        {
                            var edge = a < b ? (a, b) : (b, a);
                            if (mids.TryGetValue(edge, out int index)) return index;
                            index = points.Count; points.Add((points[a] + points[b]).normalized); mids.Add(edge, index); return index;
                        }
                        for (int face = 0; face < faces.Count; face += 3)
                        {
                            int a = faces[face], b = faces[face + 1], c = faces[face + 2], ab = Mid(a,b), bc = Mid(b,c), ca = Mid(c,a);
                            subdivided.AddRange(new[] { a,ab,ca, b,bc,ab, c,ca,bc, ab,bc,ca });
                        }
                        faces = subdivided;
                    }
                    Vector3 fracture = new Vector3(Mathf.Cos(phase), .55f, Mathf.Sin(phase)).normalized;
                    for (int i = 0; i < points.Count; i++)
                    {
                        Vector3 p = points[i];
                        float bulge = 1 + .13f * p.x * p.z + .09f * Mathf.Sin(phase + p.y * 2);
                        p = new Vector3(p.x * bulge + skew * p.y, p.y * (.9f + .1f * p.x), p.z * bulge + skew * p.x * .4f);
                        p -= fracture * Mathf.Max(0, Vector3.Dot(p, fracture) - .77f);
                        p.y = Mathf.Clamp(p.y, -.62f, .78f + slope * p.x);
                        points[i] = new Vector3(p.x * radiusX, (p.y + .62f) * radiusY, p.z * radiusZ);
                    }
                }
                float top = 0; foreach (Vector3 p in points) top = Mathf.Max(top, p.y);
                Vector3 interior = new(0, top * .5f, 0);
                for (int face = 0; face < faces.Count; face += 3)
                {
                    Vector3 a = points[faces[face]], b = points[faces[face + 1]], c = points[faces[face + 2]];
                    if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-14f) continue;
                    if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3 - interior) < 0) (b, c) = (c, b);
                    int first = vertices.Count;
                    foreach (Vector3 p in new[] { a, b, c })
                    {
                        vertices.Add(centre + orientation * p);
                        uv.Add(new Vector2(.5f + p.x / (radiusX * 2.5f), .5f + p.z / (radiusZ * 2.5f)));
                        heights.Add(top > 0 ? p.y / top : 0);
                    }
                    triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
                }
            }
            Mesh mesh = new() { name = "DPT Built-in " + (angular ? "Rocks" : "Pebbles") + (far ? " LOD" : ""), hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds(); return mesh;
        }
        #endregion

        #region Additional Built-in Presets
        private static Mesh CreateAdditionalBuiltInMesh(DPT_ScatterProfile.BuiltInPreset preset, int seed, bool far,
            bool smooth, out List<float> heights)
        {
            Builder b = new();
            for (int element = 0; element < Count(preset, far); element++)
            {
                System.Random random = new(unchecked(7919 + (seed * 104729) + (element * 10007) + ((int)preset * 379)));
                float R(float min, float max)
                {
                    return Mathf.Lerp(min, max, (float)random.NextDouble());
                }

                float angle = (element * 137.507764f) + R(-12, 12);
                Vector3 outward = Quaternion.Euler(0, angle, 0) * Vector3.forward;
                Vector3 side = Vector3.Cross(Vector3.up, outward);
                Vector3 root = outward * (element == 0 ? .015f : R(.035f, .16f));
                switch (preset)
                {
                    case DPT_ScatterProfile.BuiltInPreset.ShortGrass:
                    case DPT_ScatterProfile.BuiltInPreset.TallGrass:
                        {
                            bool tall = preset == DPT_ScatterProfile.BuiltInPreset.TallGrass;
                            float height = tall ? R(.68f, 1.05f) : R(.14f, .3f);
                            float width = tall ? R(.018f, .034f) : R(.026f, .045f);
                            float lean = tall ? R(.18f, .34f) : R(.09f, .18f);
                            List<Vector3> centres = new(); List<float> widths = new();
                            int rings = far ? 2 : 4;
                            for (int ring = 0; ring <= rings; ring++)
                            {
                                float t = ring / (float)rings;
                                centres.Add(root + (Vector3.up * (height * t)) + (outward * (lean * t * t)));
                                widths.Add(width * Mathf.Pow(1 - t, .65f));
                            }
                            b.Blade(centres, widths, side, .006f, 0, 1);
                            break;
                        }
                    case DPT_ScatterProfile.BuiltInPreset.Ferns:
                        {
                            float length = R(.38f, .55f), lift = R(.28f, .46f);
                            Vector3 Centre(float t)
                            {
                                return root + (outward * (length * t)) + (Vector3.up * (lift * Mathf.Sin(t * Mathf.PI * .72f)));
                            }

                            b.Tube(new[] { Centre(0), Centre(.5f), Centre(1) }, new[] { .006f, .004f, .0015f }, far ? 3 : 4, 0, 1);
                            int pairs = far ? 3 : 6;
                            for (int pair = 0; pair < pairs; pair++)
                            {
                                float t = .15f + (.72f * pair / (pairs - 1f));
                                float leafLength = .18f * Mathf.Pow(1 - t, .45f);
                                for (int sign = -1; sign <= 1; sign += 2)
                                {
                                    Vector3 start = Centre(t);
                                    Vector3 tip = start + (side * (sign * leafLength)) + (outward * (leafLength * .45f)) + (Vector3.up * .015f);
                                    b.Leaf(start, tip, leafLength * (far ? .46f : .36f), .01f, .3f + (.6f * t));
                                }
                            }
                            b.Leaf(Centre(.86f), Centre(1.06f), .018f, .006f, 1);
                            break;
                        }
                    case DPT_ScatterProfile.BuiltInPreset.Reeds:
                        {
                            float height = R(.54f, .81f), lean = R(.042f, .108f);
                            Vector3 Centre(float t)
                            {
                                return root + (Vector3.up * (height * t)) + (outward * (lean * t * t));
                            }

                            b.Tube(new[] { Centre(0), Centre(.45f), Centre(.8f) }, new[] { .011f, .009f, .006f }, far ? 3 : 5, 0, .68f);
                            b.Tube(new[] { Centre(.78f), Centre(.84f), Centre(.96f), Centre(1) },
                                new[] { .008f, .028f, .024f, .005f }, far ? 4 : 6, .8f, 1);
                            int leaves = far ? 1 : 2;
                            for (int leaf = 0; leaf < leaves; leaf++)
                            {
                                Vector3 start = Centre(.27f + (.18f * leaf));
                                Vector3 direction = leaf == 0 ? outward : -outward;
                                b.Blade(new[] { start, start + (direction * .09f) + (Vector3.up * (height * .22f)),
                                start + (direction * .216f) + (Vector3.up * (height * .28f)) }, new[] { .012f, .035f, 0f }, side, .005f, .1f, .65f);
                            }
                            break;
                        }
                    case DPT_ScatterProfile.BuiltInPreset.Lavender:
                        {
                            float height = R(.42f, .64f), lean = R(.045f, .1f);
                            Vector3 Centre(float t)
                            {
                                return root + (Vector3.up * (height * t)) + (outward * (lean * t * t));
                            }

                            b.Tube(new[] { Centre(0), Centre(.35f), Centre(.67f) },
                            new[] { .0045f, .0035f, .0025f }, far ? 3 : 4, 0, .55f);
                            if (!far && (element == 0 || element == 2))
                            {
                                float t = element == 0 ? .25f : .38f;
                                b.Leaf(Centre(t), Centre(t) + (side * ((element == 0 ? 1 : -1) * .05f)) + (Vector3.up * .02f),
                                    .006f, .002f, .4f);
                            }
                            if (far)
                            {
                                b.Tube(new[] { Centre(.65f), Centre(.75f), Centre(.92f), Centre(1.03f) },
                                    new[] { .009f, .029f, .023f, 0f }, 4, .7f, 1);
                            }
                            else
                            {
                                b.Tube(new[] { Centre(.65f), Centre(.71f), Centre(.75f), Centre(.8f),
                                Centre(.84f), Centre(.89f), Centre(.95f), Centre(1.03f) },
                                    new[] { .009f, .029f, .024f, .027f, .022f, .025f, .016f, 0f }, 5, .7f, 1);
                            }
                            break;
                        }
                    case DPT_ScatterProfile.BuiltInPreset.Clover:
                        {
                            float height = R(.07f, .15f), radius = R(.025f, .037f);
                            Vector3 top = root + (Vector3.up * height);
                            b.Tube(new[] { root, top }, new[] { .003f, .002f }, far ? 3 : 4, 0, .4f);
                            for (int leaf = 0; leaf < 3; leaf++)
                            {
                                Vector3 direction = Quaternion.Euler(0, angle + (leaf * 120), 0) * Vector3.forward;
                                b.HeartLeaf(top, direction, radius, far ? 6 : 10);
                            }
                            break;
                        }
                    case DPT_ScatterProfile.BuiltInPreset.Shrubs:
                        {
                            float height = R(.4f, .66f);
                            Vector3 end = root + (Vector3.up * height) + (outward * .2f);
                            b.Tube(new[] { root, Vector3.Lerp(root, end, .45f), end }, new[] { .018f, .011f, .004f }, far ? 3 : 5, 0, .25f);
                            int tiers = far ? 2 : 4;
                            for (int tier = 0; tier < tiers; tier++)
                            {
                                float t = .25f + (.65f * tier / (tiers - 1f));
                                Vector3 start = Vector3.Lerp(root, end, t);
                                for (int sign = -1; sign <= 1; sign += 2)
                                {
                                    b.Leaf(start, start + (side * (sign * .17f)) + (outward * .065f) + (Vector3.up * .07f),
                                    (far ? .086f : .072f) * (1 - (t * .3f)), .014f, .35f + (.65f * t));
                                }

                                if (!far)
                                {
                                    b.Leaf(start, start + (outward * .19f) + (Vector3.up * .08f), .075f * (1 - (t * .3f)), .016f, .35f + (.65f * t));
                                }
                            }
                            b.Leaf(end - (Vector3.up * .05f), end + (Vector3.up * .1f), .046f, .013f, 1);
                            break;
                        }
                    case DPT_ScatterProfile.BuiltInPreset.Crystals:
                        {
                            float height = element == 0 ? .62f : R(.22f, .48f), radius = R(.045f, .08f);
                            Vector3 lean = outward * R(.035f, .14f);
                            b.Tube(new[] { root, root + (Vector3.up * (height * .75f)) + (lean * .75f),
                            root + (Vector3.up * height) + lean }, new[] { radius, radius * .85f, 0f }, far ? 4 : 6, 0, 1);
                            break;
                        }
                    case DPT_ScatterProfile.BuiltInPreset.FallenBranches:
                        {
                            if (element != 0)
                            {
                                break;
                            }

                            Vector3 a = new(-.42f, .045f, -.08f), c = new(.46f, .05f, .04f), middle = new(.02f, .055f, .025f);
                            b.Tube(new[] { a, middle, c }, new[] { .045f, .035f, .024f }, far ? 4 : 7, .2f, .65f);
                            int forks = far ? 1 : 2;
                            for (int fork = 0; fork < forks; fork++)
                            {
                                float t = .3f + (fork * .32f);
                                Vector3 start = t < .5f ? Vector3.Lerp(a, middle, t * 2) : Vector3.Lerp(middle, c, (t - .5f) * 2);
                                Vector3 tip = new(start.x + R(.09f, .18f), .006f, start.z + ((fork % 2 == 0 ? 1 : -1) * R(.16f, .24f)));
                                b.Tube(new[] { start, Vector3.Lerp(start, tip, .65f), tip },
                                    new[] { .024f, .014f, .006f }, far ? 3 : 5, .3f, 1);
                            }
                            break;
                        }
                }
            }
            heights = b.heights;
            return b.Mesh("DPT Built-in " + preset + (far ? " LOD" : ""), smooth && preset != DPT_ScatterProfile.BuiltInPreset.Crystals);
        }

        private static int Count(DPT_ScatterProfile.BuiltInPreset preset, bool far)
        {
            return preset switch
            {
                DPT_ScatterProfile.BuiltInPreset.ShortGrass => far ? 6 : 11,
                DPT_ScatterProfile.BuiltInPreset.TallGrass => far ? 5 : 8,
                DPT_ScatterProfile.BuiltInPreset.Ferns => far ? 3 : 5,
                DPT_ScatterProfile.BuiltInPreset.Reeds => far ? 4 : 6,
                DPT_ScatterProfile.BuiltInPreset.Lavender => far ? 3 : 5,
                DPT_ScatterProfile.BuiltInPreset.Clover => far ? 5 : 7,
                DPT_ScatterProfile.BuiltInPreset.Shrubs => far ? 3 : 5,
                DPT_ScatterProfile.BuiltInPreset.Crystals => far ? 3 : 5,
                _ => 1
            };
        }

        private sealed class Builder
        {
            internal readonly List<Vector3> vertices = new();
            internal readonly List<Vector2> uv = new();
            internal readonly List<int> triangles = new();
            internal readonly List<float> heights = new();

            private void Triangle(Vector3 a, Vector3 b, Vector3 c, float ha, float hb, float hc)
            {
                if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-14f)
                {
                    return;
                }

                int first = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(.5f, 1));
                heights.Add(ha); heights.Add(hb); heights.Add(hc);
                triangles.Add(first); triangles.Add(first + 1); triangles.Add(first + 2);
            }

            internal void Tube(IReadOnlyList<Vector3> centres, IReadOnlyList<float> radii, int sides, float bottom, float top)
            {
                Vector3 direction = (centres[centres.Count - 1] - centres[0]).normalized;
                Vector3 right = Vector3.Cross(direction, Mathf.Abs(direction.y) < .9f ? Vector3.up : Vector3.forward).normalized;
                Vector3 forward = Vector3.Cross(direction, right);
                Vector3 Point(int ring, int side)
                {
                    return centres[ring] +
                    (((right * Mathf.Cos(side * Mathf.PI * 2 / sides)) + (forward * Mathf.Sin(side * Mathf.PI * 2 / sides))) * radii[ring]);
                }

                for (int ring = 0; ring < centres.Count - 1; ring++)
                {
                    float lower = Mathf.Lerp(bottom, top, ring / (centres.Count - 1f));
                    float upper = Mathf.Lerp(bottom, top, (ring + 1) / (centres.Count - 1f));
                    for (int side = 0; side < sides; side++)
                    {
                        int next = (side + 1) % sides;
                        Triangle(Point(ring, side), Point(ring, next), Point(ring + 1, side), lower, lower, upper);
                        Triangle(Point(ring, next), Point(ring + 1, next), Point(ring + 1, side), lower, upper, upper);
                    }
                }
                for (int side = 0; side < sides; side++)
                {
                    int next = (side + 1) % sides, last = centres.Count - 1;
                    Triangle(centres[0], Point(0, next), Point(0, side), bottom, bottom, bottom);
                    Triangle(centres[last], Point(last, side), Point(last, next), top, top, top);
                }
            }

            internal void Blade(IReadOnlyList<Vector3> centres, IReadOnlyList<float> widths, Vector3 side, float thickness, float bottom, float top)
            {
                Vector3 ridge = Vector3.Cross((centres[centres.Count - 1] - centres[0]).normalized, side).normalized;
                float Thickness(int ring)
                {
                    return thickness * (1 - (ring / (centres.Count - 1f)));
                }

                Vector3 Point(int ring, int corner)
                {
                    return centres[ring] + (corner switch
                    { 0 => side * widths[ring], 1 => ridge * Thickness(ring), 2 => -side * widths[ring], _ => -ridge * Thickness(ring) });
                }

                for (int ring = 0; ring < centres.Count - 1; ring++)
                {
                    for (int corner = 0; corner < 4; corner++)
                    {
                        int next = (corner + 1) % 4;
                        float lower = Mathf.Lerp(bottom, top, ring / (centres.Count - 1f));
                        float upper = Mathf.Lerp(bottom, top, (ring + 1) / (centres.Count - 1f));
                        Triangle(Point(ring, corner), Point(ring, next), Point(ring + 1, corner), lower, lower, upper);
                        Triangle(Point(ring, next), Point(ring + 1, next), Point(ring + 1, corner), lower, upper, upper);
                    }
                }
            }

            internal void Leaf(Vector3 start, Vector3 tip, float width, float thickness, float height)
            {
                Vector3 side = Vector3.Cross(Vector3.up, tip - start).normalized * width;
                Vector3 middle = Vector3.Lerp(start, tip, .52f);
                Vector3 left = middle - side, right = middle + side;
                Vector3 upper = middle + (Vector3.up * thickness), lower = middle - (Vector3.up * thickness);
                Triangle(start, left, upper, height, height, height); Triangle(left, tip, upper, height, height, height);
                Triangle(tip, right, upper, height, height, height); Triangle(right, start, upper, height, height, height);
                Triangle(start, lower, left, height, height, height); Triangle(left, lower, tip, height, height, height);
                Triangle(tip, lower, right, height, height, height); Triangle(right, lower, start, height, height, height);
            }

            internal void HeartLeaf(Vector3 start, Vector3 direction, float radius, int sides)
            {
                Vector3 side = Vector3.Cross(Vector3.up, direction);
                Vector3 centre = start + (direction * (radius * 1.1f));
                Vector3 Point(int i)
                {
                    float angle = i * Mathf.PI * 2 / sides;
                    float shape = .78f - (.22f * Mathf.Cos(angle));
                    return centre + (direction * (Mathf.Cos(angle) * radius * shape)) + (side * (Mathf.Sin(angle) * radius));
                }
                for (int i = 0; i < sides; i++)
                {
                    Triangle(centre + (Vector3.up * .004f), Point(i), Point(i + 1), .75f, 1, 1);
                    Triangle(centre - (Vector3.up * .004f), Point(i + 1), Point(i), .7f, 1, 1);
                }
            }

            internal Mesh Mesh(string name, bool smooth)
            {
                Mesh mesh = new() { name = name, hideFlags = HideFlags.HideAndDontSave };
                mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals();
                if (smooth)
                {
                    Vector3[] normals = mesh.normals; Dictionary<Vector3, Vector3> sums = new();
                    for (int i = 0; i < vertices.Count; i++)
                    {
                        sums[vertices[i]] = sums.TryGetValue(vertices[i], out Vector3 value) ? value + normals[i] : normals[i];
                    }

                    for (int i = 0; i < normals.Length; i++)
                    {
                        Vector3 normal = sums[vertices[i]];
                        if (normal.sqrMagnitude > 1e-8f)
                        {
                            normals[i] = normal.normalized;
                        }
                    }
                    mesh.SetNormals(normals);
                }
                mesh.RecalculateTangents(); mesh.RecalculateBounds(); return mesh;
            }
        }
        #endregion
    }
}
