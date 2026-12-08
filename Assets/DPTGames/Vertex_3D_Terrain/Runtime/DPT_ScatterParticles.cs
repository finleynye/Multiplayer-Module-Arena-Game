using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace DPT.Vertex3DTerrain
{
    public partial class DPT_ScatterRenderer
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<DPT_ScatterProfile.Variant> ParticlePlacementVariants = new()
        {
            new DPT_ScatterProfile.Variant { meshSource = DPT_ScatterProfile.ScatterMeshSource.CustomMesh }
        };
        private static List<DPT_ScatterProfile.Variant> PlacementVariants(DPT_ScatterProfile.ScatterDefinition definition)
        {
            return definition != null && !definition.HasMeshes ? ParticlePlacementVariants : definition?.variants;
        }

        private bool BatchHasMeshes(Batch batch)
        {
            DPT_ScatterProfile.ScatterDefinition definition = ParticleDefinitionAt(batch.definitionIndex);
            return definition != null && definition.HasMeshes;
        }

        private const float MovementRestartGrace = .25f;

        private readonly struct ParticleAnchor
        {
            internal readonly Matrix4x4 local;
            internal readonly int biome;
            internal readonly bool staticScatter;
            internal readonly Batch batch;
            internal readonly float rootHeight;
            internal readonly Vector3 emission, root, up;
            internal readonly uint selectionHash;
            internal ParticleAnchor(Matrix4x4 local, Batch batch, float rootHeight, Vector3 offset, uint selectionHash)
            {
                this.local = local; this.batch = batch; biome = batch.biomeID; staticScatter = batch.staticScatter; this.rootHeight = rootHeight;
                this.selectionHash = selectionHash;
                emission = local.MultiplyPoint3x4(offset); root = local.MultiplyPoint3x4(new Vector3(0, rootHeight, 0)); up = local.MultiplyVector(Vector3.up);
            }
        }
        private sealed class ParticleCell
        {
            internal Bounds roots, emissions;
            internal readonly List<int>[] indices;
            internal readonly Bounds[] effectEmissions;
            internal readonly ParticleAnchor[][] anchors;
            internal ParticleCell(int effectCount, Vector3 root, Vector3 emission)
            {
                indices = new List<int>[effectCount];
                effectEmissions = new Bounds[effectCount];
                anchors = new ParticleAnchor[effectCount][];
                roots = new Bounds(root, Vector3.zero);
                emissions = new Bounds(emission, Vector3.zero);
            }
        }
        private sealed class CellReservoir
        {
            internal readonly List<ParticleAnchor> anchors = new();
            internal uint random;
            internal int seen;
        }
        private sealed class ParticleTile
        {
            internal Tile tile;
            internal readonly Dictionary<int, Bounds> rootBounds = new();
            internal readonly Dictionary<int, Bounds> emissionBounds = new();
            internal readonly Dictionary<int, List<ParticleCell>> cells = new();
            internal readonly Dictionary<(Vector3 root, Vector3 up, float speed), float> influenceResults = new();
            internal Matrix4x4 sourceMatrix;
        }
        private readonly struct ParticlePoint
        {
            internal readonly ParticleTile tile;
            internal readonly ParticleAnchor[] anchors;
            internal readonly int index;
            internal readonly Vector3 position;
            internal readonly float weight;
            internal ParticlePoint(ParticleTile tile, ParticleAnchor[] anchors, int index, Vector3 position, float weight)
            { this.tile = tile; this.anchors = anchors; this.index = index; this.position = position; this.weight = weight; }
        }
        private sealed class ParticleGroup
        {
            internal DPT_ParticleEffectPool pool;
            internal readonly List<ParticlePoint> points = new();
            internal readonly List<float> scores = new();
            internal readonly List<float> cumulativeWeights = new();
            internal int live;
            internal double carry;
            internal float idle;
            internal bool wasInfluenced;
            internal uint random = 1357911;

            internal void Reset() { points.Clear(); scores.Clear(); }

            internal void Offer(in ParticlePoint point, float score, int maximum)
            {
                if (points.Count < maximum)
                {
                    points.Add(point); scores.Add(score);
                    int child = points.Count - 1;
                    while (child > 0)
                    {
                        int parent = (child - 1) >> 1;
                        if (scores[parent] <= scores[child])
                        {
                            break;
                        }

                        Swap(parent, child); child = parent;
                    }
                }
                else if (score > scores[0])
                {
                    points[0] = point; scores[0] = score;
                    int parent = 0, count = points.Count;
                    while (true)
                    {
                        int left = (parent * 2) + 1;
                        if (left >= count)
                        {
                            break;
                        }

                        int smallest = left + 1 < count && scores[left + 1] < scores[left] ? left + 1 : left;
                        if (scores[parent] <= scores[smallest])
                        {
                            break;
                        }

                        Swap(parent, smallest); parent = smallest;
                    }
                }
            }

            private void Swap(int a, int b)
            {
                (points[a], points[b]) = (points[b], points[a]);
                (scores[a], scores[b]) = (scores[b], scores[a]);
            }
        }
        private struct ParticleEffectFrame
        {
            internal DPT_ScatterProfile.ParticleSettings settings;
            internal ParticleGroup group;
            internal float range, rangeSqr, minimumSpeed;
            internal int maximum, share, movementState;
            internal bool active, movementTriggered, shareInfluence;
        }
        private sealed class DensityKeyComparer : IEqualityComparer<(Material material, int biome)>
        {
            #if UNITY_6000_7_OR_NEWER
            [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
            #endif
            internal static readonly DensityKeyComparer Instance = new();
            public bool Equals((Material material, int biome) a, (Material material, int biome) b)
            {
                return ReferenceEquals(a.material, b.material) && a.biome == b.biome;
            }

            public int GetHashCode((Material material, int biome) key)
            {
                return HashCode.Combine(RuntimeHelpers.GetHashCode(key.material), key.biome);
            }
        }

        private readonly List<ParticleTile> particleTiles = new();
        private readonly Dictionary<(int definition, int effect), ParticleGroup> particleGroups = new();
        private readonly Dictionary<(Material material, int biome), float> particleLiveDensities = new(DensityKeyComparer.Instance);
        private readonly List<(int definition, int effect)> particleDeadGroups = new();
        private readonly Dictionary<(int definition, int effect), (DPT_ParticlePreset preset, ParticleSystem prefab)> particleFailures = new();
        private readonly Dictionary<int, int[]> particleBudgetShares = new();
        private readonly Dictionary<int, int> particleLiveCounts = new();
        private readonly List<(int definition, int effect)> particleWarmupQueue = new();
        private readonly HashSet<(int definition, int effect)> particleWarmupSeen = new();
        private int particleWarmupCursor;
        private int particleWarmupLastPlayFrame = -1;
        private bool particleWarmupQueueDirty = true;
        private bool particleSharedShaderPrimed;
        private bool particleWarmupWasPlaying;
        private ParticleEffectFrame[] particleFrames = new ParticleEffectFrame[8];
        private int particlePlacementRevision, particleCachedRevision = -1, particleSettingsHash, particleCachedTileCount;
        private DPT_ScatterProfile particleCachedProfile;
        private double lastParticleTick;
        private Camera[] particleCameras = new Camera[4];
        public int ParticleEffectCount => particleGroups.Count;
        public int ParticleCount { get { int count = 0; foreach (ParticleGroup group in particleGroups.Values) { count += group.pool.ParticleCount; } return count; } }

        private void ReleaseParticles()
        {
            Array.Clear(particleFrames, 0, particleFrames.Length);
            foreach (ParticleGroup group in particleGroups.Values)
            {
                group.pool.Dispose();
            }

            particleGroups.Clear(); particleTiles.Clear(); particleCachedProfile = null; particleCachedRevision = -1; lastParticleTick = 0;
            particleLiveDensities.Clear();
            particleBudgetShares.Clear(); particleLiveCounts.Clear();
            particleWarmupQueue.Clear(); particleWarmupSeen.Clear();
            particleWarmupCursor = 0;
            particleWarmupLastPlayFrame = -1;
            particleWarmupQueueDirty = true;
            particleSharedShaderPrimed = false;
            particleWarmupWasPlaying = false;
            particleFailures.Clear();
        }

        private DPT_ScatterProfile.ScatterDefinition ParticleDefinitionAt(int index)
        {
            return profile != null && profile.scatterDefinitions != null && index >= 0 && index < profile.scatterDefinitions.Count
                        ? profile.scatterDefinitions[index] : null;
        }

        private int BudgetShare(int definition, int effect)
        {
            return particleBudgetShares.TryGetValue(definition, out var shares) && effect >= 0 && effect < shares.Length
                ? shares[effect] : 0;
        }

        private void RefreshParticleBudgets()
        {
            for (int definitionIndex = 0; definitionIndex < profile.scatterDefinitions.Count; definitionIndex++)
            {
                DPT_ScatterProfile.ScatterDefinition definition = profile.scatterDefinitions[definitionIndex];
                if (definition == null || !definition.HasParticles)
                {
                    _ = particleBudgetShares.Remove(definitionIndex);
                    continue;
                }
                int count = definition.ParticleEffectCount;
                if (!particleBudgetShares.TryGetValue(definitionIndex, out var shares) || shares.Length != count)
                {
                    particleBudgetShares[definitionIndex] = shares = new int[count];
                }

                long wanted = 0;
                for (int i = 0; i < count; i++)
                {
                    DPT_ScatterProfile.ParticleSettings settings = definition.GetParticleEffect(i);
                    shares[i] = ValidEffect(settings) ? Mathf.Max(1, settings.maximumParticles) : 0;
                    wanted += shares[i];
                }
                int limit = Mathf.Max(1, definition.sharedParticleLimit);
                if (wanted <= limit)
                {
                    continue;
                }

                int activeCount = 0;
                for (int i = 0; i < count; i++)
                {
                    if (shares[i] > 0)
                    {
                        activeCount++;
                    }
                }

                int guaranteed = limit >= activeCount ? 1 : 0;
                int distributable = limit - (activeCount * guaranteed);
                long weightedWanted = wanted - (activeCount * guaranteed);
                int assigned = 0;
                for (int i = 0; i < count; i++)
                {
                    int requested = shares[i];
                    int weight = Mathf.Max(0, requested - guaranteed);
                    shares[i] = requested > 0 ? guaranteed +
                        (weightedWanted > 0 ? (int)((long)weight * distributable / weightedWanted) : 0) : 0;
                    assigned += shares[i];
                }
                for (int leftover = limit - assigned; leftover > 0; leftover--)
                {
                    int winner = -1;
                    long bestRemainder = -1;
                    for (int i = 0; i < count; i++)
                    {
                        DPT_ScatterProfile.ParticleSettings settings = definition.GetParticleEffect(i);
                        if (!ValidEffect(settings))
                        {
                            continue;
                        }

                        long weight = Mathf.Max(0, Mathf.Max(1, settings.maximumParticles) - guaranteed);
                        long remainder = weightedWanted > 0 ? weight * distributable % weightedWanted : 0;
                        long baseShare = guaranteed + (weightedWanted > 0 ? weight * distributable / weightedWanted : 0);
                        if (shares[i] != baseShare || remainder <= bestRemainder)
                        {
                            continue;
                        }

                        winner = i; bestRemainder = remainder;
                    }
                    if (winner < 0)
                    {
                        break;
                    }

                    shares[winner]++;
                }
            }
        }

        private Camera ParticleCamera()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                SceneView sceneView = UnityEditor.SceneView.lastActiveSceneView;
                return sceneView != null ? sceneView.camera : null;
            }
#endif
            Camera main = Camera.main; if (main != null)
            {
                return main;
            }

            int total = Camera.allCamerasCount;
            if (total == 0)
            {
                return null;
            }

            if (total > particleCameras.Length)
            {
                particleCameras = new Camera[total];
            }

            int count = Camera.GetAllCameras(particleCameras);
            Camera fallback = null;
            for (int i = 0; i < count; i++)
            {
                Camera candidate = particleCameras[i];
                if (candidate == null || !candidate.isActiveAndEnabled)
                {
                    continue;
                }

                if (candidate.targetTexture == null && candidate.cameraType == CameraType.Game)
                {
                    return candidate;
                }

                if (fallback == null)
                {
                    fallback = candidate;
                }
            }
            return fallback;
        }

        private void TickParticles()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            float delta = Application.isPlaying ? Time.deltaTime : lastParticleTick > 0 ? (float)Math.Min(.1, now - lastParticleTick) : 0;
            lastParticleTick = now;
            UpdateParticleEffects(Mathf.Clamp(delta, 0, .1f), ParticleCamera());
        }

        private static bool ParticleOutput(DPT_ScatterProfile.ScatterDefinition definition)
        {
            if (definition == null || !definition.HasParticles)
            {
                return false;
            }

            for (int i = 0; i < definition.ParticleEffectCount; i++)
            {
                DPT_ScatterProfile.ParticleSettings s = definition.GetParticleEffect(i);
                if (s != null && DPT_ParticlePresets.HasEffect(s.preset, s.prefab))
                {
                    return true;
                }
            }
            return false;
        }
        private static bool ValidEffect(DPT_ScatterProfile.ParticleSettings settings)
        {
            return settings != null && DPT_ParticlePresets.HasEffect(settings.preset, settings.prefab);
        }

        private DPT_ScatterProfile.ParticleSettings EffectSettings((int definition, int effect) key)
        {
            return ParticleDefinitionAt(key.definition)?.GetParticleEffect(key.effect);
        }

        private static uint GroupSeed((int definition, int effect) key)
        {
            uint seed = DPT_ScatterSampling.Hash(unchecked((uint)key.definition * 2654435761u) ^ unchecked((uint)key.effect * 40503u) ^ 1357911u);
            return seed != 0 ? seed : 1357911u;
        }
        private static float UniformScale(Matrix4x4 matrix)
        {
            Vector3 x = new(matrix.m00, matrix.m10, matrix.m20);
            Vector3 y = new(matrix.m01, matrix.m11, matrix.m21);
            Vector3 z = new(matrix.m02, matrix.m12, matrix.m22);
            float sx = x.magnitude, sy = y.magnitude, sz = z.magnitude;
            if (sx <= 1e-5f || Mathf.Abs(sx - sy) > sx * 1e-3f || Mathf.Abs(sx - sz) > sx * 1e-3f)
            {
                return 0f;
            }

            return Mathf.Abs(Vector3.Dot(x, y)) > sx * sy * 1e-3f ||
                Mathf.Abs(Vector3.Dot(x, z)) > sx * sz * 1e-3f ||
                Mathf.Abs(Vector3.Dot(y, z)) > sy * sz * 1e-3f
                ? 0f
                : sx;
        }

        private bool OutsideRange(Bounds localBounds, Matrix4x4 sourceMatrix, Vector3 localCamera, float uniformScale, Vector3 cameraPosition, float rangeSqr)
        {
            return uniformScale > 0f
                ? localBounds.SqrDistance(localCamera) * uniformScale * uniformScale > rangeSqr
                : TransformBounds(localBounds, sourceMatrix).SqrDistance(cameraPosition) > rangeSqr;
        }

        private void CacheParticleAnchors() { RunToCompletion(ParticleIndexRoutine()); }
        private IEnumerator<object> ParticleIndexRoutine()
        {
            int workCursor = 0;
            particleTiles.Clear();
            particleFailures.Clear();
            uint seed = (uint)profile.seed;
            float cellSize = Mathf.Max(.5f, profile.cellSize);
            var building = new Dictionary<(int definition, int effect), List<ParticleAnchor>>();
            var reservoirs = new Dictionary<(int definition, int effect, Vector3Int cell), CellReservoir>();
            var spatialByDefinition = new Dictionary<int, Dictionary<Vector3Int, ParticleCell>>();
            foreach (Tile tile in tiles)
            {
                building.Clear();
                reservoirs.Clear();
                spatialByDefinition.Clear();
                var cached = new ParticleTile { tile = tile };
                Matrix4x4 inverse = tile.matrix.inverse;
                foreach (Batch batch in tile.batches)
                {
                    DPT_ScatterProfile.ScatterDefinition definition = ParticleDefinitionAt(batch.definitionIndex);
                    if (!ParticleOutput(definition))
                    {
                        continue;
                    }

                    Mesh mesh = BatchHasMeshes(batch) ? ResolveNearMesh(batch.variant, batch.windEnabled, batch.biomeID, variantSignatures) : null;
                    float rootHeight = mesh != null ? mesh.bounds.min.y : 0;
                    for (int effectIndex = 0; effectIndex < definition.ParticleEffectCount; effectIndex++)
                    {
                        DPT_ScatterProfile.ParticleSettings settings = definition.GetParticleEffect(effectIndex);
                        if (!ValidEffect(settings))
                        {
                            continue;
                        }

                        float fraction = Mathf.Clamp01(settings.emitterFraction);
                        if (fraction <= 0)
                        {
                            continue;
                        }

                        int perCellLimit = Mathf.Clamp(Mathf.Clamp(settings.maximumEmitters, 1, 1024) * 2, 16, 1024);
                        uint baseHash = DPT_ScatterSampling.Hash(seed ^ (uint)batch.definitionIndex ^ (uint)(effectIndex * 65537));
                        foreach (Matrix4x4 matrix in batch.matrices)
                        {
                            if (YieldRuntimeWork(++workCursor)) yield return null;
                            Matrix4x4 local = inverse * matrix;
                            uint hash = DPT_ScatterSampling.Hash(baseHash ^ (uint)BitConverter.SingleToInt32Bits(local.m03));
                            hash = DPT_ScatterSampling.Hash(hash ^ (uint)BitConverter.SingleToInt32Bits(local.m13));
                            hash = DPT_ScatterSampling.Hash(hash ^ (uint)BitConverter.SingleToInt32Bits(local.m23));
                            if (hash / (double)uint.MaxValue >= fraction)
                            {
                                continue;
                            }

                            var anchor = new ParticleAnchor(local, batch, rootHeight, settings.offset,
                                DPT_ScatterSampling.Hash(hash ^ 0xA511E9B3u));
                            var cellKey = new Vector3Int(Mathf.FloorToInt(anchor.root.x / cellSize),
                                Mathf.FloorToInt(anchor.root.y / cellSize), Mathf.FloorToInt(anchor.root.z / cellSize));
                            (int definitionIndex, int effectIndex, Vector3Int cellKey) reservoirKey = (batch.definitionIndex, effectIndex, cellKey);
                            if (!reservoirs.TryGetValue(reservoirKey, out CellReservoir reservoir))
                            {
                                reservoir = new CellReservoir { random = DPT_ScatterSampling.Hash(hash ^ (uint)cellKey.GetHashCode()) };
                                reservoirs.Add(reservoirKey, reservoir);
                            }
                            reservoir.seen++;
                            if (reservoir.anchors.Count < perCellLimit)
                            {
                                reservoir.anchors.Add(anchor);
                            }
                            else
                            {
                                int index = (int)(DPT_ScatterSampling.Random01(ref reservoir.random) * reservoir.seen);
                                if (index < perCellLimit)
                                {
                                    reservoir.anchors[index] = anchor;
                                }
                            }
                        }
                    }
                }
                foreach (KeyValuePair<(int definition, int effect, Vector3Int cell), CellReservoir> entry in reservoirs)
                {
                    if (YieldRuntimeWork(++workCursor)) yield return null;
                    (int definition, int effect) effectKey = (entry.Key.definition, entry.Key.effect);
                    if (!building.TryGetValue(effectKey, out List<ParticleAnchor> anchors))
                    {
                        building.Add(effectKey, anchors = new List<ParticleAnchor>());
                    }

                    anchors.AddRange(entry.Value.anchors);
                }
                foreach (KeyValuePair<(int definition, int effect), List<ParticleAnchor>> entry in building)
                {
                    if (entry.Value.Count == 0)
                    {
                        continue;
                    }

                    int definitionIndex = entry.Key.definition;
                    int effectIndex = entry.Key.effect;
                    ParticleAnchor[] anchors = entry.Value.ToArray();
                    int effectCount = ParticleDefinitionAt(definitionIndex).ParticleEffectCount;
                    if (!spatialByDefinition.TryGetValue(definitionIndex, out Dictionary<Vector3Int, ParticleCell> spatial))
                    {
                        spatialByDefinition.Add(definitionIndex, spatial = new Dictionary<Vector3Int, ParticleCell>());
                    }

                    for (int i = 0; i < anchors.Length; i++)
                    {
                        if (YieldRuntimeWork(++workCursor)) yield return null;
                        ParticleAnchor anchor = anchors[i];
                        var cellKey = new Vector3Int(Mathf.FloorToInt(anchor.root.x / cellSize),
                            Mathf.FloorToInt(anchor.root.y / cellSize), Mathf.FloorToInt(anchor.root.z / cellSize));
                        if (!spatial.TryGetValue(cellKey, out ParticleCell cell))
                        {
                            spatial.Add(cellKey, cell = new ParticleCell(effectCount, anchor.root, anchor.emission));
                        }

                        cell.roots.Encapsulate(anchor.root);
                        cell.emissions.Encapsulate(anchor.emission);
                        List<int> indices = cell.indices[effectIndex];
                        if (indices == null)
                        {
                            cell.indices[effectIndex] = indices = new List<int>();
                            cell.effectEmissions[effectIndex] = new Bounds(anchor.emission, Vector3.zero);
                            cell.anchors[effectIndex] = anchors;
                        }
                        indices.Add(i);
                        Bounds effectBounds = cell.effectEmissions[effectIndex];
                        effectBounds.Encapsulate(anchor.emission);
                        cell.effectEmissions[effectIndex] = effectBounds;
                        if (!cached.rootBounds.TryGetValue(definitionIndex, out Bounds roots))
                        {
                            cached.rootBounds.Add(definitionIndex, new Bounds(anchor.root, Vector3.zero));
                        }
                        else
                        {
                            roots.Encapsulate(anchor.root);
                            cached.rootBounds[definitionIndex] = roots;
                        }
                    }
                }
                foreach (KeyValuePair<int, Dictionary<Vector3Int, ParticleCell>> entry in spatialByDefinition)
                {
                    var cells = new List<ParticleCell>(entry.Value.Values);
                    cached.cells.Add(entry.Key, cells);
                    Bounds emissions = cells[0].emissions;
                    for (int i = 1; i < cells.Count; i++)
                    {
                        if (YieldRuntimeWork(++workCursor)) yield return null;
                        emissions.Encapsulate(cells[i].emissions);
                    }
                    cached.emissionBounds.Add(entry.Key, emissions);
                }

                if (cached.cells.Count > 0)
                {
                    particleTiles.Add(cached);
                }
            }
            particleCachedRevision = particlePlacementRevision; particleCachedProfile = profile; particleCachedTileCount = tiles.Count;
        }

        private int ParticleSettingsHash()
        {
            int hash = HashCode.Combine(profile.revision, profile.cellSize, profile.seed);
            for (int i = 0; i < profile.scatterDefinitions.Count; i++)
            {
                DPT_ScatterProfile.ScatterDefinition d = profile.scatterDefinitions[i];
                if (d == null) { hash = HashCode.Combine(hash, i, -1); continue; }
                hash = HashCode.Combine(hash, i, d.output, d.ParticleEffectCount, d.sharedParticleLimit);
                for (int effectIndex = 0; effectIndex < d.ParticleEffectCount; effectIndex++)
                {
                    DPT_ScatterProfile.ParticleSettings s = d.GetParticleEffect(effectIndex);
                    hash = HashCode.Combine(hash, s?.preset, s?.prefab, s?.emitterFraction, s?.maximumEmitters, s?.maximumParticles, s?.offset);
                }
            }
            return hash;
        }
        private float FillParticleFrames(int definitionIndex, DPT_ScatterProfile.ScatterDefinition definition, bool playing, out int frameCount)
        {
            frameCount = definition.ParticleEffectCount;
            if (particleFrames.Length < frameCount)
            {
                Array.Resize(ref particleFrames, Mathf.NextPowerOfTwo(frameCount));
            }
            Array.Clear(particleFrames, frameCount, particleFrames.Length - frameCount);

            float broadRange = 0;
            int movementEffects = 0;
            for (int i = 0; i < frameCount; i++)
            {
                ref ParticleEffectFrame frame = ref particleFrames[i];
                frame = default;
                DPT_ScatterProfile.ParticleSettings settings = definition.GetParticleEffect(i);
                if (!ValidEffect(settings))
                {
                    continue;
                }

                bool movement = settings.trigger == DPT_ScatterProfile.ParticleTrigger.PlayerMovement;
                if (!playing && (movement || !settings.previewInEditor))
                {
                    continue;
                }

                (int definitionIndex, int i) key = (definitionIndex, i);
                if (particleFailures.TryGetValue(key, out (DPT_ParticlePreset preset, ParticleSystem prefab) failure) && failure.preset == settings.preset && failure.prefab == settings.prefab)
                {
                    continue;
                }

                float range = Mathf.Min(Mathf.Max(0, settings.maximumDistance), Mathf.Max(0, profile.maximumDistance));
                int share = BudgetShare(definitionIndex, i);
                if (range <= 0 || share <= 0)
                {
                    continue;
                }

                frame.settings = settings;
                frame.range = range;
                frame.rangeSqr = range * range;
                frame.share = share;
                frame.maximum = Mathf.Clamp(settings.maximumEmitters, 1, 1024);
                frame.movementTriggered = movement;
                frame.minimumSpeed = Mathf.Max(.01f, settings.minimumMovementSpeed);
                frame.active = true;
                _ = particleGroups.TryGetValue(key, out frame.group);
                if (movement)
                {
                    movementEffects++;
                }

                broadRange = Mathf.Max(broadRange, range);
            }
            if (movementEffects > 1)
            {
                for (int i = 0; i < frameCount; i++)
                {
                    particleFrames[i].shareInfluence = particleFrames[i].active && particleFrames[i].movementTriggered;
                }
            }

            return broadRange;
        }
        private void RebuildParticleWarmupQueue(bool playing)
        {
            particleWarmupQueue.Clear();
            particleWarmupSeen.Clear();
            particleWarmupCursor = 0;
            particleSharedShaderPrimed = false;
            particleWarmupQueueDirty = false;
            foreach (ParticleTile tile in particleTiles)
            {
                foreach (KeyValuePair<int, List<ParticleCell>> entry in tile.cells)
                {
                    int definitionIndex = entry.Key;
                    DPT_ScatterProfile.ScatterDefinition definition = ParticleDefinitionAt(definitionIndex);
                    if (definition == null || !definition.HasParticles)
                    {
                        continue;
                    }

                    for (int effectIndex = 0; effectIndex < definition.ParticleEffectCount; effectIndex++)
                    {
                        (int definition, int effect) key = (definition: definitionIndex, effect: effectIndex);
                        if (particleWarmupSeen.Contains(key))
                        {
                            continue;
                        }

                        DPT_ScatterProfile.ParticleSettings settings = definition.GetParticleEffect(effectIndex);
                        if (!ValidEffect(settings) || settings.emitterFraction <= 0f ||
                            BudgetShare(definitionIndex, effectIndex) <= 0 ||
                            (!playing && (settings.trigger == DPT_ScatterProfile.ParticleTrigger.PlayerMovement ||
                                          !settings.previewInEditor)))
                        {
                            continue;
                        }

                        bool hasAnchors = false;
                        foreach (ParticleCell cell in entry.Value)
                        {
                            if (effectIndex < cell.indices.Length && cell.indices[effectIndex] != null)
                            { hasAnchors = true; break; }
                        }
                        if (!hasAnchors)
                        {
                            continue;
                        }

                        _ = particleWarmupSeen.Add(key);
                        particleWarmupQueue.Add(key);
                    }
                }
            }
            particleWarmupQueue.Sort((a, b) =>
                a.definition != b.definition ? a.definition.CompareTo(b.definition) : a.effect.CompareTo(b.effect));
        }

        private void PrewarmNextParticleEffect()
        {
            if (particleWarmupCursor >= particleWarmupQueue.Count)
            {
                return;
            }

            if (Application.isPlaying)
            {
                int frame = Time.frameCount;
                if (particleWarmupLastPlayFrame == frame)
                {
                    return;
                }

                particleWarmupLastPlayFrame = frame;
            }
            if (!particleSharedShaderPrimed)
            {
                bool needsShader = false;
                for (int i = particleWarmupCursor; i < particleWarmupQueue.Count; i++)
                {
                    DPT_ScatterProfile.ParticleSettings settings = EffectSettings(particleWarmupQueue[i]);
                    if (settings != null && settings.preset >= DPT_ParticlePreset.Pollen && settings.preset <= DPT_ParticlePreset.WaterfallSplash)
                    {
                        needsShader = true;
                        break;
                    }
                }
                if (needsShader && DPT_ParticlePresets.PrewarmShader()) return;
                particleSharedShaderPrimed = true;
            }
            while (particleWarmupCursor < particleWarmupQueue.Count)
            {
                (int definition, int effect) key = particleWarmupQueue[particleWarmupCursor++];
                DPT_ScatterProfile.ParticleSettings settings = EffectSettings(key);
                if (!ValidEffect(settings) || BudgetShare(key.definition, key.effect) <= 0 ||
                    particleGroups.ContainsKey(key) || particleFailures.ContainsKey(key))
                {
                    continue;
                }

                if (!DPT_RuntimeWarmupBudget.TryAcquire()) { particleWarmupCursor--; return; }
                ParticleGroup group = CreateParticleGroup(key, settings, BudgetShare(key.definition, key.effect));
                if (group != null)
                {
                    try { group.pool.PrimeNativeSimulation(); }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception, this);
                    }
                }
                break;
            }
        }

        private ParticleGroup CreateParticleGroup((int definition, int effect) key, DPT_ScatterProfile.ParticleSettings settings, int share)
        {
            try
            {
                var group = new ParticleGroup
                {
                    pool = new DPT_ParticleEffectPool(settings.preset, settings.prefab, transform, share),
                    random = GroupSeed(key)
                };
                particleGroups.Add(key, group);
                return group;
            }
            catch (Exception exception)
            {
                particleFailures[key] = (settings.preset, settings.prefab);
                Debug.LogException(exception, this);
                return null;
            }
        }

        internal void UpdateParticleEffects(float delta, Camera camera)
        {
            Array.Clear(particleFrames, 0, particleFrames.Length);
            if (profile == null || !isActiveAndEnabled || (!Application.isPlaying && (!editorPreview || EditorPreviewHidden))) { ReleaseParticles(); return; }
            bool playing = Application.isPlaying;
            if (playing && PlacementPending)
            {
                CancelWork(particleIndexWork);
                foreach (var group in particleGroups.Values) group.pool.SetIdle(true);
                return;
            }
            if (particleWarmupWasPlaying != playing)
            {
                particleWarmupQueueDirty = true;
            }

            particleWarmupWasPlaying = playing;
            DPT_PlayerSurfaceEffects.PrepareMovement();
            particleLiveDensities.Clear();
            int settingsHash = ParticleSettingsHash();
            if (particleCachedProfile != profile || particleCachedRevision != particlePlacementRevision || particleSettingsHash != settingsHash || particleCachedTileCount != tiles.Count)
            {
                if (playing)
                {
                    if (particleIndexWork != null && particleIndexWork.settingsHash != settingsHash) CancelWork(particleIndexWork);
                    particleIndexWork ??= QueueRuntimeWork(RuntimeWorkKind.Particles, ParticleIndexRoutine(), settingsHash: settingsHash);
                    foreach (var group in particleGroups.Values) group.pool.SetIdle(true);
                    return;
                }
                particleSettingsHash = settingsHash;
                particleBudgetShares.Clear();
                CacheParticleAnchors();
                particleWarmupQueueDirty = true;
            }
            RefreshParticleBudgets();

            particleDeadGroups.Clear();
            foreach (KeyValuePair<(int definition, int effect), ParticleGroup> entry in particleGroups)
            {
                ParticleGroup group = entry.Value;
                DPT_ScatterProfile.ScatterDefinition definition = ParticleDefinitionAt(entry.Key.definition);
                DPT_ScatterProfile.ParticleSettings settings = definition?.GetParticleEffect(entry.Key.effect);
                if (definition == null || !definition.HasParticles ||
                    !group.pool.IsValid || !ValidEffect(settings) ||
                    (!playing && (settings.trigger == DPT_ScatterProfile.ParticleTrigger.PlayerMovement || !settings.previewInEditor)) ||
                    !group.pool.Matches(settings.preset, settings.prefab))
                {
                    particleDeadGroups.Add(entry.Key);
                }
                else { group.Reset(); group.pool.SetBudget(BudgetShare(entry.Key.definition, entry.Key.effect)); }
            }
            foreach ((int definition, int effect) key in particleDeadGroups) { particleGroups[key].pool.Dispose(); particleGroups.Remove(key); }
            if (particleDeadGroups.Count > 0)
            {
                particleWarmupQueueDirty = true;
            }

            if (particleWarmupQueueDirty)
            {
                RebuildParticleWarmupQueue(playing);
            }

            PrewarmNextParticleEffect();
#if UNITY_EDITOR
            if (!playing && particleWarmupCursor < particleWarmupQueue.Count)
            {
                UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
            }
#endif

            if (camera != null)
            {
                Vector3 cameraPosition = camera.transform.position;
                foreach (ParticleTile cached in particleTiles)
                {
                    Tile tile = cached.tile;
                    if (tile.source == null || tile.mesh == null || tile.renderer == null || !tile.source.gameObject.activeInHierarchy || !tile.renderer.enabled ||
                        !IsSourceInCameraStage(tile.source.gameObject, camera))
                    {
                        continue;
                    }

                    Transform sourceTransform = tile.source.transform;
                    Matrix4x4 sourceMatrix = sourceTransform.localToWorldMatrix;
                    cached.sourceMatrix = sourceMatrix;
                    if (cached.influenceResults.Count > 0)
                    {
                        cached.influenceResults.Clear();
                    }

                    Material terrainMaterial = tile.renderer.sharedMaterial;
                    float uniformScale = UniformScale(sourceMatrix);
                    float uniformScaleSqr = uniformScale * uniformScale;
                    Vector3 localCamera = uniformScale > 0f ? sourceTransform.worldToLocalMatrix.MultiplyPoint3x4(cameraPosition) : default;
                    foreach (KeyValuePair<int, List<ParticleCell>> definitionCells in cached.cells)
                    {
                        int definitionIndex = definitionCells.Key;
                        DPT_ScatterProfile.ScatterDefinition definition = ParticleDefinitionAt(definitionIndex);
                        if (definition == null)
                        {
                            continue;
                        }

                        float broadRange = FillParticleFrames(definitionIndex, definition, playing, out int frameCount);
                        if (broadRange <= 0)
                        {
                            continue;
                        }

                        float broadRangeSqr = broadRange * broadRange;
                        if (OutsideRange(cached.emissionBounds[definitionIndex], sourceMatrix, localCamera, uniformScale, cameraPosition, broadRangeSqr))
                        {
                            continue;
                        }
                        foreach (ParticleCell cell in definitionCells.Value)
                        {
                            if (OutsideRange(cell.emissions, sourceMatrix, localCamera, uniformScale, cameraPosition, broadRangeSqr))
                            {
                                continue;
                            }

                            Bounds worldRoots = default;
                            bool rootsComputed = false;
                            int effectCount = Mathf.Min(frameCount, cell.indices.Length);
                            for (int effectIndex = 0; effectIndex < effectCount; effectIndex++)
                            {
                                List<int> indices = cell.indices[effectIndex];
                                if (indices == null)
                                {
                                    continue;
                                }

                                ref ParticleEffectFrame frame = ref particleFrames[effectIndex];
                                if (!frame.active)
                                {
                                    continue;
                                }

                                if (OutsideRange(cell.effectEmissions[effectIndex], sourceMatrix, localCamera, uniformScale, cameraPosition, frame.rangeSqr))
                                {
                                    continue;
                                }

                                bool movementTriggered = frame.movementTriggered;
                                if (movementTriggered)
                                {
                                    if (frame.movementState == 0)
                                    {
                                        bool nearby = cached.rootBounds.TryGetValue(definitionIndex, out Bounds definitionRoots) &&
                                            DPT_PlayerSurfaceEffects.MovementIntersectsPrepared(TransformBounds(definitionRoots, sourceMatrix), frame.minimumSpeed);
                                        frame.movementState = nearby ? 2 : 1;
                                    }
                                    if (frame.movementState == 1)
                                    {
                                        continue;
                                    }

                                    if (!rootsComputed) { worldRoots = TransformBounds(cell.roots, sourceMatrix); rootsComputed = true; }
                                    if (!DPT_PlayerSurfaceEffects.MovementIntersectsPrepared(worldRoots, frame.minimumSpeed))
                                    {
                                        continue;
                                    }
                                }
                                ParticleAnchor[] anchors = cell.anchors[effectIndex];
                                ParticleGroup group = frame.group;
                                float rangeSqr = frame.rangeSqr;
                                int maximum = frame.maximum;
                                for (int n = 0; n < indices.Count; n++)
                                {
                                    int index = indices[n];
                                    ref readonly ParticleAnchor anchor = ref anchors[index];
                                    if (uniformScale > 0f && (anchor.emission - localCamera).sqrMagnitude * uniformScaleSqr > rangeSqr)
                                    {
                                        continue;
                                    }

                                    Vector3 position = sourceMatrix.MultiplyPoint3x4(anchor.emission);
                                    float distanceSqr = (position - cameraPosition).sqrMagnitude;
                                    if (distanceSqr > rangeSqr)
                                    {
                                        continue;
                                    }

                                    float weight = 1f;
                                    if (!anchor.staticScatter && !particleLiveDensities.TryGetValue((terrainMaterial, anchor.biome), out weight))
                                    {
                                        weight = LiveScatterDensity(terrainMaterial, anchor.biome);
                                        particleLiveDensities.Add((terrainMaterial, anchor.biome), weight);
                                    }
                                    if (weight <= 0)
                                    {
                                        continue;
                                    }

                                    if (movementTriggered)
                                    {
                                        float influence;
                                        if (frame.shareInfluence)
                                        {
                                            (Vector3 root, Vector3 up, float speed) influenceKey = (anchor.root, anchor.up, speed: frame.minimumSpeed);
                                            if (!cached.influenceResults.TryGetValue(influenceKey, out influence))
                                            {
                                                influence = DPT_PlayerSurfaceEffects.MovementInfluencePrepared(
                                                    sourceMatrix.MultiplyPoint3x4(anchor.root), sourceMatrix.MultiplyVector(anchor.up), frame.minimumSpeed);
                                                cached.influenceResults.Add(influenceKey, influence);
                                            }
                                        }
                                        else
                                        {
                                            influence = DPT_PlayerSurfaceEffects.MovementInfluencePrepared(
                                                sourceMatrix.MultiplyPoint3x4(anchor.root), sourceMatrix.MultiplyVector(anchor.up), frame.minimumSpeed);
                                        }

                                        weight *= influence;
                                        if (weight <= 0)
                                        {
                                            continue;
                                        }
                                    }
                                    if (group == null)
                                    {
                                        if (playing)
                                        {
                                            break;
                                        }

                                        group = CreateParticleGroup((definitionIndex, effectIndex), frame.settings, frame.share);
                                        if (group == null) { frame.active = false; break; }
                                        frame.group = group;
                                    }
                                    float u = Mathf.Max(1e-7f, anchor.selectionHash / (float)uint.MaxValue);
                                    float priority = Mathf.Log(u) / Mathf.Max(.0001f, weight);
                                    group.Offer(new ParticlePoint(cached, anchors, index, position, weight), priority, maximum);
                                }
                            }
                        }
                    }
                }
            }

            particleLiveCounts.Clear();
            foreach (KeyValuePair<(int definition, int effect), ParticleGroup> entry in particleGroups)
            {
                entry.Value.pool.RefreshCounts();
                int live = entry.Value.pool.CachedParticleCount;
                entry.Value.live = live;
                particleLiveCounts.TryGetValue(entry.Key.definition, out int shared);
                particleLiveCounts[entry.Key.definition] = shared + live;
            }
            bool animating = false;
            foreach (KeyValuePair<(int definition, int effect), ParticleGroup> entry in particleGroups)
            {
                ParticleGroup group = entry.Value; DPT_ScatterProfile.ParticleSettings settings = EffectSettings(entry.Key);
                group.pool.SetNoiseQuality(settings.noiseQuality);
                group.pool.SetColors(settings.colorMode, settings.color, settings.color2);
                group.cumulativeWeights.Clear();
                float total = 0;
                for (int p = 0; p < group.points.Count; p++) { total += group.points[p].weight; group.cumulativeWeights.Add(total); }
                bool movementTriggered = settings.trigger == DPT_ScatterProfile.ParticleTrigger.PlayerMovement;
                if (total <= 0 || delta <= 0)
                {
                    if (!movementTriggered)
                    {
                        group.carry = 0;
                    }

                    if (total <= 0)
                    {
                        group.idle += delta;
                        if (!movementTriggered || group.idle >= MovementRestartGrace)
                        {
                            group.wasInfluenced = false;
                        }
                    }
                }
                else
                {
                    group.idle = 0;
                    if (movementTriggered && !group.wasInfluenced && settings.ratePerEmitter > 0)
                    {
                        group.carry = Math.Max(group.carry, 1d);
                    }

                    group.wasInfluenced = true;
                    group.carry += Math.Max(0, settings.ratePerEmitter) * total * delta;
                    int count = (int)Math.Min(group.carry, 256d); group.carry -= Math.Floor(group.carry);
                    if (count > 0)
                    {
                        bool customPreset = settings.preset == DPT_ParticlePreset.Custom;
                        Quaternion customRotation = Quaternion.Euler(settings.rotation);
                        Quaternion presetOffset = customRotation;
                        if (!customPreset)
                        {
                            Vector3 angles = settings.rotation;
                            if (Mathf.Abs(Mathf.DeltaAngle(angles.x, -90f)) < .001f && Mathf.Abs(Mathf.DeltaAngle(angles.y, 0f)) < .001f &&
                                Mathf.Abs(Mathf.DeltaAngle(angles.z, 0f)) < .001f)
                            {
                                presetOffset = Quaternion.identity;
                            }
                        }
                        int sharedLimit = Mathf.Max(1, ParticleDefinitionAt(entry.Key.definition).sharedParticleLimit);
                        int effectLimit = BudgetShare(entry.Key.definition, entry.Key.effect);
                        particleLiveCounts.TryGetValue(entry.Key.definition, out int liveShared);
                        for (int i = 0; i < count; i++)
                        {
                            int available = Mathf.Min(effectLimit - group.live, sharedLimit - liveShared);
                            if (available <= 0)
                            {
                                break;
                            }

                            float choice = DPT_ScatterSampling.Random01(ref group.random) * total;
                            int low = 0, high = group.points.Count - 1;
                            while (low < high)
                            {
                                int middle = (low + high) / 2; if (choice <= group.cumulativeWeights[middle])
                                {
                                    high = middle;
                                }
                                else
                                {
                                    low = middle + 1;
                                }
                            }
                            ParticlePoint selected = group.points[low];
                            Matrix4x4 matrix = selected.tile.sourceMatrix * selected.anchors[selected.index].local;
                            Quaternion emissionRotation;
                            if (customPreset)
                            {
                                emissionRotation = matrix.rotation * customRotation;
                            }
                            else
                            {
                                Vector3 surfaceUp = matrix.MultiplyVector(Vector3.up);
                                if (surfaceUp.sqrMagnitude < .000001f)
                                {
                                    surfaceUp = Vector3.up;
                                }

                                emissionRotation = Quaternion.FromToRotation(Vector3.forward, surfaceUp.normalized) * presetOffset;
                            }
                            int emitted = group.pool.Emit(selected.position, emissionRotation, matrix.lossyScale, available);
                            group.live += emitted; liveShared += emitted;
                        }
                        particleLiveCounts[entry.Key.definition] = liveShared;
                    }
                }
                if (group.live > 0 || (total > 0 && settings.ratePerEmitter > 0))
                {
                    animating = true;
                }

                if (!playing && delta > 0 && group.pool.CachedParticleCount > 0)
                {
                    group.pool.SimulatePreview(delta);
                }
            }
#if UNITY_EDITOR
            if (!playing && animating)
            {
                UnityEditor.SceneView.RepaintAll();
                UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
            }
#endif
        }
    }
}
