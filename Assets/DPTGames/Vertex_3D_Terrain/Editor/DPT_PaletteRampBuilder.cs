using System;
using System.Collections.Generic;

namespace DPT.Vertex3DTerrain.Editor
{
    public static class DPT_PaletteRampBuilder
    {
        public struct RampKey
        {
            public float time;
            public float r;
            public float g;
            public float b;
        }

        public sealed class Result
        {
            public float[] scalar;
            public RampKey[] keys;
            public int clusterCount;
            public float fitRms;
        }
        public sealed class FeatureInput
        {
            public float[] normalRelief;
            public float[] normalSlope;
            public float[] ao;
            public float[] smoothness;
            public float[] metallic;
            public float[] emissive;
            public bool scalarReadbackIsSrgb;
            public int textureWidth;
            public float normalInfluence = 1f;
            public float aoInfluence = 1f;
            public float smoothnessInfluence = 1f;
            public float metallicInfluence = 1f;
            public float emissiveInfluence = 1f;
        }

        private const int MaxSamples = 32768;
        private const int InitialClusters = 16;
        private const int FeatureDims = 10;
        private const int HeightDim = 3;
        private const int NormalReliefDim = 4;
        private const int NormalSlopeDim = 5;
        private const int AoDim = 6;
        private const int SmoothnessDim = 7;
        private const int MetallicDim = 8;
        private const int EmissiveDim = 9;

        private const float HeightWeight = 0.30f;
        private const float NormalReliefWeight = 0.15f;
        private const float NormalSlopeWeight = 0.09f;
        private const float AoWeight = 0.11f;
        private const float SmoothnessWeight = 0.10f;
        private const float MetallicWeight = 0.12f;
        private const float EmissiveWeight = 0.13f;

        private const float MergeFloor = 0.055f;
        private const float MinClusterFraction = 0.0025f;
        private const float SeparationZ = 0.28f;
        private const float SeparationGap = 0.005f;
        private const float BaseMaxClusterShift = 0.045f;
        private const float DistinctMaxClusterShift = 0.085f;
        private const float MaterialDistinctStart = 0.065f;
        private const float MaterialDistinctFull = 0.24f;
        private const float DistinctSeparationBonus = 0.030f;
        private const float TinyClusterMergeDistance = 0.050f;
        private const float MinSigma = 0.010f;
        private const float MembershipTau = 0.075f;

        private const int CurveBins = 128;
        private const double BinNeighbourBlendSigma = 0.035;
        private const double SharpTransitionThreshold = 0.075;
        private const int MaxGuardedTransitions = 2;
        private const double FamilyColourMergeThreshold = 0.095;
        private const double FamilyCoverageExponent = 1.20;
        private const double FamilyVarianceBoost = 10.0;
        private const double ScalarFamilyMergeDistance = 0.105;
        private const float ScalarFamilyGap = 0.008f;
        private const float ScalarFamilyMaxAdditionalShift = 0.065f;
        private const float ScalarFamilyQuantile = 0.06f;
        private const int ScalarFamilySeparationPasses = 3;
        private const float RedundantKeyTolerance = 0.012f;
        private const float RedundantBandTolerance = 0.020f;

        private struct Normalization
        {
            public float mean;
            public float invStd;
            public bool active;
        }

        private sealed class Cluster
        {
            public readonly double[] centroid = new double[FeatureDims];
            public int count;
            public bool alive = true;
            public bool unsplittable;
        }

        public static Result Build(
            float[] srcR,
            float[] srcG,
            float[] srcB,
            float[] scalar,
            int maxStops,
            bool fixedMode)
        {
            return Build(
                srcR,
                srcG,
                srcB,
                scalar,
                null,
                maxStops,
                fixedMode);
        }

        public static Result Build(
            float[] srcR,
            float[] srcG,
            float[] srcB,
            float[] scalar,
            FeatureInput features,
            int maxStops,
            bool fixedMode)
        {
            if (srcR == null ||
                srcG == null ||
                srcB == null ||
                scalar == null)
            {
                return null;
            }

            int n = scalar.Length;
            if (n < 16 ||
                srcR.Length != n ||
                srcG.Length != n ||
                srcB.Length != n)
            {
                return null;
            }

            maxStops = Math.Max(
                2,
                Math.Min(8, maxStops));

            float[] lab = new float[n * 3];

            for (int i = 0; i < n; i++)
            {
                SrgbToOklab(
                    srcR[i],
                    srcG[i],
                    srcB[i],
                    out lab[i * 3],
                    out lab[(i * 3) + 1],
                    out lab[(i * 3) + 2]);
            }

            float[] remapped = RemapScalar(
                lab,
                scalar,
                features,
                maxStops,
                out int clusterCount,
                out int[] materialLabels);

            RampKey[] keys = FitCurve(
                lab,
                remapped,
                materialLabels,
                clusterCount,
                maxStops,
                out float rms);

            keys = FinalizeKeys(keys, fixedMode);
            ImproveColourFit(srcR, srcG, srcB, lab, fixedMode, maxStops, features?.scalarReadbackIsSrgb ?? false, ref remapped, ref keys, ref rms);

            if (features != null && features.textureWidth > 0 && !fixedMode)
            {
                ImproveFilteredColourFit(srcR, srcG, srcB, lab, maxStops, features.scalarReadbackIsSrgb, features.textureWidth, ref remapped, ref keys, ref rms);
            }

            return new Result
            {
                scalar = remapped,
                keys = keys,
                clusterCount = clusterCount,
                fitRms = rms
            };
        }
        private static void ImproveColourFit(float[] r, float[] g, float[] b, float[] lab,
            bool fixedMode, int maxStops, bool srgbReadback, ref float[] scalar, ref RampKey[] keys, ref float rms)
        {
            float min = 1f, max = 0f;
            foreach (float value in scalar) { float encoded = EncodeScalar(value); min = Math.Min(min, encoded); max = Math.Max(max, encoded); }
            if (min != 0f || max != 1f)
            {
                return;
            }

            int stride = Math.Max(1, (scalar.Length + MaxSamples - 1) / MaxSamples);
            int count = (scalar.Length + stride - 1) / stride;
            float[] sr = new float[count], sg = new float[count], sb = new float[count], sh = new float[count], raw = new float[count];
            for (int j = 0; j < count; j++)
            {
                int i = j * stride;
                sr[j] = r[i]; sg[j] = g[i]; sb[j] = b[i]; raw[j] = EncodeScalar(scalar[i]); sh[j] = ReadRampScalar(raw[j], srgbReadback);
            }

            RampKey[] colourSeed = BuildColourSeed(sr, sg, sb, sh, lab, stride, maxStops);
            float[] legacyLookup = BuildEncodedRamp(keys, fixedMode, srgbReadback);
            double baseline = ColourScore(sr, sg, sb, raw, legacyLookup, out _, out _);
            double bestScore = baseline;
            RampKey[] bestKeys = null;
            int bestChroma = 0;
            for (int seed = 0; seed < 2; seed++)
            {
                RampKey[] initial = seed == 0 ? keys : colourSeed;
                if (initial == null || initial.Length < 2)
                {
                    continue;
                }

                for (int chroma = 0; chroma <= 4; chroma += 4)
                {
                    RampKey[] candidate = RefineColourKeys(sr, sg, sb, sh, initial, chroma);
                    if (fixedMode)
                    {
                        candidate = FinalizeKeys(candidate, true);
                    }

                    float[] lookup = BuildEncodedRamp(candidate, fixedMode, srgbReadback);
                    float[] projected = ProjectEncodedScalars(sr, sg, sb, raw, lookup, chroma, srgbReadback);
                    double score = ColourScore(sr, sg, sb, projected, lookup, out _, out _);
                    if (score < bestScore * 0.98)
                    {
                        bestScore = score; bestKeys = candidate; bestChroma = chroma;
                    }
                }
            }

            double originalScore = ColourScore(r, g, b, scalar, legacyLookup,
                out double originalNeutral, out double originalRgb);
            rms = (float)Math.Sqrt(originalRgb / (3 * scalar.Length));
            if (bestKeys == null)
            {
                return;
            }

            float[] bestLookup = BuildEncodedRamp(bestKeys, fixedMode, srgbReadback);
            float[] bestScalar = ProjectEncodedScalars(r, g, b, scalar, bestLookup, bestChroma, srgbReadback);
            double finalScore = ColourScore(r, g, b, bestScalar, bestLookup,
                out double finalNeutral, out double finalRgb);
            if (finalScore >= originalScore * 0.98 || finalRgb > originalRgb ||
                finalNeutral > (originalNeutral * 1.02) + (1e-8 * scalar.Length))
            {
                return;
            }

            scalar = bestScalar;
            keys = bestKeys;
            rms = (float)Math.Sqrt(finalRgb / (3 * scalar.Length));
        }
        private static void ImproveFilteredColourFit(float[] r, float[] g, float[] b, float[] lab,
            int maxStops, bool srgbReadback, int width, ref float[] scalar, ref RampKey[] keys, ref float rms)
        {
            if (scalar.Length % width != 0 || scalar.Length < width * 2)
            {
                return;
            }

            int stride = Math.Max(1, (scalar.Length + MaxSamples - 1) / MaxSamples);
            int n = (scalar.Length + stride - 1) / stride;
            float[] sr = new float[n], sg = new float[n], sb = new float[n], sh = new float[n];
            for (int i = 0; i < n; i++)
            {
                int p = i * stride;
                sr[i] = r[p]; sg[i] = g[p]; sb[i] = b[p];
                sh[i] = ReadRampScalar(EncodeScalar(scalar[p]), srgbReadback);
            }
            RampKey[] seed = BuildColourSeed(sr, sg, sb, sh, lab, stride, maxStops);
            if (seed == null)
            {
                return;
            }

            float[] originalLookup = BuildEncodedRamp(keys, false, srgbReadback);
            _ = ColourScore(r, g, b, scalar, originalLookup, out double originalNeutral, out double originalRgb);
            int originalAccentSpill = CountNeutralAccentSpill(r, g, b, scalar, originalLookup);
            double originalFiltered = FilteredColourScore(r, g, b, scalar, keys, srgbReadback, width);
            RampKey[] bestKeys = null;
            float[] bestScalar = null;
            double bestScore = originalFiltered, bestRgb = originalRgb;
            for (int order = 0; order < 4; order++)
            {
                RampKey[] ordered = OrderColourSeed(seed, (order & 1) == 0);
                RampKey[] candidate = order < 2 ? ordered : RefineColourKeys(sr, sg, sb, sh, ordered, 4, 1f, 0f);
                float[] lookup = BuildEncodedRamp(candidate, false, srgbReadback);
                float[] projected = ProjectColourScalars(r, g, b, candidate, lookup, srgbReadback);
                float min = 1f, max = 0f;
                foreach (float value in projected) { min = Math.Min(min, value); max = Math.Max(max, value); }
                if (min != 0f || max != 1f)
                {
                    continue;
                }

                _ = ColourScore(r, g, b, projected, lookup, out double neutral, out double rgb);
                if (rgb > originalRgb * 1.25 || neutral > (originalNeutral * 1.02) + (1e-6 * scalar.Length) ||
                    CountNeutralAccentSpill(r, g, b, projected, lookup) > originalAccentSpill)
                {
                    continue;
                }

                double filtered = FilteredColourScore(r, g, b, projected, candidate, srgbReadback, width);
                if (filtered < bestScore * 0.98 && (rgb <= originalRgb || filtered < originalFiltered * 0.8))
                {
                    bestScore = filtered; bestRgb = rgb; bestKeys = candidate; bestScalar = projected;
                }
            }
            if (bestKeys == null)
            {
                return;
            }

            keys = bestKeys; scalar = bestScalar;
            rms = (float)Math.Sqrt(bestRgb / (3 * scalar.Length));
        }

        private static RampKey[] OrderColourSeed(RampKey[] seed, bool shortestPath)
        {
            int n = seed.Length;
            RampKey[] ordered = new RampKey[n];
            if (!shortestPath)
            {
                Array.Copy(seed, ordered, n);
                Array.Sort(ordered, (a, b) =>
                {
                    int groupA = ChannelSpan(a.r, a.g, a.b) > 0.14f ? 1 : 0;
                    int groupB = ChannelSpan(b.r, b.g, b.b) > 0.14f ? 1 : 0;
                    return groupA != groupB ? groupA.CompareTo(groupB) : (a.r + a.g + a.b).CompareTo(b.r + b.g + b.b);
                });
            }
            else
            {
                float[,] colour = new float[n, 3];
                for (int i = 0; i < n; i++)
                {
                    SrgbToOklab(seed[i].r, seed[i].g, seed[i].b, out float l, out float a, out float b);
                    colour[i, 0] = l; colour[i, 1] = a * 3f; colour[i, 2] = b * 3f;
                }
                int states = 1 << n;
                double[,] cost = new double[states, n];
                int[,] previous = new int[states, n];
                for (int mask = 0; mask < states; mask++)
                {
                    for (int last = 0; last < n; last++)
                    {
                        cost[mask, last] = double.PositiveInfinity;
                    }
                }

                for (int i = 0; i < n; i++)
                {
                    cost[1 << i, i] = 0;
                }

                for (int mask = 1; mask < states; mask++)
                {
                    for (int last = 0; last < n; last++)
                    {
                        if (double.IsPositiveInfinity(cost[mask, last]))
                        {
                            continue;
                        }

                        for (int next = 0; next < n; next++)
                        {
                            if ((mask & (1 << next)) != 0)
                            {
                                continue;
                            }

                            double d = 0;
                            for (int c = 0; c < 3; c++) { double v = colour[last, c] - colour[next, c]; d += v * v; }
                            int nextMask = mask | (1 << next);
                            double candidate = cost[mask, last] + Math.Sqrt(d);
                            if (candidate < cost[nextMask, next]) { cost[nextMask, next] = candidate; previous[nextMask, next] = last; }
                        }
                    }
                }

                int best = 0, full = states - 1;
                for (int i = 1; i < n; i++)
                {
                    if (cost[full, i] < cost[full, best])
                    {
                        best = i;
                    }
                }

                for (int i = n - 1; i >= 0; i--) { ordered[i] = seed[best]; int p = previous[full, best]; full ^= 1 << best; best = p; }
            }
            ordered[0].time = 0f;
            float total = 0f;
            for (int i = 1; i < n; i++)
            {
                float dr = ordered[i].r - ordered[i - 1].r, dg = ordered[i].g - ordered[i - 1].g, db = ordered[i].b - ordered[i - 1].b;
                total += (float)Math.Sqrt((dr * dr) + (dg * dg) + (db * db)); ordered[i].time = total;
            }
            for (int i = 0; i < n; i++)
            {
                ordered[i].time = (0.7f * ordered[i].time / Math.Max(0.001f, total)) + (0.3f * i / (n - 1));
            }

            return ordered;
        }

        private static int CountNeutralAccentSpill(float[] r, float[] g, float[] b, float[] scalar, float[] lookup)
        {
            int count = 0;
            for (int i = 0; i < scalar.Length; i++)
            {
                float sourceSpan = ChannelSpan(r[i], g[i], b[i]);
                if (sourceSpan >= 0.08f)
                {
                    continue;
                }

                int h = (int)Math.Round(scalar[i] * 255f) * 3;
                if (ChannelSpan(lookup[h], lookup[h + 1], lookup[h + 2]) > sourceSpan + 0.12f)
                {
                    count++;
                }
            }
            return count;
        }

        private static float[] ProjectColourScalars(float[] r, float[] g, float[] b,
            RampKey[] keys, float[] lookup, bool srgbReadback)
        {
            float[] rampValues = new float[256];
            for (int i = 0; i < 256; i++)
            {
                rampValues[i] = ReadRampScalar(i / 255f, srgbReadback);
            }

            float[] result = new float[r.Length];
            for (int i = 0; i < r.Length; i++)
            {
                float target = ProjectColour(r[i], g[i], b[i], 0.5f, keys, 4, 1f, 0f);
                int lo = 0, hi = 255;
                while (hi - lo > 1)
                {
                    int mid = (lo + hi) / 2; if (rampValues[mid] < target)
                    {
                        lo = mid;
                    }
                    else
                    {
                        hi = mid;
                    }
                }
                int selected = lo;
                double best = double.MaxValue;
                for (int h = Math.Max(0, lo - 3); h <= Math.Min(255, hi + 3); h++)
                {
                    double loss = ColourLoss(r[i], g[i], b[i], lookup[h * 3], lookup[(h * 3) + 1], lookup[(h * 3) + 2], 4);
                    if (loss < best) { best = loss; selected = h; }
                }
                if (selected >= 252 && ColourLoss(r[i], g[i], b[i], lookup[765], lookup[766], lookup[767], 4) <= best + 1e-12)
                {
                    selected = 255;
                }

                if (selected <= 3 && ColourLoss(r[i], g[i], b[i], lookup[0], lookup[1], lookup[2], 4) <= best + 1e-12)
                {
                    selected = 0;
                }

                result[i] = selected / 255f;
            }
            return result;
        }

        private static double FilteredColourScore(float[] r, float[] g, float[] b,
            float[] scalar, RampKey[] keys, bool srgbReadback, int width)
        {
            float[] atlas = new float[128 * 3];
            for (int x = 0; x < 128; x++)
            {
                float t = x / 127f; int k = 0;
                while (k + 2 < keys.Length && keys[k + 1].time < t)
                {
                    k++;
                }

                RampKey a = keys[k], z = keys[k + 1];
                float u = Math.Max(0, Math.Min(1, (t - a.time) / Math.Max(1e-6f, z.time - a.time)));
                atlas[x * 3] = a.r + ((z.r - a.r) * u); atlas[(x * 3) + 1] = a.g + ((z.g - a.g) * u); atlas[(x * 3) + 2] = a.b + ((z.b - a.b) * u);
            }
            float[] values = new float[256];
            for (int i = 0; i < 256; i++)
            {
                values[i] = ReadRampScalar(i / 255f, srgbReadback);
            }

            int stride = Math.Max(1, (scalar.Length + MaxSamples - 1) / MaxSamples);
            double loss = 0; int count = 0;
            for (int i = 0; i + width + 1 < scalar.Length; i += stride)
            {
                if (i % width == width - 1)
                {
                    continue;
                }

                for (int filter = 0; filter < 3; filter++)
                {
                    int p = filter == 0 ? i + 1 : i + width;
                    float rr = (r[i] + r[p]) * 0.5f, gg = (g[i] + g[p]) * 0.5f, bb = (b[i] + b[p]) * 0.5f;
                    float h = (values[(int)Math.Round(scalar[i] * 255)] + values[(int)Math.Round(scalar[p] * 255)]) * 0.5f;
                    if (filter == 2)
                    {
                        rr = (r[i] + r[i + 1] + r[p] + r[p + 1]) * 0.25f;
                        gg = (g[i] + g[i + 1] + g[p] + g[p + 1]) * 0.25f;
                        bb = (b[i] + b[i + 1] + b[p] + b[p + 1]) * 0.25f;
                        h = (values[(int)Math.Round(scalar[i] * 255)] + values[(int)Math.Round(scalar[i + 1] * 255)] + values[(int)Math.Round(scalar[p] * 255)] + values[(int)Math.Round(scalar[p + 1] * 255)]) * 0.25f;
                    }
                    float t = Math.Max(0, Math.Min(127, (h * 128) - 0.5f)); int x = Math.Min(126, (int)t); float u = t - x;
                    float cr = atlas[x * 3] + ((atlas[(x + 1) * 3] - atlas[x * 3]) * u);
                    float cg = atlas[(x * 3) + 1] + ((atlas[((x + 1) * 3) + 1] - atlas[(x * 3) + 1]) * u);
                    float cb = atlas[(x * 3) + 2] + ((atlas[((x + 1) * 3) + 2] - atlas[(x * 3) + 2]) * u);
                    double dr = cr - rr, dg = cg - gg, db = cb - bb;
                    loss += ColourLoss(rr, gg, bb, cr, cg, cb, 4) + (16 * ((dr * dr) + (dg * dg) + (db * db))); count++;
                }
            }
            return loss / Math.Max(1, count);
        }

        private static float EncodeScalar(float value)
        {
            return (float)Math.Round(Math.Max(0f, Math.Min(1f, value)) * 255f) / 255f;
        }

        private static float ReadRampScalar(float raw, bool srgbReadback)
        {
            return EncodeScalar(srgbReadback ? LinearToSrgb(raw) : raw);
        }

        private static RampKey[] BuildColourSeed(float[] r, float[] g, float[] b, float[] height,
            float[] lab, int stride, int maxStops)
        {
            int n = r.Length;
            float[] feat = new float[n * FeatureDims];
            for (int i = 0; i < n; i++)
            {
                int src = i * stride * 3, dst = i * FeatureDims;
                feat[dst] = lab[src]; feat[dst + 1] = lab[src + 1] * 3f; feat[dst + 2] = lab[src + 2] * 3f;
            }
            List<Cluster> clusters = new();
            int centre = n / 2;
            double[] nearest = new double[n];
            Array.Fill(nearest, double.MaxValue);
            for (int c = 0; c < maxStops; c++)
            {
                Cluster cluster = new() { count = 1 };
                for (int d = 0; d < 3; d++)
                {
                    cluster.centroid[d] = feat[(centre * FeatureDims) + d];
                }

                clusters.Add(cluster);
                double farthest = 0;
                int next = centre;
                for (int i = 0; i < n; i++)
                {
                    double distance = 0;
                    for (int d = 0; d < 3; d++)
                    {
                        double delta = feat[(i * FeatureDims) + d] - cluster.centroid[d];
                        distance += delta * delta;
                    }
                    nearest[i] = Math.Min(nearest[i], distance);
                    if (nearest[i] > farthest) { farthest = nearest[i]; next = i; }
                }
                if (farthest < 1e-10)
                {
                    break;
                }

                centre = next;
            }
            int[] assignment = new int[n];
            Array.Fill(assignment, -1);
            LloydRefine(feat, n, assignment, clusters, 16);
            double[,] sums = new double[clusters.Count, 3];
            List<float>[] heights = new List<float>[clusters.Count];
            for (int c = 0; c < heights.Length; c++)
            {
                heights[c] = new List<float>();
            }

            for (int i = 0; i < n; i++)
            {
                int c = assignment[i];
                if (c < 0)
                {
                    continue;
                }

                sums[c, 0] += r[i]; sums[c, 1] += g[i]; sums[c, 2] += b[i]; heights[c].Add(height[i]);
            }
            List<RampKey> seed = new();
            for (int c = 0; c < heights.Length; c++)
            {
                int size = heights[c].Count;
                if (size == 0)
                {
                    continue;
                }

                heights[c].Sort();
                seed.Add(new RampKey
                {
                    time = heights[c][size / 2],
                    r = (float)(sums[c, 0] / size),
                    g = (float)(sums[c, 1] / size),
                    b = (float)(sums[c, 2] / size)
                });
            }
            if (seed.Count < 2)
            {
                return null;
            }

            seed.Sort((a, z) => a.time.CompareTo(z.time));
            float first = seed[0].time, range = Math.Max(0.001f, seed[^1].time - first);
            for (int i = 0; i < seed.Count; i++)
            {
                RampKey k = seed[i];
                k.time = (0.7f * (k.time - first) / range) + (0.3f * i / (seed.Count - 1));
                seed[i] = k;
            }
            return seed.ToArray();
        }

        private static RampKey[] RefineColourKeys(float[] r, float[] g, float[] b, float[] height,
            RampKey[] initial, int chroma, float radius = 38f / 255f, float heightPenalty = 0.02f)
        {
            RampKey[] keys = (RampKey[])initial.Clone();
            keys[0].time = 0f; keys[^1].time = 1f;
            int k = keys.Length;
            for (int pass = 0; pass < 8; pass++)
            {
                double[,] matrix = new double[k, k];
                double[,] rhs = new double[k, 3];
                for (int i = 0; i < r.Length; i++)
                {
                    float h = ProjectColour(r[i], g[i], b[i], height[i], keys, chroma, radius, heightPenalty);
                    int segment = 0;
                    while (segment + 2 < k && h > keys[segment + 1].time)
                    {
                        segment++;
                    }

                    float u = Math.Max(0f, Math.Min(1f, (h - keys[segment].time) /
                        Math.Max(1e-6f, keys[segment + 1].time - keys[segment].time)));
                    double a = 1 - u, weight = chroma == 0 ? 1 : 1 + Math.Min(4f, ChannelSpan(r[i], g[i], b[i]) * 15f);
                    matrix[segment, segment] += weight * a * a;
                    matrix[segment + 1, segment + 1] += weight * u * u;
                    matrix[segment, segment + 1] += weight * a * u;
                    matrix[segment + 1, segment] += weight * a * u;
                    rhs[segment, 0] += weight * a * r[i]; rhs[segment, 1] += weight * a * g[i]; rhs[segment, 2] += weight * a * b[i];
                    rhs[segment + 1, 0] += weight * u * r[i]; rhs[segment + 1, 1] += weight * u * g[i]; rhs[segment + 1, 2] += weight * u * b[i];
                }
                double regularizer = r.Length * (10.0 / (512 * 512));
                for (int j = 0; j < k; j++)
                {
                    matrix[j, j] += regularizer;
                    rhs[j, 0] += regularizer * keys[j].r; rhs[j, 1] += regularizer * keys[j].g; rhs[j, 2] += regularizer * keys[j].b;
                }
                for (int j = 0; j < k; j++)
                {
                    double pivot = matrix[j, j];
                    for (int c = j; c < k; c++)
                    {
                        matrix[j, c] /= pivot;
                    }

                    for (int c = 0; c < 3; c++)
                    {
                        rhs[j, c] /= pivot;
                    }

                    for (int row = j + 1; row < k; row++)
                    {
                        double scale = matrix[row, j];
                        for (int c = j; c < k; c++)
                        {
                            matrix[row, c] -= scale * matrix[j, c];
                        }

                        for (int c = 0; c < 3; c++)
                        {
                            rhs[row, c] -= scale * rhs[j, c];
                        }
                    }
                }
                for (int j = k - 1; j >= 0; j--)
                {
                    for (int c = 0; c < 3; c++)
                    {
                        for (int next = j + 1; next < k; next++)
                        {
                            rhs[j, c] -= matrix[j, next] * rhs[next, c];
                        }
                    }

                    keys[j].r = (float)Math.Max(0, Math.Min(1, rhs[j, 0]));
                    keys[j].g = (float)Math.Max(0, Math.Min(1, rhs[j, 1]));
                    keys[j].b = (float)Math.Max(0, Math.Min(1, rhs[j, 2]));
                }
            }
            return keys;
        }

        private static float ChannelSpan(float r, float g, float b)
        {
            return Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
        }

        private static double ColourLoss(float r, float g, float b, float cr, float cg, float cb, int chroma)
        {
            double dr = cr - r, dg = cg - g, db = cb - b;
            float sourceSpan = ChannelSpan(r, g, b);
            double excess = sourceSpan < 0.08f ? Math.Max(0f, ChannelSpan(cr, cg, cb) - sourceSpan - 0.035f) : 0;
            return (dr * dr) + (dg * dg) + (db * db) + (chroma * (((dr - dg) * (dr - dg)) + ((dg - db) * (dg - db)))) + (100 * excess * excess);
        }

        private static float ProjectColour(float r, float g, float b, float height, RampKey[] keys, int chroma, float radius = 38f / 255f, float heightPenalty = 0.02f)
        {
            if (radius < 1f && (height <= 0f || height >= 1f))
            {
                return height;
            }

            float lo = Math.Max(0f, height - radius), hi = Math.Min(1f, height + radius);
            float span = ChannelSpan(r, g, b), limit = span + 0.035f;
            double best = double.MaxValue;
            float result = height;
            for (int j = 0; j + 1 < keys.Length; j++)
            {
                RampKey a = keys[j], z = keys[j + 1];
                float dt = z.time - a.time;
                if (dt < 1e-6f || z.time < lo || a.time > hi)
                {
                    continue;
                }

                float vr = z.r - a.r, vg = z.g - a.g, vb = z.b - a.b;
                float mr = vr + (chroma * (vr - vg)), mg = vg + (chroma * ((2 * vg) - vr - vb)), mb = vb + (chroma * (vb - vg));
                double numerator = ((r - a.r) * mr) + ((g - a.g) * mg) + ((b - a.b) * mb) + (heightPenalty * dt * (height - a.time));
                double denominator = (vr * mr) + (vg * mg) + (vb * mb) + (heightPenalty * dt * dt) + 1e-12;
                float ul = Math.Max(0f, (lo - a.time) / dt), uh = Math.Min(1f, (hi - a.time) / dt);
                float u = (float)Math.Max(ul, Math.Min(uh, numerator / denominator));
                if (span < 0.08f)
                {
                    float gl = ul, gh = uh;
                    LimitNeutralInterval(a.r - a.g, vr - vg, limit, ref gl, ref gh);
                    LimitNeutralInterval(a.r - a.b, vr - vb, limit, ref gl, ref gh);
                    LimitNeutralInterval(a.g - a.b, vg - vb, limit, ref gl, ref gh);
                    if (gl <= gh)
                    {
                        u = Math.Max(gl, Math.Min(gh, u));
                    }
                }
                float t = a.time + (dt * u);
                double error = ColourLoss(r, g, b, a.r + (vr * u), a.g + (vg * u), a.b + (vb * u), chroma) + (heightPenalty * (t - height) * (t - height));
                if (error < best) { best = error; result = t; }
            }
            return result;
        }

        private static void LimitNeutralInterval(float intercept, float slope, float limit, ref float lo, ref float hi)
        {
            if (Math.Abs(slope) < 1e-8f) { if (Math.Abs(intercept) > limit) { lo = 2f; } return; }
            float a = (-limit - intercept) / slope, b = (limit - intercept) / slope;
            lo = Math.Max(lo, Math.Min(a, b)); hi = Math.Min(hi, Math.Max(a, b));
        }

        private static float[] BuildEncodedRamp(RampKey[] keys, bool fixedMode, bool srgbReadback)
        {
            float[] atlas = new float[128 * 3];
            for (int i = 0; i < 128; i++)
            {
                float t = i / 127f;
                int j = 0;
                while (j + 1 < keys.Length && keys[j + 1].time <= t)
                {
                    j++;
                }

                RampKey a = keys[j], b = keys[Math.Min(j + 1, keys.Length - 1)];
                float u = fixedMode ? (t <= a.time ? 0 : 1) : Math.Max(0f, Math.Min(1f, (t - a.time) / Math.Max(1e-6f, b.time - a.time)));
                atlas[i * 3] = a.r + ((b.r - a.r) * u); atlas[(i * 3) + 1] = a.g + ((b.g - a.g) * u); atlas[(i * 3) + 2] = a.b + ((b.b - a.b) * u);
            }
            float[] lookup = new float[256 * 3];
            for (int i = 0; i < 256; i++)
            {
                float t = Math.Max(0f, Math.Min(127f, (ReadRampScalar(i / 255f, srgbReadback) * 128f) - 0.5f));
                int j = Math.Min(126, (int)t);
                for (int c = 0; c < 3; c++)
                {
                    lookup[(i * 3) + c] = atlas[(j * 3) + c] + ((atlas[((j + 1) * 3) + c] - atlas[(j * 3) + c]) * (t - j));
                }
            }
            return lookup;
        }

        private static float[] ProjectEncodedScalars(float[] r, float[] g, float[] b, float[] height, float[] lookup, int chroma, bool srgbReadback)
        {
            float[] rampValues = new float[256];
            for (int h = 0; h < 256; h++)
            {
                rampValues[h] = ReadRampScalar(h / 255f, srgbReadback);
            }

            float[] result = new float[height.Length];
            for (int i = 0; i < height.Length; i++)
            {
                int origin = (int)Math.Round(Math.Max(0f, Math.Min(1f, height[i])) * 255f);
                float rampOrigin = rampValues[origin];
                float low = Math.Max(0f, rampOrigin - (38f / 255f)), high = Math.Min(1f, rampOrigin + (38f / 255f));
                int lo = origin is 0 or 255 ? origin : Math.Max(0, (int)Math.Floor((srgbReadback ? SrgbToLinear(low) : low) * 255f) - 1);
                int hi = origin is 0 or 255 ? origin : Math.Min(255, (int)Math.Ceiling((srgbReadback ? SrgbToLinear(high) : high) * 255f) + 1);
                int selected = origin;
                double best = double.MaxValue;
                for (int h = lo; h <= hi; h++)
                {
                    double delta = rampValues[h] - rampOrigin;
                    if (Math.Abs(delta) > (38.0 / 255) + 1e-6)
                    {
                        continue;
                    }

                    double error = ColourLoss(r[i], g[i], b[i], lookup[h * 3], lookup[(h * 3) + 1], lookup[(h * 3) + 2], chroma) + (0.02 * delta * delta);
                    if (error < best) { best = error; selected = h; }
                }
                result[i] = selected / 255f;
            }
            return result;
        }

        private static double ColourScore(float[] r, float[] g, float[] b, float[] height, float[] lookup,
            out double neutral, out double rgb)
        {
            double score = 0; neutral = 0; rgb = 0;
            for (int i = 0; i < height.Length; i++)
            {
                int h = (int)Math.Round(Math.Max(0f, Math.Min(1f, height[i])) * 255f) * 3;
                float cr = lookup[h], cg = lookup[h + 1], cb = lookup[h + 2];
                double dr = cr - r[i], dg = cg - g[i], db = cb - b[i];
                rgb += (dr * dr) + (dg * dg) + (db * db);
                float span = ChannelSpan(r[i], g[i], b[i]);
                if (span < 0.08f) { double excess = Math.Max(0f, ChannelSpan(cr, cg, cb) - span - 0.035f); neutral += excess * excess; }
                score += ColourLoss(r[i], g[i], b[i], cr, cg, cb, 4);
            }
            return score / Math.Max(1, height.Length);
        }

        private static Normalization AnalyzeFeature(
            float[] values,
            int n)
        {
            if (values == null ||
                values.Length != n ||
                n == 0)
            {
                return default;
            }

            double sum = 0.0;
            double sq = 0.0;

            for (int i = 0; i < n; i++)
            {
                double v = values[i];
                sum += v;
                sq += v * v;
            }

            double mean = sum / n;
            double variance =
                Math.Max(
                    0.0,
                    (sq / n) -
                    (mean * mean));

            double std =
                Math.Sqrt(variance);
            return std < 0.0125
                ? new Normalization
                {
                    mean = (float)mean,
                    invStd = 0f,
                    active = false
                }
                : new Normalization
                {
                    mean = (float)mean,
                    invStd = (float)(1.0 / std),
                    active = true
                };
        }

        private static float StandardizedFeature(
            float[] values,
            int index,
            Normalization norm,
            float weight)
        {
            if (!norm.active ||
                values == null ||
                index < 0 ||
                index >= values.Length)
            {
                return 0f;
            }

            float z =
                (values[index] - norm.mean) *
                norm.invStd;

            if (z < -2.5f)
            {
                z = -2.5f;
            }
            else if (z > 2.5f)
            {
                z = 2.5f;
            }

            return z * weight;
        }

        private static float[] RemapScalar(
            float[] lab,
            float[] scalar,
            FeatureInput features,
            int maxClusters,
            out int clusterCount,
            out int[] materialLabels)
        {
            int n = scalar.Length;

            float[] output =
                (float[])scalar.Clone();

            materialLabels =
                new int[n];

            clusterCount = 1;

            float[] normalRelief =
                features?.normalRelief;

            float[] normalSlope =
                features?.normalSlope;

            float[] ao =
                features?.ao;

            float[] smoothness =
                features?.smoothness;

            float[] metallic =
                features?.metallic;

            float[] emissive =
                features?.emissive;

            Normalization reliefNorm =
                AnalyzeFeature(normalRelief, n);

            Normalization slopeNorm =
                AnalyzeFeature(normalSlope, n);

            Normalization aoNorm =
                AnalyzeFeature(ao, n);

            Normalization smoothNorm =
                AnalyzeFeature(smoothness, n);

            Normalization metalNorm =
                AnalyzeFeature(metallic, n);

            Normalization emissiveNorm =
                AnalyzeFeature(emissive, n);
            float[] fullFeat =
                new float[n * FeatureDims];

            for (int i = 0; i < n; i++)
            {
                int f = i * FeatureDims;

                fullFeat[f] =
                    lab[i * 3];

                fullFeat[f + 1] =
                    lab[(i * 3) + 1];

                fullFeat[f + 2] =
                    lab[(i * 3) + 2];

                fullFeat[f + HeightDim] =
                    scalar[i] *
                    HeightWeight;

                fullFeat[f + NormalReliefDim] =
                    StandardizedFeature(
                        normalRelief,
                        i,
                        reliefNorm,
                        NormalReliefWeight * (features?.normalInfluence ?? 1f));

                fullFeat[f + NormalSlopeDim] =
                    StandardizedFeature(
                        normalSlope,
                        i,
                        slopeNorm,
                        NormalSlopeWeight * (features?.normalInfluence ?? 1f));

                fullFeat[f + AoDim] =
                    StandardizedFeature(
                        ao,
                        i,
                        aoNorm,
                        AoWeight * (features?.aoInfluence ?? 1f));

                fullFeat[f + SmoothnessDim] =
                    StandardizedFeature(
                        smoothness,
                        i,
                        smoothNorm,
                        SmoothnessWeight * (features?.smoothnessInfluence ?? 1f));

                fullFeat[f + MetallicDim] =
                    StandardizedFeature(
                        metallic,
                        i,
                        metalNorm,
                        MetallicWeight * (features?.metallicInfluence ?? 1f));

                fullFeat[f + EmissiveDim] =
                    StandardizedFeature(
                        emissive,
                        i,
                        emissiveNorm,
                        EmissiveWeight * (features?.emissiveInfluence ?? 1f));
            }

            int stride =
                Math.Max(
                    1,
                    n / MaxSamples);

            int m =
                n / stride;

            int[] sampleIdx =
                new int[m];

            uint rng =
                2463534242u;

            for (int i = 0; i < m; i++)
            {
                rng ^= rng << 13;
                rng ^= rng >> 17;
                rng ^= rng << 5;

                int jitter =
                    stride > 1
                        ? (int)(rng % (uint)stride)
                        : 0;

                sampleIdx[i] =
                    Math.Min(
                        n - 1,
                        (i * stride) + jitter);
            }

            float[] feat =
                new float[m * FeatureDims];

            for (int i = 0; i < m; i++)
            {
                int src =
                    sampleIdx[i] *
                    FeatureDims;

                int dst =
                    i *
                    FeatureDims;

                for (int d = 0;
                     d < FeatureDims;
                     d++)
                {
                    feat[dst + d] =
                        fullFeat[src + d];
                }
            }

            int[] assign =
                new int[m];

            List<Cluster> clusters =
                BisectingKMeans(
                    feat,
                    m,
                    InitialClusters,
                    assign);

            LloydRefine(
                feat,
                m,
                assign,
                clusters,
                6);

            MergeClusters(
                m,
                assign,
                clusters,
                maxClusters);

            Relabel(
                assign,
                clusters);

            int k =
                clusters.Count;

            clusterCount = k;

            if (k < 2)
            {
                return output;
            }

            double[] mu =
                new double[k];

            double[] sq =
                new double[k];

            double[] meanRelief =
                new double[k];

            double[] meanAo =
                new double[k];

            double[] meanL =
                new double[k];

            double[] meanChroma =
                new double[k];

            int[] cnt =
                new int[k];

            for (int i = 0; i < m; i++)
            {
                int pixel =
                    sampleIdx[i];

                int c =
                    assign[i];

                double h =
                    scalar[pixel];

                mu[c] += h;
                sq[c] += h * h;
                cnt[c]++;

                meanL[c] +=
                    lab[pixel * 3];

                double aa =
                    lab[(pixel * 3) + 1];

                double bb =
                    lab[(pixel * 3) + 2];

                meanChroma[c] +=
                    Math.Sqrt(
                        (aa * aa) +
                        (bb * bb));

                if (reliefNorm.active)
                {
                    meanRelief[c] +=
                        normalRelief[pixel];
                }

                if (aoNorm.active)
                {
                    meanAo[c] +=
                        ao[pixel];
                }
            }

            double[] sigma =
                new double[k];

            double[] orderMetric =
                new double[k];

            double globalL = 0.0;

            for (int i = 0; i < n; i++)
            {
                globalL += lab[i * 3];
            }

            globalL /= Math.Max(1, n);

            for (int c = 0; c < k; c++)
            {
                if (cnt[c] > 0)
                {
                    mu[c] /=
                        cnt[c];

                    meanL[c] /=
                        cnt[c];

                    meanChroma[c] /=
                        cnt[c];

                    if (reliefNorm.active)
                    {
                        meanRelief[c] /=
                            cnt[c];
                    }

                    if (aoNorm.active)
                    {
                        meanAo[c] /=
                            cnt[c];
                    }

                    double variance =
                        (sq[c] / cnt[c]) -
                        (mu[c] * mu[c]);

                    sigma[c] =
                        Math.Max(
                            MinSigma,
                            Math.Sqrt(
                                Math.Max(
                                    0.0,
                                    variance)));
                }
                else
                {
                    sigma[c] =
                        MinSigma;
                }
                double cue = 0.0;

                if (reliefNorm.active)
                {
                    cue +=
                        (meanRelief[c] -
                         reliefNorm.mean) *
                        0.055;
                }

                if (aoNorm.active)
                {
                    cue +=
                        (meanAo[c] -
                         aoNorm.mean) *
                        0.020;
                }

                if (!reliefNorm.active)
                {
                    cue +=
                        (meanL[c] -
                         globalL) *
                        0.010;
                }

                orderMetric[c] =
                    mu[c] + cue;
            }

            int[] order =
                new int[k];

            for (int c = 0; c < k; c++)
            {
                order[c] = c;
            }

            Array.Sort(
                order,
                (a, b) =>
                    orderMetric[a]
                    .CompareTo(
                        orderMetric[b]));

            double[] sMu =
                new double[k];

            double[] sSigma =
                new double[k];

            double[] sWeight =
                new double[k];

            for (int i = 0; i < k; i++)
            {
                sMu[i] =
                    mu[order[i]];

                sSigma[i] =
                    sigma[order[i]];

                sWeight[i] =
                    cnt[order[i]];
            }

            double[] cum =
                new double[k];

            double[] y =
                new double[k];

            double[] pairDistinct =
                new double[k];

            for (int i = 0; i < k; i++)
            {
                double distinct =
                    i == 0
                        ? 0.0
                        : MaterialDistinct01(
                            clusters[order[i - 1]],
                            clusters[order[i]]);

                pairDistinct[i] =
                    distinct;

                double need =
                    i == 0
                        ? 0.0
                        : (SeparationZ *
                           (sSigma[i - 1] +
                            sSigma[i])) +
                          SeparationGap +
                          (distinct *
                           DistinctSeparationBonus);

                cum[i] =
                    (i == 0
                        ? 0.0
                        : cum[i - 1]) +
                    need;

                y[i] =
                    sMu[i] -
                    cum[i];
            }

            double[] x =
                IsotonicFit(
                    y,
                    sWeight);

            double[] delta =
                new double[k];

            double maxShift =
                0.0;

            for (int i = 0; i < k; i++)
            {
                double requested =
                    x[i] + cum[i] -
                    sMu[i];
                double neighbourDistinct =
                    pairDistinct[i];

                if (i + 1 < k)
                {
                    neighbourDistinct =
                        Math.Max(
                            neighbourDistinct,
                            pairDistinct[i + 1]);
                }

                double shiftCap =
                    BaseMaxClusterShift +
                    ((DistinctMaxClusterShift -
                      BaseMaxClusterShift) *
                     neighbourDistinct);

                requested =
                    Math.Max(
                        -shiftCap,
                        Math.Min(
                            shiftCap,
                            requested));

                delta[i] =
                    requested;

                maxShift =
                    Math.Max(
                        maxShift,
                        Math.Abs(
                            requested));
            }

            float[] cen =
                new float[k * FeatureDims];

            float[] dl =
                new float[k];

            for (int i = 0; i < k; i++)
            {
                int c =
                    order[i];

                for (int d = 0;
                     d < FeatureDims;
                     d++)
                {
                    cen[
                        (i * FeatureDims) +
                        d] =
                        (float)clusters[c]
                        .centroid[d];
                }

                dl[i] =
                    (float)delta[i];
            }
            float[] hardD2 =
                new float[k];

            for (int i = 0; i < n; i++)
            {
                int f =
                    i * FeatureDims;

                int nearest =
                    0;

                float nearestDist =
                    float.MaxValue;

                for (int c = 0; c < k; c++)
                {
                    int cf =
                        c * FeatureDims;

                    float dist2 =
                        0f;

                    for (int d = 0;
                         d < FeatureDims;
                         d++)
                    {
                        float diff =
                            fullFeat[f + d] -
                            cen[cf + d];

                        dist2 +=
                            diff * diff;
                    }

                    hardD2[c] =
                        dist2;

                    if (dist2 <
                        nearestDist)
                    {
                        nearestDist =
                            dist2;

                        nearest =
                            c;
                    }
                }

                materialLabels[i] =
                    nearest;
            }

            if (maxShift < 0.0015)
            {
                DeoverlapScalarMaterialFamilies(
                    output,
                    materialLabels,
                    cen,
                    sWeight,
                    k);

                return output;
            }

            double origLo =
                double.MaxValue;

            double origHi =
                double.MinValue;

            double newLo =
                double.MaxValue;

            double newHi =
                double.MinValue;

            for (int i = 0; i < k; i++)
            {
                origLo =
                    Math.Min(
                        origLo,
                        sMu[i] -
                        (1.5 *
                         sSigma[i]));

                origHi =
                    Math.Max(
                        origHi,
                        sMu[i] +
                        (1.5 *
                         sSigma[i]));

                newLo =
                    Math.Min(
                        newLo,
                        sMu[i] +
                        delta[i] -
                        (1.5 *
                         sSigma[i]));

                newHi =
                    Math.Max(
                        newHi,
                        sMu[i] +
                        delta[i] +
                        (1.5 *
                         sSigma[i]));
            }

            double lo0 =
                Math.Min(
                    0.0,
                    origLo);

            double hi0 =
                Math.Max(
                    1.0,
                    origHi);

            bool rescale =
                newLo < lo0 - 1e-4 ||
                newHi > hi0 + 1e-4;

            double scale =
                1.0;

            if (rescale)
            {
                scale =
                    (hi0 - lo0) /
                    Math.Max(
                        1e-4,
                        newHi - newLo);
            }

            float tau2 =
                2f *
                MembershipTau *
                MembershipTau;

            float[] d2s =
                new float[k];

            for (int i = 0; i < n; i++)
            {
                int f =
                    i * FeatureDims;

                float dmin =
                    float.MaxValue;

                for (int c = 0; c < k; c++)
                {
                    float dist2 = 0f;
                    int cf =
                        c * FeatureDims;

                    for (int d = 0;
                         d < FeatureDims;
                         d++)
                    {
                        float diff =
                            fullFeat[f + d] -
                            cen[cf + d];

                        dist2 +=
                            diff * diff;
                    }

                    d2s[c] =
                        dist2;

                    if (dist2 < dmin)
                    {
                        dmin =
                            dist2;
                    }
                }

                float wsum = 0f;
                float dsum = 0f;

                for (int c = 0; c < k; c++)
                {
                    float w =
                        (float)Math.Exp(
                            -(d2s[c] -
                              dmin) /
                            tau2);

                    wsum += w;
                    dsum +=
                        w *
                        dl[c];
                }

                double sp =
                    scalar[i] +
                    (dsum /
                     Math.Max(
                         1e-6f,
                         wsum));

                if (rescale)
                {
                    sp =
                        lo0 +
                        ((sp - newLo) *
                         scale);
                }

                output[i] =
                    (float)Math.Max(
                        0.0,
                        Math.Min(
                            1.0,
                            sp));
            }

            DeoverlapScalarMaterialFamilies(
                output,
                materialLabels,
                cen,
                sWeight,
                k);

            return output;
        }

        private sealed class ScalarMaterialFamily
        {
            public readonly List<int> clusters =
                new();

            public readonly double[] centroid =
                new double[FeatureDims];

            public readonly List<float> values =
                new();

            public double centroidWeight;
            public int pixelCount;
            public float meanScalar;
            public float lowScalar;
            public float highScalar;
            public float offset;
        }

        private static double MaterialDistanceSquared(
            float[] centres,
            int clusterIndex,
            ScalarMaterialFamily family)
        {
            double sum = 0.0;
            int clusterBase =
                clusterIndex *
                FeatureDims;

            for (int d = 0;
                 d < FeatureDims;
                 d++)
            {
                if (d == HeightDim)
                {
                    continue;
                }

                double diff =
                    centres[clusterBase + d] -
                    family.centroid[d];

                sum +=
                    diff * diff;
            }

            return sum;
        }

        private static void AddClusterToScalarFamily(
            ScalarMaterialFamily family,
            float[] centres,
            int clusterIndex,
            double weight)
        {
            weight =
                Math.Max(
                    1.0,
                    weight);

            double total =
                family.centroidWeight +
                weight;

            int clusterBase =
                clusterIndex *
                FeatureDims;

            for (int d = 0;
                 d < FeatureDims;
                 d++)
            {
                family.centroid[d] =
                    ((family.centroid[d] *
                      family.centroidWeight) +
                     (centres[clusterBase + d] *
                      weight)) /
                    total;
            }

            family.centroidWeight =
                total;

            family.clusters.Add(
                clusterIndex);
        }

        private static void RefreshScalarFamilyStats(
            ScalarMaterialFamily family)
        {
            family.pixelCount =
                family.values.Count;

            if (family.pixelCount == 0)
            {
                family.meanScalar = 0.5f;
                family.lowScalar = 0.5f;
                family.highScalar = 0.5f;
                return;
            }

            family.values.Sort();

            double sum = 0.0;

            for (int i = 0;
                 i < family.values.Count;
                 i++)
            {
                sum +=
                    family.values[i];
            }

            family.meanScalar =
                (float)(sum /
                        family.values.Count);

            int lowIndex =
                Math.Max(
                    0,
                    Math.Min(
                        family.values.Count - 1,
                        (int)Math.Round(
                            ScalarFamilyQuantile *
                            (family.values.Count -
                             1))));

            int highIndex =
                Math.Max(
                    0,
                    Math.Min(
                        family.values.Count - 1,
                        (int)Math.Round(
                            (1.0 -
                             ScalarFamilyQuantile) *
                            (family.values.Count -
                             1))));

            family.lowScalar =
                family.values[lowIndex];

            family.highScalar =
                family.values[highIndex];
        }

        private static void DeoverlapScalarMaterialFamilies(
            float[] scalar,
            int[] materialLabels,
            float[] orderedClusterCentres,
            double[] orderedClusterWeights,
            int clusterCount)
        {
            if (scalar == null ||
                materialLabels == null ||
                scalar.Length != materialLabels.Length ||
                orderedClusterCentres == null ||
                orderedClusterCentres.Length <
                    clusterCount * FeatureDims ||
                clusterCount < 2)
            {
                return;
            }

            List<int> clusterOrder =
                new(clusterCount);

            for (int c = 0;
                 c < clusterCount;
                 c++)
            {
                clusterOrder.Add(c);
            }
            clusterOrder.Sort(
                (a, b) =>
                {
                    double wa =
                        orderedClusterWeights != null &&
                        a < orderedClusterWeights.Length
                            ? orderedClusterWeights[a]
                            : 1.0;

                    double wb =
                        orderedClusterWeights != null &&
                        b < orderedClusterWeights.Length
                            ? orderedClusterWeights[b]
                            : 1.0;

                    return wb.CompareTo(wa);
                });

            List<ScalarMaterialFamily> families =
                new();

            double mergeDistance2 =
                ScalarFamilyMergeDistance *
                ScalarFamilyMergeDistance;

            foreach (int cluster in clusterOrder)
            {
                int bestFamily =
                    -1;

                double bestDistance =
                    double.MaxValue;

                for (int f = 0;
                     f < families.Count;
                     f++)
                {
                    double distance =
                        MaterialDistanceSquared(
                            orderedClusterCentres,
                            cluster,
                            families[f]);

                    if (distance <
                        bestDistance)
                    {
                        bestDistance =
                            distance;

                        bestFamily =
                            f;
                    }
                }

                double weight =
                    orderedClusterWeights != null &&
                    cluster <
                        orderedClusterWeights.Length
                        ? orderedClusterWeights[cluster]
                        : 1.0;

                if (bestFamily >= 0 &&
                    bestDistance <=
                        mergeDistance2)
                {
                    AddClusterToScalarFamily(
                        families[bestFamily],
                        orderedClusterCentres,
                        cluster,
                        weight);
                }
                else
                {
                    ScalarMaterialFamily family =
                        new();

                    AddClusterToScalarFamily(
                        family,
                        orderedClusterCentres,
                        cluster,
                        weight);

                    families.Add(
                        family);
                }
            }

            if (families.Count < 2)
            {
                return;
            }

            int[] clusterToFamily =
                new int[clusterCount];

            Array.Fill(
                clusterToFamily,
                -1);

            for (int f = 0;
                 f < families.Count;
                 f++)
            {
                foreach (int cluster in
                         families[f].clusters)
                {
                    clusterToFamily[cluster] =
                        f;
                }
            }

            for (int i = 0;
                 i < scalar.Length;
                 i++)
            {
                int cluster =
                    materialLabels[i];

                if (cluster < 0 ||
                    cluster >= clusterToFamily.Length)
                {
                    continue;
                }

                int family =
                    clusterToFamily[cluster];

                if (family < 0 ||
                    family >= families.Count)
                {
                    continue;
                }

                families[family]
                    .values
                    .Add(
                        scalar[i]);
            }

            for (int f = families.Count - 1;
                 f >= 0;
                 f--)
            {
                if (families[f].values.Count == 0)
                {
                    families.RemoveAt(f);
                    continue;
                }

                RefreshScalarFamilyStats(
                    families[f]);
            }

            if (families.Count < 2)
            {
                return;
            }
            families.Sort(
                (a, b) =>
                    a.meanScalar
                    .CompareTo(
                        b.meanScalar));

            for (int pass = 0;
                 pass <
                 ScalarFamilySeparationPasses;
                 pass++)
            {
                bool changed =
                    false;

                for (int f = 0;
                     f + 1 <
                     families.Count;
                     f++)
                {
                    ScalarMaterialFamily lower =
                        families[f];

                    ScalarMaterialFamily upper =
                        families[f + 1];

                    float lowerHigh =
                        lower.highScalar +
                        lower.offset;

                    float upperLow =
                        upper.lowScalar +
                        upper.offset;

                    float required =
                        lowerHigh +
                         ScalarFamilyGap -
                        upperLow;

                    if (required <= 0f)
                    {
                        continue;
                    }

                    int lowerCount =
                        Math.Max(
                            1,
                            lower.pixelCount);

                    int upperCount =
                        Math.Max(
                            1,
                            upper.pixelCount);

                    float totalCount =
                        lowerCount +
                        upperCount;
                    float desiredLowerMove =
                        required *
                        (upperCount /
                         totalCount);

                    float desiredUpperMove =
                        required *
                        (lowerCount /
                         totalCount);

                    float lowerRoom =
                        Math.Min(
                            ScalarFamilyMaxAdditionalShift +
                            lower.offset,
                            Math.Max(
                                0f,
                                lower.lowScalar +
                                lower.offset));

                    float upperRoom =
                        Math.Min(
                            ScalarFamilyMaxAdditionalShift -
                            upper.offset,
                            Math.Max(
                                0f,
                                1f -
                                (upper.highScalar +
                                 upper.offset)));

                    float lowerMove =
                        Math.Min(
                            desiredLowerMove,
                            Math.Max(
                                0f,
                                lowerRoom));

                    float upperMove =
                        Math.Min(
                            desiredUpperMove,
                            Math.Max(
                                0f,
                                upperRoom));

                    float unresolved =
                        required -
                        lowerMove -
                        upperMove;

                    if (unresolved > 0f)
                    {
                        float extraUpper =
                            Math.Min(
                                unresolved,
                                Math.Max(
                                    0f,
                                    upperRoom -
                                    upperMove));

                        upperMove +=
                            extraUpper;

                        unresolved -=
                            extraUpper;
                    }

                    if (unresolved > 0f)
                    {
                        float extraLower =
                            Math.Min(
                                unresolved,
                                Math.Max(
                                    0f,
                                    lowerRoom -
                                    lowerMove));

                        lowerMove +=
                            extraLower;
                    }

                    if (lowerMove <= 1e-6f &&
                        upperMove <= 1e-6f)
                    {
                        continue;
                    }

                    lower.offset -=
                        lowerMove;

                    upper.offset +=
                        upperMove;

                    changed =
                        true;
                }

                if (!changed)
                {
                    break;
                }
            }
            Array.Fill(
                clusterToFamily,
                -1);

            for (int f = 0;
                 f < families.Count;
                 f++)
            {
                foreach (int cluster in
                         families[f].clusters)
                {
                    clusterToFamily[cluster] =
                        f;
                }
            }

            for (int i = 0;
                 i < scalar.Length;
                 i++)
            {
                int cluster =
                    materialLabels[i];

                if (cluster < 0 ||
                    cluster >= clusterToFamily.Length)
                {
                    continue;
                }

                int family =
                    clusterToFamily[cluster];

                if (family < 0 ||
                    family >= families.Count)
                {
                    continue;
                }

                scalar[i] =
                    Math.Max(
                        0f,
                        Math.Min(
                            1f,
                            scalar[i] +
                            families[family].offset));
            }
        }

        private static List<Cluster> BisectingKMeans(float[] feat, int m, int maxK, int[] assign)
        {
            List<Cluster> clusters = new() { new Cluster() };
            RecomputeCentroids(feat, m, assign, clusters);

            while (clusters.Count < maxK)
            {
                double[] sse = new double[clusters.Count];
                for (int i = 0; i < m; i++)
                {
                    Cluster cl = clusters[assign[i]];
                    for (int d = 0; d < FeatureDims; d++)
                    {
                        double diff = feat[(i * FeatureDims) + d] - cl.centroid[d];
                        sse[assign[i]] += diff * diff;
                    }
                }

                int best = -1;
                double bestSse = 1e-6;
                for (int c = 0; c < clusters.Count; c++)
                {
                    if (!clusters[c].unsplittable && clusters[c].count >= 16 && sse[c] > bestSse)
                    {
                        best = c;
                        bestSse = sse[c];
                    }
                }

                if (best < 0)
                {
                    break;
                }

                if (!SplitCluster(feat, m, assign, clusters, best))
                {
                    clusters[best].unsplittable = true;
                }
            }

            return clusters;
        }

        private static bool SplitCluster(float[] feat, int m, int[] assign, List<Cluster> clusters, int target)
        {
            List<int> members = new();
            for (int i = 0; i < m; i++)
            {
                if (assign[i] == target)
                {
                    members.Add(i);
                }
            }

            if (members.Count < 2)
            {
                return false;
            }

            double[] mean = clusters[target].centroid;
            double[] cov = new double[FeatureDims * FeatureDims];
            foreach (int idx in members)
            {
                for (int a = 0; a < FeatureDims; a++)
                {
                    double da = feat[(idx * FeatureDims) + a] - mean[a];
                    for (int b = 0; b < FeatureDims; b++)
                    {
                        cov[(a * FeatureDims) + b] += da * (feat[(idx * FeatureDims) + b] - mean[b]);
                    }
                }
            }

            int startDim = 0;
            for (int a = 1; a < FeatureDims; a++)
            {
                if (cov[(a * FeatureDims) + a] > cov[(startDim * FeatureDims) + startDim])
                {
                    startDim = a;
                }
            }

            double[] axis = new double[FeatureDims];
            axis[startDim] = 1.0;
            for (int it = 0; it < 24; it++)
            {
                double[] next = new double[FeatureDims];
                for (int a = 0; a < FeatureDims; a++)
                {
                    for (int b = 0; b < FeatureDims; b++)
                    {
                        next[a] += cov[(a * FeatureDims) + b] * axis[b];
                    }
                }

                double lenSqr = 0.0;
                for (int a = 0; a < FeatureDims; a++)
                {
                    lenSqr += next[a] * next[a];
                }

                double len = Math.Sqrt(lenSqr);
                if (len < 1e-12)
                {
                    break;
                }

                for (int a = 0; a < FeatureDims; a++)
                {
                    axis[a] = next[a] / len;
                }
            }

            int newId = clusters.Count;
            int above = 0;
            foreach (int idx in members)
            {
                double p = 0.0;
                for (int a = 0; a < FeatureDims; a++)
                {
                    p += (feat[(idx * FeatureDims) + a] - mean[a]) * axis[a];
                }

                if (p > 0.0)
                {
                    above++;
                }
            }

            if (above == 0 || above == members.Count)
            {
                return false;
            }

            foreach (int idx in members)
            {
                double p = 0.0;
                for (int a = 0; a < FeatureDims; a++)
                {
                    p += (feat[(idx * FeatureDims) + a] - mean[a]) * axis[a];
                }

                if (p > 0.0)
                {
                    assign[idx] = newId;
                }
            }

            clusters.Add(new Cluster());

            for (int it = 0; it < 6; it++)
            {
                double[] cA = new double[FeatureDims];
                double[] cB = new double[FeatureDims];
                int nA = 0;
                int nB = 0;
                foreach (int idx in members)
                {
                    bool isB = assign[idx] == newId;
                    for (int a = 0; a < FeatureDims; a++)
                    {
                        if (isB)
                        {
                            cB[a] += feat[(idx * FeatureDims) + a];
                        }
                        else
                        {
                            cA[a] += feat[(idx * FeatureDims) + a];
                        }
                    }

                    if (isB)
                    {
                        nB++;
                    }
                    else
                    {
                        nA++;
                    }
                }

                if (nA == 0 || nB == 0)
                {
                    break;
                }

                for (int a = 0; a < FeatureDims; a++)
                {
                    cA[a] /= nA;
                    cB[a] /= nB;
                }

                bool changed = false;
                foreach (int idx in members)
                {
                    double dA = 0.0;
                    double dB = 0.0;
                    for (int a = 0; a < FeatureDims; a++)
                    {
                        double vA = feat[(idx * FeatureDims) + a] - cA[a];
                        double vB = feat[(idx * FeatureDims) + a] - cB[a];
                        dA += vA * vA;
                        dB += vB * vB;
                    }

                    int want = dB < dA ? newId : target;
                    if (assign[idx] != want)
                    {
                        assign[idx] = want;
                        changed = true;
                    }
                }

                if (!changed)
                {
                    break;
                }
            }

            RecomputeCentroids(feat, m, assign, clusters);
            return clusters[target].count != 0 && clusters[newId].count != 0;
        }

        private static void RecomputeCentroids(float[] feat, int m, int[] assign, List<Cluster> clusters)
        {
            int k = clusters.Count;
            double[] sums = new double[k * FeatureDims];
            int[] counts = new int[k];
            for (int i = 0; i < m; i++)
            {
                int c = assign[i];
                counts[c]++;
                for (int d = 0; d < FeatureDims; d++)
                {
                    sums[(c * FeatureDims) + d] += feat[(i * FeatureDims) + d];
                }
            }

            for (int c = 0; c < k; c++)
            {
                clusters[c].count = counts[c];
                if (counts[c] > 0)
                {
                    for (int d = 0; d < FeatureDims; d++)
                    {
                        clusters[c].centroid[d] = sums[(c * FeatureDims) + d] / counts[c];
                    }
                }
            }
        }

        private static void LloydRefine(float[] feat, int m, int[] assign, List<Cluster> clusters, int iterations)
        {
            for (int it = 0; it < iterations; it++)
            {
                bool changed = false;
                for (int i = 0; i < m; i++)
                {
                    int best = assign[i];
                    double bestDist = double.MaxValue;
                    for (int c = 0; c < clusters.Count; c++)
                    {
                        if (!clusters[c].alive || clusters[c].count == 0)
                        {
                            continue;
                        }

                        double dist = 0.0;
                        for (int d = 0; d < FeatureDims; d++)
                        {
                            double diff = feat[(i * FeatureDims) + d] - clusters[c].centroid[d];
                            dist += diff * diff;
                        }

                        if (dist < bestDist)
                        {
                            bestDist = dist;
                            best = c;
                        }
                    }

                    if (best != assign[i])
                    {
                        assign[i] = best;
                        changed = true;
                    }
                }

                RecomputeCentroids(feat, m, assign, clusters);
                if (!changed)
                {
                    break;
                }
            }
        }

        private static double Dist2(Cluster a, Cluster b)
        {
            double s = 0.0;
            for (int d = 0; d < FeatureDims; d++)
            {
                double diff = a.centroid[d] - b.centroid[d];
                s += diff * diff;
            }
            return s;
        }

        private static void MergeInto(int m, int[] assign, List<Cluster> clusters, int keep, int drop)
        {
            Cluster a = clusters[keep];
            Cluster b = clusters[drop];
            int total = a.count + b.count;
            if (total > 0)
            {
                for (int d = 0; d < FeatureDims; d++)
                {
                    a.centroid[d] = ((a.centroid[d] * a.count) + (b.centroid[d] * b.count)) / total;
                }
            }

            a.count = total;
            b.alive = false;
            b.count = 0;
            for (int i = 0; i < m; i++)
            {
                if (assign[i] == drop)
                {
                    assign[i] = keep;
                }
            }
        }

        private static double MaterialDist2(
            Cluster a,
            Cluster b)
        {
            double sum = 0.0;

            for (int d = 0;
                 d < FeatureDims;
                 d++)
            {
                if (d == HeightDim)
                {
                    continue;
                }

                double diff =
                    a.centroid[d] -
                    b.centroid[d];

                sum +=
                    diff * diff;
            }

            return sum;
        }

        private static double MaterialDistinct01(
            Cluster a,
            Cluster b)
        {
            double distance =
                Math.Sqrt(
                    MaterialDist2(
                        a,
                        b));

            double span =
                Math.Max(
                    1e-6,
                    MaterialDistinctFull -
                    MaterialDistinctStart);

            return Math.Max(
                0.0,
                Math.Min(
                    1.0,
                    (distance -
                     MaterialDistinctStart) /
                    span));
        }

        private static void MergeClusters(int m, int[] assign, List<Cluster> clusters, int maxClusters)
        {
            while (true)
            {
                List<int> alive = new();
                for (int c = 0; c < clusters.Count; c++)
                {
                    if (clusters[c].alive && clusters[c].count > 0)
                    {
                        alive.Add(c);
                    }
                }

                if (alive.Count <= 1)
                {
                    return;
                }
                int tiny = -1;
                int tinyNearest = -1;
                for (int i = 0; i < alive.Count; i++)
                {
                    int c = alive[i];

                    if (clusters[c].count >=
                        MinClusterFraction * m)
                    {
                        continue;
                    }

                    int nearest = -1;
                    double nearestMaterialDist =
                        double.MaxValue;

                    foreach (int other in alive)
                    {
                        if (other == c)
                        {
                            continue;
                        }

                        double dd =
                            MaterialDist2(
                                clusters[c],
                                clusters[other]);

                        if (dd <
                            nearestMaterialDist)
                        {
                            nearestMaterialDist = dd;
                            nearest = other;
                        }
                    }

                    if (nearest >= 0 &&
                        nearestMaterialDist <
                        TinyClusterMergeDistance *
                        TinyClusterMergeDistance &&
                        (tiny < 0 ||
                         clusters[c].count <
                         clusters[tiny].count))
                    {
                        tiny = c;
                        tinyNearest = nearest;
                    }
                }

                if (tiny >= 0 &&
                    tinyNearest >= 0)
                {
                    MergeInto(
                        m,
                        assign,
                        clusters,
                        tinyNearest,
                        tiny);

                    continue;
                }

                int bestA = -1;
                int bestB = -1;
                double bestCost = double.MaxValue;
                int closeA = -1;
                int closeB = -1;
                double closeDist = double.MaxValue;
                for (int i = 0; i < alive.Count; i++)
                {
                    for (int j = i + 1; j < alive.Count; j++)
                    {
                        Cluster ca = clusters[alive[i]];
                        Cluster cb = clusters[alive[j]];
                        double dd = Dist2(ca, cb);
                        double materialDistinct =
                            MaterialDistinct01(
                                ca,
                                cb);

                        double fa = (double)ca.count / m;
                        double fb = (double)cb.count / m;
                        double preservePenalty =
                            1.0 +
                            (materialDistinct *
                             materialDistinct *
                             8.0);

                        double cost =
                            Math.Sqrt(
                                fa * fb /
                                (fa + fb)) *
                            dd *
                            preservePenalty;
                        if (cost < bestCost)
                        {
                            bestCost = cost;
                            bestA = alive[i];
                            bestB = alive[j];
                        }

                        if (dd < closeDist)
                        {
                            closeDist = dd;
                            closeA = alive[i];
                            closeB = alive[j];
                        }
                    }
                }

                if (alive.Count > maxClusters)
                {
                    MergeInto(m, assign, clusters, bestA, bestB);
                }
                else if (closeDist < MergeFloor * MergeFloor)
                {
                    MergeInto(m, assign, clusters, closeA, closeB);
                }
                else
                {
                    return;
                }
            }
        }

        private static void Relabel(int[] assign, List<Cluster> clusters)
        {
            int[] map = new int[clusters.Count];
            List<Cluster> kept = new();
            for (int c = 0; c < clusters.Count; c++)
            {
                if (clusters[c].alive && clusters[c].count > 0)
                {
                    map[c] = kept.Count;
                    kept.Add(clusters[c]);
                }
                else
                {
                    map[c] = -1;
                }
            }

            for (int i = 0; i < assign.Length; i++)
            {
                assign[i] = Math.Max(0, map[assign[i]]);
            }

            clusters.Clear();
            clusters.AddRange(kept);
        }

        private static double[] IsotonicFit(double[] y, double[] w)
        {
            int n = y.Length;
            double[] value = new double[n];
            double[] weight = new double[n];
            int[] len = new int[n];
            int blocks = 0;

            for (int i = 0; i < n; i++)
            {
                value[blocks] = y[i];
                weight[blocks] = Math.Max(1e-9, w[i]);
                len[blocks] = 1;
                blocks++;

                while (blocks > 1 && value[blocks - 2] > value[blocks - 1])
                {
                    double tw = weight[blocks - 2] + weight[blocks - 1];
                    value[blocks - 2] = ((value[blocks - 2] * weight[blocks - 2]) + (value[blocks - 1] * weight[blocks - 1])) / tw;
                    weight[blocks - 2] = tw;
                    len[blocks - 2] += len[blocks - 1];
                    blocks--;
                }
            }

            double[] result = new double[n];
            int p = 0;
            for (int b = 0; b < blocks; b++)
            {
                for (int j = 0; j < len[b]; j++)
                {
                    result[p++] = value[b];
                }
            }

            return result;
        }

        private static double LabDistanceSquared(
            double l0,
            double a0,
            double b0,
            double l1,
            double a1,
            double b1)
        {
            double dl = l0 - l1;
            double da = a0 - a1;
            double db = b0 - b1;

            return
                (dl * dl) +
                (da * da) +
                (db * db);
        }

        private struct TransitionGuard
        {
            public int leftBin;
            public int rightBin;
            public double score;
        }

        private struct GuardedKey
        {
            public RampKey key;
            public bool isProtected;
        }

        private static RampKey[] ApplyTransitionGuards(
            RampKey[] baseKeys,
            double[] eL,
            double[] eA,
            double[] eB,
            double[] smL,
            double[] smA,
            double[] smB,
            double[] wt,
            double[] cnt,
            bool[] has,
            int bMin,
            int bMax,
            int maxStops)
        {
            if (baseKeys == null ||
                baseKeys.Length == 0 ||
                maxStops < 2)
            {
                return baseKeys;
            }

            List<TransitionGuard> transitions =
                new();

            int previous =
                -1;

            for (int b = bMin;
                 b <= bMax;
                 b++)
            {
                if (!has[b])
                {
                    continue;
                }

                if (previous >= 0)
                {
                    double distance =
                        Math.Sqrt(
                            LabDistanceSquared(
                                eL[previous],
                                eA[previous],
                                eB[previous],
                                eL[b],
                                eA[b],
                                eB[b]));

                    if (distance >=
                        SharpTransitionThreshold)
                    {
                        double coverage =
                            Math.Sqrt(
                                Math.Max(
                                    1.0,
                                    Math.Min(
                                        cnt[previous],
                                        cnt[b])));

                        transitions.Add(
                            new TransitionGuard
                            {
                                leftBin = previous,
                                rightBin = b,
                                score =
                                    distance *
                                    (1.0 +
                                     (Math.Log10(
                                         coverage +
                                         1.0) *
                                      0.12))
                            });
                    }
                }

                previous = b;
            }

            if (transitions.Count == 0)
            {
                return baseKeys;
            }

            transitions.Sort(
                (left, right) =>
                    right.score
                    .CompareTo(
                        left.score));

            if (transitions.Count >
                MaxGuardedTransitions)
            {
                transitions.RemoveRange(
                    MaxGuardedTransitions,
                    transitions.Count -
                    MaxGuardedTransitions);
            }
            transitions.Sort(
                (left, right) =>
                    left.leftBin
                    .CompareTo(
                        right.leftBin));

            List<TransitionGuard> ordered =
                new();

            int currentStart = bMin;

            foreach (TransitionGuard transition
                     in transitions)
            {
                if (transition.leftBin < currentStart ||
                    transition.rightBin <= transition.leftBin)
                {
                    continue;
                }

                ordered.Add(
                    transition);

                currentStart =
                    transition.rightBin;
            }

            if (ordered.Count == 0)
            {
                return baseKeys;
            }

            int segmentCount =
                ordered.Count + 1;

            if ((segmentCount * 2) >
                maxStops)
            {
                return baseKeys;
            }

            int[] segStart =
                new int[segmentCount];

            int[] segEnd =
                new int[segmentCount];

            for (int i = 0; i < segmentCount; i++)
            {
                segStart[i] =
                    i == 0
                        ? bMin
                        : ordered[i - 1].rightBin;

                segEnd[i] =
                    i == ordered.Count
                        ? bMax
                        : ordered[i].leftBin;
            }

            double[] segCoverage =
                new double[segmentCount];

            double[] segVariance =
                new double[segmentCount];

            for (int s = 0; s < segmentCount; s++)
            {
                double sumW = 0.0;
                double meanL = 0.0;
                double meanA = 0.0;
                double meanB = 0.0;

                for (int b = segStart[s];
                     b <= segEnd[s];
                     b++)
                {
                    if (!has[b])
                    {
                        continue;
                    }

                    sumW += cnt[b];
                    meanL += eL[b] * cnt[b];
                    meanA += eA[b] * cnt[b];
                    meanB += eB[b] * cnt[b];
                }

                segCoverage[s] =
                    sumW;

                if (sumW <= 1e-6)
                {
                    continue;
                }

                meanL /= sumW;
                meanA /= sumW;
                meanB /= sumW;

                double variance = 0.0;

                for (int b = segStart[s];
                     b <= segEnd[s];
                     b++)
                {
                    if (!has[b])
                    {
                        continue;
                    }

                    variance +=
                        LabDistanceSquared(
                            eL[b],
                            eA[b],
                            eB[b],
                            meanL,
                            meanA,
                            meanB) *
                        cnt[b];
                }

                segVariance[s] =
                    variance / sumW;
            }

            int[] keysPerSegment =
                new int[segmentCount];

            for (int s = 0; s < segmentCount; s++)
            {
                keysPerSegment[s] = 2;
            }

            int extras =
                maxStops -
                (segmentCount * 2);

            if (extras > 0)
            {
                double[] scores =
                    new double[segmentCount];

                double scoreSum = 0.0;

                for (int s = 0; s < segmentCount; s++)
                {
                    double coverageScore =
                        Math.Pow(
                            Math.Max(
                                1.0,
                                segCoverage[s]),
                            0.85);

                    double varianceScore =
                        1.0 +
                        Math.Min(
                            1.5,
                            segVariance[s] *
                            18.0);

                    double score =
                        coverageScore *
                        varianceScore;

                    scores[s] = score;
                    scoreSum += score;
                }

                double[] remainders =
                    new double[segmentCount];

                int assigned = 0;

                if (scoreSum > 1e-9)
                {
                    for (int s = 0; s < segmentCount; s++)
                    {
                        double exact =
                            scores[s] / scoreSum *
                            extras;

                        int whole =
                            (int)Math.Floor(
                                exact);

                        keysPerSegment[s] += whole;
                        remainders[s] = exact - whole;
                        assigned += whole;
                    }
                }

                while (assigned < extras)
                {
                    int best = 0;
                    double bestValue = double.MinValue;

                    for (int s = 0; s < segmentCount; s++)
                    {
                        double value =
                            remainders[s] +
                            (segCoverage[s] * 1e-9);

                        if (value > bestValue)
                        {
                            bestValue = value;
                            best = s;
                        }
                    }

                    keysPerSegment[best] += 1;
                    remainders[best] = -1.0;
                    assigned++;
                }
            }
            float[] guardLeftTime =
                new float[ordered.Count];

            float[] guardRightTime =
                new float[ordered.Count];

            RampKey[] guardLeftKey =
                new RampKey[ordered.Count];

            RampKey[] guardRightKey =
                new RampKey[ordered.Count];

            for (int i = 0; i < ordered.Count; i++)
            {
                int leftBin =
                    ordered[i].leftBin;

                int rightBin =
                    ordered[i].rightBin;

                float leftTime =
                    (leftBin + 0.5f) /
                    CurveBins;

                float rightTime =
                    (rightBin + 0.5f) /
                    CurveBins;

                if (rightTime - leftTime <
                    (1.5f / CurveBins))
                {
                    float midpoint =
                        (leftTime +
                         rightTime) *
                        0.5f;

                    float halfWidth =
                        0.35f /
                        CurveBins;

                    leftTime =
                        midpoint -
                        halfWidth;

                    rightTime =
                        midpoint +
                        halfWidth;
                }

                guardLeftTime[i] =
                    Math.Max(
                        0f,
                        Math.Min(
                            1f,
                            leftTime));

                guardRightTime[i] =
                    Math.Max(
                        0f,
                        Math.Min(
                            1f,
                            rightTime));

                guardLeftKey[i] =
                    LabKey(
                        guardLeftTime[i],
                        eL[leftBin],
                        eA[leftBin],
                        eB[leftBin]);

                guardRightKey[i] =
                    LabKey(
                        guardRightTime[i],
                        eL[rightBin],
                        eA[rightBin],
                        eB[rightBin]);
            }

            List<GuardedKey> combined =
                new();

            for (int s = 0; s < segmentCount; s++)
            {
                double segmentWeight = 0.0;

                for (int b = segStart[s];
                     b <= segEnd[s];
                     b++)
                {
                    segmentWeight += wt[b];
                }

                segmentWeight =
                    Math.Max(
                        1e-9,
                        segmentWeight);

                RampKey[] segKeys =
                    FitPolyline(
                        smL,
                        smA,
                        smB,
                        wt,
                        segStart[s],
                        segEnd[s],
                        segmentWeight,
                        keysPerSegment[s],
                        out _);

                if (segKeys == null ||
                    segKeys.Length == 0)
                {
                    continue;
                }
                if (s > 0)
                {
                    segKeys[0] =
                        guardRightKey[s - 1];
                }

                if (s < ordered.Count)
                {
                    segKeys[^1] =
                        guardLeftKey[s];
                }

                for (int i = 0; i < segKeys.Length; i++)
                {
                    bool isProtected =
                        i == 0 ||
                        i == segKeys.Length - 1;

                    combined.Add(
                        new GuardedKey
                        {
                            key = segKeys[i],
                            isProtected = isProtected
                        });
                }
            }

            combined.Sort(
                (a, b) =>
                    a.key.time
                    .CompareTo(
                        b.key.time));
            for (int i = combined.Count - 1;
                 i > 0;
                 i--)
            {
                if (Math.Abs(
                        combined[i].key.time -
                        combined[i - 1].key.time) >
                    0.0005f)
                {
                    continue;
                }

                if (combined[i].isProtected &&
                    !combined[i - 1].isProtected)
                {
                    combined.RemoveAt(
                        i - 1);
                }
                else
                {
                    combined.RemoveAt(i);
                }
            }
            while (combined.Count >
                   maxStops)
            {
                int removeIndex = -1;
                double lowestImportance =
                    double.MaxValue;

                for (int i = 1;
                     i < combined.Count - 1;
                     i++)
                {
                    if (combined[i].isProtected)
                    {
                        continue;
                    }

                    RampKey previousKey =
                        combined[i - 1].key;

                    RampKey key =
                        combined[i].key;

                    RampKey nextKey =
                        combined[i + 1].key;

                    float span =
                        Math.Max(
                            0.0001f,
                            nextKey.time -
                            previousKey.time);

                    float t =
                        Math.Max(
                            0f,
                            Math.Min(
                                1f,
                                (key.time -
                                 previousKey.time) /
                                span));

                    SrgbToOklab(
                        previousKey.r,
                        previousKey.g,
                        previousKey.b,
                        out float pl,
                        out float pa,
                        out float pb);

                    SrgbToOklab(
                        key.r,
                        key.g,
                        key.b,
                        out float kl,
                        out float ka,
                        out float kb);

                    SrgbToOklab(
                        nextKey.r,
                        nextKey.g,
                        nextKey.b,
                        out float nl,
                        out float na,
                        out float nb);

                    double il =
                        pl +
                        ((nl - pl) * t);

                    double ia =
                        pa +
                        ((na - pa) * t);

                    double ib =
                        pb +
                        ((nb - pb) * t);

                    double importance =
                        LabDistanceSquared(
                            kl,
                            ka,
                            kb,
                            il,
                            ia,
                            ib);

                    double nearestTime =
                        Math.Min(
                            key.time -
                            previousKey.time,
                            nextKey.time -
                            key.time);

                    importance *=
                        0.5 +
                        (nearestTime * 8.0);

                    if (importance <
                        lowestImportance)
                    {
                        lowestImportance =
                            importance;
                        removeIndex = i;
                    }
                }

                if (removeIndex < 0)
                {
                    break;
                }

                combined.RemoveAt(
                    removeIndex);
            }

            RampKey[] result =
                new RampKey[
                    Math.Min(
                        maxStops,
                        combined.Count)];

            for (int i = 0;
                 i < result.Length;
                 i++)
            {
                result[i] =
                    combined[i].key;
            }

            return result;
        }

        private sealed class RampFamily
        {
            public readonly List<int> clusters =
                new();

            public int pixelCount;
            public double meanL;
            public double meanA;
            public double meanB;
            public double colorVariance;
            public double meanScalar;
            public int keyBudget;
        }

        private static RampKey[] TryFitCoverageAwareFamilies(
            float[] lab,
            float[] scalar,
            int[] materialLabels,
            int clusterCount,
            int maxStops,
            out float rms)
        {
            rms = 0f;

            if (materialLabels == null ||
                materialLabels.Length != scalar.Length ||
                clusterCount < 2 ||
                maxStops < 4)
            {
                return null;
            }

            int n =
                scalar.Length;

            int[] clusterPixels =
                new int[clusterCount];

            double[] clusterL =
                new double[clusterCount];

            double[] clusterA =
                new double[clusterCount];

            double[] clusterB =
                new double[clusterCount];

            double[] clusterScalar =
                new double[clusterCount];

            for (int i = 0; i < n; i++)
            {
                int c =
                    materialLabels[i];

                if (c < 0 ||
                    c >= clusterCount)
                {
                    continue;
                }

                clusterPixels[c]++;

                clusterL[c] +=
                    lab[i * 3];

                clusterA[c] +=
                    lab[(i * 3) + 1];

                clusterB[c] +=
                    lab[(i * 3) + 2];

                clusterScalar[c] +=
                    scalar[i];
            }

            List<int> aliveClusters =
                new();

            for (int c = 0; c < clusterCount; c++)
            {
                if (clusterPixels[c] <= 0)
                {
                    continue;
                }

                clusterL[c] /=
                    clusterPixels[c];

                clusterA[c] /=
                    clusterPixels[c];

                clusterB[c] /=
                    clusterPixels[c];

                clusterScalar[c] /=
                    clusterPixels[c];

                aliveClusters.Add(c);
            }

            if (aliveClusters.Count < 2)
            {
                return null;
            }
            int[] parent =
                new int[clusterCount];

            for (int c = 0; c < clusterCount; c++)
            {
                parent[c] = c;
            }

            int Find(int x)
            {
                while (parent[x] != x)
                {
                    parent[x] =
                        parent[parent[x]];

                    x =
                        parent[x];
                }

                return x;
            }

            void Union(int a, int b)
            {
                int ra =
                    Find(a);

                int rb =
                    Find(b);

                if (ra == rb)
                {
                    return;
                }
                if (clusterPixels[ra] <
                    clusterPixels[rb])
                {
                    (ra, rb) =
                        (rb, ra);
                }

                parent[rb] =
                    ra;
            }

            for (int ai = 0;
                 ai < aliveClusters.Count;
                 ai++)
            {
                int a =
                    aliveClusters[ai];

                for (int bi = ai + 1;
                     bi < aliveClusters.Count;
                     bi++)
                {
                    int b =
                        aliveClusters[bi];

                    double distance =
                        Math.Sqrt(
                            LabDistanceSquared(
                                clusterL[a],
                                clusterA[a],
                                clusterB[a],
                                clusterL[b],
                                clusterA[b],
                                clusterB[b]));

                    if (distance <=
                        FamilyColourMergeThreshold)
                    {
                        Union(a, b);
                    }
                }
            }

            Dictionary<int, RampFamily> familyByRoot =
                new();

            foreach (int cluster in aliveClusters)
            {
                int root =
                    Find(cluster);

                if (!familyByRoot.TryGetValue(
                        root,
                        out RampFamily family))
                {
                    family =
                        new RampFamily();

                    familyByRoot[root] =
                        family;
                }

                family.clusters.Add(
                    cluster);
            }

            List<RampFamily> families =
                new(familyByRoot.Values);

            if (families.Count < 2 ||
                families.Count > maxStops)
            {
                return null;
            }

            int[] clusterToFamily =
                new int[clusterCount];

            Array.Fill(
                clusterToFamily,
                -1);

            for (int f = 0;
                 f < families.Count;
                 f++)
            {
                foreach (int c in
                         families[f].clusters)
                {
                    clusterToFamily[c] =
                        f;
                }
            }

            int[] pixelFamily =
                new int[n];

            Array.Fill(
                pixelFamily,
                -1);

            for (int i = 0; i < n; i++)
            {
                int c =
                    materialLabels[i];

                if (c >= 0 &&
                    c < clusterToFamily.Length)
                {
                    pixelFamily[i] =
                        clusterToFamily[c];
                }
            }

            for (int i = 0; i < n; i++)
            {
                int f =
                    pixelFamily[i];

                if (f < 0 ||
                    f >= families.Count)
                {
                    continue;
                }

                RampFamily family =
                    families[f];

                family.pixelCount++;

                family.meanL +=
                    lab[i * 3];

                family.meanA +=
                    lab[(i * 3) + 1];

                family.meanB +=
                    lab[(i * 3) + 2];

                family.meanScalar +=
                    scalar[i];
            }

            for (int f = 0;
                 f < families.Count;
                 f++)
            {
                RampFamily family =
                    families[f];

                if (family.pixelCount <= 0)
                {
                    continue;
                }

                family.meanL /=
                    family.pixelCount;

                family.meanA /=
                    family.pixelCount;

                family.meanB /=
                    family.pixelCount;

                family.meanScalar /=
                    family.pixelCount;
            }

            for (int i = 0; i < n; i++)
            {
                int f =
                    pixelFamily[i];

                if (f < 0 ||
                    f >= families.Count)
                {
                    continue;
                }

                RampFamily family =
                    families[f];

                family.colorVariance +=
                    LabDistanceSquared(
                        lab[i * 3],
                        lab[(i * 3) + 1],
                        lab[(i * 3) + 2],
                        family.meanL,
                        family.meanA,
                        family.meanB);
            }

            foreach (RampFamily family in families)
            {
                if (family.pixelCount > 0)
                {
                    family.colorVariance /=
                        family.pixelCount;
                }
            }

            families.Sort(
                (a, b) =>
                    a.meanScalar
                    .CompareTo(
                        b.meanScalar));
            int baseKeys =
                families.Count * 2;

            if (baseKeys > maxStops)
            {
                return null;
            }

            foreach (RampFamily family in families)
            {
                family.keyBudget = 2;
            }

            int extras =
                maxStops -
                baseKeys;

            if (extras > 0)
            {
                double[] score =
                    new double[families.Count];

                double scoreSum =
                    0.0;

                for (int f = 0;
                     f < families.Count;
                     f++)
                {
                    RampFamily family =
                        families[f];

                    double coverage =
                        family.pixelCount /
                        (double)Math.Max(
                            1,
                            n);

                    double coverageScore =
                        Math.Pow(
                            Math.Max(
                                1e-6,
                                coverage),
                            FamilyCoverageExponent);

                    double varianceScore =
                        1.0 +
                        Math.Min(
                            1.25,
                            family.colorVariance *
                            FamilyVarianceBoost);

                    score[f] =
                        coverageScore *
                        varianceScore;

                    scoreSum +=
                        score[f];
                }

                double[] remainder =
                    new double[families.Count];

                int assigned =
                    0;

                if (scoreSum > 1e-12)
                {
                    for (int f = 0;
                         f < families.Count;
                         f++)
                    {
                        double exact =
                            score[f] /
                             scoreSum *
                            extras;

                        int whole =
                            (int)Math.Floor(
                                exact);

                        families[f].keyBudget +=
                            whole;

                        remainder[f] =
                            exact - whole;

                        assigned +=
                            whole;
                    }
                }

                while (assigned < extras)
                {
                    int best =
                        -1;

                    double bestValue =
                        double.MinValue;

                    for (int f = 0;
                         f < families.Count;
                         f++)
                    {
                        double value =
                            remainder[f] +
                            (families[f].pixelCount *
                             1e-9);

                        if (value >
                            bestValue)
                        {
                            bestValue =
                                value;

                            best =
                                f;
                        }
                    }

                    if (best < 0)
                    {
                        break;
                    }

                    families[best].keyBudget++;

                    remainder[best] =
                        -1.0;

                    assigned++;
                }
            }
            List<RampKey[]> familyKeys =
                new();

            List<float[]> familyScalars =
                new();

            for (int f = 0;
                 f < families.Count;
                 f++)
            {
                RampFamily family =
                    families[f];

                double[] cnt =
                    new double[CurveBins];

                double[] sl =
                    new double[CurveBins];

                double[] sa =
                    new double[CurveBins];

                double[] sb =
                    new double[CurveBins];

                List<float> scalarValues =
                    new();

                for (int i = 0; i < n; i++)
                {
                    if (pixelFamily[i] != f)
                    {
                        continue;
                    }

                    float value =
                        scalar[i];

                    scalarValues.Add(
                        value);

                    int bin =
                        Math.Max(
                            0,
                            Math.Min(
                                CurveBins - 1,
                                (int)(value *
                                      CurveBins)));

                    cnt[bin] += 1.0;

                    sl[bin] +=
                        lab[i * 3];

                    sa[bin] +=
                        lab[(i * 3) + 1];

                    sb[bin] +=
                        lab[(i * 3) + 2];
                }

                if (scalarValues.Count == 0)
                {
                    return null;
                }

                scalarValues.Sort();

                float[] scalarStats =
                    new float[5];

                int[] percentile =
                    { 2, 10, 50, 90, 98 };

                for (int p = 0;
                     p < percentile.Length;
                     p++)
                {
                    int index =
                        Math.Max(
                            0,
                            Math.Min(
                                scalarValues.Count - 1,
                                (int)Math.Round(
                                    percentile[p] /
                                     100.0 *
                                    (scalarValues.Count -
                                     1))));

                    scalarStats[p] =
                        scalarValues[index];
                }

                familyScalars.Add(
                    scalarStats);

                int bMin =
                    -1;

                int bMax =
                    -1;

                double[] eL =
                    new double[CurveBins];

                double[] eA =
                    new double[CurveBins];

                double[] eB =
                    new double[CurveBins];

                double[] wt =
                    new double[CurveBins];

                for (int b = 0;
                     b < CurveBins;
                     b++)
                {
                    if (cnt[b] <= 0.0)
                    {
                        continue;
                    }

                    if (bMin < 0)
                    {
                        bMin = b;
                    }

                    bMax = b;

                    eL[b] =
                        sl[b] /
                        cnt[b];

                    eA[b] =
                        sa[b] /
                        cnt[b];

                    eB[b] =
                        sb[b] /
                        cnt[b];
                    wt[b] =
                        Math.Pow(
                            cnt[b],
                            0.85);
                }

                if (bMin < 0 ||
                    bMax < bMin)
                {
                    return null;
                }
                int previous =
                    -1;

                for (int b = bMin;
                     b <= bMax;
                     b++)
                {
                    if (wt[b] <= 0.0)
                    {
                        continue;
                    }

                    if (previous >= 0 &&
                        b - previous > 1)
                    {
                        for (int g =
                                 previous + 1;
                             g < b;
                             g++)
                        {
                            double t =
                                (g - previous) /
                                (double)(b -
                                         previous);

                            eL[g] =
                                eL[previous] +
                                ((eL[b] -
                                  eL[previous]) *
                                 t);

                            eA[g] =
                                eA[previous] +
                                ((eA[b] -
                                  eA[previous]) *
                                 t);

                            eB[g] =
                                eB[previous] +
                                ((eB[b] -
                                  eB[previous]) *
                                 t);
                            wt[g] =
                                Math.Min(
                                    wt[previous],
                                    wt[b]) *
                                0.10;
                        }
                    }

                    previous = b;
                }

                double totalWeight =
                    0.0;

                for (int b = bMin;
                     b <= bMax;
                     b++)
                {
                    totalWeight +=
                        wt[b];
                }

                totalWeight =
                    Math.Max(
                        1e-9,
                        totalWeight);
                RampKey[] keys =
                    FitPolyline(
                        eL,
                        eA,
                        eB,
                        wt,
                        bMin,
                        bMax,
                        totalWeight,
                        family.keyBudget,
                        out _);

                if (keys == null ||
                    keys.Length == 0)
                {
                    return null;
                }

                familyKeys.Add(
                    keys);
            }

            for (int f = 0;
                 f + 1 < families.Count;
                 f++)
            {
                float[] leftStats =
                    familyScalars[f];

                float[] rightStats =
                    familyScalars[f + 1];

                float leftEdge =
                    leftStats[3];

                float rightEdge =
                    rightStats[1];

                float boundary = rightEdge >
                    leftEdge
                    ? (leftEdge +
                         rightEdge) *
                        0.5f
                    : (leftStats[2] +
                         rightStats[2]) *
                        0.5f;
                boundary =
                    Math.Max(
                        0.001f,
                        Math.Min(
                            0.999f,
                            boundary));

                float halfGap =
                    0.35f /
                    CurveBins;

                RampKey[] leftKeys =
                    familyKeys[f];

                RampKey[] rightKeys =
                    familyKeys[f + 1];

                RampKey left =
                    leftKeys[
^1];

                RampKey right =
                    rightKeys[0];

                left.time =
                    Math.Max(
                        0f,
                        boundary -
                        halfGap);

                right.time =
                    Math.Min(
                        1f,
                        boundary +
                        halfGap);

                leftKeys[
^1] =
                    left;

                rightKeys[0] =
                    right;
            }

            if (familyKeys.Count > 0)
            {
                RampKey first =
                    familyKeys[0][0];

                first.time = 0f;

                familyKeys[0][0] =
                    first;

                RampKey[] lastFamily =
                    familyKeys[
^1];

                RampKey last =
                    lastFamily[
^1];

                last.time = 1f;

                lastFamily[
^1] =
                    last;
            }

            List<RampKey> combined =
                new(maxStops);

            foreach (RampKey[] keys in
                     familyKeys)
            {
                combined.AddRange(keys);
            }

            combined.Sort(
                (a, b) =>
                    a.time
                    .CompareTo(
                        b.time));
            for (int i = 1;
                 i < combined.Count;
                 i++)
            {
                RampKey key =
                    combined[i];

                float minTime =
                    combined[i - 1]
                    .time +
                    0.0005f;

                if (key.time <
                    minTime)
                {
                    key.time =
                        Math.Min(
                            1f,
                            minTime);

                    combined[i] =
                        key;
                }
            }

            if (combined.Count !=
                maxStops)
            {
                return null;
            }
            rms = 0f;

            return combined.ToArray();
        }

        private static RampKey[] FitCurve(
            float[] lab,
            float[] s,
            int[] materialLabels,
            int clusterCount,
            int maxStops,
            out float rms)
        {
            RampKey[] familyFit =
                TryFitCoverageAwareFamilies(
                    lab,
                    s,
                    materialLabels,
                    clusterCount,
                    maxStops,
                    out float familyRms);

            if (familyFit != null &&
                familyFit.Length == maxStops)
            {
                rms =
                    familyRms;

                return familyFit;
            }

            int n = s.Length;
            double[] cnt = new double[CurveBins];
            double[] sl = new double[CurveBins];
            double[] sa = new double[CurveBins];
            double[] sb = new double[CurveBins];

            for (int i = 0; i < n; i++)
            {
                int bin = Math.Max(0, Math.Min(CurveBins - 1, (int)(s[i] * CurveBins)));
                cnt[bin] += 1.0;
                sl[bin] += lab[i * 3];
                sa[bin] += lab[(i * 3) + 1];
                sb[bin] += lab[(i * 3) + 2];
            }

            double minCount = Math.Max(3.0, n / 20000.0);
            int bMin = -1;
            int bMax = -1;
            for (int b = 0; b < CurveBins; b++)
            {
                if (cnt[b] >= minCount)
                {
                    if (bMin < 0)
                    {
                        bMin = b;
                    }
                    bMax = b;
                }
            }

            if (bMin < 0)
            {
                bMin = 0;
                bMax = CurveBins - 1;
            }

            double[] eL = new double[CurveBins];
            double[] eA = new double[CurveBins];
            double[] eB = new double[CurveBins];
            double[] wt = new double[CurveBins];
            bool[] has = new bool[CurveBins];
            for (int b = bMin; b <= bMax; b++)
            {
                if (cnt[b] >= minCount)
                {
                    has[b] = true;
                    eL[b] = sl[b] / cnt[b];
                    eA[b] = sa[b] / cnt[b];
                    eB[b] = sb[b] / cnt[b];
                    wt[b] = Math.Sqrt(cnt[b]);
                }
            }

            double[] smL = (double[])eL.Clone();
            double[] smA = (double[])eA.Clone();
            double[] smB = (double[])eB.Clone();

            double neighbourSigma2 =
                2.0 *
                BinNeighbourBlendSigma *
                BinNeighbourBlendSigma;

            for (int b = bMin;
                 b <= bMax;
                 b++)
            {
                if (!has[b])
                {
                    continue;
                }

                double ws = wt[b];
                double vl = eL[b] * wt[b];
                double va = eA[b] * wt[b];
                double vb = eB[b] * wt[b];

                void AddNeighbour(int neighbour)
                {
                    if (neighbour < bMin ||
                        neighbour > bMax ||
                        !has[neighbour])
                    {
                        return;
                    }

                    double distance2 =
                        LabDistanceSquared(
                            eL[b],
                            eA[b],
                            eB[b],
                            eL[neighbour],
                            eA[neighbour],
                            eB[neighbour]);
                    double colourWeight =
                        Math.Exp(
                            -distance2 /
                            neighbourSigma2);

                    double w =
                        0.5 *
                        wt[neighbour] *
                        colourWeight;

                    ws += w;
                    vl +=
                        w *
                        eL[neighbour];

                    va +=
                        w *
                        eA[neighbour];

                    vb +=
                        w *
                        eB[neighbour];
                }

                AddNeighbour(b - 1);
                AddNeighbour(b + 1);

                smL[b] = vl / ws;
                smA[b] = va / ws;
                smB[b] = vb / ws;
            }

            int prevHas = -1;
            for (int b = bMin; b <= bMax; b++)
            {
                if (has[b])
                {
                    if (prevHas >= 0 && b - prevHas > 1)
                    {
                        for (int g = prevHas + 1; g < b; g++)
                        {
                            double t = (g - prevHas) / (double)(b - prevHas);
                            smL[g] = smL[prevHas] + ((smL[b] - smL[prevHas]) * t);
                            smA[g] = smA[prevHas] + ((smA[b] - smA[prevHas]) * t);
                            smB[g] = smB[prevHas] + ((smB[b] - smB[prevHas]) * t);
                        }
                    }

                    prevHas = b;
                }
            }

            double totalWeight = 0.0;
            for (int b = bMin; b <= bMax; b++)
            {
                totalWeight += wt[b];
            }

            totalWeight = Math.Max(1e-9, totalWeight);
            RampKey[] blendKeys =
                FitPolyline(
                    smL,
                    smA,
                    smB,
                    wt,
                    bMin,
                    bMax,
                    totalWeight,
                    maxStops,
                    out rms);

            return ApplyTransitionGuards(
                blendKeys,
                eL,
                eA,
                eB,
                smL,
                smA,
                smB,
                wt,
                cnt,
                has,
                bMin,
                bMax,
                maxStops);
        }

        private static RampKey[] FitPolyline(double[] eL, double[] eA, double[] eB, double[] wt, int bMin, int bMax, double totalWeight, int maxStops, out float rms)
        {
            int g = bMax - bMin + 1;
            if (g < 3)
            {
                rms = 0f;
                RampKey flat = LabKey(0f, eL[bMin], eA[bMin], eB[bMin]);
                RampKey flat2 = LabKey(1f, eL[bMax], eA[bMax], eB[bMax]);
                return new[] { flat, flat2 };
            }

            double[] cost = new double[g * g];
            for (int i = 0; i < g; i++)
            {
                for (int j = i + 2; j < g; j++)
                {
                    double sum = 0.0;
                    int bi = bMin + i;
                    int bj = bMin + j;
                    for (int q = i + 1; q < j; q++)
                    {
                        int bq = bMin + q;
                        double t = (q - i) / (double)(j - i);
                        double dl = eL[bq] - (eL[bi] + ((eL[bj] - eL[bi]) * t));
                        double da = eA[bq] - (eA[bi] + ((eA[bj] - eA[bi]) * t));
                        double db = eB[bq] - (eB[bi] + ((eB[bj] - eB[bi]) * t));
                        sum += wt[bq] * ((dl * dl) + (da * da) + (db * db));
                    }
                    cost[(i * g) + j] = sum;
                }
            }

            int kMax = Math.Min(maxStops, g);
            double[,] dp = new double[kMax + 1, g];
            int[,] prev = new int[kMax + 1, g];
            for (int k = 0; k <= kMax; k++)
            {
                for (int j = 0; j < g; j++)
                {
                    dp[k, j] = double.MaxValue;
                }
            }

            dp[1, 0] = 0.0;
            for (int k = 2; k <= kMax; k++)
            {
                for (int j = 1; j < g; j++)
                {
                    for (int i = 0; i < j; i++)
                    {
                        if (dp[k - 1, i] == double.MaxValue)
                        {
                            continue;
                        }

                        double v = dp[k - 1, i] + cost[(i * g) + j];
                        if (v < dp[k, j])
                        {
                            dp[k, j] = v;
                            prev[k, j] = i;
                        }
                    }
                }
            }
            int chosen = kMax;

            rms =
                (float)Math.Sqrt(
                    dp[chosen, g - 1] /
                    totalWeight);

            int[] knots = new int[chosen];
            int cur = g - 1;
            for (int k = chosen; k >= 2; k--)
            {
                knots[k - 1] = cur;
                cur = prev[k, cur];
            }
            knots[0] = 0;

            RampKey[] keys = new RampKey[chosen];
            for (int k = 0; k < chosen; k++)
            {
                int bin = bMin + knots[k];
                float time = (bin + 0.5f) / CurveBins;
                if (k == 0 && bin <= 1)
                {
                    time = 0f;
                }
                else if (k == chosen - 1 && bin >= CurveBins - 2)
                {
                    time = 1f;
                }

                keys[k] = LabKey(time, eL[bin], eA[bin], eB[bin]);
            }

            return keys;
        }

        private static RampKey[] FinalizeKeys(RampKey[] keys, bool fixedMode)
        {
            if (keys == null || keys.Length < 3)
            {
                if (fixedMode && keys != null && keys.Length == 2)
                {
                    RampKey[] two = (RampKey[])keys.Clone();
                    two[0].time = 0.5f * (keys[0].time + keys[1].time);
                    two[1].time = 1f;
                    return two;
                }

                return keys;
            }

            return fixedMode ? ToFixedBands(keys) : PruneRedundantKeys(keys);
        }

        private static float KeyDistance(RampKey a, RampKey b)
        {
            SrgbToOklab(a.r, a.g, a.b, out float l0, out float a0, out float b0);
            SrgbToOklab(b.r, b.g, b.b, out float l1, out float a1, out float b1);
            float dl = l0 - l1;
            float da = a0 - a1;
            float db = b0 - b1;
            return (float)Math.Sqrt((dl * dl) + (da * da) + (db * db));
        }

        private static RampKey[] PruneRedundantKeys(RampKey[] keys)
        {
            List<RampKey> list = new(keys);

            while (list.Count > 2)
            {
                int worst = -1;
                float bestErr = RedundantKeyTolerance;

                for (int i = 1; i < list.Count - 1; i++)
                {
                    RampKey p = list[i - 1];
                    RampKey k = list[i];
                    RampKey q = list[i + 1];

                    float span = Math.Max(1e-5f, q.time - p.time);
                    float t = Math.Max(0f, Math.Min(1f, (k.time - p.time) / span));

                    SrgbToOklab(p.r, p.g, p.b, out float pl, out float pa, out float pb);
                    SrgbToOklab(q.r, q.g, q.b, out float ql, out float qa, out float qb);
                    SrgbToOklab(k.r, k.g, k.b, out float kl, out float ka, out float kb);

                    float dl = kl - (pl + ((ql - pl) * t));
                    float da = ka - (pa + ((qa - pa) * t));
                    float db = kb - (pb + ((qb - pb) * t));
                    float err = (float)Math.Sqrt((dl * dl) + (da * da) + (db * db));

                    if (err < bestErr)
                    {
                        bestErr = err;
                        worst = i;
                    }
                }

                if (worst < 0)
                {
                    break;
                }

                list.RemoveAt(worst);
            }

            return list.ToArray();
        }

        private static RampKey[] ToFixedBands(RampKey[] keys)
        {
            List<RampKey> list = new(keys);

            while (list.Count > 2)
            {
                int pair = -1;
                float bestDist = RedundantBandTolerance;

                for (int i = 0; i < list.Count - 1; i++)
                {
                    float d = KeyDistance(list[i], list[i + 1]);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        pair = i;
                    }
                }

                if (pair < 0)
                {
                    break;
                }

                RampKey a = list[pair];
                RampKey b = list[pair + 1];
                SrgbToOklab(a.r, a.g, a.b, out float l0, out float a0, out float b0);
                SrgbToOklab(b.r, b.g, b.b, out float l1, out float a1, out float b1);
                OklabToSrgb(
                    0.5f * (l0 + l1),
                    0.5f * (a0 + a1),
                    0.5f * (b0 + b1),
                    out float r,
                    out float g,
                    out float bl);

                list[pair] = new RampKey
                {
                    time = 0.5f * (a.time + b.time),
                    r = r,
                    g = g,
                    b = bl
                };
                list.RemoveAt(pair + 1);
            }
            RampKey[] result = new RampKey[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                RampKey k = list[i];
                k.time = i == list.Count - 1 ? 1f : 0.5f * (list[i].time + list[i + 1].time);
                result[i] = k;
            }

            return result;
        }

        private static RampKey LabKey(float time, double l, double a, double b)
        {
            OklabToSrgb((float)l, (float)a, (float)b, out float r, out float g, out float bl);
            return new RampKey { time = time, r = r, g = g, b = bl };
        }

        private static float SrgbToLinear(float c)
        {
            c = Math.Max(0f, Math.Min(1f, c));
            return c <= 0.04045f ? c / 12.92f : (float)Math.Pow((c + 0.055f) / 1.055f, 2.4);
        }

        private static float LinearToSrgb(float c)
        {
            c = Math.Max(0f, Math.Min(1f, c));
            return c <= 0.0031308f ? c * 12.92f : (1.055f * (float)Math.Pow(c, 1.0 / 2.4)) - 0.055f;
        }

        private static float Cbrt(float x)
        {
            return x <= 0f ? 0f : (float)Math.Pow(x, 1.0 / 3.0);
        }

        public static void SrgbToOklab(float r, float g, float b, out float l, out float a, out float bb)
        {
            float lr = SrgbToLinear(r);
            float lg = SrgbToLinear(g);
            float lb = SrgbToLinear(b);

            float lc = Cbrt((0.4122214708f * lr) + (0.5363325363f * lg) + (0.0514459929f * lb));
            float mc = Cbrt((0.2119034982f * lr) + (0.6806995451f * lg) + (0.1073969566f * lb));
            float sc = Cbrt((0.0883024619f * lr) + (0.2817188376f * lg) + (0.6299787005f * lb));

            l = (0.2104542553f * lc) + (0.7936177850f * mc) - (0.0040720468f * sc);
            a = (1.9779984951f * lc) - (2.4285922050f * mc) + (0.4505937099f * sc);
            bb = (0.0259040371f * lc) + (0.7827717662f * mc) - (0.8086757660f * sc);
        }

        public static void OklabToSrgb(float l, float a, float b, out float r, out float g, out float bl)
        {
            float lc = l + (0.3963377774f * a) + (0.2158037573f * b);
            float mc = l - (0.1055613458f * a) - (0.0638541728f * b);
            float sc = l - (0.0894841775f * a) - (1.2914855480f * b);

            float lin = lc * lc * lc;
            float m = mc * mc * mc;
            float s = sc * sc * sc;

            float lr = (4.0767416621f * lin) - (3.3077115913f * m) + (0.2309699292f * s);
            float lg = (-1.2684380046f * lin) + (2.6097574011f * m) - (0.3413193965f * s);
            float lb = (-0.0041960863f * lin) - (0.7034186147f * m) + (1.7076147010f * s);

            r = LinearToSrgb(lr);
            g = LinearToSrgb(lg);
            bl = LinearToSrgb(lb);
        }
    }
}