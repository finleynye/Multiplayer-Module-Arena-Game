using System;
using System.Collections.Generic;
using UnityEngine;

namespace DPT.Vertex3DTerrain
{
    [CreateAssetMenu(fileName = "Scatter", menuName = "DPT/Scatter Profile")]
    public class DPT_ScatterProfile : ScriptableObject
    {
        public enum BuiltInGrassShading
        {
            Smooth = 0,
            Sharp = 1
        }

        public enum BuiltInPebbleStyle
        {
            Smooth = 0,
            Faceted = 1
        }
        public enum BuiltInPreset
        {
            Grass = 0,
            Pebbles = 1,
            Flowers = 2,
            Mushrooms = 3,
            [InspectorName("Short Grass")] ShortGrass = 4,
            [InspectorName("Tall Grass")] TallGrass = 5,
            Ferns = 6,
            Reeds = 7,
            Clover = 8,
            Shrubs = 9,
            Crystals = 10,
            [InspectorName("Fallen Branches")] FallenBranches = 11,
            Lavender = 12,
            Rocks = 13
        }

        public enum ScatterMeshSource
        {
            [InspectorName("Built-in Preset")]
            BuiltInPreset = 0,
            [InspectorName("Custom Mesh")]
            CustomMesh = 1
        }

        public enum ScatterColorMode
        {
            None = 0,
            HeightGradient = 1,
            SolidColor = 2
        }

        public enum ScatterOutput { Meshes = 0, Particles = 1, [InspectorName("Meshes + Particles")] Both = 2, [InspectorName("Audio Only")] Audio = 3 }
        public enum ParticleTrigger { Continuous = 0, [InspectorName("Player Movement")] PlayerMovement = 1 }
        public enum ShadowMeshMode { [InspectorName("Match Scatter")] MatchScatter = 0, [InspectorName("Distant Mesh")] DistantMesh = 1 }

        [Serializable]
        public sealed class AudioSettings
        {
            public DPT_SurfaceAudioSettings sound = new();
            public ParticleTrigger trigger;
            [Range(0, 1)] public float emitterFraction = .2f;
            [Range(1, 32)] public int maximumSources = 8;
            [Min(.01f)] public float minimumMovementSpeed = .1f;
            [Min(.05f)] public float cooldown = .4f;
            public Vector3 offset;
        }

        [Serializable]
        public sealed class ParticleSettings
        {
            public DPT_ParticlePreset preset = DPT_ParticlePreset.Pollen;
            public ParticleSystem prefab;
            public DPT_ParticleNoiseQuality noiseQuality;
            public DPT_ParticleColorMode colorMode;
            public Color color = Color.white;
            public Color color2 = Color.white;
            public ParticleTrigger trigger;
            [Min(0.01f)] public float minimumMovementSpeed = 0.1f;
            [Range(0f, 1f)] public float emitterFraction = 0.35f;
            [Min(0f)] public float ratePerEmitter = 6f;
            public Vector3 offset = Vector3.zero;
            public Vector3 rotation = Vector3.zero;
            [Min(0f)] public float maximumDistance = 40f;
            [Range(1, 1024)] public int maximumEmitters = 128;
            [Min(1)] public int maximumParticles = 1000;
            public bool previewInEditor;
        }

        [Serializable]
        public sealed class Variant
        {
            [Tooltip("Choose between a DPT-generated built-in preset and an authored custom mesh.")]
            public ScatterMeshSource meshSource = ScatterMeshSource.BuiltInPreset;
            [Tooltip("Custom scatter mesh. Used only when Mesh Source is Custom Mesh.")]
            public Mesh mesh;
            [Tooltip("Optional material override. Leave empty to use the source terrain material (normally DPT_VCTerrain_Mat).")]
            public Material material;
            [HideInInspector]
            public BuiltInGrassShading builtInGrassShading = BuiltInGrassShading.Smooth;
            [HideInInspector]
            public BuiltInPebbleStyle builtInPebbleStyle = BuiltInPebbleStyle.Smooth;
            [Tooltip("Maximum angle in degrees between faces whose normals are blended. 0 keeps faces flat; 180 smooths all adjoining faces. Custom meshes keep their authored normals.")]
            [Range(0, 180)] public float normalSmoothingAngle = -1;
            public float NormalSmoothingAngle => normalSmoothingAngle >= 0 ? Mathf.Clamp(normalSmoothingAngle, 0, 180)
                : builtInPreset == BuiltInPreset.Crystals || builtInPreset == BuiltInPreset.Rocks ? 0
                : (builtInPreset == BuiltInPreset.Pebbles ? builtInPebbleStyle == BuiltInPebbleStyle.Smooth
                    : builtInGrassShading == BuiltInGrassShading.Smooth) ? 180 : 0;
            [Tooltip("Which built-in mesh to generate when no custom mesh is assigned.")]
            public BuiltInPreset builtInPreset = BuiltInPreset.Grass;
            [Tooltip("Changes the generated shape without changing scatter placement. Use different seeds to mix natural-looking variations of the same preset.")]
            [Min(0)] public int shapeSeed;
            [Tooltip("How vertex colors are applied to the mesh. Built-in presets use Height Gradient by default. Custom mesh colour handling can be extended separately.")]
            public ScatterColorMode colorMode = ScatterColorMode.None;
            [Tooltip("Solid vertex color applied when Color Mode is Solid Color.")]
            [ColorUsage(false, true)] public Color vertexColor = Color.white;
            [Tooltip("Vertex colour ramp evaluated locally from the bottom (0) to the top (1) of each generated built-in element, e.g. each grass blade, flower, mushroom or pebble.")]
            [GradientUsage(true)] public Gradient heightGradient = CreateDefaultGrassGradient();
            [Tooltip("Use the colour ramp as emissive colour. Ramp alpha controls glow coverage; HDR colours control brightness. Uses DPT packed vertex alpha, like emissive biomes.")]
            public bool emissive;
            [Tooltip("Surface smoothness baked into UV3.G for DPT-generated scatter meshes. The serialized roughness field name is retained for compatibility. Custom meshes keep their authored UV3 data.")]
            [InspectorName("Smoothness"), Range(0f, 1f)] public float roughness = 0.2f;
            [Tooltip("Metallic value baked into UV3.R for generated meshes. Custom meshes keep their authored UV3 data.")]
            [Range(0f, 1f)] public float metallic;
            [Min(0)] public int submesh;
            [Min(0)] public float probability = 1;
            [Tooltip("Optional cheaper mesh. Built-in presets with their own LOD automatically use it when this is empty. Custom meshes reuse the near mesh when this is empty.")]
            public Mesh farMesh;
        }

        [Serializable]
        public sealed class BiomeTarget
        {
            [Range(0, 255)] public int biomeID;
            [Tooltip("Density multiplier for this biome. 1 uses the scatter object's configured density, 0 disables it on this biome, values above 1 make it denser.")]
            [Range(0f, 2f)] public float densityMultiplier = 1f;
        }

        [Serializable]
        public sealed class ScatterDefinition
        {
            public string name = "Grass";
            [Tooltip("Choose the visible output. Scatter Audio is configured separately and can accompany any output.")]
            public ScatterOutput output;
            public bool HasMeshes => output == ScatterOutput.Meshes || output == ScatterOutput.Both;
            public bool HasParticles => output == ScatterOutput.Particles || output == ScatterOutput.Both;
            public AudioSettings audio = new();
            public ParticleSettings particles = new();
            public List<ParticleSettings> additionalParticleEffects = new();
            [Tooltip("Maximum living particles shared by all particle effects in this scatter group. Each effect also has its own Particle Limit. Setting a lower shared limit automatically divides capacity between effects.")]
            [Min(1)] public int sharedParticleLimit = 1000;
            public int ParticleEffectCount => 1 + (additionalParticleEffects?.Count ?? 0);
            public ParticleSettings GetParticleEffect(int index) => index == 0 ? particles :
                additionalParticleEffects != null && index > 0 && index <= additionalParticleEffects.Count
                    ? additionalParticleEffects[index - 1] : null;
            [Tooltip("Ignore dynamic biome animation for this group. Placement uses painted biome coverage, and animated density/colour/surface overrides are ignored. Static groups have priority at the shared instance limit. Painting and sculpting still update placement.")]
            public bool staticScatter;
            [SerializeField, HideInInspector]
            private int legacyBiomeID;

            [Tooltip("Biomes this scatter object can spawn on. Configure the mesh and placement rules once, then target as many biomes as needed.")]
            public List<BiomeTarget> targetBiomes = new();

            [Tooltip("Expected clumps per square metre when the selected biome target has Density Multiplier 1.")]
            [Range(0, 100)] public float density = 4;
            [Tooltip("Minimum world-space distance between clump centres in this scatter list, including across source tile boundaries. 0 keeps unrestricted placement. Increase this to reduce overlap; spacing can lower the final density.")]
            [Min(0)] public float minimumSpacing;
            [Tooltip("Size of scattered patches in world metres. 0 keeps even coverage.")]
            [Min(0)] public float patchSize;
            [Range(0, 1)] public float patchCoverage = 0.38f;

            [Tooltip("Minimum combined coverage of all targeted biomes required before this scatter can spawn.")]
            [Range(0, 1)] public float minimumBiomeWeight = 0.05f;

            [Tooltip("Maximum combined coverage of all targeted biomes allowed before this scatter can spawn. Lower this below 1 to exclude solid biome interiors, for example to place reeds only along water edges.")]
            [Range(0, 1)] public float maximumBiomeWeight = 1f;

            [Range(0, 90)] public float maximumSlope = 55;
            public Vector2 scale = new(0.7f, 1.3f);
            [Range(0, 1)] public float alignToNormal = 1;
            public float surfaceOffset;

            [Tooltip("Enables the DPT Scatter Wind path for compatible materials. The assigned shader must declare the _DPT_SCATTER_WIND Boolean Keyword. VCCORE and shaders with their own wind system do not need this option.")]
            public bool enableWind = false;

            [Tooltip("Bend this scatter away from nearby players with Scatter Interaction enabled in Player Surface Effects. Independent of wind and live biome animation. Requires a shader with DPT scatter interaction support.")]
            public bool enablePlayerInteraction;
            [Tooltip("Maximum tip displacement in world metres. Roots stay anchored, and overlapping interactors share this limit.")]
            [Min(0)] public float interactionBendDistance = 0.5f;

            [Tooltip("Maximum shadow caster distance in world metres. 0 uses the profile's Maximum Distance.")]
            [Min(0)] public float shadowDistance;
            [Tooltip("Fraction of visible scatter retained as shadow casters. Reducing this leaves the visible meshes intact.")]
            [Range(0, 1)] public float shadowDensity = 1;
            [Tooltip("Match the visible scatter LOD, or use its cheaper distant mesh for all shadows when one is available.")]
            public ShadowMeshMode shadowMesh;

            public List<Variant> variants = new();

            internal int LegacyBiomeID => legacyBiomeID;
        }

        public int seed = 12345;
        [Range(1, 128)] public int maximumAudioSources = 32;
        [Min(1)] public float cellSize = 8;
        [Min(1)] public float maximumDistance = 70;
        [Min(0)] public float lodDistance = 30;
        [Tooltip("Width of the smooth stochastic near-to-far transition centred on LOD Distance. Set to 0 for an immediate swap.")]
        [Min(0)] public float lodTransitionDistance = 20;
        [Range(0, 1)] public float farDensity = 0.35f;
        [Tooltip("Smoothly shrink and regrow supported scatter meshes as live biome strength or scatter density changes. Static scatter ignores live changes.")]
        public bool fadeLiveScatter;
        [Tooltip("Fraction of the live density range over which each instance shrinks or regrows. Larger values produce longer transitions in both directions.")]
        [Range(0.01f, 1f)] public float liveScatterFadeRange = 0.15f;
        [Tooltip("Extra world-space bounds padding for the largest wind displacement. Only applied to scatter lists with Enable Wind on.")]
        [Min(0)] public float windBoundsPadding = 1;
        [Tooltip("Camera distance in metres where DPT scatter wind starts fading. Used only when Wind Cutoff is greater than zero.")]
        [Min(0)] public float windFadeStart = 20;
        [Tooltip("Camera distance in metres where DPT scatter wind stops. 0 keeps wind at every distance. Supported DPT shaders only.")]
        [Min(0)] public float windFadeEnd;

        [Tooltip("Maximum retained scatter instances per source tile. If valid placements exceed this budget, they are uniformly sampled across the full tile instead of cutting off part of the surface.")]
        [Min(1)] public int maximumInstancesPerTile = 50000;
        [Tooltip("Maximum placement candidates evaluated per source tile. If requested density exceeds this budget, candidate generation is uniformly thinned across the full tile before placement validation.")]
        [Min(1)] public int maximumCandidatesPerTile = 500000;
        public List<ScatterDefinition> scatterDefinitions = new();
        [NonSerialized] public int revision;
        [SerializeField, HideInInspector] private int serializedVersion;

        public bool EnsureSerializedData()
        {
            bool changed = false;

            scatterDefinitions ??= new List<ScatterDefinition>();

            if (serializedVersion < 1)
            {
                foreach (ScatterDefinition scatter in scatterDefinitions)
                {
                    if (scatter?.variants == null)
                    {
                        continue;
                    }

                    foreach (Variant variant in scatter.variants)
                    {
                        if (variant == null)
                        {
                            continue;
                        }

                        variant.meshSource = variant.mesh != null
                            ? ScatterMeshSource.CustomMesh
                            : ScatterMeshSource.BuiltInPreset;
                    }
                }

                changed = true;
            }

            if (serializedVersion < 2)
            {
                foreach (ScatterDefinition scatter in scatterDefinitions)
                {
                    if (scatter == null)
                    {
                        continue;
                    }

                    scatter.targetBiomes ??= new List<BiomeTarget>();
                    if (scatter.targetBiomes.Count == 0)
                    {
                        scatter.targetBiomes.Add(new BiomeTarget
                        {
                            biomeID = Mathf.Clamp(scatter.LegacyBiomeID, 0, 255),
                            densityMultiplier = 1f
                        });
                    }
                }

                changed = true;
            }

            foreach (var scatter in scatterDefinitions)
            {
                if (scatter == null) continue;
                if (scatter.audio == null) { scatter.audio = new(); changed = true; }
                if (scatter.audio.sound == null) { scatter.audio.sound = new(); changed = true; }
                if (scatter.particles == null) { scatter.particles = new(); changed = true; }
                if (scatter.sharedParticleLimit < 1) { scatter.sharedParticleLimit = 1000; changed = true; }
                if (scatter.additionalParticleEffects == null)
                {
                    scatter.additionalParticleEffects = new List<ParticleSettings>();
                    changed = true;
                }
            }

            foreach (var scatter in scatterDefinitions)
                if (scatter?.variants != null)
                    foreach (var variant in scatter.variants)
                        if (variant != null && variant.normalSmoothingAngle < 0)
                        {
                            variant.normalSmoothingAngle = variant.NormalSmoothingAngle;
                            changed = true;
                        }

            if (serializedVersion != 3)
            {
                serializedVersion = 3;
                changed = true;
            }

            if (changed)
            {
                revision++;
            }

            return changed;
        }

        private void OnValidate()
        {
            _ = EnsureSerializedData();
            revision++;
        }

        public static Gradient CreateDefaultPebbleGradient()
        {
            Gradient g = new();
            g.SetKeys(
                new GradientColorKey[]
                {
                    new(new Color(0.24f, 0.22f, 0.20f), 0.0f),
                    new(new Color(0.48f, 0.45f, 0.42f), 0.35f),
                    new(new Color(0.72f, 0.69f, 0.65f), 0.80f),
                    new(new Color(0.85f, 0.82f, 0.78f), 1.0f)
                },
                new GradientAlphaKey[]
                {
                    new(1.0f, 0.0f),
                    new(1.0f, 1.0f)
                }
            );
            return g;
        }

        public static Gradient CreateDefaultGrassGradient()
        {
            Gradient g = new();
            g.SetKeys(
                new GradientColorKey[]
                {
                    new(new Color(0.18f, 0.30f, 0.10f), 0.0f),
                    new(new Color(0.35f, 0.58f, 0.18f), 0.5f),
                    new(new Color(0.55f, 0.78f, 0.25f), 1.0f)
                },
                new GradientAlphaKey[]
                {
                    new(1.0f, 0.0f),
                    new(1.0f, 1.0f)
                }
            );
            return g;
        }

        public static Gradient CreateDefaultFlowerGradient()
        {
            Gradient g = new();
            g.SetKeys(
                new GradientColorKey[]
                {
                    new(new Color(0.12f, 0.28f, 0.08f), 0.0f),
                    new(new Color(0.25f, 0.52f, 0.16f), 0.62f),
                    new(new Color(0.92f, 0.45f, 0.58f), 0.82f),
                    new(new Color(1.00f, 0.72f, 0.80f), 1.0f)
                },
                new GradientAlphaKey[]
                {
                    new(1.0f, 0.0f),
                    new(1.0f, 1.0f)
                }
            );
            return g;
        }

        public static Gradient CreateDefaultMushroomGradient()
        {
            Gradient g = new();
            g.SetKeys(
                new GradientColorKey[]
                {
                    new(new Color(0.50f, 0.40f, 0.28f), 0.0f),
                    new(new Color(0.82f, 0.72f, 0.55f), 0.52f),
                    new(new Color(0.48f, 0.16f, 0.10f), 0.68f),
                    new(new Color(0.74f, 0.28f, 0.17f), 1.0f)
                },
                new GradientAlphaKey[]
                {
                    new(1.0f, 0.0f),
                    new(1.0f, 1.0f)
                }
            );
            return g;
        }

        public static Gradient CreateDefaultGradient(BuiltInPreset preset)
        {
            return preset switch
            {
                BuiltInPreset.Pebbles => CreateDefaultPebbleGradient(),
                BuiltInPreset.Rocks => CreateDefaultPebbleGradient(),
                BuiltInPreset.Flowers => CreateDefaultFlowerGradient(),
                BuiltInPreset.Mushrooms => CreateDefaultMushroomGradient(),
                BuiltInPreset.Reeds => CreateRamp(new Color(.12f, .23f, .08f), new Color(.4f, .5f, .19f), new Color(.3f, .17f, .07f), .72f),
                BuiltInPreset.Clover => CreateRamp(new Color(.06f, .18f, .05f), new Color(.16f, .43f, .1f), new Color(.36f, .62f, .2f)),
                BuiltInPreset.Ferns => CreateRamp(new Color(.08f, .19f, .06f), new Color(.24f, .46f, .13f), new Color(.47f, .7f, .26f)),
                BuiltInPreset.Shrubs => CreateRamp(new Color(.14f, .12f, .06f), new Color(.17f, .32f, .09f), new Color(.39f, .54f, .18f), .25f),
                BuiltInPreset.Crystals => CreateRamp(new Color(.09f, .19f, .28f), new Color(.19f, .53f, .68f), new Color(.65f, .91f, .95f)),
                BuiltInPreset.FallenBranches => CreateDefaultEarthGradient(),
                BuiltInPreset.Lavender => CreateDefaultLavenderGradient(),
                _ => CreateDefaultGrassGradient()
            };
        }

        public static Gradient CreateDefaultLavenderGradient()
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[]
            {
                new GradientColorKey(new Color(.16f, .28f, .18f), 0),
                new GradientColorKey(new Color(.38f, .5f, .35f), .55f),
                new GradientColorKey(new Color(.36f, .14f, .55f), .67f),
                new GradientColorKey(new Color(.7f, .43f, .88f), 1)
            }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            return gradient;
        }

        private static Gradient CreateRamp(Color root, Color middle, Color tip, float middlePosition = .5f)
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(root, 0), new GradientColorKey(middle, middlePosition),
                new GradientColorKey(tip, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            return gradient;
        }

        public static Gradient CreateDefaultEarthGradient()
        {
            Gradient g = new();
            g.SetKeys(
                new GradientColorKey[]
                {
                    new(new Color(0.20f, 0.15f, 0.11f), 0.0f),
                    new(new Color(0.42f, 0.31f, 0.23f), 0.5f),
                    new(new Color(0.65f, 0.50f, 0.38f), 1.0f)
                },
                new GradientAlphaKey[]
                {
                    new(1.0f, 0.0f),
                    new(1.0f, 1.0f)
                }
            );
            return g;
        }
    }
}
