using System;
using System.Collections.Generic;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    internal static partial class DPT_PathGeometry
    {
        private const float Epsilon = 0.00001f;
        private const int StairBevelSegments = 3;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
        #endif
        public static Action<string> DiagnosticSink;

        private static float EvaluateSegmentedSmoothStep(float t, int segments)
        {
            t = Mathf.Clamp01(t);
            segments = Mathf.Max(1, segments);

            float scaled = t * segments;
            int segment = Mathf.Min(
                Mathf.FloorToInt(scaled),
                segments - 1);
            float localT = scaled - segment;

            float t0 = segment / (float)segments;
            float t1 = (segment + 1f) / segments;
            float y0 = t0 * t0 * (3f - (2f * t0));
            float y1 = t1 * t1 * (3f - (2f * t1));

            return Mathf.Lerp(y0, y1, localT);
        }

        private sealed class Profile
        {
            public List<SplineNode> nodes;
            public List<(float distance, float t, Vector3 pos)> lut;
            public bool closed, planet;
            public Vector3 center;
            public float width, falloff, reach, height, depth, offset, bevel, strength, startElevation, direction;
            public bool useIndependentDepth;
            public float shoulderFraction;
            public BrushFalloffMode falloffMode;

            public Sample At(Vector3 p)
            {
                float best = float.MaxValue;
                Sample result = default;
                Vector3 gravity = planet ? (p - center).normalized : Vector3.up;
                for (int i = 0; i + 1 < lut.Count; i++)
                {
                    Vector3 a = lut[i].pos, b = lut[i + 1].pos;
                    Vector3 segment = Vector3.ProjectOnPlane(b - a, gravity);
                    float length2 = segment.sqrMagnitude;
                    if (length2 < 1e-10f)
                    {
                        continue;
                    }

                    float fraction = Mathf.Clamp01(Vector3.Dot(p - a, segment) / length2);
                    Vector3 c = Vector3.Lerp(a, b, fraction);
                    Vector3 axis = planet ? (c - center).normalized : Vector3.up;
                    float elevation = Vector3.Dot(p - c, axis);
                    if (Mathf.Abs(elevation) > reach)
                    {
                        continue;
                    }

                    Vector3 tangent = segment.normalized;
                    Vector3 right = Vector3.Cross(axis, tangent).normalized;
                    float lateral = Vector3.Dot(p - c, right);
                    float past = Vector3.Dot(p - c, tangent);
                    float along = Mathf.Lerp(lut[i].distance, lut[i + 1].distance, fraction) + past;
                    float start = closed ? 1f : along;
                    float end = closed ? 1f : lut[^1].distance - along;
                    float score = Vector3.ProjectOnPlane(p - c, axis).sqrMagnitude;
                    score += elevation * elevation * 0.00001f;
                    if (score >= best)
                    {
                        continue;
                    }

                    best = score;
                    float t = Mathf.Lerp(lut[i].t, lut[i + 1].t, fraction);
                    float half = width * 0.5f * DPT_SurfaceSplineUtility.EvaluateWidthMultiplier(t, nodes, closed);
                    float rise = (planet ? (c - center).magnitude : c.y) - startElevation;
                    result = new Sample
                    {
                        valid = true,
                        axis = axis,
                        units = useIndependentDepth
                            ? along / depth
                            : (rise + offset) / height,
                        margins = new Vector4(half + lateral, half - lateral, start, end)
                    };
                }
                return result;
            }

            public float Influence(Sample sample)
            {
                if (!sample.valid)
                {
                    return 0f;
                }

                float side = Mathf.Max(-sample.margins.x, -sample.margins.y);
                float cap = Mathf.Max(-sample.margins.z, -sample.margins.w);
                return Weight(side) * Weight(cap);
            }

            private float Weight(float distance)
            {
                if (distance <= 0f)
                {
                    return 1f;
                }

                if (falloff <= Epsilon || distance >= falloff)
                {
                    return 0f;
                }

                float t = distance / falloff;
                return falloffMode switch
                {
                    BrushFalloffMode.Hard => 1f,
                    BrushFalloffMode.Linear => 1f - t,
                    _ => 1f - (t * t * (3f - (2f * t)))
                };
            }

            public Vector3 Deform(Vertex vertex)
            {
                float influence = Influence(vertex.sample) * strength;
                if (influence <= 0f)
                {
                    return vertex.p;
                }

                float units = vertex.sample.units;
                float step = Mathf.Floor(units);
                float fraction = units - step;
                float bevelWidth = Mathf.Max(bevel, Epsilon);
                float bevelStart = 1f - bevelWidth;
                float bevelT = Mathf.Clamp01((fraction - bevelStart) / bevelWidth);
                float roundedT = EvaluateSegmentedSmoothStep(
                    bevelT,
                    StairBevelSegments);
                float level = step + roundedT;
                float target = useIndependentDepth
                    ? startElevation + offset + (direction * level * height)
                    : startElevation + (level * height);
                if (planet)
                {
                    Vector3 radial = vertex.p - center;
                    return center + (radial.normalized * Mathf.Lerp(radial.magnitude, target, influence));
                }
                Vector3 p = vertex.p;
                p.y = Mathf.Lerp(p.y, target, influence);
                return p;
            }
        }

        private struct Sample
        {
            public bool valid;
            public Vector3 axis;
            public float units;
            public Vector4 margins;
        }

        private struct Vertex
        {
            public Vector3 p;
            public Vector2 uv;
            public Color32 color;
            public Vector4 uv2, uv3;
            public Sample sample;

            public static Vertex Lerp(Vertex a, Vertex b, float t)
            {
                bool direct = a.uv2.y > -90f;
                Color32 c = direct ? (Color32)Color.Lerp(a.color, b.color, t) : a.color;
                c.a = (byte)Mathf.RoundToInt(Mathf.Lerp(a.color.a, b.color.a, t));
                return new Vertex
                {
                    p = Vector3.Lerp(a.p, b.p, t),
                    uv = Vector2.Lerp(a.uv, b.uv, t),
                    color = c,
                    uv2 = Vector4.Lerp(a.uv2, b.uv2, t),
                    uv3 = Vector4.Lerp(a.uv3, b.uv3, t),
                    sample = new Sample
                    {
                        valid = a.sample.valid && b.sample.valid,
                        axis = Vector3.Lerp(a.sample.axis, b.sample.axis, t).normalized,
                        units = Mathf.Lerp(a.sample.units, b.sample.units, t),
                        margins = Vector4.Lerp(a.sample.margins, b.sample.margins, t)
                    }
                };
            }
        }

        private sealed class Output
        {
            public readonly List<Vector3> positions = new();
            public readonly List<Vector2> uv = new();
            public readonly List<Color32> colors = new();
            public readonly List<Vector4> uv2 = new(), uv3 = new();
            public readonly List<int> triangles = new();
            public bool hasUV3;
            public bool weldAcrossFaceNormals;

            private readonly Dictionary<
                (Vector3Int position, Vector3Int normal),
                List<int>> vertexBuckets = new();

            private readonly HashSet<
                (Vector3Int a, Vector3Int b, Vector3Int c)>
                emittedTriangles = new();

            private static int CompareKey(
                Vector3Int a,
                Vector3Int b)
            {
                int x = a.x.CompareTo(b.x);
                if (x != 0)
                {
                    return x;
                }

                int y = a.y.CompareTo(b.y);
                return y != 0 ? y : a.z.CompareTo(b.z);
            }

            private static void SortTriangleKeys(
                ref Vector3Int a,
                ref Vector3Int b,
                ref Vector3Int c)
            {
                if (CompareKey(a, b) > 0)
                {
                    (a, b) = (b, a);
                }

                if (CompareKey(b, c) > 0)
                {
                    (b, c) = (c, b);
                }

                if (CompareKey(a, b) > 0)
                {
                    (a, b) = (b, a);
                }
            }

            private static Vector3Int NormalKey(Vector3 normal)
            {
                if (normal.sqrMagnitude > 1e-12f)
                {
                    normal.Normalize();
                }

                return new Vector3Int(
                    Mathf.RoundToInt(normal.x * 1000f),
                    Mathf.RoundToInt(normal.y * 1000f),
                    Mathf.RoundToInt(normal.z * 1000f));
            }

            private bool AttributesMatch(
                int index,
                Vertex vertex)
            {
                if ((uv[index] - vertex.uv).sqrMagnitude > 1e-10f)
                {
                    return false;
                }

                return colors[index].Equals(vertex.color) && (uv2[index] - vertex.uv2).sqrMagnitude <= 1e-10f && (!hasUV3 ||
                    (uv3[index] - vertex.uv3).sqrMagnitude <= 1e-10f);
            }

            private int GetOrAddVertex(
                Vertex vertex,
                Vector3 faceNormal)
            {
                Vector3Int positionKey = Key(vertex.p);
                Vector3Int normalKey = weldAcrossFaceNormals
                    ? Vector3Int.zero
                    : NormalKey(faceNormal);
                (Vector3Int positionKey, Vector3Int normalKey) bucketKey = (positionKey, normalKey);

                if (vertexBuckets.TryGetValue(
                        bucketKey,
                        out List<int> bucket))
                {
                    for (int i = 0; i < bucket.Count; i++)
                    {
                        int index = bucket[i];

                        if (AttributesMatch(index, vertex))
                        {
                            return index;
                        }
                    }
                }
                else
                {
                    bucket = new List<int>(2);
                    vertexBuckets[bucketKey] = bucket;
                }

                int newIndex = positions.Count;

                positions.Add(vertex.p);
                uv.Add(vertex.uv);
                colors.Add(vertex.color);
                uv2.Add(vertex.uv2);
                uv3.Add(vertex.uv3);

                bucket.Add(newIndex);

                return newIndex;
            }

            private readonly Color32[] triangleBiomeColors =
                new Color32[3];

            private readonly Vector4[] triangleBiomeUV2 =
                new Vector4[3];

            private void HarmonizeAtlasTriangle(
                ref Vertex a,
                ref Vertex b,
                ref Vertex c)
            {
                if (a.uv2.y > -90f ||
                    b.uv2.y > -90f ||
                    c.uv2.y > -90f)
                {
                    return;
                }

                triangleBiomeColors[0] = a.color;
                triangleBiomeColors[1] = b.color;
                triangleBiomeColors[2] = c.color;

                triangleBiomeUV2[0] = a.uv2;
                triangleBiomeUV2[1] = b.uv2;
                triangleBiomeUV2[2] = c.uv2;

                DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(
                    0,
                    1,
                    2,
                    triangleBiomeColors,
                    triangleBiomeUV2,
                    null);

                a.color = triangleBiomeColors[0];
                b.color = triangleBiomeColors[1];
                c.color = triangleBiomeColors[2];

                a.uv2 = triangleBiomeUV2[0];
                b.uv2 = triangleBiomeUV2[1];
                c.uv2 = triangleBiomeUV2[2];
            }

            public void Triangle(Vertex a, Vertex b, Vertex c)
            {
                HarmonizeAtlasTriangle(
                    ref a,
                    ref b,
                    ref c);

                Vector3Int keyA = Key(a.p);
                Vector3Int keyB = Key(b.p);
                Vector3Int keyC = Key(c.p);

                if (keyA == keyB ||
                    keyB == keyC ||
                    keyC == keyA)
                {
                    return;
                }

                Vector3 faceNormal =
                    Vector3.Cross(
                        b.p - a.p,
                        c.p - a.p);

                if (faceNormal.sqrMagnitude < 1e-20f)
                {
                    return;
                }
                Vector3Int sortedA = keyA;
                Vector3Int sortedB = keyB;
                Vector3Int sortedC = keyC;

                SortTriangleKeys(
                    ref sortedA,
                    ref sortedB,
                    ref sortedC);

                if (!emittedTriangles.Add(
                        (sortedA, sortedB, sortedC)))
                {
                    return;
                }

                int i0 = GetOrAddVertex(a, faceNormal);
                int i1 = GetOrAddVertex(b, faceNormal);
                int i2 = GetOrAddVertex(c, faceNormal);

                if (i0 == i1 ||
                    i1 == i2 ||
                    i2 == i0)
                {
                    return;
                }

                triangles.Add(i0);
                triangles.Add(i1);
                triangles.Add(i2);
            }

            public void Polygon(List<Vertex> polygon, Vector3? projectionNormal = null)
            {
                if (polygon.Count < 3)
                {
                    return;
                }

                if (projectionNormal.HasValue)
                {
                    Vector3 area = Vector3.zero;
                    for (int i = 1; i + 1 < polygon.Count; i++)
                    {
                        area += Vector3.Cross(polygon[i].p - polygon[0].p, polygon[i + 1].p - polygon[0].p);
                    }

                    if (Vector3.Dot(area, projectionNormal.Value) <= area.magnitude * 0.00001f)
                    {
                        return;
                    }
                }

                List<(Vertex, Vertex, Vertex)> faces = new();

                if (Triangulate(polygon, faces, projectionNormal))
                {
                    foreach ((Vertex, Vertex, Vertex) face in faces)
                    {
                        Triangle(
                            face.Item1,
                            face.Item2,
                            face.Item3);
                    }

                    return;
                }
                Vertex center = polygon[0];
                for (int i = 1; i < polygon.Count; i++)
                {
                    center = Vertex.Lerp(center, polygon[i], 1f / (i + 1));
                }

                for (int i = 0; i < polygon.Count; i++)
                {
                    Triangle(
                        center,
                        polygon[i],
                        polygon[(i + 1) % polygon.Count]);
                }
            }

            public Output SimplifyStairJoins(Profile profile)
            {
                Dictionary<Vector3Int, int> groups = new();
                List<Vector3> points = new();
                List<HashSet<int>> incident = new();
                int[] ids = new int[positions.Count];
                for (int i = 0; i < positions.Count; i++)
                {
                    if (!groups.TryGetValue(Key(positions[i]), out int id))
                    {
                        id = points.Count; groups.Add(Key(positions[i]), id);
                        points.Add(positions[i]); incident.Add(new HashSet<int>());
                    }
                    ids[i] = id;
                }
                int[] faces = new int[triangles.Count];
                bool[] removed = new bool[triangles.Count / 3];
                Dictionary<(int, int), int> edges = new();
                (int, int) Edge(int a, int b)
                {
                    return a < b ? (a, b) : (b, a);
                }

                for (int i = 0; i < faces.Length; i++)
                {
                    faces[i] = ids[triangles[i]];
                    _ = incident[faces[i]].Add(i / 3);
                }
                for (int t = 0; t < faces.Length; t += 3)
                {
                    for (int c = 0; c < 3; c++)
                    {
                        (int, int) edge = Edge(faces[t + c], faces[t + ((c + 1) % 3)]);
                        edges[edge] = edges.TryGetValue(edge, out int n) ? n + 1 : 1;
                    }
                }

                bool[] pinned = new bool[points.Count];
                foreach (KeyValuePair<(int, int), int> edge in edges)
                {
                    if (edge.Value != 2)
                    {
                        pinned[edge.Key.Item1] = pinned[edge.Key.Item2] = true;
                    }
                }

                const int NoStairBoundary = int.MinValue;
                int StairBoundaryId(Vector3 p)
                {
                    Sample sample = profile.At(p);
                    if (!sample.valid)
                    {
                        return NoStairBoundary;
                    }

                    float units = sample.units;
                    int step = Mathf.FloorToInt(units);
                    float fraction = units - step;
                    float tolerance = Mathf.Min(0.001f, profile.bevel / (StairBevelSegments * 8f));
                    const int BoundaryStride = 16;

                    if (fraction <= tolerance)
                    {
                        return step * BoundaryStride;
                    }

                    if (1f - fraction <= tolerance)
                    {
                        return (step + 1) * BoundaryStride;
                    }

                    float bevelStart = 1f - profile.bevel;
                    for (int segment = 0; segment < StairBevelSegments; segment++)
                    {
                        float boundary = bevelStart +
                            (profile.bevel * segment / StairBevelSegments);

                        if (Mathf.Abs(fraction - boundary) <= tolerance)
                        {
                            return (step * BoundaryStride) + segment + 1;
                        }
                    }

                    return NoStairBoundary;
                }

                int[] stairBoundaryIds = new int[points.Count];
                for (int i = 0; i < stairBoundaryIds.Length; i++)
                {
                    stairBoundaryIds[i] = StairBoundaryId(points[i]);
                }

                bool Inside(Vector3 p)
                {
                    Sample s = profile.At(p);
                    return s.valid && s.margins.x >= -Epsilon && s.margins.y >= -Epsilon &&
                        s.margins.z >= -Epsilon && s.margins.w >= -Epsilon;
                }
                bool[] eligible = new bool[points.Count];
                for (int i = 0; i < points.Count; i++)
                {
                    eligible[i] = Inside(points[i]);
                }

                for (int i = 0; i < positions.Count; i++)
                {
                    if (uv2[i].y > -90f)
                    {
                        eligible[ids[i]] = false;
                    }
                }

                bool Collapse(int from, int to)
                {
                    if (pinned[from] || pinned[to] || !eligible[from] || !eligible[to] ||
                        incident[from].Count == 0 || incident[to].Count == 0)
                    {
                        return false;
                    }

                    int fromBoundary = stairBoundaryIds[from];
                    int toBoundary = stairBoundaryIds[to];
                    if ((fromBoundary != NoStairBoundary || toBoundary != NoStairBoundary) &&
                        fromBoundary != toBoundary)
                    {
                        return false;
                    }

                    if (profile.shoulderFraction > 0f)
                    {
                        Sample a = profile.At(points[from]), b = profile.At(points[to]);
                        float ShoulderDistance(Sample s, float side)
                        {
                            return (side * (s.margins.x - s.margins.y) * 0.5f) -
                            ((s.margins.x + s.margins.y) * 0.5f * (1f - profile.shoulderFraction));
                        }

                        foreach (float side in new[] { -1f, 1f })
                        {
                            if (Mathf.Abs(ShoulderDistance(a, side)) < 0.0001f &&
                                Mathf.Abs(ShoulderDistance(b, side)) >= 0.0001f)
                            {
                                return false;
                            }
                        }
                    }
                    HashSet<int> shared = new(incident[from]); shared.IntersectWith(incident[to]);
                    if (shared.Count != 2)
                    {
                        return false;
                    }

                    HashSet<int> fromNeighbours = new(), toNeighbours = new();
                    foreach (int t in incident[from])
                    {
                        for (int c = 0; c < 3; c++)
                        {
                            _ = fromNeighbours.Add(faces[(t * 3) + c]);
                        }
                    }

                    foreach (int t in incident[to])
                    {
                        for (int c = 0; c < 3; c++)
                        {
                            _ = toNeighbours.Add(faces[(t * 3) + c]);
                        }
                    }

                    fromNeighbours.IntersectWith(toNeighbours);
                    _ = fromNeighbours.Remove(from); _ = fromNeighbours.Remove(to);
                    if (fromNeighbours.Count != 2)
                    {
                        return false;
                    }

                    foreach (int t in incident[from])
                    {
                        if (shared.Contains(t))
                        {
                            continue;
                        }

                        Vector3 a = points[faces[t * 3]], b = points[faces[(t * 3) + 1]], c = points[faces[(t * 3) + 2]];
                        Vector3 oldNormal = Vector3.Cross(b - a, c - a);
                        if (oldNormal.sqrMagnitude < 1e-20f)
                        {
                            return false;
                        }

                        float tolerance = Inside((a + b + c) / 3f) ? 0.00001f : Mathf.Min(0.015f, profile.height * 0.05f);
                        if (Mathf.Abs(Vector3.Dot(oldNormal.normalized, points[to] - points[from])) > tolerance)
                        {
                            return false;
                        }

                        if (faces[t * 3] == from)
                        {
                            a = points[to];
                        }

                        if (faces[(t * 3) + 1] == from)
                        {
                            b = points[to];
                        }

                        if (faces[(t * 3) + 2] == from)
                        {
                            c = points[to];
                        }

                        Vector3 newNormal = Vector3.Cross(b - a, c - a);
                        if (newNormal.sqrMagnitude < 1e-20f || Vector3.Dot(oldNormal.normalized, newNormal.normalized) < 0.995f)
                        {
                            return false;
                        }
                    }
                    int[] affected = new int[incident[from].Count]; incident[from].CopyTo(affected);
                    foreach (int t in affected)
                    {
                        if (shared.Contains(t))
                        {
                            removed[t] = true;
                            for (int c = 0; c < 3; c++)
                            {
                                _ = incident[faces[(t * 3) + c]].Remove(t);
                            }
                        }
                        else
                        {
                            for (int c = 0; c < 3; c++)
                            {
                                if (faces[(t * 3) + c] == from)
                                {
                                    faces[(t * 3) + c] = to;
                                }
                            }

                            _ = incident[to].Add(t);
                        }
                    }
                    incident[from].Clear();
                    return true;
                }
                for (int pass = 0; pass < 4; pass++)
                {
                    HashSet<(int, int)> unique = new();
                    for (int t = 0; t < removed.Length; t++)
                    {
                        if (!removed[t])
                        {
                            for (int c = 0; c < 3; c++)
                            {
                                _ = unique.Add(Edge(faces[(t * 3) + c], faces[(t * 3) + ((c + 1) % 3)]));
                            }
                        }
                    }

                    List<(int, int)> candidates = new(unique);
                    candidates.Sort((a, b) => (points[a.Item1] - points[a.Item2]).sqrMagnitude.CompareTo((points[b.Item1] - points[b.Item2]).sqrMagnitude));
                    int count = 0;
                    foreach ((int, int) edge in candidates)
                    {
                        if (Collapse(edge.Item1, edge.Item2) || Collapse(edge.Item2, edge.Item1))
                        {
                            count++;
                        }
                    }

                    if (count == 0)
                    {
                        break;
                    }
                }
                Output result = new() { hasUV3 = hasUV3, weldAcrossFaceNormals = weldAcrossFaceNormals };
                Vertex Read(int corner)
                {
                    int i = triangles[corner];
                    return new Vertex { p = points[faces[corner]], uv = uv[i], color = colors[i], uv2 = uv2[i], uv3 = uv3[i] };
                }
                for (int t = 0; t < removed.Length; t++)
                {
                    if (!removed[t])
                    {
                        result.Triangle(Read(t * 3), Read((t * 3) + 1), Read((t * 3) + 2));
                    }
                }

                return result;
            }

            public Output StitchOpenEdges()
            {
                Dictionary<Vector3Int, int> ids = new();
                List<Vector3> points = new();
                int[] representatives = new int[positions.Count];
                for (int i = 0; i < positions.Count; i++)
                {
                    Vector3Int key = Key(positions[i]);
                    if (!ids.TryGetValue(key, out int id))
                    {
                        id = points.Count;
                        ids.Add(key, id);
                        points.Add(positions[i]);
                    }
                    representatives[i] = id;
                }
                Dictionary<(int, int), int> counts = new();
                (int, int) Edge(int a, int b)
                {
                    return a < b ? (a, b) : (b, a);
                }

                for (int t = 0; t < triangles.Count; t += 3)
                {
                    for (int e = 0; e < 3; e++)
                    {
                        (int, int) key = Edge(representatives[triangles[t + e]], representatives[triangles[t + ((e + 1) % 3)]]);
                        counts[key] = counts.TryGetValue(key, out int n) ? n + 1 : 1;
                    }
                }

                HashSet<int> boundaryIds = new();
                foreach (KeyValuePair<(int, int), int> pair in counts)
                {
                    if (pair.Value == 1)
                    {
                        _ = boundaryIds.Add(pair.Key.Item1);
                        _ = boundaryIds.Add(pair.Key.Item2);
                    }
                }

                List<Vector3> candidates = new();
                foreach (int id in boundaryIds)
                {
                    candidates.Add(points[id]);
                }

                candidates.Sort((a, b) => a.x.CompareTo(b.x));
                Vertex Read(int i)
                {
                    return new() { p = positions[i], uv = uv[i], color = colors[i], uv2 = uv2[i], uv3 = uv3[i] };
                }

                Output result = new() { hasUV3 = hasUV3, weldAcrossFaceNormals = weldAcrossFaceNormals };
                for (int t = 0; t < triangles.Count; t += 3)
                {
                    List<Vertex> polygon = new();
                    for (int e = 0; e < 3; e++)
                    {
                        int ia = triangles[t + e], ib = triangles[t + ((e + 1) % 3)];
                        Vertex a = Read(ia), b = Read(ib);
                        polygon.Add(a);
                        if (counts[Edge(representatives[ia], representatives[ib])] != 1)
                        {
                            continue;
                        }

                        Vector3 edge = b.p - a.p;
                        float length2 = edge.sqrMagnitude;
                        if (length2 < 1e-12f)
                        {
                            continue;
                        }

                        float minX = Mathf.Min(a.p.x, b.p.x) - 0.0001f;
                        float maxX = Mathf.Max(a.p.x, b.p.x) + 0.0001f;
                        List<(float t, Vector3 p)> cuts = new();
                        int lo = 0, hi = candidates.Count;
                        while (lo < hi)
                        {
                            int mid = (lo + hi) / 2;
                            if (candidates[mid].x < minX)
                            {
                                lo = mid + 1;
                            }
                            else
                            {
                                hi = mid;
                            }
                        }
                        for (int i = lo; i < candidates.Count && candidates[i].x <= maxX; i++)
                        {
                            Vector3 p = candidates[i];
                            if (Key(p) == Key(a.p) || Key(p) == Key(b.p))
                            {
                                continue;
                            }

                            float u = Vector3.Dot(p - a.p, edge) / length2;
                            if (u <= 0f || u >= 1f || (a.p + (edge * u) - p).sqrMagnitude > 1e-8f)
                            {
                                continue;
                            }

                            cuts.Add((u, p));
                        }
                        cuts.Sort((x, y) => x.t.CompareTo(y.t));
                        foreach ((float t, Vector3 p) cut in cuts)
                        {
                            Vertex v = Vertex.Lerp(a, b, cut.t);
                            v.p = cut.p;
                            polygon.Add(v);
                        }
                    }
                    result.Polygon(polygon);
                }
                return result;
            }

            public void Apply(Mesh mesh, Transform transform)
            {
                Matrix4x4 inverse =
                    transform != null
                        ? transform.worldToLocalMatrix
                        : Matrix4x4.identity;

                for (int i = 0; i < positions.Count; i++)
                {
                    positions[i] =
                        inverse.MultiplyPoint3x4(
                            positions[i]);
                }

                mesh.Clear();

                mesh.indexFormat =
                    positions.Count > 65535
                        ? UnityEngine.Rendering.IndexFormat.UInt32
                        : UnityEngine.Rendering.IndexFormat.UInt16;

                mesh.SetVertices(positions);
                mesh.SetTriangles(triangles, 0);
                mesh.SetUVs(0, uv);
                mesh.SetColors(colors);
                mesh.SetUVs(2, uv2);

                if (hasUV3)
                {
                    mesh.SetUVs(3, uv3);
                }

                mesh.RecalculateBounds();
                DPT_SurfaceMathUtility.InvalidateMeshTriangleCache(mesh);
            }
        }

        private sealed class Patch
        {
            public readonly List<List<Vertex>> polygons = new();
            public List<List<Vertex>> loops;
        }

        private static Vector3Int Key(Vector3 p)
        {
            return new(
            Mathf.RoundToInt(p.x * 10000f), Mathf.RoundToInt(p.y * 10000f), Mathf.RoundToInt(p.z * 10000f));
        }

        private static List<Vertex> Clip(List<Vertex> polygon, Func<Vertex, float> distance, bool positive)
        {
            List<Vertex> result = new();
            if (polygon.Count == 0)
            {
                return result;
            }

            Vertex a = polygon[^1];
            float da = distance(a) * (positive ? 1f : -1f);
            foreach (Vertex b in polygon)
            {
                float db = distance(b) * (positive ? 1f : -1f);
                bool insideA = da >= 0f, insideB = db >= 0f;
                if (insideA != insideB)
                {
                    float t = da / (da - db);
                    result.Add(Vertex.Lerp(a, b, t));
                }
                if (insideB)
                {
                    result.Add(b);
                }

                a = b; da = db;
            }
            for (int i = result.Count - 1;
                 i >= 0 && result.Count > 1;
                 i--)
            {
                int next = (i + 1) % result.Count;

                if (Key(result[i].p) == Key(result[next].p))
                {
                    result.RemoveAt(i);
                }
            }

            return result;
        }
        private static List<List<Vertex>> BoundaryLoops(Patch patch)
        {
            if (patch == null ||
                patch.polygons == null ||
                patch.polygons.Count == 0)
            {
                return null;
            }

            Dictionary<Vector3Int, int> ids = new();
            List<Vertex> vertices = new();
            Vector3 normal = Vector3.zero;

            int Id(Vertex v)
            {
                Vector3Int key = Key(v.p);

                if (ids.TryGetValue(
                        key,
                        out int id))
                {
                    return id;
                }

                id = vertices.Count;
                ids.Add(key, id);
                vertices.Add(v);
                return id;
            }
            foreach (List<Vertex> polygon in patch.polygons)
            {
                if (polygon == null ||
                    polygon.Count < 3)
                {
                    continue;
                }

                for (int i = 0; i < polygon.Count; i++)
                {
                    _ = Id(polygon[i]);
                }

                for (int i = 1;
                     i + 1 < polygon.Count;
                     i++)
                {
                    normal +=
                        Vector3.Cross(
                            polygon[i].p - polygon[0].p,
                            polygon[i + 1].p - polygon[0].p);
                }
            }

            if (vertices.Count < 3 ||
                normal.sqrMagnitude < 1e-12f)
            {
                return null;
            }

            normal.Normalize();
            Dictionary<(int, int), int> atomicEdges = new();

            void AddAtomicEdge(int a, int b)
            {
                if (a == b)
                {
                    return;
                }

                int min = Mathf.Min(a, b);
                int max = Mathf.Max(a, b);
                int direction =
                    a == min ? 1 : -1;

                (int min, int max) key = (min, max);

                atomicEdges[key] =
                    atomicEdges.TryGetValue(
                        key,
                        out int count)
                        ? count + direction
                        : direction;
            }

            const float splitTolerance = 0.00001f;
            float splitToleranceSqr =
                splitTolerance * splitTolerance;

            List<(float t, int id)> splitPoints =
                new();

            foreach (List<Vertex> polygon in patch.polygons)
            {
                if (polygon == null ||
                    polygon.Count < 2)
                {
                    continue;
                }

                for (int e = 0;
                     e < polygon.Count;
                     e++)
                {
                    int a =
                        Id(polygon[e]);

                    int b =
                        Id(
                            polygon[
                                (e + 1) %
                                polygon.Count]);

                    if (a == b)
                    {
                        continue;
                    }

                    Vector3 pa =
                        vertices[a].p;

                    Vector3 pb =
                        vertices[b].p;

                    Vector3 edge =
                        pb - pa;

                    float edgeLengthSqr =
                        edge.sqrMagnitude;

                    if (edgeLengthSqr < 1e-12f)
                    {
                        continue;
                    }

                    splitPoints.Clear();
                    splitPoints.Add((0f, a));
                    splitPoints.Add((1f, b));

                    for (int v = 0;
                         v < vertices.Count;
                         v++)
                    {
                        if (v == a ||
                            v == b)
                        {
                            continue;
                        }

                        Vector3 rel =
                            vertices[v].p - pa;

                        float t =
                            Vector3.Dot(
                                rel,
                                edge) /
                            edgeLengthSqr;

                        if (t is <= 0.000001f or
                            >= 0.999999f)
                        {
                            continue;
                        }

                        Vector3 closest =
                            pa + (edge * t);

                        if ((vertices[v].p -
                             closest).sqrMagnitude <=
                            splitToleranceSqr)
                        {
                            splitPoints.Add(
                                (t, v));
                        }
                    }

                    splitPoints.Sort(
                        (lhs, rhs) =>
                            lhs.t.CompareTo(rhs.t));

                    int previous =
                        splitPoints[0].id;

                    for (int s = 1;
                         s < splitPoints.Count;
                         s++)
                    {
                        int current =
                            splitPoints[s].id;

                        if (current == previous)
                        {
                            continue;
                        }

                        AddAtomicEdge(
                            previous,
                            current);

                        previous = current;
                    }
                }
            }
            Dictionary<int, List<int>> outgoing =
                new();

            int boundaryEdgeCount = 0;

            foreach (KeyValuePair<(int, int), int> pair in atomicEdges)
            {
                int signedCount =
                    pair.Value;

                if (signedCount == 0)
                {
                    continue;
                }

                int from =
                    signedCount > 0
                        ? pair.Key.Item1
                        : pair.Key.Item2;

                int to =
                    signedCount > 0
                        ? pair.Key.Item2
                        : pair.Key.Item1;

                if (!outgoing.TryGetValue(
                        from,
                        out List<int> nextList))
                {
                    nextList =
                        new List<int>(1);

                    outgoing.Add(
                        from,
                        nextList);
                }

                if (!nextList.Contains(to))
                {
                    nextList.Add(to);
                    boundaryEdgeCount++;
                }
            }

            if (boundaryEdgeCount < 3)
            {
                return null;
            }
            HashSet<(int, int)> remaining =
                new();

            foreach (KeyValuePair<int, List<int>> pair in outgoing)
            {
                for (int i = 0;
                     i < pair.Value.Count;
                     i++)
                {
                    _ = remaining.Add(
                        (pair.Key,
                         pair.Value[i]));
                }
            }

            List<List<Vertex>> loops =
                new();

            int safety =
                Mathf.Max(
                    64,
                    boundaryEdgeCount * 4);

            while (remaining.Count > 0)
            {
                (int, int) firstEdge =
                    default;

                bool foundFirst = false;

                foreach ((int, int) edge in remaining)
                {
                    firstEdge = edge;
                    foundFirst = true;
                    break;
                }

                if (!foundFirst)
                {
                    break;
                }

                int start =
                    firstEdge.Item1;

                int previous =
                    start;

                int current =
                    firstEdge.Item2;

                List<Vertex> loop =
                    new()
                    {
                        vertices[start]
                    };

                _ = remaining.Remove(firstEdge);

                int guard = 0;

                while (current != start &&
                       guard++ < safety)
                {
                    loop.Add(
                        vertices[current]);

                    List<int> candidates =
                        new();

                    foreach ((int, int) edge in remaining)
                    {
                        if (edge.Item1 == current)
                        {
                            candidates.Add(
                                edge.Item2);
                        }
                    }

                    if (candidates.Count == 0)
                    {
                        return null;
                    }

                    int chosen =
                        candidates[0];

                    if (candidates.Count > 1)
                    {
                        Vector3 incoming =
                            (vertices[current].p -
                             vertices[previous].p)
                            .normalized;

                        float bestScore =
                            float.NegativeInfinity;

                        for (int c = 0;
                             c < candidates.Count;
                             c++)
                        {
                            int candidate =
                                candidates[c];

                            Vector3 outgoingDir =
                                (vertices[candidate].p -
                                 vertices[current].p)
                                .normalized;
                            float straight =
                                Vector3.Dot(
                                    incoming,
                                    outgoingDir);

                            float turn =
                                Vector3.Dot(
                                    Vector3.Cross(
                                        incoming,
                                        outgoingDir),
                                    normal);

                            float score =
                                straight +
                                (turn * 0.001f);

                            if (score > bestScore)
                            {
                                bestScore =
                                    score;

                                chosen =
                                    candidate;
                            }
                        }
                    }

                    _ = remaining.Remove(
                        (current,
                         chosen));

                    previous =
                        current;

                    current =
                        chosen;
                }

                if (current != start ||
                    loop.Count < 3)
                {
                    return null;
                }
                for (int i = loop.Count - 1;
                     i >= 0 && loop.Count > 3;
                     i--)
                {
                    int next =
                        (i + 1) %
                        loop.Count;

                    if (Key(loop[i].p) ==
                        Key(loop[next].p))
                    {
                        loop.RemoveAt(i);
                    }
                }

                if (loop.Count < 3)
                {
                    return null;
                }

                Vector3 area =
                    Vector3.zero;

                for (int i = 1;
                     i + 1 < loop.Count;
                     i++)
                {
                    area +=
                        Vector3.Cross(
                            loop[i].p -
                            loop[0].p,
                            loop[i + 1].p -
                            loop[0].p);
                }
                if (Vector3.Dot(
                        area,
                        normal) <= 1e-12f)
                {
                    return null;
                }

                loops.Add(loop);
            }

            return loops.Count > 0
                ? loops
                : null;
        }


        private static HashSet<Vector3Int> ConformSharedPatchBoundaries(
            IEnumerable<Patch> patches)
        {
            List<Patch> patchList = new();

            foreach (Patch patch in patches)
            {
                if (patch != null)
                {
                    patchList.Add(patch);
                }
            }

            HashSet<Vector3Int> protectedShared =
                new();

            if (patchList.Count < 2)
            {
                return protectedShared;
            }
            List<Dictionary<Vector3Int, Vector3>> patchBoundaryPoints =
                new(patchList.Count);

            Dictionary<Vector3Int, Vector3> globalBoundaryPoints =
                new();

            Dictionary<Vector3Int, HashSet<int>> pointOwners =
                new();

            Dictionary<Vector3Int, Vector3> CollectBoundaryPoints(
                Patch patch)
            {
                Dictionary<Vector3Int, Vector3> result =
                    new();

                if (patch.loops != null)
                {
                    foreach (List<Vertex> loop in patch.loops)
                    {
                        if (loop == null)
                        {
                            continue;
                        }

                        for (int i = 0;
                             i < loop.Count;
                             i++)
                        {
                            Vector3Int key =
                                Key(loop[i].p);

                            if (!result.ContainsKey(key))
                            {
                                result.Add(
                                    key,
                                    loop[i].p);
                            }
                        }
                    }

                    return result;
                }
                Dictionary<Vector3Int, int> ids =
                    new();

                List<Vertex> vertices =
                    new();

                int Id(Vertex v)
                {
                    Vector3Int key =
                        Key(v.p);

                    if (ids.TryGetValue(
                            key,
                            out int id))
                    {
                        return id;
                    }

                    id = vertices.Count;
                    ids.Add(key, id);
                    vertices.Add(v);
                    return id;
                }

                foreach (List<Vertex> polygon in patch.polygons)
                {
                    if (polygon == null)
                    {
                        continue;
                    }

                    for (int i = 0;
                         i < polygon.Count;
                         i++)
                    {
                        _ = Id(polygon[i]);
                    }
                }

                Dictionary<(int, int), int> edgeCounts =
                    new();

                void AddEdge(int a, int b)
                {
                    if (a == b)
                    {
                        return;
                    }

                    int min =
                        Mathf.Min(a, b);

                    int max =
                        Mathf.Max(a, b);

                    int dir =
                        a == min ? 1 : -1;

                    (int min, int max) key =
                        (min, max);

                    edgeCounts[key] =
                        edgeCounts.TryGetValue(
                            key,
                            out int count)
                            ? count + dir
                            : dir;
                }

                const float tol = 0.00001f;
                float tolSqr = tol * tol;

                List<(float t, int id)> cuts =
                    new();

                foreach (List<Vertex> polygon in patch.polygons)
                {
                    if (polygon == null ||
                        polygon.Count < 2)
                    {
                        continue;
                    }

                    for (int e = 0;
                         e < polygon.Count;
                         e++)
                    {
                        int a =
                            Id(polygon[e]);

                        int b =
                            Id(
                                polygon[
                                    (e + 1) %
                                    polygon.Count]);

                        if (a == b)
                        {
                            continue;
                        }

                        Vector3 pa =
                            vertices[a].p;

                        Vector3 pb =
                            vertices[b].p;

                        Vector3 edge =
                            pb - pa;

                        float edgeSqr =
                            edge.sqrMagnitude;

                        if (edgeSqr < 1e-12f)
                        {
                            continue;
                        }

                        cuts.Clear();
                        cuts.Add((0f, a));
                        cuts.Add((1f, b));

                        for (int v = 0;
                             v < vertices.Count;
                             v++)
                        {
                            if (v == a ||
                                v == b)
                            {
                                continue;
                            }

                            float t =
                                Vector3.Dot(
                                    vertices[v].p - pa,
                                    edge) /
                                edgeSqr;

                            if (t is <= 0.000001f or
                                >= 0.999999f)
                            {
                                continue;
                            }

                            Vector3 closest =
                                pa + (edge * t);

                            if ((vertices[v].p -
                                 closest).sqrMagnitude <=
                                tolSqr)
                            {
                                cuts.Add((t, v));
                            }
                        }

                        cuts.Sort(
                            (lhs, rhs) =>
                                lhs.t.CompareTo(rhs.t));

                        int previous =
                            cuts[0].id;

                        for (int c = 1;
                             c < cuts.Count;
                             c++)
                        {
                            int current =
                                cuts[c].id;

                            if (current == previous)
                            {
                                continue;
                            }

                            AddEdge(
                                previous,
                                current);

                            previous = current;
                        }
                    }
                }

                foreach (KeyValuePair<(int, int), int> pair in edgeCounts)
                {
                    if (pair.Value == 0)
                    {
                        continue;
                    }

                    int a =
                        pair.Key.Item1;

                    int b =
                        pair.Key.Item2;

                    Vector3Int ka =
                        Key(vertices[a].p);

                    Vector3Int kb =
                        Key(vertices[b].p);

                    if (!result.ContainsKey(ka))
                    {
                        result.Add(
                            ka,
                            vertices[a].p);
                    }

                    if (!result.ContainsKey(kb))
                    {
                        result.Add(
                            kb,
                            vertices[b].p);
                    }
                }

                return result;
            }

            for (int p = 0;
                 p < patchList.Count;
                 p++)
            {
                Dictionary<Vector3Int, Vector3> points =
                    CollectBoundaryPoints(
                        patchList[p]);

                patchBoundaryPoints.Add(points);

                foreach (KeyValuePair<Vector3Int, Vector3> pair in points)
                {
                    if (!globalBoundaryPoints.ContainsKey(
                            pair.Key))
                    {
                        globalBoundaryPoints.Add(
                            pair.Key,
                            pair.Value);
                    }

                    if (!pointOwners.TryGetValue(
                            pair.Key,
                            out HashSet<int> owners))
                    {
                        owners =
                            new HashSet<int>();

                        pointOwners.Add(
                            pair.Key,
                            owners);
                    }

                    _ = owners.Add(p);
                }
            }

            const float onEdgeTolerance = 0.00001f;
            float onEdgeToleranceSqr =
                onEdgeTolerance *
                onEdgeTolerance;

            List<(float t, Vector3Int key, Vector3 point)> inserts =
                new();

            for (int p = 0;
                 p < patchList.Count;
                 p++)
            {
                Patch patch =
                    patchList[p];

                if (patch.loops == null)
                {
                    continue;
                }

                foreach (List<Vertex> loop in patch.loops)
                {
                    if (loop == null ||
                        loop.Count < 2)
                    {
                        continue;
                    }

                    List<Vertex> conformed =
                        new();

                    for (int i = 0;
                         i < loop.Count;
                         i++)
                    {
                        Vertex a =
                            loop[i];

                        Vertex b =
                            loop[
                                (i + 1) %
                                loop.Count];

                        conformed.Add(a);

                        Vector3 edge =
                            b.p - a.p;

                        float edgeSqr =
                            edge.sqrMagnitude;

                        if (edgeSqr < 1e-12f)
                        {
                            continue;
                        }

                        inserts.Clear();

                        foreach (KeyValuePair<Vector3Int, Vector3> pointPair in globalBoundaryPoints)
                        {
                            Vector3Int key =
                                pointPair.Key;

                            if (key == Key(a.p) ||
                                key == Key(b.p))
                            {
                                continue;
                            }
                            if (!pointOwners.TryGetValue(
                                    key,
                                    out HashSet<int> owners))
                            {
                                continue;
                            }

                            bool belongsToOtherPatch = false;

                            foreach (int owner in owners)
                            {
                                if (owner != p)
                                {
                                    belongsToOtherPatch = true;
                                    break;
                                }
                            }

                            if (!belongsToOtherPatch)
                            {
                                continue;
                            }

                            Vector3 point =
                                pointPair.Value;

                            float t =
                                Vector3.Dot(
                                    point - a.p,
                                    edge) /
                                edgeSqr;

                            if (t is <= 0.000001f or
                                >= 0.999999f)
                            {
                                continue;
                            }

                            Vector3 closest =
                                a.p + (edge * t);

                            if ((point - closest).sqrMagnitude >
                                onEdgeToleranceSqr)
                            {
                                continue;
                            }

                            inserts.Add(
                                (t, key, point));
                        }

                        if (inserts.Count == 0)
                        {
                            continue;
                        }

                        inserts.Sort(
                            (lhs, rhs) =>
                                lhs.t.CompareTo(rhs.t));

                        Vector3Int lastKey =
                            Key(a.p);

                        for (int s = 0;
                             s < inserts.Count;
                             s++)
                        {
                            (float t, Vector3Int key, Vector3 point) =
                                inserts[s];

                            if (key == lastKey)
                            {
                                continue;
                            }

                            Vertex v =
                                Vertex.Lerp(
                                    a,
                                    b,
                                    t);

                            v.p =
                                point;

                            conformed.Add(v);

                            _ = protectedShared.Add(
                                key);

                            lastKey =
                                key;
                        }
                    }

                    loop.Clear();
                    loop.AddRange(conformed);
                }
            }
            foreach (KeyValuePair<Vector3Int, HashSet<int>> pair in pointOwners)
            {
                if (pair.Value.Count > 1)
                {
                    _ = protectedShared.Add(
                        pair.Key);
                }
            }

            return protectedShared;
        }


        private static bool Collinear(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a;
            Vector3 bc = c - b;

            float abSqr = ab.sqrMagnitude;
            float bcSqr = bc.sqrMagnitude;

            if (abSqr < 1e-10f ||
                bcSqr < 1e-10f)
            {
                return true;
            }

            if (Vector3.Dot(ab, bc) < 0f)
            {
                return false;
            }
            const float maxSinSquared = 0.0000069f;

            float crossSqr =
                Vector3.Cross(ab, bc).sqrMagnitude;

            return crossSqr <=
                (abSqr * bcSqr * maxSinSquared) &&
                crossSqr <= 1e-10f * (c - a).sqrMagnitude;
        }

        private static bool Triangulate(
            List<Vertex> loop,
            List<(Vertex, Vertex, Vertex)> triangles,
            Vector3? projectionNormal = null)
        {
            int firstTriangle = triangles.Count;

            List<Vertex> remaining = new(loop);
            Vector3 normal = Vector3.zero;

            for (int i = 1; i + 1 < loop.Count; i++)
            {
                normal += Vector3.Cross(
                    loop[i].p - loop[0].p,
                    loop[i + 1].p - loop[0].p);
            }

            if (projectionNormal.HasValue)
            {
                normal = projectionNormal.Value;
            }

            if (normal.sqrMagnitude < 1e-12f)
            {
                return false;
            }

            normal.Normalize();

            float Area(Vector3 a, Vector3 b, Vector3 c)
            {
                return Vector3.Dot(
                    Vector3.Cross(b - a, c - a),
                    normal);
            }

            bool PointOnDiagonal(
                Vector3 p,
                Vector3 a,
                Vector3 c)
            {
                const float areaEps = 1e-9f;
                const float distanceEps = 1e-10f;

                return Mathf.Abs(Area(c, a, p)) <= areaEps && Vector3.Dot(p - a, p - c) <= distanceEps;
            }

            while (remaining.Count > 3)
            {
                int best = -1;
                float bestQuality = -1f;

                for (int i = 0; i < remaining.Count; i++)
                {
                    int prevIndex =
                        (i + remaining.Count - 1) %
                        remaining.Count;

                    int nextIndex =
                        (i + 1) %
                        remaining.Count;

                    Vector3 a = remaining[prevIndex].p;
                    Vector3 b = remaining[i].p;
                    Vector3 c = remaining[nextIndex].p;

                    float area = Area(a, b, c);
                    if (area <= Mathf.Max(1e-10f, Vector3.Cross(b - a, c - a).magnitude * 0.00001f))
                    {
                        continue;
                    }

                    bool occupied = false;

                    for (int j = 0; j < remaining.Count; j++)
                    {
                        if (j == i ||
                            j == prevIndex ||
                            j == nextIndex)
                        {
                            continue;
                        }

                        Vector3 p = remaining[j].p;

                        float ab = Area(a, b, p);
                        float bc = Area(b, c, p);
                        float ca = Area(c, a, p);

                        bool strictlyInside =
                            ab > 1e-9f &&
                            bc > 1e-9f &&
                            ca > 1e-9f;

                        if (strictlyInside ||
                            PointOnDiagonal(p, a, c))
                        {
                            occupied = true;
                            break;
                        }
                    }

                    float quality =
                        area /
                        Mathf.Max(
                            1e-10f,
                            (a - b).sqrMagnitude +
                            (b - c).sqrMagnitude +
                            (c - a).sqrMagnitude);

                    if (!occupied && quality > bestQuality)
                    {
                        best = i;
                        bestQuality = quality;
                    }
                }

                if (best < 0)
                {
                    return false;
                }

                triangles.Add((
                    remaining[
                        (best + remaining.Count - 1) %
                        remaining.Count],
                    remaining[best],
                    remaining[
                        (best + 1) %
                        remaining.Count]));

                remaining.RemoveAt(best);
            }

            if (remaining.Count == 3)
            {
                if (Area(
                        remaining[0].p,
                        remaining[1].p,
                        remaining[2].p) <= 1e-10f)
                {
                    return false;
                }

                triangles.Add((
                    remaining[0],
                    remaining[1],
                    remaining[2]));
            }
            ImproveTriangulation(
                triangles,
                firstTriangle,
                normal);

            for (int i = firstTriangle; i < triangles.Count; i++)
            {
                (Vertex, Vertex, Vertex) face = triangles[i];
                Vector3 cross = Vector3.Cross(face.Item2.p - face.Item1.p, face.Item3.p - face.Item1.p);
                if (Vector3.Dot(cross, normal) <= cross.magnitude * 0.00001f)
                {
                    return false;
                }
            }

            return true;
        }

        private static void ImproveTriangulation(
            List<(Vertex, Vertex, Vertex)> triangles,
            int firstTriangle,
            Vector3 normal)
        {
            int triangleCount = triangles.Count - firstTriangle;
            if (triangleCount < 2)
            {
                return;
            }

            const float areaEps = 1e-9f;
            const float improvementEps = 0.000001f;
            const int maxPasses = 16;

            bool KeyLess(Vector3Int a, Vector3Int b)
            {
                return a.x < b.x ||
                    (a.x == b.x &&
                     (a.y < b.y ||
                      (a.y == b.y && a.z < b.z)));
            }

            (Vector3Int, Vector3Int) EdgeKey(Vertex a, Vertex b)
            {
                Vector3Int ka = Key(a.p);
                Vector3Int kb = Key(b.p);
                return KeyLess(ka, kb)
                    ? (ka, kb)
                    : (kb, ka);
            }

            float SignedArea(Vertex a, Vertex b, Vertex c)
            {
                return Vector3.Dot(
                    Vector3.Cross(
                        b.p - a.p,
                        c.p - a.p),
                    normal);
            }

            float Quality(Vertex a, Vertex b, Vertex c)
            {
                float area =
                    Mathf.Abs(SignedArea(a, b, c));

                float denom =
                    (a.p - b.p).sqrMagnitude +
                    (b.p - c.p).sqrMagnitude +
                    (c.p - a.p).sqrMagnitude;

                return denom > 1e-12f
                    ? area / denom
                    : 0f;
            }

            (Vertex, Vertex, Vertex) FaceForward(
                Vertex a,
                Vertex b,
                Vertex c)
            {
                if (SignedArea(a, b, c) < 0f)
                {
                    (b, c) = (c, b);
                }

                return (a, b, c);
            }

            bool TryOppositeVertex(
                (Vertex, Vertex, Vertex) tri,
                Vector3Int edgeA,
                Vector3Int edgeB,
                out Vertex opposite)
            {
                Vertex[] v =
                {
                    tri.Item1,
                    tri.Item2,
                    tri.Item3
                };

                for (int i = 0; i < 3; i++)
                {
                    Vector3Int key = Key(v[i].p);
                    if (key != edgeA && key != edgeB)
                    {
                        opposite = v[i];
                        return true;
                    }
                }

                opposite = default;
                return false;
            }

            for (int pass = 0; pass < maxPasses; pass++)
            {
                Dictionary<
                    (Vector3Int, Vector3Int),
                    List<int>> edgeOwners = new();

                Dictionary<
                    (Vector3Int, Vector3Int),
                    (Vertex a, Vertex b)> edgeVertices = new();

                void RegisterEdge(
                    Vertex a,
                    Vertex b,
                    int triIndex)
                {
                    (Vector3Int, Vector3Int) key = EdgeKey(a, b);

                    if (!edgeOwners.TryGetValue(
                            key,
                            out List<int> owners))
                    {
                        owners = new List<int>(2);
                        edgeOwners[key] = owners;
                        edgeVertices[key] = (a, b);
                    }

                    owners.Add(triIndex);
                }

                for (int i = firstTriangle;
                     i < triangles.Count;
                     i++)
                {
                    (Vertex, Vertex, Vertex) tri = triangles[i];

                    RegisterEdge(
                        tri.Item1,
                        tri.Item2,
                        i);

                    RegisterEdge(
                        tri.Item2,
                        tri.Item3,
                        i);

                    RegisterEdge(
                        tri.Item3,
                        tri.Item1,
                        i);
                }

                bool[] claimed =
                    new bool[triangles.Count];

                int flips = 0;

                foreach (KeyValuePair<(Vector3Int, Vector3Int), List<int>> pair in edgeOwners)
                {
                    List<int> owners = pair.Value;
                    if (owners.Count != 2)
                    {
                        continue;
                    }

                    int t0 = owners[0];
                    int t1 = owners[1];

                    if (claimed[t0] || claimed[t1])
                    {
                        continue;
                    }

                    (Vertex a, Vertex b) =
                        edgeVertices[pair.Key];

                    Vector3Int keyA = Key(a.p);
                    Vector3Int keyB = Key(b.p);

                    if (!TryOppositeVertex(
                            triangles[t0],
                            keyA,
                            keyB,
                            out Vertex c) ||
                        !TryOppositeVertex(
                            triangles[t1],
                            keyA,
                            keyB,
                            out Vertex d))
                    {
                        continue;
                    }

                    Vector3Int keyC = Key(c.p);
                    Vector3Int keyD = Key(d.p);

                    if (keyC == keyD)
                    {
                        continue;
                    }

                    (Vector3Int, Vector3Int) replacementKey = EdgeKey(c, d);
                    if (edgeOwners.ContainsKey(replacementKey))
                    {
                        continue;
                    }

                    float sideC = SignedArea(a, b, c);
                    float sideD = SignedArea(a, b, d);
                    if ((sideC * sideD) >= -areaEps)
                    {
                        continue;
                    }

                    float sideA = SignedArea(c, d, a);
                    float sideB = SignedArea(c, d, b);
                    if ((sideA * sideB) >= -areaEps)
                    {
                        continue;
                    }

                    float oldQuality =
                        Mathf.Min(
                            Quality(a, b, c),
                            Quality(a, b, d));

                    float newQuality =
                        Mathf.Min(
                            Quality(c, d, a),
                            Quality(c, d, b));

                    if (newQuality <=
                        oldQuality + improvementEps)
                    {
                        continue;
                    }

                    triangles[t0] =
                        FaceForward(c, d, a);

                    triangles[t1] =
                        FaceForward(d, c, b);

                    claimed[t0] = true;
                    claimed[t1] = true;
                    flips++;
                }

                if (flips == 0)
                {
                    break;
                }
            }
        }
        private static void RefineStairPatchTriangles(
            List<(Vertex, Vertex, Vertex)> triangles,
            Vector3 projectionNormal)
        {
            if (triangles == null || triangles.Count < 2)
            {
                return;
            }

            if (projectionNormal.sqrMagnitude < 1e-12f)
            {
                projectionNormal = Vector3.up;
            }
            else
            {
                projectionNormal.Normalize();
            }

            bool KeyLess(Vector3Int a, Vector3Int b)
            {
                return a.x < b.x ||
                    (a.x == b.x &&
                     (a.y < b.y ||
                      (a.y == b.y && a.z < b.z)));
            }

            (Vector3Int, Vector3Int) EdgeKey(Vertex a, Vertex b)
            {
                Vector3Int ka = Key(a.p);
                Vector3Int kb = Key(b.p);
                return KeyLess(ka, kb) ? (ka, kb) : (kb, ka);
            }

            (Vertex, Vertex, Vertex) FaceForward(Vertex a, Vertex b, Vertex c)
            {
                Vector3 n = Vector3.Cross(b.p - a.p, c.p - a.p);
                if (Vector3.Dot(n, projectionNormal) < 0f)
                {
                    (b, c) = (c, b);
                }
                return (a, b, c);
            }

            void BuildEdges(
                out Dictionary<(Vector3Int, Vector3Int), List<int>> owners,
                out Dictionary<(Vector3Int, Vector3Int), (Vertex a, Vertex b)> ends)
            {
                Dictionary<(Vector3Int, Vector3Int), List<int>> localOwners = new();
                Dictionary<(Vector3Int, Vector3Int), (Vertex a, Vertex b)> localEnds = new();

                void Add(Vertex a, Vertex b, int triIndex)
                {
                    (Vector3Int, Vector3Int) key = EdgeKey(a, b);
                    if (!localOwners.TryGetValue(key, out List<int> list))
                    {
                        list = new List<int>(2);
                        localOwners.Add(key, list);
                        localEnds.Add(key, (a, b));
                    }
                    list.Add(triIndex);
                }

                for (int i = 0; i < triangles.Count; i++)
                {
                    (Vertex, Vertex, Vertex) tri = triangles[i];
                    Add(tri.Item1, tri.Item2, i);
                    Add(tri.Item2, tri.Item3, i);
                    Add(tri.Item3, tri.Item1, i);
                }

                owners = localOwners;
                ends = localEnds;
            }

            BuildEdges(out Dictionary<(Vector3Int, Vector3Int), List<int>> initialOwners, out Dictionary<(Vector3Int, Vector3Int), (Vertex a, Vertex b)> initialEnds);
            List<float> boundaryLengths = new();
            foreach (KeyValuePair<(Vector3Int, Vector3Int), List<int>> pair in initialOwners)
            {
                if (pair.Value.Count != 1)
                {
                    continue;
                }

                (Vertex a, Vertex b) = initialEnds[pair.Key];
                float len = Vector3.Distance(a.p, b.p);
                if (len > 0.0001f)
                {
                    boundaryLengths.Add(len);
                }
            }

            if (boundaryLengths.Count == 0)
            {
                return;
            }

            boundaryLengths.Sort();
            float medianBoundary = boundaryLengths[boundaryLengths.Count / 2];
            float allowedInternalLength = Mathf.Max(0.02f, medianBoundary * 1.85f);
            int maxSplits = Mathf.Min(4096, Mathf.Max(64, triangles.Count * 8));
            const int maxPasses = 24;
            int totalSplits = 0;

            for (int pass = 0;
                 pass < maxPasses && totalSplits < maxSplits;
                 pass++)
            {
                BuildEdges(out Dictionary<(Vector3Int, Vector3Int), List<int>> owners, out Dictionary<(Vector3Int, Vector3Int), (Vertex a, Vertex b)> ends);
                List<((Vector3Int, Vector3Int) key, float ratio)> candidates = new();

                foreach (KeyValuePair<(Vector3Int, Vector3Int), List<int>> pair in owners)
                {
                    if (pair.Value.Count != 2)
                    {
                        continue;
                    }

                    (Vertex a, Vertex b) = ends[pair.Key];
                    float len = Vector3.Distance(a.p, b.p);
                    if (len > allowedInternalLength)
                    {
                        candidates.Add((pair.Key, len / allowedInternalLength));
                    }
                }

                if (candidates.Count == 0)
                {
                    break;
                }

                candidates.Sort((lhs, rhs) => rhs.ratio.CompareTo(lhs.ratio));
                bool[] claimed = new bool[triangles.Count];
                Dictionary<int, (Vertex a, Vertex b, Vertex midpoint)> splitByTriangle = new();
                int selected = 0;

                for (int c = 0;
                     c < candidates.Count && totalSplits < maxSplits;
                     c++)
                {
                    (Vector3Int, Vector3Int) key = candidates[c].key;
                    List<int> pairOwners = owners[key];
                    int t0 = pairOwners[0];
                    int t1 = pairOwners[1];
                    if (claimed[t0] || claimed[t1])
                    {
                        continue;
                    }

                    (Vertex a, Vertex b) = ends[key];
                    Vertex midpoint = Vertex.Lerp(a, b, 0.5f);
                    midpoint.p = (a.p + b.p) * 0.5f;

                    splitByTriangle[t0] = (a, b, midpoint);
                    splitByTriangle[t1] = (a, b, midpoint);
                    claimed[t0] = true;
                    claimed[t1] = true;
                    selected++;
                    totalSplits++;
                }

                if (selected == 0)
                {
                    break;
                }

                bool TryThird(
                    (Vertex, Vertex, Vertex) tri,
                    Vertex edgeA,
                    Vertex edgeB,
                    out Vertex third)
                {
                    Vector3Int ka = Key(edgeA.p);
                    Vector3Int kb = Key(edgeB.p);
                    Vertex[] corners = { tri.Item1, tri.Item2, tri.Item3 };
                    bool hasA = false;
                    bool hasB = false;
                    third = default;

                    for (int i = 0; i < 3; i++)
                    {
                        Vector3Int k = Key(corners[i].p);
                        if (k == ka)
                        {
                            hasA = true;
                        }
                        else if (k == kb)
                        {
                            hasB = true;
                        }
                        else
                        {
                            third = corners[i];
                        }
                    }

                    return hasA && hasB;
                }

                List<(Vertex, Vertex, Vertex)> next =
                    new(triangles.Count + (selected * 2));

                for (int i = 0; i < triangles.Count; i++)
                {
                    (Vertex, Vertex, Vertex) tri = triangles[i];
                    if (!splitByTriangle.TryGetValue(i, out (Vertex a, Vertex b, Vertex midpoint) split) ||
                        !TryThird(tri, split.a, split.b, out Vertex third))
                    {
                        next.Add(tri);
                        continue;
                    }

                    next.Add(FaceForward(split.a, split.midpoint, third));
                    next.Add(FaceForward(split.midpoint, split.b, third));
                }

                triangles.Clear();
                triangles.AddRange(next);
            }

            ImproveTriangulation(triangles, 0, projectionNormal);
        }

        public static bool BuildStairs(List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            List<SplineNode> nodes, bool closed, float width, float falloff, float strength,
            float stepHeight, float bevel, float heightOffset, float reach, BrushFalloffMode falloffMode,
            out string failure, bool splitShoulders = false, float shoulderWidthFraction = 0.35f,
            float stepDepth = 0f)
        {
            failure = null;
            bool useIndependentDepth = stepDepth > 0.0001f;

            Profile profile = new()
            {
                nodes = nodes,
                closed = closed,
                width = width,
                falloff = falloff,
                strength = strength,
                height = Mathf.Max(0.05f, stepHeight),
                depth = useIndependentDepth ? Mathf.Max(0.05f, stepDepth) : 0f,
                bevel = Mathf.Clamp(bevel, 0.01f, 0.5f),
                shoulderFraction = splitShoulders ? Mathf.Clamp(shoulderWidthFraction, 0f, 0.95f) : 0f,
                offset = heightOffset,
                reach = reach,
                falloffMode = falloffMode,
                useIndependentDepth = useIndependentDepth,
                direction = 1f,
                lut = useIndependentDepth
                    ? DPT_SurfaceSplineUtility.BuildStepRunLUT(nodes, closed, 64)
                    : DPT_SurfaceSplineUtility.BuildArcLengthLUT(nodes, closed, 64)
            };
            profile.planet = DPT_SurfaceSplineUtility.TryGetPlanetoidSphere(nodes, out profile.center, out _);
            Vector3 start = DPT_SurfaceSplineUtility.EvaluatePath(0f, nodes, closed);
            profile.startElevation = profile.planet ? (start - profile.center).magnitude : start.y;

            if (useIndependentDepth && !closed)
            {
                Vector3 end = DPT_SurfaceSplineUtility.EvaluatePath(1f, nodes, false);
                float endElevation = profile.planet ? (end - profile.center).magnitude : end.y;
                float rise = endElevation - profile.startElevation;

                if (Mathf.Abs(rise) > 0.0001f)
                {
                    profile.direction = Mathf.Sign(rise);
                }
            }
            List<(DPT_GroundBrushUtility.TerrainTileContext tile, Output output)> pending = new();
            Dictionary<Vector3Int, Sample> samples = new();
            foreach (DPT_GroundBrushUtility.TerrainTileContext tile in tiles)
            {
                Mesh mesh = tile.mesh;
                if (mesh == null)
                {
                    continue;
                }

                List<Vector3> positions = new(mesh.vertexCount);
                mesh.GetVertices(positions);

                List<Vector2> uv = new(mesh.vertexCount);
                mesh.GetUVs(0, uv);

                List<Color32> colors = new(mesh.vertexCount);
                mesh.GetColors(colors);

                List<Vector4> uv2 = new(), uv3 = new();
                mesh.GetUVs(2, uv2);
                mesh.GetUVs(3, uv3);

                List<int> tris = new(mesh.triangles.Length);
                mesh.GetTriangles(tris, 0);

                while (colors.Count < positions.Count)
                {
                    colors.Add(new Color32(0, 0, 0, 255));
                }

                while (uv2.Count < positions.Count)
                {
                    uv2.Add(new Vector4(1, -99, 0, 0));
                }

                Matrix4x4 matrix = tile.transform != null ? tile.transform.localToWorldMatrix : Matrix4x4.identity;
                Output output = new() { hasUV3 = uv3.Count == positions.Count, weldAcrossFaceNormals = true };
                HashSet<Vector3Int> protectedVertices = new();
                Dictionary<(int step, int section), Patch> patches = new();
                bool affected = false;
                Vertex Read(int index)
                {
                    Vector3 p = matrix.MultiplyPoint3x4(positions[index]);
                    Vector3Int key = Key(p);
                    if (!samples.TryGetValue(key, out Sample sample)) { sample = profile.At(p); samples.Add(key, sample); }
                    return new Vertex
                    {
                        p = p,
                        sample = sample,
                        uv = index < uv.Count ? uv[index] : Vector2.zero,
                        color = colors[index],
                        uv2 = uv2[index],
                        uv3 = index < uv3.Count ? uv3[index] : Vector4.zero
                    };
                }
                void EmitOutside(List<Vertex> polygon)
                {
                    List<Vertex> stitched = new();
                    for (int i = 0; i < polygon.Count; i++)
                    {
                        Vertex a = polygon[i], b = polygon[(i + 1) % polygon.Count];
                        stitched.Add(a);
                        bool onBoundary = false;
                        for (int plane = 0; plane < 4; plane++)
                        {
                            if (Mathf.Abs(a.sample.margins[plane]) < Epsilon && Mathf.Abs(b.sample.margins[plane]) < Epsilon)
                            {
                                onBoundary = true;
                            }
                        }

                        if (!onBoundary || Mathf.Abs(b.sample.units - a.sample.units) < Epsilon)
                        {
                            continue;
                        }

                        float lo = Mathf.Min(a.sample.units, b.sample.units), hi = Mathf.Max(a.sample.units, b.sample.units);
                        List<float> cuts = new();
                        for (int step = Mathf.FloorToInt(lo); step <= Mathf.CeilToInt(hi); step++)
                        {
                            float integerBoundary = step;
                            if (integerBoundary > lo + Epsilon && integerBoundary < hi - Epsilon)
                            {
                                cuts.Add((integerBoundary - a.sample.units) / (b.sample.units - a.sample.units));
                            }

                            float bevelStart = step + 1f - profile.bevel;
                            for (int segment = 0; segment < StairBevelSegments; segment++)
                            {
                                float boundary = bevelStart +
                                    (profile.bevel * segment / StairBevelSegments);

                                if (boundary > lo + Epsilon && boundary < hi - Epsilon)
                                {
                                    cuts.Add((boundary - a.sample.units) / (b.sample.units - a.sample.units));
                                }
                            }
                        }
                        cuts.Sort();
                        foreach (float cut in cuts)
                        {
                            stitched.Add(Vertex.Lerp(a, b, cut));
                        }
                    }
                    polygon = stitched;
                    for (int i = 0; i < polygon.Count; i++)
                    {
                        Vertex v = polygon[i]; v.p = profile.Deform(v); polygon[i] = v;
                        _ = protectedVertices.Add(Key(v.p));
                    }
                    if (polygon.Count < 3)
                    {
                        return;
                    }

                    List<(Vertex, Vertex, Vertex)> triangles = new();
                    Vector3 projection = profile.planet ? (polygon[0].p - profile.center).normalized : Vector3.up;
                    if (Triangulate(polygon, triangles, projection))
                    {
                        foreach ((Vertex, Vertex, Vertex) triangle in triangles)
                        {
                            output.Triangle(
                                triangle.Item1,
                                triangle.Item2,
                                triangle.Item3);
                        }
                    }
                    else
                    {
                        output.Polygon(polygon, projection);
                    }
                }
                Dictionary<Vector3Int, int> spatialIds = new();
                int[] representatives = new int[positions.Count];
                for (int i = 0; i < positions.Count; i++)
                {
                    Vector3Int key = Key(matrix.MultiplyPoint3x4(positions[i]));
                    if (!spatialIds.TryGetValue(key, out int id)) { id = i; spatialIds.Add(key, id); }
                    representatives[i] = id;
                }
                Dictionary<(int, int), int> edgeCounts = new();
                for (int t = 0; t < tris.Count; t += 3)
                {
                    for (int e = 0; e < 3; e++)
                    {
                        int a = representatives[tris[t + e]], b = representatives[tris[t + ((e + 1) % 3)]];
                        (int, int) edge = a < b ? (a, b) : (b, a);
                        edgeCounts[edge] = edgeCounts.TryGetValue(edge, out int count) ? count + 1 : 1;
                    }
                }

                foreach (KeyValuePair<(int, int), int> edge in edgeCounts)
                {
                    if (edge.Value == 1)
                    {
                        _ = protectedVertices.Add(Key(profile.Deform(Read(edge.Key.Item1))));
                        _ = protectedVertices.Add(Key(profile.Deform(Read(edge.Key.Item2))));
                    }
                }

                for (int t = 0; t < tris.Count; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(a, b, c, colors, uv2, null);
                    List<Vertex> core = new() { Read(a), Read(b), Read(c) };
                    Vector3 normal = Vector3.Cross(core[1].p - core[0].p, core[2].p - core[0].p).normalized;
                    if (!core[0].sample.valid || !core[1].sample.valid || !core[2].sample.valid ||
                        Vector3.Dot(normal, core[0].sample.axis) < -0.1f)
                    { output.Polygon(core); foreach (Vertex v in core) { _ = protectedVertices.Add(Key(v.p)); } continue; }
                    bool outsideCore = false;
                    for (int plane = 0; plane < 4; plane++)
                    {
                        int p = plane;
                        if (core.TrueForAll(v => v.sample.margins[p] < -profile.falloff))
                        {
                            outsideCore = true;
                            break;
                        }
                    }
                    if (outsideCore)
                    {
                        for (int i = 0; i < core.Count; i++)
                        {
                            Vertex v = core[i];
                            Vector3 deformed = profile.Deform(v);
                            affected |= (deformed - v.p).sqrMagnitude > 0f;
                            v.p = deformed;
                            core[i] = v;
                            _ = protectedVertices.Add(Key(v.p));
                        }
                        output.Polygon(core);
                        continue;
                    }
                    if (profile.Influence(core[0].sample) > 0f || profile.Influence(core[1].sample) > 0f || profile.Influence(core[2].sample) > 0f)
                    {
                        affected = true;
                    }

                    for (int plane = 0; plane < 4 && core.Count >= 3; plane++)
                    {
                        int p = plane;
                        float distance(Vertex v)
                        {
                            return v.sample.margins[p];
                        }

                        bool anyOutside = core.Exists(v => distance(v) < 0f);
                        if (!anyOutside)
                        {
                            continue;
                        }

                        EmitOutside(Clip(core, distance, false));
                        core = Clip(core, distance, true);
                    }
                    if (core.Count < 3)
                    {
                        continue;
                    }

                    affected = true;
                    float lo = float.MaxValue, hi = float.MinValue;
                    foreach (Vertex v in core) { lo = Mathf.Min(lo, v.sample.units); hi = Mathf.Max(hi, v.sample.units); }
                    int first = Mathf.FloorToInt(lo), last = Mathf.FloorToInt(hi);
                    if (last - first > 4096) { failure = "The stair height range is too large for this step height."; return false; }
                    for (int step = first; step <= last; step++)
                    {
                        float bevelStart = step + 1f - profile.bevel;
                        for (int section = 0; section <= StairBevelSegments; section++)
                        {
                            float low;
                            float high;

                            if (section == 0)
                            {
                                low = step;
                                high = bevelStart;
                            }
                            else
                            {
                                float segmentStart = (section - 1f) / StairBevelSegments;
                                float segmentEnd = section / (float)StairBevelSegments;
                                low = bevelStart + (profile.bevel * segmentStart);
                                high = section == StairBevelSegments
                                    ? step + 1f
                                    : bevelStart + (profile.bevel * segmentEnd);
                            }

                            List<Vertex> band = Clip(Clip(core, v => v.sample.units - low, true), v => high - v.sample.units, true);
                            if (band.Count < 3)
                            {
                                continue;
                            }

                            bool directMode =
                                band.Count > 0 &&
                                band[0].uv2.y > -90f;

                            if (directMode)
                            {
                                for (int i = 0; i < band.Count; i++)
                                {
                                    Vertex v = band[i];
                                    v.p = profile.Deform(v);
                                    band[i] = v;
                                }
                                output.Polygon(band);

                                foreach (Vertex v in band)
                                {
                                    _ = protectedVertices.Add(Key(v.p));
                                }

                                continue;
                            }
                            for (int i = 0; i < band.Count; i++)
                            {
                                Vertex v = band[i];
                                v.p = profile.Deform(v);
                                band[i] = v;
                            }

                            (int step, int section) key = (step, section);

                            if (!patches.TryGetValue(
                                    key,
                                    out Patch patch))
                            {
                                patch = new Patch();
                                patches.Add(key, patch);
                            }

                            patch.polygons.Add(band);
                        }
                    }
                }
                if (!affected)
                {
                    continue;
                }

                foreach (Patch patch in patches.Values)
                {
                    patch.loops =
                        BoundaryLoops(patch);
                }
                foreach (Patch patch in patches.Values)
                {
                    if (patch.loops == null)
                    {
                        foreach (List<Vertex> polygon in patch.polygons)
                        {
                            foreach (Vertex v in polygon)
                            {
                                _ = protectedVertices.Add(Key(v.p));
                            }
                        }

                        continue;
                    }
                    foreach (List<Vertex> loop in patch.loops)
                    {
                        for (int i = 0; i < loop.Count; i++)
                        {
                            if (!Collinear(loop[(i + loop.Count - 1) % loop.Count].p,
                                loop[i].p, loop[(i + 1) % loop.Count].p))
                            {
                                _ = protectedVertices.Add(Key(loop[i].p));
                            }
                        }
                    }
                }
                foreach (Patch patch in patches.Values)
                {
                    if (patch.loops == null)
                    {
                        continue;
                    }

                    foreach (List<Vertex> loop in patch.loops)
                    {
                        for (int i = loop.Count - 1; i >= 0 && loop.Count > 3; i--)
                        {
                            if (!protectedVertices.Contains(Key(loop[i].p)) &&
                                Collinear(loop[(i + loop.Count - 1) % loop.Count].p,
                                    loop[i].p, loop[(i + 1) % loop.Count].p))
                            {
                                loop.RemoveAt(i);
                            }
                        }
                    }
                }

                HashSet<Vector3Int> sharedPatchBoundaryVertices =
                    ConformSharedPatchBoundaries(
                        patches.Values);

                foreach (Vector3Int key in
                         sharedPatchBoundaryVertices)
                {
                    _ = protectedVertices.Add(key);
                }

                foreach (Patch patch in patches.Values)
                {
                    if (patch.loops == null)
                    {
                        foreach (List<Vertex> polygon in patch.polygons)
                        {
                            foreach (Vertex v in polygon)
                            {
                                _ = protectedVertices.Add(
                                    Key(v.p));
                            }
                        }

                        continue;
                    }

                    foreach (List<Vertex> loop in patch.loops)
                    {
                        for (int i = 0;
                             i < loop.Count;
                             i++)
                        {
                            Vector3Int key =
                                Key(loop[i].p);

                            if (sharedPatchBoundaryVertices.Contains(
                                    key) ||
                                !Collinear(
                                    loop[
                                        (i + loop.Count - 1) %
                                        loop.Count].p,
                                    loop[i].p,
                                    loop[
                                        (i + 1) %
                                        loop.Count].p))
                            {
                                _ = protectedVertices.Add(key);
                            }
                        }
                    }
                }
                float ShoulderSignedLateral(Vertex v)
                {
                    return (v.sample.margins.x -
                            v.sample.margins.y) * 0.5f;
                }

                float ShoulderInnerHalfWidth(Vertex v)
                {
                    float localHalf =
                        (v.sample.margins.x +
                         v.sample.margins.y) * 0.5f;

                    return Mathf.Max(
                        0f,
                        localHalf *
                        (1f -
                         Mathf.Clamp(
                             shoulderWidthFraction,
                             0f,
                             0.95f)));
                }

                void EmitFinishedStairPolygon(
                    List<Vertex> polygon)
                {
                    if (polygon == null ||
                        polygon.Count < 3)
                    {
                        return;
                    }

                    if (!splitShoulders ||
                        shoulderWidthFraction <= 0.001f)
                    {
                        output.Polygon(polygon, profile.planet ? (polygon[0].p - profile.center).normalized : Vector3.up);
                        return;
                    }
                    List<Vertex> left =
                        Clip(
                            polygon,
                            v =>
                                -ShoulderSignedLateral(v) -
                                ShoulderInnerHalfWidth(v),
                            true);

                    List<Vertex> center =
                        Clip(
                            Clip(
                                polygon,
                                v =>
                                    ShoulderSignedLateral(v) +
                                    ShoulderInnerHalfWidth(v),
                                true),
                            v =>
                                ShoulderInnerHalfWidth(v) -
                                ShoulderSignedLateral(v),
                            true);

                    List<Vertex> right =
                        Clip(
                            polygon,
                            v =>
                                ShoulderSignedLateral(v) -
                                ShoulderInnerHalfWidth(v),
                            true);

                    if (left.Count >= 3)
                    {
                        output.Polygon(left, profile.planet ? (left[0].p - profile.center).normalized : Vector3.up);
                    }

                    if (center.Count >= 3)
                    {
                        output.Polygon(center, profile.planet ? (center[0].p - profile.center).normalized : Vector3.up);
                    }

                    if (right.Count >= 3)
                    {
                        output.Polygon(right, profile.planet ? (right[0].p - profile.center).normalized : Vector3.up);
                    }
                }

                void EmitFinishedStairTriangle(
                    Vertex a,
                    Vertex b,
                    Vertex c)
                {
                    List<Vertex> triangle =
                        new()
                        {
                            a,
                            b,
                            c
                        };

                    EmitFinishedStairPolygon(
                        triangle);
                }

                bool Convex(List<Vertex> loop)
                {
                    Vector3 area = Vector3.zero;
                    for (int i = 1; i + 1 < loop.Count; i++)
                    {
                        area += Vector3.Cross(loop[i].p - loop[0].p, loop[i + 1].p - loop[0].p);
                    }

                    if (area.sqrMagnitude < 1e-12f)
                    {
                        return false;
                    }

                    Vector3 normal = area.normalized;
                    for (int i = 0; i < loop.Count; i++)
                    {
                        if (Vector3.Dot(Vector3.Cross(
                            loop[(i + 1) % loop.Count].p - loop[i].p,
                            loop[(i + 2) % loop.Count].p - loop[(i + 1) % loop.Count].p), normal) < -1e-9f)
                        {
                            return false;
                        }
                    }

                    return true;
                }

                foreach (Patch patch in patches.Values)
                {
                    if (splitShoulders && patch.loops != null && patch.loops.TrueForAll(Convex))
                    {
                        foreach (List<Vertex> loop in patch.loops)
                        {
                            EmitFinishedStairPolygon(loop);
                        }

                        continue;
                    }
                    List<(Vertex, Vertex, Vertex)> triangles = new();
                    bool success = patch.loops != null;
                    if (success)
                    {
                        foreach (List<Vertex> loop in patch.loops)
                        {
                            for (int i = loop.Count - 1; i >= 0 && loop.Count > 3; i--)
                            {
                                if (!protectedVertices.Contains(Key(loop[i].p)) &&
                                    Collinear(loop[(i + loop.Count - 1) % loop.Count].p, loop[i].p, loop[(i + 1) % loop.Count].p))
                                {
                                    loop.RemoveAt(i);
                                }
                            }

                            Vector3 projection = profile.planet
                                ? (loop[0].p - profile.center).normalized
                                : Vector3.up;

                            List<(Vertex, Vertex, Vertex)> loopTriangles = new();
                            if (!Triangulate(loop, loopTriangles, projection))
                            {
                                success = false;
                                break;
                            }

                            RefineStairPatchTriangles(loopTriangles, projection);
                            triangles.AddRange(loopTriangles);
                        }
                    }
                    if (success)
                    {
                        foreach ((Vertex, Vertex, Vertex) triangle in triangles)
                        {
                            EmitFinishedStairTriangle(
                                triangle.Item1,
                                triangle.Item2,
                                triangle.Item3);
                        }
                    }
                    else
                    {
                        foreach (List<Vertex> polygon in patch.polygons)
                        {
                            EmitFinishedStairPolygon(
                                polygon);
                        }
                    }
                }
                void Trace(Output value, string stage)
                {
                    if (DiagnosticSink == null)
                    {
                        return;
                    }

                    int slivers = 0;
                    for (int i = 0; i < value.triangles.Count; i += 3)
                    {
                        Vector3 a = value.positions[value.triangles[i]], b = value.positions[value.triangles[i + 1]], c = value.positions[value.triangles[i + 2]];
                        Vector3 cross = Vector3.Cross(b - a, c - a);
                        if (cross.y <= cross.magnitude * 0.00001f)
                        {
                            slivers++;
                        }
                    }
                    DiagnosticSink(stage + " slivers=" + slivers);
                }
                Trace(output, "raw");
                output = output.StitchOpenEdges(); Trace(output, "stitched");
                Trace(output, "unsimplified");
                pending.Add((tile, output));
            }
            foreach ((DPT_GroundBrushUtility.TerrainTileContext tile, Output output) in pending)
            {
                output.Apply(tile.mesh, tile.transform);
                if (tile.gameObject != null)
                {
                    DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(tile.gameObject, tile.mesh);
                }

                DPT_GroundBrushUtility.ClearMeshTopologyCache(tile.mesh);
            }
            return true;
        }


        public static void SmoothTransition(List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            List<SplineNode> nodes, bool closed, float width, float falloff, float reach, float amount,
            bool includeCore = false)
        {
            if (amount <= 0f || (falloff <= Epsilon && !includeCore))
            {
                return;
            }

            Profile profile = new()
            {
                nodes = nodes,
                closed = closed,
                width = width,
                falloff = falloff,
                reach = reach,
                height = 1f,
                lut = DPT_SurfaceSplineUtility.BuildArcLengthLUT(nodes, closed, 64),
                falloffMode = BrushFalloffMode.Smooth
            };
            profile.planet = DPT_SurfaceSplineUtility.TryGetPlanetoidSphere(nodes, out profile.center, out _);
            Dictionary<Vector3Int, int> groups = new();
            List<Vector3> positions = new(), axes = new(), normals = new();
            List<float> weights = new();
            List<HashSet<int>> neighbors = new();
            List<(DPT_GroundBrushUtility.TerrainTileContext tile, List<Vector3> vertices, Dictionary<int, int> ids)> meshes = new();
            Bounds corridorBounds = new(profile.lut[0].pos, Vector3.zero);
            float maximumWidth = 1f;
            foreach (SplineNode node in nodes)
            {
                maximumWidth = Mathf.Max(maximumWidth, node.widthMultiplier);
            }

            foreach ((float _, float _, Vector3 pos) in profile.lut)
            {
                corridorBounds.Encapsulate(pos);
            }

            corridorBounds.Expand((((width * maximumWidth * 0.5f) + falloff + reach) * 4f) + 0.0021f);
            foreach (DPT_GroundBrushUtility.TerrainTileContext tile in tiles)
            {
                if (tile.mesh == null)
                {
                    continue;
                }

                DPT_BrushMeshCache.Data geometry = DPT_BrushMeshCache.Get(tile.mesh);
                List<Vector3> vertices = geometry != null ? geometry.vertices : new(tile.mesh.vertexCount);
                if (geometry == null)
                {
                    tile.mesh.GetVertices(vertices);
                }

                List<int> primary = geometry != null ? DPT_MeshQueryCache.VerticesInWorldBounds(geometry, tile.transform, corridorBounds) : null;
                List<int> faceCandidates = primary != null ? geometry.IncidentTriangles(primary) : null;
                List<int> candidates = primary;
                if (primary != null)
                {
                    HashSet<int> needed = new(primary);
                    foreach (int t in faceCandidates)
                    {
                        for (int c = 0; c < 3; c++)
                        {
                            _ = needed.Add(geometry.triangles[t + c]);
                        }
                    }

                    candidates = new List<int>(needed); candidates.Sort();
                }
                Dictionary<int, int> ids = new();
                Matrix4x4 matrix = tile.transform != null ? tile.transform.localToWorldMatrix : Matrix4x4.identity;
                for (int candidate = 0; candidate < (candidates != null ? candidates.Count : vertices.Count); candidate++)
                {
                    int i = candidates != null ? candidates[candidate] : candidate;
                    Vector3 p = matrix.MultiplyPoint3x4(vertices[i]);
                    Vector3Int key = Key(p);
                    if (!groups.TryGetValue(key, out int id))
                    {
                        id = positions.Count; groups.Add(key, id); positions.Add(p); neighbors.Add(new HashSet<int>());
                        Sample sample = profile.At(p);
                        float outside = Mathf.Max(Mathf.Max(-sample.margins.x, -sample.margins.y), Mathf.Max(-sample.margins.z, -sample.margins.w));
                        float u = falloff > Epsilon ? Mathf.Clamp01(outside / falloff) : 0f;
                        float weight = sample.valid && outside > 0f && outside < falloff ? Mathf.Pow(Mathf.Sin(u * Mathf.PI), 2f) : 0f;
                        if (includeCore && sample.valid)
                        {
                            weight = profile.Influence(sample);
                        }

                        weights.Add(weight * Mathf.Clamp01(amount)); axes.Add(sample.axis); normals.Add(Vector3.zero);
                    }
                    ids[i] = id;
                }
                List<int> triangles = geometry != null ? geometry.triangles : new();
                if (geometry == null)
                {
                    tile.mesh.GetTriangles(triangles, 0);
                }

                for (int candidate = 0; candidate < (faceCandidates != null ? faceCandidates.Count : triangles.Count / 3); candidate++)
                {
                    int t = faceCandidates != null ? faceCandidates[candidate] : candidate * 3;
                    int a = ids[triangles[t]], b = ids[triangles[t + 1]], c = ids[triangles[t + 2]];
                    Vector3 normal = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]);
                    normals[a] += normal; normals[b] += normal; normals[c] += normal;
                    _ = neighbors[a].Add(b); _ = neighbors[a].Add(c); _ = neighbors[b].Add(a); _ = neighbors[b].Add(c); _ = neighbors[c].Add(a); _ = neighbors[c].Add(b);
                }
                meshes.Add((tile, vertices, ids));
            }
            Vector3[] current = positions.ToArray(), next = new Vector3[positions.Count];
            for (int i = 0; i < weights.Count; i++)
            {
                if (Vector3.Dot(normals[i].normalized, axes[i]) < 0.1f)
                {
                    weights[i] = 0f;
                }
            }

            for (int pass = 0; pass < 4; pass++)
            {
                for (int i = 0; i < current.Length; i++)
                {
                    next[i] = current[i];
                    if (weights[i] <= 0f || neighbors[i].Count == 0)
                    {
                        continue;
                    }

                    Vector3 mean = Vector3.zero; float total = 0f;
                    foreach (int neighbor in neighbors[i])
                    {
                        float weight = 1f / Mathf.Max(0.001f, Vector3.Distance(positions[i], positions[neighbor]));
                        mean += current[neighbor] * weight; total += weight;
                    }
                    float shift = Vector3.Dot((mean / total) - current[i], axes[i]);
                    next[i] += axes[i] * (shift * weights[i] * 0.45f);
                }
                (current, next) = (next, current);
            }
            foreach ((DPT_GroundBrushUtility.TerrainTileContext tile, List<Vector3> vertices, Dictionary<int, int> ids) in meshes)
            {
                Matrix4x4 inverse = tile.transform != null ? tile.transform.worldToLocalMatrix : Matrix4x4.identity;
                foreach (KeyValuePair<int, int> pair in ids)
                {
                    int i = pair.Key, id = pair.Value;
                    if (weights[id] <= 0f)
                    {
                        continue;
                    }

                    vertices[i] += inverse.MultiplyVector(current[id] - positions[id]);
                }
                tile.mesh.SetVertices(vertices);
                DPT_GroundBrushUtility.ClearMeshGeometryCache(tile.mesh);
            }
        }
    }
}
