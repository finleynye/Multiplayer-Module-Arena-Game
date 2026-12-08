using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static class DPT_GroundAtlasCompiler
    {
        public const string DefaultSystemDir = "Assets/DPTGames/Vertex_3D_Terrain/System_Files";
        public const string MicroAtlasFilename = "SYS_Grounds_MicroAtlas.png";
        public const string DetailArrayFilename = "SYS_Grounds_DetailArray.asset";
        public const string NormalArrayFilename = "SYS_Grounds_NormalArray.asset";

        public const string SharedMaterialFolder = "Assets/DPTGames/Vertex_3D_Terrain/Data/Shared_Materials";
        public const string DefaultMaterialPrefix = "Vertex3DTerrain_Default";
        public const string DefaultMaterialPath = SharedMaterialFolder + "/MAT_Vertex3DTerrain_Default.mat";

        public static string GetMaterialOutputFolderAndPrefix(Material material, out string prefix)
        {
            prefix = DefaultMaterialPrefix;
            string path = material != null ? AssetDatabase.GetAssetPath(material) : null;
            if (string.IsNullOrEmpty(path)) return SharedMaterialFolder;
            string folder = Path.GetDirectoryName(path).Replace('\\', '/');
            if (path == DefaultMaterialPath) return folder;
            string name = Path.GetFileNameWithoutExtension(path);
            prefix = name.StartsWith("MAT_") ? name[4..] : name;
            if (material.HasProperty("_Ground_Micro_Atlas") && material.HasProperty("_Ground_Detail_Array"))
            {
                string atlas = AssetDatabase.GetAssetPath(material.GetTexture("_Ground_Micro_Atlas"));
                string detail = AssetDatabase.GetAssetPath(material.GetTexture("_Ground_Detail_Array"));
                const string ending = "_MicroAtlas.png";
                string atlasName = Path.GetFileName(atlas);
                if (atlasName.StartsWith("SYS_") && atlasName.EndsWith(ending) &&
                    Path.GetDirectoryName(atlas)?.Replace('\\', '/') == folder)
                {
                    string existing = atlasName.Substring(4, atlasName.Length - 4 - ending.Length);
                    if (detail == folder + "/SYS_" + existing + "_DetailArray.asset") prefix = existing;
                }
            }
            return folder;
        }

        internal static string NormalizeSharedOutputPrefix(string folder, string prefix, Material material)
        {
            return folder.Replace('\\', '/').TrimEnd('/') == SharedMaterialFolder && prefix == "Shared" &&
                (material == null || AssetDatabase.GetAssetPath(material) == DefaultMaterialPath)
                ? DefaultMaterialPrefix : prefix;
        }

        public static void BindCompiledAssetsToMaterial(Material mat, Texture2D microAtlas, Texture2DArray detailArray, int groundCount)
        {
            if (mat == null)
            {
                return;
            }

            if (mat.HasProperty("_Ground_Micro_Atlas") && microAtlas != null)
            {
                mat.SetTexture("_Ground_Micro_Atlas", microAtlas);
            }

            if (mat.HasProperty("_Ground_Detail_Array") && detailArray != null)
            {
                mat.SetTexture("_Ground_Detail_Array", detailArray);
            }

            if (mat.HasProperty("_Total_Grounds_Count"))
            {
                mat.SetFloat("_Total_Grounds_Count", groundCount);
            }

            EditorUtility.SetDirty(mat);
        }

        public static void ConfigureVCTerrainMaterial(GameObject go)
        {
            if (go == null || !go.TryGetComponent(out MeshRenderer mr))
            {
                return;
            }

            Material mat = mr.sharedMaterial;
            Shader vcShader = Shader.Find("Shader Graphs/SH_DPT_VCTerrain");

            if (mat == null || mat.shader != vcShader)
            {
                const string defaultMatPath = "Assets/DPTGames/Vertex_3D_Terrain/Data/Shared_Materials/MAT_Vertex3DTerrain_Default.mat";
                Material masterMat = AssetDatabase.LoadAssetAtPath<Material>(defaultMatPath);
                if (masterMat != null)
                {
                    Undo.RegisterCompleteObjectUndo(mr, "Assign VCTerrain Material");
                    mr.sharedMaterial = masterMat;
                    mat = masterMat;
                }
                else if (vcShader != null)
                {
                    Undo.RegisterCompleteObjectUndo(mr, "Create VCTerrain Material");
                    mat = new Material(vcShader) { name = $"{go.name}_VCTerrain_Mat" };
                    mr.sharedMaterial = mat;
                }
            }

            if (mat == null)
            {
                return;
            }

            Undo.RegisterCompleteObjectUndo(mat, "Configure VCTerrain Material");
            if (vcShader != null && mat.shader != vcShader)
            {
                mat.shader = vcShader;
            }

            EditorUtility.SetDirty(mat);
            EditorUtility.SetDirty(mr);
        }
        public static void ApplyPipelineModeToObjects(IReadOnlyList<GameObject> targets, SurfacePipelineMode mode, DPT_BiomeLibrary library)
        {
            if (targets == null)
            {
                return;
            }

            for (int i = 0; i < targets.Count; i++)
            {
                GameObject obj = targets[i];
                if (obj == null)
                {
                    continue;
                }

                MeshRenderer mr = obj.GetComponent<MeshRenderer>();
                if (mr == null || mr.sharedMaterial == null)
                {
                    continue;
                }

                MeshFilter mf = obj.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    bool isAlreadyDirect = false;
                    List<Vector4> uv2Check = new();
                    mf.sharedMesh.GetUVs(2, uv2Check);
                    if (uv2Check.Count > 0 && uv2Check[0].y > -90f)
                    {
                        isAlreadyDirect = true;
                    }

                    if (mode == SurfacePipelineMode.DirectVertexColor && !isAlreadyDirect)
                    {
                        DPT_GroundBrushUtility.InitializeOrConvertMeshToDirectMode(mf.sharedMesh, library, 0);
                        EditorUtility.SetDirty(mf.sharedMesh);
                    }
                    else if (mode == SurfacePipelineMode.TerrainAtlas && isAlreadyDirect)
                    {
                        DPT_GroundBrushUtility.InitializeOrConvertMeshToTerrainAtlasMode(mf.sharedMesh);
                        EditorUtility.SetDirty(mf.sharedMesh);
                    }
                }

                EditorUtility.SetDirty(obj);
            }
        }

        public static int[] GetBiomeSliceMapping(DPT_BiomeLibrary library, out int uniqueSliceCount)
        {
            if (library == null || library.terrainBiomes == null || library.terrainBiomes.Count == 0)
            {
                uniqueSliceCount = 0;
                return System.Array.Empty<int>();
            }

            int count = library.terrainBiomes.Count;
            int[] mapping = new int[count];
            System.Collections.Generic.Dictionary<string, int> keyToSlice = new();

            for (int i = 0; i < count; i++)
            {
                BiomePreset b = library.terrainBiomes[i];
                if (b == null)
                {
                    mapping[i] = 0;
                    continue;
                }

                Texture2D hTex = b.detailTexture != null ? b.detailTexture : b.sourceRGBTexture;
                string key = string.Format("{0}|{1}|{2}|{3}|{4}|{5}|{6}|{7}|{8}|{9}|{10}",
                    GetTexKey(hTex),
                    GetTexKey(b.normalMap),
                    b.invertHeight,
                    b.pbrInputMode,
                    GetTexKey(b.packedPBRMap),
                    b.packedMapping,
                    GetTexKey(b.metallicMap),
                    GetTexKey(b.smoothnessMap),
                    b.isRoughnessMap,
                    GetTexKey(b.emissiveMaskMap),
                    (b.pbrInputMode == PBRTextureInputMode.PackedTexture && b.packedPBRMap != null) || b.smoothnessMap != null ? 0f : b.roughness);

                if (keyToSlice.TryGetValue(key, out int existing))
                {
                    mapping[i] = existing;
                }
                else
                {
                    int newSlice = keyToSlice.Count;
                    keyToSlice[key] = newSlice;
                    mapping[i] = newSlice;
                }
            }

            uniqueSliceCount = Mathf.Max(1, keyToSlice.Count);
            return mapping;
        }

        private static string GetTexKey(Texture2D tex)
        {
            if (tex == null)
            {
                return "null";
            }

            string path = AssetDatabase.GetAssetPath(tex);
            return string.IsNullOrEmpty(path) ? tex.GetEntityId().ToString() : path;
        }

        private static float EncodeMicroAtlasLinearScalar(float value)
        {
            return Mathf.LinearToGammaSpace(Mathf.Clamp01(value));
        }

        public static Texture2D BuildMicroAtlasTexture(
            DPT_BiomeLibrary library,
            int rampWidth = 128,
            int rowsPerGround = 4,
            string textureName = "DPT_Ground_MicroAtlas")
        {
            if (library == null || library.terrainBiomes == null || library.terrainBiomes.Count == 0)
            {
                return null;
            }

            int groundCount = library.terrainBiomes.Count;
            int totalHeight = groundCount * rowsPerGround;
            int[] sliceMapping = GetBiomeSliceMapping(library, out _);
            Texture2D microAtlas = new(rampWidth, totalHeight, TextureFormat.RGBA32, false, false)
            {
                name = textureName,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };

            for (int gIdx = 0; gIdx < groundCount; gIdx++)
            {
                BiomePreset preset = library.terrainBiomes[gIdx];
                if (preset == null)
                {
                    continue;
                }

                Gradient ramp = preset.colorRamp;
                Texture2D mergedLookup = preset.mergedRampLookup != null && preset.mergedRampLookup.isReadable &&
                    preset.mergedRampSignature == preset.GetRampSignature() ? preset.mergedRampLookup : null;
                Color[] rampRow = new Color[rampWidth];
                for (int x = 0; x < rampWidth; x++)
                {
                    float t = (float)x / (rampWidth - 1);
                    if (preset.invertHeight)
                    {
                        t = 1f - t;
                    }

                    rampRow[x] = mergedLookup != null
                        ? BiomePreset.SampleRampLookup(mergedLookup, t)
                        : ramp != null ? ramp.Evaluate(t) : Color.white;
                }

                int startY = gIdx * rowsPerGround;
                for (int r = 0; r < 3; r++)
                {
                    int currentY = startY + r;
                    for (int x = 0; x < rampWidth; x++)
                    {
                        microAtlas.SetPixel(x, currentY, rampRow[x]);
                    }
                }

                int emissiveY = startY + 3;
                int sliceIdx = (sliceMapping != null && gIdx < sliceMapping.Length) ? sliceMapping[gIdx] : gIdx;
                Color emissiveTint = new(
                    preset.emissiveColor.r * preset.emissiveIntensity,
                    preset.emissiveColor.g * preset.emissiveIntensity,
                    preset.emissiveColor.b * preset.emissiveIntensity,
                    sliceIdx / 255.0f
                );
                for (int x = 0; x < rampWidth / 2; x++)
                {
                    microAtlas.SetPixel(x, emissiveY, emissiveTint);
                }

                bool hasPackedTexture =
                    (preset.pbrInputMode == PBRTextureInputMode.PackedTexture && preset.packedPBRMap != null) ||
                    (preset.pbrInputMode == PBRTextureInputMode.SeparateTextures &&
                     (preset.metallicMap != null || preset.smoothnessMap != null));

                float antiTilingVal =
                    (preset.enableTileRotation && preset.antiTilingAmount > 0.001f)
                        ? preset.antiTilingAmount
                        : 0.0f;
                int packedFlags = Mathf.Clamp(preset.textureRotation, 0, 3) | 16;
                if (preset.emissiveMaskMap != null) packedFlags |= 4;

                Color parallaxParams = new(
                    EncodeMicroAtlasLinearScalar(preset.parallaxDepthScale * 0.5f),
                    EncodeMicroAtlasLinearScalar(preset.normalStrength * 0.5f),
                    EncodeMicroAtlasLinearScalar(antiTilingVal),
                    (hasPackedTexture ? 255 - packedFlags : packedFlags) / 255f);
                for (int x = rampWidth / 2; x < rampWidth * 3 / 4; x++)
                {
                    microAtlas.SetPixel(x, emissiveY, parallaxParams);
                }

                float normScale = Mathf.Clamp01(
                    (Mathf.Log(Mathf.Max(0.01f, preset.tilingScale), 2f) + 6f) / 12f);
                float smoothMult = Mathf.Clamp(1.0f - preset.roughness, 0f, 2f);
                Color biomeParams = new(
                    EncodeMicroAtlasLinearScalar(normScale),
                    EncodeMicroAtlasLinearScalar(preset.ambientOcclusion * 0.5f),
                    EncodeMicroAtlasLinearScalar(smoothMult * 0.5f),
                    preset.metallic * 0.5f);
                for (int x = rampWidth * 3 / 4; x < rampWidth; x++)
                {
                    microAtlas.SetPixel(x, emissiveY, biomeParams);
                }
            }

            microAtlas.Apply(false, false);
            return microAtlas;
        }

        public static Texture2D CompileMicroAtlas(
            DPT_BiomeLibrary library,
            string folderPath = DefaultSystemDir,
            string filename = MicroAtlasFilename,
            int rampWidth = 128,
            int rowsPerGround = 4)
        {
            Texture2D microAtlas = BuildMicroAtlasTexture(
                library,
                rampWidth,
                rowsPerGround,
                Path.GetFileNameWithoutExtension(filename));

            if (microAtlas == null)
            {
                return null;
            }

            string fullPath = folderPath + "/" + filename;

            byte[] pngBytes;
            try
            {
                EnsureDirectoryExists(folderPath);
                pngBytes = microAtlas.EncodeToPNG();
            }
            finally { UnityEngine.Object.DestroyImmediate(microAtlas); }
            File.WriteAllBytes(fullPath, pngBytes);
            AssetDatabase.ImportAsset(fullPath, ImportAssetOptions.ForceUpdate);

            TextureImporter importer = AssetImporter.GetAtPath(fullPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.npotScale = TextureImporterNPOTScale.None;

                importer.SaveAndReimport();
            }

            Texture2D compiled = AssetDatabase.LoadAssetAtPath<Texture2D>(fullPath);
            if (compiled != null)
            {
                DPT_UndoUtility.NotifyBiomeOutputCompiled(library, folderPath, filename, detail: false);
            }

            return compiled;
        }

        public struct SourceResolutionStats
        {
            public int minResolution;
            public int maxResolution;
            public int resolvedResolution;
            public string minPresetName;
            public string minTextureType;
            public bool hasUpscaleWarning;
            public int targetResolution;
        }

        public static SourceResolutionStats AnalyzeSourceResolutions(DPT_BiomeLibrary library)
        {
            SourceResolutionStats stats = new()
            {
                minResolution = 8192,
                maxResolution = 256,
                resolvedResolution = 512,
                minPresetName = "",
                minTextureType = "",
                hasUpscaleWarning = false,
                targetResolution = 512
            };

            if (library == null || library.terrainBiomes == null || library.terrainBiomes.Count == 0)
            {
                stats.minResolution = 512;
                stats.maxResolution = 512;
                stats.resolvedResolution = 512;
                return stats;
            }

            int minFound = int.MaxValue;
            int maxFound = 0;

            for (int i = 0; i < library.terrainBiomes.Count; i++)
            {
                BiomePreset preset = library.terrainBiomes[i];
                if (preset == null)
                {
                    continue;
                }

                CheckTex(preset.detailTexture, preset.name, "Detail / Albedo");
                CheckTex(preset.sourceRGBTexture, preset.name, "Source RGB");
                CheckTex(preset.normalMap, preset.name, "Normal Map");
                CheckTex(preset.packedPBRMap, preset.name, "Packed PBR");
                CheckTex(preset.smoothnessMap, preset.name, "Smoothness");
                CheckTex(preset.metallicMap, preset.name, "Metallic");
            }

            void CheckTex(Texture2D tex, string presetName, string typeName)
            {
                if (tex == null)
                {
                    return;
                }

                int maxDim = Mathf.Max(tex.width, tex.height);
                if (maxDim < minFound)
                {
                    minFound = maxDim;
                    stats.minPresetName = presetName;
                    stats.minTextureType = typeName;
                }
                if (maxDim > maxFound)
                {
                    maxFound = maxDim;
                }
            }

            if (minFound == int.MaxValue)
            {
                minFound = 512;
                maxFound = 512;
            }

            stats.minResolution = minFound;
            stats.maxResolution = maxFound;

            int targetRes = (int)library.compileResolution;
            if (targetRes == 0)
            {
                int autoRes = Mathf.ClosestPowerOfTwo(minFound);
                stats.resolvedResolution = Mathf.Clamp(autoRes, 256, 4096);
                stats.targetResolution = stats.resolvedResolution;
                stats.hasUpscaleWarning = false;
            }
            else
            {
                stats.targetResolution = targetRes;
                stats.resolvedResolution = targetRes;
                stats.hasUpscaleWarning = targetRes > minFound;
            }

            return stats;
        }
        public static Texture2DArray CompileDetailArray(DPT_BiomeLibrary library, string folderPath = DefaultSystemDir, string filename = DetailArrayFilename, int resolution = -1)
        {
            if (library == null || library.terrainBiomes == null || library.terrainBiomes.Count == 0)
            {
                return null;
            }

            SourceResolutionStats stats = AnalyzeSourceResolutions(library);
            if (resolution <= 0)
            {
                resolution = stats.resolvedResolution;
            }

            int groundCount = library.terrainBiomes.Count;
            int[] sliceMapping = GetBiomeSliceMapping(library, out int totalSlices);
            bool generateMipmaps = library.generateMipmaps;
            TextureArrayCompression compMode = library.compressionMode;
            Color32[][] allSlices = new Color32[totalSlices][];
            bool[] sliceBaked = new bool[totalSlices];

            for (int gIdx = 0; gIdx < groundCount; gIdx++)
            {
                int sIdx = sliceMapping[gIdx];
                if (sliceBaked[sIdx])
                {
                    continue;
                }

                BiomePreset preset = library.terrainBiomes[gIdx];
                Color32[] slicePixels = new Color32[resolution * resolution];
                bool usePackedHeight = preset.detailTexture == null &&
                    preset.pbrInputMode == PBRTextureInputMode.PackedTexture && preset.packedPBRMap != null &&
                    preset.packedMapping == PackedChannelMapping.StandardUnity_MRAOHeight;
                Texture2D heightTex = preset.detailTexture != null ? preset.detailTexture : usePackedHeight ? null : preset.sourceRGBTexture;
                Color[] heightSrc = heightTex != null ? SampleTextureReadable(heightTex, resolution, resolution) : null;
                Color[] normSrc = preset.normalMap != null ? SampleNormalTextureReadable(preset.normalMap, resolution, resolution) : null;
                Color[] smoothSrc = null;
                Color[] metalSrc = null;
                Color[] packedSrc = null;

                if (preset.pbrInputMode == PBRTextureInputMode.PackedTexture && preset.packedPBRMap != null)
                {
                    packedSrc = SampleTextureReadable(preset.packedPBRMap, resolution, resolution);
                }
                else
                {
                    if (preset.smoothnessMap != null)
                    {
                        smoothSrc = SampleTextureReadable(preset.smoothnessMap, resolution, resolution);
                    }

                    if (preset.metallicMap != null)
                    {
                        metalSrc = SampleTextureReadable(preset.metallicMap, resolution, resolution);
                    }
                }

                Color[] emissiveMaskSrc = preset.emissiveMaskMap != null ? SampleTextureReadable(preset.emissiveMaskMap, resolution, resolution) : null;
                float fallbackSmooth = 1.0f - preset.roughness;
                float fallbackMetal = preset.metallic;
                float[] rawHeights = new float[resolution * resolution];
                float minH = float.MaxValue;
                float maxH = float.MinValue;

                for (int y = 0; y < resolution; y++)
                {
                    for (int x = 0; x < resolution; x++)
                    {
                        int p = (y * resolution) + x;
                        float h = 0.5f;

                        if (usePackedHeight && packedSrc != null)
                        {
                            h = Mathf.Clamp01(packedSrc[p].b);
                        }
                        else if (heightSrc != null)
                        {
                            Color c = heightSrc[p];
                            h = (0.299f * c.r) + (0.587f * c.g) + (0.114f * c.b);
                        }
                        else if (normSrc != null)
                        {
                            Color nc = normSrc[p];
                            float nx = (nc.r * 2f) - 1f;
                            float ny = (nc.g * 2f) - 1f;
                            float nz = Mathf.Sqrt(Mathf.Max(0.01f, 1f - (nx * nx) - (ny * ny)));

                            int xPrev = (x - 1 + resolution) % resolution;
                            int xNext = (x + 1) % resolution;
                            int yPrev = (y - 1 + resolution) % resolution;
                            int yNext = (y + 1) % resolution;

                            float dNx = normSrc[(y * resolution) + xNext].r - normSrc[(y * resolution) + xPrev].r;
                            float dNy = normSrc[(yNext * resolution) + x].g - normSrc[(yPrev * resolution) + x].g;
                            float divergence = -(dNx + dNy);

                            h = (nz * 0.4f) + (((divergence * 0.5f) + 0.5f) * 0.6f);
                        }

                        rawHeights[p] = h;
                        if (h < minH)
                        {
                            minH = h;
                        }

                        if (h > maxH)
                        {
                            maxH = h;
                        }
                    }
                }

                float hRange = Mathf.Max(0.001f, maxH - minH);
                bool hasEmissiveMap = preset.emissiveMaskMap != null;
                bool hasMetalMap =
                    (preset.pbrInputMode == PBRTextureInputMode.PackedTexture && preset.packedPBRMap != null) ||
                    (preset.pbrInputMode == PBRTextureInputMode.SeparateTextures && preset.metallicMap != null);

                for (int y = 0; y < resolution; y++)
                {
                    for (int x = 0; x < resolution; x++)
                    {
                        int p = (y * resolution) + x;

                        float smooth = fallbackSmooth;
                        if (packedSrc != null)
                        {
                            Color pc = packedSrc[p];
                            float texSmooth = pc.a;
                            switch (preset.packedMapping)
                            {
                                case PackedChannelMapping.StandardUnity_MRAO:
                                case PackedChannelMapping.StandardUnity_MRAOHeight:
                                    texSmooth = pc.a;
                                    break;
                                case PackedChannelMapping.StandardUnity_MRAR:
                                    texSmooth = 1.0f - pc.a;
                                    break;
                                case PackedChannelMapping.Unreal_ORM:
                                    texSmooth = 1.0f - pc.g;
                                    break;
                                case PackedChannelMapping.Custom:
                                    texSmooth = pc.g;
                                    break;
                            }
                            smooth = Mathf.Clamp01(texSmooth);
                        }
                        else if (smoothSrc != null)
                        {
                            float texSmooth = preset.isRoughnessMap ? (1.0f - smoothSrc[p].r) : smoothSrc[p].r;
                            smooth = Mathf.Clamp01(texSmooth);
                        }

                        float metal = fallbackMetal;
                        if (packedSrc != null)
                        {
                            Color pc = packedSrc[p];
                            float texMetal = pc.r;
                            switch (preset.packedMapping)
                            {
                                case PackedChannelMapping.StandardUnity_MRAO:
                                case PackedChannelMapping.StandardUnity_MRAOHeight:
                                case PackedChannelMapping.StandardUnity_MRAR:
                                case PackedChannelMapping.Custom:
                                    texMetal = pc.r;
                                    break;
                                case PackedChannelMapping.Unreal_ORM:
                                    texMetal = pc.b;
                                    break;
                            }
                            metal = Mathf.Clamp01(texMetal);
                        }
                        else if (metalSrc != null)
                        {
                            metal = Mathf.Clamp01(metalSrc[p].r);
                        }

                        float emissiveMask = emissiveMaskSrc != null ? Mathf.Max(emissiveMaskSrc[p].r, Mathf.Max(emissiveMaskSrc[p].g, emissiveMaskSrc[p].b)) : 1.0f;
                        float normHeight = Mathf.Clamp01((rawHeights[p] - minH) / hRange);
                        if (preset.invertHeight)
                        {
                            normHeight = 1f - normHeight;
                        }

                        float nx = 0.5f;
                        float ny = 0.5f;

                        if (normSrc != null)
                        {
                            nx = normSrc[p].r;
                            ny = normSrc[p].g;
                        }
                        else if (heightSrc != null || usePackedHeight)
                        {
                            int xPrev = (x - 1 + resolution) % resolution;
                            int xNext = (x + 1) % resolution;
                            int yPrev = (y - 1 + resolution) % resolution;
                            int yNext = (y + 1) % resolution;

                            float hL = usePackedHeight ? rawHeights[(y * resolution) + xPrev] : heightSrc[(y * resolution) + xPrev].grayscale;
                            float hR = usePackedHeight ? rawHeights[(y * resolution) + xNext] : heightSrc[(y * resolution) + xNext].grayscale;
                            float hD = usePackedHeight ? rawHeights[(yPrev * resolution) + x] : DHD(heightSrc, resolution, x, yPrev);
                            float hU = usePackedHeight ? rawHeights[(yNext * resolution) + x] : heightSrc[(yNext * resolution) + x].grayscale;

                            float heightSign = preset.invertHeight ? -1f : 1f;
                            float dHx = (hR - hL) * 2.5f * heightSign;
                            float dHy = (hU - hD) * 2.5f * heightSign;

                            nx = Mathf.Clamp01(0.5f - (dHx * 0.5f));
                            ny = Mathf.Clamp01(0.5f - (dHy * 0.5f));
                        }

                        float packedPbr;
                        if (hasEmissiveMap)
                        {
                            bool isE = emissiveMask > 0.5f;
                            packedPbr = isE ? (0.5f + (smooth * 0.498f)) : (smooth * 0.498f);
                        }
                        else if (hasMetalMap)
                        {
                            bool isM = metal > 0.5f;
                            packedPbr = isM ? (0.5f + (smooth * 0.498f)) : (smooth * 0.498f);
                        }
                        else
                        {
                            packedPbr = 0.5f + (smooth * 0.498f);
                        }

                        slicePixels[p] = new Color(nx, ny, normHeight, packedPbr);
                    }
                }
                allSlices[sIdx] = slicePixels;
                sliceBaked[sIdx] = true;
            }

            EnsureDirectoryExists(folderPath);
            string fullPath = folderPath + "/" + filename;

            Texture2DArray detailArray = null;
            try
            {

                if (compMode == TextureArrayCompression.Uncompressed_RGBA32)
                {
                    detailArray = new Texture2DArray(resolution, resolution, totalSlices, TextureFormat.RGBA32, generateMipmaps, true)
                    {
                        name = Path.GetFileNameWithoutExtension(filename),
                        filterMode = FilterMode.Bilinear,
                        wrapMode = TextureWrapMode.Repeat,
                        anisoLevel = 8
                    };

                    for (int s = 0; s < totalSlices; s++)
                    {
                        detailArray.SetPixels32(allSlices[s], s, 0);
                    }
                    detailArray.Apply(generateMipmaps, false);
                }
                else
                {
                    TextureFormat targetFormat = TextureFormat.DXT5;

                    detailArray = new Texture2DArray(resolution, resolution, totalSlices, targetFormat, generateMipmaps, true)
                    {
                        name = Path.GetFileNameWithoutExtension(filename),
                        filterMode = FilterMode.Bilinear,
                        wrapMode = TextureWrapMode.Repeat,
                        anisoLevel = 8
                    };

                    for (int s = 0; s < totalSlices; s++)
                    {
                        Texture2D sliceTex = new(resolution, resolution, TextureFormat.RGBA32, generateMipmaps);
                        try
                        {
                            sliceTex.SetPixels32(allSlices[s]);
                            sliceTex.Apply(generateMipmaps, false);
                            EditorUtility.CompressTexture(sliceTex, targetFormat, TextureCompressionQuality.Best);
    
                            int mipCount = sliceTex.mipmapCount;
                            for (int m = 0; m < mipCount; m++)
                            {
                                Graphics.CopyTexture(sliceTex, 0, m, detailArray, s, m);
                            }
                        }
                        finally { UnityEngine.Object.DestroyImmediate(sliceTex); }
                    }
                }

                Texture2DArray existing = AssetDatabase.LoadAssetAtPath<Texture2DArray>(fullPath);
                if (existing != null)
                {
                    EditorUtility.CopySerialized(detailArray, existing);

                    existing.name = Path.GetFileNameWithoutExtension(filename);
                    EditorUtility.SetDirty(existing);
                    AssetDatabase.SaveAssets();
                    AssetDatabase.ImportAsset(fullPath, ImportAssetOptions.ForceUpdate);
                    DPT_UndoUtility.NotifyBiomeOutputCompiled(library, folderPath, filename, detail: true);
                    return existing;
                }
                else
                {
                    AssetDatabase.CreateAsset(detailArray, fullPath);
                    AssetDatabase.SaveAssets();
                    AssetDatabase.ImportAsset(fullPath, ImportAssetOptions.ForceUpdate);
                    Texture2DArray compiled = AssetDatabase.LoadAssetAtPath<Texture2DArray>(fullPath);
                    if (compiled != null) DPT_UndoUtility.NotifyBiomeOutputCompiled(library, folderPath, filename, detail: true);
                    return compiled;
                }
            }
            finally
            {
                if (detailArray != null && !EditorUtility.IsPersistent(detailArray))
                    UnityEngine.Object.DestroyImmediate(detailArray);
            }
        }

        private static float DHD(Color[] heightSrc, int resolution, int x, int yPrev)
        {
            return heightSrc[(yPrev * resolution) + x].grayscale;
        }

        private static Color[] SampleNormalTextureReadable(Texture2D src, int targetW, int targetH)
        {
            if (src == null)
            {
                return null;
            }

            Color[] raw = DPT_SurfaceTextureUtility.ReadTexturePixels(src, targetW, targetH, true);
            float alphaVariance = 0f;
            float redVariance = 0f;
            float firstA = raw[0].a;
            float firstR = raw[0].r;

            int sampleStep = Mathf.Max(1, raw.Length / 1000);
            for (int i = 0; i < raw.Length; i += sampleStep)
            {
                alphaVariance += Mathf.Abs(raw[i].a - firstA);
                redVariance += Mathf.Abs(raw[i].r - firstR);
            }

            bool isDXTnm = (alphaVariance > redVariance) && (firstR > 0.85f);

            Color[] unpacked = new Color[raw.Length];
            for (int i = 0; i < raw.Length; i++)
            {
                float nx = isDXTnm ? raw[i].a : raw[i].r;
                float ny = raw[i].g;
                unpacked[i] = new Color(nx, ny, 1f, 1f);
            }

            return unpacked;
        }

        private static Color[] SampleTextureReadable(Texture2D src, int targetW, int targetH)
        {
            return DPT_SurfaceTextureUtility.SampleTextureReadable(src, targetW, targetH);
        }

        private static void EnsureDirectoryExists(string folderPath)
        {
            DPT_SurfaceIOUtility.EnsureDirectoryExists(folderPath);
        }
    }
}
