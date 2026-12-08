using System;
using System.Collections.Generic;
using UnityEngine;

namespace DPT.Vertex3DTerrain
{
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("DPT/Vertex 3D Terrain/Player Surface Effects")]
    public partial class DPT_PlayerSurfaceEffects : MonoBehaviour
    {
        [Tooltip("Enable this player's biome particles, footsteps and footprints. Scatter interaction has its own switch.")]
        public bool enableSurfaceEffects = true;
        [Serializable]
        public sealed class SurfaceEffect
        {
            [Tooltip("Descriptive name for this surface effect.")]
            public string name = "Surface Effect";
            [Tooltip("Biome ID for this particle, footstep audio or footprint rule. -1 is not a wildcard.")]
            [Range(-1, 255)] public int biomeID = -1;
            [Tooltip("Assign the biomes that share this effect.")]
            public List<int> biomeIDs = new();
            public bool MatchesBiome(int biome)
            {
                return biome >= 0 && (biomeIDs != null && biomeIDs.Count > 0 ? biomeIDs.Contains(biome) : biomeID == biome);
            }

            [Tooltip("Particle preset for this biome. Assign a preset or a ParticleSystem prefab to enable emission.")]
            public DPT_ParticlePreset preset;
            [Tooltip("ParticleSystem prefab for this biome effect. Can be used instead of a particle preset.")]
            public ParticleSystem prefab;
            public DPT_ParticleColorMode colorMode;
            public Color color = Color.white;
            public Color color2 = Color.white;
            public DPT_SurfaceAudioSettings footstepAudio = new();
            public DPT_FootprintSettings footprints = new();
            [Tooltip("Particles emitted per metre travelled along the surface. Increase this for denser footsteps, subject to the per-frame emission and living-particle limits.")]
            [Min(0)] public float emissionsPerMetre = 8;
            [Tooltip("Minimum speed along the surface in metres per second required to emit particles. Below this speed, emission stops.")]
            [Min(.01f)] public float minimumMovementSpeed = .1f;
            [Tooltip("Offset in metres along the hit surface normal. Raise it slightly if particles appear embedded in the terrain.")]
            [Min(0)] public float surfaceOffset = .03f;
            [Tooltip("Size multiplier applied to particles from this effect.")]
            [Min(.01f)] public float scale = 1;
        }

        [Tooltip("Local offset from this object to the surface sampling point. Place it near the character's feet.")]
        public Vector3 footOffset;
        [Tooltip("Optional transform at the character's feet. Foot Offset is relative to this point when assigned.")]
        public Transform footOrigin;
        [Tooltip("Camera rendering layer for footprints and particles. Independent of the player's collision layer.")]
        [Range(0, 31)] public int visualLayer;
        [Tooltip("Layers whose colliders can be used to detect terrain surfaces. Exclude the player layer.")]
        public LayerMask surfaceLayers = ~0;
        [Tooltip("Height in metres above Foot Offset where the downward surface ray starts. Raise this if the foot point occasionally starts inside the terrain.")]
        [Min(0)] public float probeLift = .2f;
        [Tooltip("Maximum distance in metres below the foot sampling point at which particles can emit. Moving above this gap, such as during a jump, stops emission.")]
        [Min(.01f)] public float surfaceReach = .4f;
        [Tooltip("Maximum foot-point movement between frames before treating it as a teleport and skipping particles, footsteps and footprints.")]
        [InspectorName("Movement Teleport Distance")]
        [Min(.01f)] public float maximumMovementStep = 5;
        [Tooltip("Maximum distance in metres from the foot point to the active camera for particle emission. Beyond this range, particles stop spawning. Set to 0 to disable emission.")]
        [Min(0)] public float maximumDistance = 40;
        [Tooltip("Maximum number of living particles shared across this player's surface effects. Increasing it raises the available budget, not the emission rate.")]
        [Min(1)] public int maximumParticles = 500;
        [Tooltip("Noise quality used by the active surface particle effect pools. Higher quality may increase rendering or simulation cost.")]
        public DPT_ParticleNoiseQuality noiseQuality;
        [Tooltip("Baked surface data is required for particles, footsteps and footprints, including editor Play mode. Assign it here or on each terrain's Surface Target. Use Bake Surface Data in Vertex 3D Terrain after painting or sculpting.")]
        public DPT_TerrainSurfaceData[] surfaceDataSources = Array.Empty<DPT_TerrainSurfaceData>();
        [Tooltip("Effects shared by selected biomes. Particles, footsteps and footprints each use their first enabled matching entry independently.")]
        public List<SurfaceEffect> effects = new();

        private sealed class ActiveEffect
        {
            internal DPT_ParticleEffectPool pool;
            internal double carry;
        }
        private readonly Dictionary<int, ActiveEffect> activeEffects = new();
        private readonly List<int> deadEffects = new();
        private const int MaximumSelfSkips = 8;
        private Vector3 previousContact;
        private bool hasPreviousContact;
        private Camera[] cameras = new Camera[4];
        private Vector3 previousFoot;
        private int previousRule = -1;
        private readonly List<int> particleWarmup = new();
        private readonly List<AudioClip> audioWarmup = new();
        private readonly HashSet<AudioClip> audioWarmupSeen = new();
        private int particleWarmupCursor, audioWarmupCursor, warmupEffectCount = -1, surfaceWarmupLastFrame = -1;
        private bool surfaceWarmupDirty = true, warmupFootprints, warmupAudio;

        private void PrewarmSurfaceEffects()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || !enableSurfaceEffects)
            {
                return;
            }

            if (surfaceWarmupLastFrame == Time.frameCount)
            {
                return;
            }

            surfaceWarmupLastFrame = Time.frameCount;
            if (surfaceWarmupDirty || warmupEffectCount != (effects?.Count ?? 0))
            {
                surfaceWarmupDirty = false; warmupEffectCount = effects?.Count ?? 0;
                particleWarmup.Clear(); audioWarmup.Clear(); audioWarmupSeen.Clear();
                particleWarmupCursor = audioWarmupCursor = 0; warmupFootprints = warmupAudio = false;
                for (int i = 0; i < warmupEffectCount; i++)
                {
                    SurfaceEffect settings = effects[i]; if (settings == null)
                    {
                        continue;
                    }

                    if (DPT_ParticlePresets.HasEffect(settings.preset, settings.prefab))
                    {
                        particleWarmup.Add(i);
                    }

                    warmupFootprints |= settings.footprints?.enabled == true;
                    if (settings.footstepAudio?.HasClips != true)
                    {
                        continue;
                    }

                    warmupAudio = true;
                    foreach (AudioClip clip in settings.footstepAudio.clips)
                    {
                        if (clip != null && audioWarmupSeen.Add(clip))
                        {
                            audioWarmup.Add(clip);
                        }
                    }
                }
            }
            if ((warmupFootprints || particleWarmup.Count > 0) && DPT_ParticlePresets.PrewarmShader())
            {
                return;
            }

            bool needsWarmup = (warmupFootprints && footprintPool == null) || audioWarmupCursor < audioWarmup.Count ||
                (warmupAudio && (footstepSounds == null || footstepSounds.SourceCount < Mathf.Clamp(maximumFootstepSounds, 1, 32))) ||
                particleWarmupCursor < particleWarmup.Count;
            if (!needsWarmup || !DPT_RuntimeWarmupBudget.TryAcquire()) return;
            if (warmupFootprints && footprintPool == null)
            {
                footprintPool = new DPT_MathFootprintPool(transform, maximumFootprints, footprintDistance) { Layer = Mathf.Clamp(visualLayer, 0, 31) };
                return;
            }
            if (audioWarmupCursor < audioWarmup.Count)
            {
                DPT_SurfaceAudioPool.PreloadClip(audioWarmup[audioWarmupCursor++]); return;
            }
            if (warmupAudio)
            {
                footstepSounds ??= new DPT_SurfaceAudioPool(transform, Mathf.Clamp(maximumFootstepSounds, 1, 32));
                footstepSounds.SetLimit(Mathf.Clamp(maximumFootstepSounds, 1, 32));
                if (footstepSounds.PrewarmNextVoice())
                {
                    return;
                }
            }
            while (particleWarmupCursor < particleWarmup.Count)
            {
                int index = particleWarmup[particleWarmupCursor++];
                if (index >= (effects?.Count ?? 0) || effects[index] == null || activeEffects.ContainsKey(index))
                {
                    continue;
                }

                SurfaceEffect settings = effects[index];
                if (!DPT_ParticlePresets.HasEffect(settings.preset, settings.prefab))
                {
                    continue;
                }

                ActiveEffect effect = CreateEffect(index, settings);
                effect.pool.SetIdle(true); return;
            }
        }
        private ActiveEffect CreateEffect(int index, SurfaceEffect settings)
        {
            var effect = new ActiveEffect { pool = new DPT_ParticleEffectPool(settings.preset, settings.prefab, transform, Mathf.Max(1, maximumParticles)) };
            activeEffects.Add(index, effect);
            effect.pool.SetLayer(visualLayer); effect.pool.SetNoiseQuality(noiseQuality);
            effect.pool.SetColors(settings.colorMode, settings.color, settings.color2);
            effect.pool.PrimeNativeSimulation(); return effect;
        }
        private struct SurfaceRules
        { internal int particle, footprint, audio; }
        private SurfaceRules ResolveRules(int biome, float movementSpeed = float.PositiveInfinity)
        {
            var rules = new SurfaceRules { particle = -1, footprint = -1, audio = -1 };
            if (biome < 0 || effects == null)
            {
                return rules;
            }

            for (int i = 0; i < effects.Count; i++)
            {
                SurfaceEffect effect = effects[i];
                if (effect == null || !effect.MatchesBiome(biome))
                {
                    continue;
                }

                if (rules.particle < 0 && DPT_ParticlePresets.HasEffect(effect.preset, effect.prefab))
                {
                    rules.particle = i;
                }

                bool moving = movementSpeed >= Mathf.Max(.01f, effect.minimumMovementSpeed);
                if (rules.footprint < 0 && moving && effect.footprints?.enabled == true)
                {
                    rules.footprint = i;
                }

                if (rules.audio < 0 && moving && effect.footstepAudio?.HasClips == true)
                {
                    rules.audio = i;
                }

                if (rules.particle >= 0 && rules.footprint >= 0 && rules.audio >= 0)
                {
                    break;
                }
            }
            return rules;
        }
        public Vector3 FootPosition => (footOrigin != null ? footOrigin : transform).TransformPoint(footOffset);
        public bool HasSurfaceContact { get; private set; }
        public bool MissingSurfaceData { get; private set; }
        public int CurrentBiome { get; private set; } = -1;
        public float SurfaceGap { get; private set; }
        public float SurfaceSpeed { get; private set; }
        public int ParticleCount
        {
            get { int result = 0; foreach (ActiveEffect effect in activeEffects.Values) { result += effect.pool.ParticleCount; } return result; }
        }

        protected virtual void OnEnable()
        {
            surfaceWarmupDirty = true; surfaceWarmupLastFrame = -1; MissingSurfaceData = false;
            previousFoot = FootPosition; previousRule = -1; hasPreviousContact = false; ResetFootsteps(); EnableInteraction();
        }
        protected virtual void OnValidate()
        {
            surfaceWarmupDirty = true;
            ValidateInteraction();
            visualLayer = Mathf.Clamp(visualLayer, 0, 31);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall -= RepaintInteractionGizmo;
            UnityEditor.EditorApplication.delayCall += RepaintInteractionGizmo;
#endif
        }
#if UNITY_EDITOR
        private static void RepaintInteractionGizmo()
        {
            UnityEditor.SceneView.RepaintAll();
        }
#endif
        protected virtual void OnDisable()
        {
            DisableInteraction();
            ReleaseSurfaceEffects();
        }
        private void ReleaseSurfaceEffects()
        {
            foreach (ActiveEffect effect in activeEffects.Values)
            {
                effect.pool.Dispose();
            }

            activeEffects.Clear(); previousRule = -1;
            surfaceWarmupDirty = true; particleWarmup.Clear(); audioWarmup.Clear(); audioWarmupSeen.Clear();
            ReleaseFootsteps();
        }
        private void LateUpdate()
        {
            SampleMovement();
            if (!Application.isPlaying)
            {
                return;
            }

            if (!enableSurfaceEffects) { ReleaseSurfaceEffects(); return; }
            if ((effects == null || effects.Count == 0) && activeEffects.Count == 0 && FootprintCount == 0 && FootstepSoundCount == 0)
            {
                return;
            }

            Camera camera = Camera.main;
            if (camera == null)
            {
                int count = Camera.allCamerasCount;
                if (count > cameras.Length)
                {
                    cameras = new Camera[count];
                }

                if (Camera.GetAllCameras(cameras) > 0)
                {
                    camera = cameras[0];
                }
            }
            TickEffect(Time.deltaTime, camera);
        }

        internal bool TrySurface(Vector3 foot, out RaycastHit hit, out int biome)
        {
            hit = default; biome = -1;
            Vector3 up = transform.up, direction = -up;
            float lift = Mathf.Max(0, probeLift);
            Vector3 origin = foot + (up * lift);
            float remaining = lift + Mathf.Max(.01f, surfaceReach);
            for (int skipped = 0; skipped <= MaximumSelfSkips; skipped++)
            {
                if (!Physics.Raycast(origin, direction, out RaycastHit candidate, remaining, surfaceLayers, QueryTriggerInteraction.Ignore))
                {
                    return false;
                }

                if (!candidate.collider.transform.IsChildOf(transform))
                {
                    hit = candidate;
                    return DPT_TerrainSurfaceTarget.TryGetHitBiome(hit, surfaceDataSources, out biome);
                }
                float advance = candidate.distance + .001f;
                origin += direction * advance; remaining -= advance;
                if (remaining <= 0)
                {
                    return false;
                }
            }
            return false;
        }

        internal void TickEffect(float delta, Camera camera)
        {
            if (!enableSurfaceEffects) { ReleaseSurfaceEffects(); return; }
            Vector3 foot = FootPosition;
            Vector3 travel = foot - previousFoot;
            previousFoot = foot;
            bool hasSurface = TrySurface(foot, out RaycastHit hit, out int biome);
            MissingSurfaceData = !hasSurface && hit.collider != null;
            Vector3 segmentStart = hasSurface && hasPreviousContact ? previousContact : hit.point;
            hasPreviousContact = hasSurface;
            if (hasSurface)
            {
                previousContact = hit.point;
            }

            HasSurfaceContact = hasSurface; CurrentBiome = hasSurface ? biome : -1;
            SurfaceGap = hasSurface ? Vector3.Dot(foot - hit.point, transform.up) : float.PositiveInfinity;
            SurfaceSpeed = hasSurface && delta > 0 ? Vector3.ProjectOnPlane(travel, hit.normal).magnitude / delta : 0;
            SurfaceRules rules = ResolveRules(hasSurface ? biome : -1, SurfaceSpeed);
            deadEffects.Clear();
            foreach (KeyValuePair<int, ActiveEffect> entry in activeEffects)
            {
                if (effects == null || entry.Key >= effects.Count || effects[entry.Key] == null ||
                    !entry.Value.pool.IsValid || !entry.Value.pool.Matches(effects[entry.Key].preset, effects[entry.Key].prefab))
                {
                    deadEffects.Add(entry.Key);
                }
            }

            foreach (int key in deadEffects) { activeEffects[key].pool.Dispose(); _ = activeEffects.Remove(key); surfaceWarmupDirty = true; }
            PrewarmSurfaceEffects();
            TickFootsteps(delta, foot, travel, hasSurface, hit, rules);
            int livingParticles = 0;
            foreach (KeyValuePair<int, ActiveEffect> entry in activeEffects)
            {
                entry.Value.pool.RefreshCounts();
                entry.Value.pool.SetIdle(entry.Value.pool.CachedParticleCount == 0);
                livingParticles += entry.Value.pool.CachedParticleCount;
                entry.Value.pool.SetLayer(visualLayer);
                entry.Value.pool.SetNoiseQuality(noiseQuality);
                SurfaceEffect colors = effects[entry.Key];
                entry.Value.pool.SetColors(colors.colorMode, colors.color, colors.color2);
            }
            if (!isActiveAndEnabled || delta <= 0 || travel.sqrMagnitude > maximumMovementStep * maximumMovementStep ||
                camera == null || maximumDistance <= 0 || (foot - camera.transform.position).sqrMagnitude > maximumDistance * maximumDistance ||
                !hasSurface) { StopEmission(); return; }

            float distance = Vector3.ProjectOnPlane(travel, hit.normal).magnitude;
            int rule = rules.particle;
            if (rule < 0 || distance / delta < Mathf.Max(.01f, effects[rule].minimumMovementSpeed)) { StopEmission(); return; }
            if (previousRule != rule)
            {
                StopEmission();
            }

            previousRule = rule;
            SurfaceEffect settings = effects[rule];
            if (!activeEffects.TryGetValue(rule, out ActiveEffect effect))
            {
                effect = CreateEffect(rule, settings);
            }
            int poolIndex = 0;
            int budget = Mathf.Max(1, maximumParticles);
            int emittingPools = 0;
            foreach (ActiveEffect existing in activeEffects.Values)
            {
                if (existing == effect || existing.pool.CachedParticleCount > 0)
                {
                    emittingPools++;
                }
            }

            foreach (ActiveEffect existing in activeEffects.Values)
            {
                if (existing == effect || existing.pool.CachedParticleCount > 0)
                {
                    existing.pool.SetBudget((budget / emittingPools) + (poolIndex++ < budget % emittingPools ? 1 : 0));
                }
            }

            effect.carry += distance * Mathf.Max(0, settings.emissionsPerMetre);
            int count = (int)Math.Min(64, effect.carry);
            effect.carry -= Math.Floor(effect.carry);
            Vector3 surfaceOffset = hit.normal * Mathf.Max(0, settings.surfaceOffset);
            Vector3 pathStart = segmentStart, pathEnd = hit.point;
            float maximumSegment = (travel.magnitude * 2f) + Mathf.Max(0, probeLift) + Mathf.Max(.01f, surfaceReach);
            if ((pathEnd - pathStart).sqrMagnitude > maximumSegment * maximumSegment)
            {
                pathStart = pathEnd;
            }

            Quaternion rotation = Quaternion.FromToRotation(Vector3.forward, hit.normal);
            Vector3 particleScale = Vector3.one * Mathf.Max(.01f, settings.scale);
            for (int i = 0; i < count && livingParticles < budget; i++)
            {
                Vector3 position = Vector3.Lerp(pathStart, pathEnd, (i + 1f) / count) + surfaceOffset;
                livingParticles += effect.pool.Emit(position, rotation, particleScale, budget - livingParticles);
            }
        }

        private void StopEmission()
        {
            previousRule = -1;
            foreach (ActiveEffect effect in activeEffects.Values)
            {
                effect.carry = 0;
            }
        }
    }
}
