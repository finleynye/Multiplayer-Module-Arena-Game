using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace DPT.Vertex3DTerrain.Demo
{
    [HelpURL("https://dptgames.github.io/vertex-terrain/demo-components.html")]
    [AddComponentMenu("DPT/Dynamic Biome Demo Controller")]
    [ExecuteAlways]
    public class DPT_DynamicBiomeDemoController : MonoBehaviour
    {
        internal const string DefaultTerrainMaterialPath =
            "Assets/DPTGames/Vertex_3D_Terrain/Data/Shared_Materials/MAT_Vertex3DTerrain_Default.mat";

        [Header("Target Setup")]
        [Tooltip("Defaults to MAT_Vertex3DTerrain_Default. Assign a different material here to override it.")]
        public Material terrainMaterial;
        [System.Serializable]
        public class BiomeSlotSettings
        {
            public bool active = true;

            [Tooltip("List of up to 3 biome IDs affected by this slot. Snapshot transitions adopt the destination list at the start, while numeric settings animate.")]
            public List<int> targetBiomeIDs = new() { 0 };

            [Range(0f, 5f)] public float weightMultiplier = 1f;

            [Header("Surface Overrides")]
            [Range(0f, 3f)] public float smoothness = 1f;
            [Range(0f, 3f)] public float normalStrength = 1f;
            [Range(0f, 3f)] public float parallaxDepth = 1f;
            [Range(0f, 10f)] public float emissive = 1f;

            [Header("Scatter Response")]
            [Tooltip("Live multiplier for scatter owned by the target biome. 1 keeps the configured amount, 0 hides it without rebuilding placement.")]
            [Range(0f, 1f)] public float scatterDensity = 1f;
            [Tooltip("Live RGB multiplier for generated scatter owned by the target biome. White is neutral.")]
            [ColorUsage(true, true)] public Color scatterColourMultiplier = Color.white;

            [Header("Flow Animation")]
            public bool enableFlow = false;
            [Tooltip("Uses world-up projection on steep surfaces, matching the material's Waterfall Projection option.")]
            public bool waterfallProjection = false;
            [Tooltip("Oscillates the flow back and forth (like a shore or tide) instead of continuous streaming.")]
            public bool flowBackAndForth = false;
            [Tooltip("Uses gentle overlapping lake ripples. Takes precedence over Back and Forth, matching the material's Lake flow mode.")]
            public bool flowLake = false;
            [Range(0f, 359f)] public float flowCompassHeading = 0f;
            [Range(-1f, 1f)] public float flowSpeed = 0.15f;

            [Header("Dusting Layer")]
            public bool enableDusting = false;
            public int dustingBiomeID = 0;
            [Range(0f, 2f)] public float dustingStrength = 1f;
            [Range(0f, 1f)] public float dustingSlopeThreshold = 0.35f;
            [SerializeField, HideInInspector] private Vector4 capturedSlotVector;
            [SerializeField, HideInInspector] private Vector4 capturedFlowVector;
            [SerializeField, HideInInspector] private bool hasCapturedVectors;

            internal object MemberwiseCloneForController()
            {
                return MemberwiseClone();
            }

            public Vector3 ToSlotVector(bool forceActive = false)
            {
                bool isSlotActive = forceActive || active;
                int count = isSlotActive ? Mathf.Clamp(targetBiomeIDs != null ? targetBiomeIDs.Count : 0, 0, 3) : 0;
                if (count <= 0)
                {
                    return Vector3.zero;
                }

                float packed = PackBiomeIDs(targetBiomeIDs);
                return new Vector3(count, packed, weightMultiplier);
            }

            public Vector4 ToParamsVector()
            {
                return new Vector4(smoothness, normalStrength, parallaxDepth, emissive);
            }

            public Vector4 ToMaterialSlotVector(bool forceActive = false)
            {
                if (!active && !forceActive && hasCapturedVectors)
                {
                    return capturedSlotVector;
                }

                Vector3 slot = ToSlotVector(forceActive);
                return new Vector4(slot.x, slot.y, slot.z, waterfallProjection ? 1f : 0f);
            }

            public Vector4 ToScatterVector()
            {
                return new Vector4(
                    Mathf.Max(0f, scatterColourMultiplier.r),
                    Mathf.Max(0f, scatterColourMultiplier.g),
                    Mathf.Max(0f, scatterColourMultiplier.b),
                    Mathf.Clamp01(scatterDensity));
            }

            public Vector4 ToFlowVector()
            {
                if (!enableFlow)
                {
                    return hasCapturedVectors ? capturedFlowVector : Vector4.zero;
                }

                float rad = flowCompassHeading * Mathf.Deg2Rad;
                float vx = Mathf.Cos(rad);
                float vy = Mathf.Sin(rad);
                float mode = flowLake ? 3.0f : flowBackAndForth ? 2.0f : 1.0f;
                return new Vector4(vx, vy, flowSpeed, mode);
            }

            public Vector4 ToDustingVector()
            {
                return new Vector4(
                    dustingBiomeID,
                    dustingStrength,
                    dustingSlopeThreshold,
                    enableDusting ? 1.0f : 0.0f
                );
            }

            public void FromVectors(
                Vector4 slotVec,
                Vector4 paramsVec,
                Vector4 flowVec,
                Vector4 dustingVec,
                Vector4 scatterVec)
            {
                capturedSlotVector = slotVec;
                capturedFlowVector = flowVec;
                hasCapturedVectors = true;
                int count = Mathf.Clamp(Mathf.RoundToInt(slotVec.x), 0, 3);
                active = count > 0;
                targetBiomeIDs = UnpackBiomeIDs(slotVec.y, count);
                weightMultiplier = slotVec.z;
                waterfallProjection = slotVec.w > 0.5f;

                smoothness = paramsVec.x;
                normalStrength = paramsVec.y;
                parallaxDepth = paramsVec.z;
                emissive = paramsVec.w;

                scatterColourMultiplier = new Color(scatterVec.x, scatterVec.y, scatterVec.z, 1f);
                scatterDensity = Mathf.Clamp01(scatterVec.w);

                enableFlow = flowVec.w > 0.5f;
                flowBackAndForth = flowVec.w > 1.5f && flowVec.w < 2.5f;
                flowLake = flowVec.w > 2.5f;
                flowSpeed = flowVec.z;
                float heading = Mathf.Atan2(flowVec.y, flowVec.x) * Mathf.Rad2Deg;
                if (heading < 0f)
                {
                    heading += 360f;
                }

                flowCompassHeading = heading;

                dustingBiomeID = Mathf.RoundToInt(dustingVec.x);
                dustingStrength = dustingVec.y;
                dustingSlopeThreshold = dustingVec.z;
                enableDusting = dustingVec.w > 0.5f;
            }

            internal void CopyValuesTo(BiomeSlotSettings destination)
            {
                destination.active = active;
                destination.targetBiomeIDs ??= new List<int>(3);
                if (!ReferenceEquals(targetBiomeIDs, destination.targetBiomeIDs))
                {
                    destination.targetBiomeIDs.Clear();
                    if (targetBiomeIDs != null) destination.targetBiomeIDs.AddRange(targetBiomeIDs);
                }
                destination.weightMultiplier = weightMultiplier;
                destination.smoothness = smoothness;
                destination.normalStrength = normalStrength;
                destination.parallaxDepth = parallaxDepth;
                destination.emissive = emissive;
                destination.scatterDensity = scatterDensity;
                destination.scatterColourMultiplier = scatterColourMultiplier;
                destination.enableFlow = enableFlow;
                destination.waterfallProjection = waterfallProjection;
                destination.flowBackAndForth = flowBackAndForth;
                destination.flowLake = flowLake;
                destination.flowCompassHeading = flowCompassHeading;
                destination.flowSpeed = flowSpeed;
                destination.enableDusting = enableDusting;
                destination.dustingBiomeID = dustingBiomeID;
                destination.dustingStrength = dustingStrength;
                destination.dustingSlopeThreshold = dustingSlopeThreshold;
                destination.capturedSlotVector = capturedSlotVector;
                destination.capturedFlowVector = capturedFlowVector;
                destination.hasCapturedVectors = hasCapturedVectors;
            }
            internal bool SameValues(BiomeSlotSettings other)
            {
                if (!active.Equals(other.active)) return false;
                int count = targetBiomeIDs?.Count ?? 0;
                if (count != (other.targetBiomeIDs?.Count ?? 0)) return false;
                for (int i = 0; i < count; i++) if (targetBiomeIDs[i] != other.targetBiomeIDs[i]) return false;
                if (!weightMultiplier.Equals(other.weightMultiplier)) return false;
                if (!smoothness.Equals(other.smoothness)) return false;
                if (!normalStrength.Equals(other.normalStrength)) return false;
                if (!parallaxDepth.Equals(other.parallaxDepth)) return false;
                if (!emissive.Equals(other.emissive)) return false;
                if (!scatterDensity.Equals(other.scatterDensity)) return false;
                if (!scatterColourMultiplier.Equals(other.scatterColourMultiplier)) return false;
                if (!enableFlow.Equals(other.enableFlow)) return false;
                if (!waterfallProjection.Equals(other.waterfallProjection)) return false;
                if (!flowBackAndForth.Equals(other.flowBackAndForth)) return false;
                if (!flowLake.Equals(other.flowLake)) return false;
                if (!flowCompassHeading.Equals(other.flowCompassHeading)) return false;
                if (!flowSpeed.Equals(other.flowSpeed)) return false;
                if (!enableDusting.Equals(other.enableDusting)) return false;
                if (!dustingBiomeID.Equals(other.dustingBiomeID)) return false;
                if (!dustingStrength.Equals(other.dustingStrength)) return false;
                if (!dustingSlopeThreshold.Equals(other.dustingSlopeThreshold)) return false;
                if (!capturedSlotVector.Equals(other.capturedSlotVector)) return false;
                if (!capturedFlowVector.Equals(other.capturedFlowVector)) return false;
                if (!hasCapturedVectors.Equals(other.hasCapturedVectors)) return false;
                return true;
            }
        }

        public static float PackBiomeIDs(IReadOnlyList<int> biomeIDs)
        {
            if (biomeIDs == null || biomeIDs.Count == 0)
            {
                return 0f;
            }

            uint packed = 0u;
            int count = Mathf.Min(biomeIDs.Count, 3);
            for (int i = 0; i < count; i++)
            {
                int id = Mathf.Clamp(biomeIDs[i], 0, 255);
                packed |= (uint)id << (i * 8);
            }
            return packed;
        }

        public static List<int> UnpackBiomeIDs(float packedValue, int count)
        {
            uint packed = (uint)Mathf.Clamp(Mathf.RoundToInt(packedValue), 0, 16777215);
            count = Mathf.Clamp(count, 0, 3);
            List<int> ids = new();
            for (int i = 0; i < count; i++)
            {
                ids.Add((int)((packed >> (i * 8)) & 0xFFu));
            }
            if (ids.Count == 0)
            {
                ids.Add(0);
            }

            return ids;
        }


        [Serializable]
        public class StylizedLightingSettings
        {
            [Range(0f, 1f)] public float shadowTerminator = 0.3f;
            [Range(0f, 1f)] public float lightTerminator = 0.5f;
            [ColorUsage(true, true)] public Color shadowTint = Color.black;
            public float shadowStrength = 1f;
            public float boost = 1f;
            [Range(0f, 1f)] public float normalSmoothness = 0.5f;
            [Range(0f, 1f)] public float castShadowMin = 0.3f;
            [Range(0f, 1f)] public float castShadowMax = 0.5f;
            [ColorUsage(true, true)] public Color rimColor = new(0.1f, 0.3f, 0.8f, 1f);
            public float rimPower = 3.5f;
            public float rimStrength = 1f;

            public StylizedLightingSettings Copy()
            {
                return (StylizedLightingSettings)MemberwiseClone();
            }

            public static StylizedLightingSettings Lerp(StylizedLightingSettings a, StylizedLightingSettings b, float t)
            {
                return new StylizedLightingSettings
                {
                    shadowTerminator = Mathf.Lerp(a.shadowTerminator, b.shadowTerminator, t),
                    lightTerminator = Mathf.Lerp(a.lightTerminator, b.lightTerminator, t),
                    shadowTint = Color.LerpUnclamped(a.shadowTint, b.shadowTint, t),
                    shadowStrength = Mathf.Lerp(a.shadowStrength, b.shadowStrength, t),
                    boost = Mathf.Lerp(a.boost, b.boost, t),
                    normalSmoothness = Mathf.Lerp(a.normalSmoothness, b.normalSmoothness, t),
                    castShadowMin = Mathf.Lerp(a.castShadowMin, b.castShadowMin, t),
                    castShadowMax = Mathf.Lerp(a.castShadowMax, b.castShadowMax, t),
                    rimColor = Color.LerpUnclamped(a.rimColor, b.rimColor, t),
                    rimPower = Mathf.Lerp(a.rimPower, b.rimPower, t),
                    rimStrength = Mathf.Lerp(a.rimStrength, b.rimStrength, t)
                };
            }

            internal void CopyValuesTo(StylizedLightingSettings destination)
            {
                destination.shadowTerminator = shadowTerminator;
                destination.lightTerminator = lightTerminator;
                destination.shadowTint = shadowTint;
                destination.shadowStrength = shadowStrength;
                destination.boost = boost;
                destination.normalSmoothness = normalSmoothness;
                destination.castShadowMin = castShadowMin;
                destination.castShadowMax = castShadowMax;
                destination.rimColor = rimColor;
                destination.rimPower = rimPower;
                destination.rimStrength = rimStrength;
            }
            internal bool SameValues(StylizedLightingSettings other)
            {
                if (!shadowTerminator.Equals(other.shadowTerminator)) return false;
                if (!lightTerminator.Equals(other.lightTerminator)) return false;
                if (!shadowTint.Equals(other.shadowTint)) return false;
                if (!shadowStrength.Equals(other.shadowStrength)) return false;
                if (!boost.Equals(other.boost)) return false;
                if (!normalSmoothness.Equals(other.normalSmoothness)) return false;
                if (!castShadowMin.Equals(other.castShadowMin)) return false;
                if (!castShadowMax.Equals(other.castShadowMax)) return false;
                if (!rimColor.Equals(other.rimColor)) return false;
                if (!rimPower.Equals(other.rimPower)) return false;
                if (!rimStrength.Equals(other.rimStrength)) return false;
                return true;
            }
        }

        [Serializable]
        public class DirectionalLightSettings
        {
            [Tooltip("World-space light rotation in degrees.")]
            public Vector3 worldEulerAngles = new(45f, 0f, 0f);
            [Min(0f)] public float intensity = 1f;
            [ColorUsage(true, true)] public Color colour = Color.white;

            public DirectionalLightSettings Copy()
            {
                return (DirectionalLightSettings)MemberwiseClone();
            }

            public static DirectionalLightSettings Lerp(DirectionalLightSettings a, DirectionalLightSettings b, float t)
            {
                return new DirectionalLightSettings
                {
                    worldEulerAngles = Quaternion.Slerp(
                        Quaternion.Euler(a.worldEulerAngles), Quaternion.Euler(b.worldEulerAngles), t).eulerAngles,
                    intensity = Mathf.Lerp(a.intensity, b.intensity, t),
                    colour = Color.LerpUnclamped(a.colour, b.colour, t)
                };
            }

            internal void CopyValuesTo(DirectionalLightSettings destination)
            {
                destination.worldEulerAngles = worldEulerAngles;
                destination.intensity = intensity;
                destination.colour = colour;
            }
            internal bool SameValues(DirectionalLightSettings other)
            {
                if (!worldEulerAngles.Equals(other.worldEulerAngles)) return false;
                if (!intensity.Equals(other.intensity)) return false;
                if (!colour.Equals(other.colour)) return false;
                return true;
            }
        }

        [Serializable]
        public class WindSettings
        {
            public bool isCaptured;
            public bool enabled;
            [Min(0f)] public float strength = 1f;
            public Vector4 direction = new(1f, 0f, 0f, 0f);
            [Min(0.0001f)] public float heightToTip = 1f;

            public WindSettings Copy() => (WindSettings)MemberwiseClone();

            public static WindSettings Lerp(WindSettings a, WindSettings b, float t)
            {
                if (!b.isCaptured) return a.Copy();
                if (t <= 0f) return a.Copy();
                if (t >= 1f) return b.Copy();
                Vector3 direction = Vector3.Slerp((Vector3)a.direction, (Vector3)b.direction, t);
                return new WindSettings
                {
                    isCaptured = true,
                    enabled = a.enabled || b.enabled,
                    strength = Mathf.Lerp(a.enabled ? a.strength : 0f, b.enabled ? b.strength : 0f, t),
                    direction = new Vector4(direction.x, direction.y, direction.z, Mathf.Lerp(a.direction.w, b.direction.w, t)),
                    heightToTip = Mathf.Lerp(a.heightToTip, b.heightToTip, t)
                };
            }

            internal void CopyValuesTo(WindSettings destination)
            {
                destination.isCaptured = isCaptured;
                destination.enabled = enabled;
                destination.strength = strength;
                destination.direction = direction;
                destination.heightToTip = heightToTip;
            }
            internal bool SameValues(WindSettings other)
            {
                if (!isCaptured.Equals(other.isCaptured)) return false;
                if (!enabled.Equals(other.enabled)) return false;
                if (!strength.Equals(other.strength)) return false;
                if (!direction.Equals(other.direction)) return false;
                if (!heightToTip.Equals(other.heightToTip)) return false;
                return true;
            }
        }

        [Serializable]
        public class EnvironmentState
        {
            public bool dynamicBiomesEnabled = true;
            public BiomeSlotSettings slot1 = new();
            public BiomeSlotSettings slot2 = new();
            public BiomeSlotSettings slot3 = new();
            public BiomeSlotSettings slot4 = new();
            public StylizedLightingSettings stylizedLighting = new();
            public DirectionalLightSettings directionalLight = new();
            public WindSettings wind = new();

            public BiomeSlotSettings GetSlot(int index)
            {
                return index switch
                {
                    0 => slot1,
                    1 => slot2,
                    2 => slot3,
                    _ => slot4
                };
            }

            public void SetSlot(int index, BiomeSlotSettings slot)
            {
                switch (index)
                {
                    case 0: slot1 = slot; break;
                    case 1: slot2 = slot; break;
                    case 2: slot3 = slot; break;
                    case 3: slot4 = slot; break;
                }
            }

            public EnvironmentState Copy()
            {
                return new EnvironmentState
                {
                    dynamicBiomesEnabled = dynamicBiomesEnabled,
                    slot1 = CopySlot(slot1),
                    slot2 = CopySlot(slot2),
                    slot3 = CopySlot(slot3),
                    slot4 = CopySlot(slot4),
                    stylizedLighting = stylizedLighting?.Copy() ?? new StylizedLightingSettings(),
                    directionalLight = directionalLight?.Copy() ?? new DirectionalLightSettings(),
                    wind = wind?.Copy() ?? new WindSettings()
                };
            }
        }

        [Serializable]
        public class EnvironmentProfile
        {
            [Tooltip("Examples: Spring, Summer, Autumn, Winter, Drought, Flooding.")]
            public string profileName = "Environment";

            [Tooltip("Seconds to animate into this profile when requested. In a sequence, the first profile supplies the starting appearance.")]
            [Min(0f)] public float transitionSeconds = 10f;

            [Tooltip("Ease across this transition. Leave the default curve for a gentle transition.")]
            public AnimationCurve easing = AnimationCurve.EaseInOut(0, 0, 1, 1);

            [Header("Affected Modifier Slots")]
            [Tooltip("Only checked slots will be changed. Others retain their state from the previous profile.")]
            public bool affectSlot1;
            public bool affectSlot2;
            public bool affectSlot3;
            public bool affectSlot4;

            [Header("Optional Environment Controls")]
            [Tooltip("Changes only numeric/colour settings AND only if stylized lighting is already enabled on the material. No shader keywords are changed.")]
            public bool affectStylizedLighting;
            public bool affectDirectionalLight;
            [Tooltip("Animate captured wind strength, direction and root-to-tip height. Wind fades to zero when a profile switches it off. Older profiles without captured wind leave it unchanged; recapture to add wind settings.")]
            public bool affectWind;

            [SerializeField, HideInInspector]
            public EnvironmentState target = new();

            [SerializeField, HideInInspector]
            public bool isCaptured;

            public bool AffectsSlot(int i)
            {
                return i switch
                {
                    0 => affectSlot1,
                    1 => affectSlot2,
                    2 => affectSlot3,
                    _ => affectSlot4
                };
            }
        }

        [Header("Environment Profiles")]
        [Tooltip("Each captured profile is an independent copy of the current material and Sun. Profile 1 is the starting appearance.")]
        public List<EnvironmentProfile> profiles = new();

        [Tooltip("Optional scene directional light. Independent of stylized shader lighting.")]
        public Light sun;

        [Header("Playback")]
        [Tooltip("Automatically run the sequence when entering Play Mode. Leave unchecked to start it with Run Sequence From Start.")]
        public bool playOnStart = false;
        [Tooltip("Transition from the last profile back to the first without snapping.")]
        public bool loop = true;
        [Min(0.01f)] public float loopReturnSeconds = 10f;
        [Min(0f)] public float playbackSpeed = 1f;

        [Header("Edit Mode Preview")]
        [Tooltip("Preview writes temporary values into the referenced shared material and Sun. Stop and Restore before capturing or saving assets.")]
        public bool previewInEditMode;
        [Range(0f, 1f)] public float previewNormalized;

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropEnableDynamic = Shader.PropertyToID("_Enable_Dynamic_Biomes");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int[] PropSlots = {
            Shader.PropertyToID("_Dynamic_Biome_Slot1"),
            Shader.PropertyToID("_Dynamic_Biome_Slot2"),
            Shader.PropertyToID("_Dynamic_Biome_Slot3"),
            Shader.PropertyToID("_Dynamic_Biome_Slot4")
        };
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int[] PropParams = {
            Shader.PropertyToID("_Dynamic_Biome_Slot1_Params"),
            Shader.PropertyToID("_Dynamic_Biome_Slot2_Params"),
            Shader.PropertyToID("_Dynamic_Biome_Slot3_Params"),
            Shader.PropertyToID("_Dynamic_Biome_Slot4_Params")
        };
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int[] PropFlow = {
            Shader.PropertyToID("_Dynamic_Biome_Slot1_Flow"),
            Shader.PropertyToID("_Dynamic_Biome_Slot2_Flow"),
            Shader.PropertyToID("_Dynamic_Biome_Slot3_Flow"),
            Shader.PropertyToID("_Dynamic_Biome_Slot4_Flow")
        };
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int[] PropDusting = {
            Shader.PropertyToID("_Dynamic_Biome_Slot1_Dusting"),
            Shader.PropertyToID("_Dynamic_Biome_Slot2_Dusting"),
            Shader.PropertyToID("_Dynamic_Biome_Slot3_Dusting"),
            Shader.PropertyToID("_Dynamic_Biome_Slot4_Dusting")
        };
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int[] PropScatter = {
            Shader.PropertyToID("_Dynamic_Biome_Slot1_Scatter"),
            Shader.PropertyToID("_Dynamic_Biome_Slot2_Scatter"),
            Shader.PropertyToID("_Dynamic_Biome_Slot3_Scatter"),
            Shader.PropertyToID("_Dynamic_Biome_Slot4_Scatter")
        };

        private const string StylizedKeyword = "_STYLIZED_LIGHTING";
        private const string WindKeyword = "_DPT_SCATTER_WIND";
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropWindToggle = Shader.PropertyToID(WindKeyword);
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropWindStrength = Shader.PropertyToID("_Wind_Strength");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropWindDirection = Shader.PropertyToID("_Wind_Direction");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropWindHeightToTip = Shader.PropertyToID("_Height_To_Tip");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropStylizedToggle = Shader.PropertyToID("_Stylized_Lighting");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropShadowTerminator = Shader.PropertyToID("_Shadow_Terminator");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropLightTerminator = Shader.PropertyToID("_Light_Terminator");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropShadowTint = Shader.PropertyToID("_Shadow_Tint");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropShadowStrength = Shader.PropertyToID("_Shadow_Strength");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropBoost = Shader.PropertyToID("_Boost");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropNormalSmoothness = Shader.PropertyToID("_Light_Normal_Smoothness");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropCastShadowMin = Shader.PropertyToID("_Cast_Shadow_Min");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropCastShadowMax = Shader.PropertyToID("_Cast_Shadow_Max");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropRimColor = Shader.PropertyToID("_Rim_Color");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropRimPower = Shader.PropertyToID("_Rim_Power");
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int PropRimStrength = Shader.PropertyToID("_Rim_Strength");
        private EnvironmentState _liveOriginal;
        private Material _liveMaterial;
        private Light _liveSun;
        private bool _allowStylizedLighting;
        private float _lastPreviewNormalized = -1f;
        private bool _needsPreviewRefresh;
        private bool _wasPreviewing;
        private EnvironmentState _sequenceBaseline;
        private bool _profileSession;
        private EnvironmentState _profileFrom, _profileTo;
        private EnvironmentProfile _requestedProfile;
        private float _profileElapsed, _profileDuration;
#if UNITY_EDITOR
        private double _lastEditorTickTime;
#endif

        public float TotalDuration
        {
            get
            {
                if (!HasPlayableSequence)
                {
                    return 0f;
                }

                float total = 0f;
                for (int i = 1; i < profiles.Count; i++)
                {
                    if (profiles[i] != null)
                    {
                        total += Mathf.Max(0f, profiles[i].transitionSeconds);
                    }
                }

                if (loop)
                {
                    total += Mathf.Max(0.01f, loopReturnSeconds);
                }

                return total;
            }
        }

        public float CurrentTimeSeconds { get; private set; }
        public bool IsPlaying { get; private set; }
        public bool HasActiveSession => _liveOriginal != null;
        public bool IsProfileSession => _profileSession;
        public bool HasPendingProfileTransition => _profileSession && _profileElapsed < _profileDuration;
        public int ActiveProfileIndex { get; private set; } = -1;
        public int RequestedProfileIndex { get; private set; } = -1;
        public float CurrentPlaybackDuration => _profileSession ? _profileDuration : TotalDuration;
        public bool HasPlayableSequence => profiles != null && profiles.Count >= 2 && AllProfilesCaptured();
        public bool IsPreviewActive => _liveOriginal != null && !Application.isPlaying;

        private bool AllProfilesCaptured()
        {
            if (profiles == null)
            {
                return false;
            }

            foreach (EnvironmentProfile profile in profiles)
            {
                if (profile == null || !profile.isCaptured || profile.target == null)
                {
                    return false;
                }
            }

            return true;
        }

        private void OnEnable()
        {
            ResolveMaterial();
#if UNITY_EDITOR
            EditorApplication.update -= EditorPlaybackTick;
            EditorApplication.update += EditorPlaybackTick;
            _lastEditorTickTime = EditorApplication.timeSinceStartup;
#endif
            if (Application.isPlaying)
            {
                CurrentTimeSeconds = 0f;
                IsPlaying = playOnStart && HasPlayableSequence && TotalDuration > 0f;
                if (IsPlaying)
                {
                    BeginLiveSession();
                    ApplyAtTime(0f);
                }
            }
            else
            {
                _needsPreviewRefresh = true;
            }
        }

        private void OnDisable()
        {
#if UNITY_EDITOR
            EditorApplication.update -= EditorPlaybackTick;
#endif
            EndLiveSession();
            IsPlaying = false;
            _wasPreviewing = false;
        }

        private void OnDestroy()
        {
            EndLiveSession();
        }

        private void OnValidate()
        {
            previewNormalized = Mathf.Clamp01(previewNormalized);
            loopReturnSeconds = Mathf.Max(0.01f, loopReturnSeconds);
            playbackSpeed = Mathf.Max(0f, playbackSpeed);
            _needsPreviewRefresh = true;
        }

        private void Update()
        {
            if (Application.isPlaying)
            {
                AdvancePlayback(Time.deltaTime);
                return;
            }
            if (IsPlaying)
            {
                return;
            }
            if (_profileSession) return;

            if (!previewInEditMode || !HasPlayableSequence)
            {
                if (_liveOriginal != null)
                {
                    EndLiveSession();
                }

                _wasPreviewing = false;
                _needsPreviewRefresh = false;
                return;
            }

            if (!_wasPreviewing || _needsPreviewRefresh || !Mathf.Approximately(_lastPreviewNormalized, previewNormalized))
            {
                BeginLiveSession();
                ApplyAtTime(previewNormalized * TotalDuration);
                _lastPreviewNormalized = previewNormalized;
                _needsPreviewRefresh = false;
                _wasPreviewing = true;
            }
        }

        private void AdvancePlayback(float deltaSeconds)
        {
            if (!IsPlaying)
            {
                return;
            }
            if (_profileSession)
            {
                _profileElapsed = Mathf.Min(_profileDuration, _profileElapsed + Mathf.Max(0f, deltaSeconds) * playbackSpeed);
                CurrentTimeSeconds = _profileElapsed;
                ApplyRequestedProfile();
                return;
            }

            if (!HasPlayableSequence || TotalDuration <= 0f)
            {
                IsPlaying = false;
                return;
            }
            float total = TotalDuration;
            CurrentTimeSeconds += Mathf.Max(0f, deltaSeconds) * playbackSpeed;
            if (loop)
            {
                if (CurrentTimeSeconds >= total) _sequenceBaseline = EvaluateAtTime(total).Copy();
                CurrentTimeSeconds = Mathf.Repeat(CurrentTimeSeconds, total);
            }
            else if (CurrentTimeSeconds >= total)
            {
                CurrentTimeSeconds = total;
                IsPlaying = false;
            }
            ApplyAtTime(CurrentTimeSeconds);
        }

#if UNITY_EDITOR
        private void EditorPlaybackTick()
        {
            if (this == null || Application.isPlaying)
            {
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            double delta = Math.Max(0d, now - _lastEditorTickTime);
            _lastEditorTickTime = now;
            if (!IsPlaying)
            {
                return;
            }

            AdvancePlayback((float)delta);
            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }
#endif

        private void Reset()
        {
            ResolveMaterial();
        }

        private void ResolveMaterial()
        {
            if (terrainMaterial != null)
            {
                return;
            }

#if UNITY_EDITOR
            terrainMaterial = AssetDatabase.LoadAssetAtPath<Material>(DefaultTerrainMaterialPath);
#endif
            if (terrainMaterial == null && TryGetComponent(out Renderer renderer))
            {
                terrainMaterial = renderer.sharedMaterial;
            }
        }

        private void BeginLiveSession()
        {
            ResolveMaterial();
            if (terrainMaterial == null)
            {
                return;
            }

            if (_liveOriginal != null && _liveMaterial == terrainMaterial && _liveSun == sun)
            {
                return;
            }

            EndLiveSession();
            _liveMaterial = terrainMaterial;
            _liveSun = sun;
            _liveOriginal = ReadScene(_liveMaterial, _liveSun);
            _sequenceBaseline = _liveOriginal.Copy();
            _allowStylizedLighting = _liveMaterial.IsKeywordEnabled(StylizedKeyword) &&
                (!_liveMaterial.HasProperty(PropStylizedToggle) || _liveMaterial.GetFloat(PropStylizedToggle) > 0.5f);
        }

        private void EndLiveSession()
        {
            if (_liveOriginal != null) ApplyState(_liveMaterial, _liveSun, _liveOriginal, true);
            _liveOriginal = null;
            _liveMaterial = null;
            _liveSun = null;
            _lastPreviewNormalized = -1f;
            _sequenceBaseline = null;
            _profileSession = false;
            _profileFrom = _profileTo = null;
            _requestedProfile = null;
            ActiveProfileIndex = RequestedProfileIndex = -1;
        }
        private bool CanCaptureCurrentMaterial()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[DPT] Capture profiles in Edit Mode, not Play mode.", this);
                return false;
            }
            if (previewInEditMode || _liveOriginal != null)
            {
                Debug.LogWarning("[DPT] Stop and restore timeline preview before capturing the real material.", this);
                return false;
            }
            ResolveMaterial();
            if (terrainMaterial == null)
            {
                Debug.LogWarning("[DPT] Assign a Terrain Material before capturing a profile.", this);
                return false;
            }
            return true;
        }

        [ContextMenu("Capture Current Material as NEW Environment Profile")]
        public void CaptureNewProfileFromMaterial()
        {
            if (!CanCaptureCurrentMaterial())
            {
                return;
            }

            profiles ??= new List<EnvironmentProfile>();
            EnvironmentProfile profile = new()
            {
                profileName = "Profile " + (profiles.Count + 1),
                target = ReadScene(terrainMaterial, sun),
                isCaptured = true
            };
            if (profiles.Count > 0 && AllProfilesCaptured())
            {
                DetectAffectedChannels(profile, StateBeforeProfile(profiles.Count), profile.target);
            }
            else if (profiles.Count == 0)
            {
                profile.affectSlot1 = profile.affectSlot2 = profile.affectSlot3 = profile.affectSlot4 = true;
                profile.affectStylizedLighting = profile.affectDirectionalLight = profile.affectWind = true;
            }

            profiles.Add(profile);
            _needsPreviewRefresh = true;
        }

        [ContextMenu("Stop Environment Preview and Restore")]
        public void RestorePreview()
        {
            StopAndRestore();
        }

        public bool CaptureCurrentMaterialIntoProfile(int index, bool detectChangedChannels = true)
        {
            if (!CanCaptureCurrentMaterial())
            {
                return false;
            }

            if (profiles == null || index < 0 || index >= profiles.Count || profiles[index] == null)
            {
                Debug.LogWarning("[DPT] Select an existing profile before capturing.", this);
                return false;
            }
            if (index > 0 && !profiles[0].isCaptured)
            {
                Debug.LogWarning("[DPT] Capture the first profile before later profiles.", this);
                return false;
            }
            EnvironmentState captured = ReadScene(terrainMaterial, sun);
            EnvironmentProfile profile = profiles[index];
            profile.target = captured;
            profile.isCaptured = true;
            if (index > 0 && detectChangedChannels)
            {
                DetectAffectedChannels(profile, StateBeforeProfile(index), captured);
            }

            _needsPreviewRefresh = true;
            return true;
        }
        public bool ApplyProfileToMaterial(int index)
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[DPT] Apply saved profiles to the source material in Edit Mode.", this);
                return false;
            }
            if (previewInEditMode || _liveOriginal != null || IsPlaying)
            {
                Debug.LogWarning("[DPT] Stop and restore playback or preview before applying a saved profile.", this);
                return false;
            }
            if (profiles == null || index < 0 || index >= profiles.Count ||
                profiles[index] == null || !profiles[index].isCaptured || profiles[index].target == null)
            {
                Debug.LogWarning("[DPT] The selected Environment Profile has not been captured.", this);
                return false;
            }
            ResolveMaterial();
            if (terrainMaterial == null)
            {
                Debug.LogWarning("[DPT] Assign a Terrain Material before applying a profile.", this);
                return false;
            }

#if UNITY_EDITOR
            Undo.RecordObject(terrainMaterial, "Apply Environment Profile to Material");
            if (sun != null)
            {
                Undo.RecordObject(sun, "Apply Environment Profile Lighting");
                Undo.RecordObject(sun.transform, "Apply Environment Profile Sun Rotation");
            }
#endif
            ApplyState(terrainMaterial, sun, profiles[index].target, true);

#if UNITY_EDITOR
            EditorUtility.SetDirty(terrainMaterial);
            if (sun != null)
            {
                EditorUtility.SetDirty(sun);
                EditorUtility.SetDirty(sun.transform);
                if (PrefabUtility.IsPartOfPrefabInstance(sun))
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(sun);
                }

                if (PrefabUtility.IsPartOfPrefabInstance(sun.transform))
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(sun.transform);
                }
            }
            SceneView.RepaintAll();
#endif
            return true;
        }
        private EnvironmentState StateBeforeProfile(int index)
        {
            if (profiles == null || profiles.Count == 0 || profiles[0] == null || !profiles[0].isCaptured)
            {
                return new EnvironmentState();
            }

            EnvironmentState state = profiles[0].target.Copy();
            for (int i = 1; i < Mathf.Min(index, profiles.Count); i++)
            {
                if (profiles[i] != null && profiles[i].isCaptured)
                {
                    state = BuildEndState(state, profiles[i]);
                }
            }

            return state;
        }

        private static void DetectAffectedChannels(EnvironmentProfile profile, EnvironmentState previous, EnvironmentState current)
        {
            profile.affectSlot1 = !SameSlot(previous.slot1, current.slot1);
            profile.affectSlot2 = !SameSlot(previous.slot2, current.slot2);
            profile.affectSlot3 = !SameSlot(previous.slot3, current.slot3);
            profile.affectSlot4 = !SameSlot(previous.slot4, current.slot4);
            profile.affectStylizedLighting = !SameLighting(previous.stylizedLighting, current.stylizedLighting);
            profile.affectDirectionalLight = !SameLight(previous.directionalLight, current.directionalLight);
            profile.affectWind = !SameWind(previous.wind, current.wind);
        }

        private static bool Close(Vector4 a, Vector4 b)
        {
            return (a - b).sqrMagnitude < 0.00000001f;
        }

        private static bool Close(float a, float b)
        {
            return Mathf.Abs(a - b) < 0.0001f;
        }

        private static bool Close(Color a, Color b)
        {
            return Close((Vector4)a, (Vector4)b);
        }

        private static bool SameSlot(BiomeSlotSettings a, BiomeSlotSettings b)
        {
            if (a == null || b == null)
            {
                return a == b;
            }

            if (a.active != b.active)
            {
                return false;
            }

            return !a.active || Close(a.ToMaterialSlotVector(), b.ToMaterialSlotVector()) &&
                   Close(a.ToParamsVector(), b.ToParamsVector()) &&
                   Close(a.ToFlowVector(), b.ToFlowVector()) &&
                   Close(a.ToDustingVector(), b.ToDustingVector()) &&
                   Close(a.ToScatterVector(), b.ToScatterVector());
        }

        private static bool SameLighting(StylizedLightingSettings a, StylizedLightingSettings b)
        {
            return a == null || b == null
                ? a == b
                : Close(a.shadowTerminator, b.shadowTerminator) &&
                   Close(a.lightTerminator, b.lightTerminator) &&
                   Close(a.shadowTint, b.shadowTint) &&
                   Close(a.shadowStrength, b.shadowStrength) &&
                   Close(a.boost, b.boost) &&
                   Close(a.normalSmoothness, b.normalSmoothness) &&
                   Close(a.castShadowMin, b.castShadowMin) &&
                   Close(a.castShadowMax, b.castShadowMax) &&
                   Close(a.rimColor, b.rimColor) &&
                   Close(a.rimPower, b.rimPower) &&
                   Close(a.rimStrength, b.rimStrength);
        }

        private static bool SameLight(DirectionalLightSettings a, DirectionalLightSettings b)
        {
            return a == null || b == null
                ? a == b
                : Quaternion.Angle(Quaternion.Euler(a.worldEulerAngles), Quaternion.Euler(b.worldEulerAngles)) < 0.01f &&
                   Close(a.intensity, b.intensity) && Close(a.colour, b.colour);
        }

        private static bool SameWind(WindSettings a, WindSettings b)
        {
            return a == null || b == null ? a == b :
                a.isCaptured == b.isCaptured && a.enabled == b.enabled &&
                Close(a.strength, b.strength) && Close(a.direction, b.direction) && Close(a.heightToTip, b.heightToTip);
        }

        [ContextMenu("Stop and Restore Original Values")]
        public void StopAndRestore()
        {
            IsPlaying = false;
            previewInEditMode = false;
            EndLiveSession();
            CurrentTimeSeconds = 0f;
            _wasPreviewing = false;
            _needsPreviewRefresh = false;
        }
        public void AnimateToProfile(int profileIndex)
        {
            if (profiles == null || profileIndex < 0 || profileIndex >= profiles.Count ||
                profiles[profileIndex] == null || !profiles[profileIndex].isCaptured || profiles[profileIndex].target == null)
            {
                Debug.LogWarning("[DPT] Animate To Profile requires a valid captured profile index (starting at 0).", this);
                return;
            }
            BeginLiveSession();
            if (_liveOriginal == null)
            {
                Debug.LogWarning("[DPT] Assign a Terrain Material before animating to a profile.", this);
                return;
            }
            _profileFrom = ReadScene(_liveMaterial, _liveSun);
            _requestedProfile = profiles[profileIndex];
            _profileTo = BuildEndState(_profileFrom, _requestedProfile);
            _profileDuration = Mathf.Max(0f, _requestedProfile.transitionSeconds);
            _profileElapsed = CurrentTimeSeconds = 0f;
            RequestedProfileIndex = profileIndex;
            ActiveProfileIndex = -1;
            _profileSession = true;
            previewInEditMode = false;
            _wasPreviewing = false;
            IsPlaying = true;
#if UNITY_EDITOR
            _lastEditorTickTime = EditorApplication.timeSinceStartup;
#endif
            ApplyRequestedProfile();
        }
        public void AnimateToProfile(string profileName)
        {
            if (profiles != null)
                for (int i = 0; i < profiles.Count; i++)
                    if (profiles[i] != null && string.Equals(profiles[i].profileName, profileName, StringComparison.OrdinalIgnoreCase))
                    {
                        AnimateToProfile(i);
                        return;
                    }
            Debug.LogWarning("[DPT] No Environment Profile named '" + profileName + "' was found.", this);
        }

        private void ApplyRequestedProfile()
        {
            float t = _profileDuration <= 0f ? 1f : Mathf.Clamp01(_profileElapsed / _profileDuration);
            float eased = t <= 0f ? 0f : _requestedProfile.easing != null ? Mathf.Clamp01(_requestedProfile.easing.Evaluate(t)) : t;
            EnvironmentState state = t >= 1f ? _profileTo :
                InterpolateStateInto(_profileFrom, _profileTo, _requestedProfile, eased, interpolatedState);
            ApplyState(_liveMaterial, _liveSun, state, _allowStylizedLighting);
            if (t >= 1f)
            {
                IsPlaying = false;
                ActiveProfileIndex = RequestedProfileIndex;
            }
        }

        [ContextMenu("Run Environment Sequence From Start")]
        public void PlayFromStart()
        {
            if (!HasPlayableSequence || TotalDuration <= 0f)
            {
                Debug.LogWarning("[DPT] Capture at least two Environment Profiles with a non-zero transition duration before running a sequence.", this);
                return;
            }
            ResolveMaterial();
            EnvironmentState startingState = ReadScene(terrainMaterial, sun);
            if (!Application.isPlaying && (previewInEditMode || _liveOriginal != null))
            {
                EndLiveSession();
            }

            previewInEditMode = false;
            _wasPreviewing = false;
            BeginLiveSession();
            if (_liveOriginal == null)
            {
                return;
            }
            _profileSession = false;
            _profileFrom = _profileTo = null;
            _requestedProfile = null;
            ActiveProfileIndex = RequestedProfileIndex = -1;
            _sequenceBaseline = startingState;

            CurrentTimeSeconds = 0f;
            IsPlaying = true;
#if UNITY_EDITOR
            _lastEditorTickTime = EditorApplication.timeSinceStartup;
#endif
            ApplyAtTime(0f);
        }

        [ContextMenu("Pause Timeline")]
        public void PauseTimeline()
        {
            IsPlaying = false;
        }

        [ContextMenu("Resume Timeline")]
        public void ResumeTimeline()
        {
            if (_profileSession)
            {
                if (HasPendingProfileTransition)
                {
                    IsPlaying = true;
#if UNITY_EDITOR
                    _lastEditorTickTime = EditorApplication.timeSinceStartup;
#endif
                }
                return;
            }
            if (!HasPlayableSequence)
            {
                return;
            }

            if (_liveOriginal == null || (!loop && CurrentTimeSeconds >= TotalDuration))
            {
                PlayFromStart();
                return;
            }
            previewInEditMode = false;
            IsPlaying = true;
#if UNITY_EDITOR
            _lastEditorTickTime = EditorApplication.timeSinceStartup;
#endif
        }

        public void SetTimelineNormalized(float value)
        {
            value = Mathf.Clamp01(value);
            if (_profileSession)
            {
                _profileElapsed = CurrentTimeSeconds = value * _profileDuration;
                if (HasPendingProfileTransition) ActiveProfileIndex = -1;
                ApplyRequestedProfile();
                return;
            }
            if (Application.isPlaying)
            {
                CurrentTimeSeconds = value * TotalDuration;
                BeginLiveSession();
                ApplyAtTime(CurrentTimeSeconds);
            }
            else
            {
                previewNormalized = value;
                previewInEditMode = HasPlayableSequence;
                _needsPreviewRefresh = true;
            }
        }
        private EnvironmentState EvaluateAtTime(float seconds)
        {
            if (!HasPlayableSequence) return null;
            RefreshSequenceStates();
            EnvironmentState current = sequenceStates[0].end;
            float remaining = Mathf.Max(0f, seconds);
            for (int i = 1; i < profiles.Count; i++)
            {
                EnvironmentProfile profile = profiles[i];
                float duration = Mathf.Max(0f, profile.transitionSeconds);
                EnvironmentState target = sequenceStates[i].end;
                if (remaining >= duration)
                {
                    remaining -= duration;
                    current = target;
                    continue;
                }
                float t = duration <= 0f ? 1f : Mathf.Clamp01(remaining / duration);
                t = profile.easing != null ? Mathf.Clamp01(profile.easing.Evaluate(t)) : t;
                return InterpolateStateInto(current, target, profile, t, interpolatedState);
            }
            if (loop && loopReturnSeconds > 0f)
            {
                float t = Mathf.Clamp01(remaining / loopReturnSeconds);
                BuildEndStateInto(current, profiles[0], loopTargetState);
                return InterpolateStateInto(current, loopTargetState, profiles[0], t, interpolatedState);
            }
            return current;
        }

        private static EnvironmentState BuildEndState(EnvironmentState from, EnvironmentProfile profile)
        {
            EnvironmentState end = from.Copy();
            if (profile.target == null)
            {
                return end;
            }

            for (int i = 0; i < 4; i++)
            {
                if (profile.AffectsSlot(i))
                {
                    end.SetSlot(i, CopySlot(profile.target.GetSlot(i)));
                }
            }

            if (profile.affectStylizedLighting)
            {
                end.stylizedLighting = profile.target.stylizedLighting?.Copy() ?? new StylizedLightingSettings();
            }

            if (profile.affectDirectionalLight)
            {
                end.directionalLight = profile.target.directionalLight?.Copy() ?? new DirectionalLightSettings();
            }
            if (profile.affectWind && profile.target.wind?.isCaptured == true)
                end.wind = profile.target.wind.Copy();

            return end;
        }

        private static EnvironmentState InterpolateState(EnvironmentState from, EnvironmentState target, EnvironmentProfile profile, float t)
        {
            return InterpolateStateInto(from, target, profile, t, new EnvironmentState());
        }

        private static BiomeSlotSettings CopySlot(BiomeSlotSettings input)
        {
            if (input == null)
            {
                return new BiomeSlotSettings();
            }

            BiomeSlotSettings copy = (BiomeSlotSettings)input.MemberwiseCloneForController();
            copy.targetBiomeIDs = input.targetBiomeIDs == null ? new List<int>() : new List<int>(input.targetBiomeIDs);
            return copy;
        }

        private static BiomeSlotSettings LerpSlot(BiomeSlotSettings a, BiomeSlotSettings b, float t)
        {
            return LerpSlotInto(a, b, t, new BiomeSlotSettings());
        }

        private void ApplyAtTime(float seconds)
        {
            if (_liveOriginal == null)
            {
                BeginLiveSession();
            }

            if (_liveOriginal == null)
            {
                return;
            }

            EnvironmentState state = EvaluateAtTime(seconds);
            ApplyState(_liveMaterial, _liveSun, state, _allowStylizedLighting);
        }

        private static EnvironmentState ReadScene(Material material, Light light)
        {
            EnvironmentState state = new();
            if (material != null)
            {
                state.dynamicBiomesEnabled = !material.HasProperty(PropEnableDynamic) || material.GetFloat(PropEnableDynamic) > 0.5f;
                for (int i = 0; i < 4; i++)
                {
                    if (!material.HasProperty(PropSlots[i]))
                    {
                        continue;
                    }

                    BiomeSlotSettings settings = new();
                    settings.FromVectors(material.GetVector(PropSlots[i]),
                        GetVector(material, PropParams[i], Vector4.one),
                        GetVector(material, PropFlow[i], Vector4.zero),
                        GetVector(material, PropDusting[i], new Vector4(0f, 1f, .35f, 0f)),
                        GetVector(material, PropScatter[i], Vector4.one));
                    state.SetSlot(i, settings);
                }
                StylizedLightingSettings s = state.stylizedLighting;
                s.shadowTerminator = GetFloat(material, PropShadowTerminator, s.shadowTerminator);
                s.lightTerminator = GetFloat(material, PropLightTerminator, s.lightTerminator);
                s.shadowTint = GetColor(material, PropShadowTint, s.shadowTint);
                s.shadowStrength = GetFloat(material, PropShadowStrength, s.shadowStrength);
                s.boost = GetFloat(material, PropBoost, s.boost);
                s.normalSmoothness = GetFloat(material, PropNormalSmoothness, s.normalSmoothness);
                s.castShadowMin = GetFloat(material, PropCastShadowMin, s.castShadowMin);
                s.castShadowMax = GetFloat(material, PropCastShadowMax, s.castShadowMax);
                s.rimColor = GetColor(material, PropRimColor, s.rimColor);
                s.rimPower = GetFloat(material, PropRimPower, s.rimPower);
                s.rimStrength = GetFloat(material, PropRimStrength, s.rimStrength);
                state.wind.isCaptured = material.HasProperty(PropWindToggle);
                state.wind.enabled = material.IsKeywordEnabled(WindKeyword) || GetFloat(material, PropWindToggle, 0f) > 0.5f;
                state.wind.strength = GetFloat(material, PropWindStrength, 1f);
                state.wind.direction = GetVector(material, PropWindDirection, new Vector4(1f, 0f, 0f, 0f));
                state.wind.heightToTip = GetFloat(material, PropWindHeightToTip, 1f);
            }
            if (light != null)
            {
                state.directionalLight.worldEulerAngles = light.transform.rotation.eulerAngles;
                state.directionalLight.intensity = light.intensity;
                state.directionalLight.colour = light.color;
            }
            return state;
        }

        private static void ApplyState(Material material, Light light, EnvironmentState state, bool applyStylized)
        {
            if (state == null)
            {
                return;
            }

            if (material != null)
            {
                if (material.HasProperty(PropEnableDynamic))
                {
                    SetFloat(material, PropEnableDynamic, state.dynamicBiomesEnabled ? 1f : 0f);
                }

                for (int i = 0; i < 4; i++)
                {
                    BiomeSlotSettings s = state.GetSlot(i);
                    if (s == null || !material.HasProperty(PropSlots[i]))
                    {
                        continue;
                    }

                    SetVector(material, PropSlots[i], s.ToMaterialSlotVector());
                    SetVector(material, PropParams[i], s.ToParamsVector());
                    SetVector(material, PropFlow[i], s.ToFlowVector());
                    SetVector(material, PropDusting[i], s.ToDustingVector());
                    SetVector(material, PropScatter[i], s.ToScatterVector());
                }
                if (applyStylized && state.stylizedLighting != null)
                {
                    StylizedLightingSettings s = state.stylizedLighting;
                    SetFloat(material, PropShadowTerminator, s.shadowTerminator);
                    SetFloat(material, PropLightTerminator, s.lightTerminator);
                    SetColor(material, PropShadowTint, s.shadowTint);
                    SetFloat(material, PropShadowStrength, s.shadowStrength);
                    SetFloat(material, PropBoost, s.boost);
                    SetFloat(material, PropNormalSmoothness, s.normalSmoothness);
                    SetFloat(material, PropCastShadowMin, s.castShadowMin);
                    SetFloat(material, PropCastShadowMax, s.castShadowMax);
                    SetColor(material, PropRimColor, s.rimColor);
                    SetFloat(material, PropRimPower, s.rimPower);
                    SetFloat(material, PropRimStrength, s.rimStrength);
                }
                if (state.wind?.isCaptured == true && material.HasProperty(PropWindToggle))
                {
                    SetFloat(material, PropWindToggle, state.wind.enabled ? 1f : 0f);
                    if (material.IsKeywordEnabled(WindKeyword) != state.wind.enabled)
                    {
                        if (state.wind.enabled) material.EnableKeyword(WindKeyword);
                        else material.DisableKeyword(WindKeyword);
                    }
                    SetFloat(material, PropWindStrength, state.wind.strength);
                    SetVector(material, PropWindDirection, state.wind.direction);
                    SetFloat(material, PropWindHeightToTip, state.wind.heightToTip);
                }
            }
            if (light != null && state.directionalLight != null)
            {
                Quaternion rotation = Quaternion.Euler(state.directionalLight.worldEulerAngles);
                if (light.transform.rotation != rotation) light.transform.rotation = rotation;
                if (light.intensity != state.directionalLight.intensity) light.intensity = state.directionalLight.intensity;
                if (!light.color.Equals(state.directionalLight.colour)) light.color = state.directionalLight.colour;
            }
        }

        private static float GetFloat(Material m, int id, float fallback)
        {
            return m.HasProperty(id) ? m.GetFloat(id) : fallback;
        }

        private static Color GetColor(Material m, int id, Color fallback)
        {
            return m.HasProperty(id) ? m.GetColor(id) : fallback;
        }

        private static Vector4 GetVector(Material m, int id, Vector4 fallback)
        {
            return m.HasProperty(id) ? m.GetVector(id) : fallback;
        }

        private static void SetFloat(Material m, int id, float value)
        {
            if (m.HasProperty(id) && m.GetFloat(id) != value)
            {
                m.SetFloat(id, value);
            }
        }
        private static void SetColor(Material m, int id, Color value)
        {
            if (m.HasProperty(id) && !m.GetColor(id).Equals(value))
            {
                m.SetColor(id, value);
            }
        }
        private static void SetVector(Material m, int id, Vector4 value)
        {
            if (m.HasProperty(id) && !m.GetVector(id).Equals(value))
            {
                m.SetVector(id, value);
            }
        }
        private readonly EnvironmentState interpolatedState = new(), loopTargetState = new(), sequenceBaselineSnapshot = new();
        private readonly List<SequenceState> sequenceStates = new();
        private bool sequenceBaselineReady;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly EnvironmentState DefaultInterpolationState = new();
        private sealed class SequenceState
        {
            internal EnvironmentProfile profile;
            internal int mask;
            internal readonly EnvironmentState target = new(), end = new();
        }

        private static void CopyStateInto(EnvironmentState source, EnvironmentState destination)
        {
            source ??= DefaultInterpolationState;
            destination.dynamicBiomesEnabled = source.dynamicBiomesEnabled;
            for (int i = 0; i < 4; i++)
                (source.GetSlot(i) ?? DefaultInterpolationState.slot1).CopyValuesTo(destination.GetSlot(i));
            (source.stylizedLighting ?? DefaultInterpolationState.stylizedLighting).CopyValuesTo(destination.stylizedLighting);
            (source.directionalLight ?? DefaultInterpolationState.directionalLight).CopyValuesTo(destination.directionalLight);
            (source.wind ?? DefaultInterpolationState.wind).CopyValuesTo(destination.wind);
        }
        private static bool SameInterpolationState(EnvironmentState a, EnvironmentState b)
        {
            if (a == null || b == null) return a == b;
            if (a.dynamicBiomesEnabled != b.dynamicBiomesEnabled) return false;
            for (int i = 0; i < 4; i++)
                if (!(a.GetSlot(i) ?? DefaultInterpolationState.slot1).SameValues(b.GetSlot(i) ?? DefaultInterpolationState.slot1)) return false;
            return (a.stylizedLighting ?? DefaultInterpolationState.stylizedLighting).SameValues(b.stylizedLighting ?? DefaultInterpolationState.stylizedLighting) &&
                (a.directionalLight ?? DefaultInterpolationState.directionalLight).SameValues(b.directionalLight ?? DefaultInterpolationState.directionalLight) &&
                (a.wind ?? DefaultInterpolationState.wind).SameValues(b.wind ?? DefaultInterpolationState.wind);
        }
        private void RefreshSequenceStates()
        {
            EnvironmentState baseline = _sequenceBaseline ?? _liveOriginal ?? profiles[0].target;
            bool dirty = !sequenceBaselineReady || !SameInterpolationState(baseline, sequenceBaselineSnapshot);
            if (dirty) { CopyStateInto(baseline, sequenceBaselineSnapshot); sequenceBaselineReady = true; }
            while (sequenceStates.Count < profiles.Count) sequenceStates.Add(new SequenceState());
            if (sequenceStates.Count > profiles.Count) sequenceStates.RemoveRange(profiles.Count, sequenceStates.Count - profiles.Count);
            for (int i = 0; i < profiles.Count; i++)
            {
                EnvironmentProfile profile = profiles[i];
                SequenceState cached = sequenceStates[i];
                int mask = (profile.affectSlot1 ? 1 : 0) | (profile.affectSlot2 ? 2 : 0) | (profile.affectSlot3 ? 4 : 0) |
                    (profile.affectSlot4 ? 8 : 0) | (profile.affectStylizedLighting ? 16 : 0) |
                    (profile.affectDirectionalLight ? 32 : 0) | (profile.affectWind ? 64 : 0);
                if (cached.profile != profile || cached.mask != mask || !SameInterpolationState(profile.target, cached.target))
                {
                    cached.profile = profile; cached.mask = mask; CopyStateInto(profile.target, cached.target); dirty = true;
                }
                if (dirty) BuildEndStateInto(i == 0 ? baseline : sequenceStates[i - 1].end, profile, cached.end);
            }
        }
        private static void BuildEndStateInto(EnvironmentState from, EnvironmentProfile profile, EnvironmentState result)
        {
            CopyStateInto(from, result);
            EnvironmentState target = profile.target;
            if (target == null) return;
            for (int i = 0; i < 4; i++)
                if (profile.AffectsSlot(i)) (target.GetSlot(i) ?? DefaultInterpolationState.slot1).CopyValuesTo(result.GetSlot(i));
            if (profile.affectStylizedLighting) (target.stylizedLighting ?? DefaultInterpolationState.stylizedLighting).CopyValuesTo(result.stylizedLighting);
            if (profile.affectDirectionalLight) (target.directionalLight ?? DefaultInterpolationState.directionalLight).CopyValuesTo(result.directionalLight);
            if (profile.affectWind && target.wind?.isCaptured == true) target.wind.CopyValuesTo(result.wind);
        }
        private static EnvironmentState InterpolateStateInto(EnvironmentState from, EnvironmentState target, EnvironmentProfile profile, float t, EnvironmentState result)
        {
            CopyStateInto(from, result);
            for (int i = 0; i < 4; i++)
                if (profile.AffectsSlot(i)) LerpSlotInto(from.GetSlot(i), target.GetSlot(i), t, result.GetSlot(i));
            if (profile.affectStylizedLighting)
            {
                StylizedLightingSettings a = from.stylizedLighting, b = target.stylizedLighting, value = result.stylizedLighting;
                value.shadowTerminator = Mathf.Lerp(a.shadowTerminator, b.shadowTerminator, t);
                value.lightTerminator = Mathf.Lerp(a.lightTerminator, b.lightTerminator, t);
                value.shadowTint = Color.LerpUnclamped(a.shadowTint, b.shadowTint, t);
                value.shadowStrength = Mathf.Lerp(a.shadowStrength, b.shadowStrength, t);
                value.boost = Mathf.Lerp(a.boost, b.boost, t);
                value.normalSmoothness = Mathf.Lerp(a.normalSmoothness, b.normalSmoothness, t);
                value.castShadowMin = Mathf.Lerp(a.castShadowMin, b.castShadowMin, t);
                value.castShadowMax = Mathf.Lerp(a.castShadowMax, b.castShadowMax, t);
                value.rimColor = Color.LerpUnclamped(a.rimColor, b.rimColor, t);
                value.rimPower = Mathf.Lerp(a.rimPower, b.rimPower, t);
                value.rimStrength = Mathf.Lerp(a.rimStrength, b.rimStrength, t);
            }
            if (profile.affectDirectionalLight)
            {
                DirectionalLightSettings a = from.directionalLight, b = target.directionalLight, value = result.directionalLight;
                value.worldEulerAngles = Quaternion.Slerp(Quaternion.Euler(a.worldEulerAngles), Quaternion.Euler(b.worldEulerAngles), t).eulerAngles;
                value.intensity = Mathf.Lerp(a.intensity, b.intensity, t);
                value.colour = Color.LerpUnclamped(a.colour, b.colour, t);
            }
            if (profile.affectWind)
            {
                WindSettings a = from.wind, b = target.wind, value = result.wind;
                if (!b.isCaptured || t <= 0f) a.CopyValuesTo(value);
                else if (t >= 1f) b.CopyValuesTo(value);
                else
                {
                    Vector3 direction = Vector3.Slerp((Vector3)a.direction, (Vector3)b.direction, t);
                    value.isCaptured = true; value.enabled = a.enabled || b.enabled;
                    value.strength = Mathf.Lerp(a.enabled ? a.strength : 0f, b.enabled ? b.strength : 0f, t);
                    value.direction = new Vector4(direction.x, direction.y, direction.z, Mathf.Lerp(a.direction.w, b.direction.w, t));
                    value.heightToTip = Mathf.Lerp(a.heightToTip, b.heightToTip, t);
                }
            }
            return result;
        }
        private static BiomeSlotSettings LerpSlotInto(BiomeSlotSettings a, BiomeSlotSettings b, float t, BiomeSlotSettings result)
        {
            a ??= DefaultInterpolationState.slot1; b ??= DefaultInterpolationState.slot1;
            bool switchDustingAtStart = !a.active || !a.enableDusting || a.dustingStrength <= 0f;
            (t <= 0f ? a : t >= 1f || !a.active ? b : a).CopyValuesTo(result);
            if (t >= 1f) return result;
            result.targetBiomeIDs.Clear();
            if (b.targetBiomeIDs != null) result.targetBiomeIDs.AddRange(b.targetBiomeIDs);
            if (t <= 0f)
            {
                if (switchDustingAtStart) result.dustingBiomeID = b.dustingBiomeID;
                return result;
            }
            result.active = a.active || b.active;
            result.weightMultiplier = Mathf.Lerp(a.active ? a.weightMultiplier : 1f, b.active ? b.weightMultiplier : 1f, t);
            result.smoothness = Mathf.Lerp(a.smoothness, b.smoothness, t);
            result.normalStrength = Mathf.Lerp(a.normalStrength, b.normalStrength, t);
            result.parallaxDepth = Mathf.Lerp(a.parallaxDepth, b.parallaxDepth, t);
            result.emissive = Mathf.Lerp(a.emissive, b.emissive, t);
            result.scatterDensity = Mathf.Lerp(a.scatterDensity, b.scatterDensity, t);
            result.scatterColourMultiplier = Color.LerpUnclamped(a.scatterColourMultiplier, b.scatterColourMultiplier, t);
            result.flowSpeed = Mathf.Lerp(a.flowSpeed, b.flowSpeed, t);
            result.flowCompassHeading = Mathf.LerpAngle(a.flowCompassHeading, b.flowCompassHeading, t);
            result.enableFlow = a.enableFlow || b.enableFlow; result.enableDusting = a.enableDusting || b.enableDusting;
            result.dustingStrength = Mathf.Lerp(a.enableDusting ? a.dustingStrength : 0f, b.enableDusting ? b.dustingStrength : 0f, t);
            result.dustingSlopeThreshold = Mathf.Lerp(a.dustingSlopeThreshold, b.dustingSlopeThreshold, t);
            result.dustingBiomeID = switchDustingAtStart ? b.dustingBiomeID : a.dustingBiomeID;
            return result;
        }

    }
}

#if UNITY_EDITOR
namespace DPT.Vertex3DTerrain.Demo.Editor
{
    [CustomEditor(typeof(DPT_DynamicBiomeDemoController))]
    [CanEditMultipleObjects]
    public sealed class DPT_DynamicBiomeDemoControllerEditor : UnityEditor.Editor
    {
        private SerializedProperty _profiles;
        private SerializedProperty _preview;

        private void OnEnable()
        {
            _profiles = serializedObject.FindProperty("profiles");
            _preview = serializedObject.FindProperty("previewInEditMode");
            EditorApplication.update += RepaintDuringPlayback;
        }

        private void OnDisable()
        {
            EditorApplication.update -= RepaintDuringPlayback;
        }

        private void RepaintDuringPlayback()
        {
            if (target is DPT_DynamicBiomeDemoController controller && controller.IsPlaying)
            {
                Repaint();
            }
        }

        public override void OnInspectorGUI()
        {
            if (GUILayout.Button(new GUIContent("Open Documentation", "Open the DPT Demo & Runtime Guide"), GUILayout.Height(26)))
            {
                Application.OpenURL("https://dptgames.github.io/vertex-terrain/demo-components.html");
            }

            EditorGUILayout.Space(6);

            if (targets.Length != 1)
            {
                EditorGUILayout.HelpBox(
                    "Select a single GameObject with the Dynamic Biome Demo Controller to capture or edit its Environment Profiles. " +
                    "Profile capture is intentionally limited to one controller at a time.",
                    MessageType.Info);
                return;
            }

            DPT_DynamicBiomeDemoController controller = (DPT_DynamicBiomeDemoController)target;
            serializedObject.Update();
            SerializedProperty materialProperty = serializedObject.FindProperty("terrainMaterial");
            if (materialProperty.objectReferenceValue == null)
            {
                Material defaultMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                    DPT_DynamicBiomeDemoController.DefaultTerrainMaterialPath);
                if (defaultMaterial != null)
                {
                    materialProperty.objectReferenceValue = defaultMaterial;
                    _ = serializedObject.ApplyModifiedProperties();
                    serializedObject.Update();
                }
            }

            _ = EditorGUILayout.PropertyField(materialProperty);
            _ = EditorGUILayout.PropertyField(serializedObject.FindProperty("sun"));

            EditorGUILayout.Space(9);
            EditorGUILayout.LabelField("Test Environment Sequence", EditorStyles.boldLabel);
            bool compactPlayback = EditorGUIUtility.currentViewWidth < 520f;
            _ = EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(!controller.HasPlayableSequence || controller.TotalDuration <= 0f))
            {
                if (GUILayout.Button("Run Sequence From Start", GUILayout.Height(28)))
                {
                    _ = serializedObject.ApplyModifiedProperties();
                    controller.PlayFromStart();
                    serializedObject.Update();
                }
            }
            if (compactPlayback)
            {
                EditorGUILayout.EndHorizontal();
                _ = EditorGUILayout.BeginHorizontal();
            }
            using (new EditorGUI.DisabledScope(!controller.IsPlaying))
            {
                if (GUILayout.Button("Pause", GUILayout.Height(28)))
                {
                    controller.PauseTimeline();
                }
            }

            using (new EditorGUI.DisabledScope(!controller.HasActiveSession || controller.IsPlaying ||
                (controller.IsProfileSession && !controller.HasPendingProfileTransition)))
            {
                if (GUILayout.Button("Resume", GUILayout.Height(28)))
                {
                    controller.ResumeTimeline();
                }
            }

            using (new EditorGUI.DisabledScope(!controller.HasActiveSession))
            {
                if (GUILayout.Button("Stop & Restore", GUILayout.Height(28)))
                {
                    _ = serializedObject.ApplyModifiedProperties();
                    controller.StopAndRestore();
                    serializedObject.Update();
                }
            }
            EditorGUILayout.EndHorizontal();

            if (controller.HasActiveSession)
            {
                Rect progressRect = GUILayoutUtility.GetRect(1f, 18f, GUILayout.ExpandWidth(true));
                float duration = controller.CurrentPlaybackDuration;
                float progress = duration > 0f ? Mathf.Clamp01(controller.CurrentTimeSeconds / duration) : 1f;
                string status = controller.IsPlaying ? "Running" : "Paused / Finished";
                if (controller.IsProfileSession)
                {
                    int index = controller.RequestedProfileIndex;
                    string profileName = index >= 0 && index < controller.profiles.Count ? controller.profiles[index]?.profileName : "Profile";
                    status = (controller.IsPlaying ? "Animating to: " : controller.HasPendingProfileTransition ? "Paused: " : "Holding: ") + profileName;
                }
                EditorGUI.ProgressBar(progressRect, progress,
                    status + "  " + controller.CurrentTimeSeconds.ToString("0.0") + " / " + duration.ToString("0.0") + " s");
            }
            else if (!controller.HasPlayableSequence)
            {
                EditorGUILayout.HelpBox("Capture at least two profiles to enable Run Sequence.", MessageType.None);
            }

            if (!Application.isPlaying && controller.IsPlaying)
            {
                EditorGUILayout.HelpBox("Edit Mode playback temporarily changes the shared material and Sun. Use Stop & Restore before capturing settings or saving materials.", MessageType.Warning);
            }

            EditorGUILayout.Space(9);
            EditorGUILayout.LabelField("Environment Profiles", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Edit the terrain material, then Capture to save its settings into a profile. " +
                "Apply loads a saved profile back onto the material so you can inspect or edit it. " +
                "Capture again to save later edits; existing snapshots never update automatically. " +
                "Animate To Profile changes its checked channels, then holds that appearance until you request another profile. " +
                "Run Sequence uses the first profile's checked channels as its starting appearance.", MessageType.Info);

            bool busy = Application.isPlaying || controller.previewInEditMode || controller.IsPreviewActive;
            if (controller.previewInEditMode || controller.IsPreviewActive)
            {
                if (GUILayout.Button("Stop Preview & Restore Material"))
                {
                    _ = serializedObject.ApplyModifiedProperties();
                    Undo.RecordObject(controller, "Stop Environment Preview");
                    controller.StopAndRestore();
                    SaveController(controller);
                    serializedObject.Update();
                    busy = Application.isPlaying;
                }
            }

            using (new EditorGUI.DisabledScope(busy || controller.terrainMaterial == null))
            {
                if (GUILayout.Button("+ Capture Current Settings as NEW Profile", GUILayout.Height(27)))
                {
                    _ = serializedObject.ApplyModifiedProperties();
                    Undo.RecordObject(controller, "Capture New Environment Profile");
                    controller.CaptureNewProfileFromMaterial();
                    SaveController(controller);
                    serializedObject.Update();
                    if (_profiles.arraySize > 0)
                        _profiles.GetArrayElementAtIndex(_profiles.arraySize - 1).isExpanded = true;
                }
            }

            if (_profiles.arraySize == 0)
            {
                EditorGUILayout.HelpBox("Capture your first appearance, then adjust the material and capture the next appearance.", MessageType.None);
            }

            int removeIndex = -1;
            int moveIndex = -1, moveDirection = 0;
            for (int i = 0; i < _profiles.arraySize; i++)
            {
                SerializedProperty item = _profiles.GetArrayElementAtIndex(i);
                SerializedProperty name = item.FindPropertyRelative("profileName");
                SerializedProperty captured = item.FindPropertyRelative("isCaptured");
                string label = i == 0 ? "START  " : i + 1 + ".  ";
                label += string.IsNullOrWhiteSpace(name.stringValue) ? "Untitled" : name.stringValue;

                _ = EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                item.isExpanded = EditorGUILayout.Foldout(item.isExpanded, label, true, EditorStyles.foldoutHeader);
                if (!item.isExpanded)
                {
                    EditorGUILayout.EndVertical();
                    continue;
                }
                _ = EditorGUILayout.PropertyField(name, new GUIContent("Name"));
                _ = EditorGUILayout.PropertyField(item.FindPropertyRelative("transitionSeconds"), new GUIContent("Transition Seconds"));
                _ = EditorGUILayout.PropertyField(item.FindPropertyRelative("easing"));
                EditorGUILayout.LabelField("Channels to Animate", EditorStyles.miniBoldLabel);
                EditorGUILayout.LabelField("Affected Modifier Slots", EditorStyles.miniLabel);
                DrawSlotToggleRow(item, 1, 2);
                DrawSlotToggleRow(item, 3, 4);
                _ = EditorGUILayout.PropertyField(item.FindPropertyRelative("affectStylizedLighting"),
                    new GUIContent("Stylized Lighting", "Animate numeric and colour settings only when stylized lighting is already enabled on the material."));
                _ = EditorGUILayout.PropertyField(item.FindPropertyRelative("affectDirectionalLight"), new GUIContent("Directional Light"));
                _ = EditorGUILayout.PropertyField(item.FindPropertyRelative("affectWind"), new GUIContent("Wind"));

                if (!captured.boolValue)
                {
                    EditorGUILayout.HelpBox("Not captured yet. Configure the material and click Capture Current Settings.", MessageType.Warning);
                }

                using (new EditorGUI.DisabledScope(controller.terrainMaterial == null || !captured.boolValue))
                {
                    if (GUILayout.Button(new GUIContent("Animate To Profile", "Blend from the current appearance using this profile's duration, easing and checked channels, then hold it."), GUILayout.Height(28)))
                    {
                        _ = serializedObject.ApplyModifiedProperties();
                        controller.AnimateToProfile(i);
                        serializedObject.Update();
                    }
                }

                using (new EditorGUI.DisabledScope(busy || controller.terrainMaterial == null || (i > 0 && !controller.profiles[0].isCaptured)))
                {
                    string captureLabel = captured.boolValue ? "Capture Profile From Material" : "Capture Current Settings into Profile";
                    if (GUILayout.Button(captureLabel, GUILayout.Height(25)))
                    {
                        _ = serializedObject.ApplyModifiedProperties();
                        bool proceed = !captured.boolValue || EditorUtility.DisplayDialog(
                            "Replace saved profile?",
                            "Capture the current material and Sun into '" + name.stringValue + "'? This only replaces this profile.",
                            "Replace", "Cancel");
                        if (proceed)
                        {
                            Undo.RecordObject(controller, "Capture Environment Profile");
                            if (controller.CaptureCurrentMaterialIntoProfile(i))
                            {
                                SaveController(controller);
                            }
                        }
                        serializedObject.Update();
                    }
                }

                using (new EditorGUI.DisabledScope(busy || controller.terrainMaterial == null || !captured.boolValue))
                {
                    if (GUILayout.Button("Apply Profile To Material", GUILayout.Height(25)))
                    {
                        _ = serializedObject.ApplyModifiedProperties();
                        _ = controller.ApplyProfileToMaterial(i);
                        serializedObject.Update();
                    }
                }

                _ = EditorGUILayout.BeginHorizontal();
                using (new EditorGUI.DisabledScope(i == 0))
                {
                    if (GUILayout.Button("Move Up", EditorStyles.miniButton)) { moveIndex = i; moveDirection = -1; }
                }

                using (new EditorGUI.DisabledScope(i == _profiles.arraySize - 1))
                {
                    if (GUILayout.Button("Move Down", EditorStyles.miniButton)) { moveIndex = i; moveDirection = 1; }
                }

                if (GUILayout.Button("Remove Profile", EditorStyles.miniButton))
                {
                    removeIndex = i;
                }

                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
                EditorGUILayout.Space(3);
            }

            if (moveIndex >= 0)
            {
                _ = _profiles.MoveArrayElement(moveIndex, moveIndex + moveDirection);
            }
            if (removeIndex >= 0 && EditorUtility.DisplayDialog("Remove environment profile?",
                "Delete the selected captured profile?", "Remove", "Cancel"))
            {
                _profiles.DeleteArrayElementAtIndex(removeIndex);
            }

            EditorGUILayout.Space(7);
            EditorGUILayout.LabelField("Playback", EditorStyles.boldLabel);
            _ = EditorGUILayout.PropertyField(serializedObject.FindProperty("playOnStart"));
            _ = EditorGUILayout.PropertyField(serializedObject.FindProperty("loop"));
            if (controller.loop)
            {
                _ = EditorGUILayout.PropertyField(serializedObject.FindProperty("loopReturnSeconds"));
            }

            _ = EditorGUILayout.PropertyField(serializedObject.FindProperty("playbackSpeed"));

            EditorGUILayout.Space(7);
            EditorGUILayout.LabelField("Edit Mode Preview", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(Application.isPlaying || controller.IsProfileSession || !controller.HasPlayableSequence))
            {
                _ = EditorGUILayout.PropertyField(_preview);
                _ = EditorGUILayout.PropertyField(serializedObject.FindProperty("previewNormalized"));
            }
            if (controller.IsPreviewActive || controller.previewInEditMode)
            {
                EditorGUILayout.HelpBox("Preview temporarily changes the shared material and Sun. Stop and Restore before making new material settings or saving assets.", MessageType.Warning);
            }
            else if (!controller.HasPlayableSequence)
            {
                EditorGUILayout.HelpBox("Capture at least two profiles to preview or play a transition.", MessageType.None);
            }
            else
            {
                EditorGUILayout.LabelField("Timeline duration: " + controller.TotalDuration.ToString("0.##") + " seconds", EditorStyles.miniLabel);
            }

            if (serializedObject.ApplyModifiedProperties())
            {
                SaveController(controller);
            }
        }
        private static void DrawSlotToggleRow(SerializedProperty profile, int firstSlot, int secondSlot)
        {
            SerializedProperty first = profile.FindPropertyRelative("affectSlot" + firstSlot);
            SerializedProperty second = profile.FindPropertyRelative("affectSlot" + secondSlot);
            if (first == null || second == null)
            {
                return;
            }

            Rect row = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight);
            const float spacing = 12f;
            float width = Mathf.Max(0f, (row.width - spacing) * 0.5f);
            Rect left = new(row.x, row.y, width, row.height);
            Rect right = new(row.x + width + spacing, row.y, width, row.height);

            first.boolValue = EditorGUI.ToggleLeft(left, "Slot " + firstSlot, first.boolValue);
            second.boolValue = EditorGUI.ToggleLeft(right, "Slot " + secondSlot, second.boolValue);
        }

        private static void SaveController(DPT_DynamicBiomeDemoController controller)
        {
            EditorUtility.SetDirty(controller);
            if (PrefabUtility.IsPartOfPrefabInstance(controller))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(controller);
            }
        }
    }
}
#endif
