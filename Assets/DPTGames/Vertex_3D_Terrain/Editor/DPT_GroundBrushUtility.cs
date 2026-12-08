using DPT.Core.Editor;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DPT.Vertex3DTerrain.Editor
{
#if !UNITY_6000_7_OR_NEWER
    [InitializeOnLoad]
#endif
    public static partial class DPT_GroundBrushUtility
    {
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeLoaded]
        private static void InitializeStaticLifecycle()
#else
        static DPT_GroundBrushUtility()
#endif
        {
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _isMouseHolding = false;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Action _finishActiveInteraction;

        internal static void FinishActiveInteraction()
        {
            Action finish = _finishActiveInteraction;
            _finishActiveInteraction = null;
            try
            {
                if (finish != null) finish();
                else EndMouseHoldStroke();
            }
            finally
            {
                if (DPT_BrushMeshCache.StrokeActive) DPT_BrushMeshCache.EndStroke();
            }
        }

        internal static void CancelActiveInteractionTracking()
        {
            _finishActiveInteraction = null;
            _isMouseHolding = false;
            _currentGrabSession = null;
            _hasGeometryModified = false;
            _hasAnyBrushModified = false;
            _strokeTiles.Clear();
            DPT_BrushMeshCache.EndStroke();
        }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _isStationaryHoldActive = false;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3 _initialHitPoint = Vector3.zero;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3 _lockedPlanarCenter = Vector3.zero;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3 _currentHoldWorldPos = Vector3.zero;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3 _currentHoldWorldNormal = Vector3.up;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3 _initialHitNormal = Vector3.up;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector2 _holdScreenPos = Vector2.zero;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static SculptAction _holdSculptAction = SculptAction.Raise;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _isHoldSmooth = false;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _isHoldSculpt = false;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _isHoldPaint = false;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _isHoldCave = false;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _isHoldBiomeBlend = false;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _isHoldGradient = false;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static GroundBrushSettings _holdSettings = null;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static DPT_BiomeLibrary _holdLibrary = null;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static GameObject _holdTargetObj = null;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Mesh _holdTargetMesh = null;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Action _holdOnMeshModified = null;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static double _lastHoldStrokeTime = 0;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static double _lastDynTopoSubdivideTime = 0;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3? _lastDynTopoPaintPos = null;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<Vector3> _holdVerts = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<TerrainTileContext> _strokeTiles = new();

        private static void RegisterStrokeTiles(List<TerrainTileContext> tiles)
        {
            if (tiles == null)
            {
                return;
            }

            for (int i = 0; i < tiles.Count; i++)
            {
                TerrainTileContext t = tiles[i];
                if (t.gameObject == null || t.mesh == null)
                {
                    continue;
                }

                bool exists = false;
                for (int j = 0; j < _strokeTiles.Count; j++)
                {
                    if (_strokeTiles[j].gameObject == t.gameObject) { exists = true; break; }
                }
                if (!exists)
                {
                    _strokeTiles.Add(t);
                }
            }
        }

        public readonly struct GeometryBrushScope : IDisposable
        {
            private readonly GroundBrushSettings _s;
            private readonly float _r;
            private readonly float _str;
            private readonly BrushFalloffMode _f;
            private readonly BrushShape _sh;

            public GeometryBrushScope(GroundBrushSettings s)
            {
                _s = s;
                if (_s != null)
                {
                    _r = _s.radius;
                    _str = _s.strength;
                    _f = _s.falloffMode;
                    _sh = _s.shape;

                    _s.radius = _s.GetGeometryRadius();
                    _s.strength = _s.sculptStrength;
                    _s.falloffMode = _s.geometryFalloff;
                    _s.shape = _s.geometryShape;
                }
                else
                {
                    _r = 0; _str = 0; _f = default; _sh = default;
                }
            }

            public void Dispose()
            {
                if (_s != null)
                {
                    _s.radius = _r;
                    _s.strength = _str;
                    _s.falloffMode = _f;
                    _s.shape = _sh;
                }
            }
        }

        public readonly struct SurfaceBrushScope : IDisposable
        {
            private readonly GroundBrushSettings _s;
            private readonly float _r;
            private readonly float _str;
            private readonly BrushFalloffMode _f;
            private readonly BrushShape _sh;

            public SurfaceBrushScope(GroundBrushSettings s)
            {
                _s = s;
                if (_s != null)
                {
                    _r = _s.radius;
                    _str = _s.strength;
                    _f = _s.falloffMode;
                    _sh = _s.shape;

                    _s.radius = _s.GetSurfaceRadius();
                    _s.strength = _s.isDustingMode ? _str : _s.paintOpacity;
                    _s.falloffMode = _s.surfaceFalloff;
                    _s.shape = _s.surfaceShape;
                }
                else
                {
                    _r = 0; _str = 0; _f = default; _sh = default;
                }
            }

            public void Dispose()
            {
                if (_s != null)
                {
                    _s.radius = _r;
                    _s.strength = _str;
                    _s.falloffMode = _f;
                    _s.shape = _sh;
                }
            }
        }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static RaycastHit[] s_HitBuffer = new RaycastHit[64];
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static GameObject _worklightObj;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Light _worklight;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3? _lastStrokeWorldPos = null;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static double _lastSmoothStrokeTime = 0;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static double _lastSculptStrokeTime = 0;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3? _lastCleanupWorldPos = null;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _hasGeometryModified = false;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _hasAnyBrushModified = false;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<Vector3> _raycastVerts = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<Vector3> _raycastNorms = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<int> _raycastTris = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static GrabStrokeSession _currentGrabSession = null;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static GameObject _lockedCaveTargetObj = null;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3? _lockedCaveNormal = null;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3? _lastCaveWorldPos = null;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3? _caveMouthWorldPos = null;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<Vector3> _caveVertBuffer = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _lockedCaveIsStraight = false;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static List<TerrainTileContext> _cachedActiveTiles = null;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<GameObject, TerrainTileContext> _cachedTerrainHitTargets = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<TerrainTileContext> _cachedTerrainMeshHitTargets = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _tileCacheDirty = true;

        private static bool IsInflateToolActive()
        {
            return DPT_Vertex3DTerrainUI.Instance != null &&
                   DPT_Vertex3DTerrainUI.Instance.ActiveGeometryMode == DPT_Vertex3DTerrainUI.GeometryToolMode.Inflate;
        }

        public static void MarkTileCacheDirty()
        {
            _tileCacheDirty = true;
        }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Dictionary<int, float> _smearBiomeBuffer = null;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _isSmearActive = false;

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<Mesh, int[]> s_MeshTrianglesCache = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<Mesh, Dictionary<int, List<int>>> s_MeshVertTrisCache = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<Mesh, (int vertCount, Vector3[] verts)> s_MeshVertsCache = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Dictionary<Mesh, (int vertCount, Vector3[] normals)> s_MeshNormalsCache = new();

        public static void ClearMeshTopologyCache(Mesh mesh = null)
        {
            DPT_PaintStrokeCache.Invalidate(mesh);
            if (mesh == null)
            {
                DPT_SurfaceMathUtility.ClearAllMathCaches();
            }
            else
            {
                DPT_SurfaceMathUtility.InvalidateConnectivityCache(mesh);
            }

            if (mesh == null)
            {
                s_MeshTrianglesCache.Clear();
                s_MeshVertTrisCache.Clear();
                s_MeshVertsCache.Clear();
                s_MeshNormalsCache.Clear();
            }
            else
            {
                _ = s_MeshTrianglesCache.Remove(mesh);
                _ = s_MeshVertTrisCache.Remove(mesh);
                _ = s_MeshVertsCache.Remove(mesh);
                _ = s_MeshNormalsCache.Remove(mesh);
            }
        }

        internal static void NotifyBrushPositionsChanged(Mesh mesh)
        {
            DPT_PaintStrokeCache.GeometryChanged(mesh);
            DPT_MeshQueryCache.Invalidate(mesh);
            _ = s_MeshVertsCache.Remove(mesh);
            _ = s_MeshNormalsCache.Remove(mesh);
        }

        public static void ClearMeshGeometryCache(Mesh mesh = null)
        {
            DPT_BrushMeshCache.Invalidate(mesh);
            if (mesh == null)
            {
                s_MeshVertsCache.Clear();
                s_MeshNormalsCache.Clear();
            }
            else
            {
                _ = s_MeshVertsCache.Remove(mesh);
                _ = s_MeshNormalsCache.Remove(mesh);
            }
        }

        public static void PruneDeadMeshCaches()
        {
            DPT_BrushMeshCache.Prune();
            PruneDictionary(s_MeshTrianglesCache);
            PruneDictionary(s_MeshVertTrisCache);
            PruneDictionary(s_MeshVertsCache);
            PruneDictionary(s_MeshNormalsCache);
        }

        private static void PruneDictionary<T>(Dictionary<Mesh, T> dict)
        {
            if (dict.Count == 0)
            {
                return;
            }

            List<Mesh> dead = null;
            foreach (Mesh m in dict.Keys)
            {
                if (m == null)
                {
                    dead ??= new List<Mesh>();
                    dead.Add(m);
                }
            }
            if (dead != null)
            {
                for (int i = 0; i < dead.Count; i++)
                {
                    _ = dict.Remove(dead[i]);
                }
            }
        }

        public static void CleanupMaterials()
        {
            if (s_DustingOverlayMaterial != null)
            {
                UnityEngine.Object.DestroyImmediate(s_DustingOverlayMaterial);
                s_DustingOverlayMaterial = null;
            }
        }

        public static int[] GetCachedTriangles(Mesh mesh)
        {
            if (mesh == null)
            {
                return System.Array.Empty<int>();
            }

            int expectedCount = mesh.subMeshCount > 0 ? (int)mesh.GetIndexCount(0) : 0;
            if (!s_MeshTrianglesCache.TryGetValue(mesh, out int[] tris) || tris == null || tris.Length != expectedCount)
            {
                tris = mesh.triangles;
                s_MeshTrianglesCache[mesh] = tris;
            }
            return tris;
        }

        public static Vector3[] GetCachedVertices(Mesh mesh)
        {
            if (mesh == null)
            {
                return System.Array.Empty<Vector3>();
            }

            int vCount = mesh.vertexCount;
            if (!s_MeshVertsCache.TryGetValue(mesh, out (int vertCount, Vector3[] verts) entry) || entry.verts == null || entry.vertCount != vCount)
            {
                Vector3[] verts = mesh.vertices;
                s_MeshVertsCache[mesh] = (vCount, verts);
                return verts;
            }
            return entry.verts;
        }

        public static Vector3[] GetCachedNormals(Mesh mesh)
        {
            if (mesh == null)
            {
                return System.Array.Empty<Vector3>();
            }

            int vCount = mesh.vertexCount;
            if (!s_MeshNormalsCache.TryGetValue(mesh, out (int vertCount, Vector3[] normals) entry) || entry.normals == null || entry.vertCount != vCount)
            {
                Vector3[] norms = mesh.normals;
                s_MeshNormalsCache[mesh] = (vCount, norms);
                return norms;
            }
            return entry.normals;
        }
        private static List<int> GetBrushVertexCandidates(Mesh mesh, Vector3[] vertices, Vector3 center, float radiusSquared)
        {
            if (vertices.Length < 4096 || !float.IsFinite(radiusSquared) || radiusSquared < 0f ||
                radiusSquared >= mesh.bounds.extents.sqrMagnitude)
            {
                return DPT_EditingMaskUtility.PaintCandidates(mesh, null);
            }

            DPT_BrushMeshCache.Data data = DPT_BrushMeshCache.Get(mesh);
            return DPT_EditingMaskUtility.PaintCandidates(mesh, data?.Query(new Bounds(center, Vector3.one * (Mathf.Sqrt(radiusSquared) * 2f))));
        }

        private static List<int> GetBrushTriangleCandidates(Mesh mesh, List<int> vertices)
        {
            return vertices != null ? DPT_BrushMeshCache.Get(mesh)?.IncidentTriangles(vertices) : null;
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static float[] s_VertDeltasBuffer = new float[65536];
        private static float[] GetVertDeltasBuffer(int count)
        {
            if (s_VertDeltasBuffer == null || s_VertDeltasBuffer.Length < count)
            {
                s_VertDeltasBuffer = new float[Mathf.Max(count, (s_VertDeltasBuffer?.Length ?? 32768) * 2)];
            }
            System.Array.Clear(s_VertDeltasBuffer, 0, count);
            return s_VertDeltasBuffer;
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int[] s_HarmonizeBiomes = new int[9];
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly float[] s_HarmonizeWeights = new float[9];
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int[] s_HarmonizeTop3 = new int[3];
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<Vector4> s_CachedUV2 = new();

        private class GrabStrokeSession
        {
            public Vector3 startHitPoint;
            public Vector3 startHitNormal;
            public Vector3 currentVisualPoint;
            public Plane dragPlane;
            public Vector3 startPlanePoint;
            public GameObject startTargetObj;
            public Mesh startTargetMesh;
            public List<GrabTileData> tiles = new();
            public List<GrabUnifiedGroup> groups = new();
        }

        private class GrabTileData
        {
            public TerrainTileContext tile;
            public Vector3[] initialLocalVerts;
            public Vector3[] initialLocalNormals;
            public Vector3[] currentLocalVerts;
            public float halfW;
            public float halfL;
        }

        private class GrabUnifiedGroup
        {
            public Vector3 initialWorldPos;
            public float weight;
            public bool isSurfaceSeam;
            public bool isXSeam;
            public bool isTunnelOrMouth;
            public bool isLockedByInactiveNeighbor;
            public List<(int tileIdx, int vertIdx)> entries = new();
        }
        public static void PadAndSortTriBiomeSlots(List<int> slots)
        {
            if (slots == null)
            {
                return;
            }

            if (slots.Count == 0)
            {
                slots.Add(0);
                slots.Add(0);
                slots.Add(0);
                return;
            }

            if (slots.Count == 1)
            {
                int fill = slots[0];
                slots.Add(fill);
                slots.Add(fill);
                return;
            }

            if (slots.Count == 2)
            {
                int s0 = Mathf.Min(slots[0], slots[1]);
                int s1 = Mathf.Max(slots[0], slots[1]);
                slots.Clear();
                slots.Add(s0);
                slots.Add(s1);
                slots.Add(s0);
                return;
            }

            slots.Sort();
        }
        public static void CompactZeroWeightSlots(
            ref int id0, ref int id1, ref int id2,
            ref float w0, ref float w1, ref float w2)
        {
            float wipeThreshold = 0.10f;

            if (w0 >= 1f - wipeThreshold)
            {
                id1 = id0;
                id2 = id0;
                w0 = 1f; w1 = 0f; w2 = 0f;
            }
            else if (w1 >= 1f - wipeThreshold)
            {
                id0 = id1;
                id2 = id1;
                w0 = 1f; w1 = 0f; w2 = 0f;
            }
            else if (w2 >= 1f - wipeThreshold)
            {
                id0 = id2;
                id1 = id2;
                w0 = 1f; w1 = 0f; w2 = 0f;
            }
            else
            {
                if (w2 < wipeThreshold) { id2 = id0; w2 = 0f; }
                if (w1 < wipeThreshold) { id1 = id0; w1 = 0f; }
                if (w0 < wipeThreshold) { id0 = id1; w0 = w1; id1 = id2; w1 = w2; id2 = id0; w2 = 0f; }

                float sum = w0 + w1 + w2;
                if (sum > 0.0001f)
                {
                    w0 /= sum;
                    w1 /= sum;
                    w2 /= sum;
                }
                else
                {
                    w0 = 1f; w1 = 0f; w2 = 0f;
                }
            }
        }

        public static void InvalidateActiveTileCache()
        {
            _tileCacheDirty = true;
            _cachedTerrainHitTargets.Clear();
            _cachedTerrainMeshHitTargets.Clear();
        }

        private static void RecordTileUndo(Mesh mesh, string actionName, GameObject tileGo = null)
        {
            DPT_UndoUtility.RecordTileUndo(mesh, actionName, tileGo);
        }

        [InitializeOnLoadMethod]
        private static void RegisterTileCacheInvalidation()
        {
            EditorApplication.hierarchyChanged -= HandleTileCacheHierarchyChanged;
            EditorApplication.hierarchyChanged += HandleTileCacheHierarchyChanged;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing -= HandleBrushSceneClosing;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing += HandleBrushSceneClosing;
            EditorApplication.playModeStateChanged -= HandleBrushPlayModeStateChanged;
            EditorApplication.playModeStateChanged += HandleBrushPlayModeStateChanged;
        }

        private static void HandleBrushPlayModeStateChanged(PlayModeStateChange change)
        {
            FinishActiveInteraction();
            DPT_BrushMeshCache.EndStroke();
            _currentGrabSession = null;
            _lockedCaveTargetObj = null;
            _lockedCaveNormal = null;
            _lastCaveWorldPos = null;
            _caveMouthWorldPos = null;
            _caveVertBuffer.Clear();
            _smearBiomeBuffer = null;
            _isSmearActive = false;
            UpdateWorklight(Vector3.zero, Vector3.up, false);
            InvalidateActiveTileCache();
            ClearMeshTopologyCache(null);
            ClearMeshGeometryCache(null);
            _strokeTiles.Clear();
            _holdTargetObj = null;
            _holdTargetMesh = null;
            _holdSettings = null;
            _holdLibrary = null;
            _holdOnMeshModified = null;
            _isMouseHolding = _isStationaryHoldActive = false;
            _isHoldSmooth = _isHoldSculpt = _isHoldPaint = _isHoldCave = _isHoldBiomeBlend = _isHoldGradient = false;
            _lockedCaveIsStraight = false;
            _hasGeometryModified = _hasAnyBrushModified = false;
            _lastStrokeWorldPos = _lastCleanupWorldPos = _lastDynTopoPaintPos = null;
            _lastHoldStrokeTime = _lastDynTopoSubdivideTime = _lastSmoothStrokeTime = _lastSculptStrokeTime = 0;
            _holdVerts.Clear();
            _raycastVerts.Clear(); _raycastNorms.Clear(); _raycastTris.Clear();
            s_CachedUV2.Clear(); s_DustingOverlayColors.Clear();
            System.Array.Clear(s_HitBuffer, 0, s_HitBuffer.Length);
            System.Array.Clear(TileOverlapBuffer, 0, TileOverlapBuffer.Length);
            CleanupMaterials();
        }

        private static void HandleTileCacheHierarchyChanged()
        {
            InvalidateActiveTileCache();
            PruneDeadMeshCaches();
        }

        private static void HandleBrushSceneClosing(UnityEngine.SceneManagement.Scene scene, bool removingScene)
        {
            FinishActiveInteraction();
            DPT_BrushMeshCache.EndStroke();
            ClearMeshTopologyCache(null);
            ClearMeshGeometryCache(null);
            _strokeTiles.Clear();
            _holdTargetObj = null;
            _holdTargetMesh = null;
            _holdSettings = null;
            _holdLibrary = null;
            CleanupMaterials();
        }

        public static int TryParseDigitKey(KeyCode key)
        {
            int digit = key is >= KeyCode.Alpha0 and <= KeyCode.Alpha9 ? key - KeyCode.Alpha0 :
                key is >= KeyCode.Keypad0 and <= KeyCode.Keypad9 ? key - KeyCode.Keypad0 : -1;
            return digit >= 0 ? (digit + 9) % 10 : -1;
        }

        public static void CastTriangleBiomeVotes(
                    IEnumerable<int> selectedBiomes,
                    int i0, int i1, int i2,
                    Dictionary<int, Dictionary<int, float>> vertBiomeVotes)
        {
            List<int> chosenList = new(selectedBiomes);
            PadAndSortTriBiomeSlots(chosenList);

            int b0 = chosenList[0], b1 = chosenList[1], b2 = chosenList[2];

            void Vote(int vIdx)
            {
                if (!vertBiomeVotes.TryGetValue(vIdx, out Dictionary<int, float> votes))
                {
                    votes = new Dictionary<int, float>();
                    vertBiomeVotes[vIdx] = votes;
                }
                votes[b0] = votes.TryGetValue(b0, out float v0) ? v0 + 1f : 1f;
                votes[b1] = votes.TryGetValue(b1, out float v1) ? v1 + 1f : 1f;
                votes[b2] = votes.TryGetValue(b2, out float v2) ? v2 + 1f : 1f;
            }

            Vote(i0);
            Vote(i1);
            Vote(i2);
        }

        public static void ResolveBiomeSlotsAndRemapWeights(
            Dictionary<int, Dictionary<int, float>> vertBiomeVotes,
            Color32[] origColors,
            Vector4[] origUV2,
            DPT_BiomeLibrary library,
            IList<Color32> colors,
            IList<Vector4> uv2)
        {
            using DPT_BiomeLibrary.BiomeQueryScope biomeQuery = library != null ? library.BeginBiomeQuery() : null;
            foreach (KeyValuePair<int, Dictionary<int, float>> kvp in vertBiomeVotes)
            {
                int vIdx = kvp.Key;
                Dictionary<int, float> votes = kvp.Value;

                List<int> sorted = System.Linq.Enumerable.ToList(
                    System.Linq.Enumerable.Select(
                        System.Linq.Enumerable.OrderByDescending(votes, v => v.Value),
                        v => v.Key));

                List<int> top3 = new();
                for (int s = 0; s < sorted.Count && top3.Count < 3; s++)
                {
                    top3.Add(sorted[s]);
                }

                PadAndSortTriBiomeSlots(top3);

                int nid0 = top3[0], nid1 = top3[1], nid2 = top3[2];

                Color32 oc = origColors[vIdx];
                Vector4 ou = origUV2[vIdx];
                float ow0 = Mathf.Clamp01(ou.x);
                float ow1 = Mathf.Clamp01(ou.w);
                float ow2 = Mathf.Clamp01(1f - ow0 - ow1);

                float nw0 = 0f, nw1 = 0f, nw2 = 0f;
                if (oc.r == nid0)
                {
                    nw0 += ow0;
                }
                else if (oc.r == nid1)
                {
                    nw1 += ow0;
                }
                else if (oc.r == nid2)
                {
                    nw2 += ow0;
                }

                if (oc.g == nid0)
                {
                    nw0 += ow1;
                }
                else if (oc.g == nid1)
                {
                    nw1 += ow1;
                }
                else if (oc.g == nid2)
                {
                    nw2 += ow1;
                }

                if (oc.b == nid0)
                {
                    nw0 += ow2;
                }
                else if (oc.b == nid1)
                {
                    nw1 += ow2;
                }
                else if (oc.b == nid2)
                {
                    nw2 += ow2;
                }

                float sum = nw0 + nw1 + nw2;
                if (sum > 0.0001f) { nw0 /= sum; nw1 /= sum; } else { nw0 = 1f; nw1 = 0f; }

                BiomePreset gp0 = library != null ? library.GetBiomeByID(nid0) : null;
                BiomePreset gp1 = library != null ? library.GetBiomeByID(nid1) : null;
                BiomePreset gp2 = library != null ? library.GetBiomeByID(nid2) : null;
                float em0 = gp0 != null ? gp0.emissiveIntensity : 0f;
                float em1 = gp1 != null ? gp1.emissiveIntensity : 0f;
                float em2 = gp2 != null ? gp2.emissiveIntensity : 0f;
                float totalEm = (em0 * nw0) + (em1 * nw1) + (em2 * nw2);
                byte alpha = DPT_SurfaceMeshProcessor.GetPackedVertexAlpha(true, totalEm, 1);

                colors[vIdx] = new Color32((byte)nid0, (byte)nid1, (byte)nid2, alpha);
                uv2[vIdx] = new Vector4(nw0, ou.y, ou.z, nw1);
            }
        }

        public static void HarmonizeTriangleBiomeSlots(
            int i0, int i1, int i2,
            IList<Color32> colors,
            IList<Vector4> uv2,
            DPT_BiomeLibrary library)
        {
            using DPT_BiomeLibrary.BiomeQueryScope biomeQuery = library != null ? library.BeginBiomeQuery() : null;
            Color32 c0 = colors[i0], c1 = colors[i1], c2 = colors[i2];
            Vector4 u0 = uv2[i0], u1 = uv2[i1], u2 = uv2[i2];

            float w0_0 = Mathf.Clamp01(u0.x), w0_1 = Mathf.Clamp01(u0.w), w0_2 = Mathf.Clamp01(1f - w0_0 - w0_1);
            float w1_0 = Mathf.Clamp01(u1.x), w1_1 = Mathf.Clamp01(u1.w), w1_2 = Mathf.Clamp01(1f - w1_0 - w1_1);
            float w2_0 = Mathf.Clamp01(u2.x), w2_1 = Mathf.Clamp01(u2.w), w2_2 = Mathf.Clamp01(1f - w2_0 - w2_1);

            int bCount = 0;
            void AddV(int bId, float w)
            {
                if (w <= 0.005f)
                {
                    return;
                }

                for (int k = 0; k < bCount; k++)
                {
                    if (s_HarmonizeBiomes[k] == bId)
                    {
                        s_HarmonizeWeights[k] += w;
                        return;
                    }
                }
                if (bCount < 9)
                {
                    s_HarmonizeBiomes[bCount] = bId;
                    s_HarmonizeWeights[bCount] = w;
                    bCount++;
                }
            }

            AddV(c0.r, w0_0); AddV(c0.g, w0_1); AddV(c0.b, w0_2);
            AddV(c1.r, w1_0); AddV(c1.g, w1_1); AddV(c1.b, w1_2);
            AddV(c2.r, w2_0); AddV(c2.g, w2_1); AddV(c2.b, w2_2);

            int dom0 = (w0_0 >= w0_1 && w0_0 >= w0_2) ? c0.r : ((w0_1 >= w0_0 && w0_1 >= w0_2) ? c0.g : c0.b);
            int dom1 = (w1_0 >= w1_1 && w1_0 >= w1_2) ? c1.r : ((w1_1 >= w1_0 && w1_1 >= w1_2) ? c1.g : c1.b);
            int dom2 = (w2_0 >= w2_1 && w2_0 >= w2_2) ? c2.r : ((w2_1 >= w2_0 && w2_1 >= w2_2) ? c2.g : c2.b);

            int topCount = 0;
            void AddSlot(int b)
            {
                if (b < 0 || topCount >= 3)
                {
                    return;
                }

                for (int k = 0; k < topCount; k++)
                {
                    if (s_HarmonizeTop3[k] == b)
                    {
                        return;
                    }
                }
                s_HarmonizeTop3[topCount++] = b;
            }

            AddSlot(dom0);
            AddSlot(dom1);
            AddSlot(dom2);

            if (topCount < 3)
            {
                for (int i = 0; i < bCount; i++)
                {
                    int best = i;
                    for (int j = i + 1; j < bCount; j++)
                    {
                        if (s_HarmonizeWeights[j] > s_HarmonizeWeights[best])
                        {
                            best = j;
                        }
                    }
                    if (best != i)
                    {
                        (s_HarmonizeBiomes[best], s_HarmonizeBiomes[i]) = (s_HarmonizeBiomes[i], s_HarmonizeBiomes[best]); (s_HarmonizeWeights[best], s_HarmonizeWeights[i]) = (s_HarmonizeWeights[i], s_HarmonizeWeights[best]);
                    }
                }
                for (int s = 0; s < bCount && topCount < 3; s++)
                {
                    AddSlot(s_HarmonizeBiomes[s]);
                }
            }

            if (topCount == 0) { s_HarmonizeTop3[0] = 0; s_HarmonizeTop3[1] = 0; s_HarmonizeTop3[2] = 0; }
            else if (topCount == 1) { s_HarmonizeTop3[1] = s_HarmonizeTop3[0]; s_HarmonizeTop3[2] = s_HarmonizeTop3[0]; }
            else if (topCount == 2) { s_HarmonizeTop3[2] = s_HarmonizeTop3[0]; }

            int hid0 = s_HarmonizeTop3[0], hid1 = s_HarmonizeTop3[1], hid2 = s_HarmonizeTop3[2];
            if (hid0 > hid1)
            {
                (hid1, hid0) = (hid0, hid1);
            }
            if (hid1 > hid2)
            {
                (hid2, hid1) = (hid1, hid2);
            }
            if (hid0 > hid1)
            {
                (hid1, hid0) = (hid0, hid1);
            }

            void HarmonizeVert(int vIdx, Color32 oldC, Vector4 oldU, int domBiome)
            {
                if (oldC.r == hid0 && oldC.g == hid1 && oldC.b == hid2)
                {
                    return;
                }

                float ow0 = Mathf.Clamp01(oldU.x);
                float ow1 = Mathf.Clamp01(oldU.w);
                float ow2 = Mathf.Clamp01(1f - ow0 - ow1);

                float nw0 = 0f, nw1 = 0f, nw2 = 0f;
                float culledW = 0f;

                void MapWeight(int bID, float w)
                {
                    if (w <= 0f)
                    {
                        return;
                    }

                    if (bID == hid0)
                    {
                        nw0 += w;
                    }
                    else if (bID == hid1)
                    {
                        nw1 += w;
                    }
                    else if (bID == hid2)
                    {
                        nw2 += w;
                    }
                    else
                    {
                        culledW += w;
                    }
                }

                MapWeight(oldC.r, ow0);
                MapWeight(oldC.g, ow1);
                MapWeight(oldC.b, ow2);
                if (culledW > 0f)
                {
                    if (domBiome == hid0)
                    {
                        nw0 += culledW;
                    }
                    else if (domBiome == hid1)
                    {
                        nw1 += culledW;
                    }
                    else if (domBiome == hid2)
                    {
                        nw2 += culledW;
                    }
                    else
                    {
                        if (nw0 >= nw1 && nw0 >= nw2)
                        {
                            nw0 += culledW;
                        }
                        else if (nw1 >= nw0 && nw1 >= nw2)
                        {
                            nw1 += culledW;
                        }
                        else
                        {
                            nw2 += culledW;
                        }
                    }
                }

                float wipeThresh = 0.005f;
                if (nw0 < wipeThresh)
                {
                    float rem = nw0; nw0 = 0f; if (nw1 >= nw2)
                    {
                        nw1 += rem;
                    }
                    else
                    {
                        nw2 += rem;
                    }
                }
                if (nw1 < wipeThresh)
                {
                    float rem = nw1; nw1 = 0f; if (nw0 >= nw2)
                    {
                        nw0 += rem;
                    }
                    else
                    {
                        nw2 += rem;
                    }
                }
                if (nw2 < wipeThresh)
                {
                    float rem = nw2; nw2 = 0f; if (nw0 >= nw1)
                    {
                        nw0 += rem;
                    }
                    else
                    {
                        nw1 += rem;
                    }
                }

                float sum = nw0 + nw1 + nw2;
                if (sum > 0.0001f) { nw0 /= sum; nw1 /= sum; } else { nw0 = 1f; nw1 = 0f; }

                BiomePreset gp0 = library != null ? library.GetBiomeByID(hid0) : null;
                BiomePreset gp1 = library != null ? library.GetBiomeByID(hid1) : null;
                BiomePreset gp2 = library != null ? library.GetBiomeByID(hid2) : null;
                float em0 = gp0 != null ? gp0.emissiveIntensity : 0f;
                float em1 = gp1 != null ? gp1.emissiveIntensity : 0f;
                float em2 = gp2 != null ? gp2.emissiveIntensity : 0f;
                float totalEm = (em0 * nw0) + (em1 * nw1) + (em2 * (1f - nw0 - nw1));
                int existingZone = (oldC.a & 1) != 0 ? ((oldC.a >> 1) & 7) : 1;
                bool isPulse = (gp0 != null && gp0.enablePulse && nw0 > 0.35f) ||
                               (gp1 != null && gp1.enablePulse && nw1 > 0.35f) ||
                               (gp2 != null && gp2.enablePulse && (1f - nw0 - nw1) > 0.35f);
                int finalZone = isPulse ? 0 : (existingZone == 0 ? 1 : existingZone);
                byte alpha = DPT_SurfaceMeshProcessor.GetPackedVertexAlpha(true, totalEm, finalZone);

                colors[vIdx] = new Color32((byte)hid0, (byte)hid1, (byte)hid2, alpha);
                uv2[vIdx] = new Vector4(nw0, oldU.y, oldU.z, nw1);
            }

            HarmonizeVert(i0, c0, u0, dom0);
            HarmonizeVert(i1, c1, u1, dom1);
            HarmonizeVert(i2, c2, u2, dom2);
        }

        public static void PropagateHarmonizeBoundary(
            IList<int> tris,
            IList<Color32> colors,
            IList<Vector4> uv2,
            DPT_BiomeLibrary library,
            IEnumerable<int> seedVerts)
        {
            if (tris == null || tris.Count < 3 || colors == null || uv2 == null || seedVerts == null)
            {
                return;
            }

            HashSet<int> seedSet = (seedVerts as HashSet<int>) ?? new HashSet<int>(seedVerts);
            if (seedSet.Count == 0)
            {
                return;
            }

            for (int t = 0; t < tris.Count; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                if (!seedSet.Contains(i0) && !seedSet.Contains(i1) && !seedSet.Contains(i2))
                {
                    continue;
                }

                Color32 c0 = colors[i0], c1 = colors[i1], c2 = colors[i2];
                bool sameIDs = c0.r == c1.r && c0.g == c1.g && c0.b == c1.b &&
                               c0.r == c2.r && c0.g == c2.g && c0.b == c2.b;
                if (!sameIDs)
                {
                    HarmonizeTriangleBiomeSlots(i0, i1, i2, colors, uv2, library);
                }
            }
        }


        public static void UpdateWorklight(Vector3 hitPoint, Vector3 hitNormal, bool enabled)
        {
            if (!enabled)
            {
                if (_worklightObj != null)
                {
                    UnityEngine.Object.DestroyImmediate(_worklightObj);
                    _worklightObj = null;
                    _worklight = null;
                }
                return;
            }

            if (_worklightObj == null)
            {
                _worklightObj = EditorUtility.CreateGameObjectWithHideFlags("DPT_Cave_Worklight", HideFlags.HideAndDontSave);
                _worklight = _worklightObj.AddComponent<Light>();
                _worklight.type = LightType.Point;
                _worklight.color = new Color(1.0f, 0.98f, 0.92f);
                _worklight.intensity = 4.5f;
                _worklight.range = 60f;
                _worklight.shadows = LightShadows.None;
            }

            if (_worklightObj != null)
            {
                _worklightObj.transform.position = hitPoint + (hitNormal * 1.5f) + (Vector3.up * 0.5f);
            }
        }
        private static Vector3 GetStraightCaveDirection(Camera cam, Vector3 surfaceNormal, bool lockVertical)
        {
            if (lockVertical)
            {
                return surfaceNormal.y > 0f ? Vector3.down : Vector3.up;
            }

            if (cam == null)
            {
                return Vector3.forward;
            }

            Vector3 camFwd = cam.transform.forward;
            Vector3 horiz = Vector3.ProjectOnPlane(camFwd, Vector3.up).normalized;
            return horiz.sqrMagnitude > 0.001f ? horiz : Vector3.forward;
        }
        public static bool DrawSceneViewBrush(
            GameObject targetObj,
            Mesh targetMesh,
            GroundBrushSettings settings,
            DPT_BiomeLibrary library,
            Action onMeshModified)
        {
            using DPT_TileSeamLedger.SeamQueryScope seamQuery = DPT_TileSeamLedger.BeginSeamQuery();
            if (targetObj == null || targetMesh == null || settings == null)
            {
                return false;
            }

            Event e = Event.current;
            if (DPT_Vertex3DTerrainUI.Instance == null && !DPT_TerrainHotkeys.IsTextInputActive && !DPT_TerrainHotkeys.IsFlyCameraActive && DPT_TerrainHotkeys.Matches("tools.Cancel", e))
            {
                DPT_UndoUtility.ClearStrokeTracking();
                settings.isBrushActive = false;
                e.Use();
                HandleUtility.Repaint();
                return true;
            }

            if (!settings.isBrushActive)
            {
                return false;
            }

            if (e.isScrollWheel && e.shift && !e.alt && !e.control && !e.command && !DPT_TerrainHotkeys.IsFlyCameraActive && !IsFillOnly(settings))
            {
                settings.radius = Mathf.Clamp(settings.radius - (e.delta.y * 0.5f), 0.1f, 200f);
                e.Use();
                HandleUtility.Repaint();
                return false;
            }

            if (DPT_Vertex3DTerrainUI.Instance == null && !DPT_TerrainHotkeys.IsTextInputActive && !DPT_TerrainHotkeys.IsFlyCameraActive && !DPT_TerrainHotkeys.IsRecording && e.type == EventType.KeyDown)
            {
                DPT_TerrainHotkeys.Context context = settings.isDustingMode ? DPT_TerrainHotkeys.Context.Dusting : DPT_TerrainHotkeys.Context.Brush;
                foreach (DPT_TerrainHotkeys.Binding binding in DPT_TerrainHotkeys.Bindings)
                {
                    if (!binding.Matches(e, context))
                    {
                        continue;
                    }

                    string id = binding.id;
                    bool handled = true;
                    float direction = id.EndsWith("Decrease") ? -1 : 1;
                    bool geometry = settings.isSculptMode || IsInflateToolActive() || settings.isSmoothMode || settings.isCaveMode || settings.isGrabMode || settings.isCleanupMode;
                    bool surface = settings.isDustingMode || settings.isPaintMode || settings.isFillMode || settings.isBlendMode || settings.isSmearMode;
                    if (id.StartsWith("brush.Radius"))
                    {
                        if (IsFillOnly(settings))
                        {
                            return false;
                        }

                        float delta = direction * (id.Contains("Fine") ? .1f : .5f);
                        if (settings.linkBrushRadius)
                        {
                            settings.radius = Mathf.Clamp(settings.radius + delta, .1f, 200f);
                            settings.geometryRadius = settings.surfaceRadius = settings.radius;
                        }
                        else
                        {
                            if (geometry)
                            {
                                settings.geometryRadius = Mathf.Clamp(settings.geometryRadius + delta, .1f, 200f);
                            }

                            if (surface || settings.isEyedropperMode)
                            {
                                settings.surfaceRadius = Mathf.Clamp(settings.surfaceRadius + delta, .1f, 200f);
                            }
                        }
                    }
                    else if (id.StartsWith("brush.Speed") || id.StartsWith("brush.Opacity") || id.StartsWith("brush.Strength"))
                    {
                        bool speed = geometry && !id.StartsWith("brush.Opacity");
                        bool opacity = surface && !id.StartsWith("brush.Speed");
                        if (speed)
                        {
                            settings.AdjustGeometryStrength(direction * .05f);
                        }

                        if (opacity)
                        {
                            if (settings.isDustingMode)
                            {
                                settings.strength = Mathf.Clamp(settings.strength + (direction * .05f), .01f, 1);
                            }
                            else { settings.paintOpacity = Mathf.Clamp(settings.paintOpacity + (direction * .05f), .01f, 1); settings.strength = settings.paintOpacity; }
                        }
                        handled = speed || opacity;
                    }
                    else if (id.StartsWith("shape."))
                    {
                        settings.shape = (BrushShape)Enum.Parse(typeof(BrushShape), id[6..]);
                    }
                    else if (id == "paint.Swap")
                    {
                        (settings.activeGroundID, settings.secondaryGroundID) = (settings.secondaryGroundID, settings.activeGroundID);
                    }
                    else if (id == "paint.Multi")
                    {
                        settings.enableMultiBiomeBrush = !settings.enableMultiBiomeBrush;
                    }
                    else if (id == "surface.Eyedropper") { settings.isEyedropperMode = !settings.isEyedropperMode; settings.isSmoothMode = false; }
                    else if (id == "surface.Paint") { settings.isBrushActive = !settings.isBrushActive; settings.isSculptMode = settings.isCaveMode = settings.isSmoothMode = settings.isEyedropperMode = false; }
                    else if (id == "surface.Blend") { settings.isBlendMode = !settings.isBlendMode; settings.isBrushActive = true; settings.isSculptMode = settings.isCaveMode = settings.isSmoothMode = settings.isEyedropperMode = false; }
                    else if (id.StartsWith("palette.Slot") && library != null)
                    {
                        int targetID = (settings.activeGroundID / 10 * 10) + (id[^1] - '0');
                        handled = targetID < library.terrainBiomes.Count;
                        if (handled)
                        {
                            if (settings.enableMultiBiomeBrush)
                            {
                                settings.ToggleBiomeInMultiSelect(targetID);
                            }
                            else
                            {
                                settings.activeGroundID = targetID;
                            }
                        }
                    }
                    else
                    {
                        handled = false;
                    }

                    if (handled) { e.Use(); HandleUtility.Repaint(); return true; }
                }
            }

            bool isShiftAlt = e.alt && e.shift && !e.control;
            bool isCtrlAlt = e.alt && e.control;
            bool isStationaryLock = settings.isSculptMode && (isShiftAlt || isCtrlAlt);

            int controlID = GUIUtility.GetControlID("DPT_BrushTool".GetHashCode(), FocusType.Passive);
            if (e.button is 1 or 2 || (e.alt && !isStationaryLock) || (GUIUtility.hotControl != 0 && GUIUtility.hotControl != controlID))
            {
                return false;
            }

            HandleUtility.AddDefaultControl(controlID);

            if (e.type == EventType.MouseMove || Event.current.rawType == EventType.MouseUp)
            {
                _lockedCaveTargetObj = null;
                _lockedCaveNormal = null;
                _lastCaveWorldPos = null;
                _caveMouthWorldPos = null;
                _lockedCaveIsStraight = false;
                HandleUtility.Repaint();
            }

            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            bool hasHit = TryRaycastActiveTerrain(ray, 10000f, out TerrainTileContext hitTile,
                out Vector3 hitPoint, out Vector3 hitNormal, out int hitTri);
            bool isLiveHoverEvent = e.type is EventType.MouseMove or EventType.MouseDrag or EventType.MouseDown;
            if (hasHit && isLiveHoverEvent && _currentGrabSession == null &&
                (!settings.isCaveMode || _lockedCaveTargetObj == null || _lockedCaveTargetObj == hitTile.gameObject))
            {
                targetObj = hitTile.gameObject;
                targetMesh = hitTile.mesh;
            }
            if (_currentGrabSession != null)
            {
                if (e.type is EventType.MouseDrag or EventType.MouseMove)
                {
                    Ray grabPreviewRay = HandleUtility.GUIPointToWorldRay(e.mousePosition);
                    if (_currentGrabSession.dragPlane.Raycast(grabPreviewRay, out float previewEnter))
                    {
                        Vector3 previewPlanePoint = grabPreviewRay.GetPoint(previewEnter);
                        Vector3 previewDelta = previewPlanePoint - _currentGrabSession.startPlanePoint;
                        _currentGrabSession.currentVisualPoint =
                            _currentGrabSession.startHitPoint + previewDelta;
                    }
                }

                hitPoint = _currentGrabSession.currentVisualPoint;
                hitNormal = _currentGrabSession.startHitNormal;
                targetObj = _currentGrabSession.startTargetObj;
                targetMesh = _currentGrabSession.startTargetMesh;
                hasHit = true;
            }

            if (_isMouseHolding && (!hasHit || e.type != EventType.MouseDrag))
            {
                hitPoint = _currentHoldWorldPos;
                hitNormal = _currentHoldWorldNormal;
                hasHit = true;
                if (_holdTargetObj != null)
                {
                    targetObj = _holdTargetObj;
                }

                if (_holdTargetMesh != null)
                {
                    targetMesh = _holdTargetMesh;
                }
            }
            if (!hasHit)
            {
                if (GUIUtility.hotControl == controlID || _isMouseHolding)
                {
                    bool explicitMouseUp =
                        (e.type == EventType.MouseUp && e.button == 0) ||
                        e.rawType == EventType.MouseUp;

                    bool safeReleasePollEvent =
                        e.type is EventType.MouseDrag or
                        EventType.MouseMove or
                        EventType.Ignore;

                    if (explicitMouseUp || (safeReleasePollEvent && IsMouseButtonReleased()))
                    {
                        EndMouseHoldStroke();
                        EndGrabSession(settings);
                        FinishActiveInteraction();
                        GUIUtility.hotControl = 0;
                        _lastStrokeWorldPos = null;
                        _lastSmoothStrokeTime = 0;
                        _lastSculptStrokeTime = 0;
                        if (e.type is not EventType.Layout and not EventType.Repaint)
                        {
                            e.Use();
                        }
                        HandleUtility.Repaint();
                        return true;
                    }
                }
                return false;
            }

            bool isStraightCaveModifier = (e.shift || e.control) && !e.alt;
            if (settings.isCaveMode && isStraightCaveModifier && !_lockedCaveNormal.HasValue && Camera.current != null)
            {
                Vector3 forwardDir = GetStraightCaveDirection(Camera.current, hitNormal, e.control);
                hitNormal = -forwardDir;
            }

            if (settings.isCaveMode && _lockedCaveNormal.HasValue)
            {
                hitNormal = _lockedCaveNormal.Value;
                Vector3 digDir = -_lockedCaveNormal.Value.normalized;

                if (e.type == EventType.MouseDrag && _lastCaveWorldPos.HasValue && !IsMouseButtonReleased())
                {
                    float mouseDelta = Mathf.Max(1f, e.delta.magnitude);
                    float advanceStep = Mathf.Clamp(0.015f * 0.25f * settings.radius * mouseDelta * Mathf.Max(0.2f, settings.strength), 0.04f, settings.radius * 0.20f);

                    hitPoint = _lastCaveWorldPos.Value + (digDir * advanceStep);
                    if (!_lockedCaveIsStraight && Camera.current != null)
                    {
                        Vector3 camRight = Camera.current.transform.right;
                        Vector3 camUp = Camera.current.transform.up;
                        float steerScale = settings.radius * 0.004f;
                        Vector3 steer = (camRight * (e.delta.x * steerScale)) - (camUp * (e.delta.y * steerScale));
                        steer -= Vector3.Dot(steer, digDir) * digDir;
                        hitPoint += steer;
                    }

                    _lastCaveWorldPos = hitPoint;
                    hasHit = true;
                }
            }

            if (!hasHit)
            {
                return false;
            }

            bool isCave = settings.isCaveMode;
            bool isSculpt = settings.isSculptMode;
            bool isInflate = IsInflateToolActive();
            bool isGrab = settings.isGrabMode;
            bool isPicker = settings.isEyedropperMode || (!isSculpt && !isInflate && !isCave && !isGrab && e.control && !e.alt);
            bool isSmooth = isSculpt ? (settings.isSmoothMode || (e.shift && !isStationaryLock)) : settings.isSmoothMode;
            bool isCleanup = settings.isCleanupMode;
            bool isBiomeBlend = settings.isBlendMode || (!isSculpt && !isInflate && !isCave && !isGrab && !isPicker && e.shift);
            bool isGradient = DPT_Vertex3DTerrainUI.Instance != null && DPT_Vertex3DTerrainUI.Instance.ActiveSurfaceMode == DPT_Vertex3DTerrainUI.SurfaceToolMode.Gradient;
            bool isSurfaceNone = DPT_Vertex3DTerrainUI.Instance != null && DPT_Vertex3DTerrainUI.Instance.ActiveSurfaceMode == DPT_Vertex3DTerrainUI.SurfaceToolMode.None;
            bool isDustingFill = settings.isDustingMode && settings.dustingFillMode;
            bool isFill = settings.isFillMode || isDustingFill;
            bool isSmear = settings.isSmearMode;
            bool isPaint = (settings.isPaintMode || (!isBiomeBlend && !isPicker && !isGradient && !isFill && !isSmear)) && !isSurfaceNone && !isFill && !isSmear;

            Color cursorCol = isStationaryLock
                ? isCtrlAlt ? new Color(1.0f, 0.2f, 0.5f, 0.95f) : new Color(0.1f, 0.9f, 0.95f, 0.95f)
                : isCleanup || isSmooth || isGrab || isCave || isSculpt || isInflate ? settings.geometryBrushColor : settings.surfaceBrushColor;
            DrawSceneViewBrushShape(hitPoint, hitNormal, settings, cursorCol);
            DrawSceneViewHUD(hitPoint, settings);
            bool isCaveWorklightActive = settings.isCaveMode || DPT_Vertex3DTerrainUI.IsWorklightActive;
            UpdateWorklight(hitPoint, hitNormal, isCaveWorklightActive);
            void ExecuteMultiTilePaint(Vector3 hitPt, Vector3 hitNorm, bool isCont, bool skipDynTopo = false, List<TerrainTileContext> prequeriedTiles = null, bool overrideBlend = false)
            {
                ExecuteMultiTilePaintStatic(hitPt, hitNorm, isCont, settings, library, targetObj, targetMesh, skipDynTopo, prequeriedTiles, overrideBlend);
            }

            void ExecuteMultiTileFill(Vector3 hitPt, Vector3 hitNorm, int triIdx)
            {
                ExecuteMultiTileFillStatic(hitPt, settings, library, targetObj, targetMesh);
            }

            void ExecuteMultiTileDustingFill(Vector3 hitPt)
            {
                ExecuteMultiTileDustingFillStatic(hitPt, settings, targetObj, targetMesh);
            }

            void ExecuteMultiTileSmear(Vector3 hitPt, Vector3 hitNorm, bool isStart)
            {
                ExecuteMultiTileSmearStatic(hitPt, isStart, settings, library, targetObj, targetMesh);
            }

            void ExecuteMultiTileCave(Vector3 hitPt, Vector3 hitNorm)
            {
                ExecuteMultiTileCaveStatic(hitPt, hitNorm, settings, library, targetObj, targetMesh, e.type == EventType.MouseDown);
            }

            List<TerrainTileContext> ExecuteMultiTileSculpt(Vector3 hitPt, Vector3 hitNorm, SculptAction act, bool allowSubdivision = true)
            {
                return ExecuteMultiTileSculptStatic(hitPt, hitNorm, act, settings, targetObj, targetMesh, allowSubdivision);
            }

            bool canStartBrush = !e.alt || isStationaryLock;
            if (e.type == EventType.MouseDown && e.button == 0 && canStartBrush)
            {
                using DPT_PenInputUtility.PressureScope<GroundBrushSettings> pressureScope = DPT_PenInputUtility.CreateScope(settings, e);

                DPT_UndoUtility.BeginStroke();
                DPT_BrushMeshCache.BeginStroke();
                _finishActiveInteraction = () =>
                {
                    EndMouseHoldStroke();
                    EndGrabSession(settings);
                    if (DPT_BrushMeshCache.StrokeActive)
                        FinalizeStroke(_lastCaveWorldPos ?? _lastStrokeWorldPos ?? hitPoint, settings, targetObj, targetMesh, onMeshModified);
                };
                _strokeTiles.Clear();
                settings.RandomizeMultiBiomeSeed();
                _lastDynTopoPaintPos = null;
                _lastCleanupWorldPos = null;
                DPT_SurfaceMathUtility.ResetSubdivideThrottle();

                SculptAction sculptAct = isInflate
                    ? (e.control ? SculptAction.Deflate : SculptAction.Inflate)
                    : isStationaryLock
                        ? (isCtrlAlt ? SculptAction.Lower : SculptAction.Raise)
                        : (e.control ? SculptAction.Lower : SculptAction.Raise);

                if (!isGrab && !isPicker && !isCleanup && !isFill)
                {
                    GUIUtility.hotControl = controlID;
                    StartMouseHoldStroke(
                        hitPoint,
                        hitNormal,
                        e.mousePosition,
                        settings,
                        library,
                        targetObj,
                        targetMesh,
                        isSmooth,
                        settings.isSculptMode || isInflate,
                        sculptAct,
                        onMeshModified,
                        isStationaryLock,
                        isBiomeBlend,
                        isPaint,
                        isGradient);
                }

                if (settings.isCaveMode)
                {
                    DPT_SurfaceSculptUtility.ResetCarveCooldowns();
                    _lockedCaveTargetObj = targetObj;
                    _lockedCaveIsStraight = (e.shift || e.control) && !e.alt;

                    if (_lockedCaveIsStraight && Camera.current != null)
                    {
                        Vector3 forwardDir = GetStraightCaveDirection(Camera.current, hitNormal, e.control);
                        _lockedCaveNormal = -forwardDir;
                    }
                    else
                    {
                        _lockedCaveNormal = hitNormal;
                    }

                    _lastCaveWorldPos = hitPoint;
                    _caveMouthWorldPos = hitPoint;
                    _hasGeometryModified = true;
                    ExecuteMultiTileCave(hitPoint, _lockedCaveNormal.Value);
                    onMeshModified?.Invoke();
                    e.Use();
                    return true;
                }

                if (settings.isCleanupMode)
                {
                    if (ApplyCleanupBrushSample(hitPoint, settings))
                    {
                        onMeshModified?.Invoke();
                    }

                    e.Use();
                    return true;
                }

                if (isGrab)
                {
                    Plane dragPlane = new(-Camera.current.transform.forward, hitPoint);
                    Ray startRay = HandleUtility.GUIPointToWorldRay(e.mousePosition);
                    Vector3 startPlanePt = hitPoint;
                    if (dragPlane.Raycast(startRay, out float startEnter))
                    {
                        startPlanePt = startRay.GetPoint(startEnter);
                    }

                    _currentGrabSession = new GrabStrokeSession
                    {
                        startHitPoint = hitPoint,
                        startHitNormal = hitNormal.normalized,
                        currentVisualPoint = hitPoint,
                        dragPlane = dragPlane,
                        startPlanePoint = startPlanePt,
                        startTargetObj = targetObj,
                        startTargetMesh = targetMesh,
                        tiles = new List<GrabTileData>(),
                        groups = new List<GrabUnifiedGroup>()
                    };

                    List<TerrainTileContext> tiles = GetIntersectingTerrainTiles(hitPoint, settings.radius);
                    _ = tiles.RemoveAll(t => t.gameObject == null || !DPT_Vertex3DTerrainUI.IsTileSculptable(t.gameObject));
                    if (tiles.Count == 0 && targetObj != null && targetMesh != null && DPT_Vertex3DTerrainUI.IsTileSculptable(targetObj))
                    {
                        tiles.Add(new TerrainTileContext
                        {
                            gameObject = targetObj,
                            transform = targetObj.transform,
                            mesh = targetMesh,
                            collider = targetObj.GetComponent<MeshCollider>()
                        });
                    }
                    if (tiles.Count == 0)
                    {
                        _currentGrabSession = null;
                        return false;
                    }
                    GUIUtility.hotControl = controlID;
                    HashSet<GameObject> allGos = new();
                    for (int i = 0; i < tiles.Count; i++)
                    {
                        _ = allGos.Add(tiles[i].gameObject);
                    }

                    for (int i = 0; i < tiles.Count; i++)
                    {
                        List<TileSeam> tSeams = DPT_TileSeamLedger.GetSeamsForTile(tiles[i].gameObject);
                        for (int s = 0; s < tSeams.Count; s++)
                        {
                            GameObject otherGo = tSeams[s].tileAGo == tiles[i].gameObject ? tSeams[s].tileBGo : tSeams[s].tileAGo;
                            if (otherGo != null && DPT_Vertex3DTerrainUI.IsTileSculptable(otherGo) && allGos.Add(otherGo))
                            {
                                MeshFilter mf = otherGo.GetComponent<MeshFilter>();
                                if (mf != null && mf.sharedMesh != null)
                                {
                                    tiles.Add(new TerrainTileContext
                                    {
                                        gameObject = otherGo,
                                        transform = otherGo.transform,
                                        meshFilter = mf,
                                        mesh = mf.sharedMesh,
                                        collider = otherGo.GetComponent<MeshCollider>()
                                    });
                                }
                            }
                        }
                    }

                    for (int ti = 0; ti < tiles.Count; ti++)
                    {
                        TerrainTileContext t = tiles[ti];
                        RecordTileUndo(t.mesh, "Grab Surface Geometry");
                        // UNT0042: Capture each tile's original geometry once when the grab session starts.
#pragma warning disable UNT0042
                        Vector3[] origVerts = t.mesh.vertices;
#pragma warning restore UNT0042
                        // UNT0042: Capture each tile's original normals once when the grab session starts.
#pragma warning disable UNT0042
                        Vector3[] origNormals = t.mesh.normals;
#pragma warning restore UNT0042
                        (float nomW, float nomL, _) = DPT_SurfaceTileManager.GetTileNominalDimensions(t.mesh);
                        _currentGrabSession.tiles.Add(new GrabTileData
                        {
                            tile = t,
                            initialLocalVerts = origVerts,
                            initialLocalNormals = origNormals != null && origNormals.Length == origVerts.Length ? origNormals : null,
                            currentLocalVerts = (Vector3[])origVerts.Clone(),
                            halfW = nomW * 0.5f,
                            halfL = nomL * 0.5f
                        });
                    }

                    const float gridTol = 0.005f;
                    const float invGrid = 1f / gridTol;
                    Vector3Int PosKey(Vector3 p)
                    {
                        return new(
                        Mathf.RoundToInt(p.x * invGrid),
                        Mathf.RoundToInt(p.y * invGrid),
                        Mathf.RoundToInt(p.z * invGrid));
                    }

                    Dictionary<Vector3Int, GrabUnifiedGroup> spatialGroups = new();
                    Dictionary<(int tileIdx, int vertIdx), GrabUnifiedGroup> vertToGroup = new();

                    for (int ti = 0; ti < _currentGrabSession.tiles.Count; ti++)
                    {
                        GrabTileData td = _currentGrabSession.tiles[ti];
                        Matrix4x4 l2w = td.tile.transform.localToWorldMatrix;
                        Vector3[] verts = td.initialLocalVerts;
                        for (int vi = 0; vi < verts.Length; vi++)
                        {
                            Vector3 wp = l2w.MultiplyPoint3x4(verts[vi]);
                            Vector3Int key = PosKey(wp);
                            if (!spatialGroups.TryGetValue(key, out GrabUnifiedGroup grp))
                            {
                                grp = new GrabUnifiedGroup();
                                spatialGroups[key] = grp;
                            }
                            grp.entries.Add((ti, vi));
                            vertToGroup[(ti, vi)] = grp;
                        }
                    }
                    if (tiles.Count > 1)
                    {
                        DPT_TileSeamLedger.EnsureSeamsForTileSet(tiles);
                    }
                    List<TileSeam> activeSeams = DPT_TileSeamLedger.GetSeamsForTiles(tiles);
                    void MergeSeamNodes(List<SeamNode> nodes, bool isSurface, TileSeam seam)
                    {
                        if (nodes == null)
                        {
                            return;
                        }

                        int tA = tiles.FindIndex(t => t.gameObject == seam.tileAGo);
                        int tB = tiles.FindIndex(t => t.gameObject == seam.tileBGo);
                        if (tA < 0 || tB < 0)
                        {
                            return;
                        }

                        for (int n = 0; n < nodes.Count; n++)
                        {
                            SeamNode sn = nodes[n];
                            GrabUnifiedGroup targetGroup = null;

                            for (int i = 0; i < sn.vertIndicesA.Count; i++)
                            {
                                if (vertToGroup.TryGetValue((tA, sn.vertIndicesA[i]), out targetGroup))
                                {
                                    break;
                                }
                            }
                            if (targetGroup == null)
                            {
                                for (int i = 0; i < sn.vertIndicesB.Count; i++)
                                {
                                    if (vertToGroup.TryGetValue((tB, sn.vertIndicesB[i]), out targetGroup))
                                    {
                                        break;
                                    }
                                }
                            }
                            if (targetGroup == null)
                            {
                                continue;
                            }

                            if (isSurface)
                            {
                                targetGroup.isSurfaceSeam = true;
                                targetGroup.isXSeam = seam.isXSeam;
                            }
                            else
                            {
                                targetGroup.isTunnelOrMouth = true;
                            }

                            for (int i = 0; i < sn.vertIndicesA.Count; i++)
                            {
                                (int tA, int) keyA = (tA, sn.vertIndicesA[i]);
                                if (vertToGroup.TryGetValue(keyA, out GrabUnifiedGroup other) && other != targetGroup)
                                {
                                    for (int k = 0; k < other.entries.Count; k++)
                                    {
                                        if (!targetGroup.entries.Contains(other.entries[k]))
                                        {
                                            targetGroup.entries.Add(other.entries[k]);
                                        }

                                        vertToGroup[other.entries[k]] = targetGroup;
                                    }
                                }
                            }
                            for (int i = 0; i < sn.vertIndicesB.Count; i++)
                            {
                                (int tB, int) keyB = (tB, sn.vertIndicesB[i]);
                                if (vertToGroup.TryGetValue(keyB, out GrabUnifiedGroup other) && other != targetGroup)
                                {
                                    for (int k = 0; k < other.entries.Count; k++)
                                    {
                                        if (!targetGroup.entries.Contains(other.entries[k]))
                                        {
                                            targetGroup.entries.Add(other.entries[k]);
                                        }

                                        vertToGroup[other.entries[k]] = targetGroup;
                                    }
                                }
                            }
                        }
                    }

                    for (int s = 0; s < activeSeams.Count; s++)
                    {
                        MergeSeamNodes(activeSeams[s].nodes, true, activeSeams[s]);
                        MergeSeamNodes(activeSeams[s].featureNodes, false, activeSeams[s]);
                    }

                    HashSet<GameObject> grabWorkingTiles = new();
                    for (int ti = 0; ti < _currentGrabSession.tiles.Count; ti++)
                    {
                        if (_currentGrabSession.tiles[ti].tile.gameObject != null)
                        {
                            _ = grabWorkingTiles.Add(_currentGrabSession.tiles[ti].tile.gameObject);
                        }
                    }

                    for (int ti = 0; ti < _currentGrabSession.tiles.Count; ti++)
                    {
                        GameObject thisGo = _currentGrabSession.tiles[ti].tile.gameObject;
                        if (thisGo == null)
                        {
                            continue;
                        }

                        List<TileSeam> allTileSeams = DPT_TileSeamLedger.GetSeamsForTile(thisGo);
                        for (int s = 0; s < allTileSeams.Count; s++)
                        {
                            TileSeam seam = allTileSeams[s];
                            if (seam == null)
                            {
                                continue;
                            }

                            seam.EnsureGameObjectsLinked(tiles);
                            bool isA = seam.tileAGo == thisGo || seam.tileAName == thisGo.name;
                            bool isB = seam.tileBGo == thisGo || seam.tileBName == thisGo.name;
                            if (!isA && !isB)
                            {
                                continue;
                            }

                            GameObject otherGo = isA ? seam.tileBGo : seam.tileAGo;
                            bool otherEditable =
                                otherGo != null &&
                                grabWorkingTiles.Contains(otherGo) &&
                                DPT_Vertex3DTerrainUI.IsTileSculptable(otherGo);

                            if (otherEditable)
                            {
                                continue;
                            }

                            void LockNodes(List<SeamNode> nodes)
                            {
                                if (nodes == null)
                                {
                                    return;
                                }

                                for (int n = 0; n < nodes.Count; n++)
                                {
                                    List<int> indices = isA ? nodes[n].vertIndicesA : nodes[n].vertIndicesB;
                                    if (indices == null)
                                    {
                                        continue;
                                    }

                                    for (int vi = 0; vi < indices.Count; vi++)
                                    {
                                        if (vertToGroup.TryGetValue((ti, indices[vi]), out GrabUnifiedGroup lockedGroup))
                                        {
                                            lockedGroup.isLockedByInactiveNeighbor = true;
                                        }
                                    }
                                }
                            }

                            LockNodes(seam.nodes);
                            LockNodes(seam.featureNodes);
                        }
                    }

                    for (int ti = 0; ti < _currentGrabSession.tiles.Count; ti++)
                    {
                        GrabTileData td = _currentGrabSession.tiles[ti];
                        Vector3[] verts = td.initialLocalVerts;
                        Matrix4x4 l2w = td.tile.transform.localToWorldMatrix;
                        (HashSet<int> perimeterVerts, HashSet<int> tunnelMouths) = DPT_SurfaceSculptUtility.CategorizeBoundaryVertices(td.tile.mesh, null, td.tile.gameObject);

                        if (tunnelMouths != null)
                        {
                            foreach (int tvi in tunnelMouths)
                            {
                                if (vertToGroup.TryGetValue((ti, tvi), out GrabUnifiedGroup tGrp))
                                {
                                    tGrp.isTunnelOrMouth = true;
                                }
                            }
                        }
                    }
                    var grabContexts = new List<TerrainTileContext>();
                    foreach (GrabTileData td in _currentGrabSession.tiles)
                    {
                        grabContexts.Add(td.tile);
                    }

                    HashSet<int>[] editingLocks = DPT_EditingMaskUtility.GeometryLocks(grabContexts);
                    if (editingLocks != null)
                    {
                        for (int ti = 0; ti < editingLocks.Length; ti++)
                        {
                            foreach (int vi in editingLocks[ti])
                            {
                                if (vertToGroup.TryGetValue((ti, vi), out GrabUnifiedGroup group))
                                {
                                    group.isLockedByInactiveNeighbor = true;
                                }
                            }
                        }
                    }

                    HashSet<GrabUnifiedGroup> distinctGroups = new(vertToGroup.Values);
                    float grabRadius = settings.GetGeometryRadius();
                    float maxGrabBackDepth = Mathf.Clamp(grabRadius * 0.10f, 0.03f, 0.30f);
                    const float minGrabFacingDot = -0.15f;

                    foreach (GrabUnifiedGroup grp in distinctGroups)
                    {
                        if (grp.entries.Count == 0 || grp.isLockedByInactiveNeighbor)
                        {
                            continue;
                        }

                        Vector3 avgW = Vector3.zero;
                        Vector3 avgNormalW = Vector3.zero;
                        int normalCount = 0;

                        for (int k = 0; k < grp.entries.Count; k++)
                        {
                            (int ti, int vi) = grp.entries[k];
                            GrabTileData td = _currentGrabSession.tiles[ti];
                            avgW += td.tile.transform.localToWorldMatrix.MultiplyPoint3x4(td.initialLocalVerts[vi]);

                            if (td.initialLocalNormals != null &&
                                vi >= 0 && vi < td.initialLocalNormals.Length)
                            {
                                Vector3 worldNormal = td.tile.transform.TransformDirection(td.initialLocalNormals[vi]);
                                if (worldNormal.sqrMagnitude > 0.000001f)
                                {
                                    avgNormalW += worldNormal.normalized;
                                    normalCount++;
                                }
                            }
                        }

                        avgW /= grp.entries.Count;
                        grp.initialWorldPos = avgW;

                        Vector3 fromHit = avgW - hitPoint;
                        if (fromHit.sqrMagnitude > grabRadius * grabRadius)
                        {
                            continue;
                        }
                        bool hasGrabNormal = normalCount > 0 && avgNormalW.sqrMagnitude > 0.000001f;
                        float grabFacingDot = 1f;
                        if (hasGrabNormal)
                        {
                            avgNormalW.Normalize();
                            grabFacingDot = Vector3.Dot(avgNormalW, hitNormal);
                            if (grabFacingDot < minGrabFacingDot)
                            {
                                continue;
                            }
                        }
                        float signedSurfaceDepth = Vector3.Dot(fromHit, hitNormal);
                        if (signedSurfaceDepth < -maxGrabBackDepth &&
                            (!hasGrabNormal || grabFacingDot < 0.35f))
                        {
                            continue;
                        }

                        float w = CalculateCornerDelta(
                            avgW,
                            hitPoint,
                            hitNormal,
                            grabRadius,
                            Mathf.Min(settings.sculptStrength, 1.0f),
                            settings.geometryFalloff,
                            settings.geometryShape,
                            0f,
                            0f);

                        if (w > 0f)
                        {
                            grp.weight = w;
                            _currentGrabSession.groups.Add(grp);
                        }
                    }

                    onMeshModified?.Invoke();
                    e.Use();
                    return true;
                }

                if (isPicker)
                {
                    SampleGroundAtHit(hitTri, hitPoint, targetMesh, targetObj.transform, settings);
                    e.Use();
                    return true;
                }

                bool didAnyAction = false;
                List<TerrainTileContext> affectedTiles = null;
                if (isSmooth)
                {
                    _hasGeometryModified = true;
                    _lastSmoothStrokeTime = EditorApplication.timeSinceStartup;
                    _lastHoldStrokeTime = _lastSmoothStrokeTime;
                    affectedTiles = ExecuteMultiTileSculpt(hitPoint, hitNormal, SculptAction.Smooth);
                    RegisterStrokeTiles(affectedTiles);
                    didAnyAction = true;
                }
                else if (settings.isSculptMode || isInflate)
                {
                    _lastStrokeWorldPos = hitPoint;
                    _lastSculptStrokeTime = EditorApplication.timeSinceStartup;
                    _lastHoldStrokeTime = _lastSculptStrokeTime;
                    _hasGeometryModified = true;
                    affectedTiles = ExecuteMultiTileSculpt(hitPoint, hitNormal, sculptAct);
                    RegisterStrokeTiles(affectedTiles);
                    didAnyAction = true;
                }
                if (isDustingFill)
                {
                    _hasAnyBrushModified = true;
                    ExecuteMultiTileDustingFill(hitPoint);
                    didAnyAction = true;
                }
                else if (isFill)
                {
                    _hasAnyBrushModified = true;
                    ExecuteMultiTileFill(hitPoint, hitNormal, hitTri);
                    didAnyAction = true;
                }
                else if (isSmear)
                {
                    _hasAnyBrushModified = true;
                    _lastStrokeWorldPos = hitPoint;
                    _lastHoldStrokeTime = EditorApplication.timeSinceStartup;
                    ExecuteMultiTileSmear(hitPoint, hitNormal, true);
                    didAnyAction = true;
                }
                else if (isGradient)
                {
                    _hasAnyBrushModified = true;
                    _lastStrokeWorldPos = hitPoint;
                    _lastHoldStrokeTime = EditorApplication.timeSinceStartup;
                    float gradSharpness = DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.gradientSharpness : 1.0f;
                    int secID = DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.gradientSecondaryGroundID : 1;
                    float slopeAngle = DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.slopeAngleThreshold : 35f;
                    List<TerrainTileContext> tiles = affectedTiles ?? GetIntersectingTerrainTiles(hitPoint, settings.GetSurfaceRadius());
                    DPT_SurfaceGradientUtility.ApplySlopeGradientLocalMultiTile(
                        hitPoint,
                        settings.GetSurfaceRadius(),
                        tiles,
                        settings.activeGroundID,
                        secID,
                        slopeAngle,
                        gradSharpness,
                        settings.paintOpacity);
                    didAnyAction = true;
                }
                else if (isBiomeBlend)
                {
                    _hasGeometryModified = _hasGeometryModified || false;
                    _hasAnyBrushModified = true;
                    _lastStrokeWorldPos = hitPoint;
                    _lastHoldStrokeTime = EditorApplication.timeSinceStartup;
                    ExecuteMultiTilePaint(hitPoint, hitNormal, false, prequeriedTiles: affectedTiles, overrideBlend: true);
                    didAnyAction = true;
                }
                else if (isPaint)
                {
                    _hasGeometryModified = _hasGeometryModified || false;
                    _hasAnyBrushModified = true;
                    _lastStrokeWorldPos = hitPoint;
                    _lastHoldStrokeTime = EditorApplication.timeSinceStartup;
                    ExecuteMultiTilePaint(hitPoint, hitNormal, false, prequeriedTiles: affectedTiles, overrideBlend: false);
                    didAnyAction = true;
                }

                if (didAnyAction)
                {
                    onMeshModified?.Invoke();
                    e.Use();
                    return true;
                }
            }
            else if (e.type == EventType.MouseDrag && e.button == 0 && DPT_BrushMeshCache.StrokeActive && (!e.alt || _isStationaryHoldActive || isStationaryLock))
            {
                if (IsMouseButtonReleased())
                {
                    bool wasGrabSession = _currentGrabSession != null;
                    Vector3 finalStrokePos = (settings != null && settings.isCaveMode && _lastCaveWorldPos.HasValue) ? _lastCaveWorldPos.Value : hitPoint;
                    Vector3 finalStrokeNorm = (settings != null && settings.isCaveMode && _lockedCaveNormal.HasValue) ? _lockedCaveNormal.Value : hitNormal;

                    EndMouseHoldStroke();
                    _lockedCaveTargetObj = null;
                    _lockedCaveNormal = null;
                    _lastCaveWorldPos = null;
                    _caveMouthWorldPos = null;
                    _lockedCaveIsStraight = false;
                    DPT_SurfaceSculptUtility.ResetCarveCooldowns();
                    DPT_UndoUtility.ClearStrokeTracking();
                    _isSmearActive = false;
                    _smearBiomeBuffer = null;
                    EndGrabSession(settings);

                    if (wasGrabSession && (_hasGeometryModified || _hasAnyBrushModified))
                    {
                        FinalizeStroke(finalStrokePos, settings, targetObj, targetMesh, onMeshModified);
                    }
                    FinishActiveInteraction();

                    GUIUtility.hotControl = 0;
                    _lastStrokeWorldPos = null;
                    _lastSmoothStrokeTime = 0;
                    _lastSculptStrokeTime = 0;
                    e.Use();
                    return true;
                }

                using DPT_PenInputUtility.PressureScope<GroundBrushSettings> pressureScope = DPT_PenInputUtility.CreateScope(settings, e);

                if (_isStationaryHoldActive)
                {
                    e.Use();
                    return true;
                }

                if (_isMouseHolding)
                {
                    float screenDist = (e.mousePosition - _holdScreenPos).magnitude;
                    if (screenDist > 3f)
                    {
                        UpdateMouseHoldPosition(hitPoint, hitNormal, e.mousePosition);
                    }
                }

                if (settings.isCaveMode)
                {
                    if (!_lockedCaveNormal.HasValue)
                    {
                        _lockedCaveNormal = hitNormal;
                        _lastCaveWorldPos = hitPoint;
                        _caveMouthWorldPos = hitPoint;
                    }
                    _hasGeometryModified = true;
                    ExecuteMultiTileCave(hitPoint, _lockedCaveNormal.Value);
                    if (isPaint)
                    {
                        GameObject activeObj = _lockedCaveTargetObj != null ? _lockedCaveTargetObj : targetObj;
                        Mesh activeMesh = activeObj != null && activeObj.TryGetComponent(out MeshFilter mf) ? mf.sharedMesh : targetMesh;
                        if (activeObj != null && activeMesh != null && IsTerrainTile(activeObj))
                        {
                            List<TerrainTileContext> paintTiles = new()
                            {
                                new TerrainTileContext
                                {
                                    gameObject = activeObj,
                                    transform = activeObj.transform,
                                    mesh = activeMesh,
                                    meshFilter = activeObj.GetComponent<MeshFilter>(),
                                    collider = activeObj.GetComponent<MeshCollider>()
                                }
                            };
                            ExecuteMultiTilePaint(hitPoint, hitNormal, true, prequeriedTiles: paintTiles);
                        }
                    }
                    else if (isBiomeBlend)
                    {
                        ExecuteMultiTilePaint(hitPoint, hitNormal, true);
                    }
                    onMeshModified?.Invoke();
                    e.Use();
                    return true;
                }

                if (settings.isCleanupMode)
                {
                    if (ApplyCleanupBrushSample(hitPoint, settings))
                    {
                        onMeshModified?.Invoke();
                    }

                    e.Use();
                    return true;
                }

                if (isGrab)
                {
                    if (_currentGrabSession != null && _currentGrabSession.groups.Count > 0)
                    {
                        _hasGeometryModified = true;
                        Ray currentRay = HandleUtility.GUIPointToWorldRay(e.mousePosition);
                        if (_currentGrabSession.dragPlane.Raycast(currentRay, out float enterDist))
                        {
                            Vector3 currentPlanePt = currentRay.GetPoint(enterDist);
                            Vector3 worldDelta = currentPlanePt - _currentGrabSession.startPlanePoint;

                            for (int gi = 0; gi < _currentGrabSession.groups.Count; gi++)
                            {
                                GrabUnifiedGroup g = _currentGrabSession.groups[gi];
                                if (g.isLockedByInactiveNeighbor)
                                {
                                    continue;
                                }

                                Vector3 targetW = g.initialWorldPos + (worldDelta * g.weight);

                                for (int eIdx = 0; eIdx < g.entries.Count; eIdx++)
                                {
                                    (int ti, int vi) = g.entries[eIdx];
                                    GrabTileData td = _currentGrabSession.tiles[ti];
                                    Vector3 localP = td.tile.transform.worldToLocalMatrix.MultiplyPoint3x4(targetW);
                                    td.currentLocalVerts[vi] = localP;
                                }
                            }

                            for (int ti = 0; ti < _currentGrabSession.tiles.Count; ti++)
                            {
                                GrabTileData td = _currentGrabSession.tiles[ti];
                                td.tile.mesh.SetVertices(td.currentLocalVerts, 0, td.currentLocalVerts.Length,
                                    MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);

                                DPT_SurfaceMathUtility.ApplyNormalsAndTangents(td.tile.mesh, settings.isSmoothShaded);
                                td.tile.mesh.RecalculateBounds();
                                EditorUtility.SetDirty(td.tile.mesh);
                            }
                        }

                        onMeshModified?.Invoke();
                        e.Use();
                        return true;
                    }
                }
                bool didDragAction = false;
                List<TerrainTileContext> dragTiles = null;
                double now = EditorApplication.timeSinceStartup;

                if (isSmooth)
                {
                    if (_lastSmoothStrokeTime <= 0 || now - _lastSmoothStrokeTime >= 0.016)
                    {
                        _lastSmoothStrokeTime = now;
                        _lastHoldStrokeTime = now;
                        _hasGeometryModified = true;
                        float geomRad = settings.GetGeometryRadius();
                        if (_lastStrokeWorldPos.HasValue)
                        {
                            float dist = Vector3.Distance(_lastStrokeWorldPos.Value, hitPoint);
                            float step = Mathf.Max(0.1f, geomRad * 0.45f);
                            if (dist > step)
                            {
                                int numSteps = Mathf.Clamp(Mathf.FloorToInt(dist / step), 1, 3);
                                for (int s = 1; s <= numSteps; s++)
                                {
                                    Vector3 interpPt = Vector3.Lerp(_lastStrokeWorldPos.Value, hitPoint, (float)s / numSteps);
                                    bool isLastStep = s == numSteps;
                                    List<TerrainTileContext> stepTiles = ExecuteMultiTileSculpt(
                                        interpPt,
                                        hitNormal,
                                        SculptAction.Smooth,
                                        allowSubdivision: isLastStep);
                                    RegisterStrokeTiles(stepTiles);
                                    dragTiles = stepTiles;
                                }
                            }
                            else
                            {
                                dragTiles = ExecuteMultiTileSculpt(hitPoint, hitNormal, SculptAction.Smooth);
                            }
                        }
                        else
                        {
                            dragTiles = ExecuteMultiTileSculpt(hitPoint, hitNormal, SculptAction.Smooth);
                        }
                        RegisterStrokeTiles(dragTiles);
                        _lastStrokeWorldPos = hitPoint;
                        didDragAction = true;
                    }
                }
                else if (settings.isSculptMode || isInflate)
                {
                    if (_lastSculptStrokeTime <= 0 || now - _lastSculptStrokeTime >= 0.016)
                    {
                        _lastSculptStrokeTime = now;
                        _lastHoldStrokeTime = now;
                        _hasGeometryModified = true;
                        SculptAction act = isInflate
                            ? (e.control ? SculptAction.Deflate : SculptAction.Inflate)
                            : (e.control ? SculptAction.Lower : SculptAction.Raise);
                        float geomRad = settings.GetGeometryRadius();
                        if (_lastStrokeWorldPos.HasValue)
                        {
                            float dist = Vector3.Distance(_lastStrokeWorldPos.Value, hitPoint);
                            float step = Mathf.Max(0.1f, geomRad * 0.45f);
                            if (dist > step)
                            {
                                int numSteps = Mathf.Clamp(Mathf.FloorToInt(dist / step), 1, 3);
                                for (int s = 1; s <= numSteps; s++)
                                {
                                    Vector3 interpPt = Vector3.Lerp(_lastStrokeWorldPos.Value, hitPoint, (float)s / numSteps);
                                    bool isLastStep = s == numSteps;
                                    List<TerrainTileContext> stepTiles = ExecuteMultiTileSculpt(
                                        interpPt,
                                        hitNormal,
                                        act,
                                        allowSubdivision: isLastStep);
                                    RegisterStrokeTiles(stepTiles);
                                    dragTiles = stepTiles;
                                }
                            }
                            else
                            {
                                dragTiles = ExecuteMultiTileSculpt(hitPoint, hitNormal, act);
                            }
                        }
                        else
                        {
                            dragTiles = ExecuteMultiTileSculpt(hitPoint, hitNormal, act);
                        }
                        RegisterStrokeTiles(dragTiles);
                        _lastStrokeWorldPos = hitPoint;
                        didDragAction = true;
                    }
                }
                if (isGradient)
                {
                    _hasAnyBrushModified = true;
                    _lastHoldStrokeTime = now;
                    float gradSharpness = DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.gradientSharpness : 1.0f;
                    int secID = DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.gradientSecondaryGroundID : 1;
                    float slopeAngle = DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.slopeAngleThreshold : 35f;
                    List<TerrainTileContext> tiles = dragTiles ?? GetIntersectingTerrainTiles(hitPoint, settings.GetSurfaceRadius());
                    DPT_SurfaceGradientUtility.ApplySlopeGradientLocalMultiTile(
                        hitPoint,
                        settings.GetSurfaceRadius(),
                        tiles,
                        settings.activeGroundID,
                        secID,
                        slopeAngle,
                        gradSharpness,
                        settings.paintOpacity);
                    didDragAction = true;
                }
                else if (isSmear)
                {
                    _hasAnyBrushModified = true;
                    _lastHoldStrokeTime = now;
                    float surfRad = settings.GetSurfaceRadius();
                    if (_lastStrokeWorldPos.HasValue)
                    {
                        float dist = Vector3.Distance(_lastStrokeWorldPos.Value, hitPoint);
                        float step = Mathf.Max(0.1f, surfRad * 0.35f);
                        int numSteps = Mathf.Clamp(Mathf.FloorToInt(dist / step), 1, 4);
                        for (int s = 1; s <= numSteps; s++)
                        {
                            Vector3 interpPt = Vector3.Lerp(_lastStrokeWorldPos.Value, hitPoint, (float)s / numSteps);
                            ExecuteMultiTileSmear(interpPt, hitNormal, false);
                        }
                    }
                    else
                    {
                        ExecuteMultiTileSmear(hitPoint, hitNormal, false);
                    }
                    didDragAction = true;
                }
                else if (isBiomeBlend || isPaint)
                {
                    bool blendOnly = isBiomeBlend;
                    _hasGeometryModified = _hasGeometryModified || false;
                    _hasAnyBrushModified = true;
                    _lastHoldStrokeTime = now;
                    float surfRad = settings.GetSurfaceRadius();
                    List<TerrainTileContext> paintTiles = dragTiles ?? GetIntersectingTerrainTiles(hitPoint, surfRad);
                    if (_lastStrokeWorldPos.HasValue)
                    {
                        float dist = Vector3.Distance(_lastStrokeWorldPos.Value, hitPoint);
                        float step = Mathf.Max(0.1f, surfRad * 0.4f);
                        int maxSteps = surfRad >= 8f ? 1 : 3;
                        int numSteps = Mathf.Clamp(Mathf.FloorToInt(dist / step), 1, maxSteps);
                        for (int s = 1; s <= numSteps; s++)
                        {
                            Vector3 interpPt = Vector3.Lerp(_lastStrokeWorldPos.Value, hitPoint, (float)s / numSteps);
                            ExecuteMultiTilePaint(interpPt, hitNormal, true, prequeriedTiles: paintTiles, overrideBlend: blendOnly);
                        }
                    }
                    else
                    {
                        ExecuteMultiTilePaint(hitPoint, hitNormal, true, prequeriedTiles: paintTiles, overrideBlend: blendOnly);
                    }
                    didDragAction = true;
                }

                if (didDragAction)
                {
                    _lastStrokeWorldPos = hitPoint;
                    onMeshModified?.Invoke();
                    e.Use();
                    return true;
                }
            }
            else if ((e.type == EventType.MouseUp && e.button == 0) || (e.type == EventType.Ignore && GUIUtility.hotControl == controlID))
            {
                Vector3 finalStrokePos = (settings != null && settings.isCaveMode && _lastCaveWorldPos.HasValue) ? _lastCaveWorldPos.Value : hitPoint;
                Vector3 finalStrokeNorm = (settings != null && settings.isCaveMode && _lockedCaveNormal.HasValue) ? _lockedCaveNormal.Value : hitNormal;

                EndMouseHoldStroke();
                _lockedCaveTargetObj = null;
                _lockedCaveNormal = null;
                _lastCaveWorldPos = null;
                _caveMouthWorldPos = null;
                _lockedCaveIsStraight = false;
                DPT_SurfaceSculptUtility.ResetCarveCooldowns();
                DPT_UndoUtility.ClearStrokeTracking();
                _isSmearActive = false;
                _smearBiomeBuffer = null;
                EndGrabSession(settings);

                if (_hasGeometryModified || _hasAnyBrushModified)
                {
                    FinalizeStroke(finalStrokePos, settings, targetObj, targetMesh, onMeshModified);
                }
                FinishActiveInteraction();

                GUIUtility.hotControl = 0;
                _lastStrokeWorldPos = null;
                _lastSmoothStrokeTime = 0;
                _lastSculptStrokeTime = 0;
                e.Use();
                return true;
            }

            return false;
        }

        internal static bool ApplyCleanupBrushSample(Vector3 hitPoint, GroundBrushSettings settings)
        {
            if (settings == null || settings.cleanupStrength <= 0f)
            {
                return false;
            }

            float radius = settings.GetGeometryRadius();
            float spacing = Mathf.Clamp(radius * 0.15f, 0.05f, 1f);
            if (_lastCleanupWorldPos.HasValue &&
                (hitPoint - _lastCleanupWorldPos.Value).sqrMagnitude < spacing * spacing)
            {
                return false;
            }

            _lastCleanupWorldPos = hitPoint;
            List<TerrainTileContext> tiles = GetIntersectingTerrainTiles(hitPoint, radius);
            List<TerrainTileContext> modified = new();
            float cleanupEdgeLength = Mathf.Clamp(radius * 0.75f, 0.4f, 16f);
            foreach (TerrainTileContext tile in tiles)
            {
                if (!DPT_Vertex3DTerrainUI.IsTileSculptable(tile.gameObject)) continue;
                if (DPT_SurfaceDecimationUtility.CleanupMeshGeometry(tile.mesh, tile.transform,
                        2.5f, cleanupEdgeLength, true, hitPoint, radius, settings.cleanupStrength))
                {
                    modified.Add(tile);
                }
            }

            if (modified.Count == 0)
            {
                return false;
            }

            _hasGeometryModified = true;
            RegisterStrokeTiles(modified);
            if (tiles.Count > 1)
            {
                SynchronizeTile3DPositionsAndNormals(tiles, settings.isSmoothShaded, hitPoint, radius);
                SynchronizeTileBoundaries(tiles, hitPoint, radius);
            }
            return true;
        }

        private static void EndGrabSession(GroundBrushSettings settings)
        {
            using DPT_TileSeamLedger.SeamQueryScope seamQuery = DPT_TileSeamLedger.BeginSeamQuery();
            if (_currentGrabSession == null)
            {
                return;
            }

            if (_currentGrabSession.tiles.Count > 0)
            {
                HashSet<GameObject> allSyncGos = new();
                List<TerrainTileContext> allSyncTiles = new();
                for (int ti = 0; ti < _currentGrabSession.tiles.Count; ti++)
                {
                    TerrainTileContext tc = _currentGrabSession.tiles[ti].tile;
                    if (tc.gameObject != null && allSyncGos.Add(tc.gameObject))
                    {
                        allSyncTiles.Add(tc);
                    }

                    List<TileSeam> tileSeams = DPT_TileSeamLedger.GetSeamsForTile(tc.gameObject);
                    for (int s = 0; s < tileSeams.Count; s++)
                    {
                        GameObject otherGo = tileSeams[s].tileAGo == tc.gameObject ? tileSeams[s].tileBGo : tileSeams[s].tileAGo;
                        if (otherGo != null && allSyncGos.Add(otherGo))
                        {
                            MeshFilter mf = otherGo.GetComponent<MeshFilter>();
                            if (mf != null && mf.sharedMesh != null)
                            {
                                allSyncTiles.Add(new TerrainTileContext
                                {
                                    gameObject = otherGo,
                                    transform = otherGo.transform,
                                    meshFilter = mf,
                                    mesh = mf.sharedMesh,
                                    collider = otherGo.GetComponent<MeshCollider>()
                                });
                            }
                        }
                    }
                }

                if (allSyncTiles.Count > 1)
                {
                    DPT_TileSeamLedger.SynchronizeSeams(
                        allSyncTiles,
                        settings != null && settings.isSmoothShaded,
                        _currentGrabSession.startHitPoint,
                        settings != null ? settings.radius * 2.0f : 10f,
                        updateColliders: true,
               uploadMeshData: true);
                }

                for (int ti = 0; ti < allSyncTiles.Count; ti++)
                {
                    TerrainTileContext t = allSyncTiles[ti];
                    if (t.gameObject == null || t.mesh == null)
                    {
                        continue;
                    }

                    DPT_TileSeamLedger.RemapSeamIndicesAfterRebuild(t.gameObject, t.mesh);
                    if (t.collider != null)
                    {
                        t.collider.sharedMesh = null;
                        t.collider.sharedMesh = t.mesh;
                    }
                }
            }

            _currentGrabSession = null;
        }

        public struct TerrainTileContext
        {
            public GameObject gameObject;
            public Transform transform;
            public MeshFilter meshFilter;
            public Mesh mesh;
            public MeshCollider collider;
        }

        private static bool IsMouseButtonReleased()
        {
            return RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? (GetAsyncKeyState(0x01) & 0x8000) == 0
                : Event.current != null && Event.current.rawType == EventType.MouseUp;
        }

        private static void OnEditorUpdate()
        {
            if (_finishActiveInteraction != null && IsMouseButtonReleased())
            {
                FinishActiveInteraction();
                return;
            }
            if (!_isMouseHolding || _holdSettings == null)
            {
                return;
            }

            if (IsMouseButtonReleased())
            {
                EndMouseHoldStroke();
                return;
            }
            if ((_holdSettings.isSculptMode || IsInflateToolActive()) && !_isStationaryHoldActive)
            {
                return;
            }

            if (_isStationaryHoldActive && RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                bool altPressed = (GetAsyncKeyState(0x12) & 0x8000) != 0;
                if (!altPressed)
                {
                    EndMouseHoldStroke();
                    return;
                }
            }

            double now = EditorApplication.timeSinceStartup;
            if (now - _lastHoldStrokeTime < 0.033)
            {
                return;
            }
            _lastHoldStrokeTime = now;

            PerformHoldStrokeStep();
        }

        private static void StartMouseHoldStroke(
            Vector3 hitPoint,
            Vector3 hitNormal,
            Vector2 screenPos,
            GroundBrushSettings settings,
            DPT_BiomeLibrary library,
            GameObject targetObj,
            Mesh targetMesh,
            bool isSmooth,
            bool isSculpt,
            SculptAction sculptAction,
            Action onMeshModified,
            bool isStationaryHold = false,
            bool isBiomeBlend = false,
            bool isPaint = false,
            bool isGradient = false)
        {
            _isMouseHolding = true;
            _isStationaryHoldActive = isStationaryHold;
            _initialHitPoint = hitPoint;
            _lockedPlanarCenter = hitPoint;
            _currentHoldWorldPos = hitPoint;
            _currentHoldWorldNormal = hitNormal;
            _initialHitNormal = hitNormal;
            _holdScreenPos = screenPos;
            _holdSettings = settings;
            _holdLibrary = library;
            _holdTargetObj = targetObj;
            _holdTargetMesh = targetMesh;
            _isHoldSmooth = isSmooth;
            _isHoldSculpt = isSculpt;
            _isHoldCave = settings.isCaveMode;
            _holdSculptAction = sculptAction;
            _isHoldBiomeBlend = isBiomeBlend;
            _isHoldPaint = isPaint;
            _isHoldGradient = isGradient;
            _holdOnMeshModified = onMeshModified;
            _lastHoldStrokeTime = EditorApplication.timeSinceStartup;
        }

        private static void UpdateMouseHoldPosition(Vector3 hitPoint, Vector3 hitNormal, Vector2 screenPos)
        {
            _holdScreenPos = screenPos;
            _initialHitPoint = hitPoint;
            _lockedPlanarCenter = hitPoint;
            _currentHoldWorldPos = hitPoint;
            _currentHoldWorldNormal = hitNormal;
            _initialHitNormal = hitNormal;
        }

        public static void EndMouseHoldStroke()
        {
            if (!_isMouseHolding)
            {
                return;
            }

            GroundBrushSettings settings = _holdSettings;
            Vector3 finalPt = (settings != null && settings.isCaveMode && _lastCaveWorldPos.HasValue) ? _lastCaveWorldPos.Value : _currentHoldWorldPos;
            Vector3 finalNorm = (settings != null && settings.isCaveMode && _lockedCaveNormal.HasValue) ? _lockedCaveNormal.Value : _currentHoldWorldNormal;
            DPT_BiomeLibrary library = _holdLibrary;
            GameObject targetObj = _holdTargetObj;
            Mesh targetMesh = _holdTargetMesh;
            Action onMeshModified = _holdOnMeshModified;

            _isMouseHolding = false;
            _isStationaryHoldActive = false;
            _isHoldSmooth = false;
            _isHoldSculpt = false;
            _isHoldBiomeBlend = false;
            _isHoldPaint = false;
            _isHoldGradient = false;
            GUIUtility.hotControl = 0;
            _holdSettings = null;
            _holdLibrary = null;
            _holdTargetObj = null;
            _holdTargetMesh = null;
            _holdOnMeshModified = null;

            FinalizeStroke(finalPt, settings, targetObj, targetMesh, onMeshModified);
            SceneView.RepaintAll();
        }

        public static void FinalizeStroke(
                 Vector3 finalHitPoint,
                 GroundBrushSettings settings,
                 GameObject targetObj,
                 Mesh targetMesh,
                 Action onMeshModified)
        {
            using DPT_EditingMaskUtility.PaintProtection editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            _lockedCaveTargetObj = null;
            _lockedCaveNormal = null;
            _lastCaveWorldPos = null;
            _caveMouthWorldPos = null;
            _lockedCaveIsStraight = false;
            DPT_SurfaceSculptUtility.ResetCarveCooldowns();
            DPT_UndoUtility.ClearStrokeTracking();
            _isSmearActive = false;
            _smearBiomeBuffer = null;

            if (_hasGeometryModified || _hasAnyBrushModified)
            {
                float rad = settings != null ? (_hasGeometryModified ? settings.GetGeometryRadius() : settings.GetSurfaceRadius()) : 2f;
                bool isSmooth = settings != null && settings.isSmoothShaded;
                List<TerrainTileContext> allTiles = GetIntersectingTerrainTiles(finalHitPoint, rad * 1.5f);

                for (int s = 0; s < _strokeTiles.Count; s++)
                {
                    TerrainTileContext st = _strokeTiles[s];
                    bool exists = false;
                    for (int a = 0; a < allTiles.Count; a++)
                    {
                        if (allTiles[a].gameObject == st.gameObject) { exists = true; break; }
                    }
                    if (!exists)
                    {
                        allTiles.Add(st);
                    }
                }

                if (targetObj != null && targetMesh != null && IsTerrainTile(targetObj))
                {
                    bool containsTarget = false;
                    for (int i = 0; i < allTiles.Count; i++)
                    {
                        if (allTiles[i].gameObject == targetObj)
                        {
                            containsTarget = true;
                            break;
                        }
                    }

                    if (!containsTarget)
                    {
                        allTiles.Add(new TerrainTileContext
                        {
                            gameObject = targetObj,
                            transform = targetObj.transform,
                            meshFilter = targetObj.GetComponent<MeshFilter>(),
                            mesh = targetMesh,
                            collider = targetObj.GetComponent<MeshCollider>()
                        });
                    }
                }
                if (settings != null && settings.enableDynamicTopology && !settings.isCaveMode && (settings.isSculptMode || IsInflateToolActive() || settings.isSmoothMode))
                {
                    if (rad > 0.05f && settings.maxEdgeLength > 0.05f)
                    {
                        _ = DPT_SurfaceMathUtility.SubdivideMultiTileStretchedEdgesUnthrottled(allTiles, finalHitPoint, rad * 1.05f, settings.maxEdgeLength, isSmooth);
                    }
                }

                if (_hasGeometryModified)
                {
                    float localRadSqr = rad * 1.25f * (rad * 1.25f);
                    if (allTiles.Count == 0 && targetObj != null)
                    {
                        if (targetObj.TryGetComponent(out MeshCollider mc) && targetMesh != null)
                        {
                            mc.sharedMesh = null;
                            mc.sharedMesh = targetMesh;
                        }
                    }
                    else
                    {
                        for (int i = 0; i < allTiles.Count; i++)
                        {
                            TerrainTileContext t = allTiles[i];
                            if (t.gameObject != null && t.collider != null && t.mesh != null)
                            {
                                Vector3 localCenter = t.transform != null ? t.transform.InverseTransformPoint(finalHitPoint) : finalHitPoint;
                                if (t.mesh.bounds.SqrDistance(localCenter) <= localRadSqr)
                                {
                                    t.collider.sharedMesh = null;
                                    t.collider.sharedMesh = t.mesh;
                                }
                            }
                        }
                    }
                    if (!DPT_SurfaceMeshProcessor.TryFinalizeLocalGeometryStroke(allTiles, isSmooth))
                    {
                        DPT_SurfaceMeshProcessor.RebakeWorldUVs(
                            allTiles, targetObj, isSmooth, recordUndo: false,
                            recalculateNormals: _hasGeometryModified);
                    }
                }
                else
                {
                    DPT_SurfaceMeshProcessor.FinalizePaintedTiles(allTiles, targetObj, isSmooth);
                }

                string folder = targetObj != null
                    ? DPT_TileSeamLedger.GetTerrainFolderForTile(targetObj)
                    : (allTiles.Count > 0 && allTiles[0].gameObject != null ? DPT_TileSeamLedger.GetTerrainFolderForTile(allTiles[0].gameObject) : null);
                if (!string.IsNullOrEmpty(folder))
                {
                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                }
            }

            if (_hasGeometryModified || _hasAnyBrushModified)
            {
                _hasGeometryModified = false;
                _hasAnyBrushModified = false;
                onMeshModified?.Invoke();
            }

            DPT_BrushMeshCache.EndStroke();
            _finishActiveInteraction = null;
            _strokeTiles.Clear();

            _lastStrokeWorldPos = null;
            _lastSmoothStrokeTime = 0;
            _lastSculptStrokeTime = 0;
            _lastDynTopoPaintPos = null;
            _lastCleanupWorldPos = null;
            DPT_SurfaceMathUtility.ResetSubdivideThrottle();
        }

        private static void PerformHoldStrokeStep()
        {
            if (!_isMouseHolding || _holdSettings == null)
            {
                return;
            }

            using DPT_TileSeamLedger.SeamQueryScope seamQuery = DPT_TileSeamLedger.BeginSeamQuery();
            using DPT_Vertex3DTerrainUI.TileStatusQueryScope tileStatusQuery = DPT_Vertex3DTerrainUI.BeginTileStatusQuery();

            bool didHold = false;
            List<TerrainTileContext> sculptTiles = null;

            if (_isHoldSmooth)
            {
                _hasGeometryModified = true;
                sculptTiles = ExecuteMultiTileSculptStatic(_currentHoldWorldPos, _currentHoldWorldNormal, SculptAction.Smooth, _holdSettings, _holdTargetObj, _holdTargetMesh);
                RegisterStrokeTiles(sculptTiles);
                didHold = true;
            }
            else if (_isHoldSculpt || _holdSettings.isSculptMode)
            {
                _hasGeometryModified = true;
                Vector3 strokeCenter = _initialHitPoint;
                _currentHoldWorldPos = strokeCenter;
                sculptTiles = ExecuteMultiTileSculptStatic(strokeCenter, _initialHitNormal, _holdSculptAction, _holdSettings, _holdTargetObj, _holdTargetMesh);
                RegisterStrokeTiles(sculptTiles);
                didHold = true;
            }

            if (_isHoldGradient)
            {
                _hasAnyBrushModified = true;
                float gradSharpness = DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.gradientSharpness : 1.0f;
                int secID = DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.gradientSecondaryGroundID : 1;
                float slopeAngle = DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.slopeAngleThreshold : 35f;
                List<TerrainTileContext> tiles = sculptTiles ?? GetIntersectingTerrainTiles(_currentHoldWorldPos, _holdSettings.GetSurfaceRadius());
                DPT_SurfaceGradientUtility.ApplySlopeGradientLocalMultiTile(
                    _currentHoldWorldPos,
                    _holdSettings.GetSurfaceRadius(),
                    tiles,
                    _holdSettings.activeGroundID,
                    secID,
                    slopeAngle,
                    gradSharpness,
                    _holdSettings.paintOpacity);
                didHold = true;
            }
            else if (_isHoldBiomeBlend)
            {
                _hasAnyBrushModified = true;
                ExecuteMultiTilePaintStatic(_currentHoldWorldPos, _currentHoldWorldNormal, true, _holdSettings, _holdLibrary, _holdTargetObj, _holdTargetMesh, overrideBlend: true, prequeriedTiles: sculptTiles);
                didHold = true;
            }
            else if (_isHoldPaint)
            {
                _hasAnyBrushModified = true;
                ExecuteMultiTilePaintStatic(_currentHoldWorldPos, _currentHoldWorldNormal, true, _holdSettings, _holdLibrary, _holdTargetObj, _holdTargetMesh, overrideBlend: false, prequeriedTiles: sculptTiles);
                didHold = true;
            }

            if (didHold)
            {
                _holdOnMeshModified?.Invoke();
                SceneView.RepaintAll();
            }
        }


        private static void AssignBiomesToVertex(
            Dictionary<int, float> vertBiomes,
            ref int id0,
            ref int id1,
            ref int id2,
            ref float w0,
            ref float w1,
            ref float w2,
            float sharpness,
            DPT_BiomeLibrary library,
            out Color32 outColor,
            out Vector4 outUV2)
        {
            using DPT_BiomeLibrary.BiomeQueryScope biomeQuery = library != null ? library.BeginBiomeQuery() : null;
            id0 = id1 = id2 = 0;
            w0 = w1 = w2 = 0f;
            int count = 0;
            foreach (KeyValuePair<int, float> biome in vertBiomes)
            {
                if (count == 0 || Comparer<float>.Default.Compare(biome.Value, w0) > 0)
                {
                    id2 = id1; w2 = w1; id1 = id0; w1 = w0; id0 = biome.Key; w0 = biome.Value;
                }
                else if (count == 1 || Comparer<float>.Default.Compare(biome.Value, w1) > 0)
                {
                    id2 = id1; w2 = w1; id1 = biome.Key; w1 = biome.Value;
                }
                else if (count == 2 || Comparer<float>.Default.Compare(biome.Value, w2) > 0)
                {
                    id2 = biome.Key; w2 = biome.Value;
                }
                count++;
            }
            if (count == 0) w0 = 1f;

            float sum = w0 + w1 + w2;
            if (sum > 0.0001f)
            {
                w0 /= sum;
                w1 /= sum;
                w2 /= sum;
            }
            else
            {
                w0 = 1f; w1 = 0f; w2 = 0f;
            }

            CompactZeroWeightSlots(ref id0, ref id1, ref id2, ref w0, ref w1, ref w2);

            BiomePreset gp0 = library != null ? library.GetBiomeByID(id0) : null;
            BiomePreset gp1 = library != null ? library.GetBiomeByID(id1) : null;
            BiomePreset gp2 = library != null ? library.GetBiomeByID(id2) : null;
            float em0 = gp0 != null ? gp0.emissiveIntensity : 0f;
            float em1 = gp1 != null ? gp1.emissiveIntensity : 0f;
            float em2 = gp2 != null ? gp2.emissiveIntensity : 0f;
            float totalEm = (em0 * w0) + (em1 * w1) + (em2 * w2);
            byte alpha = DPT_SurfaceMeshProcessor.GetPackedVertexAlpha(true, totalEm, 1);

            outColor = new Color32((byte)id0, (byte)id1, (byte)id2, alpha);
            outUV2 = new Vector4(w0, -99.0f, sharpness, w1);
        }
        private sealed class FillAdjacency
        {
            private readonly int[] first, second;
            private readonly List<int>[] overflow;
            internal FillAdjacency(int count)
            {
                first = new int[count]; second = new int[count]; overflow = new List<int>[count];
                Array.Fill(first, -1); Array.Fill(second, -1);
            }
            internal readonly struct Neighbours
            {
                private readonly FillAdjacency owner; private readonly int vertex;
                internal Neighbours(FillAdjacency owner, int vertex) { this.owner = owner; this.vertex = vertex; }
                internal int Count => owner.first[vertex] < 0 ? 0 : owner.second[vertex] < 0 ? 1 : 2 + (owner.overflow[vertex]?.Count ?? 0);
                internal int this[int index] => index == 0 ? owner.first[vertex] : index == 1 ? owner.second[vertex] : owner.overflow[vertex][index - 2];
                internal bool Contains(int neighbour) => owner.first[vertex] == neighbour || owner.second[vertex] == neighbour || (owner.overflow[vertex]?.Contains(neighbour) ?? false);
                internal void Add(int neighbour)
                {
                    if (owner.first[vertex] < 0) owner.first[vertex] = neighbour;
                    else if (owner.second[vertex] < 0) owner.second[vertex] = neighbour;
                    else (owner.overflow[vertex] ??= new List<int>()).Add(neighbour);
                }
            }
            internal Neighbours this[int vertex] => new(this, vertex);
        }

        public static void ExecuteMultiTileFillStatic(
            Vector3 hitPt,
            GroundBrushSettings settings,
            DPT_BiomeLibrary library,
            GameObject targetObj,
            Mesh targetMesh)
        {
            using DPT_EditingMaskUtility.PaintProtection editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            using DPT_BiomeLibrary.BiomeQueryScope biomeQuery = library != null ? library.BeginBiomeQuery() : null;
            if (settings == null)
            {
                return;
            }

            using SurfaceBrushScope scope = new(settings);

            List<TerrainTileContext> allTiles = GetAllActiveTerrainTiles();
            _ = allTiles.RemoveAll(t => t.gameObject == null || !DPT_Vertex3DTerrainUI.IsTilePaintable(t.gameObject));
            if (allTiles == null || allTiles.Count == 0)
            {
                if (targetObj != null && targetMesh != null && DPT_Vertex3DTerrainUI.IsTilePaintable(targetObj))
                {
                    allTiles = new List<TerrainTileContext>
                    {
                        new() {
                            gameObject = targetObj,
                            transform = targetObj.transform,
                            meshFilter = targetObj.GetComponent<MeshFilter>(),
                            mesh = targetMesh,
                            collider = targetObj.GetComponent<MeshCollider>()
                        }
                    };
                }
                else
                {
                    return;
                }
            }

            int startTileIdx = -1;
            int startVertIdx = -1;
            float bestStartDist = float.MaxValue;

            for (int ti = 0; ti < allTiles.Count; ti++)
            {
                TerrainTileContext t = allTiles[ti];
                if (t.mesh == null || t.gameObject == null)
                {
                    continue;
                }

                if (targetObj != null && t.gameObject == targetObj)
                {
                    startTileIdx = ti;
                    break;
                }
            }
            if (startTileIdx < 0 && allTiles.Count > 0)
            {
                startTileIdx = 0;
            }

            TerrainTileContext startTile = allTiles[startTileIdx];
            List<Vector3> startVerts = new();
            startTile.mesh.GetVertices(startVerts);
            Matrix4x4 startL2W = startTile.transform.localToWorldMatrix;
            for (int vi = 0; vi < startVerts.Count; vi++)
            {
                Vector3 wp = startL2W.MultiplyPoint3x4(startVerts[vi]);
                float d = (wp - hitPt).sqrMagnitude;
                if (d < bestStartDist)
                {
                    bestStartDist = d;
                    startVertIdx = vi;
                }
            }

            if (startVertIdx < 0)
            {
                return;
            }

            List<Color32> startColors = new();
            startTile.mesh.GetColors(startColors);
            List<Vector4> startUV2 = new();
            startTile.mesh.GetUVs(2, startUV2);

            Color32 sc = (startColors != null && startColors.Count > startVertIdx) ? startColors[startVertIdx] : new Color32(0, 0, 0, 255);
            Vector4 su = (startUV2 != null && startUV2.Count > startVertIdx) ? startUV2[startVertIdx] : new Vector4(1f, 0f, 0f, 0f);
            float sw0 = Mathf.Clamp01(su.x);
            float sw1 = Mathf.Clamp01(su.w);
            float sw2 = Mathf.Clamp01(1f - sw0 - sw1);

            int targetBiomeID = sc.r;
            float maxW = sw0;
            if (sw1 > maxW) { targetBiomeID = sc.g; maxW = sw1; }
            if (sw2 > maxW) { targetBiomeID = sc.b; maxW = sw2; }

            bool isMultiBiome = settings.enableMultiBiomeBrush && settings.multiBiomeSelection != null && settings.multiBiomeSelection.Count >= 2;

            if (!isMultiBiome && targetBiomeID == settings.activeGroundID)
            {
                int altID = -1;
                float altMaxW = 0.05f;

                if (sc.r != settings.activeGroundID && sw0 > altMaxW) { altID = sc.r; altMaxW = sw0; }
                if (sc.g != settings.activeGroundID && sw1 > altMaxW) { altID = sc.g; altMaxW = sw1; }
                if (sc.b != settings.activeGroundID && sw2 > altMaxW) { altID = sc.b; altMaxW = sw2; }

                if (altID != -1)
                {
                    targetBiomeID = altID;
                }
                else
                {
                    return;
                }
            }
            _hasAnyBrushModified = true;
            foreach (TerrainTileContext tile in allTiles)
            {
                if (tile.mesh == null) continue;
                RecordTileUndo(tile.mesh, "Fill Biome Patch", tile.gameObject);
                _ = DPT_SurfaceVertexSharing.PrepareFaces(tile.mesh, tile.transform);
            }
            const float gridTol = 0.005f;
            const float invGrid = 1f / gridTol;
            static Vector3Int PosKey(Vector3 p)
            {
                return new(
                Mathf.RoundToInt(p.x * invGrid),
                Mathf.RoundToInt(p.y * invGrid),
                Mathf.RoundToInt(p.z * invGrid));
            }

            int tileCount = allTiles.Count;
            List<Vector3>[] tileVerts = new List<Vector3>[tileCount];
            Matrix4x4[] tileL2W = new Matrix4x4[tileCount];
            List<Color32>[] tileColors = new List<Color32>[tileCount];
            List<Vector4>[] tileUV2 = new List<Vector4>[tileCount];
            int[][] tileTris = new int[tileCount][];
            FillAdjacency[] vertAdjacency = new FillAdjacency[tileCount];

            Dictionary<Vector3Int, List<(int tileIdx, int vertIdx)>> spatialVerts = new();

            for (int ti = 0; ti < tileCount; ti++)
            {
                TerrainTileContext t = allTiles[ti];
                if (t.mesh == null)
                {
                    continue;
                }

                List<Vector3> verts = new();
                t.mesh.GetVertices(verts);
                tileVerts[ti] = verts;

                tileL2W[ti] = t.transform.localToWorldMatrix;
                tileTris[ti] = t.mesh.triangles;

                int vCount = verts.Count;

                List<Color32> cols = new();
                t.mesh.GetColors(cols);

                if (cols.Count != vCount)
                {
                    cols.Clear();

                    for (int i = 0; i < vCount; i++)
                    {
                        cols.Add(new Color32(0, 0, 0, 255));
                    }
                }

                tileColors[ti] = cols;

                List<Vector4> u2 = new();
                t.mesh.GetUVs(2, u2);

                if (u2.Count != vCount)
                {
                    u2.Clear();

                    for (int i = 0; i < vCount; i++)
                    {
                        u2.Add(new Vector4(1f, -99f, 0f, 0f));
                    }
                }

                tileUV2[ti] = u2;

                vertAdjacency[ti] = new FillAdjacency(vCount);

                int[] tris = tileTris[ti];
                if (tris != null)
                {
                    for (int tri = 0; tri < tris.Length; tri += 3)
                    {
                        int a = tris[tri], b = tris[tri + 1], c = tris[tri + 2];
                        if (!vertAdjacency[ti][a].Contains(b))
                        {
                            vertAdjacency[ti][a].Add(b);
                        }

                        if (!vertAdjacency[ti][a].Contains(c))
                        {
                            vertAdjacency[ti][a].Add(c);
                        }

                        if (!vertAdjacency[ti][b].Contains(a))
                        {
                            vertAdjacency[ti][b].Add(a);
                        }

                        if (!vertAdjacency[ti][b].Contains(c))
                        {
                            vertAdjacency[ti][b].Add(c);
                        }

                        if (!vertAdjacency[ti][c].Contains(a))
                        {
                            vertAdjacency[ti][c].Add(a);
                        }

                        if (!vertAdjacency[ti][c].Contains(b))
                        {
                            vertAdjacency[ti][c].Add(b);
                        }
                    }
                }

                for (int vi = 0; vi < vCount; vi++)
                {
                    Vector3 wp = tileL2W[ti].MultiplyPoint3x4(tileVerts[ti][vi]);
                    Vector3Int key = PosKey(wp);
                    if (!spatialVerts.TryGetValue(key, out List<(int tileIdx, int vertIdx)> list))
                    {
                        list = new List<(int, int)>(2);
                        spatialVerts[key] = list;
                    }
                    list.Add((ti, vi));
                }
            }

            float GetTargetWeight(int ti, int vi)
            {
                Color32 c = tileColors[ti][vi];
                Vector4 u = tileUV2[ti][vi];
                float w0 = Mathf.Clamp01(u.x);
                float w1 = Mathf.Clamp01(u.w);
                float w2 = Mathf.Clamp01(1f - w0 - w1);
                float tw = 0f;
                if (c.r == targetBiomeID)
                {
                    tw += w0;
                }

                if (c.g == targetBiomeID)
                {
                    tw += w1;
                }

                if (c.b == targetBiomeID)
                {
                    tw += w2;
                }

                return tw;
            }

            List<(int tileIdx, int vertIdx)> visited = new();
            bool[][] visitedFlags = new bool[tileCount][];
            for (int ti = 0; ti < tileCount; ti++) visitedFlags[ti] = new bool[tileVerts[ti]?.Count ?? 0];
            Queue<(int tileIdx, int vertIdx)> queue = new();
            HashSet<Vector3Int> expandedPositions = new();

            (int, int) seed = (startTileIdx, startVertIdx);
            visited.Add(seed);
            visitedFlags[startTileIdx][startVertIdx] = true;
            queue.Enqueue(seed);

            while (queue.Count > 0)
            {
                (int curTile, int curVert) = queue.Dequeue();

                void ConsiderNeighbor(int nTile, int nVert)
                {
                    if (visitedFlags[nTile][nVert])
                    {
                        return;
                    }

                    float nWeight = GetTargetWeight(nTile, nVert);
                    if (nWeight >= 0.05f)
                    {
                        visitedFlags[nTile][nVert] = true;
                        visited.Add((nTile, nVert));
                        queue.Enqueue((nTile, nVert));
                    }
                }

                var adj = vertAdjacency[curTile][curVert];
                for (int a = 0; a < adj.Count; a++)
                {
                    ConsiderNeighbor(curTile, adj[a]);
                }

                Vector3 wp = tileL2W[curTile].MultiplyPoint3x4(tileVerts[curTile][curVert]);
                Vector3Int key = PosKey(wp);
                if (expandedPositions.Add(key) && spatialVerts.TryGetValue(key, out List<(int tileIdx, int vertIdx)> coincident))
                {
                    for (int c = 0; c < coincident.Count; c++)
                    {
                        ConsiderNeighbor(coincident[c].tileIdx, coincident[c].vertIdx);
                    }
                }
            }

            if (visited.Count == 0)
            {
                return;
            }
            float edgeBlend = Mathf.Clamp01(settings.boundaryBlendWidth > 0f ? settings.boundaryBlendWidth : (1f - settings.blendSharpness));
            float fillOpacity = Mathf.Clamp01(settings.paintOpacity > 0f ? settings.paintOpacity : settings.strength);
            Dictionary<(int tileIdx, int vertIdx), Dictionary<int, float>> boundaryOutsideBiomes = new();
            Dictionary<Vector3Int, bool> positionHasOutside = new();

            if (edgeBlend > 0.001f)
            {
                foreach ((int tIdx, int vIdx) in visited)
                {
                    Vector3 wp = tileL2W[tIdx].MultiplyPoint3x4(tileVerts[tIdx][vIdx]);
                    Vector3Int key = PosKey(wp);
                    spatialVerts.TryGetValue(key, out List<(int tileIdx, int vertIdx)> coincident);
                    if (!positionHasOutside.TryGetValue(key, out bool hasOutside))
                    {
                        if (coincident != null)
                            foreach ((int cTile, int cVert) in coincident)
                            {
                                var neighbours = vertAdjacency[cTile][cVert];
                                for (int a = 0; a < neighbours.Count; a++)
                                    if (!visitedFlags[cTile][neighbours[a]]) { hasOutside = true; break; }
                                if (hasOutside) break;
                            }
                        positionHasOutside[key] = hasOutside;
                    }
                    if (!hasOutside) continue;
                    Dictionary<int, float> outBiomes = null;

                    void CheckNeighbor(int nTile, int nVert)
                    {
                        if (!visitedFlags[nTile][nVert])
                        {
                            outBiomes ??= new Dictionary<int, float>();
                            Color32 nc = tileColors[nTile][nVert];
                            Vector4 nu = tileUV2[nTile][nVert];
                            float nw0 = Mathf.Clamp01(nu.x);
                            float nw1 = Mathf.Clamp01(nu.w);
                            float nw2 = Mathf.Clamp01(1f - nw0 - nw1);
                            if (nw0 > 0.001f)
                            {
                                outBiomes[nc.r] = outBiomes.GetValueOrDefault(nc.r, 0f) + nw0;
                            }

                            if (nw1 > 0.001f)
                            {
                                outBiomes[nc.g] = outBiomes.GetValueOrDefault(nc.g, 0f) + nw1;
                            }

                            if (nw2 > 0.001f)
                            {
                                outBiomes[nc.b] = outBiomes.GetValueOrDefault(nc.b, 0f) + nw2;
                            }
                        }
                    }

                    var adj = vertAdjacency[tIdx][vIdx];
                    for (int a = 0; a < adj.Count; a++)
                    {
                        CheckNeighbor(tIdx, adj[a]);
                    }
                    if (coincident != null)
                    {
                        for (int c = 0; c < coincident.Count; c++)
                        {
                            (int cTile, int cVert) = coincident[c];
                            var cAdj = vertAdjacency[cTile][cVert];
                            for (int a = 0; a < cAdj.Count; a++)
                            {
                                CheckNeighbor(cTile, cAdj[a]);
                            }
                        }
                    }

                    if (outBiomes != null && outBiomes.Count > 0)
                    {
                        float totalOutW = 0f;
                        foreach (float w in outBiomes.Values)
                        {
                            totalOutW += w;
                        }

                        if (totalOutW > 0.0001f)
                        {
                            List<int> bKeys = new(outBiomes.Keys);
                            foreach (int bk in bKeys)
                            {
                                outBiomes[bk] /= totalOutW;
                            }
                        }
                        boundaryOutsideBiomes[(tIdx, vIdx)] = outBiomes;
                    }
                }
            }

            HashSet<int> modifiedTiles = new();
            Dictionary<int, float> vertBiomes = new();
            foreach ((int tIdx, int vIdx) in visited)
            {
                _ = modifiedTiles.Add(tIdx);
                Vector3 vWorldPos = tileL2W[tIdx].MultiplyPoint3x4(tileVerts[tIdx][vIdx]);

                Color32 c = tileColors[tIdx][vIdx];
                Vector4 u = tileUV2[tIdx][vIdx];
                int id0 = c.r;
                int id1 = c.g;
                int id2 = c.b;
                float w0 = Mathf.Clamp01(u.x);
                float w1 = Mathf.Clamp01(u.w);
                float w2 = Mathf.Clamp01(1f - w0 - w1);

                float targetW = 0f;
                if (id0 == targetBiomeID) { targetW += w0; w0 = 0f; }
                if (id1 == targetBiomeID) { targetW += w1; w1 = 0f; }
                if (id2 == targetBiomeID) { targetW += w2; w2 = 0f; }

                if (targetW <= 0.0001f)
                {
                    continue;
                }

                bool isBorder = boundaryOutsideBiomes.TryGetValue((tIdx, vIdx), out Dictionary<int, float> outBiomes);
                float edgeFactor = isBorder ? (edgeBlend * 0.5f) : 0f;

                float transferW = targetW * fillOpacity * (1f - edgeFactor);
                float blendToOutsideW = targetW * fillOpacity * edgeFactor;
                float retainW = targetW - transferW - blendToOutsideW;

                vertBiomes.Clear();
                if (w0 > 0.001f)
                {
                    vertBiomes[id0] = vertBiomes.GetValueOrDefault(id0, 0f) + w0;
                }

                if (w1 > 0.001f)
                {
                    vertBiomes[id1] = vertBiomes.GetValueOrDefault(id1, 0f) + w1;
                }

                if (w2 > 0.001f)
                {
                    vertBiomes[id2] = vertBiomes.GetValueOrDefault(id2, 0f) + w2;
                }
                if (retainW > 0.001f)
                {
                    vertBiomes[targetBiomeID] = vertBiomes.GetValueOrDefault(targetBiomeID, 0f) + retainW;
                }
                if (blendToOutsideW > 0.001f && outBiomes != null)
                {
                    foreach (KeyValuePair<int, float> kvp in outBiomes)
                    {
                        vertBiomes[kvp.Key] = vertBiomes.GetValueOrDefault(kvp.Key, 0f) + (blendToOutsideW * kvp.Value);
                    }
                }
                if (isMultiBiome)
                {
                    settings.PickBiomeBlendAtWorldPos(vWorldPos, out int bA, out int bB, out float tw);
                    vertBiomes[bA] = vertBiomes.GetValueOrDefault(bA, 0f) + (transferW * (1f - tw));
                    vertBiomes[bB] = vertBiomes.GetValueOrDefault(bB, 0f) + (transferW * tw);
                }
                else
                {
                    int activeID = settings.activeGroundID;
                    vertBiomes[activeID] = vertBiomes.GetValueOrDefault(activeID, 0f) + transferW;
                }
                float vSharpness = isBorder ? Mathf.Lerp(settings.blendSharpness, 0.05f, edgeBlend) : settings.blendSharpness;

                AssignBiomesToVertex(vertBiomes, ref id0, ref id1, ref id2, ref w0, ref w1, ref w2, vSharpness, library, out Color32 newC, out Vector4 newU);
                tileColors[tIdx][vIdx] = newC;
                tileUV2[tIdx][vIdx] = newU;
            }

            List<TerrainTileContext> affectedTilesList = new();
            string undoLabel = "Fill Biome Patch";

            foreach (int tIdx in modifiedTiles)
            {
                TerrainTileContext t = allTiles[tIdx];
                affectedTilesList.Add(t);
                RecordTileUndo(t.mesh, undoLabel, t.gameObject);

                List<Color32> cols = tileColors[tIdx];
                List<Vector4> u2 = tileUV2[tIdx];
                int[] tris = tileTris[tIdx];

                if (tris != null)
                {
                    List<int> harmonizeSeedVerts = new();
                    for (int vIdx = 0; vIdx < cols.Count; vIdx++)
                    {
                        if (visitedFlags[tIdx][vIdx])
                        {
                            harmonizeSeedVerts.Add(vIdx);
                        }
                    }
                    PropagateHarmonizeBoundary(tris, cols, u2, library, harmonizeSeedVerts);
                }

                t.mesh.SetColors(cols);
                t.mesh.SetUVs(2, u2);
                t.mesh.UploadMeshData(false);
                EditorUtility.SetDirty(t.mesh);
            }

            if (affectedTilesList.Count > 1)
            {
                SynchronizeTileBoundaries(affectedTilesList);
            }
        }

        public static void ExecuteMultiTileDustingFillStatic(
            Vector3 hitPt,
            GroundBrushSettings settings,
            GameObject targetObj,
            Mesh targetMesh)
        {
            using DPT_EditingMaskUtility.PaintProtection editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            if (settings == null)
            {
                return;
            }

            using SurfaceBrushScope scope = new(settings);
            _hasAnyBrushModified = true;

            List<TerrainTileContext> allTiles = GetAllActiveTerrainTiles();
            _ = allTiles.RemoveAll(t => t.gameObject == null || !DPT_Vertex3DTerrainUI.IsTilePaintable(t.gameObject));
            if (allTiles == null || allTiles.Count == 0)
            {
                if (targetObj != null && targetMesh != null && DPT_Vertex3DTerrainUI.IsTilePaintable(targetObj))
                {
                    allTiles = new List<TerrainTileContext>
                    {
                        new() {
                            gameObject = targetObj,
                            transform = targetObj.transform,
                            meshFilter = targetObj.GetComponent<MeshFilter>(),
                            mesh = targetMesh,
                            collider = targetObj.GetComponent<MeshCollider>()
                        }
                    };
                }
                else
                {
                    return;
                }
            }

            int startTileIdx = -1;
            int startVertIdx = -1;
            float bestStartDist = float.MaxValue;

            for (int ti = 0; ti < allTiles.Count; ti++)
            {
                TerrainTileContext t = allTiles[ti];
                if (t.mesh == null || t.gameObject == null)
                {
                    continue;
                }

                if (targetObj != null && t.gameObject == targetObj)
                {
                    startTileIdx = ti;
                    break;
                }
            }
            if (startTileIdx < 0 && allTiles.Count > 0)
            {
                startTileIdx = 0;
            }

            TerrainTileContext startTile = allTiles[startTileIdx];
            List<Vector3> startVerts = new();
            startTile.mesh.GetVertices(startVerts);
            Matrix4x4 startL2W = startTile.transform.localToWorldMatrix;
            for (int vi = 0; vi < startVerts.Count; vi++)
            {
                Vector3 wp = startL2W.MultiplyPoint3x4(startVerts[vi]);
                float d = (wp - hitPt).sqrMagnitude;
                if (d < bestStartDist)
                {
                    bestStartDist = d;
                    startVertIdx = vi;
                }
            }

            if (startVertIdx < 0)
            {
                return;
            }

            List<Color32> startColors = new();
            startTile.mesh.GetColors(startColors);
            List<Vector4> startUV2 = new();
            startTile.mesh.GetUVs(2, startUV2);

            Color32 sc = (startColors != null && startColors.Count > startVertIdx) ? startColors[startVertIdx] : new Color32(0, 0, 0, 255);
            Vector4 su = (startUV2 != null && startUV2.Count > startVertIdx) ? startUV2[startVertIdx] : new Vector4(1f, 0f, 0f, 0f);
            float sw0 = Mathf.Clamp01(su.x);
            float sw1 = Mathf.Clamp01(su.w);
            float sw2 = Mathf.Clamp01(1f - sw0 - sw1);

            int targetBiomeID = sc.r;
            float maxW = sw0;
            if (sw1 > maxW) { targetBiomeID = sc.g; maxW = sw1; }
            if (sw2 > maxW) { targetBiomeID = sc.b; maxW = sw2; }

            const float gridTol = 0.005f;
            const float invGrid = 1f / gridTol;
            static Vector3Int PosKey(Vector3 p)
            {
                return new(
                    Mathf.RoundToInt(p.x * invGrid),
                    Mathf.RoundToInt(p.y * invGrid),
                    Mathf.RoundToInt(p.z * invGrid));
            }

            int tileCount = allTiles.Count;
            List<Vector3>[] tileVerts = new List<Vector3>[tileCount];
            Matrix4x4[] tileL2W = new Matrix4x4[tileCount];
            List<Color32>[] tileColors = new List<Color32>[tileCount];
            List<Vector4>[] tileUV2 = new List<Vector4>[tileCount];
            int[][] tileTris = new int[tileCount][];
            List<int>[][] vertAdjacency = new List<int>[tileCount][];

            Dictionary<Vector3Int, List<(int tileIdx, int vertIdx)>> spatialVerts = new();

            for (int ti = 0; ti < tileCount; ti++)
            {
                TerrainTileContext t = allTiles[ti];
                if (t.mesh == null)
                {
                    continue;
                }

                List<Vector3> verts = new();
                t.mesh.GetVertices(verts);
                tileVerts[ti] = verts;

                tileL2W[ti] = t.transform.localToWorldMatrix;
                tileTris[ti] = t.mesh.triangles;

                int vCount = verts.Count;

                List<Color32> cols = new();
                t.mesh.GetColors(cols);
                if (cols.Count != vCount)
                {
                    cols.Clear();
                    for (int i = 0; i < vCount; i++)
                    {
                        cols.Add(new Color32(0, 0, 0, 255));
                    }
                }
                tileColors[ti] = cols;

                List<Vector4> u2 = new();
                t.mesh.GetUVs(2, u2);
                if (u2.Count != vCount)
                {
                    u2.Clear();
                    for (int i = 0; i < vCount; i++)
                    {
                        u2.Add(new Vector4(1f, -99f, 0f, 0f));
                    }
                }
                tileUV2[ti] = u2;

                vertAdjacency[ti] = new List<int>[vCount];
                for (int i = 0; i < vCount; i++)
                {
                    vertAdjacency[ti][i] = new List<int>(6);
                }

                int[] tris = tileTris[ti];
                if (tris != null)
                {
                    for (int tri = 0; tri < tris.Length; tri += 3)
                    {
                        int a = tris[tri], b = tris[tri + 1], c = tris[tri + 2];
                        if (!vertAdjacency[ti][a].Contains(b))
                        {
                            vertAdjacency[ti][a].Add(b);
                        }

                        if (!vertAdjacency[ti][a].Contains(c))
                        {
                            vertAdjacency[ti][a].Add(c);
                        }

                        if (!vertAdjacency[ti][b].Contains(a))
                        {
                            vertAdjacency[ti][b].Add(a);
                        }

                        if (!vertAdjacency[ti][b].Contains(c))
                        {
                            vertAdjacency[ti][b].Add(c);
                        }

                        if (!vertAdjacency[ti][c].Contains(a))
                        {
                            vertAdjacency[ti][c].Add(a);
                        }

                        if (!vertAdjacency[ti][c].Contains(b))
                        {
                            vertAdjacency[ti][c].Add(b);
                        }
                    }
                }

                for (int vi = 0; vi < vCount; vi++)
                {
                    Vector3 wp = tileL2W[ti].MultiplyPoint3x4(tileVerts[ti][vi]);
                    Vector3Int key = PosKey(wp);
                    if (!spatialVerts.TryGetValue(key, out List<(int tileIdx, int vertIdx)> list))
                    {
                        list = new List<(int, int)>(2);
                        spatialVerts[key] = list;
                    }
                    list.Add((ti, vi));
                }
            }

            bool IsSamePatch(int ti, int vi)
            {
                if (settings.pipelineMode == SurfacePipelineMode.DirectVertexColor)
                {
                    Color32 c = tileColors[ti][vi];
                    return Mathf.Abs(c.r - sc.r) <= 12 && Mathf.Abs(c.g - sc.g) <= 12 && Mathf.Abs(c.b - sc.b) <= 12;
                }
                else
                {
                    Color32 c = tileColors[ti][vi];
                    Vector4 u = tileUV2[ti][vi];
                    float w0 = Mathf.Clamp01(u.x);
                    float w1 = Mathf.Clamp01(u.w);
                    float w2 = Mathf.Clamp01(1f - w0 - w1);
                    float tw = 0f;
                    if (c.r == targetBiomeID)
                    {
                        tw += w0;
                    }

                    if (c.g == targetBiomeID)
                    {
                        tw += w1;
                    }

                    if (c.b == targetBiomeID)
                    {
                        tw += w2;
                    }

                    return tw >= 0.05f;
                }
            }

            HashSet<(int tileIdx, int vertIdx)> visited = new();
            Queue<(int tileIdx, int vertIdx)> queue = new();

            (int, int) seed = (startTileIdx, startVertIdx);
            _ = visited.Add(seed);
            queue.Enqueue(seed);

            while (queue.Count > 0)
            {
                (int curTile, int curVert) = queue.Dequeue();

                void ConsiderNeighbor(int nTile, int nVert)
                {
                    if (visited.Contains((nTile, nVert)))
                    {
                        return;
                    }

                    if (IsSamePatch(nTile, nVert))
                    {
                        _ = visited.Add((nTile, nVert));
                        queue.Enqueue((nTile, nVert));
                    }
                }

                List<int> adj = vertAdjacency[curTile][curVert];
                for (int a = 0; a < adj.Count; a++)
                {
                    ConsiderNeighbor(curTile, adj[a]);
                }

                Vector3 wp = tileL2W[curTile].MultiplyPoint3x4(tileVerts[curTile][curVert]);
                Vector3Int key = PosKey(wp);
                if (spatialVerts.TryGetValue(key, out List<(int tileIdx, int vertIdx)> coincident))
                {
                    for (int c = 0; c < coincident.Count; c++)
                    {
                        ConsiderNeighbor(coincident[c].tileIdx, coincident[c].vertIdx);
                    }
                }
            }

            if (visited.Count == 0)
            {
                return;
            }

            bool isClearing = settings.activeEffectLayer == SurfaceEffectLayer.None;
            HashSet<int> modifiedTiles = new();

            foreach ((int tIdx, int vIdx) in visited)
            {
                _ = modifiedTiles.Add(tIdx);

                int assignedLevel;
                if (isClearing)
                {
                    assignedLevel = 1;
                }
                else
                {
                    bool isPerimeter = false;
                    List<int> adj = vertAdjacency[tIdx][vIdx];
                    for (int a = 0; a < adj.Count; a++)
                    {
                        if (!visited.Contains((tIdx, adj[a])))
                        {
                            isPerimeter = true;
                            break;
                        }
                    }
                    assignedLevel = isPerimeter ? 4 : 7;
                }

                Color32 c = tileColors[tIdx][vIdx];
                byte baseAlpha = (c.a & 1) != 0 ? c.a : (byte)0xFF;
                c.a = (byte)((baseAlpha & 0xF1) | ((assignedLevel & 7) << 1));
                tileColors[tIdx][vIdx] = c;
            }

            List<TerrainTileContext> affectedTilesList = new();
            foreach (int tIdx in modifiedTiles)
            {
                TerrainTileContext t = allTiles[tIdx];
                affectedTilesList.Add(t);
                RecordTileUndo(t.mesh, "Fill Biome Dusting", t.gameObject);

                t.mesh.SetColors(tileColors[tIdx]);
                t.mesh.UploadMeshData(false);
                EditorUtility.SetDirty(t.mesh);
                if (t.gameObject != null)
                {
                    _ = UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(t.gameObject.scene);
                }
            }

            if (affectedTilesList.Count > 1)
            {
                SynchronizeTileBoundaries(affectedTilesList);
            }
            if (affectedTilesList.Count > 0)
            {
                SceneView.RepaintAll();
            }
        }

        public static void ExecuteMultiTileSmearStatic(
          Vector3 hitPt,
          bool isMouseDown,
          GroundBrushSettings settings,
          DPT_BiomeLibrary library,
          GameObject targetObj,
          Mesh targetMesh)
        {
            using DPT_EditingMaskUtility.PaintProtection editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            if (settings == null)
            {
                return;
            }

            using SurfaceBrushScope scope = new(settings);
            _hasAnyBrushModified = true;

            float surfRad = settings.GetSurfaceRadius();
            List<TerrainTileContext> tiles = GetIntersectingTerrainTiles(hitPt, surfRad);
            _ = tiles.RemoveAll(t => t.gameObject == null || !DPT_Vertex3DTerrainUI.IsTilePaintable(t.gameObject));

            if (tiles == null || tiles.Count == 0)
            {
                if (targetObj != null && targetMesh != null && IsTerrainTile(targetObj) && DPT_Vertex3DTerrainUI.IsTilePaintable(targetObj))
                {
                    tiles = new List<TerrainTileContext>
                    {
                        new()
                        {
                            gameObject = targetObj,
                            transform = targetObj.transform,
                            meshFilter = targetObj.GetComponent<MeshFilter>(),
                            mesh = targetMesh,
                            collider = targetObj.GetComponent<MeshCollider>()
                        }
                    };
                }
                else
                {
                    return;
                }
            }
            foreach (TerrainTileContext tile in tiles)
            {
                if (tile.mesh == null)
                {
                    continue;
                }

                RecordTileUndo(tile.mesh, "Smear Biomes", tile.gameObject);
                if (settings.strength > 0f)
                {
                    _ = DPT_SurfaceVertexSharing.PrepareBrushFaces(tile.mesh, tile.transform, hitPt, surfRad);
                }
            }
            List<Vector3> verts = new();
            List<Color32> colors = new();

            if (isMouseDown || _smearBiomeBuffer == null || !_isSmearActive)
            {
                _smearBiomeBuffer = new Dictionary<int, float>();
                _isSmearActive = true;

                float totalSampleWeight = 0f;

                for (int ti = 0; ti < tiles.Count; ti++)
                {
                    TerrainTileContext t = tiles[ti];

                    if (t.mesh == null)
                    {
                        continue;
                    }

                    verts.Clear();
                    t.mesh.GetVertices(verts);

                    colors.Clear();
                    t.mesh.GetColors(colors);

                    List<Vector4> uv2 = new();
                    t.mesh.GetUVs(2, uv2);

                    Vector3 localCenter = t.transform.InverseTransformPoint(hitPt);
                    float scaleX = Mathf.Max(0.0001f, t.transform.lossyScale.x);
                    float localRad = surfRad / scaleX;
                    float sqrRad = localRad * localRad;

                    if (colors.Count != verts.Count || uv2.Count != verts.Count)
                    {
                        continue;
                    }

                    for (int vi = 0; vi < verts.Count; vi++)
                    {
                        float sqrD = (verts[vi] - localCenter).sqrMagnitude;
                        if (sqrD > sqrRad)
                        {
                            continue;
                        }

                        float falloff = 1f - (Mathf.Sqrt(sqrD) / localRad);
                        falloff *= falloff;

                        Color32 c = colors[vi];
                        Vector4 u = uv2[vi];

                        float w0 = Mathf.Clamp01(u.x);
                        float w1 = Mathf.Clamp01(u.w);
                        float w2 = Mathf.Clamp01(1f - w0 - w1);

                        if (w0 > 0.01f)
                        {
                            float amount = w0 * falloff;
                            _smearBiomeBuffer[c.r] =
                                _smearBiomeBuffer.GetValueOrDefault(c.r, 0f) + amount;
                            totalSampleWeight += amount;
                        }

                        if (w1 > 0.01f)
                        {
                            float amount = w1 * falloff;
                            _smearBiomeBuffer[c.g] =
                                _smearBiomeBuffer.GetValueOrDefault(c.g, 0f) + amount;
                            totalSampleWeight += amount;
                        }

                        if (w2 > 0.01f)
                        {
                            float amount = w2 * falloff;
                            _smearBiomeBuffer[c.b] =
                                _smearBiomeBuffer.GetValueOrDefault(c.b, 0f) + amount;
                            totalSampleWeight += amount;
                        }
                    }
                }

                if (totalSampleWeight > 0.0001f)
                {
                    List<int> keys = new(_smearBiomeBuffer.Keys);

                    foreach (int k in keys)
                    {
                        _smearBiomeBuffer[k] /= totalSampleWeight;
                    }
                }
                else
                {
                    _smearBiomeBuffer[settings.activeGroundID] = 1.0f;
                }
            }

            float depositRate = Mathf.Clamp01(settings.strength) * 0.45f;
            float pickupRate = 0.15f;

            Dictionary<int, float> newlyPickedBiomes = new();
            float newPickupTotal = 0f;

            for (int ti = 0; ti < tiles.Count; ti++)
            {
                TerrainTileContext t = tiles[ti];

                if (t.mesh == null)
                {
                    continue;
                }

                verts.Clear();
                t.mesh.GetVertices(verts);

                colors.Clear();
                t.mesh.GetColors(colors);

                List<Vector4> uv2 = new();
                t.mesh.GetUVs(2, uv2);

                int[] tris = t.mesh.triangles;
                int count = verts.Count;

                if (colors.Count != count || uv2.Count != count)
                {
                    continue;
                }

                Vector3 localCenter = t.transform.InverseTransformPoint(hitPt);
                float scaleX = Mathf.Max(0.0001f, t.transform.lossyScale.x);
                float localRad = surfRad / scaleX;
                float sqrRad = localRad * localRad;

                HashSet<int> modifiedVerts = new();

                RecordTileUndo(t.mesh, "Smear Biomes", t.gameObject);

                for (int vi = 0; vi < count; vi++)
                {
                    float sqrD = (verts[vi] - localCenter).sqrMagnitude;

                    if (sqrD > sqrRad)
                    {
                        continue;
                    }

                    float distNorm = Mathf.Sqrt(sqrD) / localRad;
                    float falloff = 1f - distNorm;
                    falloff = falloff * falloff * (3f - (2f * falloff));

                    float tTransfer = falloff * depositRate;

                    if (tTransfer <= 0.001f)
                    {
                        continue;
                    }

                    _ = modifiedVerts.Add(vi);

                    Color32 c = colors[vi];
                    Vector4 u = uv2[vi];

                    int id0 = c.r;
                    int id1 = c.g;
                    int id2 = c.b;

                    float w0 = Mathf.Clamp01(u.x);
                    float w1 = Mathf.Clamp01(u.w);
                    float w2 = Mathf.Clamp01(1f - w0 - w1);

                    Dictionary<int, float> vWeights = new();

                    if (w0 > 0.001f)
                    {
                        vWeights[id0] =
                            vWeights.GetValueOrDefault(id0, 0f) + w0;
                    }

                    if (w1 > 0.001f)
                    {
                        vWeights[id1] =
                            vWeights.GetValueOrDefault(id1, 0f) + w1;
                    }

                    if (w2 > 0.001f)
                    {
                        vWeights[id2] =
                            vWeights.GetValueOrDefault(id2, 0f) + w2;
                    }

                    foreach (KeyValuePair<int, float> kvp in vWeights)
                    {
                        float amount = kvp.Value * falloff;

                        newlyPickedBiomes[kvp.Key] =
                            newlyPickedBiomes.GetValueOrDefault(kvp.Key, 0f) + amount;

                        newPickupTotal += amount;
                    }

                    HashSet<int> allBiomes = new(vWeights.Keys);
                    allBiomes.UnionWith(_smearBiomeBuffer.Keys);

                    Dictionary<int, float> blendedWeights = new();

                    foreach (int b in allBiomes)
                    {
                        float currentW = vWeights.GetValueOrDefault(b, 0f);
                        float targetW = _smearBiomeBuffer.GetValueOrDefault(b, 0f);

                        float blended = Mathf.Lerp(currentW, targetW, tTransfer);

                        if (blended > 0.002f)
                        {
                            blendedWeights[b] = blended;
                        }
                    }

                    AssignBiomesToVertex(
                        blendedWeights,
                        ref id0,
                        ref id1,
                        ref id2,
                        ref w0,
                        ref w1,
                        ref w2,
                        u.z,
                        library,
                        out Color32 newC,
                        out Vector4 newU);

                    colors[vi] = newC;
                    uv2[vi] = newU;
                }

                if (modifiedVerts.Count > 0 && tris != null)
                {
                    for (int tri = 0; tri < tris.Length; tri += 3)
                    {
                        int i0 = tris[tri];
                        int i1 = tris[tri + 1];
                        int i2 = tris[tri + 2];

                        if (modifiedVerts.Contains(i0) ||
                            modifiedVerts.Contains(i1) ||
                            modifiedVerts.Contains(i2))
                        {
                            Color32 c0 = colors[i0];
                            Color32 c1 = colors[i1];
                            Color32 c2 = colors[i2];

                            bool sameIDs =
                                c0.r == c1.r &&
                                c0.g == c1.g &&
                                c0.b == c1.b &&
                                c0.r == c2.r &&
                                c0.g == c2.g &&
                                c0.b == c2.b;

                            if (!sameIDs)
                            {
                                HarmonizeTriangleBiomeSlots(
                                    i0,
                                    i1,
                                    i2,
                                    colors,
                                    uv2,
                                    library);
                            }
                        }
                    }

                    t.mesh.SetColors(colors);
                    t.mesh.SetUVs(2, uv2);
                    t.mesh.UploadMeshData(false);
                    EditorUtility.SetDirty(t.mesh);
                }
            }

            if (newPickupTotal > 0.0001f)
            {
                List<int> allBufferKeys = new(_smearBiomeBuffer.Keys);
                allBufferKeys.AddRange(newlyPickedBiomes.Keys);

                Dictionary<int, float> updatedBuffer = new();
                float updatedTotal = 0f;

                foreach (int b in allBufferKeys)
                {
                    if (updatedBuffer.ContainsKey(b))
                    {
                        continue;
                    }

                    float curBuf = _smearBiomeBuffer.GetValueOrDefault(b, 0f);
                    float curPick =
                        newlyPickedBiomes.GetValueOrDefault(b, 0f) /
                        newPickupTotal;

                    float evolved = Mathf.Lerp(curBuf, curPick, pickupRate);

                    if (evolved > 0.005f)
                    {
                        updatedBuffer[b] = evolved;
                        updatedTotal += evolved;
                    }
                }

                if (updatedTotal > 0.0001f)
                {
                    List<int> keys = new(updatedBuffer.Keys);

                    foreach (int k in keys)
                    {
                        updatedBuffer[k] /= updatedTotal;
                    }

                    _smearBiomeBuffer = updatedBuffer;
                }
            }

            if (tiles.Count > 1)
            {
                SynchronizeTileBoundaries(tiles, hitPt, surfRad);
            }
        }

        public static void ExecuteMultiTilePaintStatic(
            Vector3 hitPt,
            Vector3 hitNorm,
            bool isCont,
            GroundBrushSettings settings,
            DPT_BiomeLibrary library,
            GameObject targetObj,
            Mesh targetMesh,
            bool skipDynTopo = false,
            List<TerrainTileContext> prequeriedTiles = null,
            bool overrideBlend = false)
        {
            using DPT_EditingMaskUtility.PaintProtection editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            using DPT_BiomeLibrary.BiomeQueryScope biomeQuery = library != null ? library.BeginBiomeQuery(settings != null ? settings.pipelineMode : SurfacePipelineMode.TerrainAtlas) : null;
            using SurfaceBrushScope scope = new(settings);
            _hasAnyBrushModified = true;
            List<TerrainTileContext> tiles = prequeriedTiles ?? GetIntersectingTerrainTiles(hitPt, settings.radius);
            _ = tiles.RemoveAll(t => t.gameObject == null || !DPT_Vertex3DTerrainUI.IsTilePaintable(t.gameObject));
            bool blendOnly = settings.isBlendMode || overrideBlend;
            string undoLabel = blendOnly ? "Blend Ground Biomes" : (settings.isDustingMode ? "Paint Dusting Layer" : "Paint Ground Surface");

            if (tiles.Count == 0 && targetObj != null && targetMesh != null && IsTerrainTile(targetObj) && DPT_Vertex3DTerrainUI.IsTilePaintable(targetObj))
            {
                tiles = new List<TerrainTileContext>
                {
                    new()
                    {
                        gameObject = targetObj,
                        transform = targetObj.transform,
                        meshFilter = targetObj.GetComponent< MeshFilter >(),
                        mesh = targetMesh,
                        collider = targetObj.GetComponent< MeshCollider >()
                    }
                };
            }

            if (tiles.Count == 0)
            {
                return;
            }

            if (blendOnly)
            {
                if (settings.isDustingMode)
                {
                    ExecuteMultiTileDustingBlendStatic(hitPt, hitNorm, settings, tiles, isCont);
                    return;
                }
                ExecuteMultiTileBiomeBlendStatic(hitPt, hitNorm, settings, library, tiles, isCont);
                return;
            }

            if (!skipDynTopo && !settings.isCaveMode && settings.enableDynamicTopology && !settings.isDustingMode && settings.pipelineMode != SurfacePipelineMode.DirectVertexColor && settings.radius > 0.05f && settings.maxEdgeLength > 0.05f)
            {
                double now = EditorApplication.timeSinceStartup;
                bool distTriggered = _lastDynTopoPaintPos.HasValue && Vector3.Distance(hitPt, _lastDynTopoPaintPos.Value) >= settings.radius * 0.45f;
                bool shouldSubdivide = !isCont || (now - _lastDynTopoSubdivideTime >= 0.14) || distTriggered;
                if (shouldSubdivide)
                {
                    _lastDynTopoSubdivideTime = now;
                    _lastDynTopoPaintPos = hitPt;
                    bool anySubdivided = false;
                    for (int i = 0; i < tiles.Count; i++)
                    {
                        TerrainTileContext t = tiles[i];
                        RecordTileUndo(t.mesh, "Paint Dynamic Topology Subdivision", t.gameObject);
                        if (DPT_SurfaceMathUtility.SubdivideBiomeBoundaryEdges(t.mesh, hitPt, settings.radius, settings.maxEdgeLength, settings.activeGroundID, t.transform, settings.isSmoothShaded))
                        {
                            anySubdivided = true;
                        }
                    }

                    if (anySubdivided)
                    {
                        _hasGeometryModified = true;
                        if (tiles.Count > 1)
                        {
                            SynchronizeTile3DPositionsAndNormals(tiles, settings.isSmoothShaded, hitPt, settings.radius);
                        }
                    }
                }
            }

            foreach (TerrainTileContext t in tiles)
            {
                RecordTileUndo(t.mesh, undoLabel, t.gameObject);
                ApplyBrushStroke(hitPt, hitNorm, t.transform, t.mesh, settings, library, isCont, allowPreparationMargin: tiles.Count == 1);
            }
            if (tiles.Count > 1)
            {
                SynchronizeTileBoundaries(tiles, hitPt, settings.radius);
            }
        }

        public static void ExecuteMultiTileCaveStatic(
            Vector3 hitPt,
            Vector3 hitNorm,
            GroundBrushSettings settings,
            DPT_BiomeLibrary library,
            GameObject targetObj,
            Mesh targetMesh,
            bool isMouseDown)
        {
            using GeometryBrushScope scope = new(settings);
            if (DPT_SurfaceSculptUtility.IsCarveBreakthroughOnCooldown(hitPt, settings.radius))
            {
                return;
            }
            GameObject activeObj = _lockedCaveTargetObj != null ? _lockedCaveTargetObj : targetObj;
            if (activeObj == null || !DPT_Vertex3DTerrainUI.IsTileSculptable(activeObj))
            {
                return;
            }

            Mesh activeMesh = activeObj.TryGetComponent(out MeshFilter mf) ? mf.sharedMesh : targetMesh;

            bool isPaintActive = (DPT_Vertex3DTerrainUI.Instance == null || DPT_Vertex3DTerrainUI.Instance.ActiveSurfaceMode != DPT_Vertex3DTerrainUI.SurfaceToolMode.None) && settings.isPaintMode;

            if (activeMesh != null && IsTerrainTile(activeObj))
            {
                RecordTileUndo(activeMesh, "Carve Subterranean Cave", activeObj);
                DPT_SurfaceSculptUtility.ApplySculptStroke(hitPt, hitNorm, activeObj.transform, activeMesh, settings, SculptAction.Carve);

                if (isMouseDown && isPaintActive)
                {
                    ExecuteMultiTilePaintStatic(hitPt, hitNorm, false, settings, library, activeObj, activeMesh);
                }

                List<TerrainTileContext> nearTiles = GetIntersectingTerrainTiles(hitPt, settings.radius * 1.5f);
                if (nearTiles.Count > 1)
                {
                    DPT_TileSeamLedger.SynchronizeSeams(nearTiles, settings.isSmoothShaded, hitPt, settings.radius * 1.5f, updateColliders: false, uploadMeshData: false);
                }
                return;
            }

            List<TerrainTileContext> tiles = GetIntersectingTerrainTiles(hitPt, settings.radius);
            foreach (TerrainTileContext t in tiles)
            {
                RecordTileUndo(t.mesh, "Carve Subterranean Cave", t.gameObject);
            }

            DPT_SurfaceSculptUtility.ApplySculptStrokeMultiTile(hitPt, hitNorm, tiles, settings, SculptAction.Carve);
            if (isMouseDown && isPaintActive)
            {
                ExecuteMultiTilePaintStatic(hitPt, hitNorm, false, settings, library, targetObj, targetMesh);
            }

            if (tiles.Count > 1)
            {
                DPT_TileSeamLedger.SynchronizeSeams(tiles, settings.isSmoothShaded, hitPt, settings.radius * 1.5f, updateColliders: false, uploadMeshData: false);
            }
        }

        public static void ExecuteMultiTileDustingBlendStatic(
                    Vector3 hitPt,
                    Vector3 hitNorm,
                    GroundBrushSettings settings,
                    List<TerrainTileContext> tiles,
                    bool isCont = false)
        {
            using DPT_EditingMaskUtility.PaintProtection editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            DPT_PaintStrokeCache.Invalidate();
            if (settings == null || tiles == null || tiles.Count == 0)
            {
                return;
            }

            _hasAnyBrushModified = true;

            float radius = settings.radius;
            float strength = Mathf.Clamp01(settings.strength);
            float sqrFilterRad = radius * radius;
            float sqrReach = (radius + 1.0f) * (radius + 1.0f);

            int tileCount = tiles.Count;
            List<Vector3>[] tileVerts = new List<Vector3>[tileCount];
            List<Vector3>[] tileNorms = new List<Vector3>[tileCount];
            List<Color32>[] tileColors = new List<Color32>[tileCount];
            int[][] tileTris = new int[tileCount][];
            Matrix4x4[] tileL2W = new Matrix4x4[tileCount];
            float[][] vertDeltas = new float[tileCount][];

            const float invTol = 1000f;
            Dictionary<Vector3Int, List<(int tileIdx, int vertIdx)>> cellToVerts = new();
            Dictionary<Vector3Int, HashSet<Vector3Int>> cellAdj = new();

            List<int>[] tileRegionTriangles = new List<int>[tileCount];
            bool anyHit = false;

            for (int ti = 0; ti < tileCount; ti++)
            {
                TerrainTileContext t = tiles[ti];
                if (t.mesh == null)
                {
                    continue;
                }

                int vCount = t.mesh.vertexCount;
                DPT_BrushMeshCache.Data geometry = DPT_BrushMeshCache.Get(t.mesh);
                List<Vector3> verts = geometry != null ? geometry.vertices : new(vCount);
                List<Vector3> norms = geometry != null ? geometry.normals : new(vCount);
                if (geometry == null) { t.mesh.GetVertices(verts); t.mesh.GetNormals(norms); }
                (List<int> vertices, List<int> triangles) = geometry != null ? DPT_MeshQueryCache.BrushRegion(geometry, t.transform, hitPt, Mathf.Sqrt(sqrReach)) : default;
                List<int> regionVertices = vertices;
                List<int> regionTriangles = triangles;
                tileRegionTriangles[ti] = regionTriangles;

                List<Color32> cols = new(vCount);
                t.mesh.GetColors(cols);

                if (cols.Count != vCount)
                {
                    byte clearAlpha = DPT_SurfaceMeshProcessor.GetPackedVertexAlpha(true, 0f, 1);
                    cols.Clear();
                    for (int i = 0; i < vCount; i++)
                    {
                        cols.Add(new Color32(0, 0, 0, clearAlpha));
                    }
                }

                Matrix4x4 l2w = t.transform != null ? t.transform.localToWorldMatrix : Matrix4x4.identity;
                int[] tris = GetCachedTriangles(t.mesh);

                tileVerts[ti] = verts;
                tileNorms[ti] = norms;
                tileColors[ti] = cols;
                tileTris[ti] = tris;
                tileL2W[ti] = l2w;

                float[] deltas = new float[vCount];
                vertDeltas[ti] = deltas;

                Vector3Int[] vertCells = new Vector3Int[vCount];

                for (int candidate = 0; candidate < (regionVertices != null ? regionVertices.Count : vCount); candidate++)
                {
                    int vi = regionVertices != null ? regionVertices[candidate] : candidate;
                    Vector3 wPos = l2w.MultiplyPoint3x4(verts[vi]);
                    Vector3Int cell = new(Mathf.RoundToInt(wPos.x * invTol), Mathf.RoundToInt(wPos.y * invTol), Mathf.RoundToInt(wPos.z * invTol));
                    vertCells[vi] = cell;

                    if (!cellToVerts.TryGetValue(cell, out List<(int, int)> list))
                    {
                        list = new List<(int, int)>(4);
                        cellToVerts[cell] = list;
                    }
                    list.Add((ti, vi));

                    if ((wPos - hitPt).sqrMagnitude <= sqrFilterRad)
                    {
                        if (!settings.isCaveMode && norms.Count == vCount && norms[vi].sqrMagnitude > 0.001f)
                        {
                            Vector3 wNorm = l2w.MultiplyVector(norms[vi]).normalized;
                            if (Vector3.Dot(wNorm, hitNorm) < 0.2f)
                            {
                                continue;
                            }
                        }
                        float d = CalculateCornerDelta(wPos, hitPt, hitNorm, radius, 1.0f, settings.falloffMode, settings.shape, settings.noiseScale, settings.noiseAmount, isHeightfieldSculpt: false, sharpness: -1f);
                        deltas[vi] = d;
                        if (d > 0f)
                        {
                            anyHit = true;
                        }
                    }
                }

                if (tris != null)
                {
                    for (int candidate = 0; candidate < (regionTriangles != null ? regionTriangles.Count : tris.Length / 3); candidate++)
                    {
                        int tri = regionTriangles != null ? regionTriangles[candidate] : candidate * 3;
                        int ti0 = tris[tri], ti1 = tris[tri + 1], ti2 = tris[tri + 2];

                        Vector3 twp0 = l2w.MultiplyPoint3x4(verts[ti0]);
                        Vector3 twp1 = l2w.MultiplyPoint3x4(verts[ti1]);
                        Vector3 twp2 = l2w.MultiplyPoint3x4(verts[ti2]);

                        if ((twp0 - hitPt).sqrMagnitude > sqrReach &&
                            (twp1 - hitPt).sqrMagnitude > sqrReach &&
                            (twp2 - hitPt).sqrMagnitude > sqrReach)
                        {
                            continue;
                        }

                        Vector3Int c0 = vertCells[ti0];
                        Vector3Int c1 = vertCells[ti1];
                        Vector3Int c2 = vertCells[ti2];

                        void AddCellEdge(Vector3Int a, Vector3Int b)
                        {
                            if (a == b)
                            {
                                return;
                            }

                            if (!cellAdj.TryGetValue(a, out HashSet<Vector3Int> set))
                            {
                                set = new HashSet<Vector3Int>();
                                cellAdj[a] = set;
                            }
                            _ = set.Add(b);
                        }

                        AddCellEdge(c0, c1); AddCellEdge(c1, c0);
                        AddCellEdge(c1, c2); AddCellEdge(c2, c1);
                        AddCellEdge(c2, c0); AddCellEdge(c0, c2);
                    }
                }
            }

            if (!anyHit)
            {
                return;
            }

            Dictionary<Vector3Int, float> cellLevels = new();
            Dictionary<Vector3Int, float> cellMaxDelta = new();

            foreach (KeyValuePair<Vector3Int, List<(int tileIdx, int vertIdx)>> kv in cellToVerts)
            {
                Vector3Int cell = kv.Key;
                List<(int tileIdx, int vertIdx)> vEntries = kv.Value;

                float maxD = 0f;
                float sumLevel = 0f;
                int count = 0;

                for (int k = 0; k < vEntries.Count; k++)
                {
                    (int ti, int vi) = vEntries[k];
                    float d = vertDeltas[ti][vi];
                    if (d > maxD)
                    {
                        maxD = d;
                    }

                    byte a = tileColors[ti][vi].a;
                    int z = (a & 1) != 0 ? ((a >> 1) & 7) : 1;
                    if (z == 0)
                    {
                        continue;
                    }

                    sumLevel += Mathf.Clamp(z, 1, 7);
                    count++;
                }

                if (count > 0)
                {
                    cellLevels[cell] = sumLevel / count;
                    cellMaxDelta[cell] = maxD;
                }
            }

            int passes = Mathf.Clamp(Mathf.RoundToInt(radius * 3f), 6, 16);
            Dictionary<Vector3Int, float> currentLevels = new(cellLevels);

            for (int p = 0; p < passes; p++)
            {
                Dictionary<Vector3Int, float> nextLevels = new(currentLevels.Count);

                foreach (KeyValuePair<Vector3Int, float> kv in currentLevels)
                {
                    Vector3Int cell = kv.Key;
                    float myL = kv.Value;
                    float delta = cellMaxDelta.GetValueOrDefault(cell, 0f);

                    if (delta <= 0f || !cellAdj.TryGetValue(cell, out HashSet<Vector3Int> nbrs) || nbrs.Count == 0)
                    {
                        nextLevels[cell] = myL;
                        continue;
                    }

                    float sumNbr = 0f;
                    int nbrCount = 0;
                    foreach (Vector3Int nCell in nbrs)
                    {
                        if (currentLevels.TryGetValue(nCell, out float nL))
                        {
                            sumNbr += nL;
                            nbrCount++;
                        }
                    }

                    if (nbrCount > 0)
                    {
                        float avgNbr = sumNbr / nbrCount;
                        nextLevels[cell] = Mathf.Lerp(myL, avgNbr, 0.45f);
                    }
                    else
                    {
                        nextLevels[cell] = myL;
                    }
                }

                currentLevels = nextLevels;
            }

            _ = isCont ? 0.35f : 0.65f;
            List<TerrainTileContext> affectedTilesList = new();

            for (int ti = 0; ti < tileCount; ti++)
            {
                TerrainTileContext t = tiles[ti];
                if (t.mesh == null)
                {
                    continue;
                }

                List<Color32> cols = tileColors[ti];
                int vCount = cols.Count;
                bool tileModified = false;

                for (int vi = 0; vi < vCount; vi++)
                {
                    byte curAlpha = cols[vi].a;
                    int curZone = (curAlpha >> 1) & 7;
                    if (curZone == 0)
                    {
                        continue;
                    }

                    Vector3 wPos = tileL2W[ti].MultiplyPoint3x4(tileVerts[ti][vi]);
                    Vector3Int cell = new(Mathf.RoundToInt(wPos.x * invTol), Mathf.RoundToInt(wPos.y * invTol), Mathf.RoundToInt(wPos.z * invTol));

                    float cellDelta = cellMaxDelta.GetValueOrDefault(cell, 0f);
                    if (cellDelta <= 0f)
                    {
                        continue;
                    }

                    if (currentLevels.TryGetValue(cell, out float diffusedLevel) && cellLevels.TryGetValue(cell, out float origLevel))
                    {
                        float strokeFactor = Mathf.Clamp01(cellDelta * strength * (isCont ? 0.75f : 1.25f));
                        float finalLevel = Mathf.Lerp(origLevel, diffusedLevel, strokeFactor);
                        int finalZone = Mathf.Clamp(Mathf.RoundToInt(finalLevel), 1, 7);

                        if (finalZone != curZone)
                        {
                            byte baseAlpha = (curAlpha & 1) != 0 ? curAlpha : (byte)0xFF;
                            cols[vi] = new Color32(cols[vi].r, cols[vi].g, cols[vi].b, (byte)((baseAlpha & 0xF1) | ((finalZone & 7) << 1)));
                            tileModified = true;
                        }
                    }
                }

                if (tileModified)
                {
                    affectedTilesList.Add(t);
                    RecordTileUndo(t.mesh, "Blend Dusting Layer", t.gameObject);
                    t.mesh.SetColors(cols);
                    t.mesh.UploadMeshData(false);
                    EditorUtility.SetDirty(t.mesh);
                    if (t.gameObject != null)
                    {
                        _ = UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(t.gameObject.scene);
                    }
                }
            }

            if (affectedTilesList.Count > 1)
            {
                SynchronizeTileBoundaries(affectedTilesList, hitPt, radius);
            }
            SceneView.RepaintAll();
        }

        public static void ExecuteMultiTileBiomeBlendStatic(
                Vector3 hitPt,
                Vector3 hitNorm,
                GroundBrushSettings settings,
                DPT_BiomeLibrary library,
                List<TerrainTileContext> tiles,
                bool isContinuous)
        {
            using DPT_EditingMaskUtility.PaintProtection editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            DPT_PaintStrokeCache.Invalidate();
            using DPT_BiomeLibrary.BiomeQueryScope biomeQuery = library != null ? library.BeginBiomeQuery() : null;
            if (tiles == null || tiles.Count == 0 || settings == null)
            {
                return;
            }

            _ = tiles.RemoveAll(t => t.gameObject == null || !DPT_Vertex3DTerrainUI.IsTilePaintable(t.gameObject));
            if (tiles.Count == 0)
            {
                return;
            }

            float worldRad = settings.radius;
            float rawStrength = Mathf.Clamp01(settings.strength);
            float strokeStrength = rawStrength;
            float rawSharpness = settings.blendSharpness;
            float sharpness = Mathf.Clamp01(rawSharpness) * 0.8f;
            if (settings.isDustingMode)
            {
                sharpness = Mathf.Min(sharpness, 0.35f);
            }

            float filterRad = worldRad;
            if (settings.shape is BrushShape.Square or BrushShape.Diamond)
            {
                filterRad = worldRad * 1.5f;
            }
            else if (settings.shape == BrushShape.NoiseJitter)
            {
                filterRad = worldRad * 1.35f;
            }
            float sqrFilterRad = filterRad * filterRad;
            float sqrReach = (filterRad + 1.0f) * (filterRad + 1.0f);

            int tileCount = tiles.Count;
            List<Vector3>[] tileVerts = new List<Vector3>[tileCount];
            List<Vector3>[] tileNorms = new List<Vector3>[tileCount];
            List<Color32>[] tileColors = new List<Color32>[tileCount];
            List<Vector4>[] tileUV2 = new List<Vector4>[tileCount];
            List<int>[] tileTris = new List<int>[tileCount];
            Matrix4x4[] tileL2W = new Matrix4x4[tileCount];
            float[][] vertDeltas = new float[tileCount][];
            List<int>[] affectedTris = new List<int>[tileCount];

            const float invTol = 1000f;
            Dictionary<Vector3Int, List<(int tileIdx, int vertIdx)>> cellToVerts = new();
            Dictionary<Vector3Int, HashSet<Vector3Int>> cellAdj = new();

            List<int>[] tileRegionTriangles = new List<int>[tileCount];
            bool anyHit = false;

            for (int ti = 0; ti < tileCount; ti++)
            {
                TerrainTileContext t = tiles[ti];
                if (t.mesh == null)
                {
                    continue;
                }

                RecordTileUndo(t.mesh, "Blend Ground Biomes", t.gameObject);

                if (settings.strength > 0f)
                {
                    _ = DPT_SurfaceVertexSharing.PrepareBrushFaces(t.mesh, t.transform, hitPt, filterRad + 1f);
                }

                int vCount = t.mesh.vertexCount;

                DPT_BrushMeshCache.Data geometry = DPT_BrushMeshCache.Get(t.mesh);
                List<Vector3> verts = geometry != null ? geometry.vertices : new(vCount);
                List<Vector3> norms = geometry != null ? geometry.normals : new(vCount);
                if (geometry == null) { t.mesh.GetVertices(verts); t.mesh.GetNormals(norms); }
                (List<int> vertices, List<int> triangles) = geometry != null ? DPT_MeshQueryCache.BrushRegion(geometry, t.transform, hitPt, Mathf.Sqrt(sqrReach)) : default;
                List<int> regionVertices = vertices;
                List<int> regionTriangles = triangles;
                tileRegionTriangles[ti] = regionTriangles;

                List<Color32> cols = new(vCount);
                t.mesh.GetColors(cols);

                List<int> tris = geometry != null ? geometry.triangles : new();
                if (geometry == null)
                {
                    t.mesh.GetTriangles(tris, 0);
                }

                if (cols.Count != vCount)
                {
                    cols.Clear();
                    for (int i = 0; i < vCount; i++)
                    {
                        cols.Add(new Color32(0, 0, 0, 255));
                    }
                }

                List<Vector4> u2 = new();
                t.mesh.GetUVs(2, u2);
                if (u2.Count != vCount)
                {
                    u2.Clear();
                    for (int i = 0; i < vCount; i++)
                    {
                        u2.Add(new Vector4(1f, -99.0f, 0.0f, 0f));
                    }
                }

                Matrix4x4 l2w = t.transform != null ? t.transform.localToWorldMatrix : Matrix4x4.identity;
                tileVerts[ti] = verts;
                tileNorms[ti] = norms;
                tileColors[ti] = cols;
                tileUV2[ti] = u2;
                tileTris[ti] = tris;
                tileL2W[ti] = l2w;

                float[] deltas = new float[vCount];
                vertDeltas[ti] = deltas;
                affectedTris[ti] = new List<int>();

                Vector3Int[] vertCells = new Vector3Int[vCount];

                for (int candidate = 0; candidate < (regionVertices != null ? regionVertices.Count : vCount); candidate++)
                {
                    int vi = regionVertices != null ? regionVertices[candidate] : candidate;
                    Vector3 wPos = l2w.MultiplyPoint3x4(verts[vi]);
                    Vector3Int cell = new(Mathf.RoundToInt(wPos.x * invTol), Mathf.RoundToInt(wPos.y * invTol), Mathf.RoundToInt(wPos.z * invTol));
                    vertCells[vi] = cell;

                    if (!cellToVerts.TryGetValue(cell, out List<(int, int)> list))
                    {
                        list = new List<(int, int)>(4);
                        cellToVerts[cell] = list;
                    }
                    list.Add((ti, vi));

                    if ((wPos - hitPt).sqrMagnitude <= sqrFilterRad)
                    {
                        if (!settings.isCaveMode && norms.Count == vCount && norms[vi].sqrMagnitude > 0.001f)
                        {
                            Vector3 wNorm = l2w.MultiplyVector(norms[vi]).normalized;
                            float minDot = settings.isDustingMode ? 0.35f : -0.2f;
                            if (Vector3.Dot(wNorm, hitNorm) < minDot)
                            {
                                continue;
                            }
                        }

                        float d = CalculateCornerDelta(wPos, hitPt, hitNorm, worldRad, strokeStrength, settings.falloffMode, settings.shape, settings.noiseScale, settings.noiseAmount, isHeightfieldSculpt: false, sharpness: rawSharpness);
                        deltas[vi] = d;
                        if (d > 0f)
                        {
                            anyHit = true;
                        }
                    }
                }

                for (int candidate = 0; candidate < (regionTriangles != null ? regionTriangles.Count : tris.Count / 3); candidate++)
                {
                    int tri = regionTriangles != null ? regionTriangles[candidate] : candidate * 3;
                    int i0 = tris[tri], i1 = tris[tri + 1], i2 = tris[tri + 2];
                    Vector3 wp0 = l2w.MultiplyPoint3x4(verts[i0]);
                    Vector3 wp1 = l2w.MultiplyPoint3x4(verts[i1]);
                    Vector3 wp2 = l2w.MultiplyPoint3x4(verts[i2]);

                    if ((wp0 - hitPt).sqrMagnitude > sqrReach &&
                        (wp1 - hitPt).sqrMagnitude > sqrReach &&
                        (wp2 - hitPt).sqrMagnitude > sqrReach)
                    {
                        continue;
                    }

                    Vector3Int c0 = vertCells[i0];
                    Vector3Int c1 = vertCells[i1];
                    Vector3Int c2 = vertCells[i2];

                    void AddCellEdge(Vector3Int a, Vector3Int b)
                    {
                        if (a == b)
                        {
                            return;
                        }

                        if (!cellAdj.TryGetValue(a, out HashSet<Vector3Int> set))
                        {
                            set = new();
                            cellAdj[a] = set;
                        }
                        _ = set.Add(b);
                    }
                    AddCellEdge(c0, c1); AddCellEdge(c1, c0);
                    AddCellEdge(c1, c2); AddCellEdge(c2, c1);
                    AddCellEdge(c2, c0); AddCellEdge(c0, c2);

                    if (deltas[i0] > 0f || deltas[i1] > 0f || deltas[i2] > 0f)
                    {
                        affectedTris[ti].Add(tri);
                    }
                }
            }

            if (!anyHit)
            {
                return;
            }

            Dictionary<Vector3Int, Dictionary<int, float>> cellBiomeWeights = new();
            Dictionary<Vector3Int, float> cellMaxDelta = new();
            HashSet<int> biomesUnderBrush = new();
            Dictionary<int, float> maxBiomeWeightUnderBrush = new();

            foreach (KeyValuePair<Vector3Int, List<(int tileIdx, int vertIdx)>> kv in cellToVerts)
            {
                Vector3Int cell = kv.Key;
                List<(int tileIdx, int vertIdx)> vEntries = kv.Value;

                Dictionary<int, float> wMap = new();
                float maxD = 0f;
                float totalWeight = 0f;

                for (int k = 0; k < vEntries.Count; k++)
                {
                    (int ti, int vi) = vEntries[k];
                    float d = vertDeltas[ti][vi];
                    if (d > maxD)
                    {
                        maxD = d;
                    }

                    Color32 c = tileColors[ti][vi];
                    Vector4 u = tileUV2[ti][vi];
                    float w0 = Mathf.Clamp01(u.x);
                    float w1 = Mathf.Clamp01(u.w);
                    float w2 = Mathf.Clamp01(1f - w0 - w1);

                    if (w0 > 0.001f) { wMap[c.r] = wMap.GetValueOrDefault(c.r, 0f) + w0; totalWeight += w0; }
                    if (w1 > 0.001f) { wMap[c.g] = wMap.GetValueOrDefault(c.g, 0f) + w1; totalWeight += w1; }
                    if (w2 > 0.001f) { wMap[c.b] = wMap.GetValueOrDefault(c.b, 0f) + w2; totalWeight += w2; }
                }

                if (totalWeight > 0.0001f)
                {
                    List<int> keys = new(wMap.Keys);
                    foreach (int b in keys)
                    {
                        wMap[b] /= totalWeight;
                        if (maxD > 0f)
                        {
                            if (wMap[b] > 0.01f)
                            {
                                _ = biomesUnderBrush.Add(b);
                            }

                            if (wMap[b] > maxBiomeWeightUnderBrush.GetValueOrDefault(b, 0f))
                            {
                                maxBiomeWeightUnderBrush[b] = wMap[b];
                            }
                        }
                    }
                }

                cellBiomeWeights[cell] = wMap;
                cellMaxDelta[cell] = maxD;
            }

            if (biomesUnderBrush.Count < 2)
            {
                return;
            }

            int majorBiomeCount = 0;
            foreach (KeyValuePair<int, float> bkv in maxBiomeWeightUnderBrush)
            {
                if (bkv.Value >= 0.20f)
                {
                    majorBiomeCount++;
                }
            }
            bool is2Biome = majorBiomeCount <= 2;
            int passes = is2Biome
                ? Mathf.Clamp(Mathf.RoundToInt(worldRad * 5.0f), 16, 32)
                : Mathf.Clamp(Mathf.RoundToInt(worldRad * 3.5f), 10, 24);

            Dictionary<Vector3Int, Dictionary<int, float>> currentWeights = new(cellBiomeWeights);

            for (int p = 0; p < passes; p++)
            {
                Dictionary<Vector3Int, Dictionary<int, float>> nextWeights = new(currentWeights.Count);

                foreach (KeyValuePair<Vector3Int, Dictionary<int, float>> kv in currentWeights)
                {
                    Vector3Int cell = kv.Key;
                    Dictionary<int, float> myW = kv.Value;
                    float delta = cellMaxDelta.GetValueOrDefault(cell, 0f);

                    if (delta <= 0f || !cellAdj.TryGetValue(cell, out HashSet<Vector3Int> nbrs) || nbrs.Count == 0)
                    {
                        nextWeights[cell] = myW;
                        continue;
                    }

                    Dictionary<int, float> avgNbr = new();
                    float nbrCount = 0f;
                    foreach (Vector3Int nCell in nbrs)
                    {
                        if (currentWeights.TryGetValue(nCell, out Dictionary<int, float> nw))
                        {
                            nbrCount += 1f;
                            foreach (KeyValuePair<int, float> bkv in nw)
                            {
                                avgNbr[bkv.Key] = avgNbr.GetValueOrDefault(bkv.Key, 0f) + bkv.Value;
                            }
                        }
                    }

                    if (nbrCount > 0f)
                    {
                        List<int> nKeys = new(avgNbr.Keys);
                        foreach (int k in nKeys)
                        {
                            avgNbr[k] /= nbrCount;
                        }
                    }

                    float diffAlpha = is2Biome ? 0.65f : 0.5f;
                    Dictionary<int, float> blended = new();
                    HashSet<int> allBiomes = new(myW.Keys);
                    allBiomes.UnionWith(avgNbr.Keys);

                    float total = 0f;
                    foreach (int b in allBiomes)
                    {
                        float curVal = myW.GetValueOrDefault(b, 0f);
                        float nbrVal = avgNbr.GetValueOrDefault(b, 0f);
                        float val = Mathf.Lerp(curVal, nbrVal, diffAlpha);
                        if (val > 0.002f)
                        {
                            blended[b] = val;
                            total += val;
                        }
                    }

                    if (total > 0.0001f)
                    {
                        List<int> bKeys = new(blended.Keys);
                        foreach (int k in bKeys)
                        {
                            blended[k] /= total;
                        }
                    }
                    else
                    {
                        blended = myW;
                    }

                    nextWeights[cell] = blended;
                }

                currentWeights = nextWeights;
            }

            Dictionary<Vector3Int, Dictionary<int, float>> targetCellWeights = new(currentWeights.Count);
            float strokeMultiplier = is2Biome ? (isContinuous ? 2.5f : 1.8f) : (isContinuous ? 1.5f : 1.0f);

            foreach (KeyValuePair<Vector3Int, Dictionary<int, float>> kv in currentWeights)
            {
                Vector3Int cell = kv.Key;
                float delta = cellMaxDelta.GetValueOrDefault(cell, 0f);
                if (delta <= 0f || !cellBiomeWeights.TryGetValue(cell, out Dictionary<int, float> origW))
                {
                    targetCellWeights[cell] = kv.Value;
                    continue;
                }

                float strokeFactor = Mathf.Clamp01(delta * strokeMultiplier);
                Dictionary<int, float> finalW = new();
                HashSet<int> allB = new(origW.Keys);
                allB.UnionWith(kv.Value.Keys);

                float fTotal = 0f;
                foreach (int b in allB)
                {
                    float oVal = origW.GetValueOrDefault(b, 0f);
                    float dVal = kv.Value.GetValueOrDefault(b, 0f);
                    float val = Mathf.Lerp(oVal, dVal, strokeFactor);
                    if (is2Biome && val > 0.002f)
                    {
                        val = Mathf.Pow(val, 0.75f);
                    }

                    if (val > 0.002f)
                    {
                        finalW[b] = val;
                        fTotal += val;
                    }
                }

                if (fTotal > 0.0001f)
                {
                    List<int> bKeys = new(finalW.Keys);
                    foreach (int k in bKeys)
                    {
                        finalW[k] /= fTotal;
                    }
                }
                else
                {
                    finalW = origW;
                }

                targetCellWeights[cell] = finalW;
            }

            for (int ti = 0; ti < tileCount; ti++)
            {
                TerrainTileContext t = tiles[ti];
                if (t.mesh == null || affectedTris[ti].Count == 0)
                {
                    continue;
                }

                List<Vector3> verts = tileVerts[ti];
                List<Color32> colors = tileColors[ti];
                List<Vector4> uv2 = tileUV2[ti];
                List<int> tris = tileTris[ti];
                int count = verts.Count;
                Matrix4x4 l2w = tileL2W[ti];
                float[] deltas = vertDeltas[ti];

                List<Color32> nextColors = new(colors);
                List<Vector4> nextUV2 = new(uv2);

                foreach (int tri in affectedTris[ti])
                {
                    int i0 = tris[tri], i1 = tris[tri + 1], i2 = tris[tri + 2];
                    Vector3 wp0 = l2w.MultiplyPoint3x4(verts[i0]);
                    Vector3 wp1 = l2w.MultiplyPoint3x4(verts[i1]);
                    Vector3 wp2 = l2w.MultiplyPoint3x4(verts[i2]);

                    Vector3Int c0 = new(Mathf.RoundToInt(wp0.x * invTol), Mathf.RoundToInt(wp0.y * invTol), Mathf.RoundToInt(wp0.z * invTol));
                    Vector3Int c1 = new(Mathf.RoundToInt(wp1.x * invTol), Mathf.RoundToInt(wp1.y * invTol), Mathf.RoundToInt(wp1.z * invTol));
                    Vector3Int c2 = new(Mathf.RoundToInt(wp2.x * invTol), Mathf.RoundToInt(wp2.y * invTol), Mathf.RoundToInt(wp2.z * invTol));

                    _ = targetCellWeights.TryGetValue(c0, out Dictionary<int, float> w0Map);
                    _ = targetCellWeights.TryGetValue(c1, out Dictionary<int, float> w1Map);
                    _ = targetCellWeights.TryGetValue(c2, out Dictionary<int, float> w2Map);

                    Dictionary<int, float> triBiomeSum = new();
                    void AccumCorner(Dictionary<int, float> wMap)
                    {
                        if (wMap == null)
                        {
                            return;
                        }

                        foreach (KeyValuePair<int, float> bkv in wMap)
                        {
                            if (bkv.Value > 0.001f)
                            {
                                triBiomeSum[bkv.Key] = triBiomeSum.GetValueOrDefault(bkv.Key, 0f) + bkv.Value;
                            }
                        }
                    }
                    AccumCorner(w0Map);
                    AccumCorner(w1Map);
                    AccumCorner(w2Map);

                    List<int> faceSlots = new(3);
                    void AddSlot(int b)
                    {
                        if (b >= 0 && !faceSlots.Contains(b) && faceSlots.Count < 3)
                        {
                            faceSlots.Add(b);
                        }
                    }

                    int[] corners = new int[] { i0, i1, i2 };
                    for (int ci = 0; ci < 3; ci++)
                    {
                        int v = corners[ci];
                        if (deltas[v] <= 0f)
                        {
                            Color32 c = colors[v];
                            Vector4 u = uv2[v];
                            if (u.x >= 0.02f)
                            {
                                AddSlot(c.r);
                            }

                            if (u.w >= 0.02f)
                            {
                                AddSlot(c.g);
                            }

                            if ((1f - u.x - u.w) >= 0.02f)
                            {
                                AddSlot(c.b);
                            }
                        }
                    }

                    List<int> sortedTriBiomes = System.Linq.Enumerable.ToList(
                        System.Linq.Enumerable.Select(
                            System.Linq.Enumerable.OrderByDescending(triBiomeSum, bkv => bkv.Value),
                            bkv => bkv.Key));

                    for (int s = 0; s < sortedTriBiomes.Count && faceSlots.Count < 3; s++)
                    {
                        AddSlot(sortedTriBiomes[s]);
                    }

                    for (int ci = 0; ci < 3 && faceSlots.Count < 3; ci++)
                    {
                        Color32 c = colors[corners[ci]];
                        AddSlot(c.r); AddSlot(c.g); AddSlot(c.b);
                    }

                    PadAndSortTriBiomeSlots(faceSlots);

                    int hid0 = faceSlots[0], hid1 = faceSlots[1], hid2 = faceSlots[2];
                    BiomePreset gp0 = library != null ? library.GetBiomeByID(hid0) : null;
                    BiomePreset gp1 = library != null ? library.GetBiomeByID(hid1) : null;
                    BiomePreset gp2 = library != null ? library.GetBiomeByID(hid2) : null;
                    float em0 = gp0 != null ? gp0.emissiveIntensity : 0f;
                    float em1 = gp1 != null ? gp1.emissiveIntensity : 0f;
                    float em2 = gp2 != null ? gp2.emissiveIntensity : 0f;

                    void ApplyFaceVert(int vIdx, Dictionary<int, float> wMap)
                    {
                        float nw0 = 0f, nw1 = 0f, nw2 = 0f;
                        float culledW = 0f;
                        float vSharpness = uv2[vIdx].z;

                        if (deltas[vIdx] <= 0f)
                        {
                            Color32 c = colors[vIdx];
                            Vector4 u = uv2[vIdx];
                            float w0 = Mathf.Clamp01(u.x);
                            float w1 = Mathf.Clamp01(u.w);
                            float w2 = Mathf.Clamp01(1f - w0 - w1);

                            void MapOrig(int bid, float w)
                            {
                                if (w <= 0.0001f)
                                {
                                    return;
                                }

                                if (bid == hid0)
                                {
                                    nw0 += w;
                                }
                                else if (bid == hid1)
                                {
                                    nw1 += w;
                                }
                                else if (bid == hid2)
                                {
                                    nw2 += w;
                                }
                                else
                                {
                                    culledW += w;
                                }
                            }
                            MapOrig(c.r, w0);
                            MapOrig(c.g, w1);
                            MapOrig(c.b, w2);
                        }
                        else
                        {
                            vSharpness = sharpness;
                            if (wMap != null)
                            {
                                foreach (KeyValuePair<int, float> bkv in wMap)
                                {
                                    int bid = bkv.Key;
                                    float bw = bkv.Value;
                                    if (bw <= 0.0001f)
                                    {
                                        continue;
                                    }

                                    if (bid == hid0)
                                    {
                                        nw0 += bw;
                                    }
                                    else if (bid == hid1)
                                    {
                                        nw1 += bw;
                                    }
                                    else if (bid == hid2)
                                    {
                                        nw2 += bw;
                                    }
                                    else
                                    {
                                        culledW += bw;
                                    }
                                }
                            }
                        }

                        if (culledW > 0f)
                        {
                            if (nw0 >= nw1 && nw0 >= nw2)
                            {
                                nw0 += culledW;
                            }
                            else if (nw1 >= nw0 && nw1 >= nw2)
                            {
                                nw1 += culledW;
                            }
                            else
                            {
                                nw2 += culledW;
                            }
                        }

                        float nsum = nw0 + nw1 + nw2;
                        if (nsum > 0.0001f) { nw0 /= nsum; nw1 /= nsum; }
                        else { nw0 = 1f; nw1 = 0f; }

                        float totalEm = (em0 * nw0) + (em1 * nw1) + (em2 * (1f - nw0 - nw1));
                        int existingZone = (colors[vIdx].a & 1) != 0 ? ((colors[vIdx].a >> 1) & 7) : 1;
                        bool isPulse = (gp0 != null && gp0.enablePulse && nw0 > 0.35f) ||
                                       (gp1 != null && gp1.enablePulse && nw1 > 0.35f) ||
                                       (gp2 != null && gp2.enablePulse && (1f - nw0 - nw1) > 0.35f);
                        int finalZone = isPulse ? 0 : (existingZone == 0 ? 1 : existingZone);
                        byte alpha = DPT_SurfaceMeshProcessor.GetPackedVertexAlpha(true, totalEm, finalZone);

                        nextColors[vIdx] = new Color32((byte)hid0, (byte)hid1, (byte)hid2, alpha);
                        nextUV2[vIdx] = new Vector4(nw0, -99.0f, vSharpness, nw1);
                    }

                    ApplyFaceVert(i0, w0Map);
                    ApplyFaceVert(i1, w1Map);
                    ApplyFaceVert(i2, w2Map);
                }

                for (int candidate = 0; candidate < (tileRegionTriangles[ti] != null ? tileRegionTriangles[ti].Count : tris.Count / 3); candidate++)
                {
                    int tri = tileRegionTriangles[ti] != null ? tileRegionTriangles[ti][candidate] : candidate * 3;
                    int i0 = tris[tri], i1 = tris[tri + 1], i2 = tris[tri + 2];
                    Vector3 wp0 = l2w.MultiplyPoint3x4(verts[i0]);
                    Vector3 wp1 = l2w.MultiplyPoint3x4(verts[i1]);
                    Vector3 wp2 = l2w.MultiplyPoint3x4(verts[i2]);

                    if ((wp0 - hitPt).sqrMagnitude > sqrReach &&
                        (wp1 - hitPt).sqrMagnitude > sqrReach &&
                        (wp2 - hitPt).sqrMagnitude > sqrReach)
                    {
                        continue;
                    }

                    Color32 c0 = nextColors[i0], c1 = nextColors[i1], c2 = nextColors[i2];
                    bool sameIDs = c0.r == c1.r && c0.g == c1.g && c0.b == c1.b &&
                                   c0.r == c2.r && c0.g == c2.g && c0.b == c2.b;
                    if (!sameIDs)
                    {
                        HarmonizeTriangleBiomeSlots(i0, i1, i2, nextColors, nextUV2, library);
                    }
                }

                t.mesh.SetColors(nextColors);
                t.mesh.SetUVs(2, nextUV2);
                t.mesh.UploadMeshData(false);
                EditorUtility.SetDirty(t.mesh);
            }

            if (tiles.Count > 1)
            {
                SynchronizeTileBoundaries(tiles, hitPt, worldRad);
            }
        }
        private static void PrepareCombinedPaintFaces(TerrainTileContext tile, Vector3 hitPt, GroundBrushSettings settings, SculptAction action)
        {
            if (!DPT_BrushMeshCache.StrokeActive || tile.mesh == null || tile.transform == null ||
                settings == null || !settings.isPaintMode || settings.isDustingMode || settings.isBlendMode ||
                settings.isCaveMode || settings.enableDynamicTopology || !settings.isSmoothShaded || action == SculptAction.Carve)
                return;
            float radius = settings.GetSurfaceRadius();
            if (radius <= 0f || settings.paintOpacity <= 0f) return;
            if (settings.surfaceShape is BrushShape.Square or BrushShape.Diamond) radius *= 1.5f;
            else if (settings.surfaceShape == BrushShape.NoiseJitter) radius *= 1.35f;
            if (!DPT_BrushMeshCache.TryGetDirty(tile.mesh, out _)) radius *= 1.5f;
            if (DPT_SurfaceVertexSharing.PrepareBrushFaces(tile.mesh, tile.transform, hitPt, radius))
                _ = DPT_BrushMeshCache.Get(tile.mesh, tile.transform);
        }

        public static List<TerrainTileContext> ExecuteMultiTileSculptStatic(
            Vector3 hitPt,
            Vector3 hitNorm,
            SculptAction act,
            GroundBrushSettings settings,
            GameObject targetObj,
            Mesh targetMesh,
            bool allowSubdivision = true)
        {
            using GeometryBrushScope scope = new(settings);
            string undoName = act == SculptAction.Smooth
                ? "Smooth Surface Geometry"
                : act is SculptAction.Inflate or SculptAction.Deflate
                    ? "Inflate Surface Geometry"
                    : "Sculpt Surface Height";
            List<TerrainTileContext> tiles = GetIntersectingTerrainTiles(hitPt, settings.radius);
            _ = tiles.RemoveAll(t => t.gameObject == null || !DPT_Vertex3DTerrainUI.IsTileSculptable(t.gameObject));
            if (tiles.Count == 0 && targetObj != null && targetMesh != null && IsTerrainTile(targetObj) && DPT_Vertex3DTerrainUI.IsTileSculptable(targetObj))
            {
                tiles.Add(new TerrainTileContext
                {
                    gameObject = targetObj,
                    transform = targetObj.transform,
                    meshFilter = targetObj.GetComponent<MeshFilter>(),
                    mesh = targetMesh,
                    collider = targetObj.GetComponent<MeshCollider>()
                });
            }

            if (tiles.Count == 0)
            {
                return tiles;
            }

            if (act == SculptAction.Smooth)
            {
                foreach (TerrainTileContext t in tiles)
                {
                    RecordTileUndo(t.mesh, "Smooth Surface Geometry", t.gameObject);
                    PrepareCombinedPaintFaces(t, hitPt, settings, act);
                }
                DPT_SurfaceSculptUtility.ApplySmoothStrokeMultiTile(hitPt, hitNorm, tiles, settings, allowSubdivision: allowSubdivision);
                return tiles;
            }

            foreach (TerrainTileContext t in tiles)
            {
                RecordTileUndo(t.mesh, undoName, t.gameObject);
                PrepareCombinedPaintFaces(t, hitPt, settings, act);
            }
            DPT_SurfaceSculptUtility.ApplySculptStrokeMultiTile(hitPt, hitNorm, tiles, settings, act, allowSubdivision: allowSubdivision);
            return tiles;
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Collider[] TileOverlapBuffer = new Collider[64];

        public static bool IsTerrainTile(GameObject go)
        {
            if (go == null)
            {
                return false;
            }

            if (!go.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null)
            {
                return false;
            }

            string assetPath = AssetDatabase.GetAssetPath(mf.sharedMesh);
            if (!string.IsNullOrEmpty(assetPath))
            {
                string ext = System.IO.Path.GetExtension(assetPath).ToLowerInvariant();
                if (ext is ".fbx" or ".obj" or ".dae" or ".blend")
                {
                    return false;
                }
            }
            if (DPT_Vertex3DTerrainUI.Instance != null && DPT_Vertex3DTerrainUI.Instance.HasTileInTargetList(go))
                return true;

            if (go.TryGetComponent(out MeshRenderer mr) && mr.sharedMaterial != null)
            {
                Material mat = mr.sharedMaterial;
                if ((mat.shader != null && mat.shader.name.Contains("VCTerrain")) ||
                    (mat.HasProperty("_Ground_Micro_Atlas") && mat.HasProperty("_Ground_Detail_Array")))
                {
                    return true;
                }
                if (mat.HasProperty("_PipelineMode") ||
                    (mat.shader != null && (mat.shader.name.Contains("VCTerrain") || mat.shader.name.Contains("Surface") || mat.shader.name.Contains("Terrain"))))
                {
                    if (go.name.StartsWith("Terrain") || go.name.Contains("Tile") || go.name.IndexOf("Planet", StringComparison.OrdinalIgnoreCase) >= 0 || go.name.IndexOf("Island", StringComparison.OrdinalIgnoreCase) >= 0 || (!string.IsNullOrEmpty(assetPath) && assetPath.Contains("Generated_Terrains")))
                    {
                        return true;
                    }
                }
            }

            if (DPT_Vertex3DTerrainUI.Instance != null && DPT_Vertex3DTerrainUI.Instance.targetObject == go)
            {
                if (string.IsNullOrEmpty(assetPath) || !assetPath.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }


        public static List<TerrainTileContext> GetIntersectingTerrainTiles(Vector3 worldCenter, float radius)
        {
            using DPT_TileSeamLedger.SeamQueryScope seamQuery = DPT_TileSeamLedger.BeginSeamQuery();
            using DPT_Vertex3DTerrainUI.TileStatusQueryScope tileStatusQuery = DPT_Vertex3DTerrainUI.BeginTileStatusQuery();
            List<TerrainTileContext> tiles = new();
            HashSet<GameObject> seen = new();
            int hitCount = Physics.OverlapSphereNonAlloc(worldCenter, radius + 4.0f, TileOverlapBuffer);
            for (int i = 0; i < hitCount; i++)
            {
                Collider c = TileOverlapBuffer[i];
                TileOverlapBuffer[i] = null;
                if (c == null)
                {
                    continue;
                }

                GameObject go = c.gameObject;
                if (!seen.Add(go))
                {
                    continue;
                }

                if (go.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null && IsTerrainTile(go) && DPT_Vertex3DTerrainUI.IsTileActive(go))
                {
                    tiles.Add(new TerrainTileContext
                    {
                        gameObject = go,
                        transform = go.transform,
                        meshFilter = mf,
                        mesh = mf.sharedMesh,
                        collider = c as MeshCollider
                    });
                }
            }
            IReadOnlyList<TerrainTileContext> allTiles = GetActiveTerrainTilesView();
            float reach = radius + 4.0f;
            _ = reach * reach;

            for (int i = 0; i < allTiles.Count; i++)
            {
                TerrainTileContext tc = allTiles[i];
                if (seen.Contains(tc.gameObject) || !DPT_Vertex3DTerrainUI.IsTileActive(tc.gameObject))
                {
                    continue;
                }

                Vector3 localCenter = tc.transform.InverseTransformPoint(worldCenter);
                float localReach = reach / Mathf.Max(0.0001f, tc.transform.lossyScale.x);
                if (tc.mesh != null && tc.mesh.bounds.SqrDistance(localCenter) <= (localReach * localReach))
                {
                    tiles.Add(tc);
                    _ = seen.Add(tc.gameObject);
                }
            }
            float seamReach = radius + 6.0f;
            int initialTileCount = tiles.Count;
            for (int t = 0; t < initialTileCount; t++)
            {
                Vector3 myPos = tiles[t].transform.position;
                (float myW, float myL, _) = DPT_SurfaceTileManager.GetTileNominalDimensions(tiles[t].mesh);

                for (int a = 0; a < allTiles.Count; a++)
                {
                    TerrainTileContext other = allTiles[a];
                    if (seen.Contains(other.gameObject))
                    {
                        continue;
                    }
                    Vector3 otherPos = other.transform.position;
                    Vector3 diff = otherPos - myPos;
                    float maxTileDimension = Mathf.Max(myW, myL);
                    bool isWithinNeighborDistance = diff.sqrMagnitude <= (maxTileDimension * maxTileDimension * 2.5f);

                    if (isWithinNeighborDistance)
                    {
                        Vector3 localBrushCenter = other.transform.InverseTransformPoint(worldCenter);
                        if (other.mesh != null && other.mesh.bounds.SqrDistance(localBrushCenter) <= (seamReach * seamReach))
                        {
                            tiles.Add(other);
                            _ = seen.Add(other.gameObject);
                        }
                    }
                }
            }

            int countBeforeTunnelCheck = tiles.Count;
            for (int t = 0; t < countBeforeTunnelCheck; t++)
            {
                List<TileSeam> tSeams = DPT_TileSeamLedger.GetSeamsForTile(tiles[t].gameObject);
                for (int s = 0; s < tSeams.Count; s++)
                {
                    TileSeam seam = tSeams[s];
                    if (seam.featureNodes == null || seam.featureNodes.Count == 0)
                    {
                        continue;
                    }

                    GameObject otherGo = seam.tileAGo == tiles[t].gameObject ? seam.tileBGo : seam.tileAGo;
                    if (otherGo == null || seen.Contains(otherGo))
                    {
                        continue;
                    }

                    Matrix4x4 l2w = tiles[t].transform.localToWorldMatrix;
                    bool nearTunnel = false;
                    float checkRadSqr = (radius + 4.0f) * (radius + 4.0f);
                    for (int n = 0; n < seam.featureNodes.Count; n++)
                    {
                        Vector3 wp = l2w.MultiplyPoint3x4(seam.tileAGo == tiles[t].gameObject ? seam.featureNodes[n].localPosA : seam.featureNodes[n].localPosB);
                        if ((wp - worldCenter).sqrMagnitude <= checkRadSqr)
                        {
                            nearTunnel = true;
                            break;
                        }
                    }

                    if (nearTunnel && otherGo.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                    {
                        _ = otherGo.TryGetComponent(out MeshCollider mc);
                        tiles.Add(new TerrainTileContext
                        {
                            gameObject = otherGo,
                            transform = otherGo.transform,
                            meshFilter = mf,
                            mesh = mf.sharedMesh,
                            collider = mc
                        });
                        _ = seen.Add(otherGo);
                    }
                }
            }

            return tiles;
        }

        public static List<TerrainTileContext> GetAllActiveTerrainTiles()
        {
            return new List<TerrainTileContext>(GetActiveTerrainTilesView());
        }

        private static bool IsSceneObjectActiveInTargetStage(GameObject go)
        {
            return go != null && go.activeInHierarchy && DPT_Vertex3DTerrainUI.IsSceneObjectInTargetStage(go);
        }

        internal static IReadOnlyList<TerrainTileContext> GetActiveTerrainTilesView()
        {
            if (_tileCacheDirty || _cachedActiveTiles == null)
            {
                List<TerrainTileContext> fresh = new();
                HashSet<GameObject> seen = new();
                _cachedTerrainHitTargets.Clear();
                _cachedTerrainMeshHitTargets.Clear();

                if (DPT_Vertex3DTerrainUI.Instance != null && DPT_Vertex3DTerrainUI.Instance.targetTiles != null)
                {
                    for (int i = 0; i < DPT_Vertex3DTerrainUI.Instance.targetTiles.Count; i++)
                    {
                        DPT_Vertex3DTerrainUI.TerrainTileEntry entry = DPT_Vertex3DTerrainUI.Instance.targetTiles[i];
                        if (entry == null || !entry.isActive || !IsSceneObjectActiveInTargetStage(entry.tile))
                        {
                            continue;
                        }

                        GameObject go = entry.tile;
                        if (!seen.Add(go))
                        {
                            continue;
                        }

                        if (go.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                        {
                            _ = go.TryGetComponent(out MeshCollider mc);
                            CacheActiveTerrainTile(new TerrainTileContext
                            {
                                gameObject = go,
                                transform = go.transform,
                                meshFilter = mf,
                                mesh = DPT_SurfaceGradientUtility.OriginalGradientMesh(mf.sharedMesh),
                                collider = mc
                            }, fresh);
                        }
                    }
                }
                else if (DPT_Vertex3DTerrainUI.Instance == null)
                {
                    MeshFilter[] filters = DPT_EditorCompat.FindSceneObjects<MeshFilter>(FindObjectsInactive.Exclude);
                    foreach (MeshFilter mf in filters)
                    {
                        if (mf == null || mf.sharedMesh == null || !IsSceneObjectActiveInTargetStage(mf.gameObject) || !IsTerrainTile(mf.gameObject))
                        {
                            continue;
                        }

                        GameObject go = mf.gameObject;
                        if (!seen.Add(go))
                        {
                            continue;
                        }

                        _ = go.TryGetComponent(out MeshCollider mc);
                        CacheActiveTerrainTile(new TerrainTileContext
                        {
                            gameObject = go,
                            transform = go.transform,
                            meshFilter = mf,
                            mesh = DPT_SurfaceGradientUtility.OriginalGradientMesh(mf.sharedMesh),
                            collider = mc
                        }, fresh);
                    }
                }

                _cachedActiveTiles = fresh;
                _tileCacheDirty = false;
            }
            return _cachedActiveTiles;
        }

        private static void CacheActiveTerrainTile(TerrainTileContext tile, List<TerrainTileContext> tiles)
        {
            tiles.Add(tile);
            _cachedTerrainHitTargets[tile.gameObject] = tile;
            if (tile.collider == null || !tile.collider.enabled || tile.collider.isTrigger ||
                tile.collider.sharedMesh != tile.mesh ||
                (Physics.DefaultRaycastLayers & (1 << tile.gameObject.layer)) == 0)
                _cachedTerrainMeshHitTargets.Add(tile);
        }

        internal static bool TryRaycastActiveTerrain(Ray ray, float maxDistance,
            out TerrainTileContext tile, out Vector3 point, out Vector3 normal, out int triangle)
        {
            _ = GetActiveTerrainTilesView();
            tile = default; point = Vector3.zero; normal = Vector3.up; triangle = -1;
            float nearest = maxDistance;
            bool found = false;
            int count = Physics.RaycastNonAlloc(ray, s_HitBuffer, maxDistance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            while (count == s_HitBuffer.Length)
            {
                Array.Resize(ref s_HitBuffer, s_HitBuffer.Length * 2);
                count = Physics.RaycastNonAlloc(ray, s_HitBuffer, maxDistance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            }
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = s_HitBuffer[i];
                if (hit.collider == null || hit.distance > nearest) continue;
                for (Transform parent = hit.collider.transform; parent != null; parent = parent.parent)
                {
                    if (!_cachedTerrainHitTargets.TryGetValue(parent.gameObject, out TerrainTileContext candidate)) continue;
                    if (!IsSceneObjectActiveInTargetStage(candidate.gameObject)) break;
                    if (candidate.collider == hit.collider && candidate.collider.sharedMesh == candidate.mesh)
                    {
                        tile = candidate; point = hit.point; normal = hit.normal; triangle = hit.triangleIndex;
                        nearest = hit.distance; found = true;
                    }
                    break;
                }
            }
            foreach (TerrainTileContext candidate in _cachedTerrainMeshHitTargets)
            {
                if (!IsSceneObjectActiveInTargetStage(candidate.gameObject) || candidate.meshFilter == null) continue;
                Mesh mesh = DPT_SurfaceGradientUtility.OriginalGradientMesh(candidate.meshFilter.sharedMesh);
                if (mesh == null) continue;
                Matrix4x4 toLocal = candidate.transform.worldToLocalMatrix;
                Ray localRay = new(toLocal.MultiplyPoint3x4(ray.origin), toLocal.MultiplyVector(ray.direction).normalized);
                Bounds bounds = mesh.bounds; bounds.Expand(.00002f);
                if (!bounds.IntersectRay(localRay, out float enter)) continue;
                Vector3 boundsPoint = candidate.transform.TransformPoint(localRay.GetPoint(enter));
                if ((boundsPoint - ray.origin).magnitude > nearest) continue;
                if (!RaycastMeshWorld(ray, mesh, candidate.transform, out Vector3 meshPoint, out Vector3 meshNormal, out int face)) continue;
                float distance = (meshPoint - ray.origin).magnitude;
                if (distance > nearest) continue;
                tile = candidate; tile.mesh = mesh; point = meshPoint; normal = meshNormal; triangle = face;
                nearest = distance; found = true;
            }
            return found;
        }

        public struct BoundaryVertexRef
        {
            public int tileIdx;
            public int vertIdx;
            public Vector3 worldPos;
            public Vector3 localPos;
        }


        public static void SynchronizeAllSceneTileSeams(bool isSmooth = true)
        {
            List<TerrainTileContext> allTiles = GetAllActiveTerrainTiles();
            if (allTiles.Count > 1)
            {
                SynchronizeTile3DPositionsAndNormals(allTiles, isSmooth);
                SynchronizeTileBoundaries(allTiles);
            }
        }

        public static void SynchronizeTileBoundaries(List<TerrainTileContext> tiles, Vector3? filterCenter = null, float filterRadius = 0f)
        {
            if (tiles == null || tiles.Count < 2)
            {
                return;
            }

            DPT_TileSeamLedger.SynchronizeSeamBiomes(tiles, filterCenter, filterRadius, DPT_PaintStrokeCache.Invalidate);
            foreach (TerrainTileContext tile in tiles)
            {
                DPT_ScatterRenderer.NotifyMeshChanged(tile.mesh);
            }
        }

        public static void SynchronizeTile3DPositionsAndNormals(List<TerrainTileContext> tiles, bool isSmooth = true, Vector3? filterCenter = null, float filterRadius = 0f)
        {
            if (tiles == null || tiles.Count < 2)
            {
                return;
            }

            DPT_TileSeamLedger.SynchronizeSeams(tiles, isSmooth, filterCenter, filterRadius);
        }

        public static void DrawSingleBrushShape(Vector3 hitPoint, Vector3 hitNormal, float r, BrushShape shape, Color col)
        {
            Handles.color = col;
            Vector3 tangent = Vector3.Cross(hitNormal, Vector3.up);
            if (tangent.sqrMagnitude < 0.001f)
            {
                tangent = Vector3.Cross(hitNormal, Vector3.forward);
            }
            tangent.Normalize();
            Vector3 bitangent = Vector3.Cross(hitNormal, tangent).normalized;

            switch (shape)
            {
                case BrushShape.Square:
                    Vector3 p0 = hitPoint + (tangent * r) + (bitangent * r);
                    Vector3 p1 = hitPoint - (tangent * r) + (bitangent * r);
                    Vector3 p2 = hitPoint - (tangent * r) - (bitangent * r);
                    Vector3 p3 = hitPoint + (tangent * r) - (bitangent * r);
                    Handles.DrawPolyLine(p0, p1, p2, p3, p0);
                    Handles.color = new Color(col.r, col.g, col.b, col.a * 0.10f);
                    Handles.DrawAAConvexPolygon(p0, p1, p2, p3);
                    break;

                case BrushShape.Diamond:
                    float diamondRadius = r * 1.3f;
                    Vector3 d0 = hitPoint + (tangent * diamondRadius);
                    Vector3 d1 = hitPoint + (bitangent * diamondRadius);
                    Vector3 d2 = hitPoint - (tangent * diamondRadius);
                    Vector3 d3 = hitPoint - (bitangent * diamondRadius);
                    Handles.DrawPolyLine(d0, d1, d2, d3, d0);
                    Handles.color = new Color(col.r, col.g, col.b, col.a * 0.10f);
                    Handles.DrawAAConvexPolygon(d0, d1, d2, d3);
                    break;

                case BrushShape.NoiseJitter:
                    Handles.DrawWireDisc(hitPoint, hitNormal, r);
                    Handles.color = new Color(col.r, col.g, col.b, col.a * 0.35f);
                    Handles.DrawWireDisc(hitPoint, hitNormal, r * 0.7f);
                    Handles.DrawWireDisc(hitPoint, hitNormal, r * 1.3f);
                    Handles.color = new Color(col.r, col.g, col.b, col.a * 0.06f);
                    Handles.DrawSolidDisc(hitPoint, hitNormal, r);
                    break;

                default:
                    Handles.DrawWireDisc(hitPoint, hitNormal, r);
                    Handles.color = new Color(col.r, col.g, col.b, col.a * 0.10f);
                    Handles.DrawSolidDisc(hitPoint, hitNormal, r);
                    break;
            }
        }

        private static void DrawFillTargetCursor(Vector3 hitPoint, Vector3 hitNormal, Color cursorCol)
        {
            Handles.color = cursorCol;
            Handles.DrawWireDisc(hitPoint, hitNormal, 0.35f);
            Handles.DrawWireDisc(hitPoint, hitNormal, 0.12f);
            Vector3 tangent = Vector3.Cross(hitNormal, Vector3.up);
            if (tangent.sqrMagnitude < 0.001f)
            {
                tangent = Vector3.Cross(hitNormal, Vector3.right);
            }
            tangent.Normalize();
            Vector3 binormal = Vector3.Cross(hitNormal, tangent).normalized;

            float reticleArm = 0.55f;
            Handles.DrawLine(hitPoint - (tangent * reticleArm), hitPoint + (tangent * reticleArm));
            Handles.DrawLine(hitPoint - (binormal * reticleArm), hitPoint + (binormal * reticleArm));
            Handles.DrawLine(hitPoint, hitPoint + (hitNormal * 0.7f));
        }

        internal static bool IsFillOnly(GroundBrushSettings settings)
        {
            return settings != null && (settings.isFillMode || (settings.isDustingMode && settings.dustingFillMode)) &&
            !(settings.isSculptMode || IsInflateToolActive() || settings.isSmoothMode || settings.isCaveMode || settings.isCleanupMode || settings.isGrabMode);
        }

        public static void DrawSceneViewBrushShape(Vector3 hitPoint, Vector3 hitNormal, GroundBrushSettings settings, Color cursorCol)
        {
            if (settings == null)
            {
                return;
            }

            Event curEvt = Event.current;
            float pressureMul = 1.0f;
            if (settings.enablePenPressure && (curEvt.pointerType == PointerType.Pen || curEvt.pressure > 0.001f) &&
                (settings.penPressureMode is PenPressureMode.Radius or PenPressureMode.Both) &&
                (curEvt.type is EventType.MouseDown or EventType.MouseDrag))
            {
                float rawP = curEvt.pressure > 0.0001f ? curEvt.pressure : 1.0f;
                pressureMul = Mathf.Lerp(settings.minPressure, 1.0f, Mathf.Clamp01(rawP));
            }

            bool hasGeo = settings.isSculptMode || IsInflateToolActive() || settings.isSmoothMode || settings.isCaveMode || settings.isCleanupMode || settings.isGrabMode;
            bool hasSurf = settings.isPaintMode || settings.isBlendMode || settings.isEyedropperMode || (DPT_Vertex3DTerrainUI.Instance != null && DPT_Vertex3DTerrainUI.Instance.ActiveSurfaceMode != DPT_Vertex3DTerrainUI.SurfaceToolMode.None);

            bool isCustomCursor = cursorCol != settings.geometryBrushColor && cursorCol != settings.surfaceBrushColor;
            Color geoCol = isCustomCursor ? cursorCol : settings.geometryBrushColor;
            Color surfCol = isCustomCursor ? cursorCol : settings.surfaceBrushColor;

            if (settings.isFillMode || (settings.isDustingMode && settings.dustingFillMode))
            {
                if (hasGeo)
                {
                    float r = settings.GetGeometryRadius() * pressureMul;
                    DrawSingleBrushShape(hitPoint, hitNormal, r, settings.geometryShape, geoCol);
                }
                DrawFillTargetCursor(hitPoint, hitNormal, surfCol);
                return;
            }

            if (hasGeo && hasSurf && !settings.linkBrushRadius)
            {
                DrawSingleBrushShape(hitPoint, hitNormal, settings.GetGeometryRadius() * pressureMul, settings.geometryShape, geoCol);
                DrawSingleBrushShape(hitPoint, hitNormal, settings.GetSurfaceRadius() * pressureMul, settings.surfaceShape, surfCol);
            }
            else if (hasGeo && hasSurf && settings.linkBrushRadius)
            {
                float r = settings.radius * pressureMul;
                DrawSingleBrushShape(hitPoint, hitNormal, r, settings.geometryShape, geoCol);
                float surfR = (settings.geometryShape == settings.surfaceShape) ? r * 0.96f : r;
                DrawSingleBrushShape(hitPoint, hitNormal, surfR, settings.surfaceShape, surfCol);
            }
            else
            {
                float r = (hasGeo && !hasSurf ? settings.GetGeometryRadius() : settings.GetSurfaceRadius()) * pressureMul;
                BrushShape sh = (hasGeo && !hasSurf) ? settings.geometryShape : settings.surfaceShape;
                Color col = (hasGeo && !hasSurf) ? geoCol : surfCol;
                DrawSingleBrushShape(hitPoint, hitNormal, r, sh, col);
            }

            Handles.color = hasGeo ? geoCol : surfCol;
            Handles.DrawLine(hitPoint, hitPoint + (hitNormal * Mathf.Min(settings.radius * 0.5f, 2f)));
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Material s_DustingOverlayMaterial;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<Color32> s_DustingOverlayColors = new();
        public static void ApplyDustingOverlayMaterial()
        {
            if (s_DustingOverlayMaterial == null)
            {
                Shader shader = Shader.Find("Hidden/Internal-Colored");
                if (shader != null)
                {
                    s_DustingOverlayMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
                    s_DustingOverlayMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    s_DustingOverlayMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    s_DustingOverlayMaterial.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                    s_DustingOverlayMaterial.SetInt("_ZWrite", 0);
                    s_DustingOverlayMaterial.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
                }
            }
            if (s_DustingOverlayMaterial != null)
            {
                _ = s_DustingOverlayMaterial.SetPass(0);
            }
        }

        public static void DrawDustingLayersSceneViewOverlay(GroundBrushSettings settings)
        {
            if (settings == null || !settings.isDustingMode)
            {
                return;
            }

            Event e = Event.current;
            if (e == null || e.type != EventType.Repaint)
            {
                return;
            }

            List<TerrainTileContext> allTiles = GetAllActiveTerrainTiles();
            if (allTiles == null || allTiles.Count == 0)
            {
                return;
            }

            ApplyDustingOverlayMaterial();

            Color colDustingFull = new(1.0f, 0.25f, 0.20f, 0.70f);
            Color colDustingLow = new(1.0f, 0.80f, 0.25f, 0.25f);
            Color colPulse = new(0.25f, 0.55f, 1.0f, 0.50f);
            Color colNone = new(0f, 0f, 0f, 0f);

            Color GetLayerColor(int zone)
            {
                if (zone == 0)
                {
                    return colPulse;
                }

                if (zone <= 1)
                {
                    return colNone;
                }
                float t = Mathf.Clamp01((zone - 1f) / 6f);
                return Color.Lerp(colDustingLow, colDustingFull, t);
            }

            SceneView currentSv = SceneView.currentDrawingSceneView != null
                ? SceneView.currentDrawingSceneView
                : SceneView.lastActiveSceneView;
            if (currentSv == null || currentSv.camera == null)
            {
                return;
            }
            Plane[] frustumPlanes = GeometryUtility.CalculateFrustumPlanes(currentSv.camera);

            for (int tIdx = 0; tIdx < allTiles.Count; tIdx++)
            {
                TerrainTileContext tc = allTiles[tIdx];
                if (tc.gameObject == null || tc.mesh == null || tc.transform == null)
                {
                    continue;
                }

                Renderer rend = tc.gameObject.GetComponent<Renderer>();
                if (rend != null && !GeometryUtility.TestPlanesAABB(frustumPlanes, rend.bounds))
                {
                    continue;
                }

                s_DustingOverlayColors.Clear();
                tc.mesh.GetColors(s_DustingOverlayColors);
                if (s_DustingOverlayColors.Count == 0)
                {
                    continue;
                }

                bool hasAnyDusting = false;
                for (int i = 0; i < s_DustingOverlayColors.Count; i++)
                {
                    byte a = s_DustingOverlayColors[i].a;
                    if ((a & 1) != 0)
                    {
                        int z = (a >> 1) & 7;
                        if (z is 0 or >= 2)
                        {
                            hasAnyDusting = true;
                            break;
                        }
                    }
                }

                if (!hasAnyDusting)
                {
                    continue;
                }

                Vector3[] verts = GetCachedVertices(tc.mesh);
                Vector3[] normals = GetCachedNormals(tc.mesh);
                int[] tris = GetCachedTriangles(tc.mesh);
                if (verts == null || tris == null)
                {
                    continue;
                }

                ApplyDustingOverlayMaterial();
                if (s_DustingOverlayMaterial != null)
                {
                    _ = s_DustingOverlayMaterial.SetPass(0);
                }

                GL.PushMatrix();
                GL.MultMatrix(tc.transform.localToWorldMatrix);
                GL.Begin(GL.TRIANGLES);

                int vCount = verts.Length;
                bool hasNormals = normals != null && normals.Length == vCount;

                for (int i = 0; i < tris.Length; i += 3)
                {
                    int i0 = tris[i];
                    int i1 = tris[i + 1];
                    int i2 = tris[i + 2];

                    if (i0 >= s_DustingOverlayColors.Count || i1 >= s_DustingOverlayColors.Count || i2 >= s_DustingOverlayColors.Count)
                    {
                        continue;
                    }

                    byte a0 = s_DustingOverlayColors[i0].a;
                    byte a1 = s_DustingOverlayColors[i1].a;
                    byte a2 = s_DustingOverlayColors[i2].a;
                    int z0 = (a0 & 1) != 0 ? ((a0 >> 1) & 7) : 1;
                    int z1 = (a1 & 1) != 0 ? ((a1 >> 1) & 7) : 1;
                    int z2 = (a2 & 1) != 0 ? ((a2 >> 1) & 7) : 1;

                    Color c0 = GetLayerColor(z0);
                    Color c1 = GetLayerColor(z1);
                    Color c2 = GetLayerColor(z2);

                    if (c0.a <= 0.001f && c1.a <= 0.001f && c2.a <= 0.001f)
                    {
                        continue;
                    }

                    Vector3 n0 = hasNormals ? normals[i0] : Vector3.up;
                    Vector3 n1 = hasNormals ? normals[i1] : Vector3.up;
                    Vector3 n2 = hasNormals ? normals[i2] : Vector3.up;

                    Vector3 p0 = verts[i0] + (n0 * 0.01f);
                    Vector3 p1 = verts[i1] + (n1 * 0.01f);
                    Vector3 p2 = verts[i2] + (n2 * 0.01f);

                    GL.Color(c0); GL.Vertex(p0);
                    GL.Color(c1); GL.Vertex(p1);
                    GL.Color(c2); GL.Vertex(p2);
                }

                GL.End();
                GL.PopMatrix();
            }

            Handles.BeginGUI();
            float viewH = currentSv.position.height;
            Rect hudRect = new(16, viewH - 58, 380, 26);
            EditorGUI.DrawRect(new Rect(hudRect.x - 1, hudRect.y - 1, hudRect.width + 2, hudRect.height + 2), new Color(0.2f, 0.2f, 0.2f, 0.8f));
            EditorGUI.DrawRect(hudRect, new Color(0.12f, 0.13f, 0.16f, 0.95f));

            GUIStyle labelStyle = new(EditorStyles.miniBoldLabel) { fontSize = 10, alignment = TextAnchor.MiddleLeft };
            GUI.Label(new Rect(hudRect.x + 8, hudRect.y + 3, 85, 20), DPT_Localization.T("<b>Dusting Tool:</b>"), labelStyle);

            Color oldCol = GUI.contentColor;
            GUI.contentColor = new Color(1f, 0.55f, 0.45f);
            GUI.Label(new Rect(hudRect.x + 95, hudRect.y + 3, 195, 20), DPT_Localization.T("• Red/Orange: Dusting (Zones 1-7)"), labelStyle);

            GUI.contentColor = new Color(0.4f, 0.85f, 1f);
            GUI.Label(new Rect(hudRect.x + 295, hudRect.y + 3, 140, 20), DPT_Localization.T("• Shift: Soften / Blend"), labelStyle);
            GUI.contentColor = oldCol;
            Handles.EndGUI();
        }

        private static void DrawSceneViewHUD(Vector3 worldPos, GroundBrushSettings settings)
        {
            Event e = Event.current;
            if (e == null)
            {
                return;
            }

            bool hasShift = e.shift;
            bool hasCtrl = e.control;
            bool hasAlt = e.alt;

            if (!hasShift && !hasCtrl && !hasAlt)
            {
                return;
            }

            string modifierText = null;
            bool isSculpt = settings != null && settings.isSculptMode;
            bool isInflate = IsInflateToolActive();
            bool isCave = settings != null && settings.isCaveMode;
            bool isGrab = settings != null && settings.isGrabMode;

            if (isInflate)
            {
                if (hasCtrl)
                {
                    modifierText = "Ctrl: Deflate";
                }
            }
            else if (isSculpt)
            {
                if (hasCtrl && hasAlt)
                {
                    modifierText = "Ctrl + Alt: Bore Hole";
                }
                else if (hasShift && hasAlt)
                {
                    modifierText = "Shift + Alt: Column";
                }
                else if (hasCtrl)
                {
                    modifierText = "Ctrl: Lower";
                }
                else if (hasShift)
                {
                    modifierText = "Shift: Smooth";
                }
            }
            else if (isCave)
            {
                if (hasCtrl)
                {
                    modifierText = "Ctrl: Vertical Tunnel";
                }
                else if (hasShift)
                {
                    modifierText = "Shift: Horizontal Tunnel";
                }
            }
            else if (!isGrab)
            {
                if (hasCtrl && !hasAlt)
                {
                    modifierText = "Ctrl: Eyedropper Sample";
                }
                else if (hasShift)
                {
                    modifierText = (settings != null && settings.isDustingMode) ? "Shift: Dusting Blend" : "Shift: Biome Blend";
                }
            }

            if (string.IsNullOrEmpty(modifierText))
            {
                return;
            }

            Handles.BeginGUI();
            Vector2 screenPos = HandleUtility.WorldToGUIPoint(worldPos);

            if (screenPos.x > 0 && screenPos.y > 0 && screenPos.x < Screen.width && screenPos.y < Screen.height)
            {
                GUIContent content = new(DPT_Localization.T(modifierText));
                GUIStyle badgeStyle = new(EditorStyles.miniLabel)
                {
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = Color.white }
                };

                Vector2 size = badgeStyle.CalcSize(content) + new Vector2(18, 8);
                Rect badgeRect = new(screenPos.x - (size.x * 0.5f), screenPos.y - 36f, size.x, size.y);

                EditorGUI.DrawRect(new Rect(badgeRect.x - 1, badgeRect.y - 1, badgeRect.width + 2, badgeRect.height + 2), new Color(0.35f, 0.65f, 1.0f, 0.8f));
                EditorGUI.DrawRect(badgeRect, new Color(0.1f, 0.11f, 0.14f, 0.94f));
                GUI.Label(badgeRect, content, badgeStyle);
            }

            Handles.EndGUI();
        }

        public static void PaintDustingImmediate(
            Vector3 worldCenter,
            Vector3 hitNormal,
            Transform meshTransform,
            Mesh mesh,
            GroundBrushSettings settings,
            bool isContinuous = false)
        {
            using DPT_EditingMaskUtility.PaintProtection editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint(mesh, meshTransform);
            DPT_EditingMaskUtility.PreparePaint(mesh, meshTransform);
            DPT_PaintStrokeCache.Invalidate();
            if (mesh == null || settings == null)
            {
                return;
            }

            Vector3 localCenter = meshTransform != null ? meshTransform.InverseTransformPoint(worldCenter) : worldCenter;
            Vector3 localNormal = meshTransform != null ? meshTransform.InverseTransformDirection(hitNormal).normalized : hitNormal;
            float scaleX = meshTransform != null ? Mathf.Max(0.0001f, meshTransform.lossyScale.x) : 1f;
            float localRad = settings.radius / scaleX;
            float filterRad = localRad;
            if (settings.shape is BrushShape.Square or BrushShape.Diamond)
            {
                filterRad = localRad * 1.5f;
            }
            else if (settings.shape == BrushShape.NoiseJitter)
            {
                filterRad = localRad * 1.35f;
            }

            float localSqrRad = filterRad * filterRad;
            if (mesh.bounds.SqrDistance(localCenter) > localSqrRad)
            {
                return;
            }

            Vector3[] verts = GetCachedVertices(mesh);
            Vector3[] normals = GetCachedNormals(mesh);
            Color32[] colors = mesh.colors32;
            int count = verts.Length;
            if (count == 0)
            {
                return;
            }
            if (colors == null || colors.Length != count)
            {
                colors = new Color32[count];
                for (int i = 0; i < count; i++)
                {
                    colors[i] = new Color32(0, 0, 0, 255);
                }
            }
            for (int i = 0; i < count; i++)
            {
                if ((colors[i].a & 1) == 0)
                {
                    colors[i].a = (byte)((colors[i].a & 0xF1) | (1 << 1) | 1);
                }
            }

            bool isClearing = settings.activeEffectLayer == SurfaceEffectLayer.None;
            int hitFlag = 0;

            List<int> brushVertices = GetBrushVertexCandidates(mesh, verts, localCenter, localSqrRad);
            int candidateCount = brushVertices != null ? brushVertices.Count : count;
            _ = System.Threading.Tasks.Parallel.For(0, candidateCount, candidate =>
            {
                int i = brushVertices != null ? brushVertices[candidate] : candidate;
                if ((verts[i] - localCenter).sqrMagnitude > localSqrRad)
                {
                    return;
                }

                if (!settings.isCaveMode && normals != null && i < normals.Length && normals[i].sqrMagnitude > 0.001f)
                {
                    if (Vector3.Dot(normals[i], localNormal) < -0.2f)
                    {
                        return;
                    }
                }
                float d = CalculateCornerDelta(verts[i], localCenter, localNormal, localRad, 1.0f, settings.falloffMode, settings.shape, settings.noiseScale, settings.noiseAmount, isHeightfieldSculpt: false, sharpness: settings.blendSharpness);
                if (d <= 0.005f)
                {
                    return;
                }

                byte curAlpha = colors[i].a;
                int curZone = (curAlpha >> 1) & 7;
                if (curZone == 0)
                {
                    return;
                }
                float curDust = curZone >= 1 ? Mathf.Clamp01((curZone - 1.0f) / 6.0f) : 0.0f;
                float strength = Mathf.Clamp01(settings.strength);

                float newDust;
                if (isClearing)
                {
                    float clearStep = d * strength * (isContinuous ? 0.35f : 1.0f);
                    newDust = Mathf.Clamp01(curDust - clearStep);
                }
                else
                {
                    float targetStrength = d * strength;
                    float flow = d * strength;
                    float rate = isContinuous ? 0.85f : 1.0f;
                    float accumulated = curDust + ((1.0f - curDust) * flow * rate);
                    newDust = Mathf.Clamp01(Mathf.Max(targetStrength, accumulated));
                }

                int targetZone = Mathf.Clamp(Mathf.RoundToInt(1.0f + (newDust * 6.0f)), 1, 7);

                if (targetZone != curZone)
                {
                    byte baseAlpha = (curAlpha & 1) != 0 ? curAlpha : (byte)0xFF;
                    byte newAlpha = (byte)((baseAlpha & 0xF1) | ((targetZone & 7) << 1));
                    if (colors[i].a != newAlpha)
                    {
                        colors[i].a = newAlpha;
                        _ = System.Threading.Interlocked.Exchange(ref hitFlag, 1);
                    }
                }
            });

            if (hitFlag != 0)
            {
                string undo = isClearing ? "Clear Dusting Layer" : "Paint Dusting Layer";
                RecordTileUndo(mesh, undo, meshTransform != null ? meshTransform.gameObject : null);
                mesh.colors32 = colors;
                if (!isContinuous)
                {
                    mesh.UploadMeshData(false);
                    if (meshTransform != null && meshTransform.gameObject != null)
                    {
                        _ = UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(meshTransform.gameObject.scene);
                    }
                }
                EditorUtility.SetDirty(mesh);
                SceneView.RepaintAll();
            }
        }

        public static void ApplyBrushStroke(
                    Vector3 worldCenter,
                    Vector3 hitNormal,
                    Transform meshTransform,
                    Mesh mesh,
                    GroundBrushSettings settings,
                    DPT_BiomeLibrary library,
                    bool isContinuous = false,
                    bool allowPreparationMargin = true)
        {
            using DPT_EditingMaskUtility.PaintProtection editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint(mesh, meshTransform);
            DPT_EditingMaskUtility.PreparePaint(mesh, meshTransform);
            using DPT_BiomeLibrary.BiomeQueryScope biomeQuery = library != null ? library.BeginBiomeQuery(settings != null ? settings.pipelineMode : SurfacePipelineMode.TerrainAtlas) : null;
            if (mesh == null)
            {
                return;
            }

            if (settings != null && settings.isDustingMode)
            {
                PaintDustingImmediate(worldCenter, hitNormal, meshTransform, mesh, settings, isContinuous);
                return;
            }

            if (settings != null && settings.pipelineMode == SurfacePipelineMode.DirectVertexColor)
            {
                PaintDirectVertexColorsImmediate(worldCenter, hitNormal, meshTransform, mesh, settings, library, isContinuous);
                return;
            }

            Vector3 localCenter = meshTransform != null ? meshTransform.InverseTransformPoint(worldCenter) : worldCenter;
            Vector3 localNormal = meshTransform != null ? meshTransform.InverseTransformDirection(hitNormal).normalized : hitNormal;
            float scaleX = meshTransform != null ? Mathf.Max(0.0001f, meshTransform.lossyScale.x) : 1f;
            float localRad = settings.radius / scaleX;
            float filterRad = localRad;
            if (settings != null && (settings.shape == BrushShape.Square || settings.shape == BrushShape.Diamond))
            {
                filterRad = localRad * 1.5f;
            }
            else if (settings != null && settings.shape == BrushShape.NoiseJitter)
            {
                filterRad = localRad * 1.35f;
            }

            float localSqrRad = filterRad * filterRad;
            if (mesh.bounds.SqrDistance(localCenter) > localSqrRad)
            {
                return;
            }

            bool reusePreparation = DPT_PaintStrokeCache.IsActive && allowPreparationMargin;
            if (settings.strength > 0f && (!reusePreparation || !DPT_PaintStrokeCache.CoversPreparation(mesh, meshTransform, localCenter, filterRad)))
            {
                float preparedRadius = filterRad * (reusePreparation && !DPT_BrushMeshCache.TryGetDirty(mesh, out _) ? 1.5f : 1f);
                bool layoutChanged = DPT_SurfaceVertexSharing.PrepareBrushFaces(mesh, meshTransform, worldCenter, preparedRadius * scaleX);
                if (layoutChanged) _ = DPT_BrushMeshCache.Get(mesh);
                if (reusePreparation)
                {
                    DPT_PaintStrokeCache.RememberPreparation(mesh, meshTransform, localCenter, preparedRadius);
                }
            }
            Vector3[] verts = GetCachedVertices(mesh);
            Vector3[] normals = GetCachedNormals(mesh);
            DPT_PaintStrokeCache.Data paintCache = DPT_PaintStrokeCache.Get(mesh, isContinuous);
            Color32[] colors = paintCache != null ? paintCache.colors : mesh.colors32;
            int[] tris = GetCachedTriangles(mesh);
            int count = verts.Length;
            if (tris == null || tris.Length < 3 || count == 0)
            {
                return;
            }

            if (colors == null || colors.Length != count)
            {
                colors = new Color32[count];
                for (int i = 0; i < count; i++)
                {
                    colors[i] = new Color32(0, 0, 0, 255);
                }
            }

            if (paintCache == null) { s_CachedUV2.Clear(); mesh.GetUVs(2, s_CachedUV2); }
            if (paintCache == null && s_CachedUV2.Count != count)
            {
                s_CachedUV2.Clear();
                for (int i = 0; i < count; i++)
                {
                    s_CachedUV2.Add(new Vector4(1f, -99.0f, 0.0f, 0f));
                }
            }
            List<Vector4> uv2 = paintCache != null ? paintCache.uv2 : s_CachedUV2;

            Matrix4x4 l2w = meshTransform != null ? meshTransform.localToWorldMatrix : Matrix4x4.identity;
            float rawStrength = Mathf.Clamp01(settings.strength);
            float strokeStrength = rawStrength;
            float rawSharpness = settings.blendSharpness;
            float sharpness = Mathf.Clamp01(rawSharpness) * 0.8f;

            float[] vertDeltas = paintCache != null ? paintCache.deltas : GetVertDeltasBuffer(count);
            int hitFlag = 0;

            List<int> brushVertices = GetBrushVertexCandidates(mesh, verts, localCenter, localSqrRad);
            int candidateCount = brushVertices != null ? brushVertices.Count : count;
            if (paintCache != null)
            {
                for (int candidate = 0; candidate < candidateCount; candidate++)
                {
                    paintCache.previous.Add(brushVertices != null ? brushVertices[candidate] : candidate);
                }
            }

            _ = System.Threading.Tasks.Parallel.For(0, candidateCount, candidate =>
            {
                int i = brushVertices != null ? brushVertices[candidate] : candidate;
                if ((verts[i] - localCenter).sqrMagnitude > localSqrRad)
                {
                    return;
                }

                if (!settings.isCaveMode && normals != null && i < normals.Length && normals[i].sqrMagnitude > 0.001f)
                {
                    if (Vector3.Dot(normals[i], localNormal) < -0.2f)
                    {
                        return;
                    }
                }

                float d = CalculateCornerDelta(verts[i], localCenter, localNormal, localRad, strokeStrength, settings.falloffMode, settings.shape, settings.noiseScale, settings.noiseAmount, isHeightfieldSculpt: false, sharpness: rawSharpness);
                vertDeltas[i] = d;
                if (d > 0f)
                {
                    _ = System.Threading.Interlocked.Exchange(ref hitFlag, 1);
                }
            });

            bool anyHit = hitFlag != 0;
            if (!anyHit)
            {
                return;
            }

            for (int candidate = 0; candidate < candidateCount; candidate++)
            {
                int i = brushVertices != null ? brushVertices[candidate] : candidate;
                if (vertDeltas[i] <= 0f)
                {
                    continue;
                }

                if (settings != null && settings.isCaveMode)
                {
                    continue;
                }

                Vector3 diff = verts[i] - localCenter;
                float axialProj = Vector3.Dot(diff, localNormal);
                if (axialProj < -0.5f)
                {
                    Vector3 wPos = l2w.MultiplyPoint3x4(verts[i]);
                    Vector3 wNorm = (normals != null && i < normals.Length && normals[i].sqrMagnitude > 0.001f)
                        ? l2w.MultiplyVector(normals[i]).normalized
                        : hitNormal;

                    Vector3 rayStart = worldCenter + (hitNormal * 0.12f);
                    Vector3 rayEnd = wPos + (wNorm * 0.12f);
                    Vector3 rayDir = rayEnd - rayStart;
                    float rayDist = rayDir.magnitude;
                    if (rayDist > 0.3f)
                    {
                        if (Physics.Raycast(rayStart, rayDir.normalized, out RaycastHit occHit, rayDist - 0.12f))
                        {
                            vertDeltas[i] = 0f;
                        }
                    }
                }
            }

            int defaultTargetID = settings.activeGroundID;
            List<int> brushTriangles = GetBrushTriangleCandidates(mesh, brushVertices);
            int candidateTriangleCount = brushTriangles != null ? brushTriangles.Count : tris.Length / 3;
            bool isMultiBiome =
                settings.enableMultiBiomeBrush &&
                settings.multiBiomeSelection != null &&
                settings.multiBiomeSelection.Count >= 2;
            if (isMultiBiome)
            {
                Color32[] origColorsForVote = (Color32[])colors.Clone();
                Vector4[] origUV2ForVote = uv2.ToArray();
                Dictionary<int, Dictionary<int, float>> vertBiomeVotes = new();

                for (int triangle = 0; triangle < candidateTriangleCount; triangle++)
                {
                    int t = brushTriangles != null ? brushTriangles[triangle] : triangle * 3;
                    int i0 = tris[t];
                    int i1 = tris[t + 1];
                    int i2 = tris[t + 2];

                    float delta0 = vertDeltas[i0];
                    float delta1 = vertDeltas[i1];
                    float delta2 = vertDeltas[i2];

                    bool in0 = delta0 > 0f;
                    bool in1 = delta1 > 0f;
                    bool in2 = delta2 > 0f;
                    if (!in0 && !in1 && !in2)
                    {
                        continue;
                    }

                    Dictionary<int, float> triBiomeWeights = new();
                    HashSet<int> mandatoryBiomes = new();

                    void GatherVertBiomes(int vIdx, bool isInside)
                    {
                        Color32 gc = origColorsForVote[vIdx];
                        Vector4 gu = origUV2ForVote[vIdx];
                        float gw0 = Mathf.Clamp01(gu.x);
                        float gw1 = Mathf.Clamp01(gu.w);
                        float gw2 = Mathf.Clamp01(1f - gw0 - gw1);

                        void AddW(int bID, float w)
                        {
                            if (w < 0.10f)
                            {
                                return;
                            }

                            triBiomeWeights[bID] = triBiomeWeights.GetValueOrDefault(bID, 0f) + w;

                            if (!isInside)
                            {
                                _ = mandatoryBiomes.Add(bID);
                            }
                        }

                        AddW(gc.r, gw0);
                        AddW(gc.g, gw1);
                        AddW(gc.b, gw2);
                    }

                    GatherVertBiomes(i0, in0);
                    GatherVertBiomes(i1, in1);
                    GatherVertBiomes(i2, in2);

                    float maxTriDelta = Mathf.Max(delta0, Mathf.Max(delta1, delta2));

                    Vector3 triCenterLocal = (verts[i0] + verts[i1] + verts[i2]) / 3f;
                    Vector3 triCenterWorld = l2w.MultiplyPoint3x4(triCenterLocal);
                    settings.PickBiomeBlendAtWorldPos(triCenterWorld, out int tbA, out int tbB, out _);

                    List<int> targetBiomes = new() { tbA };
                    if (tbB != tbA)
                    {
                        targetBiomes.Add(tbB);
                    }

                    HashSet<int> selectedBiomes = new();
                    int maxMandatory = Mathf.Max(1, 3 - targetBiomes.Count);
                    foreach (int mb in mandatoryBiomes)
                    {
                        if (selectedBiomes.Count < maxMandatory)
                        {
                            _ = selectedBiomes.Add(mb);
                            _ = triBiomeWeights.Remove(mb);
                        }
                    }

                    List<int> sortedExisting = System.Linq.Enumerable.ToList(
                        System.Linq.Enumerable.Select(
                            System.Linq.Enumerable.OrderByDescending(triBiomeWeights, kv => kv.Value),
                            kv => kv.Key));

                    for (int b = 0; b < targetBiomes.Count && selectedBiomes.Count < 3; b++)
                    {
                        int tb = targetBiomes[b];
                        if (triBiomeWeights.ContainsKey(tb))
                        {
                            _ = selectedBiomes.Add(tb);
                            _ = triBiomeWeights.Remove(tb);
                        }
                    }

                    int substantialCount = 0;
                    for (int s = 0; s < sortedExisting.Count; s++)
                    {
                        float w = triBiomeWeights.GetValueOrDefault(sortedExisting[s], 0f);
                        if (w >= 0.10f)
                        {
                            substantialCount++;
                        }
                    }

                    bool canEvict = selectedBiomes.Count + substantialCount < 3 || maxTriDelta > 0.001f;
                    if (canEvict)
                    {
                        for (int b = 0; b < targetBiomes.Count && selectedBiomes.Count < 3; b++)
                        {
                            int tb = targetBiomes[b];
                            if (!selectedBiomes.Contains(tb))
                            {
                                _ = selectedBiomes.Add(tb);
                                _ = triBiomeWeights.Remove(tb);
                            }
                        }
                    }

                    List<int> sortedRemaining = System.Linq.Enumerable.ToList(
                        System.Linq.Enumerable.Select(
                            System.Linq.Enumerable.OrderByDescending(triBiomeWeights, kv => kv.Value),
                            kv => kv.Key));

                    for (int r = 0; r < sortedRemaining.Count && selectedBiomes.Count < 3; r++)
                    {
                        _ = selectedBiomes.Add(sortedRemaining[r]);
                    }

                    int[] fallbackIDs = new int[]
                    {
                        origColorsForVote[i0].r, origColorsForVote[i0].g, origColorsForVote[i0].b,
                        origColorsForVote[i1].r, origColorsForVote[i1].g, origColorsForVote[i1].b,
                        origColorsForVote[i2].r, origColorsForVote[i2].g, origColorsForVote[i2].b,
                        0
                    };
                    for (int f = 0; f < fallbackIDs.Length && selectedBiomes.Count < 3; f++)
                    {
                        _ = selectedBiomes.Add(fallbackIDs[f]);
                    }

                    List<int> chosenList = new(selectedBiomes);
                    while (chosenList.Count < 3)
                    {
                        chosenList.Add(0);
                    }
                    chosenList.Sort();

                    void Vote(int vIdx)
                    {
                        if (!vertBiomeVotes.TryGetValue(vIdx, out Dictionary<int, float> vMap))
                        {
                            vMap = new();
                            vertBiomeVotes[vIdx] = vMap;
                        }
                        for (int c2 = 0; c2 < 3; c2++)
                        {
                            int bid = chosenList[c2];
                            vMap[bid] = vMap.GetValueOrDefault(bid, 0f) + 1f;
                        }
                    }
                    Vote(i0);
                    Vote(i1);
                    Vote(i2);
                }

                foreach (KeyValuePair<int, Dictionary<int, float>> kvp in vertBiomeVotes)
                {
                    int idx = kvp.Key;
                    Dictionary<int, float> vMap = kvp.Value;

                    List<int> topBiomes = System.Linq.Enumerable.ToList(
                        System.Linq.Enumerable.Select(
                            System.Linq.Enumerable.OrderByDescending(vMap, p => p.Value),
                            p => p.Key));

                    List<int> top3 = new();
                    for (int s = 0; s < topBiomes.Count && top3.Count < 3; s++)
                    {
                        top3.Add(topBiomes[s]);
                    }

                    Color32 oldC = origColorsForVote[idx];
                    int[] assignedSlots = new int[] { -1, -1, -1 };
                    List<int> unplacedBiomes = new(top3);
                    if (unplacedBiomes.Contains(oldC.r)) { assignedSlots[0] = oldC.r; _ = unplacedBiomes.Remove(oldC.r); }
                    if (unplacedBiomes.Contains(oldC.g)) { assignedSlots[1] = oldC.g; _ = unplacedBiomes.Remove(oldC.g); }
                    if (unplacedBiomes.Contains(oldC.b)) { assignedSlots[2] = oldC.b; _ = unplacedBiomes.Remove(oldC.b); }
                    for (int slot = 0; slot < 3; slot++)
                    {
                        if (assignedSlots[slot] == -1 && unplacedBiomes.Count > 0)
                        {
                            assignedSlots[slot] = unplacedBiomes[0];
                            unplacedBiomes.RemoveAt(0);
                        }
                    }
                    for (int slot = 0; slot < 3; slot++)
                    {
                        if (assignedSlots[slot] == -1)
                        {
                            assignedSlots[slot] = assignedSlots[0] != -1 ? assignedSlots[0] : 0;
                        }
                    }

                    int newId0 = assignedSlots[0];
                    int newId1 = assignedSlots[1];
                    int newId2 = assignedSlots[2];
                    Vector4 oldU = origUV2ForVote[idx];
                    float ow0 = Mathf.Clamp01(oldU.x);
                    float ow1 = Mathf.Clamp01(oldU.w);
                    float ow2 = Mathf.Clamp01(1f - ow0 - ow1);

                    float nw0 = 0f, nw1 = 0f, nw2 = 0f;
                    if (oldC.r == newId0) { nw0 += ow0; } else if (oldC.r == newId1) { nw1 += ow0; } else if (oldC.r == newId2) { nw2 += ow0; }
                    if (oldC.g == newId0) { nw0 += ow1; } else if (oldC.g == newId1) { nw1 += ow1; } else if (oldC.g == newId2) { nw2 += ow1; }
                    if (oldC.b == newId0) { nw0 += ow2; } else if (oldC.b == newId1) { nw1 += ow2; } else if (oldC.b == newId2) { nw2 += ow2; }

                    float voteSum = nw0 + nw1 + nw2;
                    if (voteSum > 0.0001f) { nw0 /= voteSum; nw1 /= voteSum; } else { nw0 = 1f; nw1 = 0f; }

                    BiomePreset vgp0 = library != null ? library.GetBiomeByID(newId0) : null;
                    BiomePreset vgp1 = library != null ? library.GetBiomeByID(newId1) : null;
                    BiomePreset vgp2 = library != null ? library.GetBiomeByID(newId2) : null;
                    float vem0 = vgp0 != null ? vgp0.emissiveIntensity : 0f;
                    float vem1 = vgp1 != null ? vgp1.emissiveIntensity : 0f;
                    float vem2 = vgp2 != null ? vgp2.emissiveIntensity : 0f;
                    float vTotalEm = (vem0 * nw0) + (vem1 * nw1) + (vem2 * (1f - nw0 - nw1));
                    int vExistingZone = (oldC.a & 1) != 0 ? ((oldC.a >> 1) & 7) : 1;
                    bool vIsPulse = (vgp0 != null && vgp0.enablePulse && nw0 > 0.35f) ||
                                     (vgp1 != null && vgp1.enablePulse && nw1 > 0.35f) ||
                                     (vgp2 != null && vgp2.enablePulse && (1f - nw0 - nw1) > 0.35f);
                    int vFinalZone = vIsPulse ? 0 : (vExistingZone == 0 ? 1 : vExistingZone);
                    byte vAlpha = DPT_SurfaceMeshProcessor.GetPackedVertexAlpha(true, vTotalEm, vFinalZone);

                    colors[idx] = new Color32((byte)newId0, (byte)newId1, (byte)newId2, vAlpha);
                    uv2[idx] = new Vector4(nw0, oldU.y, oldU.z, nw1);
                }
            }

            for (int candidate = 0; candidate < candidateCount; candidate++)
            {
                int i = brushVertices != null ? brushVertices[candidate] : candidate;
                float delta = vertDeltas[i];
                if (delta <= 0f)
                {
                    continue;
                }

                Vector3 v = verts[i];

                Color32 c = colors[i];
                int id0 = c.r;
                int id1 = c.g;
                int id2 = c.b;

                Vector4 uv = uv2[i];
                float w0 = Mathf.Clamp01(uv.x);
                float w1 = Mathf.Clamp01(uv.w);
                float w2 = Mathf.Clamp01(1f - w0 - w1);

                float t = Mathf.Clamp01(delta);

                if (isMultiBiome)
                {
                    Vector3 wPos = l2w.MultiplyPoint3x4(v);
                    settings.PickBiomeBlendAtWorldPos(wPos, out int bA, out int bB, out float tw);
                    tw = Mathf.Clamp01(tw);

                    if (bA < 0)
                    {
                        bA = defaultTargetID;
                    }

                    if (bB < 0)
                    {
                        bB = bA;
                    }

                    float targetW0 = id0 == bA ? (1f - tw) : (id0 == bB ? tw : 0f);
                    float targetW1 = id1 == bA ? (1f - tw) : (id1 == bB ? tw : 0f);
                    float targetW2 = id2 == bA ? (1f - tw) : (id2 == bB ? tw : 0f);

                    w0 = Mathf.Lerp(w0, targetW0, t);
                    w1 = Mathf.Lerp(w1, targetW1, t);
                    w2 = Mathf.Lerp(w2, targetW2, t);
                }
                else
                {
                    int slot = (id0 == defaultTargetID) ? 0 : (id1 == defaultTargetID ? 1 : (id2 == defaultTargetID ? 2 : -1));
                    if (slot == -1)
                    {
                        if (w0 <= w1 && w0 <= w2) { id0 = defaultTargetID; w0 = 0f; slot = 0; }
                        else if (w1 <= w0 && w1 <= w2) { id1 = defaultTargetID; w1 = 0f; slot = 1; }
                        else { id2 = defaultTargetID; w2 = 0f; slot = 2; }
                    }

                    if (slot != -1)
                    {
                        float currentW = slot == 0 ? w0 : (slot == 1 ? w1 : w2);
                        float targetW = Mathf.Clamp01(delta);
                        if (targetW > currentW)
                        {
                            float newW = targetW;

                            float remainingTarget = Mathf.Max(0.0001f, 1.0f - newW);
                            float otherSum = (slot == 0 ? 0f : w0) + (slot == 1 ? 0f : w1) + (slot == 2 ? 0f : w2);

                            if (otherSum > 0.0001f)
                            {
                                if (slot == 0)
                                {
                                    w0 = newW;
                                    w1 = w1 / otherSum * remainingTarget;
                                    w2 = w2 / otherSum * remainingTarget;
                                }
                                else if (slot == 1)
                                {
                                    w1 = newW;
                                    w0 = w0 / otherSum * remainingTarget;
                                    w2 = w2 / otherSum * remainingTarget;
                                }
                                else
                                {
                                    w2 = newW;
                                    w0 = w0 / otherSum * remainingTarget;
                                    w1 = w1 / otherSum * remainingTarget;
                                }
                            }
                            else
                            {
                                if (slot == 0) { w0 = newW; w1 = remainingTarget; w2 = 0f; }
                                else if (slot == 1) { w1 = newW; w0 = remainingTarget; w2 = 0f; }
                                else { w2 = newW; w0 = remainingTarget; w1 = 0f; }
                            }
                        }
                    }
                }

                float sum = w0 + w1 + w2;
                if (sum > 0.0001f)
                {
                    w0 /= sum;
                    w1 /= sum;
                    w2 /= sum;
                }
                else
                {
                    w0 = 1f; w1 = 0f; w2 = 0f;
                }

                float wipeThresh = Mathf.Min(0.005f + (Mathf.Clamp01(rawSharpness) * 0.05f), rawStrength * 0.25f);
                if (w0 < wipeThresh)
                {
                    float rem = w0; w0 = 0f; if (w1 >= w2)
                    {
                        w1 += rem;
                    }
                    else
                    {
                        w2 += rem;
                    }
                }
                if (w1 < wipeThresh)
                {
                    float rem = w1; w1 = 0f; if (w0 >= w2)
                    {
                        w0 += rem;
                    }
                    else
                    {
                        w2 += rem;
                    }
                }
                if (w2 < wipeThresh)
                {
                    float rem = w2; w2 = 0f; if (w0 >= w1)
                    {
                        w0 += rem;
                    }
                    else
                    {
                        w1 += rem;
                    }
                }

                float finalSum = w0 + w1 + w2;
                if (finalSum > 0.0001f) { w0 /= finalSum; w1 /= finalSum; w2 /= finalSum; }
                else { w0 = 1f; w1 = 0f; w2 = 0f; }

                CompactZeroWeightSlots(ref id0, ref id1, ref id2, ref w0, ref w1, ref w2);

                BiomePreset gp0 = library != null ? library.GetBiomeByID(id0) : null;
                BiomePreset gp1 = library != null ? library.GetBiomeByID(id1) : null;
                BiomePreset gp2 = library != null ? library.GetBiomeByID(id2) : null;
                float em0 = gp0 != null ? gp0.emissiveIntensity : 0f;
                float em1 = gp1 != null ? gp1.emissiveIntensity : 0f;
                float em2 = gp2 != null ? gp2.emissiveIntensity : 0f;
                float totalEm = (em0 * w0) + (em1 * w1) + (em2 * w2);
                int existingZone = (c.a & 1) != 0 ? ((c.a >> 1) & 7) : 1;
                bool isPulse = (gp0 != null && gp0.enablePulse && w0 > 0.35f) ||
                               (gp1 != null && gp1.enablePulse && w1 > 0.35f) ||
                               (gp2 != null && gp2.enablePulse && w2 > 0.35f);
                int finalZone = isPulse ? 0 : (existingZone == 0 ? 1 : existingZone);
                byte alpha = DPT_SurfaceMeshProcessor.GetPackedVertexAlpha(true, totalEm, finalZone);

                colors[i] = new Color32((byte)id0, (byte)id1, (byte)id2, alpha);
                uv2[i] = new Vector4(w0, -99.0f, sharpness, w1);
            }

            for (int triangle = 0; triangle < candidateTriangleCount; triangle++)
            {
                int t = brushTriangles != null ? brushTriangles[triangle] : triangle * 3;
                int i0 = tris[t];
                int i1 = tris[t + 1];
                int i2 = tris[t + 2];

                if (vertDeltas[i0] <= 0f && vertDeltas[i1] <= 0f && vertDeltas[i2] <= 0f)
                {
                    continue;
                }

                Color32 c0 = colors[i0], c1 = colors[i1], c2 = colors[i2];
                bool sameIDs = c0.r == c1.r && c0.g == c1.g && c0.b == c1.b &&
                               c0.r == c2.r && c0.g == c2.g && c0.b == c2.b;
                if (!sameIDs)
                {
                    HarmonizeTriangleBiomeSlots(i0, i1, i2, colors, uv2, library);
                }
            }

            HashSet<int> changedPaint = new();
            if (brushVertices != null)
            {
                changedPaint.UnionWith(brushVertices);
            }

            if (brushTriangles != null)
            {
                foreach (int t in brushTriangles) { _ = changedPaint.Add(tris[t]); _ = changedPaint.Add(tris[t + 1]); _ = changedPaint.Add(tris[t + 2]); }
            }

            if (paintCache == null || brushTriangles == null || !paintCache.Upload(mesh, changedPaint))
            { mesh.colors32 = colors; mesh.SetUVs(2, uv2); }

            if (!isContinuous && (!DPT_PaintStrokeCache.IsActive || !allowPreparationMargin))
            {
                _ = DPT_SurfaceVertexSharing.CompactMesh(mesh, meshTransform);
                mesh.UploadMeshData(false);
            }

            EditorUtility.SetDirty(mesh);
        }

        public static void InitializeOrConvertMeshToDirectMode(Mesh mesh, DPT_BiomeLibrary library, int defaultBiomeID = 0)
        {
            using DPT_BiomeLibrary.BiomeQueryScope biomeQuery = library != null ? library.BeginBiomeQuery(SurfacePipelineMode.DirectVertexColor) : null;
            if (mesh == null || library == null)
            {
                return;
            }

            int count = mesh.vertexCount;
            if (count == 0)
            {
                return;
            }

            BiomePreset defaultPreset = library.GetBiomeByID(defaultBiomeID, SurfacePipelineMode.DirectVertexColor);
            if (defaultPreset == null)
            {
                return;
            }

            Color baseCol = defaultPreset.directBaseColor;
            int packedBit = 1;
            int zoneVal = defaultPreset.zoneID > 0 ? Mathf.Clamp(defaultPreset.zoneID, 1, 7) : 1;
            int emissive4bit = Mathf.Clamp(Mathf.RoundToInt(Mathf.Pow(Mathf.Clamp01(defaultPreset.emissiveIntensity), 1.0f / 1.2f) * 15f), 0, 15);
            emissive4bit = 15 - emissive4bit;
            byte activeAlpha = (byte)(packedBit | ((zoneVal & 7) << 1) | ((emissive4bit & 15) << 4));
            Color32 defaultColor = new(
                (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.r * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.g * 255f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.b * 255f), 0, 255),
                activeAlpha
            );

            float activeAO = Mathf.Clamp01(defaultPreset.ambientOcclusion);
            float activeFeatureID = defaultPreset.featureID;
            Vector4 defaultUV2 = new(activeAO, activeFeatureID, 0f, 0f);

            float activeMetallic = Mathf.Clamp01(defaultPreset.metallic);
            float activeScaleInt = Mathf.Floor(defaultPreset.tilingScale * 10f);
            float activeRoughness = Mathf.Clamp(defaultPreset.roughness, 0f, 0.999f);
            float activeMRPacked = activeScaleInt + activeRoughness;
            Vector4 defaultUV3 = new(activeMetallic, activeMRPacked, 0f, 0f);

            Color32[] colors = new Color32[count];
            List<Vector4> uv2 = new(count);
            List<Vector4> uv3 = new(count);

            for (int i = 0; i < count; i++)
            {
                colors[i] = defaultColor;
                uv2.Add(defaultUV2);
                uv3.Add(defaultUV3);
            }

            mesh.colors32 = colors;
            mesh.SetUVs(2, uv2);
            mesh.SetUVs(3, uv3);
            mesh.UploadMeshData(false);
            EditorUtility.SetDirty(mesh);
        }

        public static void InitializeOrConvertMeshToTerrainAtlasMode(Mesh mesh)
        {
            if (mesh == null)
            {
                return;
            }

            int count = mesh.vertexCount;
            if (count == 0)
            {
                return;
            }

            int[] tris = mesh.triangles;
            Color32[] cols = new Color32[count];
            Vector4[] uv2 = new Vector4[count];

            byte defaultAlpha = DPT_SurfaceMeshProcessor.GetPackedVertexAlpha(true, 0f, 1);
            for (int i = 0; i < count; i++)
            {
                cols[i] = new Color32(0, 0, 0, defaultAlpha);
            }

            if (tris != null)
            {
                for (int t = 0; t < tris.Length; t += 3)
                {
                    uv2[tris[t]] = new Vector4(1f, -99.0f, 0.0f, 0f);
                    uv2[tris[t + 1]] = new Vector4(0f, -99.0f, 0.0f, 1f);
                    uv2[tris[t + 2]] = new Vector4(0f, -99.0f, 0.0f, 0f);
                }
            }

            mesh.colors32 = cols;
            mesh.SetUVs(2, uv2);
            mesh.SetUVs(3, (List<Vector4>)null);
            mesh.UploadMeshData(false);
            EditorUtility.SetDirty(mesh);
        }

        public static void PaintDirectVertexColorsImmediate(
           Vector3 worldCenter,
           Vector3 hitNormal,
           Transform meshTransform,
           Mesh mesh,
           GroundBrushSettings settings,
           DPT_BiomeLibrary library,
           bool isContinuous = false)
        {
            using DPT_EditingMaskUtility.PaintProtection editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint(mesh, meshTransform);
            DPT_EditingMaskUtility.PreparePaint(mesh, meshTransform);
            DPT_PaintStrokeCache.Invalidate();
            using DPT_BiomeLibrary.BiomeQueryScope biomeQuery = library != null ? library.BeginBiomeQuery(SurfacePipelineMode.DirectVertexColor) : null;
            if (mesh == null || library == null)
            {
                return;
            }

            Vector3[] verts = GetCachedVertices(mesh);
            Vector3[] normals = GetCachedNormals(mesh);
            Color32[] colors = mesh.colors32;
            int[] tris = mesh.triangles;
            int count = verts.Length;
            if (tris == null || tris.Length < 3 || count == 0)
            {
                return;
            }

            List<Vector4> uv2 = new();
            mesh.GetUVs(2, uv2);
            bool isUninitialized = uv2 == null || uv2.Count != count || (uv2.Count > 0 && Mathf.Abs(uv2[0].y - (-99.0f)) < 0.5f);
            if (isUninitialized)
            {
                InitializeOrConvertMeshToDirectMode(mesh, library, 0);
                colors = mesh.colors32;
                uv2.Clear();
                mesh.GetUVs(2, uv2);
            }

            if (colors == null || colors.Length != count)
            {
                byte clearAlpha = DPT_SurfaceMeshProcessor.GetPackedVertexAlpha(true, 0f, 1);
                colors = new Color32[count];
                for (int i = 0; i < count; i++)
                {
                    colors[i] = new Color32(0, 0, 0, clearAlpha);
                }
            }

            List<Vector4> uv3 = new();
            mesh.GetUVs(3, uv3);
            if (uv3 == null || uv3.Count != count)
            {
                uv3 = new List<Vector4>(new Vector4[count]);
                for (int i = 0; i < count; i++)
                {
                    uv3[i] = new Vector4(0f, 0.8f, 0f, 0f);
                }
            }


            BiomePreset activePreset = library.GetBiomeByID(settings.activeGroundID, SurfacePipelineMode.DirectVertexColor);
            if (activePreset == null)
            {
                return;
            }

            Vector3 localCenter = meshTransform != null ? meshTransform.InverseTransformPoint(worldCenter) : worldCenter;
            Vector3 localNormal = meshTransform != null ? meshTransform.InverseTransformDirection(hitNormal).normalized : hitNormal;

            float scaleX = meshTransform != null ? Mathf.Max(0.0001f, meshTransform.lossyScale.x) : 1f;
            float localRad = settings.radius / scaleX;
            float rawStrength = Mathf.Clamp01(settings.strength);
            float strokeStrength = Mathf.Pow(rawStrength, 1.3f) * (isContinuous ? 0.6f : 1.0f);
            Color activeColor = activePreset.directBaseColor;
            int packedBit = 1;
            int zoneVal = Mathf.Clamp(activePreset.zoneID, 0, 7);
            int emissive4bit = Mathf.Clamp(Mathf.RoundToInt(Mathf.Pow(Mathf.Clamp01(activePreset.emissiveIntensity), 1.0f / 1.2f) * 15f), 0, 15);
            emissive4bit = 15 - emissive4bit;
            byte activeAlpha = (byte)(packedBit | ((zoneVal & 7) << 1) | ((emissive4bit & 15) << 4));
            float activeMetallic = Mathf.Clamp01(activePreset.metallic);
            float activeScaleInt = Mathf.Floor(activePreset.tilingScale * 10f);
            float activeRoughness = Mathf.Clamp(activePreset.roughness, 0f, 0.999f);
            float activeMRPacked = activeScaleInt + activeRoughness;
            float activeAO = Mathf.Clamp01(activePreset.ambientOcclusion);
            float activeBaseFeatureID = activePreset.featureID;

            float[] vertexDeltas = new float[count];

            float filterRad = localRad;
            if (settings != null && (settings.shape == BrushShape.Square || settings.shape == BrushShape.Diamond))
            {
                filterRad = localRad * 1.5f;
            }
            else if (settings != null && settings.shape == BrushShape.NoiseJitter)
            {
                filterRad = localRad * 1.35f;
            }

            float localSqrRad = filterRad * filterRad;

            List<int> brushVertices = GetBrushVertexCandidates(mesh, verts, localCenter, localSqrRad);
            int candidateCount = brushVertices != null ? brushVertices.Count : count;
            _ = System.Threading.Tasks.Parallel.For(0, candidateCount, candidate =>
            {
                int i = brushVertices != null ? brushVertices[candidate] : candidate;
                Vector3 diff = verts[i] - localCenter;
                if (diff.sqrMagnitude > localSqrRad)
                {
                    vertexDeltas[i] = 0f;
                    return;
                }

                if (normals != null && i < normals.Length && normals[i].sqrMagnitude > 0.001f)
                {
                    if (Vector3.Dot(normals[i], localNormal) < -0.65f)
                    {
                        return;
                    }
                }

                float delta = CalculateCornerDelta(verts[i], localCenter, localNormal, localRad, strokeStrength, settings.falloffMode, settings.shape, settings.noiseScale, settings.noiseAmount, isHeightfieldSculpt: false, sharpness: 0f);
                vertexDeltas[i] = delta;
                if (delta <= 0f)
                {
                    return;
                }

                float t = Mathf.Clamp01(delta);
                Color32 currC = colors[i];
                Color currCol = new(currC.r / 255f, currC.g / 255f, currC.b / 255f);
                Color blendedCol = Color.Lerp(currCol, activeColor, t);
                colors[i] = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(blendedCol.r * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(blendedCol.g * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(blendedCol.b * 255f), 0, 255),
                    activeAlpha
                );
                Vector4 currUV3 = uv3[i];
                float newMetallic = Mathf.Lerp(currUV3.x, activeMetallic, t);
                float newMRPacked = Mathf.Lerp(currUV3.y, activeMRPacked, t);
                uv3[i] = new Vector4(newMetallic, newMRPacked, 0f, 0f);
                Vector4 currUV2 = uv2[i];
                float newAO = Mathf.Lerp(currUV2.x, activeAO, t);
                uv2[i] = new Vector4(newAO, currUV2.y, 0f, 0f);
            });

            for (int candidate = 0; candidate < candidateCount; candidate++)
            {
                int i = brushVertices != null ? brushVertices[candidate] : candidate;
                if (vertexDeltas[i] <= 0f)
                {
                    continue;
                }

                if (settings != null && settings.isCaveMode)
                {
                    continue;
                }

                Vector3 diff = verts[i] - localCenter;
                float axialProj = Vector3.Dot(diff, localNormal);
                if (axialProj < -0.5f)
                {
                    Vector3 wPos = meshTransform != null ? meshTransform.TransformPoint(verts[i]) : verts[i];
                    Vector3 wNorm = (normals != null && i < normals.Length && normals[i].sqrMagnitude > 0.001f)
                        ? (meshTransform != null ? meshTransform.TransformDirection(normals[i]).normalized : normals[i])
                        : hitNormal;

                    Vector3 rayStart = worldCenter + (hitNormal * 0.12f);
                    Vector3 rayEnd = wPos + (wNorm * 0.12f);
                    Vector3 rayDir = rayEnd - rayStart;
                    float rayDist = rayDir.magnitude;
                    if (rayDist > 0.3f)
                    {
                        if (Physics.Raycast(rayStart, rayDir.normalized, out RaycastHit occHit, rayDist - 0.12f))
                        {
                            vertexDeltas[i] = 0f;
                        }
                    }
                }
            }

            int triCount = tris.Length;
            for (int tri = 0; tri < triCount; tri += 3)
            {
                int i0 = tris[tri];
                int i1 = tris[tri + 1];
                int i2 = tris[tri + 2];

                float d0 = vertexDeltas[i0];
                float d1 = vertexDeltas[i1];
                float d2 = vertexDeltas[i2];
                float maxD = Mathf.Max(d0, Mathf.Max(d1, d2));
                float avgD = (d0 + d1 + d2) / 3f;

                if (maxD >= 0.2f || avgD >= 0.1f)
                {
                    float baseID = activeBaseFeatureID;

                    float ComputeBlendID(float vertDelta)
                    {
                        if (!activePreset.enableBoundaryBlend)
                        {
                            return baseID;
                        }

                        float blendW = Mathf.Clamp01((1.0f - Mathf.Clamp01(vertDelta)) * settings.boundaryBlendWidth);
                        return baseID - (blendW * 0.49f);
                    }

                    uv2[i0] = new Vector4(uv2[i0].x, ComputeBlendID(d0), 0f, 0f);
                    uv2[i1] = new Vector4(uv2[i1].x, ComputeBlendID(d1), 0f, 0f);
                    uv2[i2] = new Vector4(uv2[i2].x, ComputeBlendID(d2), 0f, 0f);
                }
                else
                {
                    float baseID = Mathf.Round(uv2[i0].y);
                    if (baseID < 0f)
                    {
                        baseID = activeBaseFeatureID;
                    }

                    bool touchesBoundary = d0 > 0.01f || d1 > 0.01f || d2 > 0.01f;
                    if (touchesBoundary && activePreset.enableBoundaryBlend)
                    {
                        float ComputeUntouchedBlendID(float vertDelta)
                        {
                            float blendW = Mathf.Clamp01(vertDelta * 2f * settings.boundaryBlendWidth);
                            return baseID - (blendW * 0.49f);
                        }
                        uv2[i0] = new Vector4(uv2[i0].x, ComputeUntouchedBlendID(d0), 0f, 0f);
                        uv2[i1] = new Vector4(uv2[i1].x, ComputeUntouchedBlendID(d1), 0f, 0f);
                        uv2[i2] = new Vector4(uv2[i2].x, ComputeUntouchedBlendID(d2), 0f, 0f);
                    }
                    else
                    {
                        uv2[i0] = new Vector4(uv2[i0].x, baseID, 0f, 0f);
                        uv2[i1] = new Vector4(uv2[i1].x, baseID, 0f, 0f);
                        uv2[i2] = new Vector4(uv2[i2].x, baseID, 0f, 0f);
                    }
                }
            }

            mesh.colors32 = colors;
            mesh.SetUVs(2, uv2);
            mesh.SetUVs(3, uv3);
            if (!isContinuous)
            {
                _ = DPT_SurfaceVertexSharing.CompactMesh(mesh, meshTransform);
                mesh.UploadMeshData(false);
            }

            EditorUtility.SetDirty(mesh);
        }

        public static float CalculateCornerDelta(
                            Vector3 localVert,
                            Vector3 localCenter,
                            Vector3 localNormal,
                            float localRad,
                            float strength,
                            BrushFalloffMode falloffMode,
                            BrushShape shape = BrushShape.Circle,
                            float noiseScale = 3f,
                            float noiseAmount = 0.45f,
                            bool isHeightfieldSculpt = false,
                            float sharpness = -1f,
                            bool isCaveMode = false)
        {
            Vector3 diff = localVert - localCenter;
            float r = Mathf.Max(0.001f, localRad);
            bool isSurfacePaint = sharpness >= 0f;
            float s = Mathf.Clamp01(isSurfacePaint ? sharpness : 0f);
            float innerR = isSurfacePaint ? s : 0f;
            float edgeFalloff = isSurfacePaint ? Mathf.Lerp(0.3f, 1.0f, s) : 0f;

            if (isHeightfieldSculpt)
            {
                float dx = diff.x;
                float dz = diff.z;
                float normDist;
                switch (shape)
                {
                    case BrushShape.Square:
                        normDist = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz)) / r;
                        break;
                    case BrushShape.Diamond:
                        normDist = (Mathf.Abs(dx) + Mathf.Abs(dz)) / (r * 1.3f);
                        break;
                    case BrushShape.NoiseJitter:
                        float p = Mathf.PerlinNoise((localVert.x * noiseScale) + 123.4f, (localVert.z * noiseScale) + 567.8f);
                        float jitter = 1.0f + (((p * 2.0f) - 1.0f) * noiseAmount);
                        normDist = Mathf.Sqrt((dx * dx) + (dz * dz)) / (r * Mathf.Max(0.1f, jitter));
                        break;
                    case BrushShape.Circle:
                    default:
                        normDist = Mathf.Sqrt((dx * dx) + (dz * dz)) / r;
                        break;
                }

                if (normDist > 1.0f)
                {
                    return 0f;
                }

                float falloffT;
                if (normDist <= innerR)
                {
                    falloffT = 1.0f;
                }
                else
                {
                    float t = (normDist - innerR) / Mathf.Max(0.0001f, 1.0f - innerR);
                    if (falloffMode == BrushFalloffMode.Hard)
                    {
                        falloffT = 1.0f;
                    }
                    else if (falloffMode == BrushFalloffMode.Linear)
                    {
                        falloffT = Mathf.Lerp(1.0f, edgeFalloff, t);
                    }
                    else
                    {
                        float curve = isSurfacePaint
                            ? Mathf.Pow(1.0f - t, 1.35f)
                            : (0.5f * (1.0f + Mathf.Cos(t * Mathf.PI)));
                        falloffT = Mathf.Lerp(edgeFalloff, 1.0f, curve);
                    }
                }

                return falloffT * strength;
            }

            float axialProjection = Vector3.Dot(diff, localNormal);
            float axialDist = Mathf.Abs(axialProjection);

            Vector3 proj = diff - (axialProjection * localNormal);
            float pDist = proj.magnitude;
            float maxPenetrationDepth = isCaveMode
                ? r * 1.5f
                : (isSurfacePaint ? Mathf.Max(r * 0.65f, (pDist * 0.85f) + 0.5f) : (r * 0.75f));

            if (axialProjection < -maxPenetrationDepth || axialProjection > (isCaveMode ? r * 1.5f : r))
            {
                return 0f;
            }

            Vector3 tangent = Mathf.Abs(localNormal.y) < 0.9f
                ? Vector3.Cross(localNormal, Vector3.up).normalized
                : Vector3.Cross(localNormal, Vector3.right).normalized;
            Vector3 bitangent = Vector3.Cross(localNormal, tangent).normalized;

            float pDx = Vector3.Dot(proj, tangent);
            float pDy = Vector3.Dot(proj, bitangent);

            float sNormDist;
            switch (shape)
            {
                case BrushShape.Square:
                    sNormDist = Mathf.Max(Mathf.Abs(pDx), Mathf.Abs(pDy)) / r;
                    break;
                case BrushShape.Diamond:
                    sNormDist = (Mathf.Abs(pDx) + Mathf.Abs(pDy)) / (r * 1.3f);
                    break;
                case BrushShape.NoiseJitter:
                    float p = Mathf.PerlinNoise((localVert.x * noiseScale) + 123.4f, (localVert.z * noiseScale) + 567.8f);
                    float jitter = 1.0f + (((p * 2.0f) - 1.0f) * noiseAmount);
                    sNormDist = proj.magnitude / (r * Mathf.Max(0.1f, jitter));
                    break;
                case BrushShape.Circle:
                default:
                    sNormDist = proj.magnitude / r;
                    break;
            }

            if (sNormDist > 1.00f)
            {
                return 0f;
            }

            if (isCaveMode)
            {
                float radialVolDist = diff.magnitude / r;
                if (radialVolDist > 1.25f)
                {
                    return 0f;
                }

                float volFalloff = falloffMode switch
                {
                    BrushFalloffMode.Hard => 1.0f,
                    BrushFalloffMode.Linear => Mathf.Clamp01(1.0f - (radialVolDist / 1.25f)),
                    _ => Mathf.SmoothStep(1.0f, 0.0f, radialVolDist / 1.25f)
                };
                return volFalloff * strength;
            }

            float sFalloffT;
            if (sNormDist <= innerR)
            {
                sFalloffT = 1.0f;
            }
            else
            {
                float t = (sNormDist - innerR) / Mathf.Max(0.0001f, 1.0f - innerR);
                if (falloffMode == BrushFalloffMode.Hard)
                {
                    sFalloffT = 1.0f;
                }
                else if (falloffMode == BrushFalloffMode.Linear)
                {
                    sFalloffT = Mathf.Lerp(1.0f, edgeFalloff, t);
                }
                else
                {
                    float curve = isSurfacePaint
                        ? Mathf.Pow(1.0f - t, 1.35f)
                        : (0.5f * (1.0f + Mathf.Cos(t * Mathf.PI)));
                    sFalloffT = Mathf.Lerp(edgeFalloff, 1.0f, curve);
                }
            }

            float axialDeadzone = r * 0.5f;
            float axialFalloff = axialDist <= axialDeadzone
                ? 1.0f
                : Mathf.SmoothStep(1.0f, 0.0f, (axialDist - axialDeadzone) / Mathf.Max(0.0001f, r - axialDeadzone));

            return sFalloffT * strength * axialFalloff;
        }
        public static bool RaycastMeshWorld(Ray worldRay, Mesh mesh, Transform trans, out Vector3 hitWorldPos, out Vector3 hitWorldNormal, out int hitTriIdx)
        {
            hitWorldPos = Vector3.zero;
            hitWorldNormal = Vector3.up;
            hitTriIdx = -1;
            if (mesh == null)
            {
                return false;
            }

            Matrix4x4 w2l = trans != null ? trans.worldToLocalMatrix : Matrix4x4.identity;
            Matrix4x4 l2w = trans != null ? trans.localToWorldMatrix : Matrix4x4.identity;

            Ray localRay = new(w2l.MultiplyPoint3x4(worldRay.origin), w2l.MultiplyVector(worldRay.direction).normalized);

            DPT_MeshQueryCache.Data query = DPT_MeshQueryCache.Get(mesh);
            if (query == null)
            {
                _raycastVerts.Clear(); _raycastNorms.Clear(); _raycastTris.Clear();
                mesh.GetVertices(_raycastVerts); mesh.GetNormals(_raycastNorms); mesh.GetTriangles(_raycastTris, 0);
            }
            IList<Vector3> rayVerts = query != null ? query.vertices : _raycastVerts;
            IList<Vector3> rayNorms = query != null ? query.normals : _raycastNorms;
            IList<int> rayTris = query != null ? query.triangles : _raycastTris;
            List<int> candidates = query?.Query(localRay);
            float bestDist = float.MaxValue;
            int bestTriIdx = -1;
            float bestU = 0f, bestV = 0f;
            int count = candidates != null ? candidates.Count : rayTris.Count / 3;
            for (int candidate = 0; candidate < count; candidate++)
            {
                int i = candidates != null ? candidates[candidate] : candidate * 3;
                if (IntersectRayTriangle(localRay, rayVerts[rayTris[i]], rayVerts[rayTris[i + 1]], rayVerts[rayTris[i + 2]], out float d, out float u, out float v) && d < bestDist)
                { bestDist = d; bestTriIdx = i / 3; bestU = u; bestV = v; }
            }

            if (bestTriIdx != -1)
            {
                hitTriIdx = bestTriIdx;
                int baseIdx = bestTriIdx * 3;
                Vector3 localHit = localRay.origin + (localRay.direction * bestDist);
                hitWorldPos = l2w.MultiplyPoint3x4(localHit);

                if (rayNorms.Count == rayVerts.Count)
                {
                    Vector3 n0 = rayNorms[rayTris[baseIdx]];
                    Vector3 n1 = rayNorms[rayTris[baseIdx + 1]];
                    Vector3 n2 = rayNorms[rayTris[baseIdx + 2]];
                    Vector3 localNorm = (((1f - bestU - bestV) * n0) + (bestU * n1) + (bestV * n2)).normalized;
                    hitWorldNormal = l2w.MultiplyVector(localNorm).normalized;
                }
                else
                {
                    Vector3 v0 = rayVerts[rayTris[baseIdx]];
                    Vector3 v1 = rayVerts[rayTris[baseIdx + 1]];
                    Vector3 v2 = rayVerts[rayTris[baseIdx + 2]];
                    Vector3 faceNorm = Vector3.Cross(v1 - v0, v2 - v0).normalized;
                    hitWorldNormal = l2w.MultiplyVector(faceNorm).normalized;
                }

                return true;
            }

            return false;
        }

        private static bool IntersectRayTriangle(Ray ray, Vector3 v0, Vector3 v1, Vector3 v2, out float distance, out float u, out float v)
        {
            distance = 0f;
            u = 0f;
            v = 0f;
            Vector3 edge1 = v1 - v0;
            Vector3 edge2 = v2 - v0;
            Vector3 h = Vector3.Cross(ray.direction, edge2);
            float a = Vector3.Dot(edge1, h);

            if (a is > -1e-6f and < 1e-6f)
            {
                return false;
            }

            float f = 1.0f / a;
            Vector3 s = ray.origin - v0;
            u = f * Vector3.Dot(s, h);

            if (u is < 0.0f or > 1.0f)
            {
                return false;
            }

            Vector3 q = Vector3.Cross(s, edge1);
            v = f * Vector3.Dot(ray.direction, q);

            if (v < 0.0f || u + v > 1.0f)
            {
                return false;
            }

            distance = f * Vector3.Dot(edge2, q);
            return distance > 1e-6f;
        }

        public static void SampleGroundAtHit(int triIdx, Vector3 hitWorldPos, Mesh mesh, Transform trans, GroundBrushSettings settings)
        {
            if (mesh == null || triIdx < 0)
            {
                return;
            }

            Color32[] colors = mesh.colors32;
            int[] tris = mesh.triangles;
            if (colors == null || tris == null)
            {
                return;
            }

            int idx = triIdx * 3;
            if (idx + 2 >= tris.Length)
            {
                return;
            }

            int i0 = tris[idx], i1 = tris[idx + 1], i2 = tris[idx + 2];
            Matrix4x4 l2w = trans != null ? trans.localToWorldMatrix : Matrix4x4.identity;
            Vector3[] verts = mesh.vertices;
            Vector3 wp0 = l2w.MultiplyPoint3x4(verts[i0]);
            Vector3 wp1 = l2w.MultiplyPoint3x4(verts[i1]);
            Vector3 wp2 = l2w.MultiplyPoint3x4(verts[i2]);

            float d0 = (wp0 - hitWorldPos).sqrMagnitude;
            float d1 = (wp1 - hitWorldPos).sqrMagnitude;
            float d2 = (wp2 - hitWorldPos).sqrMagnitude;

            int closestIdx = i0;
            if (d1 < d0 && d1 <= d2)
            {
                closestIdx = i1;
            }
            else if (d2 < d0 && d2 <= d1)
            {
                closestIdx = i2;
            }

            Color32 c = (colors.Length > closestIdx) ? colors[closestIdx] : colors[i0];
            int id0 = c.r;
            int id1 = c.g;
            int id2 = c.b;

            List<Vector4> uv2List = new();
            mesh.GetUVs(2, uv2List);

            int dominantID = id0;
            if (uv2List != null && uv2List.Count > closestIdx)
            {
                Vector4 u = uv2List[closestIdx];
                float w0 = Mathf.Clamp01(u.x);
                float w1 = Mathf.Clamp01(u.w);
                float w2 = Mathf.Clamp01(1f - w0 - w1);

                float maxW = w0;
                if (w1 > maxW) { dominantID = id1; maxW = w1; }
                if (w2 > maxW) { dominantID = id2; }
            }

            settings.activeGroundID = dominantID;
        }
    
#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.hierarchyChanged -= HandleTileCacheHierarchyChanged;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosing -= HandleBrushSceneClosing;
            EditorApplication.playModeStateChanged -= HandleBrushPlayModeStateChanged;
        }
#endif
    }
}

