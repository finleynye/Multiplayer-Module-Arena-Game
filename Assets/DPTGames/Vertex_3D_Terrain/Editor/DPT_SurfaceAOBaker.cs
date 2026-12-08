using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static class DPT_SurfaceAOBaker
    {
        public static float[] BakeMeshAO(Mesh mesh, Transform transform, int samples = 64, float maxDistance = 2.0f, float intensity = 1.0f, int blurPasses = 1)
        {
            if (mesh == null || transform == null)
            {
                return null;
            }

            GameObject tempColObj = new("TempAO_Collider") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                MeshCollider col = tempColObj.AddComponent<MeshCollider>();
                col.sharedMesh = mesh;

                tempColObj.transform.SetPositionAndRotation(transform.position, transform.rotation);
                tempColObj.transform.localScale = transform.localScale;

                List<MeshCollider> colliders = new() { col };
                return ComputeRaycastAO(mesh, transform, colliders, samples, maxDistance, intensity, blurPasses);
            }
            finally
            {
                if (tempColObj != null)
                {
                    UnityEngine.Object.DestroyImmediate(tempColObj);
                }
            }
        }

        public static float[] ComputeRaycastAO(
            Mesh mesh,
            Transform rTransform,
            List<MeshCollider> globalColliders,
            int samples,
            float maxDistance,
            float intensity,
            int blurPasses)
        {
            Vector3[] verts = mesh.vertices;
            Vector3[] normals = mesh.normals;
            int[] tris = mesh.triangles;
            int count = verts.Length;
            float[] aoData = new float[count];

            if (normals == null || normals.Length != count)
            {
                mesh.RecalculateNormals();
                normals = mesh.normals;
            }

            Matrix4x4 l2w = rTransform.localToWorldMatrix;
            Vector3 worldScale = rTransform.lossyScale;
            float minScale = Mathf.Min(Mathf.Abs(worldScale.x), Mathf.Min(Mathf.Abs(worldScale.y), Mathf.Abs(worldScale.z)));
            float worldMaxDist = maxDistance * (minScale > 0.001f ? minScale : 1f);

            bool isFlipped = IsMatrixFlipped(l2w);
            bool queriesHitBackfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;

            int progressStep = Mathf.Max(1, count / 20);

            try
            {
                for (int i = 0; i < count; i++)
                {
                    if (i % progressStep == 0)
                    {
                        float progress = (float)i / count;
                        if (EditorUtility.DisplayCancelableProgressBar("Baking Ambient Occlusion", $"Processing Vertex {i}/{count}...", progress))
                        {
                            break;
                        }
                    }

                    Vector3 nLocal = normals[i];
                    if (isFlipped)
                    {
                        nLocal = -nLocal;
                    }

                    Vector3 worldPos = l2w.MultiplyPoint3x4(verts[i]);
                    Vector3 worldNorm = l2w.MultiplyVector(nLocal).normalized;

                    Vector3 surfaceOffset = worldNorm * 0.005f;
                    Vector3 origin = worldPos + surfaceOffset;

                    float unoccludedHits = 0f;
                    Vector3 tangent = Mathf.Abs(worldNorm.y) < 0.99f ? Vector3.Cross(worldNorm, Vector3.up).normalized : Vector3.Cross(worldNorm, Vector3.right).normalized;
                    Vector3 bitangent = Vector3.Cross(worldNorm, tangent).normalized;

                    for (int s = 0; s < samples; s++)
                    {
                        float u = (s + 0.5f) / samples;
                        float v = (float)(s * 0.61803398875) % 1.0f;

                        float r = Mathf.Sqrt(u);
                        float theta = 2.0f * Mathf.PI * v;

                        float x = r * Mathf.Cos(theta);
                        float y = r * Mathf.Sin(theta);
                        float z = Mathf.Sqrt(Mathf.Max(0.0f, 1.0f - u));

                        Vector3 rayDir = ((tangent * x) + (bitangent * y) + (worldNorm * z)).normalized;

                        bool hitAny = false;
                        float closestDist = worldMaxDist;

                        for (int cIdx = 0; cIdx < globalColliders.Count; cIdx++)
                        {
                            MeshCollider mc = globalColliders[cIdx];
                            if (mc != null && mc.Raycast(new Ray(origin, rayDir), out RaycastHit hit, worldMaxDist))
                            {
                                if (hit.distance < closestDist)
                                {
                                    closestDist = hit.distance;
                                    hitAny = true;
                                }
                            }
                        }

                        if (hitAny)
                        {
                            float falloff = closestDist / worldMaxDist;
                            unoccludedHits += falloff;
                        }
                        else
                        {
                            unoccludedHits += 1.0f;
                        }
                    }

                    float occludedFraction = 1.0f - (unoccludedHits / samples);
                    float ao = 1.0f - Mathf.Clamp01(Mathf.Pow(occludedFraction, intensity));
                    aoData[i] = Mathf.Clamp01(ao);
                }
            }
            finally
            {
                Physics.queriesHitBackfaces = queriesHitBackfaces;
                EditorUtility.ClearProgressBar();
            }

            if (blurPasses > 0 && tris != null && tris.Length > 0)
            {
                List<int>[] adj = new List<int>[count];
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                    adj[i0] ??= new List<int>(6);
                    adj[i1] ??= new List<int>(6);
                    adj[i2] ??= new List<int>(6);
                    adj[i0].Add(i1); adj[i0].Add(i2);
                    adj[i1].Add(i0); adj[i1].Add(i2);
                    adj[i2].Add(i0); adj[i2].Add(i1);
                }

                for (int pass = 0; pass < blurPasses; pass++)
                {
                    float[] blurred = new float[count];
                    for (int v = 0; v < count; v++)
                    {
                        float sum = aoData[v] * 2.0f;
                        float weight = 2.0f;
                        if (adj[v] != null)
                        {
                            for (int a = 0; a < adj[v].Count; a++)
                            {
                                sum += aoData[adj[v][a]];
                                weight += 1.0f;
                            }
                        }
                        blurred[v] = sum / weight;
                    }
                    aoData = blurred;
                }
            }

            return aoData;
        }

        private static bool IsMatrixFlipped(Matrix4x4 matrix)
        {
            Vector3 cross = Vector3.Cross(matrix.GetColumn(0), matrix.GetColumn(1));
            return Vector3.Dot(cross, matrix.GetColumn(2)) < 0f;
        }
    }
}
