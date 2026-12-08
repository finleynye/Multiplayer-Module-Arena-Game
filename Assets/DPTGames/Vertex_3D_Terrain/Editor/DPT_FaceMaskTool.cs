using DPT.Core.Editor;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using PremiumStyles = DPT.Core.Editor.DPT_CoreGUI.PremiumStyles;

namespace DPT.Vertex3DTerrain.Editor
{
    internal sealed class DPT_FaceMaskUndoState : ScriptableObject
    {
        public List<DPT_FaceMaskTool.MaskedTileFace> maskedFaces = new();
        public List<DPT_FaceMaskTool.MaskedTileFace> editingFaces = new();
        public bool editingMaskEnabled;
    }

    [System.Serializable]
    public partial class DPT_FaceMaskTool
    {
        [System.Serializable]
        public struct MaskedTileFace
        {
            public GameObject tile;
            public int triangleIndex;

            public MaskedTileFace(GameObject tile, int triangleIndex)
            {
                this.tile = tile;
                this.triangleIndex = triangleIndex;
            }
        }

        public enum MaskSelectionMode { Brush, SingleFace, FloodIsland }
        public enum MaskPaintEdgeMode { Sharp, Blended }

        [SerializeField] private List<MaskedTileFace> serializedMaskedFaces = new();
        [SerializeField] private List<MaskedTileFace> serializedEditingFaces = new();
        [SerializeField] private bool editingMaskEnabled;
        public bool EditingMaskEnabled => editingMaskEnabled;
        public readonly Dictionary<GameObject, HashSet<int>> editingFacesByTile = new();
        [SerializeField]
        private DPT_FaceMaskUndoState _maskUndoState;

        public readonly Dictionary<GameObject, HashSet<int>> maskedFacesByTile = new();

        public MaskSelectionMode maskSelectionMode = MaskSelectionMode.Brush;
        public float maskSlopeMinAngle = 0f;
        public float maskSlopeMaxAngle = 45f;
        public int maskSelectBiomeID = 0;
        public ExtrudeShapeMode extrudeShapeMode = ExtrudeShapeMode.FlatPlateau;
        public MaskPaintEdgeMode maskPaintEdges = MaskPaintEdgeMode.Sharp;
        public Vector3 maskScale = Vector3.one;
        public float maskExtrudeHeight = 1.0f;
        public float maskTaper = 1.0f;
        public bool maskExtrudeUpY = false;
        public bool maskExtrudeBevelEdges = false;
        public float maskExtrudeBevelWidth = 0.15f;
        public int maskExtrudeBevelSegments = 1;

        public PillarExtrudeSettings pillarSettings = new();
        public bool pillarBevelEdges = false;
        public float pillarBevelWidth = 0.15f;
        public int pillarBevelSegments = 1;
        public ArchExtrudeSettings archSettings = new();
        public BoulderExtrudeSettings boulderSettings = new();

        private bool _isMarqueeSelecting = false;
        private Vector2 _marqueeStartPos;

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<Vector3> s_MaskVertsBuffer = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<int> s_MaskTrisBuffer = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<Vector3> s_HoverVertsBuffer = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<int> s_HoverTrisBuffer = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<Vector3> s_BrushVertsBuffer = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly List<int> s_BrushTrisBuffer = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly RaycastHit[] s_VisibilityRaycastHits = new RaycastHit[64];
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Material s_MaskWireMaterial;

        private static bool CanMaskTile(GameObject go)
        {
            return go != null && DPT_Vertex3DTerrainUI.IsTileSculptable(go);
        }

        private static bool ResolveSmoothShading(DPT_Vertex3DTerrainUI ui)
        {
            DPT_Vertex3DTerrainUI resolvedUi = ui != null ? ui : DPT_Vertex3DTerrainUI.Instance;
            return resolvedUi != null &&
                   resolvedUi.brushSettings != null &&
                   resolvedUi.brushSettings.isSmoothShaded;
        }

        private static void ReapplyTerrainShading(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            bool isSmooth)
        {
            if (tiles == null || tiles.Count == 0)
            {
                return;
            }

            for (int i = 0; i < tiles.Count; i++)
            {
                DPT_GroundBrushUtility.TerrainTileContext tile = tiles[i];
                if (tile.mesh == null)
                {
                    continue;
                }

                DPT_SurfaceMathUtility.ApplyNormalsAndTangents(tile.mesh, isSmooth);
                tile.mesh.UploadMeshData(false);
                EditorUtility.SetDirty(tile.mesh);
            }

            if (tiles.Count > 1)
            {
                DPT_TileSeamLedger.SynchronizeSeams(
                    tiles,
                    isSmooth,
                    updateColliders: false,
                    uploadMeshData: true);
            }
        }

        private static bool IsTriangleVisibleFromScene(
            GameObject tile,
            Mesh mesh,
            int triangleIndex,
            Vector3 p0,
            Vector3 p1,
            Vector3 p2,
            Camera sceneCamera,
            IReadOnlyList<DPT_GroundBrushUtility.TerrainTileContext> visibilityTiles = null)
        {
            if (tile == null || mesh == null || sceneCamera == null)
            {
                return true;
            }

            Vector3 center = (p0 + p1 + p2) / 3f;
            Vector2 guiPoint = HandleUtility.WorldToGUIPoint(center);
            Ray ray = HandleUtility.GUIPointToWorldRay(guiPoint);

            float distanceToCenter = Vector3.Distance(ray.origin, center);
            if (distanceToCenter <= 0.0001f)
            {
                return true;
            }

            float edgeScale = Mathf.Max(
                Vector3.Distance(p0, p1),
                Mathf.Max(Vector3.Distance(p1, p2), Vector3.Distance(p2, p0)));

            float pointTolerance = Mathf.Max(0.025f, edgeScale * 0.08f);
            float pointToleranceSqr = pointTolerance * pointTolerance;
            float maxDistance = distanceToCenter + Mathf.Max(0.1f, edgeScale);
            int physicsHitCount = Physics.RaycastNonAlloc(
                ray,
                s_VisibilityRaycastHits,
                maxDistance,
                ~0,
                QueryTriggerInteraction.Ignore);

            bool foundTerrainColliderHit = false;
            RaycastHit nearestTerrainHit = default;
            float nearestTerrainDistance = float.MaxValue;

            for (int h = 0; h < physicsHitCount; h++)
            {
                RaycastHit hit = s_VisibilityRaycastHits[h];
                if (hit.collider == null)
                {
                    continue;
                }

                GameObject hitGo = hit.collider.gameObject;
                if (!DPT_GroundBrushUtility.IsTerrainTile(hitGo))
                {
                    continue;
                }

                if (hit.distance < nearestTerrainDistance)
                {
                    nearestTerrainDistance = hit.distance;
                    nearestTerrainHit = hit;
                    foundTerrainColliderHit = true;
                }
            }

            if (foundTerrainColliderHit)
            {
                if (nearestTerrainHit.collider.gameObject != tile)
                {
                    return false;
                }

                MeshCollider nearestMeshCollider = nearestTerrainHit.collider as MeshCollider;
                return (nearestMeshCollider != null &&
                    nearestMeshCollider.sharedMesh == mesh &&
                    nearestTerrainHit.triangleIndex == triangleIndex) || (nearestTerrainHit.point - center).sqrMagnitude <= pointToleranceSqr;
            }
            if (visibilityTiles != null)
            {
                GameObject nearestTile = null;
                int nearestTri = -1;
                Vector3 nearestPoint = Vector3.zero;
                float nearestSqrDistance = float.MaxValue;

                for (int i = 0; i < visibilityTiles.Count; i++)
                {
                    DPT_GroundBrushUtility.TerrainTileContext tc = visibilityTiles[i];
                    if (tc.gameObject == null || tc.mesh == null || tc.transform == null)
                    {
                        continue;
                    }

                    if (!DPT_GroundBrushUtility.RaycastMeshWorld(
                        ray,
                        tc.mesh,
                        tc.transform,
                        out Vector3 meshHitPos,
                        out _,
                        out int meshHitTri))
                    {
                        continue;
                    }

                    float dSqr = (meshHitPos - ray.origin).sqrMagnitude;
                    if (dSqr < nearestSqrDistance)
                    {
                        nearestSqrDistance = dSqr;
                        nearestTile = tc.gameObject;
                        nearestTri = meshHitTri;
                        nearestPoint = meshHitPos;
                    }
                }

                if (nearestTile != null)
                {
                    return nearestTile == tile && (nearestTri == triangleIndex || (nearestPoint - center).sqrMagnitude <= pointToleranceSqr);
                }
            }
            return DPT_GroundBrushUtility.RaycastMeshWorld(
                ray,
                mesh,
                tile.transform,
                out Vector3 candidateHitPos,
                out _,
                out int candidateHitTri) && (candidateHitTri == triangleIndex || (candidateHitPos - center).sqrMagnitude <= pointToleranceSqr);
        }

        public static void ApplyMaskWireMaterial(UnityEngine.Rendering.CompareFunction zTest = UnityEngine.Rendering.CompareFunction.LessEqual)
        {
            if (s_MaskWireMaterial == null)
            {
                Shader shader = Shader.Find("Hidden/Internal-Colored");
                if (shader != null)
                {
                    s_MaskWireMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                    s_MaskWireMaterial.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    s_MaskWireMaterial.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    s_MaskWireMaterial.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                    s_MaskWireMaterial.SetInt("_ZWrite", 0);
                }
            }
            if (s_MaskWireMaterial != null)
            {
                s_MaskWireMaterial.SetInt("_ZTest", (int)zTest);
                _ = s_MaskWireMaterial.SetPass(0);
            }
        }

        public static void CleanupMaterials()
        {
            if (s_MaskWireMaterial != null)
            {
                UnityEngine.Object.DestroyImmediate(s_MaskWireMaterial);
                s_MaskWireMaterial = null;
            }
        }

        [InitializeOnLoadMethod]
        private static void RegisterMaskToolLifecycle()
        {
            EditorApplication.playModeStateChanged -= HandleMaskToolPlayModeChanged;
            EditorApplication.playModeStateChanged += HandleMaskToolPlayModeChanged;
        }

        private static void HandleMaskToolPlayModeChanged(PlayModeStateChange change)
        {
            CleanupMaterials();
            s_MaskVertsBuffer.Clear();
            s_MaskTrisBuffer.Clear();
            s_HoverVertsBuffer.Clear();
            s_HoverTrisBuffer.Clear();
            s_BrushVertsBuffer.Clear();
            s_BrushTrisBuffer.Clear();
            System.Array.Clear(s_VisibilityRaycastHits, 0, s_VisibilityRaycastHits.Length);
        }

        public int TotalMaskedFaceCount
        {
            get
            {
                int count = 0;
                foreach (KeyValuePair<GameObject, HashSet<int>> kvp in maskedFacesByTile)
                {
                    if (kvp.Key != null && kvp.Value != null)
                    {
                        count += kvp.Value.Count;
                    }
                }
                return count;
            }
        }

        public void DrawFaceMaskControls(DPT_Vertex3DTerrainUI ui)
        {
            EditorGUILayout.Space(2);
            _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.InnerPanel);
            DPT_ResponsiveGUI.Label(DPT_Localization.T($"Masked Faces: {TotalMaskedFaceCount} selected across {maskedFacesByTile.Count} tiles"), DPT_Vertex3DTerrainUI.RichLabelStyle);
            _ = DPT_ResponsiveGUI.BeginVertical(EditorStyles.helpBox);
            _ = DPT_ResponsiveGUI.BeginHorizontal();

            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Grow"), PremiumStyles.MiniBtnLeft, GUILayout.Height(20)))
            {
                ModifyMaskBoundary(ui, grow: true);
            }
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Shrink"), PremiumStyles.MiniBtnMid, GUILayout.Height(20)))
            {
                ModifyMaskBoundary(ui, grow: false);
            }
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Invert Selection"), PremiumStyles.MiniBtnMid, GUILayout.Height(20)))
            {
                InvertMask(ui);
            }
            Color selectionColor = GUI.backgroundColor;
            GUI.backgroundColor = DPT_CoreGUI.ButtonRed;
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Clear Selection", DPT_TerrainHotkeys.Tip("mask.Clear", "Clear the current face mask.")), PremiumStyles.MiniBtnRight, GUILayout.Height(20)))
            {
                RecordMaskUndo(ui, "Clear Face Mask");
                maskedFacesByTile.Clear();
                SaveMaskState();
                SceneView.RepaintAll();
            }
            GUI.backgroundColor = selectionColor;
            DPT_ResponsiveGUI.EndHorizontal();

            EditorGUILayout.Space(4);
            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_Localization.T("Select Mode:"), DPT_Localization.TextWidth(85, DPT_Localization.T("Select Mode:"), GUI.skin.label));
            string[] selModes = { "Brush Drag", "Single Face", "Flood Island" };
            float selectionModeWidth = 0;
            for (int m = 0; m < selModes.Length; m++)
                selectionModeWidth += PremiumStyles.MiniBtnMid.CalcSize(new GUIContent(DPT_Localization.T(selModes[m]))).x + 4;
            DPT_ResponsiveGUI.KeepTogether(selectionModeWidth);
            for (int m = 0; m < selModes.Length; m++)
            {
                bool isCur = (int)maskSelectionMode == m;
                GUI.backgroundColor = isCur ? DPT_Vertex3DTerrainUI.LightLimeGreen : Color.white;
                GUIStyle mStyle = m == 0 ? PremiumStyles.MiniBtnLeft : (m == selModes.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                if (DPT_ResponsiveGUI.Toggle(isCur, new GUIContent(DPT_Localization.T(selModes[m]), DPT_Localization.T(DPT_TerrainHotkeys.Tip("mask.Select" + m, "Select faces using " + selModes[m] + "."))), mStyle, GUILayout.ExpandWidth(true)) && !isCur)
                {
                    maskSelectionMode = (MaskSelectionMode)m;
                }
            }
            GUI.backgroundColor = Color.white;
            DPT_ResponsiveGUI.EndHorizontal();

            if (maskSelectionMode == MaskSelectionMode.Brush && ui.brushSettings != null)
            {
                EditorGUILayout.Space(2);
                float curRad = ui.brushSettings.GetGeometryRadius();
                float newRad = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Brush Radius", DPT_TerrainHotkeys.RadiusTip), curRad, 0.2f, 50.0f);
                if (!Mathf.Approximately(newRad, curRad))
                {
                    ui.brushSettings.geometryRadius = newRad;
                    ui.brushSettings.radius = newRad;
                    ui.brushSettings.surfaceRadius = newRad;
                    SceneView.RepaintAll();
                }

                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Label(DPT_Localization.T("Brush Shape:"), DPT_Localization.TextWidth(85, DPT_Localization.T("Brush Shape:"), GUI.skin.label));
                BrushShape faceMaskShape = ui.brushSettings.geometryShape;
                if (faceMaskShape is not BrushShape.Circle and not BrushShape.Square)
                {
                    faceMaskShape = BrushShape.Circle;
                    ui.brushSettings.geometryShape = faceMaskShape;
                }

                GUIContent[] faceMaskShapeNames = { new(DPT_Localization.T("Circle"), DPT_Localization.T(DPT_TerrainHotkeys.Tip("mask.BrushCircle", "Circular face selection footprint."))), new(DPT_Localization.T("Square"), DPT_Localization.T(DPT_TerrainHotkeys.Tip("mask.BrushSquare", "Square face selection footprint."))) };
                int faceMaskShapeIndex = faceMaskShape == BrushShape.Square ? 1 : 0;
                int newFaceMaskShapeIndex = DPT_ResponsiveGUI.Popup(faceMaskShapeIndex, faceMaskShapeNames);
                BrushShape newFaceMaskShape = newFaceMaskShapeIndex == 1 ? BrushShape.Square : BrushShape.Circle;

                if (newFaceMaskShape != faceMaskShape)
                {
                    ui.brushSettings.geometryShape = newFaceMaskShape;
                    SceneView.RepaintAll();
                }

                DPT_ResponsiveGUI.EndHorizontal();
            }

            EditorGUILayout.Space(4);
            DPT_ResponsiveGUI.Label(DPT_Localization.T("Procedural Face Selection:"), DPT_Vertex3DTerrainUI.RichLabelStyle);
            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_Localization.T("Slope Angles:"), DPT_Localization.TextWidth(85, DPT_Localization.T("Slope Angles:"), GUI.skin.label));
            EditorGUILayout.MinMaxSlider(ref maskSlopeMinAngle, ref maskSlopeMaxAngle, 0f, 90f);
            DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("mask.Slope", "Slope-angle range for procedural face selection."));
            DPT_ResponsiveGUI.Label(DPT_Localization.T($"{maskSlopeMinAngle:0}°-{maskSlopeMaxAngle:0}°"), EditorStyles.miniLabel, DPT_Localization.TextWidth(48, DPT_Localization.T($"{maskSlopeMinAngle:0}°-{maskSlopeMaxAngle:0}°"), EditorStyles.miniLabel));
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Select Slope"), EditorStyles.miniButton, DPT_Localization.TextWidth(90, DPT_TerrainHotkeys.Content("Select Slope"), EditorStyles.miniButton), GUILayout.Height(18)))
            {
                SelectMaskFaces(ui, 1);
            }
            DPT_ResponsiveGUI.EndHorizontal();

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_Localization.T("By Biome ID:"), DPT_Localization.TextWidth(85, DPT_Localization.T("By Biome ID:"), GUI.skin.label));
            maskSelectBiomeID = DPT_ResponsiveGUI.IntField(maskSelectBiomeID, GUILayout.Width(35));
            DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("mask.Biome", "Biome ID for procedural face selection."));
            DPT_ResponsiveGUI.KeepTogether(Mathf.Max(138, PremiumStyles.MiniBtnLeft.CalcSize(DPT_TerrainHotkeys.Content("Select Biome Faces")).x) + Mathf.Max(75, PremiumStyles.MiniBtnRight.CalcSize(DPT_TerrainHotkeys.Content("Select All")).x) + 8);
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Select Biome Faces"), PremiumStyles.MiniBtnLeft, DPT_Localization.TextWidth(138, DPT_TerrainHotkeys.Content("Select Biome Faces"), PremiumStyles.MiniBtnLeft), GUILayout.Height(20)))
            {
                SelectMaskFaces(ui, 2);
            }
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Select All"), PremiumStyles.MiniBtnRight, DPT_Localization.TextWidth(75, DPT_TerrainHotkeys.Content("Select All"), PremiumStyles.MiniBtnRight), GUILayout.Height(20)))
            {
                SelectMaskFaces(ui, 0);
            }
            DPT_ResponsiveGUI.EndHorizontal();

            EditorGUILayout.Space(4);
            maskPaintEdges = (MaskPaintEdgeMode)DPT_ResponsiveGUI.EnumPopup(
                DPT_TerrainHotkeys.Content("Paint Edges", "Sharp preserves a crisp face boundary. Blended softens the edge across neighbouring faces. Applies to Paint and auto-painted generated shapes."), maskPaintEdges);
            EditorGUILayout.Space(4);
            DrawEditingMaskControls(ui, true);
            DPT_ResponsiveGUI.EndVertical();
            EditorGUILayout.Space(4);
            _ = DPT_ResponsiveGUI.BeginVertical(EditorStyles.helpBox);
            DPT_ResponsiveGUI.Label(DPT_Localization.T("Extrude & Shape Generators:"), DPT_Vertex3DTerrainUI.RichLabelStyle);
            ExtrudeShapeMode prevMode = extrudeShapeMode;
            extrudeShapeMode = (ExtrudeShapeMode)DPT_ResponsiveGUI.EnumPopup(DPT_TerrainHotkeys.Content("Shape Preset", DPT_TerrainHotkeys.Tips("Select procedural shape to generate from the masked footprint.", "mask.Shape0", "mask.Shape1", "mask.Shape2", "mask.Shape3", "mask.Generate")), extrudeShapeMode);
            if (extrudeShapeMode != prevMode && ui != null && ui.brushSettings != null)
            {
                if (extrudeShapeMode is ExtrudeShapeMode.Pillar or ExtrudeShapeMode.Boulder)
                {
                    ui.brushSettings.geometryShape = BrushShape.Circle;
                }
                SceneView.RepaintAll();
            }

            switch (extrudeShapeMode)
            {
                case ExtrudeShapeMode.FlatPlateau:
                    maskExtrudeHeight = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Displace Height", "Positive raises geometry; negative lowers it into pits/trenches."), maskExtrudeHeight, -10.0f, 15.0f);
                    maskTaper = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Boundary Taper", "1.0 = vertical walls, <1.0 = inward taper, >1.0 = overhang."), maskTaper, 0.1f, 2.0f);
                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    maskExtrudeUpY = DPT_ResponsiveGUI.Toggle(maskExtrudeUpY, DPT_TerrainHotkeys.Content("Lock Vector to World Up", "Displaces vertically along Y instead of surface normals."), PremiumStyles.MiniBtnLeft, GUILayout.Height(20));
                    maskExtrudeBevelEdges = DPT_ResponsiveGUI.Toggle(maskExtrudeBevelEdges,
                        new GUIContent(
                            DPT_Localization.T("Bevel Extrude Edge"),
                            DPT_Localization.T("Bevels the rim where the extruded surface meets its side walls. The terrain-side base remains unchanged.")),
                        PremiumStyles.MiniBtnRight, GUILayout.Height(20));
                    DPT_ResponsiveGUI.EndHorizontal();

                    if (maskExtrudeBevelEdges)
                    {
                        maskExtrudeBevelWidth = DPT_ResponsiveGUI.Slider(
                            new GUIContent(
                                DPT_Localization.T("Bevel Width"),
                                DPT_Localization.T("World/local-space bevel size. Automatically clamped for short extrusions and narrow masks.")),
                            maskExtrudeBevelWidth,
                            0.01f,
                            2.0f);

                        maskExtrudeBevelSegments = DPT_ResponsiveGUI.IntSlider(
                            new GUIContent(
                                DPT_Localization.T("Bevel Segments"),
                                DPT_Localization.T("1 = chamfer. Higher values create a rounder edge.")),
                            maskExtrudeBevelSegments,
                            1,
                            4);
                    }
                    break;

                case ExtrudeShapeMode.Pillar:
                    pillarSettings.alignToSurface = DPT_ResponsiveGUI.Toggle(DPT_TerrainHotkeys.Content("Align to Surface", "Grow along the average normal of the masked faces. Disable to grow vertically in world space."), pillarSettings.alignToSurface);
                    pillarSettings.height = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Pillar Height", "Total column height."), pillarSettings.height, 1.0f, 30.0f);
                    pillarSettings.profile = (PillarProfileStyle)DPT_ResponsiveGUI.EnumPopup(DPT_TerrainHotkeys.Content("Profile Style", "Column shape and architectural detailing."), pillarSettings.profile);
                    pillarSettings.segments = DPT_ResponsiveGUI.IntSlider(DPT_TerrainHotkeys.Content("Tiers / Rings", "Vertical detail rings along the column."), pillarSettings.segments, 2, 8);
                    pillarSettings.taper = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Shaft Taper", "Width scaling of the central column shaft."), pillarSettings.taper, 0.2f, 2.0f);

                    EditorGUILayout.Space(2);
                    pillarBevelEdges = DPT_ResponsiveGUI.Toggle(
                        new GUIContent(
                            DPT_Localization.T("Bevel Pillar Edges"),
                            DPT_Localization.T("Rounds/chamfers the top and profile thickness changes. Square pillars also bevel their four vertical side corners; cylindrical pillars keep their circumference unchanged.")),
                        pillarBevelEdges);

                    if (pillarBevelEdges)
                    {
                        pillarBevelWidth = DPT_ResponsiveGUI.Slider(
                            new GUIContent(
                                DPT_Localization.T("Bevel Width"),
                                DPT_Localization.T("World-space bevel size. Automatically clamped to the pillar radius and the spacing between profile tiers.")),
                            pillarBevelWidth,
                            0.01f,
                            1.0f);

                        pillarBevelSegments = DPT_ResponsiveGUI.IntSlider(
                            new GUIContent(
                                DPT_Localization.T("Bevel Segments"),
                                DPT_Localization.T("1 = chamfer. Higher values round the bevel.")),
                            pillarBevelSegments,
                            1,
                            4);
                    }
                    break;

                case ExtrudeShapeMode.Arch:
                    archSettings.alignToSurface = DPT_ResponsiveGUI.Toggle(DPT_TerrainHotkeys.Content("Align to Surface", "Grow along the average normal of the masked faces, including masks spanning tiles. Disable to grow vertically in world space."), archSettings.alignToSurface);
                    archSettings.height = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Arch Apex Height", "Height of the arch crown above the ground."), archSettings.height, 2.0f, 25.0f);
                    archSettings.thickness = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Vault Thickness", "Thickness between top deck and under-arch ceiling."), archSettings.thickness, 0.5f, 5.0f);
                    archSettings.segments = DPT_ResponsiveGUI.IntSlider(DPT_TerrainHotkeys.Content("Curve Segments", "Minimum number of segments along the vault curve. Dynamic Topology may increase this automatically."), archSettings.segments, 6, 64);
                    archSettings.profile = (ArchProfile)DPT_ResponsiveGUI.EnumPopup(DPT_TerrainHotkeys.Content("Arch Profile", "Arch curve shape (SemiCircular, GothicPointed, Segmental)."), archSettings.profile);

                    EditorGUILayout.Space(2);
                    archSettings.bevelEdges = DPT_ResponsiveGUI.Toggle(DPT_TerrainHotkeys.Content("Bevel Arch Edges", "Adds chamfered/rounded geometry to the arch edges and carries the same bevel all the way down through the feet."), archSettings.bevelEdges);
                    if (archSettings.bevelEdges)
                    {
                        archSettings.bevelWidth = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Bevel Width", "World-space width of the arch edge bevel. The bevel remains constant from the crown to the terrain."), archSettings.bevelWidth, 0.01f, 1.0f);
                        archSettings.bevelSegments = DPT_ResponsiveGUI.IntSlider(DPT_TerrainHotkeys.Content("Bevel Segments", "1 = chamfer. Higher values round the edge."), archSettings.bevelSegments, 1, 4);
                    }
                    break;

                case ExtrudeShapeMode.Boulder:
                    boulderSettings.height = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Boulder Height", "Vertical height of the rock formation."), boulderSettings.height, 0.5f, 15.0f);
                    boulderSettings.profile = (BoulderProfile)DPT_ResponsiveGUI.EnumPopup(DPT_TerrainHotkeys.Content("Rock Style", "General dome curvature."), boulderSettings.profile);
                    boulderSettings.noiseStrength = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Crag Noise", "Faceted displacement for fissures and rough rock aesthetics."), boulderSettings.noiseStrength, 0.0f, 1.0f);
                    boulderSettings.autoPaintBiome = DPT_ResponsiveGUI.Toggle(DPT_TerrainHotkeys.Content("Auto-Paint Rock", "Applies the selected biome to the generated boulder."), boulderSettings.autoPaintBiome);
                    break;
            }

            string btnTitle = extrudeShapeMode switch
            {
                ExtrudeShapeMode.Pillar => "Generate Pillar",
                ExtrudeShapeMode.Arch => "Generate Arch",
                ExtrudeShapeMode.Boulder => "Generate Boulder",
                _ => "Extrude Mask Selection"
            };

            EditorGUI.BeginDisabledGroup(editingMaskEnabled);
            if (DPT_ResponsiveGUI.Button(new GUIContent(DPT_Localization.T(btnTitle), DPT_Localization.T(DPT_TerrainHotkeys.Tip("mask.Generate", "Generates the selected shape from masked faces."))), GUILayout.Height(22)))
            {
                ExecuteExtrude(ui);
            }
            EditorGUI.EndDisabledGroup();

            EditorGUILayout.Space(4);
            DPT_ResponsiveGUI.EndVertical();
            _ = DPT_ResponsiveGUI.BeginVertical(EditorStyles.helpBox);
            DrawMaskSurfaceEditingControls(ui);
            DPT_ResponsiveGUI.EndVertical();
            EditorGUILayout.Space(4);
            _ = DPT_ResponsiveGUI.BeginVertical(EditorStyles.helpBox);
            DPT_ResponsiveGUI.Label(DPT_Localization.T("Topology"), DPT_Vertex3DTerrainUI.RichLabelStyle);
            EditorGUI.BeginDisabledGroup(TotalMaskedFaceCount == 0);
            _ = DPT_ResponsiveGUI.BeginHorizontal();
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Invert Faces", "Reverses the selected triangles and their surface direction. Select all faces to turn a planet into an inward-facing room. This changes face orientation, not the selection, and is Undoable."), PremiumStyles.MiniBtnLeft, GUILayout.Height(20)))
                ExecuteInvertFaces(ui);
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Subdivide Mask", "Subdivides only the masked triangles to add local geometry detail."), PremiumStyles.MiniBtnRight, GUILayout.Height(20)))
            {
                ExecuteSubdivide(ui);
            }
            DPT_ResponsiveGUI.EndHorizontal();
            EditorGUI.EndDisabledGroup();

            EditorGUILayout.Space(2);
            EditorGUI.BeginDisabledGroup(TotalMaskedFaceCount == 0);
            _ = DPT_ResponsiveGUI.BeginHorizontal();

            GUI.backgroundColor = Color.white;
            EditorGUI.BeginDisabledGroup(editingMaskEnabled);
            if (DPT_ResponsiveGUI.Button(new GUIContent(
                DPT_Localization.T("Fill Hole"),
                DPT_Localization.T(DPT_TerrainHotkeys.Tip("mask.Hole", "Fills holes touched by the current face mask, including damaged tile borders where the seam ledger or retained flat-tile border vertices define the missing rim. Intact outer edges stay open. Newly created faces become the new selection."))),
                PremiumStyles.MiniBtnLeft,
                GUILayout.Height(22)))
            {
                ExecuteFillHoles(ui);
            }
            EditorGUI.EndDisabledGroup();

            GUI.backgroundColor = DPT_CoreGUI.ButtonRed;
            if (DPT_ResponsiveGUI.Button(new GUIContent(
                DPT_Localization.T("Delete Faces"),
                DPT_TerrainHotkeys.Tip("mask.Delete", "Permanently removes selected triangles and leaves an open boundary. All permanent tile-edge faces are protected by the Tile Seam Ledger, including edges with no neighbour yet; tunnel-mouth nodes remain deletable. This operation is Undoable.")),
                PremiumStyles.MiniBtnRight,
                GUILayout.Height(22)))
            {
                ExecuteDeleteFaces(ui);
            }

            GUI.backgroundColor = Color.white;
            DPT_ResponsiveGUI.EndHorizontal();
            EditorGUI.EndDisabledGroup();
            DPT_ResponsiveGUI.EndVertical();
            DPT_ResponsiveGUI.EndVertical();
            EditorGUILayout.Space(2);
        }

        public void SetEditingMask(DPT_Vertex3DTerrainUI ui)
        {
            if (TotalMaskedFaceCount == 0) return;
            RecordMaskUndo(ui, "Set Editing Mask");
            editingFacesByTile.Clear();
            foreach (var entry in maskedFacesByTile)
                if (entry.Key != null && entry.Key.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
                {
                    int count = filter.sharedMesh.triangles.Length / 3;
                    var faces = new HashSet<int>(entry.Value);
                    faces.RemoveWhere(f => f < 0 || f >= count);
                    if (faces.Count > 0) editingFacesByTile[entry.Key] = faces;
                }
            editingMaskEnabled = editingFacesByTile.Count > 0;
            SaveMaskState(); SceneView.RepaintAll();
        }

        public void SetEditingMaskEnabled(bool enabled, DPT_Vertex3DTerrainUI ui)
        {
            if (enabled == editingMaskEnabled || enabled && editingFacesByTile.Count == 0) return;
            RecordMaskUndo(ui, "Toggle Editing Mask"); editingMaskEnabled = enabled;
            SaveMaskState(); SceneView.RepaintAll();
        }

        public void ClearEditingMask(DPT_Vertex3DTerrainUI ui)
        {
            if (!editingMaskEnabled && editingFacesByTile.Count == 0) return;
            RecordMaskUndo(ui, "Clear Editing Mask"); editingMaskEnabled = false; editingFacesByTile.Clear();
            SaveMaskState(); SceneView.RepaintAll();
        }

        public void DrawEditingMaskControls(DPT_Vertex3DTerrainUI ui, bool includeSetMask = false)
        {
            if (editingFacesByTile.Count == 0 && !includeSetMask) return;
            _ = DPT_ResponsiveGUI.BeginHorizontal();
            if (includeSetMask)
            {
                EditorGUI.BeginDisabledGroup(TotalMaskedFaceCount == 0);
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Set Mask", "Uses the selected faces as the editable area for paint and sculpt brushes. Changing the face selection does not change the editing mask. Shared boundary vertices stay fixed to protect neighbouring faces and welded seams."), GUILayout.Height(22)))
                    SetEditingMask(ui);
                EditorGUI.EndDisabledGroup();
            }
            if (editingFacesByTile.Count > 0)
            {
                bool enabled = DPT_ResponsiveGUI.Toggle(new GUIContent(DPT_Localization.T("Editing Mask"), DPT_Localization.T(DPT_TerrainHotkeys.Tip("mask.ToggleEditing", "Limits paint and sculpt brushes to the area saved with Set Mask. Disable to pause the restriction; enable to resume it."))), editingMaskEnabled);
                if (enabled != editingMaskEnabled) SetEditingMaskEnabled(enabled, ui);
                Color previousColor = GUI.backgroundColor;
                GUI.backgroundColor = DPT_CoreGUI.ButtonRed;
                bool clear = DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Clear Editing Mask", "Removes the saved editing boundary and restores unrestricted brushing. The current face selection is kept."), GUILayout.Height(20));
                GUI.backgroundColor = previousColor;
                if (clear) ClearEditingMask(ui);
            }
            DPT_ResponsiveGUI.EndHorizontal();
            if (editingMaskEnabled)
            {
                EditorGUILayout.HelpBox(DPT_Localization.T("Editing mask active. Shared boundary vertices are pinned. Paint can reach the boundary without changing protected faces."), MessageType.Info);
                if (ui != null && ui.brushSettings != null && ui.brushSettings.isCaveMode)
                    EditorGUILayout.HelpBox(DPT_Localization.T("Cave breakthrough is paused while the editing mask is active."), MessageType.Info);
                if (ui != null && ui.ActiveGeometryMode == DPT_Vertex3DTerrainUI.GeometryToolMode.FaceMask)
                    EditorGUILayout.HelpBox(DPT_Localization.T("Clear the editing mask before extruding faces or filling holes. Subdivision and deleting selected faces remain available inside the mask."), MessageType.Info);
            }
        }

        public void DrawEditingMaskPreview()
        {
            if (!editingMaskEnabled || Event.current.type != EventType.Repaint) return;
            ApplyMaskWireMaterial();
            GL.PushMatrix();
            foreach (var entry in editingFacesByTile)
            {
                if (entry.Key == null || !entry.Key.activeInHierarchy || !entry.Key.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null) continue;
                var vertices = DPT_GroundBrushUtility.GetCachedVertices(filter.sharedMesh);
                var triangles = DPT_GroundBrushUtility.GetCachedTriangles(filter.sharedMesh);
                GL.MultMatrix(entry.Key.transform.localToWorldMatrix);
                GL.Begin(GL.LINES); GL.Color(new Color(.2f, .85f, 1f, .32f));
                foreach (int f in entry.Value)
                    if (f >= 0 && f < triangles.Length / 3)
                        for (int c = 0; c < 3; c++)
                        {
                            GL.Vertex(vertices[triangles[f * 3 + c]]);
                            GL.Vertex(vertices[triangles[f * 3 + (c + 1) % 3]]);
                        }
                GL.End(); GL.PopMatrix(); GL.PushMatrix();
            }
            GL.PopMatrix();
        }

        internal void RemapEditingFaces(Mesh mesh, int[] parents)
        {
            if (parents == null || editingFacesByTile.Count == 0) return;
            bool changed = false;
            foreach (var dictionary in new[] { editingFacesByTile, maskedFacesByTile })
            foreach (var entry in dictionary)
                if (entry.Key != null && entry.Key.TryGetComponent(out MeshFilter filter) && filter.sharedMesh == mesh)
                {
                    if (!changed) RecordMaskUndo(DPT_Vertex3DTerrainUI.Instance, "Update Editing Mask Topology");
                    var previous = new HashSet<int>(entry.Value); entry.Value.Clear();
                    for (int f = 0; f < parents.Length; f++) if (previous.Contains(parents[f])) entry.Value.Add(f);
                    changed = true;
                }
            if (changed) SaveMaskState();
        }

        private bool CanGenerateWithEditingMask(DPT_Vertex3DTerrainUI ui)
        {
            if (!editingMaskEnabled)
                return true;

            DPT_Vertex3DTerrainUI targetUI =
                ui != null
                    ? ui
                    : DPT_Vertex3DTerrainUI.Instance;

            Debug.LogWarning(
                DPT_Localization.T("Clear the editing mask before extruding faces or filling holes."), targetUI);

            return false;
        }

        internal void ClearPausedEditingMaskForTopology(DPT_Vertex3DTerrainUI ui)
        {
            if (editingMaskEnabled || editingFacesByTile.Count == 0)
                return;

            DPT_Vertex3DTerrainUI targetUI =
                ui != null
                    ? ui
                    : DPT_Vertex3DTerrainUI.Instance;

            ClearEditingMask(targetUI);

            Debug.LogWarning(
                DPT_Localization.T("The paused editing mask was cleared because this operation rebuilds its faces. Select the new area and use Set Mask again."), targetUI);
        }

        public void ExecuteInvertFaces(DPT_Vertex3DTerrainUI ui)
        {
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();

            var tiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();

            if (ui != null)
                ui.EnsureTargetObjectInTiles(tiles);
            var changed = new List<DPT_GroundBrushUtility.TerrainTileContext>();
            using var action =
                DPT_UndoUtility.BeginTerrainAction("Invert Selected Faces");

            foreach (var tile in tiles)
            {
                if (tile.mesh == null || !CanMaskTile(tile.gameObject) || !maskedFacesByTile.TryGetValue(tile.gameObject, out var selection) || selection.Count == 0) continue;
                selection = DPT_EditingMaskUtility.ConstrainFaces(tile.mesh, selection);
                if (selection.Count == 0) continue;
                DPT_UndoUtility.RecordTileUndo(tile, "Invert Selected Faces");
                DPT_SurfaceVertexSharing.PrepareFaces(tile.mesh, tile.transform);
                int face = 0;
                for (int submesh = 0; submesh < tile.mesh.subMeshCount; submesh++)
                {
                    int[] triangles = tile.mesh.GetTriangles(submesh);
                    for (int t = 0; t < triangles.Length; t += 3, face++)
                        if (selection.Contains(face)) (triangles[t + 1], triangles[t + 2]) = (triangles[t + 2], triangles[t + 1]);
                    tile.mesh.SetTriangles(triangles, submesh, false);
                }
                DPT_GroundBrushUtility.ClearMeshTopologyCache(tile.mesh);
                DPT_GroundBrushUtility.ClearMeshGeometryCache(tile.mesh);
                DPT_SurfaceMathUtility.InvalidateConnectivityCache(tile.mesh);
                DPT_SurfaceSculptUtility.ClearBoundaryCategoryCache(tile.mesh);
                changed.Add(tile);
            }
            if (changed.Count == 0) return;
            bool smooth = ResolveSmoothShading(ui);
            DPT_SurfaceMeshProcessor.RebakeWorldUVs(
                changed,
                null,
                smooth,
                ui != null ? ui.groundLibrary : null,
                recordUndo: false);
            foreach (var tile in changed)
            {
                if (tile.collider != null) { tile.collider.sharedMesh = null; tile.collider.sharedMesh = tile.mesh; }
                EditorUtility.SetDirty(tile.mesh);
            }
            SceneView.RepaintAll();

            if (ui != null)
                ui.Repaint();
        }

        public void SelectMaskFaces(DPT_Vertex3DTerrainUI ui, int selection)
        {
            if (selection == 1)
            {
                List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                RecordMaskUndo(ui, "Select Faces by Slope");
                for (int i = 0; i < allTiles.Count; i++)
                {
                    if (allTiles[i].mesh == null || allTiles[i].gameObject == null || !CanMaskTile(allTiles[i].gameObject))
                    {
                        continue;
                    }

                    if (!maskedFacesByTile.TryGetValue(allTiles[i].gameObject, out HashSet<int> set))
                    {
                        set = new HashSet<int>();
                        maskedFacesByTile[allTiles[i].gameObject] = set;
                    }
                    DPT_SurfaceSculptUtility.SelectFacesBySlope(allTiles[i].mesh, allTiles[i].transform, set, maskSlopeMinAngle, maskSlopeMaxAngle);
                    if (set.Count == 0)
                    {
                        _ = maskedFacesByTile.Remove(allTiles[i].gameObject);
                    }
                }
                SaveMaskState();
                SceneView.RepaintAll();
            }
            if (selection == 2)
            {
                List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                RecordMaskUndo(ui, "Select Faces by Biome");
                for (int i = 0; i < allTiles.Count; i++)
                {
                    if (allTiles[i].mesh == null || allTiles[i].gameObject == null || !CanMaskTile(allTiles[i].gameObject))
                    {
                        continue;
                    }

                    if (!maskedFacesByTile.TryGetValue(allTiles[i].gameObject, out HashSet<int> set))
                    {
                        set = new HashSet<int>();
                        maskedFacesByTile[allTiles[i].gameObject] = set;
                    }
                    DPT_SurfaceSculptUtility.SelectFacesByBiome(allTiles[i].mesh, set, maskSelectBiomeID);
                    if (set.Count == 0)
                    {
                        _ = maskedFacesByTile.Remove(allTiles[i].gameObject);
                    }
                }
                SaveMaskState();
                SceneView.RepaintAll();
            }
            if (selection == 0)
            {
                List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                RecordMaskUndo(ui, "Select All Faces");
                for (int i = 0; i < allTiles.Count; i++)
                {
                    if (allTiles[i].mesh == null || allTiles[i].gameObject == null || !CanMaskTile(allTiles[i].gameObject))
                    {
                        continue;
                    }

                    if (!maskedFacesByTile.TryGetValue(allTiles[i].gameObject, out HashSet<int> set))
                    {
                        set = new HashSet<int>();
                        maskedFacesByTile[allTiles[i].gameObject] = set;
                    }
                    int total = allTiles[i].mesh.triangles.Length / 3;
                    for (int t = 0; t < total; t++)
                    {
                        _ = set.Add(t);
                    }
                }
                SaveMaskState();
                SceneView.RepaintAll();
            }
        }

        public void ExecuteExtrude(DPT_Vertex3DTerrainUI ui)
        {
            if (!CanGenerateWithEditingMask(ui)) return;
            List<GameObject> tilesToProcess = new(maskedFacesByTile.Keys);
            _ = tilesToProcess.RemoveAll(go => !CanMaskTile(go));
            if (tilesToProcess.Count == 0)
            {
                return;
            }

            if (ui == null)
            {
                ui = DPT_Vertex3DTerrainUI.Instance;
            }

            DPT_UndoUtility.BeginStroke();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Extrude Mask Selection");

            RecordMaskUndo(ui, "Extrude Mask Selection");
            ClearPausedEditingMaskForTopology(ui);

            List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            if (ui != null)
            {
                ui.EnsureTargetObjectInTiles(allTiles);
            }
            DPT_UndoUtility.RecordTilesUndo(allTiles, "Extrude Mask Selection");
            bool blendGeneratedPaint = maskPaintEdges == MaskPaintEdgeMode.Blended && ui != null && ui.brushSettings != null &&
                ui.brushSettings.activeGroundID >= 0 && (extrudeShapeMode != ExtrudeShapeMode.Boulder || boulderSettings.autoPaintBiome);
            Dictionary<GameObject, HashSet<DPT_MaskedFaceUtility.FaceKey>> unchangedFaces = blendGeneratedPaint ? DPT_MaskedFaceUtility.CaptureUnselectedFaces(allTiles, maskedFacesByTile) : null;


            foreach (GameObject tileGo in tilesToProcess)
            {
                if (tileGo != null && tileGo.TryGetComponent<MeshFilter>(out MeshFilter mf) && mf.sharedMesh != null)
                {
                    if (maskedFacesByTile.TryGetValue(tileGo, out HashSet<int> tris) && tris.Count > 0)
                    {
                        int maxTri = mf.sharedMesh.triangles.Length / 3;
                        _ = tris.RemoveWhere(t => t < 0 || t >= maxTri);
                    }
                }
            }

            Vector3 totalWorldCentroid = Vector3.zero;
            Vector3 totalWorldNormal = Vector3.zero;
            int totalSampleCount = 0;

            foreach (GameObject tileGo in tilesToProcess)
            {
                if (tileGo == null || !tileGo.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null)
                {
                    continue;
                }
                if (!maskedFacesByTile.TryGetValue(tileGo, out HashSet<int> tris) || tris.Count == 0)
                {
                    continue;
                }

                Matrix4x4 mat = tileGo.transform.localToWorldMatrix;
                Mesh mesh = mf.sharedMesh;
                tris = DPT_EditingMaskUtility.ConstrainFaces(mesh, tris);
                s_MaskVertsBuffer.Clear();
                s_MaskTrisBuffer.Clear();
                mesh.GetVertices(s_MaskVertsBuffer);
                mesh.GetTriangles(s_MaskTrisBuffer, 0);

                foreach (int tri in tris)
                {
                    int i0 = s_MaskTrisBuffer[tri * 3];
                    int i1 = s_MaskTrisBuffer[(tri * 3) + 1];
                    int i2 = s_MaskTrisBuffer[(tri * 3) + 2];

                    if (i0 < s_MaskVertsBuffer.Count && i1 < s_MaskVertsBuffer.Count && i2 < s_MaskVertsBuffer.Count)
                    {
                        Vector3 p0 = mat.MultiplyPoint3x4(s_MaskVertsBuffer[i0]);
                        Vector3 p1 = mat.MultiplyPoint3x4(s_MaskVertsBuffer[i1]);
                        Vector3 p2 = mat.MultiplyPoint3x4(s_MaskVertsBuffer[i2]);

                        totalWorldCentroid += p0 + p1 + p2;
                        totalSampleCount += 3;

                        Vector3 fn = Vector3.Cross(p1 - p0, p2 - p0);
                        if (fn.sqrMagnitude > 1e-6f)
                        {
                            totalWorldNormal += fn.normalized;
                        }
                    }
                }
            }

            if (totalSampleCount > 0)
            {
                totalWorldCentroid /= totalSampleCount;
            }
            totalWorldNormal = totalWorldNormal.sqrMagnitude > 0.001f ? totalWorldNormal.normalized : Vector3.up;
            Vector3 globalExtrudeDir = maskExtrudeUpY ? Vector3.up : totalWorldNormal;

            const float worldTol = 0.005f;
            const float invWorldTol = 1f / worldTol;
            static Vector3Int WorldKey(Vector3 wp)
            {
                return new(
                    Mathf.RoundToInt(wp.x * invWorldTol),
                    Mathf.RoundToInt(wp.y * invWorldTol),
                    Mathf.RoundToInt(wp.z * invWorldTol));
            }

            Dictionary<(Vector3Int, Vector3Int), GameObject> directedWorldEdges = new();
            HashSet<(Vector3Int, Vector3Int)> sharedBoundaryEdges = new();

            foreach (GameObject tileGo in tilesToProcess)
            {
                if (tileGo == null || !tileGo.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null)
                {
                    continue;
                }
                if (!maskedFacesByTile.TryGetValue(tileGo, out HashSet<int> tris) || tris.Count == 0)
                {
                    continue;
                }

                Matrix4x4 mat = tileGo.transform.localToWorldMatrix;
                Mesh mesh = mf.sharedMesh;
                s_MaskVertsBuffer.Clear();
                s_MaskTrisBuffer.Clear();
                mesh.GetVertices(s_MaskVertsBuffer);
                mesh.GetTriangles(s_MaskTrisBuffer, 0);

                foreach (int tri in tris)
                {
                    int i0 = s_MaskTrisBuffer[tri * 3];
                    int i1 = s_MaskTrisBuffer[(tri * 3) + 1];
                    int i2 = s_MaskTrisBuffer[(tri * 3) + 2];

                    if (i0 >= s_MaskVertsBuffer.Count || i1 >= s_MaskVertsBuffer.Count || i2 >= s_MaskVertsBuffer.Count)
                    {
                        continue;
                    }

                    Vector3 w0 = mat.MultiplyPoint3x4(s_MaskVertsBuffer[i0]);
                    Vector3 w1 = mat.MultiplyPoint3x4(s_MaskVertsBuffer[i1]);
                    Vector3 w2 = mat.MultiplyPoint3x4(s_MaskVertsBuffer[i2]);

                    Vector3Int k0 = WorldKey(w0);
                    Vector3Int k1 = WorldKey(w1);
                    Vector3Int k2 = WorldKey(w2);

                    void CheckEdge(Vector3Int a, Vector3Int b)
                    {
                        if (a == b)
                        {
                            return;
                        }

                        if (directedWorldEdges.TryGetValue((b, a), out GameObject otherTile))
                        {
                            if (otherTile != tileGo)
                            {
                                _ = sharedBoundaryEdges.Add((a, b));
                                _ = sharedBoundaryEdges.Add((b, a));
                            }
                        }
                        else
                        {
                            directedWorldEdges[(a, b)] = tileGo;
                        }
                    }

                    CheckEdge(k0, k1);
                    CheckEdge(k1, k2);
                    CheckEdge(k2, k0);
                }
            }
            Dictionary<GameObject, Dictionary<int, int>> remapsByTile = new();
            Dictionary<SeamNode, (int a, int b)> seamIndicesBeforeExtrude = new();
            foreach (GameObject tile in tilesToProcess)
            {
                foreach (TileSeam seam in DPT_TileSeamLedger.GetSeamsForTile(tile))
                {
                    foreach (SeamNode node in seam.nodes)
                    {
                        if (node.vertIndicesA != null && node.vertIndicesA.Count > 0 &&
                            node.vertIndicesB != null && node.vertIndicesB.Count > 0)
                        {
                            _ = seamIndicesBeforeExtrude.TryAdd(node, (node.vertIndicesA[0], node.vertIndicesB[0]));
                        }
                    }
                }
            }

            if (extrudeShapeMode == ExtrudeShapeMode.Arch)
            {
                if (!DPT_ArchTileUtility.Generate(maskedFacesByTile, tilesToProcess, archSettings,
                                        ui != null ? ui.brushSettings : null))
                {
                    Undo.CollapseUndoOperations(undoGroup);
                    return;
                }
            }
            else
            {
                foreach (GameObject tileGo in tilesToProcess)
                {
                    if (tileGo != null && tileGo.TryGetComponent<MeshFilter>(out MeshFilter mf) && mf.sharedMesh != null)
                    {
                        if (maskedFacesByTile.TryGetValue(tileGo, out HashSet<int> tris) && tris.Count > 0)
                        {
                            Dictionary<int, int> remap = new();
                            HashSet<int> newTrisSet = null;

                            newTrisSet = extrudeShapeMode switch
                            {
                                ExtrudeShapeMode.Pillar => DPT_SurfaceSculptUtility.ExtrudePillars(
                                                                    tileGo,
                                                                    mf.sharedMesh,
                                                                    tris,
                                                                    pillarSettings,
                                                                    ui != null ? ui.brushSettings : null,
                                                                    bevelEdges: pillarBevelEdges,
                                                                    bevelWidth: pillarBevelWidth,
                                                                    bevelSegments: pillarBevelSegments),
                                ExtrudeShapeMode.Arch => DPT_SurfaceSculptUtility.ExtrudeArch(
                                                                    tileGo,
                                                                    mf.sharedMesh,
                                                                    tris,
                                                                    archSettings,
                                                                    ui != null ? ui.brushSettings : null),
                                ExtrudeShapeMode.Boulder => DPT_SurfaceSculptUtility.ExtrudeBoulder(
                                                                    tileGo,
                                                                    mf.sharedMesh,
                                                                    tris,
                                                                    boulderSettings,
                                                                    ui != null ? ui.brushSettings : null,
                                                                    outElevatedVertRemap: remap),
                                _ => DPT_SurfaceSculptUtility.ExtrudeMaskedFaces(
                                                                    tileGo,
                                                                    mf.sharedMesh,
                                                                    tris,
                                                                    maskExtrudeHeight,
                                                                    maskTaper,
                                                                    maskExtrudeUpY,
                                                                    ui != null ? ui.brushSettings : null,
                                                                    overrideWorldCentroid: totalWorldCentroid,
                                                                    overrideWorldExtrudeDir: globalExtrudeDir,
                                                                    suppressedWorldEdges: sharedBoundaryEdges,
                                                                    outElevatedVertRemap: remap,
                                                                    bevelEdges: maskExtrudeBevelEdges,
                                                                    bevelWidth: maskExtrudeBevelWidth,
                                                                    bevelSegments: maskExtrudeBevelSegments),
                            };
                            remapsByTile[tileGo] = remap;
                            if (newTrisSet != null && newTrisSet.Count > 0)
                            {
                                maskedFacesByTile[tileGo] = newTrisSet;
                            }
                            else
                            {
                                _ = maskedFacesByTile.Remove(tileGo);
                            }
                        }
                    }
                }
            }

            for (int i = 0; i < tilesToProcess.Count; i++)
            {
                GameObject tileA = tilesToProcess[i];
                if (tileA == null || !remapsByTile.TryGetValue(tileA, out Dictionary<int, int> remapA) || remapA.Count == 0)
                {
                    continue;
                }

                List<TileSeam> seams = DPT_TileSeamLedger.GetSeamsForTile(tileA);
                foreach (TileSeam seam in seams)
                {
                    GameObject tileB = (seam.tileAGo == tileA) ? seam.tileBGo : seam.tileAGo;
                    if (tileB == null || !remapsByTile.TryGetValue(tileB, out Dictionary<int, int> remapB) || remapB.Count == 0)
                    {
                        continue;
                    }

                    MeshFilter mfA = tileA.GetComponent<MeshFilter>();
                    MeshFilter mfB = tileB.GetComponent<MeshFilter>();
                    s_HoverVertsBuffer.Clear();
                    s_BrushVertsBuffer.Clear();
                    if (mfA != null && mfA.sharedMesh != null)
                    {
                        mfA.sharedMesh.GetVertices(s_HoverVertsBuffer);
                    }
                    if (mfB != null && mfB.sharedMesh != null)
                    {
                        mfB.sharedMesh.GetVertices(s_BrushVertsBuffer);
                    }

                    bool isAFirst = seam.tileAGo == tileA;
                    for (int n = 0; n < seam.nodes.Count; n++)
                    {
                        SeamNode node = seam.nodes[n];
                        List<int> listA = isAFirst ? node.vertIndicesA : node.vertIndicesB;
                        List<int> listB = isAFirst ? node.vertIndicesB : node.vertIndicesA;

                        if (listA != null && listA.Count > 0 && listB != null && listB.Count > 0)
                        {
                            if (!seamIndicesBeforeExtrude.TryGetValue(node, out (int a, int b) originalIndices))
                            {
                                continue;
                            }

                            int origVA = isAFirst ? originalIndices.a : originalIndices.b;
                            int origVB = isAFirst ? originalIndices.b : originalIndices.a;

                            if (remapA.TryGetValue(origVA, out int topVA) && remapB.TryGetValue(origVB, out int topVB))
                            {
                                bool alreadyExists = false;
                                if (seam.featureNodes != null)
                                {
                                    for (int tn = 0; tn < seam.featureNodes.Count; tn++)
                                    {
                                        SeamNode tNode = seam.featureNodes[tn];
                                        List<int> tListA = isAFirst ? tNode.vertIndicesA : tNode.vertIndicesB;
                                        List<int> tListB = isAFirst ? tNode.vertIndicesB : tNode.vertIndicesA;
                                        if ((tListA != null && tListA.Contains(topVA)) || (tListB != null && tListB.Contains(topVB)))
                                        {
                                            alreadyExists = true;
                                            break;
                                        }
                                    }
                                }

                                if (!alreadyExists)
                                {
                                    seam.featureNodes ??= new();

                                    Vector3 locA = topVA < s_HoverVertsBuffer.Count ? s_HoverVertsBuffer[topVA] : Vector3.zero;
                                    Vector3 locB = topVB < s_BrushVertsBuffer.Count ? s_BrushVertsBuffer[topVB] : Vector3.zero;

                                    SeamNode stepNode = new()
                                    {
                                        localPosA = isAFirst ? locA : locB,
                                        localPosB = isAFirst ? locB : locA,
                                        vertIndicesA = new List<int> { isAFirst ? topVA : topVB },
                                        vertIndicesB = new List<int> { isAFirst ? topVB : topVA }
                                    };
                                    seam.featureNodes.Add(stepNode);
                                }
                            }
                        }
                    }
                }
            }

            allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            ui.EnsureTargetObjectInTiles(allTiles);

            bool isSmooth = ResolveSmoothShading(ui);

            DPT_TileSeamLedger.SynchronizeSeams(allTiles, isSmooth);
            if (extrudeShapeMode != ExtrudeShapeMode.Arch)
            {
                DPT_TileSeamLedger.SynchronizeSeamBiomes(allTiles);
            }

            if (blendGeneratedPaint)
            {
                Dictionary<GameObject, HashSet<int>> paintFaces = DPT_MaskedFaceUtility.GeneratedPaintFaces(allTiles, unchangedFaces,
                    ui.brushSettings.activeGroundID, ui.brushSettings.pipelineMode, ui.groundLibrary);
                foreach (GameObject changed in DPT_MaskedFaceUtility.PaintFaces(allTiles, paintFaces,
                    ui.brushSettings.activeGroundID, true, ui.brushSettings.pipelineMode, ui.groundLibrary))
                {
                    if (!tilesToProcess.Contains(changed))
                    {
                        tilesToProcess.Add(changed);
                    }
                }
            }
            foreach (DPT_GroundBrushUtility.TerrainTileContext tile in allTiles)
            {
                if (tile.mesh != null)
                {
                    DPT_SurfaceSculptUtility.ClearBoundaryCategoryCache(tile.mesh);
                }
            }
            foreach (GameObject changed in tilesToProcess)
            {
                DPT_SurfaceMeshProcessor.RebakeMeshEmission(changed, ui.groundLibrary);
            }
            DPT_SurfaceMeshProcessor.RebakeWorldUVs(tilesToProcess, isSmooth, ui.groundLibrary, recordUndo: false);
            foreach (DPT_GroundBrushUtility.TerrainTileContext tile in allTiles)
            {
                if (tile.mesh == null)
                {
                    continue;
                }

                DPT_GroundBrushUtility.ClearMeshGeometryCache(tile.mesh);
                if (tile.collider != null)
                {
                    tile.collider.sharedMesh = null;
                    tile.collider.sharedMesh = tile.mesh;
                }
            }

            if (ui.groundLibrary != null)
            {
                DPT_SurfaceMeshProcessor.UpdateSeamBlendWeightsRealtime(allTiles, ui.groundLibrary);
                for (int i = 0; i < allTiles.Count; i++)
                {
                    if (allTiles[i].mesh != null)
                    {
                        EditorUtility.SetDirty(allTiles[i].mesh);
                    }
                }
            }

            if (tilesToProcess.Count > 0)
            {
                string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(tilesToProcess[0]);
                if (!string.IsNullOrEmpty(folder))
                {
                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                }
            }

            SaveMaskState();
            Undo.CollapseUndoOperations(undoGroup);
            SceneView.RepaintAll();
        }

        public void ExecuteLevel(DPT_Vertex3DTerrainUI ui = null)
        {
            ExecuteTransformSelection(ui, false, true);
        }

        public void ExecuteFlatten(DPT_Vertex3DTerrainUI ui = null)
        {
            ExecuteTransformSelection(ui, true);
        }

        public void ExecuteScale(DPT_Vertex3DTerrainUI ui = null)
        {
            ExecuteTransformSelection(ui, false);
        }

        private void ExecuteTransformSelection(DPT_Vertex3DTerrainUI ui, bool flatten, bool level = false)
        {
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            Dictionary<GameObject, HashSet<int>> selection = new();
            foreach (KeyValuePair<GameObject, HashSet<int>> mask in maskedFacesByTile)
            {
                if (CanMaskTile(mask.Key))
                {
                    selection[mask.Key] = mask.Value;
                }
            }

            if (selection.Count == 0 || (!flatten && !level && maskScale == Vector3.one))
            {
                return;
            }

            if (ui == null) ui = DPT_Vertex3DTerrainUI.Instance;
            List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            if (ui != null)
            {
                ui.EnsureTargetObjectInTiles(allTiles);
            }

            string label = level ? "Level Mask Selection" : flatten ? "Flatten Mask to Surface" : "Scale Mask Selection";
            using (DPT_UndoUtility.BeginTerrainAction(label))
            {
                RecordMaskUndo(ui, label);
                DPT_UndoUtility.RecordTilesUndo(allTiles, label);
                Vector3 levelAxis = maskLevelAxis == MaskLevelAxis.X ? Vector3.right : maskLevelAxis == MaskLevelAxis.Z ? Vector3.forward : Vector3.up;
                List<GameObject> changed = level ? DPT_MaskedFaceUtility.LevelFaces(allTiles, selection, levelAxis) : flatten ? DPT_MaskedFaceUtility.FlattenFaces(allTiles, selection) :
                    DPT_MaskedFaceUtility.ScaleFaces(allTiles, selection, maskScale);
                if (changed.Count == 0)
                {
                    return;
                }

                FinishTransformedSelection(allTiles, changed, ui);
            }
            SceneView.RepaintAll();
        }

        public void ExecuteFill(int activeGroundID, DPT_Vertex3DTerrainUI ui = null)
        {
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            List<GameObject> tilesToProcess = new(maskedFacesByTile.Keys);
            _ = tilesToProcess.RemoveAll(go => !CanMaskTile(go));
            if (tilesToProcess.Count == 0)
            {
                return;
            }

            DPT_UndoUtility.BeginStroke();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Fill Biome On Mask");
            RecordMaskUndo(ui != null ? ui : DPT_Vertex3DTerrainUI.Instance, "Fill Biome On Mask");

            List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            DPT_UndoUtility.RecordTilesUndo(allTiles, "Fill Biome On Mask");

            if (ui == null) ui = DPT_Vertex3DTerrainUI.Instance;
            if (ui != null)
            {
                ui.EnsureTargetObjectInTiles(allTiles);
            }

            Dictionary<GameObject, HashSet<int>> selection = new();
            foreach (GameObject tileGo in tilesToProcess)
            {
                selection[tileGo] = maskedFacesByTile[tileGo];
            }

            _ = DPT_MaskedFaceUtility.PaintFaces(allTiles, selection, activeGroundID,
                maskPaintEdges == MaskPaintEdgeMode.Blended,
                ui != null && ui.brushSettings != null ? ui.brushSettings.pipelineMode : SurfacePipelineMode.TerrainAtlas,
                ui != null ? ui.groundLibrary : null);
            if (ui != null && ui.groundLibrary != null)
            {
                DPT_SurfaceMeshProcessor.UpdateSeamBlendWeightsRealtime(allTiles, ui.groundLibrary);
            }

            SaveMaskState();
            Undo.CollapseUndoOperations(undoGroup);
            SceneView.RepaintAll();
        }

        public void ExecuteSubdivide(DPT_Vertex3DTerrainUI ui = null)
        {
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            List<GameObject> tilesToProcess = new(maskedFacesByTile.Keys);
            _ = tilesToProcess.RemoveAll(go => !CanMaskTile(go));
            if (tilesToProcess.Count == 0)
            {
                return;
            }

            if (ui == null)
            {
                ui = DPT_Vertex3DTerrainUI.Instance;
            }

            bool isSmooth = ResolveSmoothShading(ui);

            DPT_UndoUtility.BeginStroke();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Subdivide Mask Selection");
            RecordMaskUndo(ui != null ? ui : DPT_Vertex3DTerrainUI.Instance, "Subdivide Mask Selection");

            List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            DPT_UndoUtility.RecordTilesUndo(allTiles, "Subdivide Mask Selection");

            foreach (GameObject tileGo in tilesToProcess)
            {
                if (tileGo != null && tileGo.TryGetComponent<MeshFilter>(out MeshFilter mf) && mf.sharedMesh != null)
                {
                    if (maskedFacesByTile.TryGetValue(tileGo, out HashSet<int> tris) && tris.Count > 0)
                    {
                        DPT_SurfaceSculptUtility.SubdivideMaskedFaces(tileGo, mf.sharedMesh, tris, isSmooth);
                    }
                }
            }
            allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            if (ui != null)
            {
                ui.EnsureTargetObjectInTiles(allTiles);
            }
            ReapplyTerrainShading(allTiles, isSmooth);

            maskedFacesByTile.Clear();
            SaveMaskState();
            Undo.CollapseUndoOperations(undoGroup);
            SceneView.RepaintAll();
        }

        private static Dictionary<GameObject, HashSet<int>> BuildPermanentBoundaryFacesSnapshot(
            List<GameObject> tilesToProcess)
        {
            Dictionary<GameObject, HashSet<int>> protectedFacesByTile = new();
            if (tilesToProcess == null || tilesToProcess.Count == 0)
            {
                return protectedFacesByTile;
            }
            for (int ti = 0; ti < tilesToProcess.Count; ti++)
            {
                GameObject tileGo = tilesToProcess[ti];
                if (tileGo == null ||
                    !tileGo.TryGetComponent(out MeshFilter mf) ||
                    mf.sharedMesh == null)
                {
                    continue;
                }

                Mesh mesh = mf.sharedMesh;
                HashSet<int> protectedVerts =
                    DPT_TileSeamLedger.GetPermanentBoundaryVertexIndices(tileGo, mesh);

                if (protectedVerts == null || protectedVerts.Count == 0)
                {
                    continue;
                }

                int[] meshTriangles = mesh.triangles;
                int triCount = meshTriangles.Length / 3;
                HashSet<int> protectedFaces = new();

                for (int tri = 0; tri < triCount; tri++)
                {
                    int baseIndex = tri * 3;
                    int i0 = meshTriangles[baseIndex];
                    int i1 = meshTriangles[baseIndex + 1];
                    int i2 = meshTriangles[baseIndex + 2];

                    if (protectedVerts.Contains(i0) ||
                        protectedVerts.Contains(i1) ||
                        protectedVerts.Contains(i2))
                    {
                        _ = protectedFaces.Add(tri);
                    }
                }

                if (protectedFaces.Count > 0)
                {
                    protectedFacesByTile[tileGo] = protectedFaces;
                }
            }

            return protectedFacesByTile;
        }

        private static void RemoveTunnelNodesOrphanedByDeletion(
            GameObject tileGo,
            Mesh mesh,
            HashSet<int> deletableFaces)
        {
            if (tileGo == null || mesh == null || deletableFaces == null || deletableFaces.Count == 0)
            {
                return;
            }

            int[] meshTriangles = mesh.triangles;
            int triCount = meshTriangles.Length / 3;
            HashSet<int> remainingReferencedVerts = new();

            for (int t = 0; t < triCount; t++)
            {
                if (deletableFaces.Contains(t))
                {
                    continue;
                }

                int baseIndex = t * 3;
                _ = remainingReferencedVerts.Add(meshTriangles[baseIndex]);
                _ = remainingReferencedVerts.Add(meshTriangles[baseIndex + 1]);
                _ = remainingReferencedVerts.Add(meshTriangles[baseIndex + 2]);
            }

            List<TileSeam> seams = DPT_TileSeamLedger.GetSeamsForTile(tileGo);
            string tileName = tileGo.name;

            for (int s = 0; s < seams.Count; s++)
            {
                TileSeam seam = seams[s];
                if (seam == null || seam.featureNodes == null || seam.featureNodes.Count == 0)
                {
                    continue;
                }

                bool isTileA =
                    seam.tileAGo == tileGo ||
                    seam.tileAName == tileName;

                bool isTileB =
                    seam.tileBGo == tileGo ||
                    seam.tileBName == tileName;

                if (!isTileA && !isTileB)
                {
                    continue;
                }

                for (int n = seam.featureNodes.Count - 1; n >= 0; n--)
                {
                    SeamNode node = seam.featureNodes[n];
                    if (node == null)
                    {
                        seam.featureNodes.RemoveAt(n);
                        continue;
                    }

                    List<int> indices =
                        isTileA
                            ? node.vertIndicesA
                            : node.vertIndicesB;

                    if (indices == null || indices.Count == 0)
                    {
                        continue;
                    }

                    bool stillReferenced = false;
                    for (int i = 0; i < indices.Count; i++)
                    {
                        if (remainingReferencedVerts.Contains(indices[i]))
                        {
                            stillReferenced = true;
                            break;
                        }
                    }

                    if (!stillReferenced)
                    {
                        seam.featureNodes.RemoveAt(n);
                    }
                }
            }
        }

        private static void RemoveTunnelNodesClosedByFill(
            GameObject tileGo,
            HashSet<int> filledBoundaryVerts)
        {
            if (tileGo == null || filledBoundaryVerts == null || filledBoundaryVerts.Count == 0)
            {
                return;
            }

            List<TileSeam> seams = DPT_TileSeamLedger.GetSeamsForTile(tileGo);
            string tileName = tileGo.name;

            for (int s = 0; s < seams.Count; s++)
            {
                TileSeam seam = seams[s];
                if (seam == null || seam.featureNodes == null || seam.featureNodes.Count == 0)
                {
                    continue;
                }

                bool isTileA = seam.tileAGo != null
                    ? seam.tileAGo == tileGo
                    : seam.tileAName == tileName;

                bool isTileB = seam.tileBGo != null
                    ? seam.tileBGo == tileGo
                    : seam.tileBName == tileName;

                if (isTileA == isTileB)
                {
                    continue;
                }

                for (int n = seam.featureNodes.Count - 1; n >= 0; n--)
                {
                    SeamNode node = seam.featureNodes[n];
                    if (node == null)
                    {
                        seam.featureNodes.RemoveAt(n);
                        continue;
                    }

                    List<int> indices = isTileA ? node.vertIndicesA : node.vertIndicesB;
                    if (indices == null || indices.Count == 0)
                    {
                        continue;
                    }

                    bool touchedByFilledLoop = false;
                    for (int i = 0; i < indices.Count; i++)
                    {
                        if (filledBoundaryVerts.Contains(indices[i]))
                        {
                            touchedByFilledLoop = true;
                            break;
                        }
                    }

                    if (touchedByFilledLoop)
                    {
                        seam.featureNodes.RemoveAt(n);
                    }
                }
            }
        }

        public void ExecuteFillHoles(DPT_Vertex3DTerrainUI ui = null)
        {
            if (!CanGenerateWithEditingMask(ui)) return;
            List<GameObject> tilesToProcess = new(maskedFacesByTile.Keys);
            _ = tilesToProcess.RemoveAll(go => !CanMaskTile(go));
            if (tilesToProcess.Count == 0)
            {
                return;
            }

            if (ui == null)
            {
                ui = DPT_Vertex3DTerrainUI.Instance;
            }

            DPT_UndoUtility.BeginStroke();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Fill Selected Hole(s)");
            RecordMaskUndo(ui, "Fill Selected Hole(s)");
            ClearPausedEditingMaskForTopology(ui);

            List<DPT_GroundBrushUtility.TerrainTileContext> allTiles =
                DPT_GroundBrushUtility.GetAllActiveTerrainTiles();

            if (ui != null)
            {
                ui.EnsureTargetObjectInTiles(allTiles);
            }

            DPT_UndoUtility.RecordTilesUndo(allTiles, "Fill Selected Hole(s)");

            bool isSmooth = ResolveSmoothShading(ui);

            List<GameObject> actuallyChanged = new();
            HashSet<string> ledgerFoldersTouched = new();

            foreach (GameObject tileGo in tilesToProcess)
            {
                if (tileGo == null ||
                    !tileGo.TryGetComponent(out MeshFilter mf) ||
                    mf.sharedMesh == null)
                {
                    continue;
                }

                if (!maskedFacesByTile.TryGetValue(tileGo, out HashSet<int> selectedFaces) ||
                    selectedFaces == null ||
                    selectedFaces.Count == 0)
                {
                    continue;
                }

                int triCount = mf.sharedMesh.triangles.Length / 3;
                _ = selectedFaces.RemoveWhere(t => t < 0 || t >= triCount);
                if (selectedFaces.Count == 0)
                {
                    continue;
                }

                string terrainFolder =
                    DPT_TileSeamLedger.GetTerrainFolderForTile(tileGo);

                if (!string.IsNullOrEmpty(terrainFolder) &&
                    ledgerFoldersTouched.Add(terrainFolder))
                {
                    DPT_TileSeamLedger.RecordLedgerUndo(
                        terrainFolder,
                        "Fill Selected Hole(s)");
                }

                HashSet<int> newCapFaces =
                    DPT_SurfaceSculptUtility.FillMaskedHoles(
                        tileGo,
                        mf.sharedMesh,
                        selectedFaces,
                        out HashSet<int> filledBoundaryVerts);

                if (newCapFaces == null || newCapFaces.Count == 0)
                {
                    continue;
                }

                RemoveTunnelNodesClosedByFill(tileGo, filledBoundaryVerts);

                DPT_SurfaceSculptUtility.FinalizeMeshTopology(
                    mf.sharedMesh,
                    tileGo.transform,
                    isSmooth);
                maskedFacesByTile[tileGo] = newCapFaces;
                actuallyChanged.Add(tileGo);
            }

            SaveMaskState();

            if (actuallyChanged.Count > 0)
            {
                allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();

                if (ui != null)
                {
                    ui.EnsureTargetObjectInTiles(allTiles);
                }

                DPT_TileSeamLedger.SynchronizeSeams(allTiles, isSmooth);
                DPT_TileSeamLedger.SynchronizeSeamBiomes(allTiles);
                ReapplyTerrainShading(allTiles, isSmooth);
                DPT_TileSeamLedger.PruneDeadSeamNodes();

                foreach (string folder in ledgerFoldersTouched)
                {
                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                }

                if (ui != null && ui.groundLibrary != null)
                {
                    DPT_SurfaceMeshProcessor.UpdateSeamBlendWeightsRealtime(
                        allTiles,
                        ui.groundLibrary);
                }

                DPT_GroundBrushUtility.MarkTileCacheDirty();
            }

            Undo.CollapseUndoOperations(undoGroup);
            SceneView.RepaintAll();
            if (ui != null)
            {
                ui.Repaint();
            }
        }

        public void ExecuteDeleteFaces(DPT_Vertex3DTerrainUI ui = null)
        {
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            List<GameObject> tilesToProcess = new(maskedFacesByTile.Keys);
            _ = tilesToProcess.RemoveAll(go => !CanMaskTile(go));
            if (tilesToProcess.Count == 0)
            {
                return;
            }

            if (ui == null)
            {
                ui = DPT_Vertex3DTerrainUI.Instance;
            }

            DPT_UndoUtility.BeginStroke();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Delete Masked Faces");

            RecordMaskUndo(ui, "Delete Masked Faces");

            List<DPT_GroundBrushUtility.TerrainTileContext> allTiles =
                DPT_GroundBrushUtility.GetAllActiveTerrainTiles();

            if (ui != null)
            {
                ui.EnsureTargetObjectInTiles(allTiles);
            }

            DPT_UndoUtility.RecordTilesUndo(allTiles, "Delete Masked Faces");

            bool isSmooth = ResolveSmoothShading(ui);

            List<GameObject> actuallyChanged = new();
            HashSet<string> ledgerFoldersTouched = new();
            Dictionary<GameObject, HashSet<int>> protectedSeamFacesByTile =
                BuildPermanentBoundaryFacesSnapshot(tilesToProcess);

            foreach (GameObject tileGo in tilesToProcess)
            {
                if (tileGo == null ||
                    !tileGo.TryGetComponent(out MeshFilter mf) ||
                    mf.sharedMesh == null)
                {
                    continue;
                }

                if (!maskedFacesByTile.TryGetValue(tileGo, out HashSet<int> tris) ||
                    tris == null ||
                    tris.Count == 0)
                {
                    continue;
                }

                int[] meshTriangles = mf.sharedMesh.triangles;
                int triCount = meshTriangles.Length / 3;
                _ = tris.RemoveWhere(t => t < 0 || t >= triCount);
                if (tris.Count == 0)
                {
                    continue;
                }

                _ = protectedSeamFacesByTile.TryGetValue(
                    tileGo,
                    out HashSet<int> protectedSeamFaces);

                HashSet<int> deletableFaces = new();

                foreach (int tri in tris)
                {
                    int baseIndex = tri * 3;
                    if (baseIndex < 0 || baseIndex + 2 >= meshTriangles.Length)
                    {
                        continue;
                    }

                    if (protectedSeamFaces == null || !protectedSeamFaces.Contains(tri))
                    {
                        _ = deletableFaces.Add(tri);
                    }
                }

                deletableFaces = DPT_EditingMaskUtility.ConstrainFaces(mf.sharedMesh, deletableFaces);
                if (deletableFaces.Count == 0)
                {
                    continue;
                }

                string terrainFolder =
                    DPT_TileSeamLedger.GetTerrainFolderForTile(tileGo);

                if (!string.IsNullOrEmpty(terrainFolder) &&
                    ledgerFoldersTouched.Add(terrainFolder))
                {
                    DPT_TileSeamLedger.RecordLedgerUndo(
                        terrainFolder,
                        "Delete Masked Faces");
                }
                RemoveTunnelNodesOrphanedByDeletion(
                    tileGo,
                    mf.sharedMesh,
                    deletableFaces);

                DPT_SurfaceSculptUtility.DeleteMaskedFaces(
                    tileGo,
                    mf.sharedMesh,
                    deletableFaces,
                    isSmooth);

                actuallyChanged.Add(tileGo);
            }
            maskedFacesByTile.Clear();
            SaveMaskState();

            if (actuallyChanged.Count > 0)
            {
                allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();

                if (ui != null)
                {
                    ui.EnsureTargetObjectInTiles(allTiles);
                }

                DPT_TileSeamLedger.SynchronizeSeams(allTiles, isSmooth);
                DPT_TileSeamLedger.SynchronizeSeamBiomes(allTiles);
                ReapplyTerrainShading(allTiles, isSmooth);
                DPT_TileSeamLedger.PruneDeadSeamNodes();

                foreach (string folder in ledgerFoldersTouched)
                {
                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                }

                if (ui != null && ui.groundLibrary != null)
                {
                    DPT_SurfaceMeshProcessor.UpdateSeamBlendWeightsRealtime(
                        allTiles,
                        ui.groundLibrary);
                }

                DPT_GroundBrushUtility.MarkTileCacheDirty();
            }

            Undo.CollapseUndoOperations(undoGroup);
            SceneView.RepaintAll();
            if (ui != null)
            {
                ui.Repaint();
            }
        }

        public void ModifyMaskBoundary(EditorWindow undoTarget, bool grow)
        {
            RecordMaskUndo(undoTarget, grow ? "Grow Face Mask" : "Shrink Face Mask");
            List<GameObject> tilesToProcess = new(maskedFacesByTile.Keys);
            _ = tilesToProcess.RemoveAll(go => !CanMaskTile(go));

            const float tol = 0.005f;
            const float invTol = 1f / tol;
            static Vector3Int WorldKey(Vector3 wp)
            {
                return new(
                    Mathf.RoundToInt(wp.x * invTol),
                    Mathf.RoundToInt(wp.y * invTol),
                    Mathf.RoundToInt(wp.z * invTol));
            }

            List<Vector3> boundaryVerts = new();

            foreach (GameObject tileGo in tilesToProcess)
            {
                if (tileGo == null || !tileGo.TryGetComponent<MeshFilter>(out MeshFilter mf) || mf.sharedMesh == null)
                {
                    continue;
                }

                if (!maskedFacesByTile.TryGetValue(tileGo, out HashSet<int> current))
                {
                    continue;
                }

                Matrix4x4 mat = tileGo.transform.localToWorldMatrix;
                Mesh mesh = mf.sharedMesh;
                boundaryVerts.Clear();
                mesh.GetVertices(boundaryVerts);
                int[] tris = mesh.triangles;
                int triCount = tris.Length / 3;
                Dictionary<Vector3Int, List<int>> posToTris = new();
                for (int t = 0; t < triCount; t++)
                {
                    for (int c = 0; c < 3; c++)
                    {
                        int v = tris[(t * 3) + c];
                        if (v >= boundaryVerts.Count)
                        {
                            continue;
                        }

                        Vector3Int key = WorldKey(mat.MultiplyPoint3x4(boundaryVerts[v]));
                        if (!posToTris.TryGetValue(key, out List<int> list))
                        {
                            list = new List<int>();
                            posToTris[key] = list;
                        }
                        list.Add(t);
                    }
                }

                if (grow)
                {
                    HashSet<int> next = new(current);
                    foreach (int t in current)
                    {
                        for (int c = 0; c < 3; c++)
                        {
                            int v = tris[(t * 3) + c];
                            if (v >= boundaryVerts.Count)
                            {
                                continue;
                            }

                            Vector3Int key = WorldKey(mat.MultiplyPoint3x4(boundaryVerts[v]));
                            if (posToTris.TryGetValue(key, out List<int> nbrs))
                            {
                                for (int n = 0; n < nbrs.Count; n++)
                                {
                                    _ = next.Add(nbrs[n]);
                                }
                            }
                        }
                    }
                    maskedFacesByTile[tileGo] = next;
                }
                else
                {
                    HashSet<int> next = new(current);
                    foreach (int t in current)
                    {
                        bool isBoundary = false;
                        for (int c = 0; c < 3; c++)
                        {
                            int v = tris[(t * 3) + c];
                            if (v >= boundaryVerts.Count)
                            {
                                continue;
                            }

                            Vector3Int key = WorldKey(mat.MultiplyPoint3x4(boundaryVerts[v]));
                            if (posToTris.TryGetValue(key, out List<int> nbrs))
                            {
                                for (int n = 0; n < nbrs.Count; n++)
                                {
                                    if (!current.Contains(nbrs[n]))
                                    {
                                        isBoundary = true;
                                        break;
                                    }
                                }
                            }
                            if (isBoundary)
                            {
                                break;
                            }
                        }
                        if (isBoundary)
                        {
                            _ = next.Remove(t);
                        }
                    }
                    if (next.Count == 0)
                    {
                        _ = maskedFacesByTile.Remove(tileGo);
                    }
                    else
                    {
                        maskedFacesByTile[tileGo] = next;
                    }
                }
            }

            SaveMaskState();
            SceneView.RepaintAll();
        }
        private static List<HashSet<int>> GetConnectedMaskRegions(
            IReadOnlyList<Vector3> verts,
            IReadOnlyList<int> tris,
            HashSet<int> selectedTriangles)
        {
            List<HashSet<int>> regions = new();

            if (verts == null ||
                tris == null ||
                selectedTriangles == null ||
                selectedTriangles.Count == 0)
            {
                return regions;
            }

            Dictionary<
                (Vector3Int, Vector3Int),
                List<int>> edgeToTriangles = new();

            static (Vector3Int, Vector3Int) EdgeKey(
                Vector3Int a,
                Vector3Int b)
            {
                bool aFirst =
                    a.x < b.x ||
                    (a.x == b.x &&
                     (a.y < b.y ||
                      (a.y == b.y && a.z <= b.z)));

                return aFirst ? (a, b) : (b, a);
            }

            void AddEdge(
                Vector3Int a,
                Vector3Int b,
                int tri)
            {
                if (a == b)
                {
                    return;
                }

                (Vector3Int, Vector3Int) key =
                    EdgeKey(a, b);

                if (!edgeToTriangles.TryGetValue(
                        key,
                        out List<int> list))
                {
                    list = new List<int>();
                    edgeToTriangles[key] = list;
                }

                list.Add(tri);
            }

            HashSet<int> validTriangles = new();

            foreach (int tri in selectedTriangles)
            {
                int baseI = tri * 3;

                if (baseI < 0 ||
                    baseI + 2 >= tris.Count)
                {
                    continue;
                }

                int i0 = tris[baseI];
                int i1 = tris[baseI + 1];
                int i2 = tris[baseI + 2];

                if (i0 < 0 || i0 >= verts.Count ||
                    i1 < 0 || i1 >= verts.Count ||
                    i2 < 0 || i2 >= verts.Count)
                {
                    continue;
                }

                _ = validTriangles.Add(tri);

                Vector3Int k0 =
                    DPT_ArchFootprintTopology.PositionKey(
                        verts[i0]);

                Vector3Int k1 =
                    DPT_ArchFootprintTopology.PositionKey(
                        verts[i1]);

                Vector3Int k2 =
                    DPT_ArchFootprintTopology.PositionKey(
                        verts[i2]);

                AddEdge(k0, k1, tri);
                AddEdge(k1, k2, tri);
                AddEdge(k2, k0, tri);
            }

            Dictionary<int, HashSet<int>> neighbours = new();

            foreach (int tri in validTriangles)
            {
                neighbours[tri] = new HashSet<int>();
            }

            foreach (List<int> sharing in edgeToTriangles.Values)
            {
                if (sharing.Count < 2)
                {
                    continue;
                }

                for (int a = 0; a < sharing.Count; a++)
                {
                    for (int b = a + 1; b < sharing.Count; b++)
                    {
                        int triA = sharing[a];
                        int triB = sharing[b];

                        if (triA == triB)
                        {
                            continue;
                        }

                        _ = neighbours[triA].Add(triB);
                        _ = neighbours[triB].Add(triA);
                    }
                }
            }

            HashSet<int> visited = new();

            foreach (int start in validTriangles)
            {
                if (!visited.Add(start))
                {
                    continue;
                }

                HashSet<int> region = new();
                Queue<int> queue = new();
                queue.Enqueue(start);

                while (queue.Count > 0)
                {
                    int current = queue.Dequeue();
                    _ = region.Add(current);

                    foreach (int next in neighbours[current])
                    {
                        if (visited.Add(next))
                        {
                            queue.Enqueue(next);
                        }
                    }
                }

                if (region.Count > 0)
                {
                    regions.Add(region);
                }
            }

            return regions;
        }
        public void InvertMask(EditorWindow undoTarget)
        {
            RecordMaskUndo(undoTarget, "Invert Face Mask");
            List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();

            for (int i = 0; i < allTiles.Count; i++)
            {
                DPT_GroundBrushUtility.TerrainTileContext tc = allTiles[i];
                if (tc.mesh == null || tc.gameObject == null || !CanMaskTile(tc.gameObject))
                {
                    continue;
                }

                int triCount = tc.mesh.triangles.Length / 3;
                _ = maskedFacesByTile.TryGetValue(tc.gameObject, out HashSet<int> current);

                HashSet<int> inverted = new();
                for (int t = 0; t < triCount; t++)
                {
                    if (current == null || !current.Contains(t))
                    {
                        _ = inverted.Add(t);
                    }
                }

                if (inverted.Count > 0)
                {
                    maskedFacesByTile[tc.gameObject] = inverted;
                }
                else
                {
                    _ = maskedFacesByTile.Remove(tc.gameObject);
                }
            }

            SaveMaskState();
            SceneView.RepaintAll();
        }

        public void DrawFaceMaskSceneView(List<DPT_GroundBrushUtility.TerrainTileContext> allTiles, SceneView sceneView, DPT_Vertex3DTerrainUI ui)
        {
            Event e = Event.current;
            DPT_MaskedFaceUtility.UpdateMaskWorklight(sceneView, false, Vector3.zero, Vector3.up);
            Color brushColor = ui.brushSettings != null ? ui.brushSettings.geometryBrushColor : DPT_Vertex3DTerrainUI.LightLimeGreen;
            int controlID = GUIUtility.GetControlID("DPT_FaceMaskTool".GetHashCode(), FocusType.Passive);
            bool cameraNavigation = e.alt || DPT_TerrainHotkeys.IsFlyCameraActive;
            if (cameraNavigation && e.type != EventType.Repaint)
            {
                return;
            }

            if (!cameraNavigation)
            {
                HandleUtility.AddDefaultControl(controlID);
            }

            if (DPT_Vertex3DTerrainUI.Instance == null && e.type == EventType.KeyDown &&
                !DPT_TerrainHotkeys.IsRecording && !DPT_TerrainHotkeys.IsFlyCameraActive &&
                !DPT_TerrainHotkeys.IsTextInputActive &&
                TotalMaskedFaceCount > 0)
            {
                if (DPT_TerrainHotkeys.Matches("mask.Delete", e, DPT_TerrainHotkeys.Context.Mask))
                {
                    ExecuteDeleteFaces(ui);
                    e.Use();
                    sceneView.Repaint();
                    if (ui != null)
                    {
                        ui.Repaint();
                    }
                    return;
                }

                if (DPT_TerrainHotkeys.Matches("mask.Clear", e, DPT_TerrainHotkeys.Context.Mask))
                {
                    ClearMask(ui);
                    e.Use();
                    sceneView.Repaint();
                    if (ui != null)
                    {
                        ui.Repaint();
                    }
                    return;
                }
            }

            DrawMaskTransformHandles(allTiles, sceneView, ui);

            if (e.type == EventType.Repaint && maskedFacesByTile.Count > 0)
            {
                ApplyMaskWireMaterial(UnityEngine.Rendering.CompareFunction.LessEqual);
                GL.PushMatrix();

                foreach (KeyValuePair<GameObject, HashSet<int>> kvp in maskedFacesByTile)
                {
                    GameObject tileGo = kvp.Key;
                    HashSet<int> tris = kvp.Value;
                    if (tileGo == null ||
                        !tileGo.activeInHierarchy ||
                        !CanMaskTile(tileGo) ||
                        tris == null ||
                        tris.Count == 0)
                    {
                        continue;
                    }

                    if (!tileGo.TryGetComponent<MeshFilter>(out MeshFilter mf) || mf.sharedMesh == null)
                    {
                        continue;
                    }

                    Mesh m = mf.sharedMesh;
                    s_MaskVertsBuffer.Clear();
                    s_MaskTrisBuffer.Clear();
                    m.GetVertices(s_MaskVertsBuffer);
                    m.GetTriangles(s_MaskTrisBuffer, 0);
                    Matrix4x4 mat = tileGo.transform.localToWorldMatrix;
                    int triLimit = s_MaskTrisBuffer.Count;

                    GL.Begin(GL.TRIANGLES);
                    GL.Color(new Color(brushColor.r, brushColor.g, brushColor.b, brushColor.a * 0.55f));
                    foreach (int triIdx in tris)
                    {
                        int baseI = triIdx * 3;
                        if (baseI + 2 < triLimit)
                        {
                            Vector3 p0 = mat.MultiplyPoint3x4(s_MaskVertsBuffer[s_MaskTrisBuffer[baseI]]);
                            Vector3 p1 = mat.MultiplyPoint3x4(s_MaskVertsBuffer[s_MaskTrisBuffer[baseI + 1]]);
                            Vector3 p2 = mat.MultiplyPoint3x4(s_MaskVertsBuffer[s_MaskTrisBuffer[baseI + 2]]);
                            Vector3 fn = Vector3.Cross(p1 - p0, p2 - p0).normalized * 0.02f;

                            Vector3 o0 = p0 + fn;
                            Vector3 o1 = p1 + fn;
                            Vector3 o2 = p2 + fn;

                            GL.Vertex(o0); GL.Vertex(o1); GL.Vertex(o2);
                            GL.Vertex(o0); GL.Vertex(o2); GL.Vertex(o1);
                        }
                    }
                    GL.End();

                    GL.Begin(GL.LINES);
                    GL.Color(new Color(brushColor.r, brushColor.g, brushColor.b, brushColor.a * 0.95f));
                    foreach (int triIdx in tris)
                    {
                        int baseI = triIdx * 3;
                        if (baseI + 2 < triLimit)
                        {
                            Vector3 p0 = mat.MultiplyPoint3x4(s_MaskVertsBuffer[s_MaskTrisBuffer[baseI]]);
                            Vector3 p1 = mat.MultiplyPoint3x4(s_MaskVertsBuffer[s_MaskTrisBuffer[baseI + 1]]);
                            Vector3 p2 = mat.MultiplyPoint3x4(s_MaskVertsBuffer[s_MaskTrisBuffer[baseI + 2]]);
                            Vector3 fn = Vector3.Cross(p1 - p0, p2 - p0).normalized * 0.02f;

                            Vector3 o0 = p0 + fn;
                            Vector3 o1 = p1 + fn;
                            Vector3 o2 = p2 + fn;

                            GL.Vertex(o0); GL.Vertex(o1);
                            GL.Vertex(o1); GL.Vertex(o2);
                            GL.Vertex(o2); GL.Vertex(o0);
                        }
                    }
                    GL.End();
                }

                GL.PopMatrix();
                if (maskTransformMode != MaskTransformMode.Select) return;

                if (extrudeShapeMode == ExtrudeShapeMode.Pillar)
                {
                    Handles.color = new Color(0.3f, 1f, 0.4f, 0.9f);

                    foreach (KeyValuePair<GameObject, HashSet<int>> kvp in maskedFacesByTile)
                    {
                        GameObject tileGo = kvp.Key;
                        if (tileGo == null ||
                            !tileGo.activeInHierarchy ||
                            !CanMaskTile(tileGo) ||
                            kvp.Value == null ||
                            kvp.Value.Count == 0)
                        {
                            continue;
                        }

                        if (!tileGo.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null)
                        {
                            continue;
                        }

                        Mesh mesh = mf.sharedMesh;
                        s_HoverVertsBuffer.Clear();
                        s_HoverTrisBuffer.Clear();
                        mesh.GetVertices(s_HoverVertsBuffer);
                        mesh.GetTriangles(s_HoverTrisBuffer, 0);
                        Matrix4x4 mat = tileGo.transform.localToWorldMatrix;

                        List<HashSet<int>> regions = GetConnectedMaskRegions(
                            s_HoverVertsBuffer,
                            s_HoverTrisBuffer,
                            kvp.Value);

                        foreach (HashSet<int> region in regions)
                        {
                            Vector3 centroid = Vector3.zero;
                            Vector3 normal = Vector3.zero;
                            int count = 0;

                            foreach (int tri in region)
                            {
                                int baseI = tri * 3;
                                if (baseI < 0 || baseI + 2 >= s_HoverTrisBuffer.Count)
                                {
                                    continue;
                                }

                                int i0 = s_HoverTrisBuffer[baseI];
                                int i1 = s_HoverTrisBuffer[baseI + 1];
                                int i2 = s_HoverTrisBuffer[baseI + 2];

                                if (i0 < 0 || i0 >= s_HoverVertsBuffer.Count ||
                                    i1 < 0 || i1 >= s_HoverVertsBuffer.Count ||
                                    i2 < 0 || i2 >= s_HoverVertsBuffer.Count)
                                {
                                    continue;
                                }

                                Vector3 p0 = mat.MultiplyPoint3x4(s_HoverVertsBuffer[i0]);
                                Vector3 p1 = mat.MultiplyPoint3x4(s_HoverVertsBuffer[i1]);
                                Vector3 p2 = mat.MultiplyPoint3x4(s_HoverVertsBuffer[i2]);

                                centroid += p0 + p1 + p2;
                                normal += Vector3.Cross(p1 - p0, p2 - p0);
                                count += 3;
                            }

                            if (count == 0)
                            {
                                continue;
                            }

                            centroid /= count;

                            Vector3 surfaceUp =
                                normal.sqrMagnitude > 1e-12f
                                    ? normal.normalized
                                    : Vector3.up;

                            Vector3 up =
                                pillarSettings.alignToSurface
                                    ? surfaceUp
                                    : Vector3.up;

                            Vector3 pillarTop =
                                centroid + (up * pillarSettings.height);

                            Handles.DrawWireDisc(centroid, up, 1f);
                            Handles.DrawWireDisc(pillarTop, up, 1f * pillarSettings.taper);
                            Handles.DrawLine(centroid, pillarTop);
                        }
                    }
                }
                else
                {
                    Vector3 previewCentroid = Vector3.zero;
                    Vector3 previewNormal = Vector3.zero;
                    int previewVertCount = 0;

                    foreach (KeyValuePair<GameObject, HashSet<int>> kvp in maskedFacesByTile)
                    {
                        GameObject tileGo = kvp.Key;
                        if (tileGo == null ||
                            !tileGo.activeInHierarchy ||
                            !CanMaskTile(tileGo) ||
                            kvp.Value == null ||
                            kvp.Value.Count == 0)
                        {
                            continue;
                        }

                        if (!tileGo.TryGetComponent(out MeshFilter mf) || mf.sharedMesh == null)
                        {
                            continue;
                        }

                        Matrix4x4 mat = tileGo.transform.localToWorldMatrix;
                        Mesh previewMesh = mf.sharedMesh;
                        s_HoverVertsBuffer.Clear();
                        s_HoverTrisBuffer.Clear();
                        previewMesh.GetVertices(s_HoverVertsBuffer);
                        previewMesh.GetTriangles(s_HoverTrisBuffer, 0);
                        int tLimit = s_HoverTrisBuffer.Count;

                        foreach (int tri in kvp.Value)
                        {
                            int baseI = tri * 3;
                            if (baseI + 2 < tLimit)
                            {
                                Vector3 p0 = mat.MultiplyPoint3x4(s_HoverVertsBuffer[s_HoverTrisBuffer[baseI]]);
                                Vector3 p1 = mat.MultiplyPoint3x4(s_HoverVertsBuffer[s_HoverTrisBuffer[baseI + 1]]);
                                Vector3 p2 = mat.MultiplyPoint3x4(s_HoverVertsBuffer[s_HoverTrisBuffer[baseI + 2]]);
                                previewCentroid += p0 + p1 + p2;
                                previewNormal += Vector3.Cross(p1 - p0, p2 - p0);
                                previewVertCount += 3;
                            }
                        }
                    }

                    if (previewVertCount > 0)
                    {
                        previewCentroid /= previewVertCount;
                        Vector3 previewUp =
                            previewNormal.sqrMagnitude > 1e-12f
                                ? previewNormal.normalized
                                : Vector3.up;

                        if (extrudeShapeMode == ExtrudeShapeMode.Arch)
                        {
                            Handles.color = new Color(1f, 0.6f, 0.1f, 0.9f);
                            Vector3 up = archSettings.alignToSurface ? previewUp : Vector3.up;
                            Vector3 archApex = previewCentroid + (up * archSettings.height);
                            Handles.DrawWireDisc(
                                archApex,
                                up,
                                HandleUtility.GetHandleSize(archApex) * 0.4f);
                            Handles.DrawLine(previewCentroid, archApex);
                        }
                        else if (extrudeShapeMode == ExtrudeShapeMode.Boulder)
                        {
                            Handles.color = new Color(0.9f, 0.4f, 1f, 0.9f);
                            Vector3 boulderApex =
                                previewCentroid + (Vector3.up * boulderSettings.height);
                            Handles.DrawWireDisc(
                                boulderApex,
                                Vector3.up,
                                HandleUtility.GetHandleSize(boulderApex) * 0.3f);
                            Handles.DrawLine(previewCentroid, boulderApex);
                        }
                    }
                }
            }
            if (cameraNavigation)
            {
                return;
            }

            if (maskTransformMode != MaskTransformMode.Select) return;

            if (e.control && e.button == 0)
            {
                if (e.type == EventType.MouseDown)
                {
                    _isMarqueeSelecting = true;
                    _marqueeStartPos = e.mousePosition;
                    GUIUtility.hotControl = controlID;
                    e.Use();
                }
                else if (e.type == EventType.MouseDrag && _isMarqueeSelecting)
                {
                    e.Use();
                    sceneView.Repaint();
                }
                else if (e.type == EventType.MouseUp && _isMarqueeSelecting)
                {
                    _isMarqueeSelecting = false;
                    GUIUtility.hotControl = 0;

                    RecordMaskUndo(ui, "Marquee Select Faces");
                    Rect rect = new(
                        Mathf.Min(_marqueeStartPos.x, e.mousePosition.x),
                        Mathf.Min(_marqueeStartPos.y, e.mousePosition.y),
                        Mathf.Abs(e.mousePosition.x - _marqueeStartPos.x),
                        Mathf.Abs(e.mousePosition.y - _marqueeStartPos.y)
                    );

                    if (rect.width > 5f && rect.height > 5f)
                    {
                        for (int i = 0; i < allTiles.Count; i++)
                        {
                            DPT_GroundBrushUtility.TerrainTileContext tc = allTiles[i];
                            if (tc.mesh == null || tc.gameObject == null || !CanMaskTile(tc.gameObject))
                            {
                                continue;
                            }

                            Mesh m = tc.mesh;
                            s_MaskVertsBuffer.Clear();
                            s_MaskTrisBuffer.Clear();
                            m.GetVertices(s_MaskVertsBuffer);
                            m.GetTriangles(s_MaskTrisBuffer, 0);
                            Matrix4x4 mat = tc.transform.localToWorldMatrix;
                            int triCount = s_MaskTrisBuffer.Count / 3;

                            if (!maskedFacesByTile.TryGetValue(tc.gameObject, out HashSet<int> set))
                            {
                                set = new HashSet<int>();
                                maskedFacesByTile[tc.gameObject] = set;
                            }

                            for (int t = 0; t < triCount; t++)
                            {
                                int baseI = t * 3;
                                Vector3 p0 = mat.MultiplyPoint3x4(s_MaskVertsBuffer[s_MaskTrisBuffer[baseI]]);
                                Vector3 p1 = mat.MultiplyPoint3x4(s_MaskVertsBuffer[s_MaskTrisBuffer[baseI + 1]]);
                                Vector3 p2 = mat.MultiplyPoint3x4(s_MaskVertsBuffer[s_MaskTrisBuffer[baseI + 2]]);
                                Vector3 center = (p0 + p1 + p2) / 3f;

                                Vector2 screenPt = HandleUtility.WorldToGUIPoint(center);
                                if (rect.Contains(screenPt) &&
                                    IsTriangleVisibleFromScene(
                                        tc.gameObject,
                                        m,
                                        t,
                                        p0,
                                        p1,
                                        p2,
                                        sceneView != null ? sceneView.camera : null,
                                        allTiles))
                                {
                                    _ = e.shift ? set.Remove(t) : set.Add(t);
                                }
                            }
                            if (set.Count == 0)
                            {
                                _ = maskedFacesByTile.Remove(tc.gameObject);
                            }
                        }
                    }

                    SaveMaskState();
                    e.Use();
                    ui.Repaint();
                    sceneView.Repaint();
                }

                if (e.type == EventType.Repaint && _isMarqueeSelecting)
                {
                    Handles.BeginGUI();
                    Rect rect = new(
                        Mathf.Min(_marqueeStartPos.x, e.mousePosition.x),
                        Mathf.Min(_marqueeStartPos.y, e.mousePosition.y),
                        Mathf.Abs(e.mousePosition.x - _marqueeStartPos.x),
                        Mathf.Abs(e.mousePosition.y - _marqueeStartPos.y)
                    );
                    EditorGUI.DrawRect(rect, new Color(brushColor.r, brushColor.g, brushColor.b, brushColor.a * 0.2f));

                    Vector3 p0 = new(rect.xMin, rect.yMin, 0f);
                    Vector3 p1 = new(rect.xMax, rect.yMin, 0f);
                    Vector3 p2 = new(rect.xMax, rect.yMax, 0f);
                    Vector3 p3 = new(rect.xMin, rect.yMax, 0f);

                    Handles.color = brushColor;
                    Handles.DrawLine(p0, p1);
                    Handles.DrawLine(p1, p2);
                    Handles.DrawLine(p2, p3);
                    Handles.DrawLine(p3, p0);
                    Handles.EndGUI();
                }
                return;
            }
            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            bool hasHit = false;
            Vector3 hitPos = Vector3.zero;
            Vector3 hitNorm = Vector3.up;
            int hitTri = -1;
            GameObject hitTile = null;
            Mesh hitMesh = null;

            bool blockedByNonSculptableTerrain = false;
            if (Physics.Raycast(ray, out RaycastHit pHit, 10000f))
            {
                if (DPT_GroundBrushUtility.IsTerrainTile(pHit.collider.gameObject))
                {
                    if (CanMaskTile(pHit.collider.gameObject))
                    {
                        hitTile = pHit.collider.gameObject;
                        hitMesh = pHit.collider.TryGetComponent<MeshFilter>(out MeshFilter mf) ? mf.sharedMesh : null;
                        hitPos = pHit.point;
                        hitNorm = pHit.normal;
                        hitTri = pHit.triangleIndex;
                        hasHit = hitMesh != null;
                    }
                    else
                    {
                        blockedByNonSculptableTerrain = true;
                    }
                }
            }

            if (!hasHit && !blockedByNonSculptableTerrain)
            {
                float bestDist = float.MaxValue;
                for (int i = 0; i < allTiles.Count; i++)
                {
                    DPT_GroundBrushUtility.TerrainTileContext tc = allTiles[i];
                    if (tc.mesh == null || tc.gameObject == null || !CanMaskTile(tc.gameObject))
                    {
                        continue;
                    }

                    if (DPT_GroundBrushUtility.RaycastMeshWorld(ray, tc.mesh, tc.transform, out Vector3 mPos, out Vector3 mNorm, out int mTri))
                    {
                        float d = (ray.origin - mPos).sqrMagnitude;
                        if (d < bestDist)
                        {
                            bestDist = d;
                            hitTile = tc.gameObject;
                            hitMesh = tc.mesh;
                            hitPos = mPos;
                            hitNorm = mNorm;
                            hitTri = mTri;
                            hasHit = true;
                        }
                    }
                }
            }

            if (hasHit)
            {
                DPT_MaskedFaceUtility.UpdateMaskWorklight(sceneView, true, hitPos, hitNorm);
                if (hitTile != null && ui.targetObject != hitTile)
                {
                    ui.targetObject = hitTile;
                }

                float radius = ui.brushSettings != null ? ui.brushSettings.GetGeometryRadius() : 2.0f;

                if (e.type == EventType.Repaint)
                {
                    if (maskSelectionMode == MaskSelectionMode.Brush)
                    {
                        Color col = e.shift ? new Color(1f, 0.25f, 0.25f, 0.85f) : brushColor;
                        BrushShape shape = ui.brushSettings != null ? ui.brushSettings.geometryShape : BrushShape.Circle;
                        DPT_GroundBrushUtility.DrawSingleBrushShape(hitPos, hitNorm, radius, shape, col);
                    }
                    else if (hitTri >= 0 && hitMesh != null && (hitTri * 3) + 2 < (int)hitMesh.GetIndexCount(0))
                    {
                        int hI = hitTri * 3;
                        s_HoverVertsBuffer.Clear();
                        s_HoverTrisBuffer.Clear();
                        hitMesh.GetVertices(s_HoverVertsBuffer);
                        hitMesh.GetTriangles(s_HoverTrisBuffer, 0);

                        Matrix4x4 hl2w = hitTile.transform.localToWorldMatrix;
                        Vector3 hp0 = hl2w.MultiplyPoint3x4(s_HoverVertsBuffer[s_HoverTrisBuffer[hI]]);
                        Vector3 hp1 = hl2w.MultiplyPoint3x4(s_HoverVertsBuffer[s_HoverTrisBuffer[hI + 1]]);
                        Vector3 hp2 = hl2w.MultiplyPoint3x4(s_HoverVertsBuffer[s_HoverTrisBuffer[hI + 2]]);
                        Vector3 hfn = Vector3.Cross(hp1 - hp0, hp2 - hp0).normalized * 0.025f;

                        Vector3 ho0 = hp0 + hfn;
                        Vector3 ho1 = hp1 + hfn;
                        Vector3 ho2 = hp2 + hfn;

                        ApplyMaskWireMaterial(UnityEngine.Rendering.CompareFunction.LessEqual);
                        GL.PushMatrix();
                        GL.Begin(GL.TRIANGLES);
                        GL.Color(e.shift ? new Color(1f, 0.2f, 0.2f, 0.45f) : new Color(brushColor.r, brushColor.g, brushColor.b, brushColor.a * 0.45f));
                        GL.Vertex(ho0); GL.Vertex(ho1); GL.Vertex(ho2);
                        GL.Vertex(ho0); GL.Vertex(ho2); GL.Vertex(ho1);
                        GL.End();

                        GL.Begin(GL.LINES);
                        GL.Color(e.shift ? new Color(1f, 0.4f, 0.4f, 0.95f) : new Color(brushColor.r, brushColor.g, brushColor.b, brushColor.a * 0.95f));
                        GL.Vertex(ho0); GL.Vertex(ho1);
                        GL.Vertex(ho1); GL.Vertex(ho2);
                        GL.Vertex(ho2); GL.Vertex(ho0);
                        GL.End();
                        GL.PopMatrix();
                    }
                }

                if (e.isScrollWheel && e.shift && !e.alt && !e.control && !e.command && !DPT_TerrainHotkeys.IsFlyCameraActive && ui.brushSettings != null)
                {
                    float delta = e.delta.y * 0.25f;
                    float curR = ui.brushSettings.GetGeometryRadius();
                    float newR = Mathf.Clamp(curR - delta, 0.2f, 50f);
                    ui.brushSettings.geometryRadius = newR;
                    ui.brushSettings.radius = newR;
                    ui.brushSettings.surfaceRadius = newR;
                    e.Use();
                    sceneView.Repaint();
                    ui.Repaint();
                }

                if (DPT_Vertex3DTerrainUI.Instance == null && !DPT_TerrainHotkeys.IsTextInputActive && e.type == EventType.KeyDown && !DPT_TerrainHotkeys.IsRecording && !DPT_TerrainHotkeys.IsFlyCameraActive)
                {
                    if (DPT_TerrainHotkeys.Matches("brush.RadiusDecrease", e) && ui.brushSettings != null)
                    {
                        float r = Mathf.Max(0.2f, ui.brushSettings.GetGeometryRadius() * 0.85f);
                        ui.brushSettings.geometryRadius = r;
                        ui.brushSettings.radius = r;
                        ui.brushSettings.surfaceRadius = r;
                        e.Use();
                        sceneView.Repaint();
                        ui.Repaint();
                    }
                    else if (DPT_TerrainHotkeys.Matches("brush.RadiusIncrease", e) && ui.brushSettings != null)
                    {
                        float r = Mathf.Min(50f, ui.brushSettings.GetGeometryRadius() * 1.15f);
                        ui.brushSettings.geometryRadius = r;
                        ui.brushSettings.radius = r;
                        ui.brushSettings.surfaceRadius = r;
                        e.Use();
                        sceneView.Repaint();
                        ui.Repaint();
                    }
                }

                if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
                {
                    GUIUtility.hotControl = controlID;
                    RecordMaskUndo(ui, "Modify Face Mask");

                    if (maskSelectionMode == MaskSelectionMode.SingleFace && hitTri >= 0 && hitTile != null)
                    {
                        if (e.shift)
                        {
                            RemoveFaceFromMask(hitTile, hitTri);
                        }
                        else
                        {
                            AddFaceToMask(hitTile, hitTri);
                        }
                    }
                    else if (maskSelectionMode == MaskSelectionMode.FloodIsland && hitTri >= 0 && hitTile != null && hitMesh != null)
                    {
                        if (!maskedFacesByTile.TryGetValue(hitTile, out HashSet<int> set))
                        {
                            set = new HashSet<int>();
                            maskedFacesByTile[hitTile] = set;
                        }
                        DPT_SurfaceSculptUtility.FloodSelectConnectedFaces(hitMesh, hitTri, 35.0f, set, e.shift);
                        if (set.Count == 0)
                        {
                            _ = maskedFacesByTile.Remove(hitTile);
                        }
                    }
                    else if (maskSelectionMode == MaskSelectionMode.Brush)
                    {
                        List<DPT_GroundBrushUtility.TerrainTileContext> nearTiles = DPT_GroundBrushUtility.GetIntersectingTerrainTiles(hitPos, radius);
                        if (nearTiles.Count == 0 && hitTile != null && hitMesh != null)
                        {
                            nearTiles.Add(new DPT_GroundBrushUtility.TerrainTileContext { gameObject = hitTile, mesh = hitMesh, transform = hitTile.transform });
                        }

                        BrushShape shape = ui.brushSettings != null ? ui.brushSettings.geometryShape : BrushShape.Circle;
                        for (int i = 0; i < nearTiles.Count; i++)
                        {
                            DPT_GroundBrushUtility.TerrainTileContext tc = nearTiles[i];
                            if (tc.mesh == null || tc.gameObject == null || !CanMaskTile(tc.gameObject))
                            {
                                continue;
                            }

                            ApplyBrushMask(
                                tc.gameObject,
                                tc.mesh,
                                hitPos,
                                hitNorm,
                                radius,
                                shape,
                                e.shift,
                                sceneView != null ? sceneView.camera : null,
                                allTiles,
                                tc.gameObject == hitTile ? hitTri : -1);
                        }
                    }

                    SaveMaskState();
                    e.Use();
                    ui.Repaint();
                    sceneView.Repaint();
                }
                else if (e.type == EventType.MouseDrag && e.button == 0 && !e.alt && GUIUtility.hotControl == controlID)
                {
                    if (maskSelectionMode == MaskSelectionMode.Brush)
                    {
                        List<DPT_GroundBrushUtility.TerrainTileContext> nearTiles = DPT_GroundBrushUtility.GetIntersectingTerrainTiles(hitPos, radius);
                        if (nearTiles.Count == 0 && hitTile != null && hitMesh != null)
                        {
                            nearTiles.Add(new DPT_GroundBrushUtility.TerrainTileContext { gameObject = hitTile, mesh = hitMesh, transform = hitTile.transform });
                        }

                        BrushShape shape = ui.brushSettings != null ? ui.brushSettings.geometryShape : BrushShape.Circle;
                        for (int i = 0; i < nearTiles.Count; i++)
                        {
                            DPT_GroundBrushUtility.TerrainTileContext tc = nearTiles[i];
                            if (tc.mesh == null || tc.gameObject == null || !CanMaskTile(tc.gameObject))
                            {
                                continue;
                            }

                            ApplyBrushMask(
                                tc.gameObject,
                                tc.mesh,
                                hitPos,
                                hitNorm,
                                radius,
                                shape,
                                e.shift,
                                sceneView != null ? sceneView.camera : null,
                                allTiles,
                                tc.gameObject == hitTile ? hitTri : -1);
                        }
                        SaveMaskState();
                        e.Use();
                        ui.Repaint();
                        sceneView.Repaint();
                    }
                }
            }

            if (e.type == EventType.MouseUp && e.button == 0 && GUIUtility.hotControl == controlID)
            {
                GUIUtility.hotControl = 0;
                e.Use();
            }

            if (e.type == EventType.MouseMove)
            {
                sceneView.Repaint();
            }
        }

        public void ApplyBrushMask(
            GameObject tile,
            Mesh mesh,
            Vector3 hitPos,
            Vector3 hitNorm,
            float radius,
            BrushShape shape,
            bool remove,
            Camera sceneCamera = null,
            IReadOnlyList<DPT_GroundBrushUtility.TerrainTileContext> visibilityTiles = null,
            int preferredTriangleIndex = -1)
        {
            if (!CanMaskTile(tile) || mesh == null || radius <= 0f || float.IsNaN(radius) || float.IsInfinity(radius))
            {
                return;
            }

            s_BrushVertsBuffer.Clear();
            s_BrushTrisBuffer.Clear();
            mesh.GetVertices(s_BrushVertsBuffer);
            mesh.GetTriangles(s_BrushTrisBuffer, 0);
            Matrix4x4 l2w = tile.transform.localToWorldMatrix;
            int triCount = s_BrushTrisBuffer.Count / 3;

            Vector3 safeHitNorm = hitNorm.sqrMagnitude > 1e-10f ? hitNorm.normalized : Vector3.up;
            Vector3 tangent = Vector3.Cross(safeHitNorm, Vector3.up);
            if (tangent.sqrMagnitude < 0.001f)
            {
                tangent = Vector3.Cross(safeHitNorm, Vector3.forward);
            }
            tangent.Normalize();
            Vector3 bitangent = Vector3.Cross(safeHitNorm, tangent).normalized;
            bool hasProjectedBasis = false;
            Vector2 projectedOrigin = Vector2.zero;
            Vector2 projectedAxisT = Vector2.zero;
            Vector2 projectedAxisB = Vector2.zero;
            float projectedDet = 0f;

            if (sceneCamera != null && radius > 0.0001f)
            {
                projectedOrigin = HandleUtility.WorldToGUIPoint(hitPos);
                projectedAxisT = HandleUtility.WorldToGUIPoint(hitPos + (tangent * radius)) - projectedOrigin;
                projectedAxisB = HandleUtility.WorldToGUIPoint(hitPos + (bitangent * radius)) - projectedOrigin;
                projectedDet = (projectedAxisT.x * projectedAxisB.y) - (projectedAxisT.y * projectedAxisB.x);
                hasProjectedBasis = Mathf.Abs(projectedDet) > 0.0001f &&
                                    projectedAxisT.sqrMagnitude > 0.01f &&
                                    projectedAxisB.sqrMagnitude > 0.01f;
            }
            float candidateRadius = shape == BrushShape.Square ? radius * 1.5f : radius;
            float candidateRadiusSqr = candidateRadius * candidateRadius;

            bool PointInsideBrush(Vector3 pt)
            {
                Vector3 worldOffset = pt - hitPos;
                if (worldOffset.sqrMagnitude > candidateRadiusSqr)
                {
                    return false;
                }
                Vector3 brushPoint = new(
                    Vector3.Dot(worldOffset, tangent),
                    Vector3.Dot(worldOffset, safeHitNorm),
                    Vector3.Dot(worldOffset, bitangent));
                if (DPT_GroundBrushUtility.CalculateCornerDelta(
                    brushPoint, Vector3.zero, Vector3.up, radius, 1f,
                    BrushFalloffMode.Hard, shape, 0f, 0f,
                    isHeightfieldSculpt: false, sharpness: 0f) <= 0f)
                {
                    return false;
                }

                if (hasProjectedBasis)
                {
                    Vector2 d = HandleUtility.WorldToGUIPoint(pt) - projectedOrigin;
                    float u = ((d.x * projectedAxisB.y) - (d.y * projectedAxisB.x)) / projectedDet;
                    float v = ((projectedAxisT.x * d.y) - (projectedAxisT.y * d.x)) / projectedDet;

                    return shape == BrushShape.Square
                        ? Mathf.Abs(u) <= 1f && Mathf.Abs(v) <= 1f
                        : (u * u) + (v * v) <= 1f;
                }
                Vector3 diff = pt - hitPos;
                float dt = Vector3.Dot(diff, tangent);
                float db = Vector3.Dot(diff, bitangent);
                float dn = Mathf.Abs(Vector3.Dot(diff, safeHitNorm));
                float maxDepth = Mathf.Max(0.15f, radius * 0.5f);
                return dn <= maxDepth && (shape == BrushShape.Square
                    ? Mathf.Abs(dt) <= radius && Mathf.Abs(db) <= radius
                    : (dt * dt) + (db * db) <= radius * radius);
            }

            bool FacePassesSurfaceTests(
                int triangleIndex,
                Vector3 p0,
                Vector3 p1,
                Vector3 p2)
            {
                Vector3 faceNormal = Vector3.Cross(p1 - p0, p2 - p0);
                bool sameSurfaceSide =
                    faceNormal.sqrMagnitude <= 1e-10f ||
                    Vector3.Dot(faceNormal.normalized, safeHitNorm) > 0f;

                return sameSurfaceSide &&
                       IsTriangleVisibleFromScene(
                           tile,
                           mesh,
                           triangleIndex,
                           p0,
                           p1,
                           p2,
                           sceneCamera,
                           visibilityTiles);
            }

            int insideCount = 0;
            for (int t = 0; t < triCount; t++)
            {
                int baseI = t * 3;
                Vector3 p0 = l2w.MultiplyPoint3x4(s_BrushVertsBuffer[s_BrushTrisBuffer[baseI]]);
                Vector3 p1 = l2w.MultiplyPoint3x4(s_BrushVertsBuffer[s_BrushTrisBuffer[baseI + 1]]);
                Vector3 p2 = l2w.MultiplyPoint3x4(s_BrushVertsBuffer[s_BrushTrisBuffer[baseI + 2]]);
                Vector3 center = (p0 + p1 + p2) / 3f;
                if (!PointInsideBrush(center))
                {
                    continue;
                }

                if (!FacePassesSurfaceTests(t, p0, p1, p2))
                {
                    continue;
                }

                insideCount++;
                if (remove)
                {
                    RemoveFaceFromMask(tile, t);
                }
                else
                {
                    AddFaceToMask(tile, t);
                }
            }
            if (insideCount == 0 &&
                preferredTriangleIndex >= 0 &&
                preferredTriangleIndex < triCount)
            {
                int baseI = preferredTriangleIndex * 3;
                Vector3 p0 = l2w.MultiplyPoint3x4(s_BrushVertsBuffer[s_BrushTrisBuffer[baseI]]);
                Vector3 p1 = l2w.MultiplyPoint3x4(s_BrushVertsBuffer[s_BrushTrisBuffer[baseI + 1]]);
                Vector3 p2 = l2w.MultiplyPoint3x4(s_BrushVertsBuffer[s_BrushTrisBuffer[baseI + 2]]);

                if (FacePassesSurfaceTests(preferredTriangleIndex, p0, p1, p2))
                {
                    if (remove)
                    {
                        RemoveFaceFromMask(tile, preferredTriangleIndex);
                    }
                    else
                    {
                        AddFaceToMask(tile, preferredTriangleIndex);
                    }
                }
            }
        }

        public void AddFaceToMask(GameObject tile, int triIndex)
        {
            if (tile == null || triIndex < 0)
            {
                return;
            }

            if (!maskedFacesByTile.TryGetValue(tile, out HashSet<int> set))
            {
                set = new HashSet<int>();
                maskedFacesByTile[tile] = set;
            }
            _ = set.Add(triIndex);
        }

        public void RemoveFaceFromMask(GameObject tile, int triIndex)
        {
            if (tile == null || triIndex < 0)
            {
                return;
            }

            if (maskedFacesByTile.TryGetValue(tile, out HashSet<int> set))
            {
                _ = set.Remove(triIndex);
                if (set.Count == 0)
                {
                    _ = maskedFacesByTile.Remove(tile);
                }
            }
        }

        private DPT_FaceMaskUndoState GetOrCreateMaskUndoState()
        {
            if (_maskUndoState == null)
            {
                _maskUndoState = ScriptableObject.CreateInstance<DPT_FaceMaskUndoState>();
                _maskUndoState.hideFlags = HideFlags.HideAndDontSave;

                if (serializedMaskedFaces != null)
                {
                    _maskUndoState.maskedFaces.AddRange(serializedMaskedFaces);
                }
                if (serializedEditingFaces != null) _maskUndoState.editingFaces.AddRange(serializedEditingFaces);
                _maskUndoState.editingMaskEnabled = editingMaskEnabled;
            }

            return _maskUndoState;
        }

        private void CopySerializedMaskToUndoState()
        {
            if (_maskUndoState == null)
            {
                return;
            }

            _maskUndoState.maskedFaces.Clear();
            _maskUndoState.editingFaces.Clear();
            if (serializedEditingFaces != null) _maskUndoState.editingFaces.AddRange(serializedEditingFaces);
            _maskUndoState.editingMaskEnabled = editingMaskEnabled;

            if (serializedMaskedFaces != null)
            {
                _maskUndoState.maskedFaces.AddRange(serializedMaskedFaces);
            }
        }

        public void SyncMaskFromSerialized()
        {
            maskPivotValid = false;
            serializedEditingFaces ??= new List<MaskedTileFace>();
            if (_maskUndoState != null)
            {
                serializedMaskedFaces ??= new List<MaskedTileFace>();
                serializedMaskedFaces.Clear();
                serializedMaskedFaces.AddRange(_maskUndoState.maskedFaces);
                serializedEditingFaces.Clear(); serializedEditingFaces.AddRange(_maskUndoState.editingFaces);
                editingMaskEnabled = _maskUndoState.editingMaskEnabled;
            }

            maskedFacesByTile.Clear();
            editingFacesByTile.Clear();
            foreach (var entry in serializedEditingFaces)
                if (entry.tile != null)
                {
                    if (!editingFacesByTile.TryGetValue(entry.tile, out var faces)) editingFacesByTile[entry.tile] = faces = new();
                    faces.Add(entry.triangleIndex);
                }
            if (editingFacesByTile.Count == 0) editingMaskEnabled = false;

            if (serializedMaskedFaces != null)
            {
                for (int i = 0; i < serializedMaskedFaces.Count; i++)
                {
                    MaskedTileFace entry = serializedMaskedFaces[i];
                    if (entry.tile != null)
                    {
                        AddFaceToMask(entry.tile, entry.triangleIndex);
                    }
                }
            }
        }

        public void RecordMaskUndo(EditorWindow undoTarget, string actionName)
        {
            _ = undoTarget;

            SaveMaskState();

            DPT_FaceMaskUndoState undoState = GetOrCreateMaskUndoState();
            Undo.RegisterCompleteObjectUndo(undoState, actionName);
        }

        public void RecordMaskUndo(string actionName, EditorWindow undoTarget = null)
        {
            RecordMaskUndo(undoTarget != null ? undoTarget : DPT_Vertex3DTerrainUI.Instance, actionName);
        }

        public void AddFaceToMask(GameObject tile, int triIndex, EditorWindow ui)
        {
            if (ui != null)
            {
                RecordMaskUndo(ui, "Add Face To Mask");
            }
            AddFaceToMask(tile, triIndex);
        }

        public void RemoveFaceFromMask(GameObject tile, int triIndex, EditorWindow ui)
        {
            if (ui != null)
            {
                RecordMaskUndo(ui, "Remove Face From Mask");
            }
            RemoveFaceFromMask(tile, triIndex);
        }

        public void ClearMask(EditorWindow ui = null)
        {
            if (maskedFacesByTile.Count == 0 && (serializedMaskedFaces == null || serializedMaskedFaces.Count == 0))
            {
                return;
            }

            RecordMaskUndo(ui != null ? ui : DPT_Vertex3DTerrainUI.Instance, "Clear Face Mask");
            ClearMaskWithoutUndo();
        }

        internal void ClearMaskWithoutUndo()
        {
            maskedFacesByTile.Clear();
            SaveMaskState();
            SceneView.RepaintAll();
        }

        internal void DisposeUndoState()
        {
            if (_maskUndoState == null)
            {
                return;
            }

            Undo.ClearUndo(_maskUndoState);
            Object.DestroyImmediate(_maskUndoState);
            _maskUndoState = null;
        }

        internal static void PruneOrphanedUndoStates()
        {
            HashSet<DPT_FaceMaskUndoState> owned = new();
            foreach (DPT_Vertex3DTerrainUI window in Resources.FindObjectsOfTypeAll<DPT_Vertex3DTerrainUI>())
            {
                if (window.faceMaskTool?._maskUndoState != null)
                {
                    _ = owned.Add(window.faceMaskTool._maskUndoState);
                }
            }

            foreach (DPT_FaceMaskUndoState state in Resources.FindObjectsOfTypeAll<DPT_FaceMaskUndoState>())
            {
                if (owned.Contains(state))
                {
                    continue;
                }

                Undo.ClearUndo(state);
                Object.DestroyImmediate(state);
            }
        }

        public void SaveMaskState()
        {
            maskPivotValid = false;
            serializedMaskedFaces ??= new List<MaskedTileFace>();
            serializedMaskedFaces.Clear();
            serializedEditingFaces.Clear();
            foreach (var entry in editingFacesByTile)
                if (entry.Key != null) foreach (int f in entry.Value) serializedEditingFaces.Add(new MaskedTileFace(entry.Key, f));

            foreach (KeyValuePair<GameObject, HashSet<int>> kvp in maskedFacesByTile)
            {
                if (kvp.Key == null || kvp.Value == null)
                {
                    continue;
                }

                foreach (int tri in kvp.Value)
                {
                    serializedMaskedFaces.Add(new MaskedTileFace(kvp.Key, tri));
                }
            }
            CopySerializedMaskToUndoState();
        }
    
#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            EditorApplication.playModeStateChanged -= HandleMaskToolPlayModeChanged;
        }
#endif
    }
}
