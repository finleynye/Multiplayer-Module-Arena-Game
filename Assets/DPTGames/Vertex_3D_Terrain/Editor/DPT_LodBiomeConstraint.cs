using System;
using System.Collections.Generic;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    internal sealed class DPT_LodBiomeConstraint
    {
        private enum PaintMismatch : byte
        {
            None, Alpha, AtlasMode, AtlasFlagValue, AtlasScalar, Weights, DominantBiome, SharpBlend, VertexPbr
        }

        private readonly struct Paint
        {
            internal readonly Color32 color;
            internal readonly Vector4 uv2, uv3;
            internal readonly bool atlas;
            private readonly float w0, w1, w2, weightSum;
            internal Paint(Color32 color, Vector4 uv2, Vector4 uv3)
            {
                this.color = color;
                this.uv2 = uv2;
                this.uv3 = uv3;
                atlas = uv2.y >= -99.5f && uv2.y <= -98.5f;
                w0 = Mathf.Clamp01(uv2.x);
                w1 = Mathf.Clamp01(uv2.w);
                w2 = Mathf.Max(0, 1 - w0 - w1);
                weightSum = Mathf.Max(.00001f, w0 + w1 + w2);
            }
            internal float Weight(byte id)
            {
                return ((color.r == id ? w0 : 0) + (color.g == id ? w1 : 0) +
                    (color.b == id ? w2 : 0)) / weightSum;
            }
        }

        private readonly struct Sample
        {
            internal readonly Vector3 position;
            internal readonly int a, b, c;
            internal readonly Vector3 barycentric;
            internal Sample(Vector3 position, int a, int b, int c, Vector3 barycentric)
            { this.position = position; this.a = a; this.b = b; this.c = c; this.barycentric = barycentric; }
        }

        private readonly struct ProposedTriangle
        {
            internal readonly Vector3 a, b, c;
            internal readonly Paint pa, pb, pc;
            internal readonly Vector3 boundsMin, boundsMax;
            internal ProposedTriangle(Vector3 a, Vector3 b, Vector3 c, Paint pa, Paint pb, Paint pc)
            {
                this.a = a; this.b = b; this.c = c;
                this.pa = pa; this.pb = pb; this.pc = pc;
                boundsMin = Vector3.Min(a, Vector3.Min(b, c));
                boundsMax = Vector3.Max(a, Vector3.Max(b, c));
            }
            internal float DistanceLowerBound(Vector3 position)
            {
                float dx = position.x < boundsMin.x ? boundsMin.x - position.x :
                    position.x > boundsMax.x ? position.x - boundsMax.x : 0f;
                float dy = position.y < boundsMin.y ? boundsMin.y - position.y :
                    position.y > boundsMax.y ? position.y - boundsMax.y : 0f;
                float dz = position.z < boundsMin.z ? boundsMin.z - position.z :
                    position.z > boundsMax.z ? position.z - boundsMax.z : 0f;
                return dx * dx + dy * dy + dz * dz;
            }
        }

        private readonly Paint[] originalPaint;
        private readonly int[] originalTriangles;
        private readonly IList<Vector3> livePositions;
        private readonly IList<Color32> liveColors;
        private readonly IList<Vector4> liveUV2, liveUV3;
        private readonly bool[] hardPaintClusters;
        private readonly List<int>[] clusterSamples;
        private readonly Sample[] samples;
        private readonly int[] sampleStamps;
        private readonly List<ProposedTriangle> proposed = new(32);
        private readonly float rawTolerance, sharpTolerance, alphaTolerance, atlasScalarTolerance, distanceTieTolerance, maxSurfaceDistanceSquared;
        private readonly bool uniformSource;
        private int sampleStamp;
        internal int BiomeLayerLimitRejections { get; private set; }
        internal int SurfaceDistanceRejections { get; private set; }
        internal int AtlasPaintRejections { get; private set; }
        internal int VertexPbrPaintRejections { get; private set; }
        internal int AtlasMetadataRejections { get; private set; }
        internal int AtlasAlphaRejections { get; private set; }
        internal int AtlasModeRejections { get; private set; }
        internal int AtlasFlagValueRejections { get; private set; }
        internal int AtlasScalarRejections { get; private set; }
        internal int AtlasWeightRejections { get; private set; }
        internal int AtlasDominanceRejections { get; private set; }
        internal int AtlasSharpBlendRejections { get; private set; }

        internal DPT_LodBiomeConstraint(Vector3[] originalVertices, int[] originalTriangles,
            Color32[] originalColors, List<Vector4> originalUV2, List<Vector4> originalUV3,
            int[] vertexToCluster, IList<Vector3> livePositions, IList<Color32> liveColors,
            IList<Vector4> liveUV2, IList<Vector4> liveUV3, bool[] hardPaintClusters, float aggression,
            float targetRatio = .5f)
        {
            this.originalTriangles = originalTriangles;
            this.livePositions = livePositions;
            this.liveColors = liveColors;
            this.liveUV2 = liveUV2;
            this.liveUV3 = liveUV3;
            this.hardPaintClusters = hardPaintClusters;
            aggression = Mathf.Clamp01(aggression);
            float distantLod = Mathf.Clamp01((.5f - targetRatio) / .3f);
            rawTolerance = Mathf.Lerp(.005f, .075f, aggression) * Mathf.Lerp(1f, 1.8f, distantLod);
            sharpTolerance = Mathf.Lerp(.025f, .13f, aggression) * Mathf.Lerp(1f, 1.5f, distantLod);
            alphaTolerance = Mathf.Lerp(.5001f, 9f, aggression) * Mathf.Lerp(1f, 1.4f, distantLod);
            atlasScalarTolerance = Mathf.Lerp(.01f, .055f, aggression) * Mathf.Lerp(1f, 1.35f, distantLod);
            originalPaint = new Paint[originalVertices.Length];
            uniformSource = originalVertices.Length > 0;
            Vector3 min = originalVertices.Length > 0 ? originalVertices[0] : Vector3.zero, max = min;
            for (int i = 0; i < originalPaint.Length; i++)
            {
                originalPaint[i] = new Paint(i < originalColors.Length ? originalColors[i] : new Color32(255, 255, 255, 255),
                    i < originalUV2.Count ? originalUV2[i] : new Vector4(1, -99, 0, 0),
                    i < originalUV3.Count ? originalUV3[i] : Vector4.zero);
                if (i > 0 && !Equivalent(originalPaint[0], originalPaint[i])) uniformSource = false;
                min = Vector3.Min(min, originalVertices[i]);
                max = Vector3.Max(max, originalVertices[i]);
            }
            distanceTieTolerance = Mathf.Max(1e-12f, (max - min).sqrMagnitude * 1e-12f);
            float lodRelaxation = Mathf.Lerp(1.5f, 1f, Mathf.Clamp01(targetRatio / .5f));
            float maxSurfaceDistance = (max - min).magnitude *
                Mathf.Lerp(.0005f, .003f, aggression) * lodRelaxation;
            maxSurfaceDistanceSquared = maxSurfaceDistance * maxSurfaceDistance;
            clusterSamples = new List<int>[livePositions.Count];
            samples = new Sample[originalVertices.Length + originalTriangles.Length / 3 * 4];
            for (int i = 0; i < originalVertices.Length; i++)
            {
                samples[i] = new Sample(originalVertices[i], i, i, i, new Vector3(1, 0, 0));
                AddMembership(vertexToCluster[i], i);
            }
            int nextSample = originalVertices.Length;
            for (int t = 0; t < originalTriangles.Length; t += 3)
            {
                int a = originalTriangles[t], b = originalTriangles[t + 1], c = originalTriangles[t + 2];
                AddFaceSample(new Vector3(.5f, .5f, 0));
                AddFaceSample(new Vector3(0, .5f, .5f));
                AddFaceSample(new Vector3(.5f, 0, .5f));
                AddFaceSample(new Vector3(1f / 3, 1f / 3, 1f / 3));
                void AddFaceSample(Vector3 barycentric)
                {
                    int index = nextSample++;
                    samples[index] = new Sample(originalVertices[a] * barycentric.x + originalVertices[b] * barycentric.y +
                        originalVertices[c] * barycentric.z, a, b, c, barycentric);
                    int ca = vertexToCluster[a], cb = vertexToCluster[b], cc = vertexToCluster[c];
                    AddMembership(ca, index);
                    if (cb != ca) AddMembership(cb, index);
                    if (cc != ca && cc != cb) AddMembership(cc, index);
                }
            }
            sampleStamps = new int[samples.Length];
        }

        private void AddMembership(int cluster, int sample)
        { (clusterSamples[cluster] ??= new List<int>(16)).Add(sample); }

        internal bool CanCollapse(int keep, int remove, List<int> proposedFaces)
        {
            if (proposedFaces.Count == 0) return false;
            proposed.Clear();
            bool uniformPatch = true;
            Paint reference = default;
            Span<byte> ids = stackalloc byte[18];
            for (int i = 0; i < proposedFaces.Count; i += 4)
            {
                int a = proposedFaces[i], b = proposedFaces[i + 1], c = proposedFaces[i + 2], source = proposedFaces[i + 3];
                Paint pa = CornerPaint(a, source, 0), pb = CornerPaint(b, source, 1), pc = CornerPaint(c, source, 2);
                if (i == 0) reference = pa;
                if (!Equivalent(reference, pa) || !Equivalent(reference, pb) || !Equivalent(reference, pc)) uniformPatch = false;
                if (pa.atlas && pb.atlas && pc.atlas)
                {
                    int count = 0;
                    Collect(pa, ids, ref count); Collect(pb, ids, ref count); Collect(pc, ids, ref count);
                    if (count > 3)
                    {
                        BiomeLayerLimitRejections++;
                        return false;
                    }
                }
                proposed.Add(new ProposedTriangle(livePositions[a], livePositions[b], livePositions[c], pa, pb, pc));
            }

            NextStamp();
            if (!uniformSource && uniformPatch)
            {
                for (int i = 0; i < 2 && uniformPatch; i++)
                {
                    List<int> retained = clusterSamples[i == 0 ? keep : remove];
                    if (retained == null) continue;
                    for (int j = 0; j < retained.Count; j++)
                    {
                        int sample = retained[j];
                        if (sampleStamps[sample] == sampleStamp) continue;
                        sampleStamps[sample] = sampleStamp;
                        Sample s = samples[sample];
                        if ((s.barycentric.x > 0 && !Equivalent(reference, originalPaint[s.a])) ||
                            (s.barycentric.y > 0 && !Equivalent(reference, originalPaint[s.b])) ||
                            (s.barycentric.z > 0 && !Equivalent(reference, originalPaint[s.c])))
                        { uniformPatch = false; break; }
                    }
                }
                NextStamp();
            }
            bool skipPaint = uniformSource || uniformPatch;
            Span<float> expected = stackalloc float[18];
            Span<float> actual = stackalloc float[18];
            for (int i = 0; i < 2; i++)
            {
                List<int> retained = clusterSamples[i == 0 ? keep : remove];
                if (retained == null) continue;
                for (int j = 0; j < retained.Count; j++)
                {
                    int index = retained[j];
                    if (sampleStamps[index] == sampleStamp) continue;
                    sampleStamps[index] = sampleStamp;
                    Sample sample = samples[index];
                    float nearest = float.PositiveInfinity;
                    bool matching = false;
                    PaintMismatch closestFailure = PaintMismatch.None;
                    for (int face = 0; face < proposed.Count; face++)
                    {
                        ProposedTriangle triangle = proposed[face];
                        float limit = Mathf.Min(nearest, maxSurfaceDistanceSquared) + distanceTieTolerance;
                        if (triangle.DistanceLowerBound(sample.position) > limit)
                            continue;

                        Vector3 barycentric = ClosestBarycentric(sample.position, triangle.a, triangle.b, triangle.c, out float distance);
                        if (distance > maxSurfaceDistanceSquared + distanceTieTolerance) continue;
                        if (distance < nearest - distanceTieTolerance)
                        {
                            nearest = distance;
                            PaintMismatch failure = PaintMismatch.None;
                            matching = skipPaint || Matches(sample, triangle, barycentric, ids, expected, actual, out failure);
                            closestFailure = failure;
                        }
                        else if (distance <= nearest + distanceTieTolerance && !matching)
                        {
                            PaintMismatch failure = PaintMismatch.None;
                            matching = skipPaint || Matches(sample, triangle, barycentric, ids, expected, actual, out failure);
                            closestFailure = failure;
                        }
                        if (matching && nearest <= distanceTieTolerance) break;
                    }
                    if (nearest > maxSurfaceDistanceSquared)
                    {
                        SurfaceDistanceRejections++;
                        return false;
                    }
                    if (!matching)
                    {
                        Paint original = originalPaint[sample.a];
                        if (original.atlas)
                        {
                            AtlasPaintRejections++;
                            switch (closestFailure)
                            {
                                case PaintMismatch.Alpha:
                                    AtlasMetadataRejections++; AtlasAlphaRejections++; break;
                                case PaintMismatch.AtlasMode:
                                    AtlasMetadataRejections++; AtlasModeRejections++; break;
                                case PaintMismatch.AtlasFlagValue:
                                    AtlasMetadataRejections++; AtlasFlagValueRejections++; break;
                                case PaintMismatch.AtlasScalar:
                                    AtlasMetadataRejections++; AtlasScalarRejections++; break;
                                case PaintMismatch.Weights: AtlasWeightRejections++; break;
                                case PaintMismatch.DominantBiome: AtlasDominanceRejections++; break;
                                case PaintMismatch.SharpBlend: AtlasSharpBlendRejections++; break;
                            }
                        }
                        else VertexPbrPaintRejections++;
                        return false;
                    }
                }
            }
            return true;
        }

        internal void CommitCollapse(int keep, int remove)
        {
            if (clusterSamples[remove] == null) return;
            if (clusterSamples[keep] == null) clusterSamples[keep] = clusterSamples[remove];
            else clusterSamples[keep].AddRange(clusterSamples[remove]);
            clusterSamples[remove] = null;
        }

        private void NextStamp()
        {
            if (sampleStamp == int.MaxValue)
            { Array.Clear(sampleStamps, 0, sampleStamps.Length); sampleStamp = 1; }
            else sampleStamp++;
        }

        private Paint CornerPaint(int cluster, int source, int corner)
        {
            if (hardPaintClusters[cluster]) return originalPaint[originalTriangles[source * 3 + corner]];
            return new Paint(liveColors[cluster], liveUV2[cluster], liveUV3[cluster]);
        }

        private bool Matches(Sample sample, ProposedTriangle triangle, Vector3 barycentric,
            Span<byte> ids, Span<float> expected, Span<float> actual, out PaintMismatch failure)
        {
            failure = PaintMismatch.None;
            Paint sa = originalPaint[sample.a], sb = originalPaint[sample.b], sc = originalPaint[sample.c];
            Vector3 originalBarycentric = sample.barycentric;
            Vector4 originalUV = sa.uv2 * originalBarycentric.x + sb.uv2 * originalBarycentric.y + sc.uv2 * originalBarycentric.z;
            Vector4 outputUV = triangle.pa.uv2 * barycentric.x + triangle.pb.uv2 * barycentric.y + triangle.pc.uv2 * barycentric.z;
            bool atlas = originalUV.y >= -99.5f && originalUV.y <= -98.5f;
            bool outputAtlas = outputUV.y >= -99.5f && outputUV.y <= -98.5f;
            if (atlas != outputAtlas)
            { failure = PaintMismatch.AtlasMode; return false; }

            float alpha = sa.color.a * originalBarycentric.x + sb.color.a * originalBarycentric.y + sc.color.a * originalBarycentric.z;
            float outputAlpha = triangle.pa.color.a * barycentric.x + triangle.pb.color.a * barycentric.y + triangle.pc.color.a * barycentric.z;
            float alphaError = Mathf.Abs(alpha - outputAlpha);
            if (alphaError > .5001f &&
                (!atlas || alphaError > alphaTolerance ||
                 !SmoothAlphaFace(sa.color.a, sb.color.a, sc.color.a) ||
                 !SmoothAlphaFace(triangle.pa.color.a, triangle.pb.color.a, triangle.pc.color.a)))
            { failure = PaintMismatch.Alpha; return false; }
            if (!atlas)
            {
                Vector4 originalPbr = sa.uv3 * originalBarycentric.x + sb.uv3 * originalBarycentric.y + sc.uv3 * originalBarycentric.z;
                Vector4 outputPbr = triangle.pa.uv3 * barycentric.x + triangle.pb.uv3 * barycentric.y + triangle.pc.uv3 * barycentric.z;
                failure = PaintMismatch.VertexPbr;
                return (originalUV - outputUV).sqrMagnitude <= 1e-8f && (originalPbr - outputPbr).sqrMagnitude <= 1e-8f &&
                    Mathf.Abs(sa.color.r * originalBarycentric.x + sb.color.r * originalBarycentric.y + sc.color.r * originalBarycentric.z -
                        triangle.pa.color.r * barycentric.x - triangle.pb.color.r * barycentric.y - triangle.pc.color.r * barycentric.z) <= .0001f &&
                    Mathf.Abs(sa.color.g * originalBarycentric.x + sb.color.g * originalBarycentric.y + sc.color.g * originalBarycentric.z -
                        triangle.pa.color.g * barycentric.x - triangle.pb.color.g * barycentric.y - triangle.pc.color.g * barycentric.z) <= .0001f &&
                    Mathf.Abs(sa.color.b * originalBarycentric.x + sb.color.b * originalBarycentric.y + sc.color.b * originalBarycentric.z -
                        triangle.pa.color.b * barycentric.x - triangle.pb.color.b * barycentric.y - triangle.pc.color.b * barycentric.z) <= .0001f;
            }
            bool sourceEntirelyAtlas = sa.atlas && sb.atlas && sc.atlas;
            bool outputEntirelyAtlas = triangle.pa.atlas && triangle.pb.atlas && triangle.pc.atlas;
            if ((!sourceEntirelyAtlas || !outputEntirelyAtlas) &&
                Mathf.Abs(originalUV.y - outputUV.y) > .001f)
            { failure = PaintMismatch.AtlasFlagValue; return false; }
            if (Mathf.Abs(originalUV.z - outputUV.z) > atlasScalarTolerance)
            { failure = PaintMismatch.AtlasScalar; return false; }
            int count = 0;
            if (originalBarycentric.x > 0) Collect(sa, ids, ref count);
            if (originalBarycentric.y > 0) Collect(sb, ids, ref count);
            if (originalBarycentric.z > 0) Collect(sc, ids, ref count);
            Collect(triangle.pa, ids, ref count); Collect(triangle.pb, ids, ref count); Collect(triangle.pc, ids, ref count);
            float expectedMax = 0, actualMax = 0, expectedSecond = 0;
            int dominant = -1;
            for (int i = 0; i < count; i++)
            {
                byte id = ids[i];
                expected[i] = sa.Weight(id) * originalBarycentric.x + sb.Weight(id) * originalBarycentric.y + sc.Weight(id) * originalBarycentric.z;
                actual[i] = triangle.pa.Weight(id) * barycentric.x + triangle.pb.Weight(id) * barycentric.y + triangle.pc.Weight(id) * barycentric.z;
                if (Mathf.Abs(expected[i] - actual[i]) > rawTolerance)
                { failure = PaintMismatch.Weights; return false; }
                if (expected[i] > expectedMax)
                { expectedSecond = expectedMax; expectedMax = expected[i]; dominant = i; }
                else if (expected[i] > expectedSecond) expectedSecond = expected[i];
                actualMax = Mathf.Max(actualMax, actual[i]);
            }
            if (dominant >= 0 && expectedMax - expectedSecond > .0001f)
            {
                float actualSecond = 0;
                for (int i = 0; i < count; i++) if (i != dominant) actualSecond = Mathf.Max(actualSecond, actual[i]);
                if (actual[dominant] - actualSecond < Mathf.Min(.0001f, (expectedMax - expectedSecond) * .1f))
                { failure = PaintMismatch.DominantBiome; return false; }
            }
            float expectedSum = 0, actualSum = 0;
            for (int i = 0; i < count; i++)
            {
                expected[i] = Mathf.Pow(Mathf.Max(0, expected[i]) / Mathf.Max(.00001f, expectedMax), 16);
                actual[i] = Mathf.Pow(Mathf.Max(0, actual[i]) / Mathf.Max(.00001f, actualMax), 16);
                expectedSum += expected[i]; actualSum += actual[i];
            }
            for (int i = 0; i < count; i++)
                if (Mathf.Abs(expected[i] / Mathf.Max(.00001f, expectedSum) - actual[i] / Mathf.Max(.00001f, actualSum)) > sharpTolerance)
                { failure = PaintMismatch.SharpBlend; return false; }
            return true;
        }
        private static bool SmoothAlphaFace(byte a, byte b, byte c)
        {
            int min = Mathf.Min(a, Mathf.Min(b, c));
            int max = Mathf.Max(a, Mathf.Max(b, c));
            return min > 8 && max - min <= 48;
        }

        private static bool Equivalent(Paint a, Paint b)
        {
            if (a.color.a != b.color.a || a.atlas != b.atlas) return false;
            if (!a.atlas) return a.color.r == b.color.r && a.color.g == b.color.g && a.color.b == b.color.b &&
                (a.uv2 - b.uv2).sqrMagnitude <= 1e-12f && (a.uv3 - b.uv3).sqrMagnitude <= 1e-12f;
            return Mathf.Abs(a.uv2.z - b.uv2.z) <= 1e-6f &&
                Mathf.Abs(a.Weight(a.color.r) - b.Weight(a.color.r)) <= 1e-6f &&
                Mathf.Abs(a.Weight(a.color.g) - b.Weight(a.color.g)) <= 1e-6f &&
                Mathf.Abs(a.Weight(a.color.b) - b.Weight(a.color.b)) <= 1e-6f &&
                Mathf.Abs(a.Weight(b.color.r) - b.Weight(b.color.r)) <= 1e-6f &&
                Mathf.Abs(a.Weight(b.color.g) - b.Weight(b.color.g)) <= 1e-6f &&
                Mathf.Abs(a.Weight(b.color.b) - b.Weight(b.color.b)) <= 1e-6f;
        }

        private static void Collect(Paint paint, Span<byte> ids, ref int count)
        {
            AddID(paint, paint.color.r, ids, ref count);
            AddID(paint, paint.color.g, ids, ref count);
            AddID(paint, paint.color.b, ids, ref count);
        }

        private static void AddID(Paint paint, byte id, Span<byte> ids, ref int count)
        {
            if (paint.Weight(id) <= 0) return;
            for (int i = 0; i < count; i++) if (ids[i] == id) return;
            ids[count++] = id;
        }

        private static Vector3 ClosestBarycentric(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out float distance)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            Vector3 barycentric;
            if (d1 <= 0 && d2 <= 0) barycentric = new Vector3(1, 0, 0);
            else
            {
                Vector3 bp = p - b;
                float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
                if (d3 >= 0 && d4 <= d3) barycentric = new Vector3(0, 1, 0);
                else
                {
                    float vc = d1 * d4 - d3 * d2;
                    if (vc <= 0 && d1 >= 0 && d3 <= 0)
                    { float v = d1 / (d1 - d3); barycentric = new Vector3(1 - v, v, 0); }
                    else
                    {
                        Vector3 cp = p - c;
                        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
                        if (d6 >= 0 && d5 <= d6) barycentric = new Vector3(0, 0, 1);
                        else
                        {
                            float vb = d5 * d2 - d1 * d6;
                            if (vb <= 0 && d2 >= 0 && d6 <= 0)
                            { float w = d2 / (d2 - d6); barycentric = new Vector3(1 - w, 0, w); }
                            else
                            {
                                float va = d3 * d6 - d5 * d4;
                                if (va <= 0 && d4 - d3 >= 0 && d5 - d6 >= 0)
                                { float w = (d4 - d3) / ((d4 - d3) + (d5 - d6)); barycentric = new Vector3(0, 1 - w, w); }
                                else
                                {
                                    float sum = va + vb + vc;
                                    if (Mathf.Abs(sum) < 1e-20f) { distance = float.PositiveInfinity; return Vector3.zero; }
                                    float v = vb / sum, w = vc / sum;
                                    barycentric = new Vector3(1 - v - w, v, w);
                                }
                            }
                        }
                    }
                }
            }
            Vector3 nearest = a * barycentric.x + b * barycentric.y + c * barycentric.z;
            distance = (p - nearest).sqrMagnitude;
            return barycentric;
        }
    }
}
