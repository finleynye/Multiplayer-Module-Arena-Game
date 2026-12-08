using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DPT.Vertex3DTerrain
{
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("DPT/Biome Scatter")]
    public partial class DPT_ScatterRenderer : MonoBehaviour
    {
        private readonly struct AudioAnchor
        {
            internal readonly Vector3 root, position, up;
            internal readonly int biome, key;
            internal readonly bool fixedDensity;
            internal AudioAnchor(Matrix4x4 matrix, Batch batch, Vector3 offset, int key)
            {
                root = matrix.MultiplyPoint3x4(Vector3.zero); position = matrix.MultiplyPoint3x4(offset); up = matrix.MultiplyVector(Vector3.up);
                biome = batch.biomeID; fixedDensity = batch.staticScatter; this.key = key;
            }
        }
        private sealed class AudioCell
        {
            internal Tile tile;
            internal Bounds bounds;
            internal Bounds roots;
            internal readonly List<AudioAnchor> anchors = new();
            internal int seen;
        }
        private sealed class AudioTile
        {
            internal Tile tile;
            internal Bounds bounds;
            internal readonly List<AudioCell> cells = new();
        }
        private readonly struct AudioCandidate
        {
            internal readonly int key;
            internal readonly Vector3 position;
            internal readonly float weight, score;
            internal AudioCandidate(int key, Vector3 position, float weight, float score)
            { this.key = key; this.position = position; this.weight = weight; this.score = score; }
        }
        private sealed class AudioGroup
        {
            internal readonly List<AudioCell> cells = new();
            internal readonly List<AudioTile> tiles = new();
            internal readonly List<AudioCandidate> selected = new();
            internal DPT_SurfaceAudioPool pool;
            internal double nextTrigger;
            internal DPT_ScatterProfile.ParticleTrigger trigger;
            internal void Offer(AudioCandidate candidate, int limit)
            {
                int index = 0;
                while (index < selected.Count && (selected[index].score < candidate.score ||
                    (selected[index].score == candidate.score && selected[index].key < candidate.key)))
                {
                    index++;
                }

                if (index >= limit)
                {
                    return;
                }

                selected.Insert(index, candidate); if (selected.Count > limit)
                {
                    selected.RemoveAt(limit);
                }
            }
        }
        private readonly Dictionary<int, AudioGroup> audioGroups = new();
        private readonly List<int> audioWarmupGroups = new();
        private readonly List<AudioClip> audioWarmupClips = new();
        private readonly HashSet<AudioClip> audioWarmupSeen = new();
        private int audioWarmupGroupCursor, audioWarmupClipCursor, audioWarmupLastFrame = -1;
        private readonly List<int> audioDeadGroups = new();
        private readonly Dictionary<(Material material, int biome), float> audioLiveDensities = new(DensityKeyComparer.Instance);
        private DPT_ScatterProfile audioProfile;
        private int audioPlacementRevision = -1, audioHash, audioTileCount;
        private AudioListener audioListener;
        private double nextAudioListenerSearch;
        public int AudioSourceCount { get { int count = 0; foreach (AudioGroup group in audioGroups.Values) { count += group.pool.SourceCount; } return count; } }
        public int PlayingAudioCount { get { int count = 0; foreach (AudioGroup group in audioGroups.Values) { count += group.pool.PlayingCount; } return count; } }
        private void ReleaseAudio()
        {
            foreach (AudioGroup group in audioGroups.Values)
            {
                group.pool.Dispose();
            }

            audioGroups.Clear();
            audioProfile = null; audioPlacementRevision = -1;
            audioWarmupGroups.Clear(); audioWarmupClips.Clear(); audioWarmupSeen.Clear(); audioWarmupLastFrame = -1;
        }
        private int AudioHash()
        {
            int hash = profile.maximumAudioSources;
            foreach (DPT_ScatterProfile.ScatterDefinition definition in profile.scatterDefinitions)
            {
                DPT_ScatterProfile.AudioSettings audio = definition?.audio; DPT_SurfaceAudioSettings sound = audio?.sound;
                if (sound == null)
                {
                    continue;
                }

                hash = HashCode.Combine(hash, sound.enabled, sound.volume, sound.pitch, sound.minimumDistance, sound.maximumDistance);
                hash = HashCode.Combine(hash, audio.trigger, audio.emitterFraction, audio.maximumSources, audio.minimumMovementSpeed, audio.cooldown, audio.offset);
                if (sound.clips != null)
                {
                    foreach (AudioClip clip in sound.clips)
                    {
                        hash = HashCode.Combine(hash, clip != null ? clip.GetHashCode() : 0);
                    }
                }
            }
            return hash;
        }
        private void CacheAudio()
        { RunToCompletion(AudioIndexRoutine()); }
        private IEnumerator<object> AudioIndexRoutine()
        {
            int workCursor = 0;
            if (audioProfile != profile)
            {
                ReleaseAudio();
            }

            audioWarmupGroups.Clear(); audioWarmupClips.Clear(); audioWarmupSeen.Clear();
            audioWarmupGroupCursor = audioWarmupClipCursor = 0;
            audioDeadGroups.Clear(); audioDeadGroups.AddRange(audioGroups.Keys);
            int enabledGroups = 0;
            foreach (DPT_ScatterProfile.ScatterDefinition definition in profile.scatterDefinitions)
            {
                if (definition?.audio?.sound?.HasClips == true)
                {
                    enabledGroups++;
                }
            }

            int budget = Mathf.Clamp(profile.maximumAudioSources, 1, 128), active = 0;
            for (int index = 0; index < profile.scatterDefinitions.Count; index++)
            {
                DPT_ScatterProfile.AudioSettings settings = profile.scatterDefinitions[index]?.audio;
                if (settings?.sound?.HasClips != true)
                {
                    continue;
                }

                audioWarmupGroups.Add(index);
                foreach (AudioClip clip in settings.sound.clips)
                {
                    if (clip != null && audioWarmupSeen.Add(clip))
                    {
                        audioWarmupClips.Add(clip);
                    }
                }

                int share = (budget / enabledGroups) + (active++ < budget % enabledGroups ? 1 : 0);
                int limit = Mathf.Min(share, Mathf.Clamp(settings.maximumSources, 1, 32));
                if (!audioGroups.TryGetValue(index, out AudioGroup group))
                {
                    audioGroups[index] = group = new AudioGroup { pool = new DPT_SurfaceAudioPool(transform, limit), trigger = settings.trigger };
                }
                else
                {
                    group.pool.SetLimit(limit);
                    if (group.trigger != settings.trigger) { group.pool.Stop(); group.nextTrigger = 0; group.trigger = settings.trigger; }
                }
                group.cells.Clear(); group.tiles.Clear(); group.selected.Clear(); _ = audioDeadGroups.Remove(index);
            }
            foreach (int index in audioDeadGroups) { audioGroups[index].pool.Dispose(); _ = audioGroups.Remove(index); }
            Dictionary<(Tile tile, int definition, Vector3Int cell), AudioCell> cells = new();
            Dictionary<(Tile tile, int definition), AudioTile> audioTiles = new();
            int key = 0; uint random = unchecked((uint)profile.seed + 35791);
            foreach (Tile tile in tiles)
            {
                Matrix4x4 inverse = tile.matrix.inverse;
                foreach (Batch batch in tile.batches)
                {
                    if (!audioGroups.TryGetValue(batch.definitionIndex, out AudioGroup group))
                    {
                        continue;
                    }

                    DPT_ScatterProfile.AudioSettings settings = ParticleDefinitionAt(batch.definitionIndex)?.audio;
                    if (settings == null)
                    {
                        continue;
                    }

                    foreach (Matrix4x4 matrix in batch.matrices)
                    {
                        if (YieldRuntimeWork(++workCursor))
                        {
                            yield return null;
                        }

                        int anchorKey = key++;
                        if (DPT_ScatterSampling.Random01(ref random) >= Mathf.Clamp01(settings.emitterFraction))
                        {
                            continue;
                        }

                        AudioAnchor anchor = new(inverse * matrix, batch, settings.offset, anchorKey);
                        float size = Mathf.Max(.5f, profile.cellSize);
                        Vector3Int coordinate = new(Mathf.FloorToInt(anchor.root.x / size), Mathf.FloorToInt(anchor.root.y / size), Mathf.FloorToInt(anchor.root.z / size));
                        (Tile tile, int definitionIndex, Vector3Int coordinate) cellKey = (tile, batch.definitionIndex, coordinate);
                        if (!cells.TryGetValue(cellKey, out AudioCell cell))
                        { cell = new AudioCell { tile = tile, bounds = new Bounds(anchor.position, Vector3.zero), roots = new Bounds(anchor.root, Vector3.zero) }; cells.Add(cellKey, cell); group.cells.Add(cell); }
                        var tileKey = (tile, batch.definitionIndex);
                        if (!audioTiles.TryGetValue(tileKey, out AudioTile audioTile))
                        {
                            audioTiles.Add(tileKey, audioTile = new AudioTile { tile = tile, bounds = new Bounds(anchor.position, Vector3.zero) });
                            group.tiles.Add(audioTile);
                        }
                        if (cell.seen == 0) audioTile.cells.Add(cell);
                        audioTile.bounds.Encapsulate(anchor.position);
                        cell.bounds.Encapsulate(anchor.position); cell.roots.Encapsulate(anchor.root); cell.seen++;
                        int capacity = Mathf.Clamp(settings.maximumSources, 1, 32);
                        if (cell.anchors.Count < capacity)
                        {
                            cell.anchors.Add(anchor);
                        }
                        else
                        {
                            int replacement = (int)(DPT_ScatterSampling.Random01(ref random) * cell.seen);
                            if (replacement < capacity)
                            {
                                cell.anchors[replacement] = anchor;
                            }
                        }
                    }
                }
            }
            audioProfile = profile; audioPlacementRevision = particlePlacementRevision; audioTileCount = tiles.Count;
        }
        private void PrewarmAudio()
        {
            if (audioWarmupClipCursor >= audioWarmupClips.Count && audioWarmupGroupCursor >= audioWarmupGroups.Count)
            {
                return;
            }

            if (audioWarmupLastFrame == Time.frameCount || !DPT_RuntimeWarmupBudget.TryAcquire())
            {
                return;
            }

            audioWarmupLastFrame = Time.frameCount;
            if (audioWarmupClipCursor < audioWarmupClips.Count)
            {
                DPT_SurfaceAudioPool.PreloadClip(audioWarmupClips[audioWarmupClipCursor++]); return;
            }
            while (audioWarmupGroupCursor < audioWarmupGroups.Count)
            {
                if (audioGroups.TryGetValue(audioWarmupGroups[audioWarmupGroupCursor], out AudioGroup group) && group.pool.PrewarmNextVoice())
                {
                    return;
                }

                audioWarmupGroupCursor++;
            }
        }
        private void TickAudio()
        {
            if (!Application.isPlaying || profile == null || !isActiveAndEnabled) { ReleaseAudio(); return; }
            if (audioListener == null || !audioListener.isActiveAndEnabled)
            {
                if (Time.realtimeSinceStartupAsDouble >= nextAudioListenerSearch)
                {
                    audioListener = null;
#if UNITY_6000_5_OR_NEWER
                    AudioListener[] listeners = FindObjectsByType<AudioListener>();
#else
                    var listeners = FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
#endif
                    foreach (AudioListener listener in listeners)
                    {
                        if (listener.isActiveAndEnabled) { audioListener = listener; break; }
                    }

                    nextAudioListenerSearch = Time.realtimeSinceStartupAsDouble + 1;
                }
            }
            UpdateAudioEffects(audioListener != null && audioListener.isActiveAndEnabled ? audioListener.transform.position : null,
                Time.timeAsDouble);
        }
        internal void UpdateAudioEffects(Vector3? listenerPosition, double now)
        {
            if (profile == null || !isActiveAndEnabled || !Application.isPlaying) { ReleaseAudio(); return; }
            int hash = AudioHash();
            if (audioProfile != profile || audioPlacementRevision != particlePlacementRevision || audioTileCount != tiles.Count || audioHash != hash)
            {
                if (PlacementPending)
                {
                    CancelWork(audioIndexWork);
                    foreach (AudioGroup group in audioGroups.Values)
                    {
                        group.pool.Stop();
                    }

                    return;
                }
                if (audioIndexWork != null && audioIndexWork.settingsHash != hash)
                {
                    CancelWork(audioIndexWork);
                }

                audioIndexWork ??= QueueRuntimeWork(RuntimeWorkKind.Audio, AudioIndexRoutine(), settingsHash: hash);
                return;
            }
            if (PlacementPending || audioIndexWork != null || audioGroups.Count == 0)
            {
                return;
            }

            PrewarmAudio();
            audioLiveDensities.Clear();
            DPT_PlayerSurfaceEffects.PrepareMovement();
            foreach (KeyValuePair<int, AudioGroup> entry in audioGroups)
            {
                AudioGroup group = entry.Value; DPT_ScatterProfile.ScatterDefinition definition = ParticleDefinitionAt(entry.Key); if (definition == null)
                {
                    continue;
                }

                DPT_ScatterProfile.AudioSettings audio = definition.audio; DPT_SurfaceAudioSettings sound = audio.sound;
                group.selected.Clear(); group.pool.BeginLoops();
                float range = Mathf.Max(.01f, sound.maximumDistance), rangeSqr = range * range;
                bool movementTriggered = audio.trigger == DPT_ScatterProfile.ParticleTrigger.PlayerMovement;
                if (listenerPosition.HasValue && (!movementTriggered || DPT_PlayerSurfaceEffects.MovementActivePrepared(audio.minimumMovementSpeed)))
                {
                    foreach (AudioTile audioTile in group.tiles)
                    {
                        Tile tile = audioTile.tile;
                        if (tile.source == null || tile.renderer == null || !tile.source.gameObject.activeInHierarchy || !tile.renderer.enabled)
                        {
                            continue;
                        }

                        Matrix4x4 source = tile.source.transform.localToWorldMatrix;
                        if (TransformBounds(audioTile.bounds, source).SqrDistance(listenerPosition.Value) > rangeSqr) continue;
                        Material material = tile.renderer.sharedMaterial;
                        foreach (AudioCell cell in audioTile.cells)
                        {
                            if (TransformBounds(cell.bounds, source).SqrDistance(listenerPosition.Value) > rangeSqr)
                            {
                                continue;
                            }

                            if (movementTriggered && !DPT_PlayerSurfaceEffects.MovementIntersectsPrepared(TransformBounds(cell.roots, source), audio.minimumMovementSpeed))
                            {
                                continue;
                            }

                            foreach (AudioAnchor anchor in cell.anchors)
                            {
                                Vector3 position = source.MultiplyPoint3x4(anchor.position);
                                float distance = (position - listenerPosition.Value).sqrMagnitude; if (distance > rangeSqr)
                                {
                                    continue;
                                }

                                float weight = 1;
                                if (!anchor.fixedDensity)
                                {
                                    (Material material, int biome) densityKey = (material, anchor.biome);
                                    if (!audioLiveDensities.TryGetValue(densityKey, out weight))
                                    {
                                        audioLiveDensities[densityKey] = weight = LiveScatterDensity(material, anchor.biome);
                                    }
                                }
                                if (audio.trigger == DPT_ScatterProfile.ParticleTrigger.PlayerMovement)
                                {
                                    weight *= DPT_PlayerSurfaceEffects.MovementInfluencePrepared(source.MultiplyPoint3x4(anchor.root), source.MultiplyVector(anchor.up), audio.minimumMovementSpeed);
                                }

                                if (weight <= 0)
                                {
                                    continue;
                                }

                                group.Offer(new AudioCandidate(anchor.key, position, weight, distance / Mathf.Max(.001f, weight)), Mathf.Clamp(audio.maximumSources, 1, 32));
                            }
                        }
                    }
                }

                if (group.trigger == DPT_ScatterProfile.ParticleTrigger.Continuous)
                {
                    foreach (AudioCandidate candidate in group.selected)
                    {
                        group.pool.Loop(candidate.key, candidate.position, sound, candidate.weight);
                    }

                    group.pool.EndLoops();
                }
                else if (!listenerPosition.HasValue)
                {
                    group.pool.Stop();
                }
                else if (group.selected.Count > 0 && now >= group.nextTrigger)
                {
                    AudioCandidate candidate = group.selected[0];
                    if (group.pool.Play(candidate.position, sound, candidate.weight))
                    {
                        group.nextTrigger = now + Mathf.Max(.05f, audio.cooldown);
                    }
                }
            }
        }

        [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
        public enum UpMode { WorldUp, RootUp, Radial }
        public DPT_ScatterProfile profile;
        [Tooltip("Search this hierarchy for TerrainAtlas MeshFilters. Defaults to this object.")]
        public Transform terrainRoot;
        [Tooltip("Optional explicit sources, replacing hierarchy discovery. Use LOD0 only.")]
        public MeshFilter[] sources = Array.Empty<MeshFilter>();
        public UpMode slopeUp;
        [Tooltip("Up/centre reference for RootUp or Radial. Defaults to terrain root.")]
        public Transform upReference;
        [Tooltip("Show scatter meshes and enabled particle previews outside Play mode. Does not affect runtime rendering.")]
        public bool editorPreview;
        [Tooltip("Continuously refresh the Scene view for wind or animated scatter materials. Disable for a static preview.")]
        public bool animateEditorPreview = true;
        [Tooltip("Keep the current scatter placement during a terrain tool operation, then update affected sources when the operation finishes.")]
        public bool updateAfterStroke = true;
        [HideInInspector]
        public bool disableWhileBrushing;
#if UNITY_EDITOR
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
        public static Func<bool> EditorStrokeActive;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
        public static Func<bool> EditorToolSelected;
#endif
        private static bool IsEditorStrokeActive =>
#if UNITY_EDITOR
                !Application.isPlaying && EditorStrokeActive?.Invoke() == true;
#else
                false;
#endif

        [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
        public bool EditorPreviewHidden =>
#if UNITY_EDITOR
                !Application.isPlaying && !editorPreview;
#else
                false;
#endif

        private bool EditorPlacementPaused => EditorPreviewHidden || (updateAfterStroke && IsEditorStrokeActive);
        private bool deferredGpuReset;
        private double nextEditorBuild;
        public ShadowCastingMode shadows = ShadowCastingMode.On;
        [Tooltip("Periodically search for newly added sources during play. Disabled by default; call RefreshSources after changes to nested terrain hierarchies or LOD membership. Direct child changes refresh automatically.")]
        public bool autoDiscoverSources;
        public bool receiveShadows = true;

#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        public static event Action PreviewChanged;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static event Action<Mesh> MeshChanged;
        public static void NotifyMeshChanged(Mesh mesh = null)
        {
            InvalidateCustomMeshes(mesh);
            MeshChanged?.Invoke(mesh);
        }

        private sealed class Batch
        {
            internal Vector3Int cell;
            internal DPT_ScatterProfile.Variant variant;
            internal Material material;
            internal Matrix4x4[] matrices;
            internal Bounds bounds;
            internal bool windEnabled;
            internal int definitionIndex;
            internal bool staticScatter;
            internal int biomeID;
            internal MaterialPropertyBlock nearProperties, farProperties;
            internal float[] shrinkVisibility;
            internal float shrinkDensity, shrinkRange;
        }

        private readonly struct PendingInstance
        {
            internal readonly int triangle, definition;
            internal readonly Vector3Int cell;
            internal readonly DPT_ScatterProfile.Variant variant;
            internal readonly Material material;
            internal readonly bool windEnabled;
            internal readonly int biomeID;
            internal readonly Matrix4x4 matrix;

            internal PendingInstance(
                Vector3Int cell,
                DPT_ScatterProfile.Variant variant,
                Material material,
                bool windEnabled,
                int biomeID,
                Matrix4x4 matrix, int triangle, int definition)
            {
                this.triangle = triangle; this.definition = definition;
                this.cell = cell;
                this.variant = variant;
                this.material = material;
                this.windEnabled = windEnabled;
                this.biomeID = biomeID;
                this.matrix = matrix;
            }
        }

        private sealed class Tile
        {
            internal MeshFilter source;
            internal RuntimeWork placementWork, gpuWork;
            internal MeshRenderer renderer;
            internal Mesh mesh;
            internal Matrix4x4 matrix;
            internal int vertices, materialHash;
            internal uint indices;
            internal double dirtySince = -1;
            internal List<Batch> batches = new();
            internal List<Batch> meshBatches = new();
            internal Bounds bounds;
            internal bool forceFull = true, partialEligible, spacingActive;
            internal Vector3[] previousVertices, previousNormals;
            internal Color32[] previousColors;
            internal List<Vector4> previousUV;
            internal int[] previousTriangles, attemptsPerTriangle;
            internal double[] requestedPerTriangle;
            internal List<PendingInstance> placements, spacingPlacements;
            internal DPT_TerrainSurfaceData surfaceData;
            internal List<GpuGroup> gpuGroups;
            internal HashSet<Batch> gpuBatches;
            internal Matrix4x4 referenceRelative, rootRelative;
            internal List<Material> gpuMotionMaterials;
            internal bool gpuSourceCached, gpuPreviousCached;
            internal Matrix4x4 gpuSourceMatrix, gpuSourceInverse, gpuPreviousMatrix, gpuPreviousInverse;
            internal float gpuSourceScale;
            internal bool gpuLoadView;
            internal Vector3 gpuLoadPosition;

            internal Tile CopyPlacementState()
            {
                Tile copy = (Tile)MemberwiseClone();
                copy.batches = new(batches);
                copy.meshBatches = new(meshBatches);
                copy.spacingPlacements = spacingPlacements != null ? new(spacingPlacements) : null;
                copy.placementWork = null; copy.gpuWork = null;
                copy.gpuGroups = null; copy.gpuBatches = null; copy.gpuMotionMaterials = null;
                return copy;
            }

            internal void CommitPlacement(Tile copy)
            {
                mesh = copy.mesh; matrix = copy.matrix; vertices = copy.vertices; indices = copy.indices;
                materialHash = copy.materialHash; bounds = copy.bounds; batches = copy.batches;
                meshBatches = copy.meshBatches;
                forceFull = copy.forceFull; partialEligible = copy.partialEligible;
                previousVertices = copy.previousVertices; previousNormals = copy.previousNormals;
                previousColors = copy.previousColors; previousUV = copy.previousUV;
                previousTriangles = copy.previousTriangles; attemptsPerTriangle = copy.attemptsPerTriangle;
                requestedPerTriangle = copy.requestedPerTriangle; placements = copy.placements;
                spacingPlacements = copy.spacingPlacements; surfaceData = copy.surfaceData;
                referenceRelative = copy.referenceRelative; rootRelative = copy.rootRelative;
            }
        }
        private readonly List<Tile> tiles = new();
        private readonly Dictionary<MeshFilter, Tile> tilesBySource = new();
        private readonly Dictionary<DPT_ScatterProfile.Variant, int> variantSignatures = new();
        private readonly Plane[] planes = new Plane[6];
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly Plane[] sharedFrustumPlanes = new Plane[6];
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static Matrix4x4 sharedFrustumMatrix;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static bool sharedFrustumReady;

        private static void PrepareFrustum(Camera camera, Plane[] output)
        {
            Matrix4x4 matrix = camera.projectionMatrix * camera.worldToCameraMatrix;
            if (!sharedFrustumReady || !sharedFrustumMatrix.Equals(matrix))
            {
                GeometryUtility.CalculateFrustumPlanes(matrix, sharedFrustumPlanes);
                sharedFrustumMatrix = matrix; sharedFrustumReady = true;
            }
            Array.Copy(sharedFrustumPlanes, output, 6);
        }

        private readonly Dictionary<(DPT_ScatterProfile.Variant, bool, int), (Mesh near, Mesh far, int submesh)> drawMeshes = new();
        private readonly Dictionary<(Material, int), float> drawDensities = new();
        private MaterialPropertyBlock staticScatterProperties;
        private readonly Dictionary<Material, int> tickMaterialHashes = new();
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly HashSet<DPT_ScatterRenderer> s_ActiveRenderers = new();
        private double nextDiscovery;
        private readonly List<MeshFilter> discoverySources = new();
        private readonly List<LODGroup> discoveryLODs = new();
        private readonly HashSet<Renderer> discoveryExcluded = new();
        private readonly HashSet<MeshFilter> discoveryAlive = new();
        private Transform discoveryRoot;
        private MeshFilter[] discoveryExplicitSources;
        public void RefreshSources()
        {
            nextDiscovery = 0;
        }

        private void OnTransformChildrenChanged()
        {
            RefreshSources();
        }

        private DPT_ScatterProfile lastProfile;
        private int profileRevision;
        private Matrix4x4 referenceMatrix;
        public int InstanceCount { get; private set; }
        public int TileCount => tiles.Count;
        public string Status { get; private set; } = "Assign a scatter profile.";
        private const int BatchSize = 511;
        private const string DPTScatterWindKeyword = "_DPT_SCATTER_WIND";
        private const string VCCoreWindToggleProperty = "_Wind_Movement";
        private const string VCCoreVertexColorProperty = "_Vertex_Colors";

        private static bool IsVCCoreMaterial(Material material)
        {
            if (material == null)
            {
                return false;
            }

            if (material.HasProperty(VCCoreWindToggleProperty) &&
                material.HasProperty(VCCoreVertexColorProperty))
            {
                return true;
            }

            string shaderName =
                material.shader != null ? material.shader.name : string.Empty;

            return shaderName.IndexOf(
                "VCCORE",
                StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool MaterialSupportsDPTScatterWind(Material material)
        {
            if (material == null ||
                material.shader == null ||
                IsVCCoreMaterial(material))
            {
                return false;
            }

            if (material.HasProperty(DPTScatterWindKeyword))
            {
                return true;
            }

            LocalKeyword keyword =
                material.shader.keywordSpace.FindKeyword(DPTScatterWindKeyword);

            return keyword.isValid;
        }

        private sealed class BuiltInVariantMeshCache
        {
            internal int signature;
            internal Mesh nearMesh;
            internal Mesh farMesh;
        }
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly Dictionary<(DPT_ScatterProfile.Variant variant, bool windEnabled, int biomeID), BuiltInVariantMeshCache>
            s_BuiltInVariantMeshCache = new();

#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly Dictionary<(Mesh source, bool windEnabled, int biomeID), Mesh>
            s_CustomConfiguredMeshCache = new();
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly Dictionary<Mesh, float[]> s_BuiltInLocalHeight01 = new();
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly Dictionary<(DPT_ScatterProfile.BuiltInPreset preset, int seed, bool smooth, bool far), Mesh>
            s_SeededBaseMeshes = new();

        private static void InvalidateCustomMeshes(Mesh source)
        {
            if (s_CustomConfiguredMeshCache.Count == 0)
            {
                return;
            }

            List<(Mesh source, bool windEnabled, int biomeID)> dead = new();
            foreach (KeyValuePair<(Mesh source, bool windEnabled, int biomeID), Mesh> pair in s_CustomConfiguredMeshCache)
            {
                if (source == null || pair.Key.source == source)
                {
                    DestroyTransientMesh(pair.Value);
                    dead.Add(pair.Key);
                }
            }

            foreach ((Mesh source, bool windEnabled, int biomeID) key in dead)
            {
                _ = s_CustomConfiguredMeshCache.Remove(key);
            }

            if (dead.Count == 0)
            {
                return;
            }

            foreach (DPT_ScatterRenderer renderer in s_ActiveRenderers)
            {
                if (renderer != null)
                {
                    renderer.Rebuild();
                }
            }
        }

        private static void PruneMeshCaches()
        {
            if (Application.isPlaying && HasPendingRuntimeWork)
            {
                return;
            }

            HashSet<DPT_ScatterProfile.Variant> variants = new();
            HashSet<(DPT_ScatterProfile.Variant variant, bool windEnabled, int biomeID)> builtInKeys = new();
            HashSet<(Mesh source, bool windEnabled, int biomeID)> customKeys = new();
            foreach (DPT_ScatterRenderer renderer in s_ActiveRenderers)
            {
                if (renderer == null)
                {
                    continue;
                }

                if (renderer.profile != null && renderer.profile.scatterDefinitions != null)
                {
                    foreach (DPT_ScatterProfile.ScatterDefinition definition in renderer.profile.scatterDefinitions)
                    {
                        if (definition?.variants != null)
                        {
                            foreach (DPT_ScatterProfile.Variant variant in definition.variants)
                            {
                                if (variant != null)
                                {
                                    _ = variants.Add(variant);
                                }
                            }
                        }
                    }
                }

                foreach (Tile tile in renderer.tiles)
                {
                    foreach (Batch batch in tile.batches)
                    {
                        if (batch.variant == null)
                        {
                            continue;
                        }

                        _ = variants.Add(batch.variant);
                        int biomeID = Mathf.Clamp(batch.biomeID, 0, 255);
                        if (batch.variant.meshSource == DPT_ScatterProfile.ScatterMeshSource.BuiltInPreset)
                        {
                            _ = builtInKeys.Add((batch.variant, batch.windEnabled, biomeID));
                        }
                        else if (batch.windEnabled)
                        {
                            if (batch.variant.mesh != null)
                            {
                                _ = customKeys.Add((batch.variant.mesh, true, biomeID));
                            }

                            if (batch.variant.farMesh != null)
                            {
                                _ = customKeys.Add((batch.variant.farMesh, true, biomeID));
                            }
                        }
                    }
                }
            }
            List<(DPT_ScatterProfile.Variant variant, bool windEnabled, int biomeID)> deadBuiltIn = new();
            foreach (KeyValuePair<(DPT_ScatterProfile.Variant variant, bool windEnabled, int biomeID), BuiltInVariantMeshCache> pair in s_BuiltInVariantMeshCache)
            {
                if (!builtInKeys.Contains(pair.Key))
                {
                    DestroyTransientMesh(pair.Value.nearMesh);
                    DestroyTransientMesh(pair.Value.farMesh);
                    deadBuiltIn.Add(pair.Key);
                }
            }

            foreach ((DPT_ScatterProfile.Variant variant, bool windEnabled, int biomeID) key in deadBuiltIn)
            {
                _ = s_BuiltInVariantMeshCache.Remove(key);
            }

            List<(Mesh source, bool windEnabled, int biomeID)> deadCustom = new();
            foreach (KeyValuePair<(Mesh source, bool windEnabled, int biomeID), Mesh> pair in s_CustomConfiguredMeshCache)
            {
                if (pair.Key.source == null || !customKeys.Contains(pair.Key))
                {
                    DestroyTransientMesh(pair.Value);
                    deadCustom.Add(pair.Key);
                }
            }

            foreach ((Mesh source, bool windEnabled, int biomeID) key in deadCustom)
            {
                _ = s_CustomConfiguredMeshCache.Remove(key);
            }

            List<(DPT_ScatterProfile.BuiltInPreset preset, int seed, bool smooth, bool far)> deadBases = new();
            foreach (KeyValuePair<(DPT_ScatterProfile.BuiltInPreset preset, int seed, bool smooth, bool far), Mesh> pair in s_SeededBaseMeshes)
            {
                bool used = false;
                foreach (DPT_ScatterProfile.Variant variant in variants)
                {
                    if (variant.meshSource == DPT_ScatterProfile.ScatterMeshSource.BuiltInPreset &&
                        variant.builtInPreset == pair.Key.preset && variant.shapeSeed == pair.Key.seed &&
                        (variant.builtInPreset == DPT_ScatterProfile.BuiltInPreset.Pebbles
                            ? variant.builtInPebbleStyle == DPT_ScatterProfile.BuiltInPebbleStyle.Smooth
                            : variant.builtInGrassShading == DPT_ScatterProfile.BuiltInGrassShading.Smooth) == pair.Key.smooth)
                    { used = true; break; }
                }

                if (!used)
                {
                    _ = s_BuiltInLocalHeight01.Remove(pair.Value);
                    DestroyTransientMesh(pair.Value); deadBases.Add(pair.Key);
                }
            }
            foreach ((DPT_ScatterProfile.BuiltInPreset preset, int seed, bool smooth, bool far) key in deadBases)
            {
                _ = s_SeededBaseMeshes.Remove(key);
            }

            foreach (DPT_ScatterProfile.Variant variant in variants)
            {
                if (variant.meshSource != DPT_ScatterProfile.ScatterMeshSource.CustomMesh)
                {
                    return;
                }
            }

            foreach (Mesh mesh in new[] { s_BuiltInGrassSmoothMesh, s_BuiltInGrassSharpMesh,
                s_BuiltInGrassSmoothFarMesh, s_BuiltInGrassSharpFarMesh,
                s_BuiltInFlowerSmoothMesh, s_BuiltInFlowerSharpMesh,
                s_BuiltInFlowerSmoothFarMesh, s_BuiltInFlowerSharpFarMesh, s_BuiltInMushroomSmoothMesh,
                s_BuiltInMushroomSharpMesh, s_BuiltInMushroomSmoothFarMesh, s_BuiltInMushroomSharpFarMesh })
            {
                DestroyTransientMesh(mesh);
            }

            s_BuiltInGrassSmoothMesh = s_BuiltInGrassSharpMesh = s_BuiltInGrassSmoothFarMesh = s_BuiltInGrassSharpFarMesh = null;
            s_BuiltInFlowerSmoothMesh = s_BuiltInFlowerSharpMesh = s_BuiltInFlowerSmoothFarMesh = s_BuiltInFlowerSharpFarMesh = null;
            s_BuiltInMushroomSmoothMesh = s_BuiltInMushroomSharpMesh = s_BuiltInMushroomSmoothFarMesh = s_BuiltInMushroomSharpFarMesh = null;
            s_BuiltInLocalHeight01.Clear();
        }

        private static void RegisterBuiltInLocalHeight01(Mesh mesh, List<float> values)
        {
            if (mesh != null && values != null && values.Count == mesh.vertexCount)
            {
                s_BuiltInLocalHeight01[mesh] = values.ToArray();
            }
        }

#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly int EnableDynamic = Shader.PropertyToID("_Enable_Dynamic_Biomes");
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly int[] Slots =
        {
            Shader.PropertyToID("_Dynamic_Biome_Slot1"),
            Shader.PropertyToID("_Dynamic_Biome_Slot2"),
            Shader.PropertyToID("_Dynamic_Biome_Slot3"),
            Shader.PropertyToID("_Dynamic_Biome_Slot4")
        };
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly int[] ScatterResponses =
        {
            Shader.PropertyToID("_Dynamic_Biome_Slot1_Scatter"),
            Shader.PropertyToID("_Dynamic_Biome_Slot2_Scatter"),
            Shader.PropertyToID("_Dynamic_Biome_Slot3_Scatter"),
            Shader.PropertyToID("_Dynamic_Biome_Slot4_Scatter")
        };

        private void OnEnable()
        {
            _ = s_ActiveRenderers.Add(this);
            MeshChanged -= MarkDirty;
            MeshChanged += MarkDirty;
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            RenderPipelineManager.beginCameraRendering += BeginCamera;
            Camera.onPreCull -= BeginBuiltinCamera;
            Camera.onPreCull += BeginBuiltinCamera;
            Rebuild();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
#endif
        private static void ResetRendererState()
        {
            ResetRuntimeScheduling();
            sharedFrustumReady = false;
            foreach (DPT_ScatterRenderer renderer in new List<DPT_ScatterRenderer>(s_ActiveRenderers))
            {
                if (renderer != null)
                {
                    renderer.OnDisable();
                }
            }

            s_ActiveRenderers.Clear();
            MeshChanged = null;
            PruneMeshCaches();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void RestoreRenderers()
        {
#if UNITY_6000_5_OR_NEWER
            DPT_ScatterRenderer[] renderers = FindObjectsByType<DPT_ScatterRenderer>();
#else
            var renderers = FindObjectsByType<DPT_ScatterRenderer>(FindObjectsSortMode.None);
#endif
            foreach (DPT_ScatterRenderer renderer in renderers)
            {
                if (renderer.isActiveAndEnabled && !s_ActiveRenderers.Contains(renderer))
                {
                    renderer.OnEnable();
                }
            }
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterRendererLifecycle()
        {
            UnityEditor.EditorApplication.playModeStateChanged -= HandleRendererPlayModeChanged;
            UnityEditor.EditorApplication.playModeStateChanged += HandleRendererPlayModeChanged;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= ResetRendererState;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += ResetRendererState;
            UnityEditor.EditorApplication.quitting -= ResetRendererState;
            UnityEditor.EditorApplication.quitting += ResetRendererState;
        }

        private static void HandleRendererPlayModeChanged(UnityEditor.PlayModeStateChange change)
        {
            if (change is UnityEditor.PlayModeStateChange.ExitingEditMode or UnityEditor.PlayModeStateChange.ExitingPlayMode)
            {
                ResetRendererState();
            }
            else if (change == UnityEditor.PlayModeStateChange.EnteredEditMode)
            {
                RestoreRenderers();
            }
        }
#endif
        private void OnDisable()
        {
            CancelRuntimeWork();
#if UNITY_EDITOR
            CancelEditorRenderingCapture();
#endif
            MeshChanged -= MarkDirty;
            RenderPipelineManager.beginCameraRendering -= BeginCamera;
            Camera.onPreCull -= BeginBuiltinCamera;
            ReleaseGpu();
            ReleaseParticles();
            ReleaseAudio();
            tiles.Clear(); tilesBySource.Clear(); variantSignatures.Clear(); InstanceCount = 0;
            drawMeshes.Clear(); drawDensities.Clear(); tickMaterialHashes.Clear();
            discoverySources.Clear(); discoveryLODs.Clear(); discoveryExcluded.Clear(); discoveryAlive.Clear();
            discoveryRoot = null; discoveryExplicitSources = null; lastProfile = null;
            _ = s_ActiveRenderers.Remove(this);
            PruneMeshCaches();
        }
        private void OnValidate() { Rebuild(); }
        private void Update() { Tick(); }
        public void Rebuild()
        {
            CancelRuntimeWork();
            particlePlacementRevision++;
            if (EditorPlacementPaused)
            {
                deferredGpuReset = true;
            }
            else { if (!Application.isPlaying) { ReleaseGpu(); } gpuFailed = false; }
            nextDiscovery = 0;
            foreach (Tile tile in tiles)
            {
                tile.forceFull = true;
            }

            MarkDirty(null); lastProfile = null; variantSignatures.Clear();
        }
        private void MarkDirty(Mesh mesh)
        {
            if (mesh == null || !tiles.Exists(t => t.mesh == mesh))
            {
                RefreshSources();
            }

            foreach (Tile tile in tiles)
            {
                if (mesh == null || tile.mesh == mesh || tile.placementWork?.mesh == mesh)
                {
                    CancelWork(tile.placementWork);
                    if (tile.dirtySince < 0)
                    {
                        tile.dirtySince = Time.realtimeSinceStartupAsDouble;
                    }
                }
            }
        }
        public void Tick()
        {
            if (!isActiveAndEnabled || profile == null)
            {
                ReleaseGpu();
                ReleaseParticles();
                ReleaseAudio();
                CancelRuntimeWork();
                tiles.Clear(); tilesBySource.Clear(); variantSignatures.Clear(); InstanceCount = 0;
                drawMeshes.Clear(); drawDensities.Clear(); tickMaterialHashes.Clear();
                if (lastProfile != null) { lastProfile = null; PruneMeshCaches(); }
                return;
            }
            if (!Application.isPlaying && !editorPreview)
            {
                ReleaseGpu();
                ReleaseParticles();
                ReleaseAudio();
                return;
            }
            if (EditorPlacementPaused) { TickParticles(); return; }
            if (deferredGpuReset)
            {
                ReleaseGpu(); gpuFailed = false; gpuPushFailed = false; deferredGpuReset = false;
            }
            if (!gpuRendering && GpuGroupCount > 0)
            {
                ReleaseGpu();
            }

            double now = Time.realtimeSinceStartupAsDouble;
            if (lastProfile != profile || profileRevision != profile.revision)
            {
                CancelRuntimeWork();
                lastProfile = profile; profileRevision = profile.revision; variantSignatures.Clear();
                foreach (Tile tile in tiles) { tile.forceFull = true; tile.spacingPlacements = null; }
                MarkDirty(null); nextDiscovery = 0;
            }
            Transform reference = upReference != null ? upReference : terrainRoot != null ? terrainRoot : transform;
            if (slopeUp != UpMode.WorldUp && referenceMatrix != reference.localToWorldMatrix)
            {
                referenceMatrix = reference.localToWorldMatrix;
                foreach (Tile tile in tiles)
                {
                    if (!CanFollowMotion(tile))
                    {
                        MarkTileDirty(tile, now);
                    }
                }
            }
            Transform currentRoot = terrainRoot != null ? terrainRoot : transform;
            if (discoveryRoot != currentRoot || discoveryExplicitSources != sources)
            {
                RefreshSources();
            }

            if (now >= nextDiscovery)
            {
                Discover(); discoveryRoot = currentRoot; discoveryExplicitSources = sources;
                nextDiscovery = !Application.isPlaying || autoDiscoverSources ? now + 1 : double.PositiveInfinity;
            }
            tickMaterialHashes.Clear();
            bool spacingActivityChanged = false;
            foreach (Tile tile in tiles)
            {
                bool active = tile.source != null && tile.source.sharedMesh != null && tile.renderer != null &&
                    tile.source.gameObject.activeInHierarchy && tile.renderer.enabled;
                if (tile.spacingActive != active) { tile.spacingActive = active; spacingActivityChanged = true; }
                if (!active)
                {
                    CancelWork(tile.placementWork);
                    continue;
                }

                Mesh mesh = tile.source.sharedMesh;
                Material terrainMaterial = tile.renderer.sharedMaterial;
                int hash = 0;
                if (terrainMaterial != null && !tickMaterialHashes.TryGetValue(terrainMaterial, out hash))
                {
                    hash = MaterialHash(terrainMaterial);
                    tickMaterialHashes.Add(terrainMaterial, hash);
                }
                if ((tile.placementWork != null && !PendingPlacementMatches(tile)) ||
                    (tile.placementWork == null && (tile.mesh != mesh || tile.vertices != mesh.vertexCount || tile.indices != IndexCount(mesh) ||
                    (tile.matrix != tile.source.transform.localToWorldMatrix && !CanFollowMotion(tile)) || tile.materialHash != hash)))
                {
                    MarkTileDirty(tile, now);
                }

                if (tile.dirtySince >= 0 && now - tile.dirtySince >= 0.15)
                {
                    if (Application.isPlaying) { QueuePlacement(tile); continue; }
                    if (now < nextEditorBuild)
                    {
                        continue;
                    }

                    BuildInternal(tile, true); tile.dirtySince = -1;
                    if (!Application.isPlaying)
                    {
                        nextEditorBuild = Time.realtimeSinceStartupAsDouble + (1.0 / 60.0);
                    }

                    PruneMeshCaches();
                    PruneGpuMaterials();
                    InstanceCount = 0;
                    foreach (Tile t in tiles)
                    {
                        foreach (Batch b in t.batches)
                        {
                            InstanceCount += b.matrices.Length;
                        }
                    }

                    PreviewChanged?.Invoke();
                    break;
                }
            }
            if (spacingActivityChanged && HasMinimumSpacing())
            {
                if (Application.isPlaying) { CancelWork(spacingWork); QueueSpacing(); }
                else
                {
                    ApplyMinimumSpacing();
                }

                InstanceCount = 0;
                foreach (Tile sourceTile in tiles)
                {
                    foreach (Batch batch in sourceTile.batches)
                    {
                        InstanceCount += batch.matrices.Length;
                    }
                }

                PreviewChanged?.Invoke();
            }
            TickParticles();
            TickAudio();
        }
        private static void MarkTileDirty(Tile tile, double now)
        {
            CancelWork(tile.placementWork);
            tile.forceFull = true;
            if (tile.dirtySince < 0)
            {
                tile.dirtySince = now;
            }
        }
        private static uint IndexCount(Mesh mesh)
        {
            uint count = 0; for (int i = 0; i < mesh.subMeshCount; i++)
            {
                count += mesh.GetIndexCount(i);
            }

            return count;
        }
        public bool UsesSource(MeshFilter source)
        {
            if (source == null)
            {
                return false;
            }

            if (sources != null && sources.Length > 0)
            {
                return Array.IndexOf(sources, source) >= 0;
            }

            Transform root = terrainRoot != null ? terrainRoot : transform;
            return source.transform == root || source.transform.IsChildOf(root);
        }

        private void Discover()
        {
            bool sourcesChanged = false;
            Transform root = terrainRoot != null ? terrainRoot : transform;
            discoverySources.Clear();
            if (sources != null && sources.Length > 0)
            {
                discoverySources.AddRange(sources);
            }
            else
            {
                root.GetComponentsInChildren(true, discoverySources);
            }

            root.GetComponentsInChildren(true, discoveryLODs);
            List<MeshFilter> found = discoverySources;
            HashSet<Renderer> excluded = discoveryExcluded; excluded.Clear();
            foreach (LODGroup group in discoveryLODs)
            {
                LOD[] lods = group.GetLODs();
                for (int i = 1; i < lods.Length; i++)
                {
                    foreach (Renderer r in lods[i].renderers)
                    {
                        _ = excluded.Add(r);
                    }
                }

                if (lods.Length > 0)
                {
                    foreach (Renderer r in lods[0].renderers)
                    {
                        _ = excluded.Remove(r);
                    }
                }
            }
            HashSet<MeshFilter> alive = discoveryAlive; alive.Clear();
            tilesBySource.Clear();
            foreach (Tile tile in tiles)
            {
                if (tile.source != null)
                {
                    tilesBySource[tile.source] = tile;
                }
            }

            foreach (MeshFilter source in found)
            {
                if (source == null || source.sharedMesh == null || !alive.Add(source))
                {
                    continue;
                }
                DPT_ScatterRenderer owner = null;
                for (Transform current = source.transform; current != null; current = current.parent)
                {
                    if (current.TryGetComponent(out DPT_ScatterRenderer candidate) && candidate.UsesSource(source))
                    { owner = candidate; break; }
                }

                if (owner != null && owner != this) { _ = alive.Remove(source); continue; }

                _ = tilesBySource.TryGetValue(source, out Tile existing);
                MeshRenderer r = existing != null && existing.renderer != null ? existing.renderer : source.GetComponent<MeshRenderer>();
                Material material = r != null ? r.sharedMaterial : null;
                if (r == null || excluded.Contains(r) || material == null || !material.HasProperty("_Total_Grounds_Count"))
                { _ = alive.Remove(source); continue; }
                if (existing == null)
                {
                    DPT_TerrainSurfaceTarget surfaceTarget =
                        source.GetComponent<DPT_TerrainSurfaceTarget>();

                    CancelRuntimeWork();
                    sourcesChanged = true;
                    tiles.Add(new Tile
                    {
                        source = source,
                        renderer = r,
                        surfaceData = surfaceTarget != null
                            ? surfaceTarget.surfaceData
                            : null,
                        dirtySince = Math.Max(0, Time.realtimeSinceStartupAsDouble - 1)
                    });
                }
                else if (existing.renderer != r)
                {
                    sourcesChanged = true;
                    existing.renderer = r;
                    MarkTileDirty(existing, Time.realtimeSinceStartupAsDouble);
                }
            }
            for (int i = tiles.Count - 1; i >= 0; i--)
            {
                if (tiles[i].source == null || !alive.Contains(tiles[i].source))
                {
                    CancelRuntimeWork();
                    sourcesChanged = true;
                    ReleaseTileGpu(tiles[i]);
                    tiles.RemoveAt(i);
                }
            }
            PruneGpuMaterials();

            if (sourcesChanged && HasMinimumSpacing())
            {
                if (Application.isPlaying)
                {
                    QueueSpacing();
                }
                else
                {
                    ApplyMinimumSpacing();
                }
            }

            InstanceCount = 0;
            foreach (Tile t in tiles)
            {
                foreach (Batch b in t.batches)
                {
                    InstanceCount += b.matrices.Length;
                }
            }
            PruneMeshCaches();
        }
        private static Vector4[] DynamicSlots(Material material)
        {
            Vector4[] values = new Vector4[4];
            if (material != null && material.HasProperty(EnableDynamic) && material.GetFloat(EnableDynamic) > 0.5f)
            {
                for (int i = 0; i < 4; i++)
                {
                    if (material.HasProperty(Slots[i]))
                    {
                        values[i] = material.GetVector(Slots[i]);
                    }
                }
            }

            return values;
        }
        private bool HasDynamicScatter()
        {
            if (profile.scatterDefinitions != null)
            {
                foreach (DPT_ScatterProfile.ScatterDefinition definition in profile.scatterDefinitions)
                {
                    if (definition != null && !definition.staticScatter)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
        private bool HasStaticScatter()
        {
            if (profile.scatterDefinitions != null)
            {
                foreach (DPT_ScatterProfile.ScatterDefinition definition in profile.scatterDefinitions)
                {
                    if (definition != null && definition.staticScatter)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private int MaterialHash(Material material)
        {
            return material != null ? material.GetEntityId().GetHashCode() : 0;
        }
        internal static bool SlotContainsBiome(Vector4 slot, int biome)
        {
            int count = Mathf.Clamp(Mathf.RoundToInt(slot.x), 0, 3);
            uint packed = (uint)Mathf.Clamp(Mathf.RoundToInt(slot.y), 0, 16777215);

            for (int i = 0; i < count; i++)
            {
                if (((packed >> (i * 8)) & 255u) == (uint)Mathf.Clamp(biome, 0, 255))
                {
                    return true;
                }
            }

            return false;
        }

        private static float Modifier(int biome, Vector4[] slots)
        {
            float result = 1f;
            foreach (Vector4 slot in slots)
            {
                if (SlotContainsBiome(slot, biome))
                {
                    result *= Mathf.Max(0f, slot.z);
                }
            }

            return result;
        }

        internal static float LiveScatterDensity(Material terrainMaterial, int biome)
        {
            if (terrainMaterial == null ||
                !terrainMaterial.HasProperty(EnableDynamic) ||
                terrainMaterial.GetFloat(EnableDynamic) <= 0.5f)
            {
                return 1f;
            }

            float density = 1f;
            float weight = 1f;
            for (int i = 0; i < Slots.Length; i++)
            {
                if (!terrainMaterial.HasProperty(Slots[i]))
                {
                    continue;
                }

                Vector4 slot = terrainMaterial.GetVector(Slots[i]);
                if (!SlotContainsBiome(slot, biome))
                {
                    continue;
                }

                weight *= Mathf.Max(0f, slot.z);

                if (terrainMaterial.HasProperty(ScatterResponses[i]))
                {
                    density *= Mathf.Clamp01(terrainMaterial.GetVector(ScatterResponses[i]).w);
                }
            }
            return Mathf.Clamp01(density) * Mathf.Clamp01(weight);
        }

        private static bool CornerHasTarget(
            Color32 ids,
            Vector4 packedWeights,
            float[] targetDensity)
        {
            float w0 = Mathf.Clamp01(packedWeights.x);
            float w1 = Mathf.Clamp01(packedWeights.w);
            float w2 = Mathf.Clamp01(1f - w0 - w1);

            return (w0 > 0f && targetDensity[ids.r] > 0f) ||
                   (w1 > 0f && targetDensity[ids.g] > 0f) ||
                   (w2 > 0f && targetDensity[ids.b] > 0f);
        }

        private static bool TargetAppearedEarlier(
            List<DPT_ScatterProfile.BiomeTarget> targets,
            int currentIndex,
            int biomeID)
        {
            for (int i = 0; i < currentIndex; i++)
            {
                DPT_ScatterProfile.BiomeTarget earlier = targets[i];
                if (earlier != null &&
                    Mathf.Clamp(earlier.biomeID, 0, 255) == biomeID)
                {
                    return true;
                }
            }

            return false;
        }

        private static float CandidateBiomeNumerator(
            int biomeID,
            Color32 idsA, Vector3 wa,
            Color32 idsB, Vector3 wb,
            Color32 idsC, Vector3 wc,
            Vector3 bary)
        {
            float result = 0f;
            result += bary.x * (
                (idsA.r == biomeID ? wa.x : 0f) +
                (idsA.g == biomeID ? wa.y : 0f) +
                (idsA.b == biomeID ? wa.z : 0f));
            result += bary.y * (
                (idsB.r == biomeID ? wb.x : 0f) +
                (idsB.g == biomeID ? wb.y : 0f) +
                (idsB.b == biomeID ? wb.z : 0f));
            result += bary.z * (
                (idsC.r == biomeID ? wc.x : 0f) +
                (idsC.g == biomeID ? wc.y : 0f) +
                (idsC.b == biomeID ? wc.z : 0f));
            return result;
        }

        private Vector3 Up(Vector3 worldPosition)
        {
            Transform reference = upReference != null ? upReference : terrainRoot != null ? terrainRoot : transform;
            return slopeUp == UpMode.Radial ? (worldPosition - reference.position).normalized : slopeUp == UpMode.RootUp ? reference.up : Vector3.up;
        }

        private void Build(Tile tile)
        {
            BuildInternal(tile, false);
        }

        private void BuildInternal(Tile tile, bool allowPartial)
        {
            CancelWork(tile.placementWork);
            RunToCompletion(BuildRoutine(tile, allowPartial));
        }
        private IEnumerator<object> BuildRoutine(Tile tile, bool allowPartial, List<Tile> spacingTiles = null)
        {
            int workCursor = 0;
            particlePlacementRevision++;
            bool spacing = HasMinimumSpacing();
            bool partial = allowPartial && !spacing && !tile.forceFull && tile.partialEligible &&
                tile.matrix == tile.source.transform.localToWorldMatrix;
            tile.partialEligible = false;
            tile.forceFull = false;
            tile.mesh = tile.source.sharedMesh; tile.matrix = tile.source.transform.localToWorldMatrix;
            Transform motionRoot = terrainRoot != null ? terrainRoot : transform;
            Transform motionReference = upReference != null ? upReference : motionRoot;
            tile.rootRelative = motionRoot.worldToLocalMatrix * tile.matrix;
            tile.referenceRelative = tile.matrix.inverse * motionReference.localToWorldMatrix;
            ReleaseTileGpu(tile);
            Mesh mesh = tile.mesh; tile.vertices = mesh.vertexCount; tile.indices = IndexCount(mesh);
            Material material = tile.renderer.sharedMaterial; tile.materialHash = MaterialHash(material);
            PlacementGeometry geometry = new();
            using (IEnumerator<object> read = ReadPlacementGeometry(tile, mesh, geometry))
                while (read.MoveNext()) yield return read.Current;
            if (!geometry.valid)
            {
                tile.batches.Clear(); tile.meshBatches.Clear(); tile.spacingPlacements = null;
                Status = "Bake Surface Data with scatter placement geometry, or enable Read/Write on the source mesh.";
                yield break;
            }
            Vector3[] vertices = geometry.vertices, normals = geometry.normals;
            int[] triangles = geometry.triangles;
            Color32[] colors = geometry.colors;
            List<Vector4> uv = geometry.uv;
            if (colors.Length != vertices.Length || uv.Count != vertices.Length) { tile.batches.Clear(); tile.meshBatches.Clear(); Status = "Source has no TerrainAtlas biome channels."; yield break; }
            partial &= tile.previousVertices != null && tile.previousVertices.Length == vertices.Length &&
                tile.previousNormals.Length == normals.Length && tile.previousTriangles.Length == triangles.Length;
            if (partial)
            {
                for (int i = 0; i < triangles.Length; i++)
                {
                    if (YieldRuntimeWork(++workCursor))
                    {
                        yield return null;
                    }

                    if (triangles[i] != tile.previousTriangles[i]) { partial = false; break; }
                }
            }

            bool[] changedTriangles = null;
            if (partial)
            {
                bool[] changedVertices = new bool[vertices.Length];
                for (int i = 0; i < vertices.Length; i++)
                {
                    if (YieldRuntimeWork(++workCursor))
                    {
                        yield return null;
                    }

                    changedVertices[i] = !vertices[i].Equals(tile.previousVertices[i]) ||
                        (normals.Length == vertices.Length && !normals[i].Equals(tile.previousNormals[i])) ||
                        !colors[i].Equals(tile.previousColors[i]) || !uv[i].Equals(tile.previousUV[i]);
                }

                changedTriangles = new bool[triangles.Length / 3];
                int changedCount = 0;
                for (int t = 0; t < triangles.Length; t += 3)
                {
                    if (YieldRuntimeWork(++workCursor))
                    {
                        yield return null;
                    }

                    changedTriangles[t / 3] = changedVertices[triangles[t]] ||
                        changedVertices[triangles[t + 1]] || changedVertices[triangles[t + 2]];
                    if (changedTriangles[t / 3])
                    {
                        changedCount++;
                    }
                }
                if (changedCount == 0) { tile.partialEligible = true; yield break; }
                if (changedCount > changedTriangles.Length / 2)
                {
                    partial = false;
                }
            }
            double[] requests = partial ? (double[])tile.requestedPerTriangle.Clone() : new double[triangles.Length / 3];
            int[] attempts = partial ? (int[])tile.attemptsPerTriangle.Clone() : new int[triangles.Length / 3];
            int instanceBudget = Mathf.Max(1, profile.maximumInstancesPerTile);
            List<PendingInstance> placements =
                new(Mathf.Min(instanceBudget, 4096));
            Vector3[] paintedWeights = new Vector3[vertices.Length];

            for (int v = 0; v < vertices.Length; v++)
            {
                if (YieldRuntimeWork(++workCursor))
                {
                    yield return null;
                }

                float x = Mathf.Clamp01(uv[v].x), y = Mathf.Clamp01(uv[v].w);
                paintedWeights[v] = new Vector3(x, y, Mathf.Clamp01(1 - x - y));
            }
            Matrix4x4 normalMatrix = tile.matrix.inverse.transpose;

            int scatterCount = profile.scatterDefinitions != null
                ? profile.scatterDefinitions.Count
                : 0;

            float[][] scatterTargetDensity = new float[scatterCount][];
            float[] scatterCandidateScale = new float[scatterCount];
            int[] scatterValidationBiome = new int[scatterCount];
            float[] scatterVariantProbability = new float[scatterCount];

            for (int s = 0; s < scatterCount; s++)
            {
                if (YieldRuntimeWork(++workCursor))
                {
                    yield return null;
                }

                DPT_ScatterProfile.ScatterDefinition scatter =
                    profile.scatterDefinitions[s];

                scatterValidationBiome[s] = -1;
                scatterCandidateScale[s] = 1f;

                if (scatter == null ||
                    scatter.targetBiomes == null ||
                    scatter.targetBiomes.Count == 0 ||
                    PlacementVariants(scatter) == null ||
                    PlacementVariants(scatter).Count == 0 ||
                    scatter.density <= 0f)
                {
                    continue;
                }

                float[] table = new float[256];
                scatterTargetDensity[s] = table;

                foreach (DPT_ScatterProfile.BiomeTarget targetBiome
                         in scatter.targetBiomes)
                {
                    if (targetBiome == null)
                    {
                        continue;
                    }

                    int targetID =
                        Mathf.Clamp(targetBiome.biomeID, 0, 255);

                    float multiplier =
                        Mathf.Max(0f, targetBiome.densityMultiplier);

                    table[targetID] =
                        Mathf.Max(table[targetID], multiplier);

                    scatterCandidateScale[s] =
                        Mathf.Max(scatterCandidateScale[s], multiplier);

                    if (scatterValidationBiome[s] < 0 &&
                        multiplier > 0f)
                    {
                        scatterValidationBiome[s] = targetID;
                    }
                }

                if (scatterValidationBiome[s] < 0)
                {
                    continue;
                }

                float totalProbability = 0f;
                foreach (DPT_ScatterProfile.Variant variant
                         in PlacementVariants(scatter))
                {
                    Material drawMaterial =
                        ResolveMaterial(variant, material);

                    bool useDPTScatterWind =
                        scatter.enableWind &&
                        MaterialSupportsDPTScatterWind(drawMaterial);

                    Mesh drawMesh =
                        ResolveNearMesh(
                            variant,
                            useDPTScatterWind,
                            scatterValidationBiome[s],
                            variantSignatures);

                    if (!scatter.HasMeshes || Valid(
                        variant,
                        drawMesh,
                        drawMaterial,
                        ResolveSubmesh(variant)))
                    {
                        totalProbability +=
                            Mathf.Max(0f, variant.probability);
                    }
                }

                scatterVariantProbability[s] =
                    totalProbability;
            }
            double requestedCandidates = 0.0;
            for (int t = 0; t < triangles.Length; t += 3)
            {
                if (YieldRuntimeWork(++workCursor))
                {
                    yield return null;
                }

                if (partial && !changedTriangles[t / 3])
                {
                    requestedCandidates += requests[t / 3];
                    continue;
                }
                requests[t / 3] = 0;
                int ia = triangles[t], ib = triangles[t + 1], ic = triangles[t + 2];
                if (!DPT_ScatterSampling.IsTerrain(uv[ia]) ||
                    !DPT_ScatterSampling.IsTerrain(uv[ib]) ||
                    !DPT_ScatterSampling.IsTerrain(uv[ic]))
                {
                    continue;
                }

                Vector3 a = tile.matrix.MultiplyPoint3x4(vertices[ia]);
                Vector3 b = tile.matrix.MultiplyPoint3x4(vertices[ib]);
                Vector3 c = tile.matrix.MultiplyPoint3x4(vertices[ic]);
                float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                if (area < 0.000001f)
                {
                    continue;
                }

                for (int s = 0; s < scatterCount; s++)
                {
                    if (YieldRuntimeWork(++workCursor))
                    {
                        yield return null;
                    }

                    DPT_ScatterProfile.ScatterDefinition scatter =
                        profile.scatterDefinitions[s];

                    if (scatter == null ||
                        scatter.density <= 0f ||
                        scatterTargetDensity[s] == null ||
                        scatterValidationBiome[s] < 0 ||
                        scatterVariantProbability[s] <= 0f)
                    {
                        continue;
                    }

                    float[] targetDensity = scatterTargetDensity[s];
                    if (!CornerHasTarget(colors[ia], uv[ia], targetDensity) &&
                        !CornerHasTarget(colors[ib], uv[ib], targetDensity) &&
                        !CornerHasTarget(colors[ic], uv[ic], targetDensity))
                    {
                        continue;
                    }

                    double request =
                        area *
                        (double)scatter.density *
                        scatterCandidateScale[s];
                    requestedCandidates += request;
                    requests[t / 3] += request;
                }
            }

            int candidateBudget =
                Mathf.Max(1, profile.maximumCandidatesPerTile);
            if (partial && requestedCandidates + (triangles.Length / 3.0 * scatterCount) >= candidateBudget)
            {
                using (IEnumerator<object> work = BuildRoutine(tile, false, spacingTiles))
                {
                    while (work.MoveNext())
                    {
                        yield return work.Current;
                    }
                }

                yield break;
            }

            double candidateBudgetScale =
                requestedCandidates > candidateBudget
                    ? candidateBudget / requestedCandidates
                    : 1.0;

            bool candidateBudgetActive =
                candidateBudgetScale < 0.999999;
            uint budgetState =
                DPT_ScatterSampling.Hash(
                    (uint)profile.seed ^ 0xA511E9B3u);

            double candidateCarry =
                candidateBudgetActive
                    ? DPT_ScatterSampling.Random01(ref budgetState)
                    : 0.0;

            uint reservoirState =
                DPT_ScatterSampling.Hash(
                    (uint)profile.seed ^ 0x9E3779B9u);
            uint staticReservoirState = DPT_ScatterSampling.Hash((uint)profile.seed ^ 0xD1B54A35u);
            List<PendingInstance> staticPlacements = null;
            int staticAcceptedSeen = 0;

            int attempted = 0;
            int acceptedSeen = 0;

            for (int t = 0; t < triangles.Length; t += 3)
            {
                if (YieldRuntimeWork(++workCursor))
                {
                    yield return null;
                }

                if (partial && !changedTriangles[t / 3])
                {
                    continue;
                }

                attempts[t / 3] = 0;
                int ia = triangles[t], ib = triangles[t + 1], ic = triangles[t + 2];
                if (!DPT_ScatterSampling.IsTerrain(uv[ia]) || !DPT_ScatterSampling.IsTerrain(uv[ib]) || !DPT_ScatterSampling.IsTerrain(uv[ic]))
                {
                    continue;
                }

                Vector3 a = tile.matrix.MultiplyPoint3x4(vertices[ia]), b = tile.matrix.MultiplyPoint3x4(vertices[ib]), c = tile.matrix.MultiplyPoint3x4(vertices[ic]);
                Vector3 cross = Vector3.Cross(b - a, c - a); float area = cross.magnitude * 0.5f;
                if (area < 0.000001f)
                {
                    continue;
                }

                uint faceSeed = DPT_ScatterSampling.TriangleSeed(vertices[ia], vertices[ib], vertices[ic], profile.seed);
                for (int s = 0; s < scatterCount; s++)
                {
                    if (YieldRuntimeWork(++workCursor))
                    {
                        yield return null;
                    }

                    DPT_ScatterProfile.ScatterDefinition scatter = profile.scatterDefinitions[s];
                    if (scatter == null ||
                        scatter.density <= 0f ||
                        PlacementVariants(scatter) == null ||
                        PlacementVariants(scatter).Count == 0 ||
                        scatter.targetBiomes == null ||
                        scatter.targetBiomes.Count == 0)
                    {
                        continue;
                    }

                    float[] targetDensity =
                        scatterTargetDensity[s];

                    int validationBiomeID =
                        scatterValidationBiome[s];

                    float candidateScale =
                        scatterCandidateScale[s];

                    float totalProbability =
                        scatterVariantProbability[s];

                    if (targetDensity == null ||
                        validationBiomeID < 0 ||
                        totalProbability <= 0f)
                    {
                        continue;
                    }
                    if (!CornerHasTarget(colors[ia], uv[ia], targetDensity) &&
                        !CornerHasTarget(colors[ib], uv[ib], targetDensity) &&
                        !CornerHasTarget(colors[ic], uv[ic], targetDensity))
                    {
                        continue;
                    }

                    uint state = DPT_ScatterSampling.Hash(faceSeed ^ DPT_ScatterSampling.Hash((uint)s + 1));
                    double expected =
                        area *
                        (double)scatter.density *
                        candidateScale;

                    int count;
                    if (candidateBudgetActive)
                    {
                        candidateCarry +=
                            expected *
                            candidateBudgetScale;

                        count =
                            (int)Math.Floor(candidateCarry);

                        candidateCarry -=
                            count;
                    }
                    else
                    {
                        double whole =
                            Math.Floor(expected);

                        count =
                            (int)whole +
                            (DPT_ScatterSampling.Random01(ref state) <
                                expected - whole
                                    ? 1
                                    : 0);
                    }

                    count =
                        Mathf.Min(
                            count,
                            Mathf.Max(
                                0,
                                candidateBudget - attempted));

                    for (int i = 0; i < count; i++)
                    {
                        if (YieldRuntimeWork(++workCursor))
                        {
                            yield return null;
                        }

                        attempted++;
                        attempts[t / 3]++;

                        Vector3 bary = DPT_ScatterSampling.Barycentric(ref state);
                        Vector3 pos = (a * bary.x) + (b * bary.y) + (c * bary.z);

                        //skip the gaps before building any scatter instances
                        if (scatter.patchSize > 0f && Mathf.PerlinNoise(
                            pos.x / scatter.patchSize + 100f, pos.z / scatter.patchSize + 100f) > scatter.patchCoverage)
                            continue;

                        Color32 idsA = colors[ia];
                        Color32 idsB = colors[ib];
                        Color32 idsC = colors[ic];
                        Vector3[] placementWeights = paintedWeights;
                        Vector3 wa = placementWeights[ia];
                        Vector3 wb = placementWeights[ib];
                        Vector3 wc = placementWeights[ic];

                        float total =
                            (bary.x * (wa.x + wa.y + wa.z)) +
                            (bary.y * (wb.x + wb.y + wb.z)) +
                            (bary.z * (wc.x + wc.y + wc.z));

                        if (total <= 0.0001f)
                        {
                            continue;
                        }

                        float rawTargetPresence = 0f;
                        float weightedTargetPresence = 0f;

                        AddCorner(idsA, wa, bary.x);
                        AddCorner(idsB, wb, bary.y);
                        AddCorner(idsC, wc, bary.z);

                        rawTargetPresence /= total;
                        weightedTargetPresence /= total;
                        if (rawTargetPresence < scatter.minimumBiomeWeight ||
                            (scatter.maximumBiomeWeight < 1f && rawTargetPresence > scatter.maximumBiomeWeight))
                        {
                            continue;
                        }

                        float acceptance = Mathf.Clamp01(weightedTargetPresence / candidateScale);
                        if (acceptance <= 0f || DPT_ScatterSampling.Random01(ref state) >= acceptance)
                        {
                            continue;
                        }
                        float ownerTotal = 0f;
                        for (int targetIndex = 0;
                             targetIndex < scatter.targetBiomes.Count;
                             targetIndex++)
                        {
                            DPT_ScatterProfile.BiomeTarget targetBiome =
                                scatter.targetBiomes[targetIndex];

                            if (targetBiome == null)
                            {
                                continue;
                            }

                            int targetID =
                                Mathf.Clamp(targetBiome.biomeID, 0, 255);

                            if (TargetAppearedEarlier(
                                scatter.targetBiomes,
                                targetIndex,
                                targetID))
                            {
                                continue;
                            }

                            float multiplier =
                                targetDensity[targetID];

                            if (multiplier <= 0f)
                            {
                                continue;
                            }

                            ownerTotal += CandidateBiomeNumerator(
                                targetID,
                                idsA, wa,
                                idsB, wb,
                                idsC, wc,
                                bary) * multiplier;
                        }

                        if (ownerTotal <= 0.000001f)
                        {
                            continue;
                        }

                        float ownerPick =
                            DPT_ScatterSampling.Random01(ref state) *
                            ownerTotal;

                        int ownerBiomeID =
                            validationBiomeID;

                        for (int targetIndex = 0;
                             targetIndex < scatter.targetBiomes.Count;
                             targetIndex++)
                        {
                            DPT_ScatterProfile.BiomeTarget targetBiome =
                                scatter.targetBiomes[targetIndex];

                            if (targetBiome == null)
                            {
                                continue;
                            }

                            int targetID =
                                Mathf.Clamp(targetBiome.biomeID, 0, 255);

                            if (TargetAppearedEarlier(
                                scatter.targetBiomes,
                                targetIndex,
                                targetID))
                            {
                                continue;
                            }

                            float multiplier =
                                targetDensity[targetID];

                            if (multiplier <= 0f)
                            {
                                continue;
                            }

                            ownerPick -= CandidateBiomeNumerator(
                                targetID,
                                idsA, wa,
                                idsB, wb,
                                idsC, wc,
                                bary) * multiplier;

                            if (ownerPick <= 0f)
                            {
                                ownerBiomeID = targetID;
                                break;
                            }
                        }

                        Vector3 n = normals.Length == vertices.Length
                            ? normalMatrix.MultiplyVector(
                                (normals[ia] * bary.x) +
                                (normals[ib] * bary.y) +
                                (normals[ic] * bary.z)).normalized
                            : cross.normalized;

                        if (n.sqrMagnitude < 0.5f)
                        {
                            n = cross.normalized;
                        }

                        Vector3 up = Up(pos);
                        if (Vector3.Dot(cross.normalized, up) <
                            Mathf.Cos(scatter.maximumSlope * Mathf.Deg2Rad))
                        {
                            continue;
                        }

                        Vector3 alignment = Vector3.Slerp(up, n, scatter.alignToNormal).normalized;
                        Quaternion rotation =
                            Quaternion.FromToRotation(Vector3.up, alignment) *
                            Quaternion.Euler(0f, DPT_ScatterSampling.Random01(ref state) * 360f, 0f);

                        float scale = Mathf.Max(
                            0.001f,
                            Mathf.Lerp(
                                scatter.scale.x,
                                scatter.scale.y,
                                DPT_ScatterSampling.Random01(ref state)));

                        float pick = DPT_ScatterSampling.Random01(ref state) * totalProbability;
                        DPT_ScatterProfile.Variant variant = null;
                        Material variantMaterial = null;
                        bool variantUsesDPTScatterWind = false;

                        foreach (DPT_ScatterProfile.Variant v in PlacementVariants(scatter))
                        {
                            Material candidateMaterial = ResolveMaterial(v, material);
                            bool candidateUsesDPTScatterWind =
                                scatter.enableWind &&
                                MaterialSupportsDPTScatterWind(candidateMaterial);

                            Mesh candidateMesh =
                                ResolveNearMesh(
                                    v,
                                    candidateUsesDPTScatterWind,
                                    ownerBiomeID,
                                    variantSignatures);

                            if ((scatter.HasMeshes && !Valid(v, candidateMesh, candidateMaterial, ResolveSubmesh(v))) ||
                                v.probability <= 0f)
                            {
                                continue;
                            }

                            variant = v;
                            variantMaterial = candidateMaterial;
                            variantUsesDPTScatterWind = candidateUsesDPTScatterWind;
                            pick -= v.probability;
                            if (pick <= 0f)
                            {
                                break;
                            }
                        }

                        if (variant == null || (variantMaterial == null && scatter.HasMeshes))
                        {
                            continue;
                        }

                        Vector3 p = pos + (n * scatter.surfaceOffset);
                        float cellSize = Mathf.Max(1f, profile.cellSize);
                        Vector3Int cell = new(
                            Mathf.FloorToInt(p.x / cellSize),
                            Mathf.FloorToInt(p.y / cellSize),
                            Mathf.FloorToInt(p.z / cellSize));

                        PendingInstance placement =
                            new(
                                cell,
                                variant,
                                variantMaterial,
                                variantUsesDPTScatterWind,
                                ownerBiomeID,
                                Matrix4x4.TRS(
                                    p,
                                    rotation,
                                    Vector3.one * scale), t / 3, s);

                        acceptedSeen++;
                        if (scatter.staticScatter)
                        {
                            staticPlacements ??= new List<PendingInstance>(Mathf.Min(instanceBudget, 4096));
                            staticAcceptedSeen++;
                            RetainPlacement(staticPlacements, placement, instanceBudget, staticAcceptedSeen, ref staticReservoirState);
                        }
                        else
                        {
                            RetainPlacement(placements, placement, instanceBudget, acceptedSeen - staticAcceptedSeen, ref reservoirState);
                        }

                        void AddCorner(Color32 ids, Vector3 w, float baryWeight)
                        {
                            float c0 = baryWeight * w.x;
                            float c1 = baryWeight * w.y;
                            float c2 = baryWeight * w.z;

                            float m0 = targetDensity[ids.r];
                            float m1 = targetDensity[ids.g];
                            float m2 = targetDensity[ids.b];

                            if (m0 > 0f)
                            {
                                rawTargetPresence += c0;
                                weightedTargetPresence += c0 * m0;
                            }

                            if (m1 > 0f)
                            {
                                rawTargetPresence += c1;
                                weightedTargetPresence += c1 * m1;
                            }

                            if (m2 > 0f)
                            {
                                rawTargetPresence += c2;
                                weightedTargetPresence += c2 * m2;
                            }
                        }
                    }
                }
            }
            if (staticPlacements != null)
            {
                int remaining = instanceBudget - staticPlacements.Count;
                if (placements.Count > remaining)
                {
                    for (int i = placements.Count - 1; i > 0; i--)
                    {
                        if (YieldRuntimeWork(++workCursor))
                        {
                            yield return null;
                        }

                        int j = (int)(DPT_ScatterSampling.Random01(ref reservoirState) * (i + 1));
                        (placements[j], placements[i]) = (placements[i], placements[j]);
                    }
                    placements.RemoveRange(remaining, placements.Count - remaining);
                }
                if (acceptedSeen <= instanceBudget)
                {
                    List<PendingInstance> ordered = new(placements.Count + staticPlacements.Count);
                    int dynamicIndex = 0, staticIndex = 0;
                    while (dynamicIndex < placements.Count || staticIndex < staticPlacements.Count)
                    {
                        if (YieldRuntimeWork(++workCursor))
                        {
                            yield return null;
                        }

                        bool takeStatic = dynamicIndex == placements.Count ||
                            (staticIndex < staticPlacements.Count &&
                            (staticPlacements[staticIndex].triangle < placements[dynamicIndex].triangle ||
                            (staticPlacements[staticIndex].triangle == placements[dynamicIndex].triangle &&
                             staticPlacements[staticIndex].definition < placements[dynamicIndex].definition)));
                        ordered.Add(takeStatic ? staticPlacements[staticIndex++] : placements[dynamicIndex++]);
                    }
                    placements = ordered;
                }
                else
                {
                    placements.AddRange(staticPlacements);
                }
            }
            HashSet<Vector3Int> affectedCells = null;
            if (partial)
            {
                if (acceptedSeen > instanceBudget)
                {
                    using (IEnumerator<object> work = BuildRoutine(tile, false, spacingTiles))
                    {
                        while (work.MoveNext())
                        {
                            yield return work.Current;
                        }
                    }

                    yield break;
                }
                affectedCells = new HashSet<Vector3Int>();
                List<PendingInstance> merged = new(tile.placements.Count + placements.Count);
                foreach (PendingInstance old in tile.placements)
                {
                    if (changedTriangles[old.triangle])
                    {
                        _ = affectedCells.Add(old.cell);
                    }
                    else
                    {
                        merged.Add(old);
                    }
                }

                foreach (PendingInstance replacement in placements)
                {
                    _ = affectedCells.Add(replacement.cell);
                }

                int oldIndex = 0, newIndex = 0;
                List<PendingInstance> ordered = new(merged.Count + placements.Count);
                while (oldIndex < merged.Count || newIndex < placements.Count)
                {
                    if (YieldRuntimeWork(++workCursor))
                    {
                        yield return null;
                    }

                    if (newIndex == placements.Count || (oldIndex < merged.Count && merged[oldIndex].triangle <= placements[newIndex].triangle))
                    {
                        ordered.Add(merged[oldIndex++]);
                    }
                    else
                    {
                        ordered.Add(placements[newIndex++]);
                    }
                }
                placements = ordered;
                if (placements.Count > instanceBudget)
                {
                    using (IEnumerator<object> work = BuildRoutine(tile, false, spacingTiles))
                    {
                        while (work.MoveNext())
                        {
                            yield return work.Current;
                        }
                    }

                    yield break;
                }
                acceptedSeen = placements.Count;
                attempted = 0;
                foreach (int count in attempts)
                {
                    attempted += count;
                }

                _ = tile.batches.RemoveAll(b => affectedCells.Contains(b.cell));
            }
            else
            {
                tile.batches.Clear();
                tile.meshBatches.Clear();
            }

            if (!spacing)
            {
                using IEnumerator<object> work = BatchesRoutine(tile, placements, affectedCells);

                while (work.MoveNext())
                {
                    yield return work.Current;
                }
            }

            tile.spacingPlacements = spacing ? placements : null;
            bool instanceBudgetActive =
                acceptedSeen > instanceBudget;

            tile.bounds = tile.batches.Count > 0 ? tile.batches[0].bounds : new Bounds();
            foreach (Batch batch in tile.batches)
            {
                tile.bounds.Encapsulate(batch.bounds);
            }

            tile.partialEligible = mesh.isReadable && !spacing && !candidateBudgetActive && !instanceBudgetActive && attempted < candidateBudget;
            if (tile.partialEligible)
            {
                tile.previousVertices = vertices; tile.previousNormals = normals;
                tile.previousColors = colors; tile.previousUV = uv; tile.previousTriangles = triangles;
                tile.requestedPerTriangle = requests; tile.attemptsPerTriangle = attempts; tile.placements = placements;
            }
            else
            {
                tile.previousVertices = tile.previousNormals = null; tile.previousColors = null;
                tile.previousUV = null; tile.previousTriangles = tile.attemptsPerTriangle = null;
                tile.requestedPerTriangle = null; tile.placements = null;
            }

            Status = candidateBudgetActive &&
                instanceBudgetActive
                ? $"Candidate budget sampled {candidateBudgetScale * 100.0:0.#}% of requested placement attempts across the full tile; " +
                    $"instance budget retained {placements.Count:N0} of {acceptedSeen:N0} valid placements."
                : candidateBudgetActive
                    ? $"Candidate budget sampled {candidateBudgetScale * 100.0:0.#}% of requested placement attempts across the full tile. " +
                    $"{placements.Count:N0} valid instances generated."
                    : instanceBudgetActive
                    ? $"Instance budget retained {placements.Count:N0} of {acceptedSeen:N0} valid placements, uniformly across the full tile."
                    : $"Ready: {placements.Count:N0} instances generated from {attempted:N0} placement candidates.";
            if (spacing)
            {
                using (IEnumerator<object> work = SpacingRoutine(spacingTiles))
                {
                    while (work.MoveNext())
                    {
                        yield return work.Current;
                    }
                }

                int retained = 0; foreach (Batch batch in tile.batches)
                {
                    retained += batch.matrices.Length;
                }

                Status += $" Spacing retained {retained:N0} clumps on this tile.";
            }
        }
        private static void RetainPlacement(List<PendingInstance> placements, PendingInstance placement,
            int budget, int seen, ref uint state)
        {
            if (placements.Count < budget)
            {
                placements.Add(placement);
            }
            else
            {
                int index = Mathf.FloorToInt(DPT_ScatterSampling.Random01(ref state) * seen);
                if (index < budget)
                {
                    placements[index] = placement;
                }
            }
        }
        private bool HasMinimumSpacing()
        {
            if (profile.scatterDefinitions == null)
            {
                return false;
            }

            foreach (DPT_ScatterProfile.ScatterDefinition definition in profile.scatterDefinitions)
            {
                if (definition != null && definition.minimumSpacing > 0)
                {
                    return true;
                }
            }

            return false;
        }
        private void ApplyMinimumSpacing() { RunToCompletion(SpacingRoutine()); }
        private IEnumerator<object> SpacingRoutine(List<Tile> spacingTiles = null)
        {
            int workCursor = 0;
            particlePlacementRevision++;
            using (IEnumerator<object> work = RebaseSpacingRoutine(spacingTiles))
            {
                while (work.MoveNext())
                {
                    yield return work.Current;
                }
            }

            Dictionary<(int definition, Vector3Int cell), List<Vector3>> grids = new();
            foreach (Tile tile in spacingTiles ?? tiles)
            {
                if (tile.spacingPlacements == null)
                {
                    continue;
                }

                List<PendingInstance> accepted = new(tile.spacingPlacements.Count);
                bool active = tile.source != null && tile.source.gameObject.activeInHierarchy && tile.renderer != null && tile.renderer.enabled;
                foreach (PendingInstance placement in tile.spacingPlacements)
                {
                    if (YieldRuntimeWork(++workCursor))
                    {
                        yield return null;
                    }

                    float spacing = Mathf.Max(0, profile.scatterDefinitions[placement.definition].minimumSpacing);
                    if (spacing == 0 || !active) { accepted.Add(placement); continue; }
                    Vector3 position = placement.matrix.GetColumn(3);
                    Vector3Int cell = new(Mathf.FloorToInt(position.x / spacing), Mathf.FloorToInt(position.y / spacing), Mathf.FloorToInt(position.z / spacing));
                    bool overlap = false;
                    for (int x = -1; x <= 1 && !overlap; x++)
                    {
                        for (int y = -1; y <= 1 && !overlap; y++)
                        {
                            for (int z = -1; z <= 1 && !overlap; z++)
                            {
                                if (grids.TryGetValue((placement.definition, cell + new Vector3Int(x, y, z)), out List<Vector3> neighbours))
                                {
                                    foreach (Vector3 other in neighbours)
                                    {
                                        if ((other - position).sqrMagnitude < spacing * spacing) { overlap = true; break; }
                                    }
                                }
                            }
                        }
                    }

                    if (overlap)
                    {
                        continue;
                    }

                    if (!grids.TryGetValue((placement.definition, cell), out List<Vector3> points))
                    {
                        grids.Add((placement.definition, cell), points = new());
                    }

                    points.Add(position); accepted.Add(placement);
                }
                tile.batches.Clear();
                tile.meshBatches.Clear();
                using (IEnumerator<object> work = BatchesRoutine(tile, accepted, null))
                {
                    while (work.MoveNext())
                    {
                        yield return work.Current;
                    }
                }

                tile.bounds = tile.batches.Count > 0 ? tile.batches[0].bounds : new Bounds();
                foreach (Batch batch in tile.batches)
                {
                    tile.bounds.Encapsulate(batch.bounds);
                }
            }
        }
        private void RebuildBatches(Tile tile, List<PendingInstance> placements, HashSet<Vector3Int> affectedCells)
        { RunToCompletion(BatchesRoutine(tile, placements, affectedCells)); }
        private IEnumerator<object> BatchesRoutine(Tile tile, List<PendingInstance> placements, HashSet<Vector3Int> affectedCells)
        {
            int workCursor = 0;
            ReleaseTileGpu(tile);
            Dictionary<
                (Vector3Int cell,
                 DPT_ScatterProfile.Variant variant,
                 Material material,
                 bool wind,
                 int biomeID,
                 bool staticScatter,
                 int definitionIndex),
                List<Matrix4x4>> groups = new();

            foreach (PendingInstance placement in placements)
            {
                if (YieldRuntimeWork(++workCursor))
                {
                    yield return null;
                }

                if (affectedCells != null && !affectedCells.Contains(placement.cell))
                {
                    continue;
                }

                (Vector3Int cell, DPT_ScatterProfile.Variant variant, Material material, bool windEnabled, int biomeID, bool staticScatter, int definition) key =
                    (placement.cell,
                     placement.variant,
                     placement.material,
                     placement.windEnabled,
                     placement.biomeID,
                     profile.scatterDefinitions[placement.definition].staticScatter,
                     placement.definition);

                if (!groups.TryGetValue(
                        key,
                        out List<Matrix4x4> instances))
                {
                    groups[key] =
                        instances =
                            new List<Matrix4x4>();
                }

                instances.Add(
                    placement.matrix);
            }

            foreach (KeyValuePair<(Vector3Int cell, DPT_ScatterProfile.Variant variant, Material material, bool wind, int biomeID, bool staticScatter, int definitionIndex), List<Matrix4x4>> group in groups)
            {
                for (int start = 0; start < group.Value.Count; start += BatchSize)
                {
                    if (YieldRuntimeWork(0))
                    {
                        yield return null;
                    }

                    Matrix4x4[] matrices = new Matrix4x4[Mathf.Min(BatchSize, group.Value.Count - start)];
                    group.Value.CopyTo(start, matrices, 0, matrices.Length);
                    Mesh nearMesh = ResolveNearMesh(group.Key.variant, group.Key.wind, group.Key.biomeID, variantSignatures);
                    Mesh farMesh = ResolveFarMesh(group.Key.variant, group.Key.wind, group.Key.biomeID, variantSignatures);
                    Bounds placementBounds = nearMesh != null ? nearMesh.bounds : new Bounds(Vector3.zero, Vector3.zero);
                    Bounds bounds = TransformBounds(placementBounds, matrices[0]);
                    foreach (Matrix4x4 matrix in matrices)
                    {
                        bounds.Encapsulate(TransformBounds(placementBounds, matrix));
                        if (farMesh != null)
                        {
                            bounds.Encapsulate(TransformBounds(farMesh.bounds, matrix));
                        }
                    }
                    if (group.Key.wind)
                    {
                        bounds.Expand(Mathf.Max(0, profile.windBoundsPadding) * 2);
                    }
                    uint state = DPT_ScatterSampling.Hash((uint)start ^ (uint)profile.seed);
                    for (int i = matrices.Length - 1; i > 0; i--)
                    {
                        int j = (int)(DPT_ScatterSampling.Random01(ref state) * (i + 1)); (matrices[j], matrices[i]) = (matrices[i], matrices[j]);
                    }
                    tile.batches.Add(new Batch
                    {
                        cell = group.Key.cell,
                        variant = group.Key.variant,
                        material = group.Key.material,
                        matrices = matrices,
                        bounds = bounds,
                        windEnabled = group.Key.wind,
                        definitionIndex = group.Key.definitionIndex,
                        staticScatter = group.Key.staticScatter,
                        biomeID = group.Key.biomeID
                    });
                }
            }
            tile.meshBatches.Clear();
            foreach (Batch batch in tile.batches)
            {
                if (YieldRuntimeWork(++workCursor)) yield return null;
                if (BatchHasMeshes(batch)) tile.meshBatches.Add(batch);
            }
        }
        private static Material ResolveMaterial(
            DPT_ScatterProfile.Variant variant,
            Material terrainMaterial)
        {
            Material material =
                variant != null && variant.material != null
                    ? variant.material
                    : terrainMaterial;

            if (material != null && !material.enableInstancing)
            {
                material.enableInstancing = true;
            }

            return material;
        }

        private static Mesh ResolveNearMesh(DPT_ScatterProfile.Variant variant, bool windEnabled, int biomeID,
            Dictionary<DPT_ScatterProfile.Variant, int> signatures = null)
        {
            return variant == null
                ? null
                : variant.meshSource == DPT_ScatterProfile.ScatterMeshSource.CustomMesh
                ? ResolveCustomConfiguredMesh(variant.mesh, windEnabled, biomeID)
                : ResolveBuiltInConfiguredMesh(variant, false, windEnabled, biomeID, signatures);
        }

        private static Mesh ResolveFarMesh(DPT_ScatterProfile.Variant variant, bool windEnabled, int biomeID,
            Dictionary<DPT_ScatterProfile.Variant, int> signatures = null)
        {
            return variant == null
                ? null
                : variant.meshSource == DPT_ScatterProfile.ScatterMeshSource.CustomMesh
                ? ResolveCustomConfiguredMesh(variant.farMesh, windEnabled, biomeID)
                : ResolveBuiltInConfiguredMesh(variant, true, windEnabled, biomeID, signatures);
        }

        private static Mesh ResolveCustomConfiguredMesh(
            Mesh source,
            bool windEnabled,
            int biomeID)
        {
            if (source == null)
            {
                return null;
            }
            if (!windEnabled)
            {
                return source;
            }

            int safeBiomeID = Mathf.Clamp(biomeID, 0, 255);
            (Mesh source, bool windEnabled, int safeBiomeID) key = (source, windEnabled, safeBiomeID);
            if (s_CustomConfiguredMeshCache.TryGetValue(key, out Mesh cached) && cached != null)
            {
                return cached;
            }

            Mesh mesh = UnityEngine.Object.Instantiate(source);
            mesh.name = source.name + " Scatter Data";
            mesh.hideFlags = HideFlags.HideAndDontSave;

            List<Vector4> uv2 = new(mesh.vertexCount);
            mesh.GetUVs(2, uv2);

            if (uv2.Count != mesh.vertexCount)
            {
                uv2.Clear();
                for (int i = 0; i < mesh.vertexCount; i++)
                {
                    uv2.Add(Vector4.zero);
                }
            }

            float featureId = windEnabled ? -100.49f : -100.0f;
            for (int i = 0; i < uv2.Count; i++)
            {
                Vector4 packed = uv2[i];
                packed.x = safeBiomeID;
                packed.y = featureId;
                uv2[i] = packed;
            }
            mesh.SetUVs(2, uv2);
            s_CustomConfiguredMeshCache[key] = mesh;
            return mesh;
        }

        private static Mesh ResolveBuiltInConfiguredMesh(
            DPT_ScatterProfile.Variant variant,
            bool far,
            bool windEnabled,
            int biomeID,
            Dictionary<DPT_ScatterProfile.Variant, int> signatures = null)
        {
            Mesh source = ResolveBuiltInBaseMesh(variant, far);
            if (source == null)
            {
                return null;
            }

            (DPT_ScatterProfile.Variant variant, bool windEnabled, int) key = (variant, windEnabled, Mathf.Clamp(biomeID, 0, 255));
            if (signatures == null || !signatures.TryGetValue(variant, out int signature))
            {
                signature = BuiltInVariantSignature(variant);
                if (signatures != null)
                {
                    signatures[variant] = signature;
                }
            }

            if (!s_BuiltInVariantMeshCache.TryGetValue(key, out BuiltInVariantMeshCache cache))
            {
                cache = new BuiltInVariantMeshCache { signature = signature };
                s_BuiltInVariantMeshCache.Add(key, cache);
            }
            else if (cache.signature != signature)
            {
                DestroyTransientMesh(cache.nearMesh);
                DestroyTransientMesh(cache.farMesh);
                cache.nearMesh = null;
                cache.farMesh = null;
                cache.signature = signature;
            }

            if (far)
            {
                if (cache.farMesh == null)
                {
                    cache.farMesh = ShareConfiguredMesh(CreateConfiguredBuiltInMesh(source, variant, true, windEnabled, biomeID), System.HashCode.Combine(signature, windEnabled, biomeID, true));
                }

                return cache.farMesh;
            }

            if (cache.nearMesh == null)
            {
                cache.nearMesh = ShareConfiguredMesh(CreateConfiguredBuiltInMesh(source, variant, false, windEnabled, biomeID), System.HashCode.Combine(signature, windEnabled, biomeID, false));
            }

            return cache.nearMesh;
        }

        private static Mesh ResolveBuiltInBaseMesh(DPT_ScatterProfile.Variant variant, bool far)
        {
            if (variant != null && ((int)variant.builtInPreset >= 4 || variant.shapeSeed != 0 || variant.builtInPreset == DPT_ScatterProfile.BuiltInPreset.Pebbles))
            {
                bool smooth = variant.builtInPreset == DPT_ScatterProfile.BuiltInPreset.Pebbles
                    ? variant.builtInPebbleStyle == DPT_ScatterProfile.BuiltInPebbleStyle.Smooth
                    : variant.builtInGrassShading == DPT_ScatterProfile.BuiltInGrassShading.Smooth;
                (DPT_ScatterProfile.BuiltInPreset builtInPreset, int shapeSeed, bool smooth, bool far) key = (variant.builtInPreset, variant.shapeSeed, smooth, far);
                if (s_SeededBaseMeshes.TryGetValue(key, out Mesh cached) && cached != null)
                {
                    return cached;
                }

                Mesh created;
                switch (variant.builtInPreset)
                {
                    case DPT_ScatterProfile.BuiltInPreset.Grass:
                        created = CreateBuiltInGrassMesh(far ? 6 : 9, "DPT Grass Variation", smooth, far, variant.shapeSeed); break;
                    case DPT_ScatterProfile.BuiltInPreset.Pebbles:
                    case DPT_ScatterProfile.BuiltInPreset.Rocks:
                        created = CreateBuiltInStoneMesh(variant.builtInPreset == DPT_ScatterProfile.BuiltInPreset.Rocks, variant.shapeSeed, far, out List<float> stoneHeights);
                        RegisterBuiltInLocalHeight01(created, stoneHeights); break;
                    case DPT_ScatterProfile.BuiltInPreset.Flowers:
                        created = CreateBuiltInFlowerMesh("DPT Flower Variation", far, smooth, variant.shapeSeed); break;
                    case DPT_ScatterProfile.BuiltInPreset.Mushrooms:
                        created = CreateBuiltInMushroomMesh("DPT Mushroom Variation", far, smooth, variant.shapeSeed); break;
                    default:
                        created = CreateAdditionalBuiltInMesh(variant.builtInPreset, variant.shapeSeed, far, smooth, out List<float> heights);
                        RegisterBuiltInLocalHeight01(created, heights); break;
                }
                s_SeededBaseMeshes[key] = created; return created;
            }
            return variant == null
                ? null
                : variant.builtInPreset switch
                {
                    DPT_ScatterProfile.BuiltInPreset.Flowers =>
                        BuiltInFlowerMesh(variant.builtInGrassShading, far),

                    DPT_ScatterProfile.BuiltInPreset.Mushrooms =>
                        BuiltInMushroomMesh(variant.builtInGrassShading, far),

                    _ =>
                        BuiltInGrassMesh(variant.builtInGrassShading, far)
                };
        }

        private static Mesh CreateConfiguredBuiltInMesh(
            Mesh source,
            DPT_ScatterProfile.Variant variant,
            bool far,
            bool windEnabled,
            int biomeID)
        {
            Mesh mesh = UnityEngine.Object.Instantiate(source);
            mesh.name = source.name + (far ? " Scatter Data LOD" : " Scatter Data");
            mesh.hideFlags = HideFlags.HideAndDontSave;

            Vector3[] vertices = mesh.vertices;
            Color[] colours = new Color[vertices.Length];

            if (variant.colorMode == DPT_ScatterProfile.ScatterColorMode.SolidColor)
            {
                for (int i = 0; i < colours.Length; i++)
                {
                    colours[i] = variant.vertexColor;
                }
            }
            else
            {
                Gradient ramp =
                    variant.colorMode == DPT_ScatterProfile.ScatterColorMode.HeightGradient &&
                    variant.heightGradient != null
                        ? variant.heightGradient
                        : DPT_ScatterProfile.CreateDefaultGradient(variant.builtInPreset);

                if (s_BuiltInLocalHeight01.TryGetValue(source, out float[] localHeight01) &&
                    localHeight01 != null &&
                    localHeight01.Length == vertices.Length)
                {
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        colours[i] = ramp.Evaluate(Mathf.Clamp01(localHeight01[i]));
                    }
                }
                else
                {
                    Bounds bounds = mesh.bounds;
                    float minY = bounds.min.y;
                    float height = Mathf.Max(0.000001f, bounds.size.y);

                    for (int i = 0; i < vertices.Length; i++)
                    {
                        float t = Mathf.Clamp01((vertices[i].y - minY) / height);
                        colours[i] = ramp.Evaluate(t);
                    }
                }
            }

            for (int i = 0; i < colours.Length; i++)
            {
                float intensity = variant.emissive ? Mathf.Clamp01(colours[i].a) : 0;
                int mask = 15 - Mathf.Clamp(Mathf.RoundToInt(Mathf.Pow(intensity, 1f / 1.2f) * 15), 0, 15);
                colours[i].a = (3 | (mask << 4)) / 255f;
            }
            mesh.SetColors(colours);
            float featureId = windEnabled ? -100.49f : -100.0f;
            float packedBiomeID = Mathf.Clamp(biomeID, 0, 255);
            List<Vector4> uv2 = new(vertices.Length);
            for (int i = 0; i < vertices.Length; i++)
            {
                uv2.Add(new Vector4(packedBiomeID, featureId, 0f, 0f));
            }

            mesh.SetUVs(2, uv2);
            float roughness = Mathf.Clamp01(variant.roughness);
            float roughnessFraction = Mathf.Min(0.999f, Mathf.Max(0f, 1f - roughness));
            float packedScaleRoughness = 10f + roughnessFraction;

            List<Vector4> uv3 = new(vertices.Length);
            for (int i = 0; i < vertices.Length; i++)
            {
                uv3.Add(new Vector4(Mathf.Clamp01(variant.metallic), packedScaleRoughness, 0f, 0f));
            }

            mesh.SetUVs(3, uv3);
            ApplySmoothingAngle(mesh, variant.NormalSmoothingAngle);

            return mesh;
        }

        private static int BuiltInVariantSignature(DPT_ScatterProfile.Variant variant)
        {
            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + (int)variant.builtInPreset;
                hash = (hash * 31) + variant.shapeSeed;
                hash = (hash * 31) + (int)variant.builtInGrassShading;
                hash = (hash * 31) + (int)variant.builtInPebbleStyle;
                hash = (hash * 31) + variant.NormalSmoothingAngle.GetHashCode();
                hash = (hash * 31) + (int)variant.colorMode;
                hash = (hash * 31) + variant.vertexColor.GetHashCode();
                hash = (hash * 31) + variant.roughness.GetHashCode();
                hash = (hash * 31) + variant.metallic.GetHashCode();
                hash = (hash * 31) + variant.emissive.GetHashCode();

                Gradient ramp = variant.heightGradient;
                if (ramp != null)
                {
                    hash = (hash * 31) + (int)ramp.mode;
                    GradientColorKey[] colourKeys = ramp.colorKeys;
                    for (int i = 0; i < colourKeys.Length; i++)
                    {
                        hash = (hash * 31) + colourKeys[i].color.GetHashCode();
                        hash = (hash * 31) + colourKeys[i].time.GetHashCode();
                    }

                    GradientAlphaKey[] alphaKeys = ramp.alphaKeys;
                    for (int i = 0; i < alphaKeys.Length; i++)
                    {
                        hash = (hash * 31) + alphaKeys[i].alpha.GetHashCode();
                        hash = (hash * 31) + alphaKeys[i].time.GetHashCode();
                    }
                }

                return hash;
            }
        }

        private static void DestroyTransientMesh(Mesh mesh)
        {
            if (mesh == null)
            {
                return;
            }

            if (ReleaseSharedMesh(mesh))
            {
                return;
            }

            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(mesh);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        private static int ResolveSubmesh(DPT_ScatterProfile.Variant variant)
        {
            return variant == null ||
                   variant.meshSource != DPT_ScatterProfile.ScatterMeshSource.CustomMesh
                ? 0
                : Mathf.Max(0, variant.submesh);
        }

        private static bool Valid(DPT_ScatterProfile.Variant v, Mesh mesh, Material material, int submesh)
        {
            return v != null && mesh != null && material != null &&
            submesh >= 0 && submesh < mesh.subMeshCount && material.enableInstancing;
        }

        private static Bounds TransformBounds(Bounds b, Matrix4x4 m)
        {
            Vector3 e = b.extents;
            Vector3 x = m.MultiplyVector(new Vector3(e.x, 0, 0)), y = m.MultiplyVector(new Vector3(0, e.y, 0)), z = m.MultiplyVector(new Vector3(0, 0, e.z));
            return new Bounds(m.MultiplyPoint3x4(b.center), new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
                Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y), Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z)) * 2);
        }
        private void BeginCamera(ScriptableRenderContext context, Camera camera) { Draw(camera); }
        private void BeginBuiltinCamera(Camera camera)
        {
            if (GraphicsSettings.currentRenderPipeline == null)
            {
                Draw(camera);
            }
        }
        private void Draw(Camera camera)
        {
            _ = PrepareAndRender(camera, true);
        }

        internal static bool IsSourceInCameraStage(GameObject source, Camera camera)
        {
#if UNITY_EDITOR
            return UnityEditor.SceneManagement.StageUtility.IsGameObjectRenderedByCamera(source, camera);
#else
            return true;
#endif
        }

        private int PrepareAndRender(Camera camera, bool submit)
        {
            if (!isActiveAndEnabled || profile == null || !SystemInfo.supportsInstancing || camera == null ||
                (!Application.isPlaying && !editorPreview) || EditorPreviewHidden || (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView))
            {
                return 0;
            }

            PrepareFrustum(camera, planes);
            PrepareWindFade(camera);
            drawMeshes.Clear(); drawDensities.Clear();
            bool useGpu = submit && GpuAvailable(camera);
            refreshedGpuMaterials.Clear();
            if (useGpu)
            {
                for (int p = 0; p < 6; p++)
                {
                    gpuPlanes[p] = new Vector4(planes[p].normal.x, planes[p].normal.y, planes[p].normal.z, planes[p].distance);
                }
            }

            Vector3 cameraPosition = camera.transform.position;
            if (profile.maximumDistance < 0f)
            {
                return 0;
            }

            float maximumDistanceSquared = profile.maximumDistance * profile.maximumDistance;
#if UNITY_EDITOR
            BeginEditorRenderingCapture(camera, submit);
            try
            {
#endif
            float transitionWidth = Mathf.Max(0f, profile.lodTransitionDistance);
            float farDensity = Mathf.Clamp01(profile.farDensity);
            int drawCount = 0;
            float maximumInteractionDistance = MaximumInteractionDistance();
            GpuDrawContext gpuContext = default;
            foreach (Tile tile in tiles)
            {
                if (tile.source == null || !tile.source.gameObject.activeInHierarchy || tile.renderer == null || !tile.renderer.enabled ||
                    (camera.cullingMask & (1 << tile.source.gameObject.layer)) == 0 || !IsSourceInCameraStage(tile.source.gameObject, camera) || tile.source.sharedMesh != tile.mesh ||
                    (tile.source.transform.localToWorldMatrix != tile.matrix && !(useGpu && CanFollowMotion(tile))))
                {
                    continue;
                }
                Bounds drawBounds = tile.bounds;
                if (useGpu && tile.source.transform.localToWorldMatrix != tile.matrix)
                {
                    drawBounds = TransformBounds(drawBounds, tile.source.transform.localToWorldMatrix * tile.matrix.inverse);
                }

                drawBounds.Expand(maximumInteractionDistance * 2);
                if (tile.meshBatches.Count == 0 ||
                    drawBounds.SqrDistance(cameraPosition) > maximumDistanceSquared ||
                    (shadows == ShadowCastingMode.Off && !GeometryUtility.TestPlanesAABB(planes, drawBounds)))
                {
                    continue;
                }

                Material terrainMaterial = tile.renderer.sharedMaterial;
#if UNITY_EDITOR
                if (editorRenderRecording) editorRenderTile = tile;
#endif
                int layer = tile.source.gameObject.layer;
                uint renderingLayerMask = tile.renderer.renderingLayerMask;
                if (useGpu)
                {
                    drawCount += DrawTileGpu(tile, camera, ref gpuContext);
                    if (tile.gpuBatches != null && tile.gpuBatches.Count == tile.meshBatches.Count)
                    {
                        continue;
                    }
                }

                foreach (Batch batch in tile.meshBatches)
                {
                    if (!BatchHasMeshes(batch))
                    {
                        continue;
                    }

                    if (ParticleDefinitionAt(batch.definitionIndex) == null)
                    {
                        continue;
                    }

                    if (useGpu && ((tile.gpuBatches != null && tile.gpuBatches.Contains(batch)) ||
                        (tile.gpuWork != null && GpuMaterialSupported(batch.material))))
                    {
                        continue;
                    }

                    Bounds interactionBounds = batch.bounds;
                    interactionBounds.Expand(InteractionDistance(batch) * 2);
                    float distanceSquared = interactionBounds.SqrDistance(cameraPosition);
                    bool visible = GeometryUtility.TestPlanesAABB(planes, interactionBounds) && shadows != ShadowCastingMode.ShadowsOnly;
                    if (distanceSquared > maximumDistanceSquared || (!visible && shadows == ShadowCastingMode.Off))
                    {
                        continue;
                    }

                    (DPT_ScatterProfile.Variant variant, bool windEnabled, int biomeID) key = (batch.variant, batch.windEnabled, batch.biomeID);
                    if (!drawMeshes.TryGetValue(key, out (Mesh near, Mesh far, int submesh) meshes))
                    {
                        meshes = (ResolveNearMesh(batch.variant, batch.windEnabled, batch.biomeID, variantSignatures),
                            ResolveFarMesh(batch.variant, batch.windEnabled, batch.biomeID, variantSignatures),
                            ResolveSubmesh(batch.variant));
                        drawMeshes.Add(key, meshes);
                    }
                    Mesh nearMesh = meshes.near, farMesh = meshes.far;
                    int submesh = meshes.submesh;

                    bool nearValid = Valid(batch.variant, nearMesh, batch.material, submesh);
                    bool farValid = farMesh != null && Valid(batch.variant, farMesh, batch.material, submesh);
                    if (!nearValid && !farValid)
                    {
                        continue;
                    }
                    float distance = Mathf.Sqrt(distanceSquared);
                    float lodT;
                    if (transitionWidth <= 0.0001f)
                    {
                        lodT = distance >= profile.lodDistance ? 1f : 0f;
                    }
                    else
                    {
                        float transitionStart = profile.lodDistance - (transitionWidth * 0.5f);
                        float transitionEnd = profile.lodDistance + (transitionWidth * 0.5f);
                        float rawT = Mathf.InverseLerp(transitionStart, transitionEnd, distance);
                        lodT = rawT * rawT * (3f - (2f * rawT));
                    }

                    float lodDensity = Mathf.Lerp(1f, farDensity, lodT);
                    (Material terrainMaterial, int biomeID) densityKey = (terrainMaterial, batch.biomeID);
                    if (!drawDensities.TryGetValue(densityKey, out float liveDensity))
                    {
                        liveDensity = LiveScatterDensity(terrainMaterial, batch.biomeID);
                        drawDensities.Add(densityKey, liveDensity);
                    }
                    float density = lodDensity * liveDensity;
                    if (batch.staticScatter)
                    {
                        density = lodDensity;
                    }

                    batch.shrinkDensity = density;
                    batch.shrinkRange = profile.fadeLiveScatter && !batch.staticScatter &&
                        batch.material.HasProperty("_DPT_ScatterFadeSupport") && batch.material.GetFloat("_DPT_ScatterFadeSupport") > 0.5f
                        ? Mathf.Min(Mathf.Clamp(profile.liveScatterFadeRange, 0.01f, 1f),
                            Mathf.Min(Mathf.Clamp01(liveDensity), 1f - Mathf.Clamp01(liveDensity))) * lodDensity : 0;
                    int retainedCount = density <= 0 ? 0 : Mathf.FloorToInt(batch.matrices.Length * Mathf.Clamp01(density + batch.shrinkRange));
                    if (retainedCount <= 0)
                    {
                        continue;
                    }

                    int farCount = farValid
                        ? Mathf.Clamp(Mathf.RoundToInt(retainedCount * lodT), 0, retainedCount)
                        : 0;
                    int nearCount = retainedCount - farCount;

                    if (!nearValid && farValid)
                    {
                        farCount = retainedCount;
                        nearCount = 0;
                    }

                    if (visible)
                    {
                        drawCount += (farCount > 0 ? 1 : 0) + (nearCount > 0 ? 1 : 0);
                    }

                    RenderParams parameters = new(batch.material)
                    {
                        camera = camera,
                        worldBounds = interactionBounds,
                        layer = layer,
                        renderingLayerMask = renderingLayerMask,
                        shadowCastingMode = ShadowCastingMode.Off,
                        receiveShadows = receiveShadows,
                        lightProbeUsage = LightProbeUsage.Off
                    };
                    if (batch.staticScatter)
                    {
                        staticScatterProperties ??= new MaterialPropertyBlock();
                        staticScatterProperties.SetFloat(EnableDynamic, 0f);
                        parameters.matProps = staticScatterProperties;
                    }

                    if (submit && visible && farCount > 0)
                    {
                        parameters.matProps = DrawProperties(batch, farMesh, true, 0, farCount);
                        Graphics.RenderMeshInstanced(
                            parameters,
                            farMesh,
                            submesh,
                            batch.matrices,
                            farCount,
                            0);
#if UNITY_EDITOR
                        if (editorRenderRecording) RecordEditorCpuDraw(batch, farMesh, batch.material, true, false, farCount);
#endif
                    }

                    if (submit && visible && nearCount > 0)
                    {
                        parameters.matProps = DrawProperties(batch, nearMesh, false, farCount, nearCount);
                        Graphics.RenderMeshInstanced(
                            parameters,
                            nearMesh,
                            submesh,
                            batch.matrices,
                            nearCount,
                            farCount);
#if UNITY_EDITOR
                        if (editorRenderRecording) RecordEditorCpuDraw(batch, nearMesh, batch.material, false, false, nearCount);
#endif
                    }
                    drawCount += DrawBatchShadows(batch, nearMesh, farValid ? farMesh : null, submesh, nearCount, farCount,
                        distance, parameters, submit);
                }
            }
            return drawCount;
#if UNITY_EDITOR
            }
            finally
            {
                EndEditorRenderingCapture();
            }
#endif
        }

#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            UnityEditor.EditorApplication.playModeStateChanged -= HandleRendererPlayModeChanged;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= ResetRendererState;
            UnityEditor.EditorApplication.quitting -= ResetRendererState;
        }
#endif
    }
}
