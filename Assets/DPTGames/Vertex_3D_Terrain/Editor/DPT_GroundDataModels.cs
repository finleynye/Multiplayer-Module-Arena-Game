using DPT.Core.Editor;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public enum BrushShape
    {
        Circle,
        Square,
        Diamond,
        NoiseJitter
    }

    public enum SculptDirection
    {
        Up,
        SurfaceNormal,
        ViewDirection
    }

    public enum PBRTextureInputMode
    {
        SeparateTextures,
        PackedTexture
    }

    public enum PackedChannelMapping
    {
        StandardUnity_MRAO,
        StandardUnity_MRAR,
        Unreal_ORM,
        Custom,
        StandardUnity_MRAOHeight
    }

    public enum SurfacePipelineMode
    {
        TerrainAtlas,
        DirectVertexColor
    }

    public enum SurfaceEffectLayer
    {
        None = 1,
        Dusting = 7,
        EmissivePulse = 0
    }

    public enum ExtrudeShapeMode
    {
        FlatPlateau,
        Pillar,
        Arch,
        Boulder
    }

    public enum PillarProfileStyle
    {
        Classical,
        Cylindrical,
        SquarePedestal
    }

    public enum ArchMode
    {
        BridgeBetweenFootings,
        VaultedPortal
    }

    public enum ArchProfile
    {
        SemiCircular,
        GothicPointed,
        Segmental
    }

    public enum BoulderProfile
    {
        FacetedCrag,
        SmoothDome,
        JaggedSpire
    }

    [System.Serializable]
    public class StairExtrudeSettings
    {
        public int stepCount = 8;
        public float riseHeight = 3.0f;
        public float turnAngle = 0.0f;
        public float directionAngle = 0.0f;
        public bool autoDetectDirection = true;
        public float treadDepthPadding = 0.0f;
    }

    [System.Serializable]
    public class PillarExtrudeSettings
    {
        public bool alignToSurface = true;
        public float height = 5.0f;
        public PillarProfileStyle profile = PillarProfileStyle.Classical;
        public int segments = 4;
        public float taper = 1.0f;
    }

    [System.Serializable]
    public class ArchExtrudeSettings
    {
        public bool alignToSurface = true;
        public ArchMode mode = ArchMode.BridgeBetweenFootings;
        public float height = 6.0f;
        public float thickness = 1.5f;
        public int segments = 12;
        public ArchProfile profile = ArchProfile.SemiCircular;

        public bool bevelEdges = false;
        [Range(0.01f, 2.0f)] public float bevelWidth = 0.10f;
        [Range(1, 4)] public int bevelSegments = 1;
    }

    [System.Serializable]
    public class BoulderExtrudeSettings
    {
        public float height = 3.0f;
        public float noiseStrength = 0.4f;
        public BoulderProfile profile = BoulderProfile.FacetedCrag;
        public bool autoPaintBiome = false;
    }

    public static class DPT_FeatureIDs
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        public static readonly string[] Names = new string[]
        {
            "_Stone_ (-2.0)",
            "_Leather_ (-3.0)",
            "_Rope_ (-4.0)",
            "_Wood_ (-5.0)",
            "_Cloth_ (-6.0)",
            "_Fur_ (-7.0)",
            "_Bark_ (-8.0)",
            "_Foliage_ (-9.0)",
            "_Steel_ (-10.0)",
            "_Copper_ (-11.0)",
            "_Iron_ (-12.0)",
            "_Default_ (-1.0)"
        };

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        public static readonly float[] Values = new float[]
        {
            -2.0f,
            -3.0f,
            -4.0f,
            -5.0f,
            -6.0f,
            -7.0f,
            -8.0f,
            -9.0f,
            -10.0f,
            -11.0f,
            -12.0f,
            -1.0f
        };

        public static int GetIndexForValue(float val)
        {
            for (int i = 0; i < Values.Length; i++)
            {
                if (Mathf.Abs(Values[i] - val) < 0.05f)
                {
                    return i;
                }
            }
            return 0;
        }
    }

    public enum BrushFalloffMode
    {
        Smooth,
        Linear,
        Hard
    }
    [Serializable]
    public class BiomePreset
    {
        public const float MinTextureTilingScale = 0.02f;

        public string name = "New Biome";
        public int id = 0;
        public Gradient colorRamp = new();
        [HideInInspector] public Texture2D mergedRampLookup;
        [HideInInspector] public string mergedRampSignature;
        public string GetRampSignature()
        {
            if (colorRamp == null) return "";
            string signature = colorRamp.mode.ToString();
            foreach (var key in colorRamp.colorKeys) signature += $"|{key.time:R}:{key.color.r:R}:{key.color.g:R}:{key.color.b:R}";
            foreach (var key in colorRamp.alphaKeys) signature += $"|{key.time:R}:{key.alpha:R}";
            return Hash128.Compute(signature).ToString();
        }
        public Color EvaluateRamp(float time)
        {
            return mergedRampLookup != null && mergedRampSignature == GetRampSignature()
                ? SampleRampLookup(mergedRampLookup, time)
                : colorRamp != null ? colorRamp.Evaluate(time) : Color.white;
        }
        public static Color SampleRampLookup(Texture2D lookup, float time)
        {
            float pixel = Mathf.Clamp01(time) * (lookup.width - 1);
            int left = Mathf.FloorToInt(pixel);
            return Color.Lerp(lookup.GetPixel(left, 0), lookup.GetPixel(Mathf.Min(left + 1, lookup.width - 1), 0), pixel - left);
        }
        public Texture2D sourceRGBTexture;
        public Texture2D sourceHeightTexture;
        public Texture2D detailTexture;
        public Texture2D normalMap;
        public bool invertHeight = false;
        public PBRTextureInputMode pbrInputMode = PBRTextureInputMode.PackedTexture;
        public Texture2D packedPBRMap;
        public PackedChannelMapping packedMapping = PackedChannelMapping.StandardUnity_MRAO;

        public Texture2D metallicMap;
        public Texture2D smoothnessMap;
        public bool isRoughnessMap = true;
        public Texture2D occlusionMap;
        public Texture2D emissiveMaskMap;
        public Color emissiveColor = Color.white;
        [Range(0f, 1f)] public float emissiveIntensity = 0f;
        [Range(0, 100)] public int surfacePriority = 0;

        [Range(0f, 2f)] public float metallic = 0f;
        [Range(0f, 2f)] public float normalStrength = 1.0f;
        [Range(0f, 1f)] public float roughness = 0.8f;
        [Range(0f, 1f)] public float ambientOcclusion = 1f;
        [Range(0f, 2f)] public float parallaxDepthScale = 1f;
        [Range(MinTextureTilingScale, 10f)] public float tilingScale = 1f;
        [Range(0f, 1f)] public float heightContrast = 0.5f;
        [Range(0f, 1f)] public float seamBlendStrength = 1.0f;
        [Range(0, 3)] public int textureRotation = 0;
        public bool enableTileRotation = true;
        [Range(0f, 1f)] public float antiTilingAmount = 0.5f;
        public float featureID = -1.0f;
        [Range(0, 7)] public int zoneID = 1;
        public bool enablePulse = false;
        public Color directBaseColor = Color.gray;
        public bool enableBoundaryBlend = true;

        public bool HasMetallicTexture =>
            (pbrInputMode == PBRTextureInputMode.PackedTexture && packedPBRMap != null) ||
            (pbrInputMode == PBRTextureInputMode.SeparateTextures && metallicMap != null);

        public void UpdateMetallicTextureDefault(bool previouslyHadTexture)
        {
            bool hasTexture = HasMetallicTexture;
            if (hasTexture == previouslyHadTexture) return;
            if (hasTexture && metallic < 0.01f) metallic = 1f;
            else if (!hasTexture && Mathf.Approximately(metallic, 1f)) metallic = 0f;
        }

        public BiomePreset()
        {
            InitDefaultGradient(Color.green, Color.yellow);
        }

        public BiomePreset(string name, int id, Color shadowCol, Color highlightCol, float roughness = 0.8f, float metallic = 0f)
        {
            this.name = name;
            this.id = id;
            this.roughness = roughness;
            this.metallic = metallic;
            directBaseColor = Color.Lerp(shadowCol, highlightCol, 0.5f);
            InitDefaultGradient(shadowCol, highlightCol);
        }

        public void InitDefaultGradient(Color shadowCol, Color highlightCol)
        {
            colorRamp = new Gradient();
            GradientColorKey[] colKeys = new GradientColorKey[3];
            colKeys[0] = new GradientColorKey(shadowCol, 0.0f);
            colKeys[1] = new GradientColorKey(Color.Lerp(shadowCol, highlightCol, 0.5f), 0.5f);
            colKeys[2] = new GradientColorKey(highlightCol, 1.0f);

            GradientAlphaKey[] alphaKeys = new GradientAlphaKey[2];
            alphaKeys[0] = new GradientAlphaKey(1.0f, 0.0f);
            alphaKeys[1] = new GradientAlphaKey(1.0f, 1.0f);

            colorRamp.SetKeys(colKeys, alphaKeys);
        }

        public BiomePreset Clone()
        {
            BiomePreset clone = new(name, id, Color.black, Color.white, roughness, metallic)
            {
                mergedRampLookup = mergedRampLookup,
                mergedRampSignature = mergedRampSignature,
                sourceRGBTexture = sourceRGBTexture,
                sourceHeightTexture = sourceHeightTexture,
                detailTexture = detailTexture,
                normalMap = normalMap,
                invertHeight = invertHeight,
                pbrInputMode = pbrInputMode,
                packedPBRMap = packedPBRMap,
                packedMapping = packedMapping,
                metallicMap = metallicMap,
                smoothnessMap = smoothnessMap,
                isRoughnessMap = isRoughnessMap,
                occlusionMap = occlusionMap,
                enableTileRotation = enableTileRotation,
                antiTilingAmount = antiTilingAmount,
                normalStrength = normalStrength,
                ambientOcclusion = ambientOcclusion,
                parallaxDepthScale = parallaxDepthScale,
                tilingScale = tilingScale,
                textureRotation = textureRotation,
                heightContrast = heightContrast,
                seamBlendStrength = seamBlendStrength,
                emissiveMaskMap = emissiveMaskMap,
                emissiveColor = emissiveColor,
                emissiveIntensity = emissiveIntensity,
                featureID = featureID,
                zoneID = zoneID,
                enablePulse = enablePulse,
                directBaseColor = directBaseColor,
                enableBoundaryBlend = enableBoundaryBlend,
                surfacePriority = surfacePriority
            };

            GradientColorKey[] cKeys = colorRamp.colorKeys;
            GradientAlphaKey[] aKeys = colorRamp.alphaKeys;
            clone.colorRamp.SetKeys((GradientColorKey[])cKeys.Clone(), (GradientAlphaKey[])aKeys.Clone());
            clone.colorRamp.mode = colorRamp.mode;
            return clone;
        }
    }

    [Serializable]
    public class GradientToolSettings
    {
        public bool isActive = false;
        public int groundA_ID = 0;
        public int groundB_ID = 1;
    }

    [Serializable]
    public class BiomeScatterEntry
    {
        public int biomeID = 0;
        [Range(1, 100)] public int weight = 50;

        public BiomeScatterEntry() { }
        public BiomeScatterEntry(int id, int wt)
        {
            biomeID = id;
            weight = wt;
        }
    }

    [Serializable]
    public class GroundBrushSettings : IPenPressureSettings
    {
        public const float MaxSculptStrength = 5.0f;

        public bool isBrushActive = true;
        public SurfacePipelineMode pipelineMode = SurfacePipelineMode.TerrainAtlas;
        [Range(0.1f, 200f)] public float radius = 3.0f;
        [Range(0.01f, 1f)] public float strength = 0.5f;
        [Range(0f, 1f)] public float falloff = 0.5f;
        [Range(0f, 1f)] public float boundaryBlendWidth = 0.5f;
        public bool linkBrushRadius = true;
        [Range(0.1f, 200f)] public float geometryRadius = 3.0f;
        [Range(0.1f, 200f)] public float surfaceRadius = 3.0f;
        [Range(0.01f, MaxSculptStrength)] public float sculptStrength = 0.5f;
        [Range(0.01f, 1f)] public float paintOpacity = 1.0f;
        public BrushFalloffMode geometryFalloff = BrushFalloffMode.Smooth;
        public BrushFalloffMode surfaceFalloff = BrushFalloffMode.Smooth;
        public BrushShape geometryShape = BrushShape.Circle;
        public BrushShape surfaceShape = BrushShape.Circle;
        public Color geometryBrushColor = new(0.68f, 0.96f, 0.38f, 0.95f);
        public Color surfaceBrushColor = new(0.35f, 0.65f, 1.0f, 0.95f);

        public float GetGeometryRadius() => linkBrushRadius ? radius : geometryRadius;
        public float GetSurfaceRadius() => linkBrushRadius ? radius : surfaceRadius;
        public void SetGeometryRadius(float val)
        {
            geometryRadius = val;
            if (linkBrushRadius)
            {
                radius = val;
                surfaceRadius = val;
            }
        }
        public void SetSurfaceRadius(float val)
        {
            surfaceRadius = val;
            if (linkBrushRadius)
            {
                radius = val;
                geometryRadius = val;
            }
        }

        public bool enablePenPressure = false;
        public PenPressureMode penPressureMode = PenPressureMode.Strength;
        [Range(0.01f, 0.5f)] public float minPressure = 0.1f;

        public bool EnablePenPressure => enablePenPressure;
        public PenPressureMode PressureMode => penPressureMode;
        public float MinPressure => minPressure;
        public float Radius { get => radius; set => radius = value; }
        public float Strength { get => strength; set => strength = value; }
        public bool isPaintMode = true;
        public bool isBlendMode = false;
        public bool isFillMode = false;
        public bool isSmearMode = false;
        public bool fillDustingMode = false;
        public BrushShape shape = BrushShape.Circle;
        public BrushFalloffMode falloffMode = BrushFalloffMode.Smooth;
        public SculptDirection sculptDirection = SculptDirection.Up;
        [Range(0.5f, 10f)] public float noiseScale = 3.0f;
        [Range(0f, 1f)] public float noiseAmount = 0.45f;
        public bool allowCaveConnections = true;
        public int activeGroundID = 0;
        public int secondaryGroundID = 1;
        [Range(0f, 1.0f)] public float blendSharpness = 0.3f;
        public bool isDustingMode = false;
        public SurfaceEffectLayer activeEffectLayer = SurfaceEffectLayer.Dusting;
        public bool dustingFillMode = false;
        [Range(0.15f, 0.75f)] public float dustingAmount = 0.35f;
        public bool enableMultiBiomeBrush = false;
        public List<BiomeScatterEntry> multiBiomeSelection = new();
        [Range(0.02f, 2.0f)] public float multiBiomeNoiseScale = 0.25f;
        public Vector2 multiBiomeSeedOffset = Vector2.zero;

        public void RandomizeMultiBiomeSeed()
        {
            multiBiomeSeedOffset = new Vector2(
                UnityEngine.Random.Range(-50000f, 50000f),
                UnityEngine.Random.Range(-50000f, 50000f)
            );
        }

        public bool isSculptMode = false;
        public bool isGrabMode = false;
        public bool isCaveMode = false;
        public bool enableDynamicTopology = false;
        [Range(0.2f, 50f)] public float maxEdgeLength = 2.0f;
        public bool enableVertexRelaxation = false;

        public bool isSmoothMode = false;
        public bool isCleanupMode = false;
        [Range(0f, 1f)] public float cleanupStrength = 0.5f;
        public bool isEyedropperMode = false;
        public bool isSmoothShaded = true;

        public void AdjustGeometryStrength(float delta)
        {
            if (isCleanupMode) cleanupStrength = Mathf.Clamp01(cleanupStrength + delta);
            else sculptStrength = Mathf.Clamp(sculptStrength + delta, 0.01f, MaxSculptStrength);
        }

        public bool IsBiomeInMultiSelect(int id)
        {
            if (multiBiomeSelection == null)
            {
                return false;
            }

            for (int i = 0; i < multiBiomeSelection.Count; i++)
            {
                if (multiBiomeSelection[i].biomeID == id)
                {
                    return true;
                }
            }
            return false;
        }

        public void ToggleBiomeInMultiSelect(int id, int defaultWeight = 50)
        {
            multiBiomeSelection ??= new List<BiomeScatterEntry>();
            for (int i = 0; i < multiBiomeSelection.Count; i++)
            {
                if (multiBiomeSelection[i].biomeID == id)
                {
                    multiBiomeSelection.RemoveAt(i);
                    return;
                }
            }
            if (multiBiomeSelection.Count >= 2)
            {
                multiBiomeSelection.RemoveAt(0);
            }
            multiBiomeSelection.Add(new BiomeScatterEntry(id, defaultWeight));
        }

        public int PickBiomeAtWorldPos(Vector3 worldPos)
        {
            if (!enableMultiBiomeBrush || multiBiomeSelection == null || multiBiomeSelection.Count == 0)
            {
                return activeGroundID;
            }

            if (multiBiomeSelection.Count == 1)
            {
                return multiBiomeSelection[0].biomeID;
            }

            float weightA = Mathf.Max(1, multiBiomeSelection[0].weight);
            float weightB = Mathf.Max(1, multiBiomeSelection[1].weight);
            float ratioA = weightA / (weightA + weightB);

            float noiseVal = Sample3DPerlin(worldPos, multiBiomeNoiseScale, multiBiomeSeedOffset);

            return noiseVal <= ratioA ? multiBiomeSelection[0].biomeID : multiBiomeSelection[1].biomeID;
        }

        private static float Sample3DPerlin(Vector3 pos, float scale, Vector2 seed)
        {
            float x = (pos.x + seed.x) * scale;
            float y = (pos.y + seed.y) * scale;
            float z = (pos.z + ((seed.x + seed.y) * 0.5f)) * scale;

            float xy = Mathf.PerlinNoise(x, y);
            float xz = Mathf.PerlinNoise(x, z);
            float yz = Mathf.PerlinNoise(y, z);

            float yx = Mathf.PerlinNoise(y + 31.41f, x + 31.41f);
            float zx = Mathf.PerlinNoise(z + 31.41f, x + 31.41f);
            float zy = Mathf.PerlinNoise(z + 31.41f, y + 31.41f);

            return (xy + xz + yz + yx + zx + zy) / 6.0f;
        }

        public void PickBiomeBlendAtWorldPos(Vector3 worldPos, out int biomeA, out int biomeB, out float blendT)
        {
            if (multiBiomeSelection == null || multiBiomeSelection.Count == 0)
            {
                biomeA = activeGroundID;
                biomeB = activeGroundID;
                blendT = 0f;
                return;
            }

            if (multiBiomeSelection.Count == 1)
            {
                biomeA = multiBiomeSelection[0].biomeID;
                biomeB = biomeA;
                blendT = 0f;
                return;
            }

            biomeA = multiBiomeSelection[0].biomeID;
            biomeB = multiBiomeSelection[1].biomeID;

            float weightA = multiBiomeSelection[0].weight;
            float weightB = multiBiomeSelection[1].weight;
            float balance = weightB / Mathf.Max(1f, weightA + weightB);

            float noise = Sample3DPerlin(worldPos, multiBiomeNoiseScale, multiBiomeSeedOffset);
            float threshold = Mathf.Clamp01(balance);
            float contrast = 0.15f;

            blendT = Mathf.Clamp01((noise - (threshold - contrast)) / (2f * contrast));
        }
    }
    [Serializable]
    public class BiomeRampStop
    {
        [Range(0f, 1f)] public float position;
        public int biomeID;

        public BiomeRampStop()
        {
            position = 0f;
            biomeID = 0;
        }

        public BiomeRampStop(float pos, int id)
        {
            position = Mathf.Clamp01(pos);
            biomeID = id;
        }

        public BiomeRampStop Clone() => new(position, biomeID);
    }

    [Serializable]
    public class BiomeGradientRamp
    {
        public List<BiomeRampStop> stops = new();

        public BiomeGradientRamp()
        {
            InitDefaultAlpine(0, 1, 2, 3);
        }

        public void InitDefaultAlpine(int grassID = 0, int tundraID = 1, int rockID = 2, int snowID = 3)
        {
            stops.Clear();
            stops.Add(new BiomeRampStop(0.00f, grassID));
            stops.Add(new BiomeRampStop(0.35f, tundraID));
            stops.Add(new BiomeRampStop(0.70f, rockID));
            stops.Add(new BiomeRampStop(1.00f, snowID));
        }

        public void InitDual(int baseID, int peakID)
        {
            stops.Clear();
            stops.Add(new BiomeRampStop(0.00f, baseID));
            stops.Add(new BiomeRampStop(1.00f, peakID));
        }

        public void SortStops()
        {
            stops.Sort((a, b) => a.position.CompareTo(b.position));
        }

        public void Evaluate(float t, out int biomeA, out int biomeB, out float weightA, out float weightB)
        {
            Evaluate(t, 1.0f, out biomeA, out biomeB, out weightA, out weightB);
        }

        public void Evaluate(float t, float sharpness, out int biomeA, out int biomeB, out float weightA, out float weightB)
        {
            t = Mathf.Clamp01(t);
            if (stops == null || stops.Count == 0)
            {
                biomeA = 0; biomeB = 0; weightA = 1f; weightB = 0f;
                return;
            }

            if (stops.Count == 1)
            {
                biomeA = stops[0].biomeID; biomeB = stops[0].biomeID; weightA = 1f; weightB = 0f;
                return;
            }

            SortStops();
            if (t <= stops[0].position)
            {
                biomeA = stops[0].biomeID; biomeB = stops[0].biomeID; weightA = 1f; weightB = 0f;
                return;
            }
            if (t >= stops[^1].position)
            {
                int last = stops.Count - 1;
                biomeA = stops[last].biomeID; biomeB = stops[last].biomeID; weightA = 1f; weightB = 0f;
                return;
            }
            for (int k = 1; k < stops.Count; k++)
            {
                float p0 = stops[k - 1].position;
                float p1 = stops[k].position;

                if (t <= p1)
                {
                    biomeA = stops[k - 1].biomeID;
                    biomeB = stops[k].biomeID;

                    float span = Mathf.Max(0.0001f, p1 - p0);
                    float u = Mathf.Clamp01((t - p0) / span);

                    float smoothWeight;
                    if (sharpness >= 1.0f)
                    {
                        float uSharp = Mathf.Clamp01(((u - 0.5f) * sharpness) + 0.5f);
                        smoothWeight = Mathf.SmoothStep(0f, 1f, uSharp);
                    }
                    else
                    {
                        float sLinear = u;
                        float sSmooth = Mathf.SmoothStep(0f, 1f, u);
                        smoothWeight = Mathf.Lerp(sLinear, sSmooth, Mathf.Clamp01(sharpness));
                    }

                    weightB = smoothWeight;
                    weightA = 1.0f - smoothWeight;
                    return;
                }
            }

            biomeA = stops[^1].biomeID; biomeB = stops[^1].biomeID; weightA = 1f; weightB = 0f;
        }

        public BiomeGradientRamp Clone()
        {
            BiomeGradientRamp r = new() { stops = new List<BiomeRampStop>() };
            for (int i = 0; i < stops.Count; i++)
            {
                r.stops.Add(stops[i].Clone());
            }
            return r;
        }
    }
}
