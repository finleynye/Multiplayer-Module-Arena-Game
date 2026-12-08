using System.IO;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static class DPT_SurfaceTextureUtility
    {
        public static Color[] SampleTextureReadable(Texture2D src, int targetW, int targetH)
        {
            return ReadTexturePixels(src, targetW, targetH, false);
        }

        internal static Color[] ReadTexturePixels(Texture2D src, int targetW, int targetH, bool linear)
        {
            if (src == null)
            {
                return null;
            }

            RenderTexture rt = RenderTexture.GetTemporary(targetW, targetH, 0, RenderTextureFormat.ARGB32,
                linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.Default);
            RenderTexture prev = RenderTexture.active;
            Texture2D readable = null;
            try
            {
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                readable = new Texture2D(targetW, targetH, TextureFormat.RGBA32, false, linear);
                readable.ReadPixels(new Rect(0, 0, targetW, targetH), 0, 0);
                readable.Apply();
                return readable.GetPixels();
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                if (readable != null)
                {
                    UnityEngine.Object.DestroyImmediate(readable);
                }
            }
        }

        private static Vector3[] SampleNormalVectorsReadable(
            Texture2D src,
            int targetW,
            int targetH)
        {
            if (src == null)
            {
                return null;
            }

            Color[] raw = ReadTexturePixels(src, targetW, targetH, true);

            if (raw == null ||
                raw.Length == 0)
            {
                return null;
            }
            float alphaVariance = 0f;
            float redVariance = 0f;
            float firstA = raw[0].a;
            float firstR = raw[0].r;

            int sampleStep =
                Mathf.Max(
                    1,
                    raw.Length /
                    1000);

            for (int i = 0;
                 i < raw.Length;
                 i += sampleStep)
            {
                alphaVariance +=
                    Mathf.Abs(
                        raw[i].a -
                        firstA);

                redVariance +=
                    Mathf.Abs(
                        raw[i].r -
                        firstR);
            }

            bool isDXTnm =
                alphaVariance >
                    redVariance &&
                firstR > 0.85f;

            Vector3[] normals =
                new Vector3[
                    raw.Length];

            for (int i = 0;
                 i < raw.Length;
                 i++)
            {
                float packedX =
                    isDXTnm
                        ? raw[i].a
                        : raw[i].r;

                float packedY =
                    raw[i].g;

                float x =
                    (packedX * 2f) -
                    1f;

                float y =
                    (packedY * 2f) -
                    1f;

                float z =
                    Mathf.Sqrt(
                        Mathf.Max(
                            0.0001f,
                            1f -
                            (x * x) -
                            (y * y)));

                Vector3 n =
                    new(
                        x,
                        y,
                        z);

                normals[i] =
                    n.sqrMagnitude >
                    1e-8f
                        ? n.normalized
                        : Vector3.forward;
            }

            return normals;
        }

        public static void EnsureTextureReadable(Texture2D tex)
        {
            if (tex == null)
            {
                return;
            }

            string path = AssetDatabase.GetAssetPath(tex);
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null && !importer.isReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
            }
        }

        public static void SaveTextureAsPNG(Texture2D tex, string assetPath)
        {
            if (tex == null || string.IsNullOrEmpty(assetPath))
            {
                return;
            }

            byte[] bytes = tex.EncodeToPNG();
            File.WriteAllBytes(assetPath, bytes);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        }

        private static void ApplyAndSaveMergedTexture(Texture2D result, Color32[] pixels, string savePath)
        {
            bool callerOwnsTexture = false;
            try
            {
                result.SetPixels32(pixels);
                result.Apply();
                if (string.IsNullOrEmpty(savePath)) callerOwnsTexture = true;
                else SaveTextureAsPNG(result, savePath);
            }
            finally
            {
                if (!callerOwnsTexture) UnityEngine.Object.DestroyImmediate(result);
            }
        }

        private sealed class OrganicPatchNoiseContext
        {
            public int basePeriod;
            public int midPeriod;
            public int finePeriod;
            public float[,] coarse;
            public float[,] mid;
            public float[,] fine;
            public float[,] warpX;
            public float[,] warpY;
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static OrganicPatchNoiseContext s_CachedOrganicContext;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static float s_CachedOrganicPatchScale = float.NaN;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static float s_CachedOrganicRatio = float.NaN;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static float s_CachedOrganicSoftness = float.NaN;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static float s_CachedOrganicIrregularity = float.NaN;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static float s_CachedOrganicThreshold;

        private static OrganicPatchNoiseContext CreateOrganicPatchNoiseContext(
            float patchScale)
        {
            int basePeriod =
                Mathf.Max(
                    2,
                    Mathf.RoundToInt(
                        patchScale));

            int midPeriod =
                Mathf.Max(
                    3,
                    basePeriod * 2);

            int finePeriod =
                Mathf.Max(
                    4,
                    basePeriod * 4);

            return new OrganicPatchNoiseContext
            {
                basePeriod = basePeriod,
                midPeriod = midPeriod,
                finePeriod = finePeriod,
                coarse = BuildPeriodicLattice(
                    basePeriod,
                    1337),
                mid = BuildPeriodicLattice(
                    midPeriod,
                    4451),
                fine = BuildPeriodicLattice(
                    finePeriod,
                    7919),
                warpX = BuildPeriodicLattice(
                    basePeriod,
                    12011),
                warpY = BuildPeriodicLattice(
                    basePeriod,
                    17027)
            };
        }

        private static float SampleOrganicPatchNoise(
            OrganicPatchNoiseContext context,
            float u,
            float v,
            float irregularity)
        {
            irregularity =
                Mathf.Clamp01(
                    irregularity);

            float warpX =
                (SamplePeriodicValueNoise(
                    u,
                    v,
                    context.basePeriod,
                    context.warpX) *
                 2f) -
                1f;

            float warpY =
                (SamplePeriodicValueNoise(
                    u + 0.371f,
                    v + 0.613f,
                    context.basePeriod,
                    context.warpY) *
                 2f) -
                1f;
            float warpAmount =
                Mathf.Lerp(
                    0.20f,
                    1.36f,
                    irregularity) /
                context.basePeriod;

            float warpedU =
                u +
                (warpX * warpAmount);

            float warpedV =
                v +
                (warpY * warpAmount);

            float coarse =
                SamplePeriodicValueNoise(
                    warpedU,
                    warpedV,
                    context.basePeriod,
                    context.coarse);

            float mid =
                SamplePeriodicValueNoise(
                    warpedU + 0.193f,
                    warpedV - 0.277f,
                    context.midPeriod,
                    context.mid);

            float fine =
                SamplePeriodicValueNoise(
                    warpedU - 0.119f,
                    warpedV + 0.431f,
                    context.finePeriod,
                    context.fine);

            float ridge =
                1f -
                Mathf.Abs(
                    (mid * 2f) -
                    1f);
            float coarseWeight =
                Mathf.Lerp(
                    0.75f,
                    0.35f,
                    irregularity);

            float midWeight =
                Mathf.Lerp(
                    0.20f,
                    0.30f,
                    irregularity);

            float fineWeight =
                Mathf.Lerp(
                    0.05f,
                    0.21f,
                    irregularity);

            float ridgeWeight =
                Mathf.Lerp(
                    0f,
                    0.14f,
                    irregularity);

            return Mathf.Clamp01(
                (coarse * coarseWeight) +
                (mid * midWeight) +
                (fine * fineWeight) +
                (ridge * ridgeWeight));
        }

        private static float GetOrganicBoundaryWidth(
            float blendSoftness,
            float ratio)
        {
            blendSoftness =
                Mathf.Clamp01(
                    blendSoftness);

            ratio =
                Mathf.Clamp01(
                    ratio);

            float minorityShare =
                Mathf.Min(
                    ratio,
                    1f - ratio);
            float minorityProtection =
                Mathf.Lerp(
                    0.42f,
                    1f,
                    Mathf.InverseLerp(
                        0.10f,
                        0.50f,
                        minorityShare));

            return Mathf.Lerp(
                       0f,
                       0.14f,
                       blendSoftness) *
                   minorityProtection;
        }

        private static float EvaluateOrganicProbabilityB(
            float noiseValue,
            float threshold,
            float boundaryWidth)
        {
            return boundaryWidth <=
                0.00001f
                ? noiseValue >
                    threshold
                        ? 1f
                        : 0f
                : Mathf.SmoothStep(
                0f,
                1f,
                Mathf.InverseLerp(
                    threshold -
                    boundaryWidth,
                    threshold +
                    boundaryWidth,
                    noiseValue));
        }

        private static float FindOrganicCoverageThreshold(
            OrganicPatchNoiseContext context,
            float ratio,
            float blendSoftness,
            float irregularity)
        {
            ratio =
                Mathf.Clamp(
                    ratio,
                    0.001f,
                    0.999f);

            float boundaryWidth =
                GetOrganicBoundaryWidth(
                    blendSoftness,
                    ratio);

            const int calibrationResolution =
                96;

            float[] samples =
                new float[
                    calibrationResolution *
                    calibrationResolution];

            int index =
                0;

            for (int y = 0;
                 y < calibrationResolution;
                 y++)
            {
                float v =
                    (y + 0.5f) /
                    calibrationResolution;

                for (int x = 0;
                     x < calibrationResolution;
                     x++)
                {
                    float u =
                        (x + 0.5f) /
                        calibrationResolution;

                    samples[index++] =
                        SampleOrganicPatchNoise(
                            context,
                            u,
                            v,
                            irregularity);
                }
            }
            float low =
                0f;

            float high =
                1f;

            for (int iteration = 0;
                 iteration < 18;
                 iteration++)
            {
                float candidate =
                    (low + high) *
                    0.5f;

                double expectedB =
                    0.0;

                for (int i = 0;
                     i < samples.Length;
                     i++)
                {
                    expectedB +=
                        EvaluateOrganicProbabilityB(
                            samples[i],
                            candidate,
                            boundaryWidth);
                }

                expectedB /=
                    samples.Length;

                if (expectedB >
                    ratio)
                {
                    low =
                        candidate;
                }
                else
                {
                    high =
                        candidate;
                }
            }

            return (low + high) *
                0.5f;
        }

        private static void GetOrganicPatchSettings(
            float patchScale,
            float ratio,
            float blendSoftness,
            float irregularity,
            out OrganicPatchNoiseContext context,
            out float threshold)
        {
            if (s_CachedOrganicContext == null ||
                float.IsNaN(
                    s_CachedOrganicPatchScale) ||
                Mathf.Abs(
                    s_CachedOrganicPatchScale -
                    patchScale) >
                0.0001f)
            {
                s_CachedOrganicContext =
                    CreateOrganicPatchNoiseContext(
                        patchScale);

                s_CachedOrganicPatchScale =
                    patchScale;

                s_CachedOrganicRatio =
                    float.NaN;

                s_CachedOrganicSoftness =
                    float.NaN;

                s_CachedOrganicIrregularity =
                    float.NaN;
            }

            ratio =
                Mathf.Clamp01(
                    ratio);

            blendSoftness =
                Mathf.Clamp01(
                    blendSoftness);

            irregularity =
                Mathf.Clamp01(
                    irregularity);

            if (float.IsNaN(
                    s_CachedOrganicRatio) ||
                float.IsNaN(
                    s_CachedOrganicSoftness) ||
                float.IsNaN(
                    s_CachedOrganicIrregularity) ||
                Mathf.Abs(
                    s_CachedOrganicRatio -
                    ratio) >
                0.0001f ||
                Mathf.Abs(
                    s_CachedOrganicSoftness -
                    blendSoftness) >
                0.0001f ||
                Mathf.Abs(
                    s_CachedOrganicIrregularity -
                    irregularity) >
                0.0001f)
            {
                s_CachedOrganicThreshold =
                    FindOrganicCoverageThreshold(
                        s_CachedOrganicContext,
                        ratio,
                        blendSoftness,
                        irregularity);

                s_CachedOrganicRatio =
                    ratio;

                s_CachedOrganicSoftness =
                    blendSoftness;

                s_CachedOrganicIrregularity =
                    irregularity;
            }

            context =
                s_CachedOrganicContext;

            threshold =
                s_CachedOrganicThreshold;
        }

        private static float GetOrganicBlendWeightB(
            OrganicPatchNoiseContext context,
            float threshold,
            float blendSoftness,
            float ratio,
            float irregularity,
            float u,
            float v,
            bool hardEdge = false)
        {
            float noiseValue =
                SampleOrganicPatchNoise(
                    context,
                    u,
                    v,
                    irregularity);

            float boundaryWidth =
                hardEdge
                    ? 0f
                    : GetOrganicBoundaryWidth(
                        blendSoftness,
                        ratio);

            return EvaluateOrganicProbabilityB(
                noiseValue,
                threshold,
                boundaryWidth);
        }

        private static Vector2 RotateTextureVector(Vector2 v, int rotation)
        {
            return (rotation & 3) switch
            {
                1 => new Vector2(-v.y, v.x),
                2 => -v,
                3 => new Vector2(v.y, -v.x),
                _ => v,
            };
        }

        private static Color[] RepeatSamples(Color[] pixels, int width, int height, float scale, int rotation = 0)
        {
            if (pixels == null || (Mathf.Approximately(scale, 1f) && rotation == 0))
            {
                return pixels;
            }

            Color[] result = new Color[pixels.Length];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    Vector2 uv = RotateTextureVector(new Vector2((x + .5f) / width * scale, (y + .5f) / height * scale), rotation);
                    float sx = (Mathf.Repeat(uv.x, 1f) * width) - .5f;
                    float sy = (Mathf.Repeat(uv.y, 1f) * height) - .5f;
                    int ix = Mathf.FloorToInt(sx), iy = Mathf.FloorToInt(sy);
                    int x0 = (ix + width) % width, x1 = (x0 + 1) % width;
                    int y0 = (iy + height) % height, y1 = (y0 + 1) % height;
                    result[(y * width) + x] = Color.Lerp(
                        Color.Lerp(pixels[(y0 * width) + x0], pixels[(y0 * width) + x1], sx - ix),
                        Color.Lerp(pixels[(y1 * width) + x0], pixels[(y1 * width) + x1], sx - ix), sy - iy);
                }
            }

            return result;
        }

        private static Vector3[] RepeatNormals(Vector3[] normals, int width, int height, float scale, int rotation = 0)
        {
            if (normals == null || (Mathf.Approximately(scale, 1f) && rotation == 0))
            {
                return normals;
            }

            Color[] values = new Color[normals.Length];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = new Color(normals[i].x, normals[i].y, normals[i].z);
            }

            values = RepeatSamples(values, width, height, scale, rotation);
            for (int i = 0; i < values.Length; i++)
            {
                Vector2 xy = RotateTextureVector(new Vector2(values[i].r, values[i].g), (4 - rotation) & 3);
                normals[i] = new Vector3(xy.x, xy.y, values[i].b).normalized;
            }
            return normals;
        }

        public static Texture2D MergeTexturesPatchwork(
            Texture2D texA,
            Texture2D texB,
            float ratio,
            float patchScale,
            bool isNormalMap,
            bool hardEdge,
            bool sRGB,
            string savePath,
            float blendSoftness = 0.33f,
            float patchIrregularity = 0.5f,
            float scaleA = 1f, float scaleB = 1f, Color? missingA = null, Color? missingB = null, int minimumResolution = 1, int rotationA = 0, int rotationB = 0)
        {
            if (texA == null &&
                texB == null && missingA == null && missingB == null)
            {
                return null;
            }

            if (texA == null && missingA == null)
            {
                return texB;
            }

            if (texB == null && missingB == null)
            {
                return texA;
            }


            int targetW =
                Mathf.Max(
                    texA != null ? texA.width : 1,
                    texB != null ? texB.width : 1);

            int targetH =
                Mathf.Max(
                    texA != null ? texA.height : 1,
                    texB != null ? texB.height : 1);

            targetW = Mathf.Max(targetW, minimumResolution);
            targetH = Mathf.Max(targetH, minimumResolution);

            Color[] pixelsA =
                isNormalMap
                    ? null
                    : SampleTextureReadable(
                        texA,
                        targetW,
                        targetH);

            Color[] pixelsB =
                isNormalMap
                    ? null
                    : SampleTextureReadable(
                        texB,
                        targetW,
                        targetH);

            Vector3[] normalsA =
                isNormalMap
                    ? SampleNormalVectorsReadable(
                        texA,
                        targetW,
                        targetH)
                    : null;

            Vector3[] normalsB =
                isNormalMap
                    ? SampleNormalVectorsReadable(
                        texB,
                        targetW,
                        targetH)
                    : null;

            if (isNormalMap)
            {
                if (texA == null) { normalsA = new Vector3[targetW * targetH]; System.Array.Fill(normalsA, Vector3.forward); }
                if (texB == null) { normalsB = new Vector3[targetW * targetH]; System.Array.Fill(normalsB, Vector3.forward); }
                normalsA = RepeatNormals(normalsA, targetW, targetH, scaleA, rotationA);
                normalsB = RepeatNormals(normalsB, targetW, targetH, scaleB, rotationB);
            }
            else
            {
                if (texA == null) { pixelsA = new Color[targetW * targetH]; System.Array.Fill(pixelsA, missingA ?? Color.black); }
                if (texB == null) { pixelsB = new Color[targetW * targetH]; System.Array.Fill(pixelsB, missingB ?? Color.black); }
                pixelsA = RepeatSamples(pixelsA, targetW, targetH, scaleA, rotationA);
                pixelsB = RepeatSamples(pixelsB, targetW, targetH, scaleB, rotationB);
            }

            if (isNormalMap)
            {
                if (normalsA == null ||
                    normalsB == null)
                {
                    return null;
                }
            }
            else if (pixelsA == null ||
                     pixelsB == null)
            {
                return null;
            }

            ratio =
                Mathf.Clamp01(
                    ratio);

            blendSoftness =
                Mathf.Clamp01(
                    blendSoftness);

            patchIrregularity =
                Mathf.Clamp01(
                    patchIrregularity);

            GetOrganicPatchSettings(
                patchScale,
                ratio,
                blendSoftness,
                patchIrregularity,
                out OrganicPatchNoiseContext patchContext,
                out float threshold);

            Color32[] merged =
                new Color32[
                    targetW *
                    targetH];

            for (int y = 0;
                 y < targetH;
                 y++)
            {
                float v =
                    y /
                    (float)Mathf.Max(
                        1,
                        targetH - 1);

                for (int x = 0;
                     x < targetW;
                     x++)
                {
                    float u =
                        x /
                        (float)Mathf.Max(
                            1,
                            targetW - 1);

                    int i =
                        (y * targetW) +
                        x;

                    float weightB =
                        GetOrganicBlendWeightB(
                            patchContext,
                            threshold,
                            blendSoftness,
                            ratio,
                            patchIrregularity,
                            u,
                            v,
                            hardEdge);

                    if (isNormalMap)
                    {
                        Vector3 blended =
                            Vector3.Lerp(
                                normalsA[i],
                                normalsB[i],
                                weightB);

                        if (blended.sqrMagnitude >
                            1e-8f)
                        {
                            blended.Normalize();
                        }
                        else
                        {
                            blended =
                                Vector3.forward;
                        }

                        merged[i] =
                            new Color32(
                                (byte)(
                                    Mathf.Clamp01(
                                        (blended.x *
                                         0.5f) +
                                        0.5f) *
                                    255f),
                                (byte)(
                                    Mathf.Clamp01(
                                        (blended.y *
                                         0.5f) +
                                        0.5f) *
                                    255f),
                                (byte)(
                                    Mathf.Clamp01(
                                        (blended.z *
                                         0.5f) +
                                        0.5f) *
                                    255f),
                                255);
                    }
                    else
                    {
                        merged[i] =
                            Color32.Lerp(
                                pixelsA[i],
                                pixelsB[i],
                                weightB);
                    }
                }
            }

            Texture2D result =
                new(
                    targetW,
                    targetH,
                    TextureFormat.RGBA32,
                    true);

            ApplyAndSaveMergedTexture(result, merged, savePath);
            if (string.IsNullOrEmpty(savePath)) return result;

            TextureImporter importer =
                AssetImporter.GetAtPath(
                    savePath)
                as TextureImporter;

            if (importer != null)
            {
                importer.textureType =
                    isNormalMap
                        ? TextureImporterType.NormalMap
                        : TextureImporterType.Default;

                importer.sRGBTexture =
                    !isNormalMap && sRGB;

                importer.alphaSource =
                    isNormalMap
                        ? TextureImporterAlphaSource.None
                        : TextureImporterAlphaSource.FromInput;

                importer.alphaIsTransparency =
                    false;

                importer.textureCompression =
                    TextureImporterCompression.Uncompressed;

                importer.mipmapEnabled =
                    true;

                importer.SaveAndReimport();
            }

            return AssetDatabase
                .LoadAssetAtPath<Texture2D>(
                    savePath);
        }
        public static void GetMergedRampDomains(
            float ratio,
            out float aMax,
            out float bMin)
        {
            _ = ratio;

            const float split =
                0.5f;
            const float desiredGap =
                4f /
                255f;

            float halfGap =
                desiredGap *
                0.5f;

            aMax =
                split -
                halfGap;

            bMin =
                split +
                halfGap;
        }
        public static Texture2D MergeScalarTexturesIntoRampDomains(
            Texture2D texA,
            Texture2D texB,
            bool invertA,
            bool invertB,
            float ratio,
            float patchScale,
            string savePath,
            out float preNormalizeMin,
            out float preNormalizeMax,
            float blendSoftness = 0.33f,
            float patchIrregularity = 0.5f,
            float scaleA = 1f, float scaleB = 1f, int minimumResolution = 1, int rotationA = 0, int rotationB = 0)
        {
            preNormalizeMin =
                0f;

            preNormalizeMax =
                1f;

            if (texA == null &&
                texB == null && minimumResolution <= 1)
            {
                return null;
            }

            int targetW =
                Mathf.Max(
                    texA != null
                        ? texA.width
                        : 1,
                    texB != null
                        ? texB.width
                        : 1);

            int targetH =
                Mathf.Max(
                    texA != null
                        ? texA.height
                        : 1,
                    texB != null
                        ? texB.height
                        : 1);

            targetW = Mathf.Max(targetW, minimumResolution);
            targetH = Mathf.Max(targetH, minimumResolution);

            Color[] pixelsA =
                texA != null
                    ? SampleTextureReadable(
                        texA,
                        targetW,
                        targetH)
                    : null;

            Color[] pixelsB =
                texB != null
                    ? SampleTextureReadable(
                        texB,
                        targetW,
                        targetH)
                    : null;

            if ((texA != null &&
                 pixelsA == null) ||
                (texB != null &&
                 pixelsB == null))
            {
                return null;
            }

            static void FindRange(
                Color[] pixels,
                out float minValue,
                out float maxValue)
            {
                if (pixels == null ||
                    pixels.Length == 0)
                {
                    minValue = 0f;
                    maxValue = 1f;
                    return;
                }

                minValue =
                    float.MaxValue;

                maxValue =
                    float.MinValue;

                for (int i = 0;
                     i < pixels.Length;
                     i++)
                {
                    float h =
                        pixels[i].grayscale;

                    if (h < minValue)
                    {
                        minValue =
                            h;
                    }

                    if (h > maxValue)
                    {
                        maxValue =
                            h;
                    }
                }

                if (maxValue - minValue <
                    0.0001f)
                {
                    minValue = 0f;
                    maxValue = 1f;
                }
            }

            FindRange(
                pixelsA,
                out float minA,
                out float maxA);

            FindRange(
                pixelsB,
                out float minB,
                out float maxB);

            pixelsA = RepeatSamples(pixelsA, targetW, targetH, scaleA, rotationA);
            pixelsB = RepeatSamples(pixelsB, targetW, targetH, scaleB, rotationB);

            float rangeA =
                Mathf.Max(
                    0.0001f,
                    maxA -
                    minA);

            float rangeB =
                Mathf.Max(
                    0.0001f,
                    maxB -
                    minB);

            GetMergedRampDomains(
                ratio,
                out float aMax,
                out float bMin);

            patchIrregularity =
                Mathf.Clamp01(
                    patchIrregularity);

            GetOrganicPatchSettings(
                patchScale,
                ratio,
                blendSoftness,
                patchIrregularity,
                out OrganicPatchNoiseContext patchContext,
                out float threshold);

            float[] mergedScalar =
                new float[
                    targetW *
                    targetH];

            float minMerged =
                float.MaxValue;

            float maxMerged =
                float.MinValue;

            for (int y = 0;
                 y < targetH;
                 y++)
            {
                float v =
                    y /
                    (float)Mathf.Max(
                        1,
                        targetH - 1);

                for (int x = 0;
                     x < targetW;
                     x++)
                {
                    float u =
                        x /
                        (float)Mathf.Max(
                            1,
                            targetW - 1);

                    int i =
                        (y * targetW) +
                        x;

                    float weightB =
                        GetOrganicBlendWeightB(
                            patchContext,
                            threshold,
                            blendSoftness,
                            ratio,
                            patchIrregularity,
                            u,
                            v);

                    float scalarA = aMax * .5f;

                    float scalarB = (bMin + 1f) * .5f;

                    bool hasA =
                        pixelsA != null;

                    bool hasB =
                        pixelsB != null;

                    if (hasA)
                    {
                        float normalizedA =
                            Mathf.Clamp01(
                                (pixelsA[i]
                                 .grayscale -
                                 minA) /
                                rangeA);

                        if (invertA)
                        {
                            normalizedA =
                                1f -
                                normalizedA;
                        }

                        scalarA =
                            Mathf.Lerp(
                                0f,
                                aMax,
                                normalizedA);
                    }

                    if (hasB)
                    {
                        float normalizedB =
                            Mathf.Clamp01(
                                (pixelsB[i]
                                 .grayscale -
                                 minB) /
                                rangeB);

                        if (invertB)
                        {
                            normalizedB =
                                1f -
                                normalizedB;
                        }

                        scalarB =
                            Mathf.Lerp(
                                bMin,
                                1f,
                                normalizedB);
                    }

                    float sourceScalar = Mathf.Lerp(scalarA, scalarB, weightB);

                    mergedScalar[i] =
                        sourceScalar;

                    if (sourceScalar <
                        minMerged)
                    {
                        minMerged =
                            sourceScalar;
                    }

                    if (sourceScalar >
                        maxMerged)
                    {
                        maxMerged =
                            sourceScalar;
                    }
                }
            }

            if (maxMerged - minMerged <
                0.0001f)
            {
                minMerged = 0f;
                maxMerged = 1f;
            }

            preNormalizeMin =
                minMerged;

            preNormalizeMax =
                maxMerged;

            float mergedRange =
                Mathf.Max(
                    0.0001f,
                    maxMerged -
                    minMerged);

            Color32[] output =
                new Color32[
                    mergedScalar.Length];

            for (int i = 0;
                 i < mergedScalar.Length;
                 i++)
            {
                float normalized =
                    Mathf.Clamp01(
                        (mergedScalar[i] -
                         minMerged) /
                        mergedRange);

                byte h =
                    (byte)Mathf.Clamp(
                        Mathf.RoundToInt(
                            normalized *
                            255f),
                        0,
                        255);

                output[i] =
                    new Color32(
                        h,
                        h,
                        h,
                        255);
            }

            Texture2D result =
                new(
                    targetW,
                    targetH,
                    TextureFormat.RGBA32,
                    true);

            ApplyAndSaveMergedTexture(result, output, savePath);
            if (string.IsNullOrEmpty(savePath)) return result;

            TextureImporter importer =
                AssetImporter.GetAtPath(
                    savePath)
                as TextureImporter;

            if (importer != null)
            {
                importer.textureType =
                    TextureImporterType.Default;

                importer.sRGBTexture =
                    false;

                importer.alphaSource =
                    TextureImporterAlphaSource.None;

                importer.textureCompression =
                    TextureImporterCompression.Uncompressed;

                importer.mipmapEnabled =
                    false;

                importer.SaveAndReimport();
            }

            return AssetDatabase
                .LoadAssetAtPath<Texture2D>(
                    savePath);
        }

        private static float[,] BuildPeriodicLattice(int period, int seed)
        {
            period = Mathf.Max(1, period);
            System.Random rng = new(seed);
            float[,] lattice = new float[period, period];
            for (int y = 0; y < period; y++)
            {
                for (int x = 0; x < period; x++)
                {
                    lattice[x, y] = (float)rng.NextDouble();
                }
            }
            return lattice;
        }

        private static float SamplePeriodicValueNoise(float u, float v, int period, float[,] lattice)
        {
            float px = u * period;
            float py = v * period;

            int x0 = (int)Mathf.Floor(px) % period;
            if (x0 < 0)
            {
                x0 += period;
            }

            int y0 = (int)Mathf.Floor(py) % period;
            if (y0 < 0)
            {
                y0 += period;
            }

            int x1 = (x0 + 1) % period;
            int y1 = (y0 + 1) % period;

            float fx = px - Mathf.Floor(px);
            float fy = py - Mathf.Floor(py);
            float sx = fx * fx * (3f - (2f * fx));
            float sy = fy * fy * (3f - (2f * fy));

            float ix0 = Mathf.Lerp(lattice[x0, y0], lattice[x1, y0], sx);
            float ix1 = Mathf.Lerp(lattice[x0, y1], lattice[x1, y1], sx);
            return Mathf.Lerp(ix0, ix1, sy);
        }
    }
}
