using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Serialization;

namespace DPT.Vertex3DTerrain.Editor
{
    public enum TextureArrayResolution
    {
        Auto = 0,
        Res256 = 256,
        Res512 = 512,
        Res1024 = 1024,
        Res2048 = 2048,
        Res4096 = 4096,
        Res8192 = 8192
    }

    public enum TextureArrayCompression
    {
        HighQuality_DXT5_BC7 = 0,
        Uncompressed_RGBA32 = 1
    }

    [CreateAssetMenu(fileName = "DPT_BiomeLibrary", menuName = "DPT/Biome Library", order = 100)]
    public class DPT_BiomeLibrary : ScriptableObject
    {
        [Header("Terrain Atlas Biomes")]
        public List<BiomePreset> terrainBiomes = new();

        [Header("Direct Vertex Biomes")]
        public List<BiomePreset> directBiomes = new();
        [HideInInspector] public DPT_ScatterProfile scatterProfile;

        private void RemapScatter(List<BiomePreset> reordered, SurfacePipelineMode mode)
        {
            if (mode != SurfacePipelineMode.TerrainAtlas || scatterProfile == null)
            {
                return;
            }

            _ = scatterProfile.EnsureSerializedData();

            var ids = new Dictionary<int, int>();
            for (int i = 0; i < reordered.Count; i++)
            {
                BiomePreset biome = reordered[i];
                if (biome != null)
                {
                    ids[biome.id] = i;
                }
            }

            Undo.RecordObject(scatterProfile, "Remap Biome Scatter");

            if (scatterProfile.scatterDefinitions != null)
            {
                foreach (DPT_ScatterProfile.ScatterDefinition scatter in scatterProfile.scatterDefinitions)
                {
                    if (scatter?.targetBiomes == null)
                    {
                        continue;
                    }

                    for (int i = scatter.targetBiomes.Count - 1; i >= 0; i--)
                    {
                        DPT_ScatterProfile.BiomeTarget target = scatter.targetBiomes[i];
                        if (target == null)
                        {
                            scatter.targetBiomes.RemoveAt(i);
                            continue;
                        }

                        if (ids.TryGetValue(target.biomeID, out int remappedID))
                        {
                            target.biomeID = remappedID;
                        }
                        else
                        {
                            scatter.targetBiomes.RemoveAt(i);
                        }
                    }
                }
            }

            scatterProfile.revision++;
            EditorUtility.SetDirty(scatterProfile);
        }
        [Header("Texture Array Export Settings")]
        public TextureArrayResolution compileResolution = TextureArrayResolution.Auto;
        public TextureArrayCompression compressionMode = TextureArrayCompression.Uncompressed_RGBA32;
        public bool generateMipmaps = true;

        public List<BiomePreset> GetActiveBiomes(SurfacePipelineMode mode)
        {
            if (mode == SurfacePipelineMode.DirectVertexColor)
            {
                if (directBiomes == null || directBiomes.Count == 0)
                {
                    PopulateDirectDefaultsIfEmpty();
                }
                return directBiomes;
            }

            if (terrainBiomes == null || terrainBiomes.Count == 0)
            {
                PopulateDefaultsIfEmpty();
            }
            return terrainBiomes;
        }

        public void PopulateDefaultsIfEmpty()
        {
            if (terrainBiomes != null && terrainBiomes.Count > 0)
            {
                return;
            }

            terrainBiomes = new List<BiomePreset>
            {
                new("Lush Grass", 0, new Color(0.08f, 0.28f, 0.12f), new Color(0.65f, 0.85f, 0.22f), 0.85f, 0.0f),
                new("Dry Meadow", 1, new Color(0.25f, 0.28f, 0.12f), new Color(0.85f, 0.78f, 0.35f), 0.90f, 0.0f),
                new("Forest Soil", 2, new Color(0.18f, 0.12f, 0.08f), new Color(0.48f, 0.35f, 0.22f), 0.92f, 0.0f),
                new("Wet Mud", 3, new Color(0.12f, 0.08f, 0.05f), new Color(0.35f, 0.24f, 0.15f), 0.30f, 0.0f),
                new("River Cobblestone", 4, new Color(0.20f, 0.24f, 0.28f), new Color(0.65f, 0.70f, 0.75f), 0.65f, 0.0f),
                new("Granite Cliff", 5, new Color(0.15f, 0.15f, 0.18f), new Color(0.55f, 0.58f, 0.62f), 0.75f, 0.0f),
                new("Mountain Snow", 6, new Color(0.65f, 0.75f, 0.90f), new Color(0.98f, 0.99f, 1.00f), 0.40f, 0.0f),
                new("Desert Sand", 7, new Color(0.65f, 0.45f, 0.25f), new Color(0.95f, 0.82f, 0.55f), 0.95f, 0.0f),
                new("Volcanic Rock", 8, new Color(0.08f, 0.08f, 0.09f), new Color(0.30f, 0.30f, 0.32f), 0.80f, 0.0f),
                new("Magma Crust", 9, new Color(0.15f, 0.05f, 0.02f), new Color(1.00f, 0.45f, 0.05f), 0.60f, 0.0f),
                new("Bioluminescent Moss", 10, new Color(0.02f, 0.18f, 0.25f), new Color(0.15f, 0.95f, 0.85f), 0.50f, 0.0f),
                new("Clay / Terracotta", 11, new Color(0.40f, 0.18f, 0.12f), new Color(0.85f, 0.48f, 0.32f), 0.88f, 0.0f),
                new("Pine Needles", 12, new Color(0.28f, 0.15f, 0.08f), new Color(0.65f, 0.38f, 0.18f), 0.90f, 0.0f),
                new("Cave Stone", 13, new Color(0.10f, 0.12f, 0.12f), new Color(0.38f, 0.45f, 0.42f), 0.70f, 0.0f),
                new("Beach Gravel", 14, new Color(0.35f, 0.32f, 0.28f), new Color(0.75f, 0.72f, 0.68f), 0.80f, 0.0f),
                new("Glacial Ice", 15, new Color(0.15f, 0.45f, 0.65f), new Color(0.70f, 0.92f, 0.98f), 0.15f, 0.0f)
            };

            EditorUtility.SetDirty(this);
        }

        public void PopulateDirectDefaultsIfEmpty()
        {
            if (directBiomes != null && directBiomes.Count > 0)
            {
                return;
            }

            directBiomes = new List<BiomePreset>
            {
                new("Stone Surface", 0, new Color(0.5f, 0.5f, 0.5f), new Color(0.7f, 0.7f, 0.7f), 0.7f, 0.0f) { featureID = -1.0f, directBaseColor = new Color(0.55f, 0.55f, 0.55f) },
                new("Wood Grain", 1, new Color(0.35f, 0.22f, 0.12f), new Color(0.55f, 0.38f, 0.22f), 0.8f, 0.0f) { featureID = -1.0f, directBaseColor = new Color(0.42f, 0.28f, 0.16f) },
                new("Foliage & Leaves", 2, new Color(0.12f, 0.35f, 0.15f), new Color(0.45f, 0.75f, 0.25f), 0.85f, 0.0f) { featureID = -1.0f, directBaseColor = new Color(0.28f, 0.52f, 0.18f) },
                new("Rough Dirt", 3, new Color(0.25f, 0.18f, 0.12f), new Color(0.45f, 0.32f, 0.22f), 0.9f, 0.0f) { featureID = -1.0f, directBaseColor = new Color(0.35f, 0.24f, 0.15f) },
                new("Leather", 4, new Color(0.32f, 0.20f, 0.14f), new Color(0.50f, 0.32f, 0.22f), 0.6f, 0.0f) { featureID = -1.0f, directBaseColor = new Color(0.38f, 0.24f, 0.18f) },
                new("Rope / Fibers", 5, new Color(0.45f, 0.40f, 0.30f), new Color(0.65f, 0.60f, 0.45f), 0.85f, 0.0f) { featureID = -1.0f, directBaseColor = new Color(0.55f, 0.50f, 0.38f) },
                new("Cloth / Fabric", 6, new Color(0.60f, 0.20f, 0.20f), new Color(0.80f, 0.35f, 0.35f), 0.95f, 0.0f) { featureID = -1.0f, directBaseColor = new Color(0.65f, 0.25f, 0.25f) },
                new("Steel / Metal", 7, new Color(0.70f, 0.72f, 0.75f), new Color(0.90f, 0.92f, 0.95f), 0.3f, 1.0f) { featureID = -1.0f, directBaseColor = new Color(0.75f, 0.78f, 0.80f), metallic = 1.0f, roughness = 0.3f }
            };

            EditorUtility.SetDirty(this);
        }
        [System.NonSerialized] private BiomeQueryScope _biomeQuery;

        internal sealed class BiomeQueryScope : System.IDisposable
        {
            private readonly DPT_BiomeLibrary owner;
            private readonly BiomeQueryScope previous;
            internal readonly SurfacePipelineMode mode;
            internal readonly Dictionary<int, BiomePreset> byID;
            internal readonly BiomePreset fallback;
            private bool disposed;

            internal BiomeQueryScope(DPT_BiomeLibrary owner, SurfacePipelineMode mode)
            {
                this.owner = owner;
                this.mode = mode;
                previous = owner._biomeQuery;
                List<BiomePreset> list = owner.GetActiveBiomes(mode);
                byID = new Dictionary<int, BiomePreset>(list.Count);
                fallback = list.Count > 0 ? list[0] : null;
                for (int i = 0; i < list.Count; i++)
                {
                    BiomePreset biome = list[i];
                    if (biome != null && !byID.ContainsKey(biome.id)) byID.Add(biome.id, biome);
                }
                owner._biomeQuery = this;
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                owner._biomeQuery = previous;
            }
        }

        internal BiomeQueryScope BeginBiomeQuery(SurfacePipelineMode mode = SurfacePipelineMode.TerrainAtlas)
        {
            return _biomeQuery != null && _biomeQuery.mode == mode ? null : new BiomeQueryScope(this, mode);
        }

        public BiomePreset GetBiomeByID(int id)
        {
            return GetBiomeByID(id, SurfacePipelineMode.TerrainAtlas);
        }

        public BiomePreset GetBiomeByID(int id, SurfacePipelineMode mode)
        {
            BiomeQueryScope query = _biomeQuery;
            if (query != null && query.mode == mode)
                return query.byID.TryGetValue(id, out BiomePreset cached) ? cached : query.fallback;

            List<BiomePreset> activeList = GetActiveBiomes(mode);
            if (activeList == null || activeList.Count == 0)
            {
                return null;
            }

            for (int i = 0; i < activeList.Count; i++)
            {
                if (activeList[i].id == id)
                {
                    return activeList[i];
                }
            }
            return activeList.Count > 0 ? activeList[0] : null;
        }
        public BiomePreset AddBiome(SurfacePipelineMode mode)
        {
            Undo.RegisterCompleteObjectUndo(this, "Add Biome");
            List<BiomePreset> activeList = GetActiveBiomes(mode);
            int newID = activeList.Count;
            BiomePreset newGround = mode == SurfacePipelineMode.DirectVertexColor
                ? new($"Direct Biome {newID}", newID, new Color(0.5f, 0.5f, 0.5f), new Color(0.7f, 0.7f, 0.7f))
                {
                    featureID = -1.0f,
                    zoneID = 1,
                    directBaseColor = new Color(0.5f, 0.5f, 0.5f)
                }
                : new($"Biome {newID}", newID, new Color(0.2f, 0.2f, 0.2f), new Color(0.8f, 0.8f, 0.8f));

            activeList.Add(newGround);
            EditorUtility.SetDirty(this);
            return newGround;
        }

        public BiomePreset DuplicateBiome(BiomePreset ground, SurfacePipelineMode mode)
        {
            if (ground == null)
            {
                return null;
            }

            Undo.RegisterCompleteObjectUndo(this, "Duplicate Biome");
            List<BiomePreset> activeList = GetActiveBiomes(mode);
            BiomePreset clone = ground.Clone();
            clone.id = activeList.Count;
            clone.name = ground.name + " (Copy)";
            activeList.Add(clone);
            if (mode == SurfacePipelineMode.TerrainAtlas && scatterProfile != null)
            {
                _ = scatterProfile.EnsureSerializedData();
                Undo.RecordObject(scatterProfile, "Duplicate Biome Scatter");

                bool scatterChanged = false;

                if (scatterProfile.scatterDefinitions != null)
                {
                    foreach (DPT_ScatterProfile.ScatterDefinition scatter in scatterProfile.scatterDefinitions)
                    {
                        if (scatter?.targetBiomes == null)
                        {
                            continue;
                        }

                        float copiedDensityMultiplier = -1f;
                        bool cloneAlreadyTargeted = false;

                        foreach (DPT_ScatterProfile.BiomeTarget target in scatter.targetBiomes)
                        {
                            if (target == null)
                            {
                                continue;
                            }

                            if (target.biomeID == clone.id)
                            {
                                cloneAlreadyTargeted = true;
                            }

                            if (target.biomeID == ground.id)
                            {
                                copiedDensityMultiplier = Mathf.Max(
                                    copiedDensityMultiplier,
                                    target.densityMultiplier);
                            }
                        }
                        if (!cloneAlreadyTargeted && copiedDensityMultiplier >= 0f)
                        {
                            scatter.targetBiomes.Add(
                                new DPT_ScatterProfile.BiomeTarget
                                {
                                    biomeID = clone.id,
                                    densityMultiplier = copiedDensityMultiplier
                                });

                            scatterChanged = true;
                        }
                    }
                }

                if (scatterChanged)
                {
                    scatterProfile.revision++;
                    EditorUtility.SetDirty(scatterProfile);
                }
            }
            EditorUtility.SetDirty(this);
            return clone;
        }
        public int DeleteBiome(BiomePreset ground, SurfacePipelineMode mode)
        {
            if (ground == null)
            {
                return GetActiveBiomes(mode)?.Count ?? 0;
            }

            Undo.RegisterCompleteObjectUndo(this, "Delete Biome");
            List<BiomePreset> activeList = GetActiveBiomes(mode);
            _ = activeList.Remove(ground);
            RemapScatter(activeList, mode);
            for (int i = 0; i < activeList.Count; i++)
            {
                activeList[i].id = i;
            }

            EditorUtility.SetDirty(this);
            return activeList.Count;
        }
        public bool SwapBiomeOrder(int indexA, int indexB, SurfacePipelineMode mode)
        {
            List<BiomePreset> activeList = GetActiveBiomes(mode);
            if (activeList == null)
            {
                return false;
            }

            if (indexA < 0 || indexA >= activeList.Count)
            {
                return false;
            }

            if (indexB < 0 || indexB >= activeList.Count)
            {
                return false;
            }

            Undo.RegisterCompleteObjectUndo(this, "Swap Biomes");
            (activeList[indexB], activeList[indexA]) = (activeList[indexA], activeList[indexB]);
            RemapScatter(activeList, mode);
            for (int i = 0; i < activeList.Count; i++)
            {
                activeList[i].id = i;
            }

            EditorUtility.SetDirty(this);
            return true;
        }
        public bool ReorderBiome(int fromIndex, int toIndex, SurfacePipelineMode mode)
        {
            if (fromIndex == toIndex)
            {
                return false;
            }

            List<BiomePreset> activeList = GetActiveBiomes(mode);
            if (fromIndex < 0 || fromIndex >= activeList.Count)
            {
                return false;
            }

            if (toIndex < 0 || toIndex >= activeList.Count)
            {
                return false;
            }

            Undo.RegisterCompleteObjectUndo(this, "Reorder Biomes");
            BiomePreset item = activeList[fromIndex];
            activeList.RemoveAt(fromIndex);
            activeList.Insert(toIndex, item);

            RemapScatter(activeList, mode);

            for (int i = 0; i < activeList.Count; i++)
            {
                activeList[i].id = i;
            }

            EditorUtility.SetDirty(this);
            return true;
        }
        private static string GetUniqueBiomeName(
            string baseName,
            IList<BiomePreset> activeBiomes)
        {
            if (string.IsNullOrWhiteSpace(
                    baseName))
            {
                baseName =
                    "Merged Biome";
            }

            bool NameExists(
                string candidate)
            {
                if (activeBiomes == null)
                {
                    return false;
                }

                for (int i = 0;
                     i < activeBiomes.Count;
                     i++)
                {
                    BiomePreset preset =
                        activeBiomes[i];

                    if (preset != null &&
                        string.Equals(
                            preset.name,
                            candidate,
                            System.StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }

                return false;
            }

            if (!NameExists(
                    baseName))
            {
                return baseName;
            }

            int suffix =
                2;

            while (true)
            {
                string candidate =
                    $"{baseName} ({suffix})";

                if (!NameExists(
                        candidate))
                {
                    return candidate;
                }

                suffix++;
            }
        }

        [System.Diagnostics.CodeAnalysis.SuppressMessage("Style", "IDE0060:Remove unused parameter", Justification = "Keep the existing MergeBiomes public signature compatible with callers; merged ramp mode is derived from the source ramps.")]
        public BiomePreset MergeBiomes(
            BiomePreset a,
            BiomePreset b,
            SurfacePipelineMode mode,
            float ratio = 0.5f,
            float blendSoftness = 0.33f,
            float patchSize = 5f,
            float patchIrregularity = 0.5f,
            bool autoRampFixed = false)
        {
            if (a == null ||
                b == null)
            {
                return null;
            }

            Undo.RegisterCompleteObjectUndo(
                this,
                "Merge Biomes");

            List<BiomePreset> activeList =
                GetActiveBiomes(mode);

            int newID =
                activeList.Count;

            string mergedName =
                GetUniqueBiomeName(
                    $"{a.name} + {b.name}",
                    activeList);
            ratio =
                Mathf.Clamp(
                    ratio,
                    0.10f,
                    0.90f);

            blendSoftness =
                Mathf.Clamp01(
                    blendSoftness);

            patchSize =
                Mathf.Clamp(
                    patchSize,
                    1f,
                    9f);

            patchIrregularity =
                Mathf.Clamp01(
                    patchIrregularity);

            BiomePreset merged =
                new(
                    mergedName,
                    newID,
                    Color.black,
                    Color.white,
                    Mathf.Lerp(
                        a.roughness,
                        b.roughness,
                        ratio),
                    Mathf.Lerp(
                        a.metallic,
                        b.metallic,
                        ratio))
                {
                    pbrInputMode =
                        a.pbrInputMode,
                    packedMapping =
                        a.packedMapping,
                    isRoughnessMap =
                        a.isRoughnessMap,
                    invertHeight =
                        false,

                    normalStrength =
                        Mathf.Lerp(
                            a.normalStrength,
                            b.normalStrength,
                            ratio),
                    ambientOcclusion =
                        Mathf.Lerp(
                            a.ambientOcclusion,
                            b.ambientOcclusion,
                            ratio),
                    parallaxDepthScale =
                        Mathf.Lerp(
                            a.parallaxDepthScale,
                            b.parallaxDepthScale,
                            ratio),
                    tilingScale =
                        Mathf.Lerp(
                            a.tilingScale,
                            b.tilingScale,
                            ratio),
                    heightContrast =
                        Mathf.Lerp(
                            a.heightContrast,
                            b.heightContrast,
                            ratio),
                    seamBlendStrength =
                        Mathf.Lerp(
                            a.seamBlendStrength,
                            b.seamBlendStrength,
                            ratio),
                    enableTileRotation =
                        a.enableTileRotation ||
                        b.enableTileRotation,
                    antiTilingAmount =
                        Mathf.Lerp(
                            a.antiTilingAmount,
                            b.antiTilingAmount,
                            ratio),
                    emissiveColor =
                        Color.Lerp(
                            a.emissiveColor,
                            b.emissiveColor,
                            ratio),
                    emissiveIntensity =
                        Mathf.Lerp(
                            a.emissiveIntensity,
                            b.emissiveIntensity,
                            ratio),
                    surfacePriority =
                        Mathf.RoundToInt(
                            Mathf.Lerp(
                                a.surfacePriority,
                                b.surfacePriority,
                                ratio)),
                    featureID =
                        ratio < 0.5f
                            ? a.featureID
                            : b.featureID,
                    zoneID =
                        ratio < 0.5f
                            ? a.zoneID
                            : b.zoneID,
                    enablePulse =
                        ratio < 0.5f
                            ? a.enablePulse
                            : b.enablePulse,
                    directBaseColor =
                        Color.Lerp(
                            a.directBaseColor,
                            b.directBaseColor,
                            ratio),
                    enableBoundaryBlend =
                        a.enableBoundaryBlend &&
                        b.enableBoundaryBlend
                };
            if (mode !=
                SurfacePipelineMode.TerrainAtlas)
            {
                List<GradientColorKey> mergedColKeys =
                    new();

                List<GradientAlphaKey> mergedAlphaKeys =
                    new();

                foreach (GradientColorKey k in
                         a.colorRamp.colorKeys)
                {
                    mergedColKeys.Add(
                        new GradientColorKey(
                            k.color,
                            Mathf.Clamp01(
                                k.time *
                                (1f - ratio))));
                }

                foreach (GradientColorKey k in
                         b.colorRamp.colorKeys)
                {
                    mergedColKeys.Add(
                        new GradientColorKey(
                            k.color,
                            Mathf.Clamp01(
                                (1f - ratio) +
                                (k.time *
                                 ratio))));
                }

                mergedColKeys.Sort(
                    (x, y) =>
                        x.time.CompareTo(
                            y.time));

                foreach (GradientAlphaKey k in
                         a.colorRamp.alphaKeys)
                {
                    mergedAlphaKeys.Add(
                        new GradientAlphaKey(
                            k.alpha,
                            Mathf.Clamp01(
                                k.time *
                                (1f - ratio))));
                }

                foreach (GradientAlphaKey k in
                         b.colorRamp.alphaKeys)
                {
                    mergedAlphaKeys.Add(
                        new GradientAlphaKey(
                            k.alpha,
                            Mathf.Clamp01(
                                (1f - ratio) +
                                (k.time *
                                 ratio))));
                }

                mergedAlphaKeys.Sort(
                    (x, y) =>
                        x.time.CompareTo(
                            y.time));

                const int maxKeys = 8;

                GradientColorKey[] finalColKeys =
                    mergedColKeys.Count <=
                    maxKeys
                        ? mergedColKeys
                          .ToArray()
                        : ResampleColorKeys(
                            mergedColKeys,
                            maxKeys);

                GradientAlphaKey[] finalAlphaKeys =
                    mergedAlphaKeys.Count <=
                    maxKeys
                        ? mergedAlphaKeys
                          .ToArray()
                        : ResampleAlphaKeys(
                            mergedAlphaKeys,
                            maxKeys);

                merged.colorRamp =
                    new Gradient
                    {
                        mode =
                            a.colorRamp.mode ==
                                GradientMode.Fixed &&
                            b.colorRamp.mode ==
                                GradientMode.Fixed
                                ? GradientMode.Fixed
                                : GradientMode.Blend
                    };

                merged.colorRamp.SetKeys(
                    finalColKeys,
                    finalAlphaKeys);

                activeList.Add(
                    merged);

                EditorUtility.SetDirty(
                    this);

                return merged;
            }

            string saveDir =
                $"{GetRootFolder()}/Generated/MergedBiomes";

            EnsureFolderExists(
                saveDir);

            string safeName =
                merged.name
                .Replace(" ", "_")
                .Replace("/", "_")
                .Replace("\\", "_")
                .Replace("+", "and");
            float patchScale =
                10f -
                patchSize;
            float scaleA = a.tilingScale / Mathf.Max(.01f, merged.tilingScale);
            float scaleB = b.tilingScale / Mathf.Max(.01f, merged.tilingScale);
            int sourceResolution = Mathf.Max(128,
                a.detailTexture != null ? Mathf.Max(a.detailTexture.width, a.detailTexture.height) : 1,
                b.detailTexture != null ? Mathf.Max(b.detailTexture.width, b.detailTexture.height) : 1,
                a.sourceRGBTexture != null ? Mathf.Max(a.sourceRGBTexture.width, a.sourceRGBTexture.height) : 1,
                b.sourceRGBTexture != null ? Mathf.Max(b.sourceRGBTexture.width, b.sourceRGBTexture.height) : 1);
            foreach (Texture2D texture in new[] { a.normalMap, b.normalMap, a.emissiveMaskMap, b.emissiveMaskMap,
                a.packedPBRMap, b.packedPBRMap, a.metallicMap, b.metallicMap, a.smoothnessMap, b.smoothnessMap,
                a.occlusionMap, b.occlusionMap })
                if (texture != null) sourceResolution = Mathf.Max(sourceResolution, texture.width, texture.height);
            int mergeResolution = Mathf.Clamp(Mathf.CeilToInt(sourceResolution * Mathf.Max(1f, scaleA, scaleB)), 128, 4096);
            merged.sourceRGBTexture =
                a.sourceRGBTexture == null && b.sourceRGBTexture == null ? null : DPT_SurfaceTextureUtility
                .MergeTexturesPatchwork(
                    a.sourceRGBTexture,
                    b.sourceRGBTexture,
                    ratio,
                    patchScale,
                    false,
                    false,
                    true,
                    $"{saveDir}/{safeName}_Albedo.png",
                    blendSoftness,
                    patchIrregularity, scaleA, scaleB, Color.white, Color.white, mergeResolution, a.textureRotation, b.textureRotation);

            Texture2D sourceDetailA =
                a.detailTexture != null
                    ? a.detailTexture
                    : a.sourceRGBTexture;

            Texture2D sourceDetailB =
                b.detailTexture != null
                    ? b.detailTexture
                    : b.sourceRGBTexture;
            Texture2D temporaryMergedDetail =
                DPT_SurfaceTextureUtility
                .MergeScalarTexturesIntoRampDomains(
                    sourceDetailA,
                    sourceDetailB,
                    a.invertHeight,
                    b.invertHeight,
                    ratio,
                    patchScale,
                    $"{saveDir}/{safeName}_Detail.png",
                    out float detailPreMin,
                    out float detailPreMax,
                    blendSoftness,
                    patchIrregularity, scaleA, scaleB, mergeResolution, a.textureRotation, b.textureRotation);

            merged.detailTexture =
                temporaryMergedDetail;

            merged.normalMap =
                a.normalMap == null && b.normalMap == null ? null : DPT_SurfaceTextureUtility
                .MergeTexturesPatchwork(
                    a.normalMap,
                    b.normalMap,
                    ratio,
                    patchScale,
                    true,
                    false,
                    false,
                    $"{saveDir}/{safeName}_Normal.png",
                    blendSoftness,
                    patchIrregularity, scaleA, scaleB, new Color(.5f, .5f, 1f), new Color(.5f, .5f, 1f), mergeResolution, a.textureRotation, b.textureRotation);

            merged.metallicMap =
                a.metallicMap == null && b.metallicMap == null ? null : DPT_SurfaceTextureUtility
                .MergeTexturesPatchwork(
                    a.metallicMap,
                    b.metallicMap,
                    ratio,
                    patchScale,
                    false,
                    false,
                    false,
                    $"{saveDir}/{safeName}_Metallic.png",
                    blendSoftness,
                    patchIrregularity, scaleA, scaleB, Color.black, Color.black, mergeResolution, a.textureRotation, b.textureRotation);

            merged.smoothnessMap =
                a.smoothnessMap == null && b.smoothnessMap == null ? null : DPT_SurfaceTextureUtility
                .MergeTexturesPatchwork(
                    a.smoothnessMap,
                    b.smoothnessMap,
                    ratio,
                    patchScale,
                    false,
                    false,
                    false,
                    $"{saveDir}/{safeName}_Smoothness.png",
                    blendSoftness,
                    patchIrregularity, scaleA, scaleB, Color.white, Color.white, mergeResolution, a.textureRotation, b.textureRotation);

            merged.occlusionMap =
                a.occlusionMap == null && b.occlusionMap == null ? null : DPT_SurfaceTextureUtility
                .MergeTexturesPatchwork(
                    a.occlusionMap,
                    b.occlusionMap,
                    ratio,
                    patchScale,
                    false,
                    false,
                    false,
                    $"{saveDir}/{safeName}_AO.png",
                    blendSoftness,
                    patchIrregularity, scaleA, scaleB, Color.white, Color.white, mergeResolution, a.textureRotation, b.textureRotation);

            merged.packedPBRMap =
                a.packedPBRMap == null && b.packedPBRMap == null ? null : DPT_SurfaceTextureUtility
                .MergeTexturesPatchwork(
                    a.packedPBRMap,
                    b.packedPBRMap,
                    ratio,
                    patchScale,
                    false,
                    false,
                    false,
                    $"{saveDir}/{safeName}_Packed.png",
                    blendSoftness,
                    patchIrregularity, scaleA, scaleB, Color.white, Color.white, mergeResolution, a.textureRotation, b.textureRotation);

            bool emitsA = a.emissiveIntensity > 0f;
            bool emitsB = b.emissiveIntensity > 0f;
            merged.emissiveIntensity = Mathf.Max(a.emissiveIntensity, b.emissiveIntensity);
            merged.emissiveColor = !emitsB ? a.emissiveColor : !emitsA ? b.emissiveColor
                : Color.Lerp(a.emissiveColor, b.emissiveColor, ratio);
            merged.emissiveMaskMap = emitsA || emitsB
                ? DPT_SurfaceTextureUtility.MergeTexturesPatchwork(
                    emitsA ? a.emissiveMaskMap : null, emitsB ? b.emissiveMaskMap : null,
                    ratio, patchScale, false, false, false,
                    $"{saveDir}/{safeName}_EmissiveMask.png", blendSoftness, patchIrregularity,
                    scaleA, scaleB, emitsA ? Color.white : Color.black, emitsB ? Color.white : Color.black, mergeResolution, a.textureRotation, b.textureRotation)
                : null;
            DPT_SurfaceTextureUtility
                .GetMergedRampDomains(
                    ratio,
                    out float aDomainMax,
                    out float bDomainMin);

            float preRange =
                Mathf.Max(
                    0.0001f,
                    detailPreMax -
                    detailPreMin);

            float NormalizeMergedTime(
                float rawTime)
            {
                return Mathf.Clamp01(
                    (rawTime -
                     detailPreMin) /
                    preRange);
            }

            const int maxRampKeys =
                8;
            int aKeyCount =
                maxRampKeys / 2;

            int bKeyCount =
                maxRampKeys -
                aKeyCount;

            List<GradientColorKey> colorKeys =
                new(maxRampKeys);

            List<GradientAlphaKey> alphaKeys =
                new(maxRampKeys);

            for (int i = 0;
                 i < aKeyCount;
                 i++)
            {
                float physicalT =
                    aKeyCount <= 1
                        ? 0f
                        : i /
                          (float)(
                              aKeyCount -
                              1);

                float sourceRampT =
                    a.invertHeight
                        ? 1f -
                          physicalT
                        : physicalT;

                Color color =
                    a.EvaluateRamp(
                        sourceRampT);

                float rawTime =
                    Mathf.Lerp(
                        0f,
                        aDomainMax,
                        physicalT);

                float time =
                    NormalizeMergedTime(
                        rawTime);

                colorKeys.Add(
                    new GradientColorKey(
                        color,
                        time));

                alphaKeys.Add(
                    new GradientAlphaKey(
                        color.a,
                        time));
            }

            for (int i = 0;
                 i < bKeyCount;
                 i++)
            {
                float physicalT =
                    bKeyCount <= 1
                        ? 0f
                        : i /
                          (float)(
                              bKeyCount -
                              1);

                float sourceRampT =
                    b.invertHeight
                        ? 1f -
                          physicalT
                        : physicalT;

                Color color =
                    b.EvaluateRamp(
                        sourceRampT);

                float rawTime =
                    Mathf.Lerp(
                        bDomainMin,
                        1f,
                        physicalT);

                float time =
                    NormalizeMergedTime(
                        rawTime);

                colorKeys.Add(
                    new GradientColorKey(
                        color,
                        time));

                alphaKeys.Add(
                    new GradientAlphaKey(
                        color.a,
                        time));
            }

            colorKeys.Sort(
                (x, y) =>
                    x.time.CompareTo(
                        y.time));

            alphaKeys.Sort(
                (x, y) =>
                    x.time.CompareTo(
                        y.time));

            merged.colorRamp =
                new Gradient
                {
                    mode =
                        a.colorRamp.mode ==
                            GradientMode.Fixed &&
                        b.colorRamp.mode ==
                            GradientMode.Fixed
                            ? GradientMode.Fixed
                            : GradientMode.Blend
                };

            merged.colorRamp.SetKeys(
                colorKeys.ToArray(),
                alphaKeys.ToArray());
            Texture2D rampLookup = new(128, 1, TextureFormat.RGBA32, false, false);
            string lookupPath = $"{saveDir}/{safeName}_Ramp.png";
            try
            {
                Color32[] lookupColors = new Color32[128];
                Color SourceRamp(BiomePreset source, float physicalTime) => source.EvaluateRamp(
                    source.invertHeight ? 1f - physicalTime : physicalTime);
                for (int x = 0; x < lookupColors.Length; x++)
                {
                    float raw = Mathf.Lerp(detailPreMin, detailPreMax, x / 127f);
                    lookupColors[x] = raw <= aDomainMax ? SourceRamp(a, Mathf.Clamp01(raw / aDomainMax))
                        : raw >= bDomainMin ? SourceRamp(b, Mathf.InverseLerp(bDomainMin, 1f, raw))
                        : Color.Lerp(SourceRamp(a, 1f), SourceRamp(b, 0f), Mathf.InverseLerp(aDomainMax, bDomainMin, raw));
                }
                rampLookup.SetPixels32(lookupColors); rampLookup.Apply();
                DPT_SurfaceTextureUtility.SaveTextureAsPNG(rampLookup, lookupPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(rampLookup); }
            TextureImporter rampImporter = AssetImporter.GetAtPath(lookupPath) as TextureImporter;
            if (rampImporter != null)
            {
                rampImporter.sRGBTexture = true; rampImporter.isReadable = true;
                rampImporter.textureCompression = TextureImporterCompression.Uncompressed;
                rampImporter.mipmapEnabled = false; rampImporter.wrapMode = TextureWrapMode.Clamp;
                rampImporter.npotScale = TextureImporterNPOTScale.None; rampImporter.SaveAndReimport();
            }
            merged.mergedRampLookup = AssetDatabase.LoadAssetAtPath<Texture2D>(lookupPath);
            merged.mergedRampSignature = merged.GetRampSignature();

            activeList.Add(
                merged);

            EditorUtility.SetDirty(
                this);

            return merged;
        }

        private static Color EvaluateColorKeys(List<GradientColorKey> keys, float t)
        {
            if (keys == null || keys.Count == 0)
            {
                return Color.white;
            }

            if (keys.Count == 1 || t <= keys[0].time)
            {
                return keys[0].color;
            }

            if (t >= keys[^1].time)
            {
                return keys[^1].color;
            }

            for (int i = 1; i < keys.Count; i++)
            {
                if (t <= keys[i].time)
                {
                    float span = Mathf.Max(0.0001f, keys[i].time - keys[i - 1].time);
                    float u = Mathf.Clamp01((t - keys[i - 1].time) / span);
                    return Color.Lerp(keys[i - 1].color, keys[i].color, u);
                }
            }

            return keys[^1].color;
        }

        private static float EvaluateAlphaKeys(List<GradientAlphaKey> keys, float t)
        {
            if (keys == null || keys.Count == 0)
            {
                return 1f;
            }

            if (keys.Count == 1 || t <= keys[0].time)
            {
                return keys[0].alpha;
            }

            if (t >= keys[^1].time)
            {
                return keys[^1].alpha;
            }

            for (int i = 1; i < keys.Count; i++)
            {
                if (t <= keys[i].time)
                {
                    float span = Mathf.Max(0.0001f, keys[i].time - keys[i - 1].time);
                    float u = Mathf.Clamp01((t - keys[i - 1].time) / span);
                    return Mathf.Lerp(keys[i - 1].alpha, keys[i].alpha, u);
                }
            }

            return keys[^1].alpha;
        }

        private static GradientColorKey[] ResampleColorKeys(List<GradientColorKey> keys, int count)
        {
            GradientColorKey[] result = new GradientColorKey[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)(count - 1);
                result[i] = new GradientColorKey(EvaluateColorKeys(keys, t), t);
            }
            return result;
        }

        private static GradientAlphaKey[] ResampleAlphaKeys(List<GradientAlphaKey> keys, int count)
        {
            GradientAlphaKey[] result = new GradientAlphaKey[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)(count - 1);
                result[i] = new GradientAlphaKey(EvaluateAlphaKeys(keys, t), t);
            }
            return result;
        }
        private string GetRootFolder()
        {
            string libPath = AssetDatabase.GetAssetPath(this);
            const string marker = "/Vertex_3D_Terrain/";
            int idx = string.IsNullOrEmpty(libPath) ? -1 : libPath.IndexOf(marker, System.StringComparison.Ordinal);
            if (idx >= 0)
            {
                return libPath[..idx] + "/Vertex_3D_Terrain";
            }
            string dir = string.IsNullOrEmpty(libPath) ? null : System.IO.Path.GetDirectoryName(libPath)?.Replace('\\', '/');
            return string.IsNullOrEmpty(dir) ? "Assets" : dir;
        }
        private static void EnsureFolderExists(string assetFolderPath)
        {
            if (string.IsNullOrEmpty(assetFolderPath) || AssetDatabase.IsValidFolder(assetFolderPath))
            {
                return;
            }

            string parent = System.IO.Path.GetDirectoryName(assetFolderPath)?.Replace('\\', '/');
            string leaf = System.IO.Path.GetFileName(assetFolderPath);
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(leaf))
            {
                return;
            }

            EnsureFolderExists(parent);
            if (AssetDatabase.IsValidFolder(parent) && !AssetDatabase.IsValidFolder(assetFolderPath))
            {
                _ = AssetDatabase.CreateFolder(parent, leaf);
            }
        }
    }
}
