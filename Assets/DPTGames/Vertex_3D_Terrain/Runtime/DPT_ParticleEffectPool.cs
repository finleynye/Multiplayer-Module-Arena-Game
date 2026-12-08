using System;
using System.Collections.Generic;
using UnityEngine;

namespace DPT.Vertex3DTerrain
{
    internal sealed class DPT_ParticleEffectPool : IDisposable
    {
        internal readonly ParticleSystem prefab;
        private readonly DPT_ParticlePreset preset;
        private readonly List<Material> generatedMaterials = new();
        private GameObject root;
        private readonly Transform effect;
        private readonly ParticleSystem[] systems, emitters;
        private readonly Quaternion authoredRotation;
        private readonly Vector3 authoredScale;
        private readonly ParticleSystem.MinMaxGradient[] authoredColors;
        private DPT_ParticleColorMode currentColorMode;
        private Color currentColor, currentColor2;
        private int currentBudget = -1;
        private readonly int[] cachedCounts, cachedCaps;
        private readonly bool[] isEmitter;
        private readonly bool[] cachedActive;
        private Vector3 cachedParentScale = Vector3.one;
        internal int CachedParticleCount { get; private set; }
        internal void RefreshCounts()
        {
            cachedParentScale = root != null ? root.transform.lossyScale : Vector3.one;
            CachedParticleCount = 0;
            for (int i = 0; i < systems.Length; i++)
            {
                ParticleSystem system = systems[i];
                cachedActive[i] = system != null && system.gameObject.activeInHierarchy;
                cachedCounts[i] = cachedActive[i] ? system.particleCount : 0;
                CachedParticleCount += cachedCounts[i];
            }
        }
        private bool playing = Application.isPlaying;
        private bool idle;
        internal void SetIdle(bool value)
        {
            if (idle == value || root == null) return;
            idle = value;
            foreach (var system in systems)
                if (system != null && system.gameObject.activeInHierarchy)
                {
                    if (value) system.Pause(false);
                    else system.Play(false);
                }
        }
        internal bool IsValid => root != null;
        private int currentLayer = -1;
        internal void SetLayer(int layer)
        {
            layer = Mathf.Clamp(layer, 0, 31);
            if (root == null || layer == currentLayer) return;
            currentLayer = layer;
            root.layer = layer;
            foreach (var system in systems) if (system != null) system.gameObject.layer = layer;
        }
        internal int ParticleCount
        {
            get { int count = 0; foreach (ParticleSystem system in systems) { if (system != null) { count += system.particleCount; } } return count; }
        }
        internal void PrimeNativeSimulation()
        {
            if (root == null)
            {
                return;
            }

            foreach (ParticleSystem system in systems)
            {
                if (system == null || !system.gameObject.activeInHierarchy)
                {
                    continue;
                }

                system.Emit(1);
                system.Simulate(1f / 60f, false, false, false);
                system.Clear(false);
                if (!system.isPlaying)
                {
                    system.Play(false);
                }
            }
            RefreshCounts();
        }

        internal bool Matches(DPT_ParticlePreset selected, ParticleSystem source)
        {
            return selected == preset && (selected != DPT_ParticlePreset.Custom || source == prefab);
        }

        internal DPT_ParticleEffectPool(DPT_ParticlePreset preset, ParticleSystem prefab, Transform owner, int budget)
        {
            this.preset = preset;
            this.prefab = this.preset == DPT_ParticlePreset.Custom ? prefab : null;
            if (!DPT_ParticlePresets.HasEffect(this.preset, prefab))
            {
                throw new ArgumentException("No particle effect selected.");
            }

            root = new GameObject("Generated Particle Effect") { hideFlags = HideFlags.HideAndDontSave };
            root.SetActive(false);
            root.transform.SetParent(owner, false);
            GameObject instance;
            try
            {
                instance = this.preset == DPT_ParticlePreset.Custom
                    ? UnityEngine.Object.Instantiate(prefab.gameObject, root.transform)
                    : DPT_ParticlePresets.Create(this.preset, root.transform, generatedMaterials);
            }
            catch { Dispose(); throw; }
            try
            {
                instance.SetActive(true);
                effect = instance.transform;
                authoredRotation = effect.localRotation;
                authoredScale = effect.localScale;
                systems = instance.GetComponentsInChildren<ParticleSystem>(true);
                authoredColors = new ParticleSystem.MinMaxGradient[systems.Length];
                for (int i = 0; i < systems.Length; i++)
                {
                    authoredColors[i] = CopyColors(systems[i].main.startColor);
                }

                if (systems.Length == 0)
                {
                    throw new ArgumentException("The selected particle prefab contains no ParticleSystem components.");
                }

                var subemitters = new HashSet<ParticleSystem>();
                foreach (ParticleSystem system in systems)
                {
                    ParticleSystem.SubEmittersModule sub = system.subEmitters;
                    for (int i = 0; i < sub.subEmittersCount; i++)
                    {
                        _ = subemitters.Add(sub.GetSubEmitterSystem(i));
                    }
                }
                foreach (ParticleSystem system in systems)
                {
                    system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ParticleSystem.MainModule main = system.main;
                    main.playOnAwake = false; if (!subemitters.Contains(system))
                    {
                        main.loop = true;
                    }

                    main.stopAction = ParticleSystemStopAction.None;
                    main.simulationSpace = ParticleSystemSimulationSpace.World;
                    ParticleSystem.EmissionModule emission = system.emission; emission.enabled = false;
                    system.gameObject.hideFlags = HideFlags.HideAndDontSave;
                }
                var sources = new List<ParticleSystem>();
                foreach (ParticleSystem system in systems)
                {
                    if (!subemitters.Contains(system))
                    {
                        sources.Add(system);
                    }
                }

                emitters = sources.ToArray();
                isEmitter = new bool[systems.Length];
                for (int i = 0; i < systems.Length; i++)
                {
                    for (int j = 0; j < emitters.Length; j++)
                    {
                        if (systems[i] == emitters[j]) { isEmitter[i] = true; break; }
                    }
                }

                cachedCounts = new int[systems.Length];
                cachedCaps = new int[systems.Length];
                cachedActive = new bool[systems.Length];
                CacheProceduralEmitters();
                root.SetActive(true);
                SetBudget(budget);
                foreach (ParticleSystem system in systems)
                {
                    if (system.gameObject.activeInHierarchy)
                    {
                        system.Play(false);
                    }
                }

                RefreshCounts();
            }
            catch { Dispose(); throw; }
        }

        internal void SetColors(DPT_ParticleColorMode mode, Color color, Color color2)
        {
            if (currentColorMode == mode && (mode == DPT_ParticleColorMode.Preset ||
                (currentColor.Equals(color) && (mode != DPT_ParticleColorMode.RandomBetweenTwoColors || currentColor2.Equals(color2)))))
            {
                return;
            }

            currentColorMode = mode; currentColor = color; currentColor2 = color2;
            for (int i = 0; i < systems.Length; i++)
            {
                if (systems[i] == null)
                {
                    continue;
                }

                ParticleSystem.MainModule main = systems[i].main;
                main.startColor = mode == DPT_ParticleColorMode.Preset ? authoredColors[i]
                    : OverrideColor(authoredColors[i], color, mode == DPT_ParticleColorMode.RandomBetweenTwoColors ? color2 : color,
                        mode == DPT_ParticleColorMode.RandomBetweenTwoColors);
            }
        }
        private static Color WithAlpha(Color color, float alpha)
        {
            return new(color.r, color.g, color.b, color.a * alpha);
        }

        private static Gradient CopyGradient(Gradient source)
        {
            var result = new Gradient { mode = source.mode, colorSpace = source.colorSpace };
            result.SetKeys(source.colorKeys, source.alphaKeys);
            return result;
        }
        private static ParticleSystem.MinMaxGradient CopyColors(ParticleSystem.MinMaxGradient source)
        {
            ParticleSystem.MinMaxGradient result = source;
            if (source.mode is ParticleSystemGradientMode.Gradient or ParticleSystemGradientMode.RandomColor)
            {
                result.gradient = CopyGradient(source.gradient);
            }
            else if (source.mode == ParticleSystemGradientMode.TwoGradients)
            {
                result.gradientMin = CopyGradient(source.gradientMin);
                result.gradientMax = CopyGradient(source.gradientMax);
            }
            return result;
        }
        private static Gradient OverrideGradient(Gradient source, Color color)
        {
            GradientAlphaKey[] alpha = source.alphaKeys;
            for (int i = 0; i < alpha.Length; i++)
            {
                alpha[i].alpha *= color.a;
            }

            var gradient = new Gradient { mode = source.mode, colorSpace = source.colorSpace };
            gradient.SetKeys(new[] { new GradientColorKey(color, 0), new GradientColorKey(color, 1) }, alpha);
            return gradient;
        }
        private static ParticleSystem.MinMaxGradient OverrideColor(ParticleSystem.MinMaxGradient source, Color color, Color color2, bool random)
        {
            switch (source.mode)
            {
                case ParticleSystemGradientMode.Color:
                    return random ? new ParticleSystem.MinMaxGradient(WithAlpha(color, source.color.a), WithAlpha(color2, source.color.a))
                        : new ParticleSystem.MinMaxGradient(WithAlpha(color, source.color.a));
                case ParticleSystemGradientMode.TwoColors:
                    return new ParticleSystem.MinMaxGradient(WithAlpha(color, source.colorMin.a), WithAlpha(color2, source.colorMax.a));
                case ParticleSystemGradientMode.TwoGradients:
                    return new ParticleSystem.MinMaxGradient(OverrideGradient(source.gradientMin, color), OverrideGradient(source.gradientMax, color2));
                default:
                    if (random)
                    {
                        return new ParticleSystem.MinMaxGradient(OverrideGradient(source.gradient, color), OverrideGradient(source.gradient, color2));
                    }

                    var result = new ParticleSystem.MinMaxGradient(OverrideGradient(source.gradient, color))
                    {
                        mode = source.mode
                    };
                    return result;
            }
        }

        internal void SetBudget(int budget)
        {
            budget = Mathf.Max(0, budget);
            bool activeChanged = false;
            for (int i = 0; i < systems.Length; i++)
            {
                bool active = systems[i] != null && systems[i].gameObject.activeInHierarchy;
                if (cachedActive[i] != active)
                {
                    activeChanged = true;
                    if (active && currentBudget >= 0 && !systems[i].isPlaying)
                    {
                        systems[i].Play(false);
                    }
                }
                cachedActive[i] = active;
            }
            if (currentBudget == budget && !activeChanged)
            {
                return;
            }

            currentBudget = budget;
            int enabled = 0;
            for (int i = 0; i < systems.Length; i++)
            {
                if (systems[i] != null && systems[i].gameObject.activeInHierarchy)
                {
                    enabled++;
                }
            }

            int index = 0;
            for (int i = 0; i < systems.Length; i++)
            {
                ParticleSystem system = systems[i];
                if (system == null)
                {
                    continue;
                }

                bool active = system.gameObject.activeInHierarchy;
                int cap = active && enabled > 0 ? (budget / enabled) + (index++ < budget % enabled ? 1 : 0) : 0;
                cachedCaps[i] = cap;
                ParticleSystem.MainModule main = system.main;
                main.maxParticles = Mathf.Max(1, cap);
            }
        }
        internal int Emit(Vector3 position, Quaternion rotation, Vector3 scale, int remainingParticles = int.MaxValue)
        {
            if (root == null || remainingParticles <= 0)
            {
                return 0;
            }

            SetIdle(false);

            if (Application.isPlaying && !playing)
            {
                foreach (ParticleSystem system in systems)
                {
                    if (system != null && system.gameObject.activeInHierarchy)
                    {
                        system.Play(false);
                    }
                }
            }

            playing = Application.isPlaying;
            if (proceduralEmitters != null)
            {
                return EmitProcedural(position, rotation * authoredRotation, scale, remainingParticles);
            }

            effect.SetPositionAndRotation(position, rotation * authoredRotation);
            Vector3 parentScale = cachedParentScale;
            effect.localScale = new Vector3(
                scale.x * authoredScale.x / Mathf.Max(.00001f, Mathf.Abs(parentScale.x)),
                scale.y * authoredScale.y / Mathf.Max(.00001f, Mathf.Abs(parentScale.y)),
                scale.z * authoredScale.z / Mathf.Max(.00001f, Mathf.Abs(parentScale.z)));
            int emitted = 0;
            for (int i = 0; i < systems.Length && remainingParticles > 0; i++)
            {
                ParticleSystem system = systems[i];
                if (system == null || !cachedActive[i] || cachedCaps[i] <= cachedCounts[i] ||
                    !isEmitter[i])
                {
                    continue;
                }

                system.Emit(1);
                cachedCounts[i]++; CachedParticleCount++; emitted++; remainingParticles--;
            }
            return emitted;
        }

        private struct ProceduralEmitter
        {
            internal Vector2 speed, sizeX, sizeY, sizeZ;
            internal float radius, tangent;
            internal bool size3D;
            internal bool surfaceAligned;
            internal int burst, interval;
            internal uint emissions;
            internal uint random;
        }
        private ProceduralEmitter[] proceduralEmitters;
        private bool[] proceduralNoise;
        private int[] proceduralSystemIndices;
        private DPT_ParticleNoiseQuality currentNoise = DPT_ParticleNoiseQuality.High;
        internal void SetNoiseQuality(DPT_ParticleNoiseQuality quality)
        {
            if (preset == DPT_ParticlePreset.Custom || currentNoise == quality)
            {
                return;
            }

            currentNoise = quality;
            for (int i = 0; i < systems.Length; i++)
            {
                if (systems[i] == null)
                {
                    continue;
                }

                ParticleSystem.NoiseModule noise = systems[i].noise;
                noise.enabled = proceduralNoise[i] && quality != DPT_ParticleNoiseQuality.Off;
                noise.quality = quality == DPT_ParticleNoiseQuality.Low ? ParticleSystemNoiseQuality.Low
                    : quality == DPT_ParticleNoiseQuality.Medium ? ParticleSystemNoiseQuality.Medium : ParticleSystemNoiseQuality.High;
            }
        }
        private void CacheProceduralEmitters()
        {
            if (preset == DPT_ParticlePreset.Custom)
            {
                return;
            }

            proceduralNoise = new bool[systems.Length];
            for (int i = 0; i < systems.Length; i++)
            {
                proceduralNoise[i] = systems[i].noise.enabled;
            }

            proceduralEmitters = new ProceduralEmitter[emitters.Length];
            proceduralSystemIndices = new int[emitters.Length];
            for (int i = 0; i < emitters.Length; i++)
            {
                proceduralSystemIndices[i] = System.Array.IndexOf(systems, emitters[i]);
                ParticleSystem.MainModule main = emitters[i].main; ParticleSystem.ShapeModule shape = emitters[i].shape;
                proceduralEmitters[i] = new ProceduralEmitter
                {
                    speed = new(main.startSpeed.constantMin, main.startSpeed.constantMax),
                    sizeX = new(main.startSizeX.constantMin, main.startSizeX.constantMax),
                    sizeY = new(main.startSizeY.constantMin, main.startSizeY.constantMax),
                    sizeZ = new(main.startSizeZ.constantMin, main.startSizeZ.constantMax),
                    size3D = main.startSize3D,
                    radius = shape.radius,
                    tangent = Mathf.Tan(shape.angle * Mathf.Deg2Rad),
                    surfaceAligned = emitters[i].GetComponent<ParticleSystemRenderer>().renderMode == ParticleSystemRenderMode.Mesh,
                    burst = i == 0 && preset == DPT_ParticlePreset.WaterSplash ? 3 : i == 0 && preset == DPT_ParticlePreset.WaterfallSplash ? 4 : 1,
                    interval = emitters[i].name == "Ripples" ? (preset == DPT_ParticlePreset.WaterfallSplash ? 6 : 3)
                        : emitters[i].name == "Foam" ? 2 : emitters[i].name == "Mist" && preset == DPT_ParticlePreset.WaterfallSplash ? 4 : 1,
                    random = DPT_ScatterSampling.Hash(emitters[i].randomSeed ^ (uint)i)
                };
                main.scalingMode = ParticleSystemScalingMode.Shape;
            }
        }
        private int EmitProcedural(Vector3 position, Quaternion rotation, Vector3 scale, int remaining)
        {
            int emitted = 0;
            Vector3 sizeScale = new(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            for (int i = 0; i < emitters.Length && remaining > 0; i++)
            {
                ParticleSystem system = emitters[i];
                int systemIndex = proceduralSystemIndices[i];
                if (system == null || systemIndex < 0 || !cachedActive[systemIndex] ||
                    cachedCounts[systemIndex] >= cachedCaps[systemIndex])
                {
                    continue;
                }

                ref ProceduralEmitter data = ref proceduralEmitters[i];
                if (data.emissions++ % (uint)data.interval != 0)
                {
                    continue;
                }

                for (int particle = 0; particle < data.burst && remaining > 0 && cachedCounts[systemIndex] < cachedCaps[systemIndex]; particle++)
                {
                    float azimuth = DPT_ScatterSampling.Random01(ref data.random) * Mathf.PI * 2;
                    float radial = Mathf.Sqrt(DPT_ScatterSampling.Random01(ref data.random));
                    Vector3 disk = new(Mathf.Cos(azimuth) * radial, Mathf.Sin(azimuth) * radial, 0);
                    Vector3 direction = data.surfaceAligned ? new Vector3(disk.x, disk.y, 0)
                        : new Vector3(disk.x * data.tangent, disk.y * data.tangent, 1);
                    float speed = Mathf.Lerp(data.speed.x, data.speed.y, DPT_ScatterSampling.Random01(ref data.random));
                    float size = Mathf.Lerp(data.sizeX.x, data.sizeX.y, DPT_ScatterSampling.Random01(ref data.random));
                    Vector3 dimensions = data.size3D ? new Vector3(size,
                        Mathf.Lerp(data.sizeY.x, data.sizeY.y, DPT_ScatterSampling.Random01(ref data.random)),
                        Mathf.Lerp(data.sizeZ.x, data.sizeZ.y, DPT_ScatterSampling.Random01(ref data.random))) : Vector3.one * size;
                    var emission = new ParticleSystem.EmitParams
                    {
                        position = position + (rotation * Vector3.Scale(disk * data.radius, scale)),
                        velocity = rotation * Vector3.Scale(direction.normalized * speed, scale),
                        startSize3D = Vector3.Scale(dimensions, sizeScale),
                        applyShapeToPosition = false
                    };
                    if (data.surfaceAligned)
                    {
                        emission.rotation3D = rotation.eulerAngles;
                        emission.position += rotation * Vector3.forward * .006f;
                    }
                    system.Emit(emission, 1);
                    cachedCounts[systemIndex]++; CachedParticleCount++; emitted++; remaining--;
                }
            }
            return emitted;
        }

        internal void SimulatePreview(float delta)
        {
            if (CachedParticleCount <= 0)
            {
                return;
            }

            foreach (ParticleSystem system in systems)
            {
                if (system != null)
                {
                    system.Simulate(delta, false, false, false);
                }
            }
        }

        public void Dispose()
        {
            if (root != null)
            {
                root.SetActive(false);
                if (Application.isPlaying)
                {
                    UnityEngine.Object.Destroy(root);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }

                root = null;
            }
            foreach (Material material in generatedMaterials)
            {
                DPT_ParticlePresets.ReleaseMaterial(material);
            }
            generatedMaterials.Clear();
        }
    }
}
