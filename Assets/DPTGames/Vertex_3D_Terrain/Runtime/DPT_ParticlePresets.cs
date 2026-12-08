using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DPT.Vertex3DTerrain
{
    public enum DPT_ParticleNoiseQuality { High = 0, Medium = 1, Low = 2, Off = 3 }
    public enum DPT_ParticleColorMode { Preset = 0, SingleColor = 1, RandomBetweenTwoColors = 2 }
    public enum DPT_ParticlePreset
    {
        Custom = 0, Pollen = 1, GrassFlecks = 2, WaterSplash = 3,
        Mist = 4, RockDust = 5, SandDust = 6, SnowPuffs = 7, Embers = 8, WaterfallSplash = 9, None = 10
    }

    internal static class DPT_ParticlePresets
    {
        private sealed class MaterialLease
        {
            internal Material material;
            internal Mesh mesh;
            internal int references;
        }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<(Shader shader, int shape), MaterialLease> sharedMaterials = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<Material, (Shader shader, int shape)> materialKeys = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Shader cachedProceduralShader;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Shader warmedProceduralShader;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static int proceduralWarmupCursor;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static Shader warmingProceduralShader;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static string proceduralWarmupFog;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly string[] proceduralWarmupShadows = { "", "_MAIN_LIGHT_SHADOWS", "_MAIN_LIGHT_SHADOWS_CASCADE", "_MAIN_LIGHT_SHADOWS_SCREEN" };
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly string[] proceduralWarmupSoft = { "", "_SHADOWS_SOFT", "_SHADOWS_SOFT_LOW", "_SHADOWS_SOFT_MEDIUM", "_SHADOWS_SOFT_HIGH" };
        internal static bool PrewarmShader()
        {
            PreloadShader();
            if (cachedProceduralShader == null || warmedProceduralShader == cachedProceduralShader) return false;
            if (warmingProceduralShader != cachedProceduralShader)
            {
                warmingProceduralShader = cachedProceduralShader; proceduralWarmupCursor = 0;
                proceduralWarmupFog = !RenderSettings.fog ? "" : RenderSettings.fogMode == FogMode.Linear ? "FOG_LINEAR"
                    : RenderSettings.fogMode == FogMode.Exponential ? "FOG_EXP" : "FOG_EXP2";
            }
            if (!DPT_RuntimeWarmupBudget.TryAcquire()) return true;
            var variants = new ShaderVariantCollection { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                int index = proceduralWarmupCursor;
                var keywords = new List<string>(4);
                if (index / 20 != 0) keywords.Add("INSTANCING_ON");
                string fog = proceduralWarmupFog;
                if (fog.Length != 0) keywords.Add(fog);
                string shadow = proceduralWarmupShadows[index / 5 % 4];
                string softness = proceduralWarmupSoft[index % 5];
                if (shadow.Length != 0) keywords.Add(shadow);
                if (softness.Length != 0) keywords.Add(softness);
                variants.Add(new ShaderVariantCollection.ShaderVariant(cachedProceduralShader, PassType.ScriptableRenderPipeline, keywords.ToArray()));
                variants.WarmUp();
                if (++proceduralWarmupCursor >= 40) { warmedProceduralShader = cachedProceduralShader; proceduralWarmupCursor = 0; }
            }
            finally
            {
                if (Application.isPlaying) Object.Destroy(variants); else Object.DestroyImmediate(variants);
            }
            return true;
        }
        internal static void PreloadShader()
        {
            if (cachedProceduralShader == null)
                cachedProceduralShader = Resources.Load<Shader>("DPT_ProceduralParticle");
        }


        private static Material AcquireMaterial(Shader shader, int shape)
        {
            (Shader shader, int shape) key = (shader, shape);
            if (!sharedMaterials.TryGetValue(key, out MaterialLease lease) || lease.material == null)
            {
                var material = new Material(shader) { name = "Generated Particle Material", hideFlags = HideFlags.HideAndDontSave };
                material.SetFloat("_Shape", shape);
                sharedMaterials[key] = lease = new MaterialLease { material = material };
                materialKeys[material] = key;
            }
            lease.references++; return lease.material;
        }
        internal static void ReleaseMaterial(Material material)
        {
            if (ReferenceEquals(material, null) || !materialKeys.TryGetValue(material, out (Shader shader, int shape) key))
            {
                return;
            }

            if (!sharedMaterials.TryGetValue(key, out MaterialLease lease) || !ReferenceEquals(lease.material, material))
            { _ = materialKeys.Remove(material); return; }
            if (--lease.references > 0)
            {
                return;
            }

            _ = sharedMaterials.Remove(key); _ = materialKeys.Remove(material);
            if (lease.mesh != null)
            {
                if (Application.isPlaying)
                {
                    Object.Destroy(lease.mesh);
                }
                else
                {
                    Object.DestroyImmediate(lease.mesh);
                }
            }
            if (material == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Object.Destroy(material);
            }
            else
            {
                Object.DestroyImmediate(material);
            }
        }

        internal static bool HasEffect(DPT_ParticlePreset preset, ParticleSystem prefab)
        {
            return (preset >= DPT_ParticlePreset.Pollen && preset <= DPT_ParticlePreset.WaterfallSplash) ||
                (preset == DPT_ParticlePreset.Custom && prefab != null);
        }
        internal static GameObject Create(DPT_ParticlePreset preset, Transform owner, List<Material> materials)
        {
            PreloadShader();
            Shader shader = cachedProceduralShader;
            if (shader == null)
            {
                throw new System.InvalidOperationException("DPT procedural particle shader is missing.");
            }

            var root = new GameObject(preset.ToString()) { hideFlags = HideFlags.HideAndDontSave };
            root.SetActive(false); root.transform.SetParent(owner, false);
            if (preset is DPT_ParticlePreset.WaterSplash or DPT_ParticlePreset.WaterfallSplash)
            {
                CreateWater(root, shader, materials, preset == DPT_ParticlePreset.WaterfallSplash);
                return root;
            }
            ParticleSystem system = AddSystem(root, shader, materials, preset == DPT_ParticlePreset.GrassFlecks ? 1 :
                preset == DPT_ParticlePreset.Embers ? 3 : 0);
            ParticleSystem.MainModule main = system.main; ParticleSystem.NoiseModule noise = system.noise; ParticleSystem.ShapeModule shape = system.shape;
            switch (preset)
            {
                case DPT_ParticlePreset.Pollen:
                    Set(system, 2.5f, new(.08f, .25f), new(.04f, .095f), new(1, .83f, .35f, .75f), 0);
                    shape.angle = 40; shape.radius = .12f;
                    noise.enabled = true; noise.strength = .12f; noise.frequency = .4f; noise.scrollSpeed = .2f;
                    break;
                case DPT_ParticlePreset.GrassFlecks:
                    Set(system, .8f, new(.6f, 1.8f), new(.03f, .075f), new(.3f, .65f, .13f, 1), .9f);
                    main.startSize3D = true; main.startSizeX = new ParticleSystem.MinMaxCurve(.025f, .045f);
                    main.startSizeY = new ParticleSystem.MinMaxCurve(.07f, .13f); main.startSizeZ = .03f;
                    break;
                case DPT_ParticlePreset.Mist:
                    Set(system, 1.7f, new(.15f, .5f), new(.3f, .65f), new(.85f, .95f, 1, .23f), 0);
                    noise.enabled = true; noise.strength = .15f; noise.frequency = .6f; break;
                case DPT_ParticlePreset.RockDust:
                    Set(system, 1, new(.25f, .75f), new(.13f, .3f), new(.55f, .51f, .46f, .45f), 0);
                    noise.enabled = true; noise.strength = .1f; break;
                case DPT_ParticlePreset.SandDust:
                    Set(system, 1.2f, new(.3f, .85f), new(.15f, .35f), new(.85f, .68f, .4f, .45f), 0);
                    noise.enabled = true; noise.strength = .12f; break;
                case DPT_ParticlePreset.SnowPuffs:
                    Set(system, .9f, new(.4f, 1.1f), new(.04f, .1f), new(.95f, .98f, 1, .8f), .25f); break;
                case DPT_ParticlePreset.Embers:
                    Set(system, 1.6f, new(.35f, 1.2f), new(.02f, .06f), new(1, .4f, .055f, 1), 0);
                    noise.enabled = true; noise.strength = .12f; shape.angle = 20; break;
            }
            return root;
        }

        private static void CreateWater(GameObject root, Shader shader, List<Material> materials, bool waterfall)
        {
            ParticleSystem droplets = AddSystem(root, shader, materials, 2);
            Set(droplets, waterfall ? .65f : .45f, waterfall ? new(1.6f, 3.1f) : new(1.4f, 2.6f),
                waterfall ? new(.025f, .065f) : new(.018f, .045f), new(.7f, .86f, .95f, .72f),
                waterfall ? .65f : .4f);
            ParticleSystem.MainModule main = droplets.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(waterfall ? .35f : .22f, waterfall ? .8f : .6f);
            main.startRotation = 0;
            ParticleSystem.ShapeModule shape = droplets.shape; shape.angle = waterfall ? 66 : 72; shape.radius = waterfall ? .06f : .018f;
            ParticleSystemRenderer dropletRenderer = droplets.GetComponent<ParticleSystemRenderer>();
            dropletRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            dropletRenderer.lengthScale = 1.25f; dropletRenderer.velocityScale = .075f;
            SetSizeCurve(droplets, AnimationCurve.EaseInOut(0, 1, 1, .3f));

            ParticleSystem ripples = AddLayer(root, "Ripples", shader, materials, 4);
            Set(ripples, waterfall ? .85f : .7f, Vector2.zero, waterfall ? new(.28f, .5f) : new(.2f, .32f),
                new(.64f, .82f, .91f, waterfall ? .22f : .36f), 0);
            ParticleSystem.ShapeModule rippleShape = ripples.shape; rippleShape.radius = 0;
            SetSizeCurve(ripples, AnimationCurve.EaseInOut(0, .22f, 1, 3.2f));
            if (!waterfall)
            {
                return;
            }

            ParticleSystem foam = AddLayer(root, "Foam", shader, materials, 5);
            Set(foam, .8f, new(.025f, .075f), new(.22f, .48f), new(.87f, .95f, 1, .58f), 0);
            ParticleSystem.ShapeModule foamShape = foam.shape; foamShape.radius = .09f;
            SetSizeCurve(foam, AnimationCurve.EaseInOut(0, .7f, 1, 1.9f));

            ParticleSystem mist = AddLayer(root, "Mist", shader, materials, 6);
            Set(mist, 1.3f, new(.12f, .38f), new(.18f, .38f), new(.8f, .9f, .96f, .12f), 0);
            ParticleSystem.ShapeModule mistShape = mist.shape; mistShape.angle = 62; mistShape.radius = .08f;
            ParticleSystem.NoiseModule noise = mist.noise; noise.enabled = true; noise.strength = .09f; noise.frequency = .7f;
            SetSizeCurve(mist, AnimationCurve.EaseInOut(0, .65f, 1, 2.4f));
        }

        private static ParticleSystem AddLayer(GameObject root, string name, Shader shader, List<Material> materials, int shape)
        {
            var layer = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            layer.SetActive(false); layer.transform.SetParent(root.transform, false);
            ParticleSystem system = AddSystem(layer, shader, materials, shape);
            layer.SetActive(true);
            return system;
        }

        private static void SetSizeCurve(ParticleSystem system, AnimationCurve curve)
        {
            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime; size.size = new ParticleSystem.MinMaxCurve(1, curve);
        }

        private static ParticleSystem AddSystem(GameObject root, Shader shader, List<Material> materials, int shapeID)
        {
            ParticleSystem system = root.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main; main.playOnAwake = false; main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 500;
            main.startRotation = new ParticleSystem.MinMaxCurve(-Mathf.PI, Mathf.PI);
            ParticleSystem.ShapeModule shape = system.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 55; shape.radius = .08f;
            ParticleSystem.EmissionModule emission = system.emission; emission.enabled = false;
            ParticleSystem.ColorOverLifetimeModule colour = system.colorOverLifetime; colour.enabled = true;
            var gradient = new Gradient(); gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .08f), new GradientAlphaKey(.7f, .5f), new GradientAlphaKey(0, 1) });
            colour.color = gradient;
            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, .6f, 1, 1));
            Material material = AcquireMaterial(shader, shapeID); materials.Add(material);
            ParticleSystemRenderer renderer = system.GetComponent<ParticleSystemRenderer>(); renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            if (shapeID is 4 or 5)
            {
                main.startRotation3D = true;
                MaterialLease lease = sharedMaterials[(shader, shapeID)];
                if (lease.mesh == null)
                {
                    lease.mesh = new Mesh
                    {
                        name = "Generated Surface Particle Quad",
                        hideFlags = HideFlags.HideAndDontSave,
                        vertices = new[] { new Vector3(-.5f, -.5f, 0), new Vector3(.5f, -.5f, 0), new Vector3(.5f, .5f, 0), new Vector3(-.5f, .5f, 0) },
                        uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up },
                        triangles = new[] { 0, 1, 2, 0, 2, 3 }
                    };
                    lease.mesh.RecalculateNormals(); lease.mesh.RecalculateBounds();
                }
                renderer.renderMode = ParticleSystemRenderMode.Mesh; renderer.mesh = lease.mesh;
                renderer.alignment = ParticleSystemRenderSpace.World;
            }
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            system.useAutoRandomSeed = false; system.randomSeed = 73591;
            return system;
        }

        private static void Set(ParticleSystem system, float lifetime, Vector2 speed, Vector2 size, Color colour, float gravity)
        {
            ParticleSystem.MainModule main = system.main; main.startLifetime = lifetime;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.startColor = colour; main.gravityModifier = gravity;
        }
    }
}
