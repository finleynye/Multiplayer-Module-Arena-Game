using DPT.Core.Editor;
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif
namespace DPT.Vertex3DTerrain.Editor
{
    public partial class DPT_Vertex3DTerrainUI : EditorWindow
    {
        private const string Version = "1.0.0";
        private const string WindowTitle = "Vertex 3D Terrain";
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        public static DPT_Vertex3DTerrainUI Instance { get; private set; }
        public enum GeometryToolMode { None, Sculpt, Inflate, Smooth, Grab, Cave, CleanUp, Path, FaceMask }
        public enum SurfaceToolMode { None, Paint, Dusting, Fill, Smear, Blend, Gradient, Eyedropper }
        public enum PrimaryToolMode { None, Paint, Dusting, Fill, Smear, BiomeBlend, Sculpt, Inflate, Grab, Cave, Gradient, Smooth, CleanUp, Path, Eyedropper, FaceMask }
        public enum GradientSubMode { ConeVolume, DirectionalLine, WholeAltitude, WholeSlope }

        public bool isFaceMaskMode = false;
        public bool isPathMode = false;
        public bool isInflateMode = false;
        public bool isGradientMode = false;
        public bool allowCaveConnections = true;

        public DPT_FaceMaskTool faceMaskTool = new();
        public int TotalMaskedFaceCount => faceMaskTool != null ? faceMaskTool.TotalMaskedFaceCount : 0;
        public Dictionary<GameObject, HashSet<int>> MaskedFacesByTile => faceMaskTool?.maskedFacesByTile;
        public float MaskExtrudeHeight { get => faceMaskTool.maskExtrudeHeight; set => faceMaskTool.maskExtrudeHeight = value; }
        public float MaskTaper { get => faceMaskTool.maskTaper; set => faceMaskTool.maskTaper = value; }
        public bool MaskExtrudeUpY { get => faceMaskTool.maskExtrudeUpY; set => faceMaskTool.maskExtrudeUpY = value; }
        public ExtrudeShapeMode ExtrudeShapeMode { get => faceMaskTool.extrudeShapeMode; set => faceMaskTool.extrudeShapeMode = value; }
        public PillarExtrudeSettings PillarSettings => faceMaskTool?.pillarSettings;
        public ArchExtrudeSettings ArchSettings => faceMaskTool?.archSettings;
        public BoulderExtrudeSettings BoulderSettings => faceMaskTool?.boulderSettings;
        public float MaskSlopeMinAngle { get => faceMaskTool.maskSlopeMinAngle; set => faceMaskTool.maskSlopeMinAngle = value; }
        public float MaskSlopeMaxAngle { get => faceMaskTool.maskSlopeMaxAngle; set => faceMaskTool.maskSlopeMaxAngle = value; }
        public int MaskSelectBiomeID { get => faceMaskTool.maskSelectBiomeID; set => faceMaskTool.maskSelectBiomeID = value; }
        public DPT_FaceMaskTool.MaskSelectionMode MaskSelectionMode { get => faceMaskTool.maskSelectionMode; set => faceMaskTool.maskSelectionMode = value; }
        public void RecordMaskUndo(string label)
        {
            faceMaskTool.RecordMaskUndo(this, label);
        }

        public void SaveMaskState()
        {
            faceMaskTool.SaveMaskState();
        }

        public void SyncMaskFromSerialized()
        {
            faceMaskTool.SyncMaskFromSerialized();
        }

        public void AddFaceToMask(GameObject tileGo, int triIdx)
        {
            faceMaskTool.AddFaceToMask(tileGo, triIdx);
        }

        public void RemoveFaceFromMask(GameObject tileGo, int triIdx)
        {
            faceMaskTool.RemoveFaceFromMask(tileGo, triIdx);
        }

        public void ClearMask()
        {
            faceMaskTool.ClearMask(this);
        }

        public GeometryToolMode ActiveGeometryMode
        {
            get
            {
                if (isFaceMaskMode)
                {
                    return GeometryToolMode.FaceMask;
                }

                if (isPathMode)
                {
                    return GeometryToolMode.Path;
                }

                if (isInflateMode)
                {
                    return GeometryToolMode.Inflate;
                }

                return brushSettings.isCaveMode
                    ? GeometryToolMode.Cave
                    : brushSettings.isGrabMode
                    ? GeometryToolMode.Grab
                    : brushSettings.isSculptMode
                    ? GeometryToolMode.Sculpt
                    : brushSettings.isSmoothMode
                    ? GeometryToolMode.Smooth
                    : brushSettings.isCleanupMode ? GeometryToolMode.CleanUp : GeometryToolMode.None;
            }
            set
            {
                if (ActiveGeometryMode != value) DPT_GroundBrushUtility.FinishActiveInteraction();
                isFaceMaskMode = value == GeometryToolMode.FaceMask;
                isPathMode = value == GeometryToolMode.Path;
                isInflateMode = value == GeometryToolMode.Inflate;
                brushSettings.isCaveMode = value == GeometryToolMode.Cave;
                brushSettings.isGrabMode = value == GeometryToolMode.Grab;
                brushSettings.isSculptMode = value == GeometryToolMode.Sculpt;
                brushSettings.isSmoothMode = value == GeometryToolMode.Smooth;
                brushSettings.isCleanupMode = value == GeometryToolMode.CleanUp;

                if (value != GeometryToolMode.None)
                {
                    if (value == GeometryToolMode.Path || value == GeometryToolMode.FaceMask || isGradientMode)
                    {
                        ActiveSurfaceMode = SurfaceToolMode.None;
                    }

                    if (value == GeometryToolMode.Path)
                    {
                        brushSettings.enableMultiBiomeBrush = false;
                    }
                }
                UpdateBrushActiveState();
            }
        }

        public SurfaceToolMode ActiveSurfaceMode
        {
            get
            {
                if (brushSettings.isEyedropperMode)
                {
                    return SurfaceToolMode.Eyedropper;
                }

                if (isGradientMode)
                {
                    return SurfaceToolMode.Gradient;
                }

                if (brushSettings.isDustingMode)
                {
                    return SurfaceToolMode.Dusting;
                }

                return brushSettings.isBlendMode
                    ? SurfaceToolMode.Blend
                    : brushSettings.isSmearMode
                    ? SurfaceToolMode.Smear
                    : brushSettings.isFillMode
                    ? SurfaceToolMode.Fill
                    : brushSettings.isPaintMode ? SurfaceToolMode.Paint : SurfaceToolMode.None;
            }
            set
            {
                if (ActiveSurfaceMode != value) DPT_GroundBrushUtility.FinishActiveInteraction();
                if (isGradientMode && value != SurfaceToolMode.Gradient)
                {
                    DPT_SurfaceGradientUtility.CancelGradientSceneInteraction();
                    DPT_SurfaceGradientUtility.RestoreConeGradientPreview();
                }
                brushSettings.isEyedropperMode = value == SurfaceToolMode.Eyedropper;
                isGradientMode = value == SurfaceToolMode.Gradient;
                brushSettings.isBlendMode = value == SurfaceToolMode.Blend;
                brushSettings.isSmearMode = value == SurfaceToolMode.Smear;
                brushSettings.isFillMode = value == SurfaceToolMode.Fill;
                brushSettings.isDustingMode = value == SurfaceToolMode.Dusting;
                if (value != SurfaceToolMode.Dusting)
                {
                    brushSettings.dustingFillMode = false;
                }
                brushSettings.isPaintMode = value is SurfaceToolMode.Paint or SurfaceToolMode.Dusting;

                if (value != SurfaceToolMode.None)
                {
                    if (value == SurfaceToolMode.Gradient || isPathMode || isFaceMaskMode)
                    {
                        ActiveGeometryMode = GeometryToolMode.None;
                    }
                }
                UpdateBrushActiveState();
            }
        }

        public void UpdateBrushActiveState()
        {
            brushSettings.isBrushActive = (ActiveGeometryMode != GeometryToolMode.None) || (ActiveSurfaceMode != SurfaceToolMode.None);
        }

        public PrimaryToolMode ActiveToolMode
        {
            get => !brushSettings.isBrushActive
                    ? PrimaryToolMode.None
                    : ActiveGeometryMode != GeometryToolMode.None
                    ? ActiveGeometryMode switch
                    {
                        GeometryToolMode.FaceMask => PrimaryToolMode.FaceMask,
                        GeometryToolMode.Path => PrimaryToolMode.Path,
                        GeometryToolMode.Cave => PrimaryToolMode.Cave,
                        GeometryToolMode.Grab => PrimaryToolMode.Grab,
                        GeometryToolMode.Sculpt => PrimaryToolMode.Sculpt,
                        GeometryToolMode.Inflate => PrimaryToolMode.Inflate,
                        GeometryToolMode.Smooth => PrimaryToolMode.Smooth,
                        GeometryToolMode.CleanUp => PrimaryToolMode.CleanUp,
                        _ => PrimaryToolMode.None
                    }
                    : ActiveSurfaceMode switch
                    {
                        SurfaceToolMode.Eyedropper => PrimaryToolMode.Eyedropper,
                        SurfaceToolMode.Gradient => PrimaryToolMode.Gradient,
                        SurfaceToolMode.Blend => PrimaryToolMode.BiomeBlend,
                        SurfaceToolMode.Smear => PrimaryToolMode.Smear,
                        SurfaceToolMode.Fill => PrimaryToolMode.Fill,
                        SurfaceToolMode.Dusting => PrimaryToolMode.Dusting,
                        SurfaceToolMode.Paint => PrimaryToolMode.Paint,
                        _ => PrimaryToolMode.None
                    };
            set
            {
                if (value == PrimaryToolMode.None)
                {
                    ActiveGeometryMode = GeometryToolMode.None;
                    ActiveSurfaceMode = SurfaceToolMode.None;
                }
                else if (value is PrimaryToolMode.Sculpt or PrimaryToolMode.Inflate or PrimaryToolMode.Smooth or PrimaryToolMode.Grab or PrimaryToolMode.Cave or PrimaryToolMode.CleanUp or PrimaryToolMode.Path or PrimaryToolMode.FaceMask)
                {
                    ActiveGeometryMode = value switch
                    {
                        PrimaryToolMode.FaceMask => GeometryToolMode.FaceMask,
                        PrimaryToolMode.Path => GeometryToolMode.Path,
                        PrimaryToolMode.Cave => GeometryToolMode.Cave,
                        PrimaryToolMode.Grab => GeometryToolMode.Grab,
                        PrimaryToolMode.Sculpt => GeometryToolMode.Sculpt,
                        PrimaryToolMode.Inflate => GeometryToolMode.Inflate,
                        PrimaryToolMode.Smooth => GeometryToolMode.Smooth,
                        PrimaryToolMode.CleanUp => GeometryToolMode.CleanUp,
                        _ => GeometryToolMode.None
                    };
                }
                else
                {
                    ActiveSurfaceMode = value switch
                    {
                        PrimaryToolMode.Eyedropper => SurfaceToolMode.Eyedropper,
                        PrimaryToolMode.Gradient => SurfaceToolMode.Gradient,
                        PrimaryToolMode.BiomeBlend => SurfaceToolMode.Blend,
                        PrimaryToolMode.Smear => SurfaceToolMode.Smear,
                        PrimaryToolMode.Fill => SurfaceToolMode.Fill,
                        PrimaryToolMode.Dusting => SurfaceToolMode.Dusting,
                        PrimaryToolMode.Paint => SurfaceToolMode.Paint,
                        _ => SurfaceToolMode.None
                    };
                }
            }
        }
        public List<SplineNode> splineNodes = new();
        public int selectedSplineNode = -1;
        public bool isSplineClosed = false;
        public float splineRoadWidth = 4.0f;
        public float splineFalloffWidth = 2.0f;
        public float splineEdgeSmoothing = 0.5f;
        public float splineFlattenStrength = 1.0f;
        public SplineSculptMode splineSculptMode = SplineSculptMode.GradeAndLevel;
        public float splineHeightOffset = 0.0f;
        public SplineCrossSection splineCrossSection = SplineCrossSection.Flat;
        public float splineCrownHeight = 0.25f;
        public float splineTrenchDepth = 1.5f;
        public float splineStepHeight = 0.3f;
        [Range(0.05f, 0.5f)] public float splineStepRiserBevel = 0.2f;
        public float splineMaxVerticalDistance = 10.0f;
        public bool splineUseGradient = false;
        public BiomeGradientRamp splineGradientRamp = new();
        public bool splineEnableShoulder = false;
        public int splineShoulderBiomeID = 0;
        [Range(0.05f, 0.75f)] public float splineShoulderWidthFraction = 0.35f;
        [Range(0.01f, 1.0f)] public float splineBankBlend = 0.5f;
        public bool isTunnelMode = false;
        public bool isBridgeMode = false;
        private bool IsVolumePathMode => isTunnelMode || isBridgeMode;
        public float tunnelRadius = 3.0f;
        private float SplinePathWidth
        {
            get => IsVolumePathMode ? tunnelRadius * 2f : splineRoadWidth;
            set
            {
                if (IsVolumePathMode) tunnelRadius = value * 0.5f;
                else splineRoadWidth = value;
            }
        }
        private float SplinePathHalfWidth => SplinePathWidth * 0.5f;
        private float SplinePathMinWidth => IsVolumePathMode ? 1f : 0.5f;
        private float SplinePathMaxWidth => IsVolumePathMode ? 60f : 200f;

        public float tunnelMinCoverDepth = 2.0f;
        public bool tunnelPaintWhileCarving = true;
        public TunnelProfileShape tunnelProfileShape = TunnelProfileShape.Circle;
        public BridgeProfileShape bridgeProfileShape = BridgeProfileShape.FlatDeck;
        private bool _isDraggingSplineNode = false;
        private Vector3 _lastRepaintedSplinePoint;

        [System.Serializable]
        public class TerrainTileEntry
        {
            public GameObject tile;
            public bool isActive = true;
            public bool isPaintable = true;
            public bool isSculptable = true;

            public TerrainTileEntry() { }
            public TerrainTileEntry(GameObject go, bool active = true, bool paint = true, bool sculpt = true)
            {
                tile = go;
                isActive = active;
                isPaintable = paint;
                isSculptable = sculpt;
            }
        }

        public GameObject targetObject;
        public List<TerrainTileEntry> targetTiles = new();
        public DPT_BiomeLibrary groundLibrary;
        public GroundBrushSettings brushSettings = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        public static readonly Color LightLimeGreen = new(0.68f, 0.96f, 0.38f);
        public GradientSubMode gradientSubMode = GradientSubMode.ConeVolume;
        public bool isConeVolumeActive = false;
        public Vector3 ConeTopPos = Vector3.zero;
        public Vector3 ConeBottomPos = Vector3.down * 30f;
        public float ConeTopRadius = 5.0f;
        public float ConeBottomRadius = 35.0f;
        public float ConeTiltAngle = 0f;
        public float ConeTiltDirection = 0f;
        public BiomeGradientRamp biomeGradientRamp = new();
        public BiomeGradientRamp directionalBiomeRamp;
        public BiomeGradientRamp slopeBiomeRamp;
        [SerializeField] private bool directionalRampInitialized;
        [SerializeField] private bool slopeRampInitialized;
        public BiomeGradientRamp altitudeBiomeRamp;
        [SerializeField] private bool altitudeRampInitialized;
        public bool altitudeFitTerrainHeights = true;
        public float altitudeBottomHeight = 0f;
        public float altitudeTopHeight = 100f;
        public bool gradientEnableSlopeFilter = false;
        public int gradientSlopeBiomeID = 2;
        public float gradientSlopeThresholdAngle = 45f;
        public float gradientSlopeSharpness = 1.2f;
        public float coneEdgeFalloff = 0.20f;
        public bool liveGradientPreview = true;
        public bool directionalGradientPreview;
        public bool altitudeGradientPreview;
        public bool slopeGradientPreview;
        public bool directionalGradientHasLine;
        public Vector3 directionalGradientStart;
        public Vector3 directionalGradientEnd;
        public bool gradientSubdivideBoundaries = true;
        public int gradientSecondaryGroundID = 1;
        [Range(0.1f, 5f)] public float gradientSharpness = 1.0f;
        [Range(0.01f, 1f)] public float gradientStrength = 1.0f;
        [Range(10f, 80f)] public float slopeAngleThreshold = 45f;
        public int palettePageIndex = 0;
        public bool autoRampAsFixed = false;
        private readonly List<bool> groupFoldouts = new() { true, true, true, true, true, true, true, true };
        private int dragSourceIndex = -1;
        private int dragTargetIndex = -1;
        private int editingGroundID = 0;
        public List<int> selectedGroundIDs = new() { 0 };
        [SerializeField] private bool showGroundEditor = true;
        [Range(16, 256)] public int aoSamples = 64;
        [Range(0.1f, 10f)] public float aoMaxDistance = 2.0f;
        [Range(0.1f, 3f)] public float aoIntensity = 1.0f;
        private enum TerrainCreationType { FlatTerrain, Planet, FloatingIsland }
        [SerializeField] private TerrainCreationType terrainCreationType = TerrainCreationType.FlatTerrain;
        [SerializeField] private bool showCreateTerrainPanel = false;
        [SerializeField] private bool liveCreationPreview = true;
        public bool surfaceVariationEnabled = false;
        public int surfaceNoiseSeed = 12345;
        public float surfaceNoiseStrength = 2.0f;
        public float surfaceNoiseFeatureSize = 30.0f;
        [Range(1, 6)] public int surfaceNoiseOctaves = 3;
        [System.NonSerialized] private Mesh _creationPreviewMesh;
        [System.NonSerialized] private Material _creationPreviewMaterial;
        [System.NonSerialized] private int _creationPreviewHash = int.MinValue;
        public string newTerrainName = "Terrain_Tile_0_0";
        public int newTerrainBiomeID = 0;
        public int newPlanetoidBiomeID = 0;
        public int newIslandTopBiomeID = 0;
        public int newIslandBottomBiomeID = 0;
        public float newIslandBiomeBlendWidth = 3f;
        public float newTerrainSize = 30f;
        public float NewTerrainWidth => newTerrainSize;
        public float NewTerrainLength => newTerrainSize;
        public int newTerrainResolution = 64;
        public bool newTerrainHighDensityBorders = false;
        public TerrainShapePreset newTerrainPreset = TerrainShapePreset.FlatPlane;
        public SurfaceSpawnPosition newTerrainSpawnPos = SurfaceSpawnPosition.WorldOrigin;
        public Vector3 newTerrainSpawnOffset = Vector3.zero;
        public string newPlanetoidName = "Planetoid_00";
        public SurfaceSpawnPosition newPlanetoidSpawnPos = SurfaceSpawnPosition.WorldOrigin;
        [UnityEngine.Serialization.FormerlySerializedAs("newPlanetoidCenter")]
        public Vector3 newPlanetoidSpawnOffset = Vector3.zero;
        public float newPlanetoidRadius = 100f;
        public PlanetoidStructure newPlanetoidStructure = PlanetoidStructure.SingleMesh;
        public SingleMeshPlanetoidShape newSingleMeshPlanetoidShape = SingleMeshPlanetoidShape.Sphere;
        [Range(0f, 1f)] public float newSingleMeshPlanetoidRoundness = 0.5f;
        public ContinuousSphereTopology newPlanetoidTopology = ContinuousSphereTopology.CubeSphere;
        public int newPlanetoidSubdivisions = 64;
        public int newPlanetoidTilesPerFace = 1;
        public float newPlanetoidTileSize = 30f;
        public int newPlanetoidTileResolution = 64;
        public bool newPlanetoidHighDensityBorders = false;
        public PlanetoidShapePreset newPlanetoidPreset = PlanetoidShapePreset.Planetoid;
        public string newIslandName = "Floating_Island_00";
        public float newIslandWidth = 60f;
        public float newIslandLength = 60f;
        public float newIslandDepth = 45f;
        public int newIslandResolution = 64;
        public IslandBottomShape newIslandBottomShape = IslandBottomShape.PointedSpire;
        public IslandPlateauShape newIslandPlateauShape = IslandPlateauShape.Circular;
        public float newIslandNoise = 0.35f;
        public bool newIslandRoundEdges = false;
        public float newIslandEdgeRoundness = 2.0f;
        public TerrainShapePreset newIslandTopPreset = TerrainShapePreset.FlatPlane;
        public SurfaceSpawnPosition newIslandSpawnPos = SurfaceSpawnPosition.WorldOrigin;
        public Vector3 newIslandSpawnOffset = Vector3.zero;
        private bool foldoutLOD = false;
        private int lodChunkGrid = 2;
        private float lod1Ratio = 0.50f;
        private float lod2Ratio = 0.20f;
        private float lodAggression = .35f;
        private float lod0ScreenHeight = 0.60f;
        private float lod1ScreenHeight = 0.25f;
        private float lod2ScreenHeight = 0.08f;
        private bool lodAddCollider = true;
        private bool lodHideOriginal = true;
        private bool foldoutTarget = true;
        private bool foldoutBrush = true;
        private bool foldoutAO = false;
        private bool foldoutOutput = true;
        private bool foldoutShortcuts = false;
        private bool foldoutGrounds = true;

        private Vector2 singleScrollPos;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static GUIStyle _richLabelStyle;
        public static GUIStyle RichLabelStyle
        {
            get
            {
                _richLabelStyle ??= new GUIStyle(EditorStyles.label) { richText = true };
                return _richLabelStyle;
            }
        }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<int, Texture2D> gradientTextureCache = new();

        [MenuItem("Tools/DPT Games/Vertex 3D Terrain", false, 50)]
        public static void ShowWindow()
        {
            DPT_Vertex3DTerrainUI window = GetWindow<DPT_Vertex3DTerrainUI>();
            window.titleContent = new GUIContent(DPT_Localization.T(WindowTitle));
            window.minSize = new Vector2(340, 680);
            window.Show();
        }

        private void OnEnable()
        {
            Instance = this;
            faceMaskTool ??= new DPT_FaceMaskTool();
            faceMaskTool.SyncMaskFromSerialized();
            wantsMouseMove = true;
            wantsMouseEnterLeaveWindow = true;
            SceneView.duringSceneGui -= OnSceneGUI;
            SceneView.duringSceneGui += OnSceneGUI;
            SceneView.duringSceneGui -= DrawCreationPreviewSceneGUI;
            SceneView.duringSceneGui += DrawCreationPreviewSceneGUI;
            Undo.undoRedoPerformed -= HandleEndpointSelectionUndo;
            Undo.undoRedoPerformed += HandleEndpointSelectionUndo;
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;
            EditorApplication.hierarchyChanged -= HandleSceneTerrainHierarchyChanged;
            EditorApplication.hierarchyChanged += HandleSceneTerrainHierarchyChanged;
            EditorApplication.playModeStateChanged -= HandleUIPlayModeChanged;
            EditorApplication.playModeStateChanged += HandleUIPlayModeChanged;
            UnityEditor.SceneManagement.EditorSceneManager.activeSceneChangedInEditMode -= HandleSceneSwapped;
            UnityEditor.SceneManagement.EditorSceneManager.activeSceneChangedInEditMode += HandleSceneSwapped;
            EditorApplication.delayCall -= EnsureLibraryLoaded;
            EditorApplication.delayCall += EnsureLibraryLoaded;
            SyncSceneTerrainTiles();
            UpdateTargetFromSelection();

            if (string.IsNullOrEmpty(newTerrainName) || newTerrainName == "Stylized_Terrain")
            {
                newTerrainName = "Terrain_Tile_0_0";
            }
            if (newTerrainSpawnPos == SurfaceSpawnPosition.WorldOrigin && newTerrainSpawnOffset != Vector3.zero)
            {
                newTerrainSpawnPos = SurfaceSpawnPosition.PositionOffset;
            }

            if (newPlanetoidSpawnPos == SurfaceSpawnPosition.WorldOrigin && newPlanetoidSpawnOffset != Vector3.zero)
            {
                newPlanetoidSpawnPos = SurfaceSpawnPosition.PositionOffset;
            }

            if (newIslandSpawnPos == SurfaceSpawnPosition.WorldOrigin && newIslandSpawnOffset != Vector3.zero)
            {
                newIslandSpawnPos = SurfaceSpawnPosition.PositionOffset;
            }

            newPlanetoidTileSize = newPlanetoidRadius * 2f / Mathf.Max(1, newPlanetoidTilesPerFace);
        }

        private void OnEditorUpdate()
        {
            faceMaskTool?.FinishMaskTransformIfIdle(this);
            RefreshSceneTerrainTargetsIfNeeded();
            if (SceneView.lastActiveSceneView != null && !SceneView.lastActiveSceneView.wantsMouseMove)
            {
                SceneView.lastActiveSceneView.wantsMouseMove = true;
            }
        }

        private void HandleUIPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode)
            {
                FinishEndpointSelectionStroke();
                faceMaskTool?.FinishMaskTransform(this);
                _pendingEndpointFacePick = -1;
                foreach (var preview in endpointPreviews) preview.Clear();
                DPT_GroundBrushUtility.EndMouseHoldStroke();
                DPT_GroundBrushUtility.UpdateWorklight(Vector3.zero, Vector3.up, false);
                DPT_SurfaceGradientUtility.RestoreConeGradientPreview();
                DisposeCreationPreview();
                faceMaskTool?.ClearMask(this);
                ClearTextureCache();
                DPT_GroundBrushUtility.CleanupMaterials();
                DPT_FaceMaskTool.CleanupMaterials();
            }
            else if (change == PlayModeStateChange.EnteredEditMode)
            {
                _richLabelStyle = null;
                ClearTextureCache();
                SyncSceneTerrainTiles();
                Repaint();
            }
        }

        private void OnSelectionChange()
        {
            UpdateTargetFromSelection();
        }

        private void HandleSceneSwapped(UnityEngine.SceneManagement.Scene current, UnityEngine.SceneManagement.Scene next)
        {
            FinishEndpointSelectionStroke();
            faceMaskTool?.FinishMaskTransform(this);
            _pendingEndpointFacePick = -1;
            foreach (var preview in endpointPreviews) preview.Clear();
            DPT_SurfaceGradientUtility.CancelGradientSceneInteraction();
            DPT_SurfaceGradientUtility.RestoreGradientPreview();
            targetObject = null;
            targetTiles?.Clear();
            DisposeCreationPreview();
            faceMaskTool?.ClearMask(this);
            faceMaskTool?.ClearEditingMask(this);
            ClearTextureCache();
            DPT_GroundBrushUtility.ClearMeshTopologyCache(null);
            DPT_GroundBrushUtility.ClearMeshGeometryCache(null);
            DPT_SurfaceSculptUtility.ClearBoundaryCategoryCache(null);
            DPT_SurfaceTileManager.ClearNominalDimensionsCache(null);
            DPT_SurfaceMathUtility.ClearAllMathCaches();
            SyncSceneTerrainTiles();
            Repaint();
        }

        private void OnDisable()
        {
            DPT_TerrainHotkeys.CancelRecording();
            _roadPreviewFill.Clear();
            _roadPreviewCenter = null;
            FinishEndpointSelectionStroke();
            faceMaskTool?.FinishMaskTransform(this);
            faceMaskTool?.RestoreMaskTransformTools();
            foreach (var preview in endpointPreviews) preview.Clear();
            Undo.undoRedoPerformed -= HandleEndpointSelectionUndo;
            SceneView.duringSceneGui -= OnSceneGUI;
            SceneView.duringSceneGui -= DrawCreationPreviewSceneGUI;
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.hierarchyChanged -= HandleSceneTerrainHierarchyChanged;
            _sceneTerrainSyncPending = false;
            EditorApplication.playModeStateChanged -= HandleUIPlayModeChanged;
            EditorApplication.delayCall -= EnsureLibraryLoaded;
            EditorApplication.delayCall -= RunQueuedAutoCompileAndBindLibrary;
            EditorApplication.delayCall -= RunQueuedTargetMicroAtlasCompile;
            autoCompileQueued = false;
            microAtlasCompileQueued = false;
            CancelQueuedTargetMicroAtlasCompileAfterInteraction();
            RestorePersistentMicroAtlasAndDisposePreview();
            UnityEditor.SceneManagement.EditorSceneManager.activeSceneChangedInEditMode -= HandleSceneSwapped;
            try { DPT_GroundBrushUtility.FinishActiveInteraction(); }
            finally { sceneSelectionRebuildGuard.Cancel(); }
            DPT_GroundBrushUtility.UpdateWorklight(Vector3.zero, Vector3.up, false);
            DPT_SurfaceGradientUtility.CancelGradientSceneInteraction();
            DPT_SurfaceGradientUtility.RestoreConeGradientPreview();
            DisposeCreationPreview();
            faceMaskTool?.ClearMaskWithoutUndo();
            if (Instance == this) Instance = null;
            ClearTextureCache();
            DPT_GroundBrushUtility.CleanupMaterials();
            DPT_FaceMaskTool.CleanupMaterials();
            DPT_MeshEditingRendering.Restore();
        }

        private void OnDestroy()
        {
            DisposeCreationPreview();
            faceMaskTool?.DisposeUndoState();
        }

        private void ClearTextureCache()
        {
            foreach (KeyValuePair<int, Texture2D> kvp in gradientTextureCache)
            {
                if (kvp.Value != null)
                {
                    DestroyImmediate(kvp.Value);
                }
            }
            gradientTextureCache.Clear();
        }

        private void EnsureLibraryLoaded()
        {
            if (this == null)
            {
                return;
            }

            if (groundLibrary == null)
            {
                string[] guids = AssetDatabase.FindAssets("t:DPT_BiomeLibrary");
                if (guids.Length > 0)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[0]);
                    groundLibrary = AssetDatabase.LoadAssetAtPath<DPT_BiomeLibrary>(path);
                }

                if (groundLibrary == null)
                {
                    string dir = "Assets/DPTGames/Vertex_3D_Terrain/Data";
                    string path = dir + "/GroundLibrary_Default.asset";
                    groundLibrary = AssetDatabase.LoadAssetAtPath<DPT_BiomeLibrary>(path);

                    if (groundLibrary == null)
                    {
                        groundLibrary = CreateInstance<DPT_BiomeLibrary>();
                        groundLibrary.PopulateDefaultsIfEmpty();

                        EnsureDirectoryExists(dir);
                        AssetDatabase.CreateAsset(groundLibrary, path);
                        AssetDatabase.SaveAssets();
                    }
                }
            }

            if (groundLibrary != null)
            {
                if (groundLibrary.terrainBiomes == null || groundLibrary.terrainBiomes.Count == 0)
                {
                    groundLibrary.PopulateDefaultsIfEmpty();
                    EditorUtility.SetDirty(groundLibrary);
                }
                if (groundLibrary.directBiomes == null || groundLibrary.directBiomes.Count == 0)
                {
                    groundLibrary.PopulateDirectDefaultsIfEmpty();
                    EditorUtility.SetDirty(groundLibrary);
                }
            }
        }

        private void OnGUI()
        {
            if (groundLibrary == null)
            {
                EnsureLibraryLoaded();
            }

            DPT_TooltipHelper.ResetOnLayout();

            Event e = Event.current;
            if (ProcessKeyboardShortcuts(e, isSceneView: false))
            {
                return;
            }

            using var responsiveLayout = new DPT_ResponsiveGUI.WindowScope(position.width);
            DPT_CoreGUI.DrawDPTHeader(
                DPT_Localization.T("VERTEX 3D TERRAIN"),
                DPT_Localization.DocumentationUrl,
                new GUIContent(DPT_Localization.T("Documentation"), DPT_Localization.T("Open the Vertex 3D Terrain documentation.")),
                DPT_Localization.DrawLanguageButtons,
                DPT_Localization.LanguageButtonsWidth);
            singleScrollPos = EditorGUILayout.BeginScrollView(singleScrollPos);

            DrawTargetSection();
            DrawBrushSection();

            EditorGUILayout.Space(4);
            DrawGroundsSection(DPT_ResponsiveGUI.AvailableWidth);

            if (groundLibrary != null)
            {
                DrawSelectedGroundEditor();
            }

            if (groundLibrary != null &&
                brushSettings.pipelineMode == SurfacePipelineMode.TerrainAtlas)
            {
                DPT_BiomeScatterEditor.DrawGlobalSettings(
                    groundLibrary,
                    targetObject);
            }

            EditorGUILayout.Space(6);

            if (brushSettings.pipelineMode == SurfacePipelineMode.DirectVertexColor)
            {
                DrawAOBakerSection();
            }

            DrawLODSection();
            DrawOutputSettingsSection();

            EditorGUILayout.Space(6);
            DrawShortcutsCheatSheet();

            EditorGUILayout.EndScrollView();
            DPT_ResponsiveGUI.ObserveViewport(GUILayoutUtility.GetLastRect());
        }

        private static void EnsureDirectoryExists(string assetFolder)
        {
            DPT_SurfaceIOUtility.EnsureDirectoryExists(assetFolder);
        }
    }
}
