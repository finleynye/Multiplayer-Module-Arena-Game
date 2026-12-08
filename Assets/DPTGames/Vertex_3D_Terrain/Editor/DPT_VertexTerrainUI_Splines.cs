using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

using DPT.Core.Editor;
using PremiumStyles = DPT.Core.Editor.DPT_CoreGUI.PremiumStyles;

namespace DPT.Vertex3DTerrain.Editor
{
    public partial class DPT_Vertex3DTerrainUI
    {
        public float splineStepDepth = 0.6f;

        private readonly DPT_PathPreviewCache _volumePathPreview = new();
        private ulong _roadPreviewSignature;
        private List<Vector3> _roadPreviewCenter, _roadPreviewLeft, _roadPreviewRight, _roadPreviewLeftFalloff, _roadPreviewRightFalloff, _roadPreviewLeftShoulder, _roadPreviewRightShoulder;
        private List<Color> _roadPreviewColors;
        private readonly RoadPreviewFill _roadPreviewFill = new();

        private sealed class RoadPreviewFill
        {
            private Mesh mesh;
            private Material material;

            internal void Build(List<Vector3> centers, List<Vector3> rightEdges, List<Color> coreColors,
                float falloff, bool shoulders, float shoulderFraction, Color theme, GroundBrushSettings settings)
            {
                var positions = new List<Vector3>();
                var colors = new List<Color>();
                var triangles = new List<int>();
                int shoulderSteps = shoulders ? 6 : 0, falloffSteps = falloff > 0.001f ? 8 : 0;
                int columns = 2 + shoulderSteps + falloffSteps;
                float strength = settings != null ? Mathf.Pow(Mathf.Clamp01(settings.strength), 1.3f) : 1f;
                float sharpness = settings != null ? settings.blendSharpness : 0.3f;
                BrushFalloffMode mode = settings != null ? settings.falloffMode : BrushFalloffMode.Smooth;
                Color bankColor = new(1f, 0.85f, 0.3f, 1f);
                for (int side = -1; side <= 1; side += 2)
                {
                    int first = positions.Count;
                    for (int row = 0; row < centers.Count; row++)
                    {
                        Vector3 offset = rightEdges[row] - centers[row];
                        float halfWidth = offset.magnitude;
                        float inner = shoulders ? halfWidth * Mathf.Clamp01(1f - shoulderFraction) : halfWidth;
                        float visibleFalloff = Mathf.Max(0f, DPT_SurfaceSplineUtility.PathVisibleHalfWidth(
                            halfWidth, falloff, mode, sharpness, strength) - halfWidth);
                        for (int column = 0; column < columns; column++)
                        {
                            float distance = column == 0 ? 0f : column == 1 ? inner :
                                column <= 1 + shoulderSteps ? Mathf.Lerp(inner, halfWidth, (column - 1f) / shoulderSteps) :
                                halfWidth + visibleFalloff * (column - 1f - shoulderSteps) / falloffSteps;
                            DPT_SurfaceSplineUtility.PathPreviewBlendWeights(distance, halfWidth, falloff,
                                shoulders, shoulderFraction, mode, sharpness, strength, out float roadWeight, out float bankWeight);
                            float influence = roadWeight + bankWeight;
                            Color color = Color.Lerp(coreColors[row], bankColor, influence > 0f ? bankWeight / influence : 0f);
                            color.a = influence + 0.000001f >= DPT_SurfaceSplineUtility.PathPreviewVisibility ? theme.a * 0.24f * influence : 0f;
                            colors.Add(color);
                            positions.Add(centers[row] + offset.normalized * (distance * side));
                        }
                    }
                    for (int row = 0; row + 1 < centers.Count; row++)
                        for (int column = 0; column + 1 < columns; column++)
                        {
                            int a = first + row * columns + column, b = a + columns;
                            triangles.Add(a); triangles.Add(b); triangles.Add(a + 1);
                            triangles.Add(a + 1); triangles.Add(b); triangles.Add(b + 1);
                        }
                }
                if (mesh == null)
                {
                    mesh = new Mesh { name = "Vertex Terrain Road Preview", hideFlags = HideFlags.HideAndDontSave };
                    mesh.MarkDynamic();
                }
                mesh.Clear(); mesh.SetVertices(positions); mesh.SetColors(colors); mesh.SetTriangles(triangles, 0);
            }

            internal void Draw()
            {
                if (mesh == null) return;
                if (material == null)
                {
                    Shader shader = Shader.Find("Hidden/Internal-Colored");
                    if (shader == null) return;
                    material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                    material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    material.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                    material.SetInt("_ZWrite", 0);
                }
                material.SetInt("_ZTest", (int)Handles.zTest);
                if (material.SetPass(0)) Graphics.DrawMeshNow(mesh, Matrix4x4.identity);
            }

            internal void Clear()
            {
                if (mesh != null) DestroyImmediate(mesh);
                if (material != null) DestroyImmediate(material);
                mesh = null; material = null;
            }
        }
        private int _pendingEndpointFacePick = -1;

        private void ClearEndpointFacePinsAfterCreation()
        {
            if (splineNodes.Count < 2) return;
            Undo.RecordObject(this, "Clear Used Endpoint Face Pins");
            foreach (SplineNode node in new[] { splineNodes[0], splineNodes[^1] })
                node.ClearPinnedFaces();
            _pendingEndpointFacePick = -1;
        }

        private static void SetEndpointFaces(SplineNode node, GameObject tile, List<int> selection)
        {
            if (selection.Count == 0) { node.ClearPinnedFaces(); return; }
            Mesh mesh = tile.GetComponent<MeshFilter>().sharedMesh;
            var data = DPT_PathEndpointSelection.LocalGeometry(mesh);
            if (data == null) return;
            int[] triangles = data.triangles;
            Vector3[] vertices = data.vertices;
            node.hasPinnedFace = true;
            node.pinnedFaceTile = tile;
            node.pinnedFaceTriangle = selection[0];
            node.pinnedFaceTriangles = selection;
            node.pinnedFaceCorners = new List<Vector3>();
            node.pinnedFaceVertexIndices = DPT_PathEndpointSelection.FaceCornerIdentities(data, selection);
            node.pinnedFaceIndexCount = triangles.Length;
            Vector3 center = Vector3.zero, normal = Vector3.zero;
            float totalArea = 0f;
            foreach (int face in selection)
            {
                Vector3 a = vertices[triangles[face * 3]], b = vertices[triangles[face * 3 + 1]], c = vertices[triangles[face * 3 + 2]];
                node.pinnedFaceCorners.Add(a); node.pinnedFaceCorners.Add(b); node.pinnedFaceCorners.Add(c);
                a = tile.transform.TransformPoint(a); b = tile.transform.TransformPoint(b); c = tile.transform.TransformPoint(c);
                Vector3 cross = Vector3.Cross(b - a, c - a);
                float area = cross.magnitude;
                center += (a + b + c) * (area / 3f); normal += cross; totalArea += area;
            }
            if (totalArea > 0f) node.position = center / totalArea;
            if (normal.sqrMagnitude > 1e-10f) node.normal = normal.normalized;
        }

        private Quaternion GetVolumeWorldBaseRotation(float t)
        {
            const float dt = 0.0025f;

            float tA;
            float tB;
            if (isSplineClosed)
            {
                tA = Mathf.Repeat(t - dt, 1f);
                tB = Mathf.Repeat(t + dt, 1f);
            }
            else
            {
                tA = Mathf.Clamp01(t - dt);
                tB = Mathf.Clamp01(t + dt);
                if (Mathf.Abs(tB - tA) < 0.0001f)
                {
                    if (t <= 0.5f)
                    {
                        tA = 0f;
                        tB = Mathf.Min(1f, dt * 2f);
                    }
                    else
                    {
                        tA = Mathf.Max(0f, 1f - (dt * 2f));
                        tB = 1f;
                    }
                }
            }

            Vector3 tangent =
                DPT_SurfaceSplineUtility.EvaluatePath(tB, splineNodes, isSplineClosed) -
                DPT_SurfaceSplineUtility.EvaluatePath(tA, splineNodes, isSplineClosed);

            if (tangent.sqrMagnitude < 1e-8f)
            {
                int nearest = Mathf.Clamp(
                    Mathf.RoundToInt(Mathf.Clamp01(t) * (splineNodes.Count - 1)),
                    0,
                    splineNodes.Count - 1);
                int before = Mathf.Max(0, nearest - 1);
                int after = Mathf.Min(splineNodes.Count - 1, nearest + 1);
                tangent = splineNodes[after].position - splineNodes[before].position;
            }

            tangent = tangent.sqrMagnitude > 1e-8f
                ? tangent.normalized
                : Vector3.forward;
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, tangent);
            if (up.sqrMagnitude < 1e-6f)
            {
                up = Vector3.ProjectOnPlane(Vector3.forward, tangent);
            }
            if (up.sqrMagnitude < 1e-6f)
            {
                up = Vector3.ProjectOnPlane(Vector3.right, tangent);
            }
            up = up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up;

            return Quaternion.LookRotation(tangent, up);
        }

        private void ResetVolumeNodeRotationsToWorldBase()
        {
            if (splineNodes == null || splineNodes.Count < 2)
            {
                return;
            }

            Undo.RecordObject(this, "Align Volume Path Rotations");
            int denominator = Mathf.Max(1, isSplineClosed ? splineNodes.Count : splineNodes.Count - 1);
            for (int i = 0; i < splineNodes.Count; i++)
            {
                float t = (float)i / denominator;
                if (!splineNodes[i].hasCustomRotation) splineNodes[i].rotation = GetVolumeWorldBaseRotation(t);
            }
        }

        private bool HasAnyPinnedEndpointFace()
        {
            return splineNodes != null && splineNodes.Count >= 2 &&
                   (splineNodes[0].hasPinnedFace || splineNodes[^1].hasPinnedFace);
        }

        private static void AlignAutomaticVolumeEndpointToSurface(SplineNode node)
        {
            if (node == null || node.hasPinnedFace || node.hasCustomRotation || node.normal.sqrMagnitude < 1e-8f)
            {
                return;
            }

            Vector3 surfaceNormal = node.normal.normalized;
            node.rotation = Quaternion.FromToRotation(Vector3.up, surfaceNormal);
        }

        private void RestoreAutomaticVolumeEndpointRotations()
        {
            if (!IsVolumePathMode || splineNodes == null || splineNodes.Count == 0)
            {
                return;
            }

            AlignAutomaticVolumeEndpointToSurface(splineNodes[0]);
            if (splineNodes.Count > 1)
            {
                AlignAutomaticVolumeEndpointToSurface(splineNodes[^1]);
            }
        }

        private void DrawEndpointFaceControls()
        {
            EditorGUILayout.Space(3);
            DPT_ResponsiveGUI.Label(DPT_Localization.T("Optional Endpoint Faces:"), RichLabelStyle);
            EditorGUILayout.HelpBox(DPT_Localization.T("Select a connected patch of faces at either end. Its exact outline defines the opening and the span shape. Unselected ends use automatic placement. Use intermediate nodes to control the route and height."), MessageType.None);
            List<DPT_GroundBrushUtility.TerrainTileContext> selectionTiles = null;
            EditorGUI.BeginDisabledGroup(splineNodes.Count < 2);
            for (int end = 0; end < 2; end++)
            {
                SplineNode node = splineNodes.Count >= 2 ? splineNodes[end == 0 ? 0 : splineNodes.Count - 1] : null;
                string label = end == 0 ? "Start" : "End";
                DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Label(DPT_Localization.T($"{label}: {(node != null && node.hasPinnedFace ? (node.pinnedFaceTriangles != null && node.pinnedFaceTriangles.Count > 0 ? node.pinnedFaceTriangles.Count : 1) + " faces" : "Automatic")}"), DPT_Localization.TextWidth(115, DPT_Localization.T($"{label}: {(node != null && node.hasPinnedFace ? (node.pinnedFaceTriangles != null && node.pinnedFaceTriangles.Count > 0 ? node.pinnedFaceTriangles.Count : 1) + " faces" : "Automatic")}"), GUI.skin.label));
                string pinTip = DPT_TerrainHotkeys.Tip(end == 0 ? "path.PinStart" : "path.PinEnd", "Select a connected face patch for the " + label.ToLowerInvariant() + " endpoint. The endpoint follows sculpting and smoothing; topology changes may require picking again.") + "\n" + DPT_TerrainHotkeys.Tips("Finish endpoint picking.", "path.Create", "tools.Cancel");
                if (DPT_ResponsiveGUI.Button(new GUIContent(DPT_Localization.T(_pendingEndpointFacePick == end ? "Done Selecting" : $"Select {label} Faces"), DPT_Localization.T(pinTip)), PremiumStyles.MiniBtnMid, DPT_Localization.TextWidth(140, new GUIContent(DPT_Localization.T(_pendingEndpointFacePick == end ? "Done Selecting" : $"Select {label} Faces"), DPT_Localization.T(pinTip)), PremiumStyles.MiniBtnMid)))
                {
                    ToggleEndpointFacePick(end);
                    SceneView.RepaintAll();
                }
                EditorGUI.BeginDisabledGroup(node == null || !node.hasPinnedFace);
                Color endpointColor = GUI.backgroundColor;
                GUI.backgroundColor = DPT_CoreGUI.ButtonRed;
                bool clearEndpoint = DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Clear", "Clear the pinned endpoint faces and restore automatic endpoint positioning."), PremiumStyles.MiniBtnRight, DPT_Localization.TextWidth(55, DPT_TerrainHotkeys.Content("Clear", "Clear the pinned endpoint faces and restore automatic endpoint positioning."), PremiumStyles.MiniBtnRight));
                GUI.backgroundColor = endpointColor;
                if (clearEndpoint)
                {
                    Undo.RecordObject(this, "Clear Endpoint Face Pin");
                    node.ClearPinnedFaces();
                    if (!HasAnyPinnedEndpointFace())
                    {
                        RestoreAutomaticVolumeEndpointRotations();
                    }
                    else
                    {
                        AlignAutomaticVolumeEndpointToSurface(node);
                    }

                    SceneView.RepaintAll();
                }
                EditorGUI.EndDisabledGroup();
                DPT_ResponsiveGUI.EndHorizontal();
                if (node != null && node.hasPinnedFace && _pendingEndpointFacePick != end)
                {
                    if (selectionTiles == null)
                    {
                        selectionTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                        selectionTiles.RemoveAll(t => !IsTileSculptable(t.gameObject));
                        EnsureTargetObjectInTiles(selectionTiles);
                    }
                    if (!endpointPreviews[end].Validate(node, selectionTiles, out string problem))
                        EditorGUILayout.HelpBox(DPT_Localization.T($"{label}: {problem}"), MessageType.Warning);
                }
            }
            EditorGUI.EndDisabledGroup();
            if (_pendingEndpointFacePick >= 0)
            {
                EditorGUI.BeginChangeCheck();
                DPT_ResponsiveGUI.BeginHorizontal();
                if (DPT_ResponsiveGUI.Toggle(endpointSelectionMode == 0, DPT_TerrainHotkeys.Content("Circle", DPT_TerrainHotkeys.Tip("path.SelectionCircle", "Paint an endpoint patch with a circular brush.")), EditorStyles.miniButtonLeft)) endpointSelectionMode = 0;
                if (DPT_ResponsiveGUI.Toggle(endpointSelectionMode == 1, DPT_TerrainHotkeys.Content("Square", DPT_TerrainHotkeys.Tip("path.SelectionSquare", "Paint an endpoint patch with a square brush.")), EditorStyles.miniButtonMid)) endpointSelectionMode = 1;
                if (DPT_ResponsiveGUI.Toggle(endpointSelectionMode == 2, DPT_TerrainHotkeys.Content("Single Face", DPT_TerrainHotkeys.Tip("path.SelectionSingle", "Select individual triangles for precise adjustments.")), EditorStyles.miniButtonRight)) endpointSelectionMode = 2;
                DPT_ResponsiveGUI.EndHorizontal();
                if (endpointSelectionMode != 2)
                    endpointSelectionRadius = Mathf.Clamp(DPT_ResponsiveGUI.FloatField(new GUIContent(DPT_Localization.T("Selection Radius"), DPT_Localization.T(DPT_TerrainHotkeys.Tips("Endpoint face brush radius in metres. Shift + scroll adjusts this radius while picking; path width is unchanged.", "brush.RadiusDecrease", "brush.RadiusIncrease"))), endpointSelectionRadius), .01f, 200f);
                if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
                EditorGUILayout.HelpBox(DPT_Localization.T(DPT_TerrainHotkeys.Tips("Paint to add faces; Shift-paint removes faces. Select one connected patch on the same terrain object. Done Selecting finishes picking. Each stroke is one undo step.", "path.SelectionCircle", "path.SelectionSquare", "path.SelectionSingle", "path.Create", "tools.Cancel")), MessageType.Info);
            }
        }

        private void DrawPathSplineControls()
        {
            foreach (SplineNode node in splineNodes) node.useWorldSpacePath = IsVolumePathMode;
            EditorGUILayout.Space(2);
            _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.InnerPanel);

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_Localization.T($"Spline Path ({splineNodes.Count} Nodes):"), RichLabelStyle, GUILayout.ExpandWidth(false));
            DPT_ResponsiveGUI.FlexibleSpace();

            GUI.backgroundColor = isSplineClosed ? DPT_CoreGUI.ButtonGreen : Color.white;
            string loopBtnText = isSplineClosed ? "Loop: Closed" : "Close Loop";
            if (DPT_ResponsiveGUI.Button(new GUIContent(DPT_Localization.T(loopBtnText), DPT_Localization.T(DPT_TerrainHotkeys.Tip("path.Loop", "Toggles whether the path forms a continuous closed loop circuit."))), PremiumStyles.MiniBtnLeft, GUILayout.ExpandWidth(false), GUILayout.Height(18)))
            {
                Undo.RecordObject(this, "Toggle Spline Loop");
                isSplineClosed = !isSplineClosed;
                SceneView.RepaintAll();
            }
            DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("path.Loop", "Close Loop: Connects the end of the path back to the start node in a continuous closed circuit."));
            GUI.backgroundColor = Color.white;

            string subdivideTip = "Subdivide: Inserts a new node halfway along the active or first segment without needing to carve first.";
            if (splineNodes.Count >= 2 && DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Subdivide", subdivideTip), PremiumStyles.MiniBtnMid, GUILayout.ExpandWidth(false), GUILayout.Height(18)))
            {
                Undo.RecordObject(this, "Subdivide Spline Path");
                int seg = Mathf.Max(0, selectedSplineNode);
                selectedSplineNode = DPT_SurfaceSplineUtility.InsertMidpoint(splineNodes, seg, isSplineClosed);
                SceneView.RepaintAll();
            }
            DPT_TooltipHelper.Set(subdivideTip);

            Color pathColor = GUI.backgroundColor;
            GUI.backgroundColor = DPT_CoreGUI.ButtonRed;
            bool clearNodes = DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Clear Nodes", "Clears all spline nodes from the active path."), PremiumStyles.MiniBtnRight, GUILayout.ExpandWidth(false), GUILayout.Height(18));
            GUI.backgroundColor = pathColor;
            if (clearNodes)
            {
                ClearPathNodes();
                SceneView.RepaintAll();
            }
            DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("path.Clear", "Clears all spline nodes."));
            DPT_ResponsiveGUI.EndHorizontal();

            if (selectedSplineNode >= 0 && selectedSplineNode < splineNodes.Count)
            {
                SplineNode selNode = splineNodes[selectedSplineNode];
                EditorGUILayout.Space(2);
                _ = DPT_ResponsiveGUI.BeginVertical(EditorStyles.helpBox);
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Label(DPT_Localization.T($"Selected Node #{selectedSplineNode + 1} Settings:"), RichLabelStyle, GUILayout.ExpandWidth(false));
                DPT_ResponsiveGUI.FlexibleSpace();
                bool deleteSelectedNode = DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Delete Node", "Delete the selected node. This can be undone."), PremiumStyles.MiniBtnRight, GUILayout.ExpandWidth(false), GUILayout.Height(18));
                DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("path.Delete", "Delete the selected node. This can be undone."));
                DPT_ResponsiveGUI.EndHorizontal();

                _ = DPT_ResponsiveGUI.BeginHorizontal();
                string nodeWidthTip = "Width Scale: Multiplier scaling the road, tunnel or bridge width specifically at this node (1.0 = 100%).";
                DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Width Scale:", nodeWidthTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Width Scale:", nodeWidthTip), GUI.skin.label));
                DPT_TooltipHelper.Set(nodeWidthTip);
                EditorGUI.BeginChangeCheck();
                float newWidthMul = DPT_ResponsiveGUI.Slider(selNode.widthMultiplier, 0.1f, 10.0f, GUILayout.MaxWidth(220));
                DPT_TooltipHelper.Set(nodeWidthTip);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(this, "Change Node Width");
                    selNode.widthMultiplier = newWidthMul;
                    SceneView.RepaintAll();
                }
                DPT_ResponsiveGUI.Label(DPT_Localization.T($"({SplinePathWidth * selNode.widthMultiplier:F1}m)"), EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
                DPT_ResponsiveGUI.FlexibleSpace();
                DPT_ResponsiveGUI.EndHorizontal();

                _ = DPT_ResponsiveGUI.BeginHorizontal();
                string resetWidthTip = "Reset Width: Resets this node's width multiplier back to 1.0x.";
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Reset to 1.0x", resetWidthTip), PremiumStyles.MiniBtnLeft, GUILayout.ExpandWidth(false), GUILayout.Height(18)))
                {
                    Undo.RecordObject(this, "Reset Node Width");
                    selNode.widthMultiplier = 1.0f;
                    SceneView.RepaintAll();
                }
                DPT_TooltipHelper.Set(resetWidthTip);

                string applyAllTip = "Apply to All: Copies this node's width multiplier to all other nodes in the path.";
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Apply Width to All Nodes", applyAllTip), PremiumStyles.MiniBtnMid, GUILayout.ExpandWidth(false), GUILayout.Height(18)))
                {
                    Undo.RecordObject(this, "Apply Node Width to All");
                    for (int n = 0; n < splineNodes.Count; n++)
                    {
                        splineNodes[n].widthMultiplier = selNode.widthMultiplier;
                    }
                    SceneView.RepaintAll();
                }
                DPT_TooltipHelper.Set(applyAllTip);

                string deselectTip = "Deselect: Clears selection of the active node handle.";
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Deselect", deselectTip), PremiumStyles.MiniBtnRight, GUILayout.ExpandWidth(false), GUILayout.Height(18)))
                {
                    selectedSplineNode = -1;
                    SceneView.RepaintAll();
                }
                DPT_TooltipHelper.Set(deselectTip);
                DPT_ResponsiveGUI.FlexibleSpace();
                DPT_ResponsiveGUI.EndHorizontal();
                DPT_ResponsiveGUI.EndVertical();
                if (deleteSelectedNode) DeleteSelectedPathNode();
                EditorGUILayout.Space(2);
            }

            EditorGUILayout.Space(2);
            Undo.RecordObject(this, "Adjust Path Settings");
            _ = DPT_ResponsiveGUI.BeginHorizontal();
            string pathWidthTip = DPT_TerrainHotkeys.Tips("Width: Overall road, tunnel or bridge width in meters. A road's width includes its shoulder transition; Blend Falloff extends beyond it on each side. Nodes at 1.0x use this width; node scales vary it along the path.", "brush.RadiusDecrease", "brush.RadiusIncrease", "brush.RadiusFineDecrease", "brush.RadiusFineIncrease");
            DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Width:", pathWidthTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Width:", pathWidthTip), GUI.skin.label));
            DPT_TooltipHelper.Set(pathWidthTip);
            bool fixedFaceProfile = IsVolumePathMode && splineNodes.Count >= 2 &&
                splineNodes[0].hasPinnedFace && splineNodes[^1].hasPinnedFace;
            EditorGUI.BeginDisabledGroup(fixedFaceProfile);
            EditorGUI.BeginChangeCheck();
            SplinePathWidth = DPT_ResponsiveGUI.Slider(SplinePathWidth, SplinePathMinWidth, SplinePathMaxWidth, GUILayout.MaxWidth(220));
            DPT_TooltipHelper.Set("Adjust spline path width.");
            if (EditorGUI.EndChangeCheck()) SceneView.RepaintAll();
            EditorGUI.EndDisabledGroup();
            DPT_TooltipHelper.Set(pathWidthTip);
            DPT_ResponsiveGUI.FlexibleSpace();
            DPT_ResponsiveGUI.EndHorizontal();

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            string falloffTip = "Blend Falloff: Lateral distance over which the road blends smoothly into surrounding terrain. The outer preview lines stop at 30% paint influence, where the painted edge is still visible.";
            DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Blend Falloff:", falloffTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Blend Falloff:", falloffTip), GUI.skin.label));
            DPT_TooltipHelper.Set(falloffTip);
            splineFalloffWidth = DPT_ResponsiveGUI.Slider(splineFalloffWidth, 0.0f, 100f, GUILayout.MaxWidth(220));
            DPT_TooltipHelper.Set(falloffTip);
            DPT_ResponsiveGUI.FlexibleSpace();
            DPT_ResponsiveGUI.EndHorizontal();

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Edge Smoothing:", "Smooths geometry in the outer blend band while preserving the central path, stair treads, and riverbed."), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Edge Smoothing:", "Smooths geometry in the outer blend band while preserving the central path, stair treads, and riverbed."), GUI.skin.label));
            splineEdgeSmoothing = DPT_ResponsiveGUI.Slider(splineEdgeSmoothing, 0f, 1f, GUILayout.MaxWidth(220));
            DPT_TooltipHelper.Set("Adjust spline edge smoothing.");
            DPT_ResponsiveGUI.FlexibleSpace();
            DPT_ResponsiveGUI.EndHorizontal();

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            string blendCurveTip = "Blend Curve: Falloff profile across the lateral blend zone (Smooth S-curve, Linear ramp, or Hard cutoff).";
            DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Blend Curve:", blendCurveTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Blend Curve:", blendCurveTip), GUI.skin.label));
            DPT_TooltipHelper.Set(blendCurveTip);
            string[] falloffNames = { "Smooth", "Linear", "Hard" };
            string[] falloffTips = {
                "Smooth: Natural S-curve falloff blending gradually into terrain.",
                "Linear: Constant linear slope falloff toward terrain elevation.",
                "Hard: Sharp, stepped cutoff at edge of road corridor."
            };
            for (int f = 0; f < falloffNames.Length; f++)
            {
                bool isCur = (int)brushSettings.falloffMode == f;
                GUI.backgroundColor = isCur ? DPT_CoreGUI.ButtonGreen : Color.white;
                GUIStyle fStyle = (f == 0) ? PremiumStyles.MiniBtnLeft : (f == falloffNames.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                if (DPT_ResponsiveGUI.Toggle(isCur, new GUIContent(DPT_Localization.T(falloffNames[f]), DPT_Localization.T(falloffTips[f])), fStyle, GUILayout.ExpandWidth(false)) && !isCur)
                {
                    brushSettings.falloffMode = (BrushFalloffMode)f;
                }
                DPT_TooltipHelper.Set(falloffTips[f]);
            }
            GUI.backgroundColor = Color.white;
            DPT_ResponsiveGUI.FlexibleSpace();
            DPT_ResponsiveGUI.EndHorizontal();

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            string maxGapTip = "Max Height Gap: Maximum vertical distance from the spline used to find the source terrain surface. It does not limit the final height of generated steps.";
            DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Max Height Gap:", maxGapTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Max Height Gap:", maxGapTip), GUI.skin.label));
            DPT_TooltipHelper.Set(maxGapTip);
            splineMaxVerticalDistance = DPT_ResponsiveGUI.Slider(splineMaxVerticalDistance, 0.5f, 50.0f, GUILayout.MaxWidth(220));
            DPT_TooltipHelper.Set(maxGapTip);
            DPT_ResponsiveGUI.FlexibleSpace();
            DPT_ResponsiveGUI.EndHorizontal();

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_Localization.T("Mode:"), DPT_Localization.TextWidth(115, DPT_Localization.T("Mode:"), GUI.skin.label));
            int pathMode = isBridgeMode ? 2 : isTunnelMode ? 1 : 0;
            int nextMode = pathMode;
            string[] modeLabels = { "Surface", "Tunnel", "Bridge" };
            string[] modeTips = { "Sculpt and paint a surface corridor.", "Create an underground tunnel.", "Create an exterior bridge span." };
            for (int i = 0; i < modeLabels.Length; i++)
                if (DPT_ResponsiveGUI.Toggle(i == pathMode, new GUIContent(DPT_Localization.T(modeLabels[i]), DPT_Localization.T(DPT_TerrainHotkeys.Tip("path.Kind" + i, modeTips[i]))), EditorStyles.miniButton) && i != pathMode) nextMode = i;
            if (nextMode != pathMode) { SetPathKind(nextMode); SceneView.RepaintAll(); }
            DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tips("Path type.", "path.Kind0", "path.Kind1", "path.Kind2"));
            DPT_ResponsiveGUI.FlexibleSpace();
            DPT_ResponsiveGUI.EndHorizontal();

            if (IsVolumePathMode)
            {
                bool startFaces = splineNodes.Count >= 2 && splineNodes[0].hasPinnedFace;
                bool endFaces = splineNodes.Count >= 2 && splineNodes[^1].hasPinnedFace;
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Label(new GUIContent(DPT_Localization.T(isBridgeMode ? "Bridge Shape:" : "Tunnel Profile:"),
                    DPT_Localization.T(isBridgeMode ? "Flat Deck, Deep Girder (H section with top/bottom flanges and a narrow web), or Arched Underside. Each has a flat walking surface." :
                    "Tunnel cross-section: Circle, Square, or Flat Bottom Arch.")), DPT_Localization.TextWidth(115, new GUIContent(DPT_Localization.T(isBridgeMode ? "Bridge Shape:" : "Tunnel Profile:"),
                    DPT_Localization.T(isBridgeMode ? "Flat Deck, Deep Girder (H section with top/bottom flanges and a narrow web), or Arched Underside. Each has a flat walking surface." :
                    "Tunnel cross-section: Circle, Square, or Flat Bottom Arch.")), GUI.skin.label));
                if (startFaces || endFaces)
                    DPT_ResponsiveGUI.Label(DPT_Localization.T("From Selected Faces"), EditorStyles.miniLabel, GUILayout.MaxWidth(220));
                else if (isBridgeMode)
                    bridgeProfileShape = (BridgeProfileShape)DPT_ResponsiveGUI.EnumPopup(bridgeProfileShape, GUILayout.MaxWidth(220));
                else
                    tunnelProfileShape = (TunnelProfileShape)DPT_ResponsiveGUI.EnumPopup(tunnelProfileShape, GUILayout.MaxWidth(220));
                DPT_TooltipHelper.Set(isBridgeMode ? "Bridge Shape: Changes the deck and underside of the span." :
                    "Tunnel Profile: Changes the tunnel bore.");
                DPT_ResponsiveGUI.FlexibleSpace();
                DPT_ResponsiveGUI.EndHorizontal();

                if (!isBridgeMode)
                {
                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    string coverTip = "Min Cover Depth: Minimum solid ground required directly above every point of the route. Segments with less than this (or no ground at all) are invalid and shown red.";
                    DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Min Cover Depth:", coverTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Min Cover Depth:", coverTip), GUI.skin.label));
                    DPT_TooltipHelper.Set(coverTip);
                    tunnelMinCoverDepth = DPT_ResponsiveGUI.Slider(tunnelMinCoverDepth, 0.1f, 30f, GUILayout.MaxWidth(220));
                    DPT_TooltipHelper.Set(coverTip);
                    DPT_ResponsiveGUI.FlexibleSpace();
                    DPT_ResponsiveGUI.EndHorizontal();
                }
                else
                {
                    EditorGUILayout.HelpBox(DPT_Localization.T("Place both ends on exterior surfaces and lift intermediate nodes into open air. Selected faces define the span outline; otherwise use the bridge shape above."), MessageType.Info);
                }
                DrawEndpointFaceControls();
            }
            else
            {
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                string sculptModeTip = DPT_TerrainHotkeys.Tips("Surface path operation.", "path.Sculpt0", "path.Sculpt1", "path.Sculpt2", "path.Sculpt3", "path.Sculpt4", "path.Geometry", "path.Create");
                DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Sculpt Mode:", sculptModeTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Sculpt Mode:", sculptModeTip), GUI.skin.label));
                DPT_TooltipHelper.Set(sculptModeTip);
                splineSculptMode = (SplineSculptMode)DPT_ResponsiveGUI.EnumPopup(splineSculptMode, GUILayout.MaxWidth(220));
                DPT_TooltipHelper.Set(sculptModeTip);
                DPT_ResponsiveGUI.FlexibleSpace();
                DPT_ResponsiveGUI.EndHorizontal();

                if (splineSculptMode == SplineSculptMode.Steps)
                {
                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    string stepHeightTip = "Step Height: Vertical height of each stair riser in meters.";
                    DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Step Height:", stepHeightTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Step Height:", stepHeightTip), GUI.skin.label));
                    DPT_TooltipHelper.Set(stepHeightTip);
                    splineStepHeight = DPT_ResponsiveGUI.Slider(splineStepHeight, 0.1f, 5.0f, GUILayout.MaxWidth(220));
                    DPT_TooltipHelper.Set(stepHeightTip);
                    DPT_ResponsiveGUI.FlexibleSpace();
                    DPT_ResponsiveGUI.EndHorizontal();

                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    string stepDepthTip = "Step Depth: Forward tread run between risers in meters. This is measured along the spline footprint, independently of Step Height.";
                    DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Step Depth:", stepDepthTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Step Depth:", stepDepthTip), GUI.skin.label));
                    DPT_TooltipHelper.Set(stepDepthTip);
                    splineStepDepth = DPT_ResponsiveGUI.Slider(splineStepDepth, 0.1f, 20.0f, GUILayout.MaxWidth(220));
                    DPT_TooltipHelper.Set(stepDepthTip);
                    DPT_ResponsiveGUI.FlexibleSpace();
                    DPT_ResponsiveGUI.EndHorizontal();

                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    string riserBevelTip = "Step Bevel: Fraction of each step transition used for the rounded tread/riser edge. Smaller values stay steep and crisp; larger values create broader worn roundovers.";
                    DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Step Bevel:", riserBevelTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Step Bevel:", riserBevelTip), GUI.skin.label));
                    DPT_TooltipHelper.Set(riserBevelTip);
                    splineStepRiserBevel = DPT_ResponsiveGUI.Slider(splineStepRiserBevel, 0.01f, 0.5f, GUILayout.MaxWidth(220));
                    DPT_TooltipHelper.Set(riserBevelTip);
                    DPT_ResponsiveGUI.FlexibleSpace();
                    DPT_ResponsiveGUI.EndHorizontal();
                }

                _ = DPT_ResponsiveGUI.BeginHorizontal();
                string heightOffsetTip = "Height Offset: Raises or lowers the path elevation profile above or below the node handles.";
                DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Height Offset:", heightOffsetTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Height Offset:", heightOffsetTip), GUI.skin.label));
                DPT_TooltipHelper.Set(heightOffsetTip);
                splineHeightOffset = DPT_ResponsiveGUI.Slider(splineHeightOffset, -50f, 50f, GUILayout.MaxWidth(220));
                DPT_TooltipHelper.Set(heightOffsetTip);
                DPT_ResponsiveGUI.FlexibleSpace();
                DPT_ResponsiveGUI.EndHorizontal();

                _ = DPT_ResponsiveGUI.BeginHorizontal();
                string crossSectionTip = "Cross Section: Flat roadbed, Crowned (domed road profile with drainage), or U-shaped Curved Trench.";
                DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Cross Section:", crossSectionTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Cross Section:", crossSectionTip), GUI.skin.label));
                DPT_TooltipHelper.Set(crossSectionTip);
                splineCrossSection = (SplineCrossSection)DPT_ResponsiveGUI.EnumPopup(splineCrossSection, GUILayout.MaxWidth(220));
                DPT_TooltipHelper.Set(crossSectionTip);
                DPT_ResponsiveGUI.FlexibleSpace();
                DPT_ResponsiveGUI.EndHorizontal();

                if (splineCrossSection == SplineCrossSection.Crowned)
                {
                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    string crownTip = "Crown Height: Elevation of the crowned road center for drainage in meters.";
                    DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Crown Height:", crownTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Crown Height:", crownTip), GUI.skin.label));
                    DPT_TooltipHelper.Set(crownTip);
                    splineCrownHeight = DPT_ResponsiveGUI.Slider(splineCrownHeight, 0.05f, 10f, GUILayout.MaxWidth(220));
                    DPT_TooltipHelper.Set(crownTip);
                    DPT_ResponsiveGUI.FlexibleSpace();
                    DPT_ResponsiveGUI.EndHorizontal();
                }
                else if (splineCrossSection == SplineCrossSection.CurvedTrench || splineSculptMode == SplineSculptMode.CarveTrench)
                {
                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    string trenchTip = "Trench Depth: Depth of the excavated channel in meters.";
                    DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Trench Depth:", trenchTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Trench Depth:", trenchTip), GUI.skin.label));
                    DPT_TooltipHelper.Set(trenchTip);
                    splineTrenchDepth = DPT_ResponsiveGUI.Slider(splineTrenchDepth, 0.2f, 50f, GUILayout.MaxWidth(220));
                    DPT_TooltipHelper.Set(trenchTip);
                    DPT_ResponsiveGUI.FlexibleSpace();
                    DPT_ResponsiveGUI.EndHorizontal();
                }
            }

            if (!IsVolumePathMode)
            {
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Label(DPT_Localization.T("Strength:"), DPT_Localization.TextWidth(115, DPT_Localization.T("Strength:"), GUI.skin.label));
                splineFlattenStrength = DPT_ResponsiveGUI.Slider(splineFlattenStrength, 0.05f, 1.0f, GUILayout.MaxWidth(220));
                DPT_TooltipHelper.Set("Strength: How aggressively the terrain elevation deforms to match the spline profile.");
                DPT_ResponsiveGUI.FlexibleSpace();
                DPT_ResponsiveGUI.EndHorizontal();
            }

            if (!IsVolumePathMode)
            {
                EditorGUILayout.Space(3);
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                string pathBiomeTip = "Path Biome: Choose whether the path is painted with a single solid biome or a multi-stop gradient ramp.";
                DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Path Biome:", pathBiomeTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Path Biome:", pathBiomeTip), GUI.skin.label));
                DPT_TooltipHelper.Set(pathBiomeTip);
                bool isSingleBiome = !splineUseGradient;
                if (DPT_ResponsiveGUI.Toggle(isSingleBiome, DPT_TerrainHotkeys.Content("Single Biome", "Paints one selected biome along the entire path length."), PremiumStyles.MiniBtnLeft, GUILayout.ExpandWidth(false), GUILayout.Height(18)))
                {
                    splineUseGradient = false;
                }
                DPT_TooltipHelper.Set("Single Biome: Paints one selected biome along the entire path length.");
                if (DPT_ResponsiveGUI.Toggle(splineUseGradient, DPT_TerrainHotkeys.Content("Gradient Ramp", "Blends multiple biomes sequentially from start to end along the path length."), PremiumStyles.MiniBtnRight, GUILayout.ExpandWidth(false), GUILayout.Height(18)))
                {
                    splineUseGradient = true;
                }
                DPT_TooltipHelper.Set("Gradient Ramp: Blends multiple biomes sequentially from start to end along the path length.");
                DPT_ResponsiveGUI.FlexibleSpace();
                DPT_ResponsiveGUI.EndHorizontal();

                _ = DPT_ResponsiveGUI.BeginHorizontal();
                string sharpTip = "Blend Sharpness: Transition contrast between path and surrounding biomes (0.0 = Soft gradual gradient, 1.0 = Crisp stylized border).";
                DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Blend Sharpness:", sharpTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Blend Sharpness:", sharpTip), GUI.skin.label));
                DPT_TooltipHelper.Set(sharpTip);
                brushSettings.blendSharpness = DPT_ResponsiveGUI.Slider(brushSettings.blendSharpness, 0.0f, 1.0f, GUILayout.MaxWidth(220));
                DPT_TooltipHelper.Set(sharpTip);
                DPT_ResponsiveGUI.FlexibleSpace();
                DPT_ResponsiveGUI.EndHorizontal();

                if (!splineUseGradient)
                {
                    EditorGUILayout.Space(2);
                    DrawBiomeQuickPaletteRow();
                }

                if (splineUseGradient)
                {
                    splineGradientRamp ??= new BiomeGradientRamp();
                    if (splineGradientRamp.stops.Count == 0)
                    {
                        splineGradientRamp.InitDual(brushSettings.activeGroundID, gradientSecondaryGroundID);
                    }

                    _ = DPT_ResponsiveGUI.BeginVertical(EditorStyles.helpBox);
                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    DPT_ResponsiveGUI.Label(DPT_Localization.T("Longitudinal Biome Ramp:"), RichLabelStyle, GUILayout.ExpandWidth(false));
                    DPT_ResponsiveGUI.FlexibleSpace();
                    string addStopTip = "Add Stop: Adds a new elevation/longitudinal stop along the path length.";
                    if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("+ Add Stop", addStopTip), PremiumStyles.MiniBtnLeft, GUILayout.ExpandWidth(false), GUILayout.Height(18)))
                    {
                        Undo.RecordObject(this, "Add Path Ramp Stop");
                        float newPos = 0.5f;
                        if (splineGradientRamp.stops.Count > 0)
                        {
                            newPos = Mathf.Clamp01(splineGradientRamp.stops[^1].position * 0.5f);
                        }
                        splineGradientRamp.stops.Add(new BiomeRampStop(newPos, brushSettings.activeGroundID));
                        splineGradientRamp.SortStops();
                    }
                    DPT_TooltipHelper.Set(addStopTip);
                    string resetDualTip = "Reset Dual: Resets the ramp to 2 stops (start to end).";
                    if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Reset Dual", resetDualTip), PremiumStyles.MiniBtnRight, GUILayout.ExpandWidth(false), GUILayout.Height(18)))
                    {
                        Undo.RecordObject(this, "Reset Path Ramp");
                        splineGradientRamp.InitDual(brushSettings.activeGroundID, gradientSecondaryGroundID);
                    }
                    DPT_TooltipHelper.Set(resetDualTip);
                    DPT_ResponsiveGUI.EndHorizontal();

                    for (int s = 0; s < splineGradientRamp.stops.Count; s++)
                    {
                        _ = DPT_ResponsiveGUI.BeginHorizontal();
                        string stopTip = $"Stop #{s + 1} position along the path length (0.0 = Start, 1.0 = End).";
                        DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content($"Stop {s + 1}:", stopTip), DPT_Localization.TextWidth(50, DPT_TerrainHotkeys.Content($"Stop {s + 1}:", stopTip), GUI.skin.label));
                        DPT_TooltipHelper.Set(stopTip);
                        splineGradientRamp.stops[s].position = DPT_ResponsiveGUI.Slider(splineGradientRamp.stops[s].position, 0f, 1f, GUILayout.MaxWidth(180));
                        DPT_TooltipHelper.Set(stopTip);
                        splineGradientRamp.stops[s].biomeID = DPT_ResponsiveGUI.IntField(splineGradientRamp.stops[s].biomeID, GUILayout.Width(26));
                        DPT_TooltipHelper.Set($"Biome ID assigned to Stop #{s + 1}.");
                        BiomePreset bp = groundLibrary != null ? groundLibrary.GetBiomeByID(splineGradientRamp.stops[s].biomeID) : null;
                        string bName = (bp != null && !string.IsNullOrEmpty(bp.name)) ? bp.name : $"Biome {splineGradientRamp.stops[s].biomeID}";
                        DPT_ResponsiveGUI.Label(bName, GUILayout.Width(90));
                        if (splineGradientRamp.stops.Count > 2)
                        {
                            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("-", "Remove this stop from the ramp."), PremiumStyles.MiniBtn, DPT_Localization.TextWidth(20, DPT_TerrainHotkeys.Content("-", "Remove this stop from the ramp."), PremiumStyles.MiniBtn), GUILayout.Height(18)))
                            {
                                Undo.RecordObject(this, "Remove Path Ramp Stop");
                                splineGradientRamp.stops.RemoveAt(s);
                                GUIUtility.ExitGUI();
                            }
                            DPT_TooltipHelper.Set("Remove Stop: Deletes this stop from the ramp.");
                        }
                        DPT_ResponsiveGUI.FlexibleSpace();
                        DPT_ResponsiveGUI.EndHorizontal();
                    }
                    DPT_ResponsiveGUI.EndVertical();
                }

                _ = DPT_ResponsiveGUI.BeginHorizontal();
                string shoulderTip = "Add Shoulders: Layers a secondary biome along the outer banks or road verges of the path.";
                GUI.backgroundColor = splineEnableShoulder ? DPT_CoreGUI.ButtonGreen : Color.white;
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Add Shoulders", shoulderTip), PremiumStyles.MiniBtn, GUILayout.ExpandWidth(false), GUILayout.Height(18)))
                {
                    splineEnableShoulder = !splineEnableShoulder;
                }
                GUI.backgroundColor = Color.white;
                DPT_TooltipHelper.Set(shoulderTip);
                if (splineEnableShoulder)
                {
                    DPT_ResponsiveGUI.Space(8);
                    string bankBiomeTip = "Bank Biome: Biome ID assigned to the outer shoulders or embankments of the path.";
                    DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Bank Biome:", bankBiomeTip), DPT_Localization.TextWidth(75, DPT_TerrainHotkeys.Content("Bank Biome:", bankBiomeTip), GUI.skin.label));
                    DPT_TooltipHelper.Set(bankBiomeTip);
                    splineShoulderBiomeID = DPT_ResponsiveGUI.IntField(splineShoulderBiomeID, GUILayout.Width(26));
                    DPT_TooltipHelper.Set(bankBiomeTip);
                    BiomePreset sBp = groundLibrary != null ? groundLibrary.GetBiomeByID(splineShoulderBiomeID) : null;
                    string sName = (sBp != null && !string.IsNullOrEmpty(sBp.name)) ? sBp.name : $"Biome {splineShoulderBiomeID}";
                    DPT_ResponsiveGUI.Label(sName, GUILayout.ExpandWidth(false));
                }
                DPT_ResponsiveGUI.FlexibleSpace();
                DPT_ResponsiveGUI.EndHorizontal();

                if (splineEnableShoulder)
                {
                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    string bankWidthTip = "Bank Width: Fraction of path half-width blending from road to shoulder (e.g. 0.35 = outer 35% on each side). The yellow preview line marks the equal road/shoulder blend. The shoulder continues into Blend Falloff.";
                    DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Bank Width:", bankWidthTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Bank Width:", bankWidthTip), GUI.skin.label));
                    DPT_TooltipHelper.Set(bankWidthTip);
                    splineShoulderWidthFraction = DPT_ResponsiveGUI.Slider(splineShoulderWidthFraction, 0.05f, 0.70f, GUILayout.MaxWidth(220));
                    DPT_TooltipHelper.Set(bankWidthTip);
                    DPT_ResponsiveGUI.FlexibleSpace();
                    DPT_ResponsiveGUI.EndHorizontal();

                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    string bankBlendTip = "Bank Blend: Transition softness between the main road channel and the bank/shoulder.";
                    DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Bank Blend:", bankBlendTip), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Bank Blend:", bankBlendTip), GUI.skin.label));
                    DPT_TooltipHelper.Set(bankBlendTip);
                    splineBankBlend = DPT_ResponsiveGUI.Slider(splineBankBlend, 0.01f, 1.0f, GUILayout.MaxWidth(220));
                    DPT_TooltipHelper.Set(bankBlendTip);
                    DPT_ResponsiveGUI.FlexibleSpace();
                    DPT_ResponsiveGUI.EndHorizontal();
                }
            }

            EditorGUILayout.Space(4);
            _ = DPT_ResponsiveGUI.BeginHorizontal();

            if (isBridgeMode)
            {
                GUI.backgroundColor = DPT_CoreGUI.ButtonGreen;
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Create Bridge", "Builds an outward-facing span between the two exterior attachment surfaces."),
                        PremiumStyles.MiniBtn, GUILayout.ExpandWidth(false), GUILayout.Height(20)))
                    ExecuteBridgePathCreate();
                GUI.backgroundColor = Color.white;
            }
            else if (isTunnelMode)
            {
                GUI.backgroundColor = DPT_CoreGUI.ButtonGreen;
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Paint Tunnel", "Paints the active biome onto the interior walls of this carved tunnel without affecting surface terrain above."), PremiumStyles.MiniBtnLeft, GUILayout.ExpandWidth(false), GUILayout.Height(20)))
                {
                    ExecuteTunnelPathPaint();
                }
                DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("path.Paint", "Paint Tunnel: Re-paints the interior walls along the tunnel path using the active biome."));
                GUI.backgroundColor = DPT_CoreGUI.ButtonGreen;
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Create Tunnel", "Performs both tunnel creation and wall biome painting."), PremiumStyles.MiniBtnRight, GUILayout.ExpandWidth(false), GUILayout.Height(20)))
                {
                    ExecuteTunnelCreateAndPaint();
                }
                DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("path.Create", "Create Tunnel: Carves the tunnel and paints the tunnel walls."));
                GUI.backgroundColor = Color.white;
            }
            else
            {
                GUI.backgroundColor = DPT_CoreGUI.ButtonGreen;
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Paint Path", "Paints the active selected biome along the spline path across all intersecting terrain tiles."), PremiumStyles.MiniBtnLeft, GUILayout.ExpandWidth(false), GUILayout.Height(20)))
                {
                    ExecuteSplineBiomePaint();
                }
                DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("path.Paint", "Paint Biome: Automatically paints the active selected Biome along the entire spline path."));

                GUI.backgroundColor = DPT_CoreGUI.ButtonGreen;
                string sculptBtnText = splineSculptMode switch
                {
                    SplineSculptMode.RaiseEmbankment => "Raise Embankment",
                    SplineSculptMode.CarveTrench => "Carve Riverbed",
                    SplineSculptMode.SmoothCorridor => "Smooth Path",
                    SplineSculptMode.Steps => "Carve Steps",
                    _ => "Create Path"
                };
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content(sculptBtnText, "Sculpts and creates terrain elevations along the spline path using the selected mode and height offset."), PremiumStyles.MiniBtnMid, GUILayout.ExpandWidth(false), GUILayout.Height(20)))
                {
                    ExecuteSplineTerrainCarve();
                }
                DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("path.Geometry", "Create Path: Conforms terrain elevation along the spline curve across all intersecting tiles."));

                GUI.backgroundColor = DPT_CoreGUI.ButtonGreen;
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Create & Paint", "Performs both path terrain creation and biome painting in one single click."), PremiumStyles.MiniBtnRight, GUILayout.ExpandWidth(false), GUILayout.Height(20)))
                {
                    ExecuteSplineCreateAndPaint();
                }
                DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("path.Create", "Create & Paint: Create terrain path elevation and paint the road biome in a single click."));
            }
            GUI.backgroundColor = Color.white;
            DPT_ResponsiveGUI.FlexibleSpace();

            DPT_ResponsiveGUI.EndHorizontal();
            DPT_ResponsiveGUI.EndVertical();
            EditorGUILayout.Space(2);
        }

        private void ExecuteSplineCreateAndPaint()
        {
            if (splineNodes == null || splineNodes.Count < 2)
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("Insufficient Path Nodes"), DPT_Localization.T("Please click on the terrain in SceneView to place at least 2 spline nodes first."), DPT_Localization.T("OK"));
                return;
            }

            DPT_UndoUtility.ClearStrokeTracking();
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            DPT_UndoUtility.SetTerrainGroupName("Create & Paint Spline Path");

            ExecuteSplineTerrainCarve(beginUndoStroke: false);
            ExecuteSplineBiomePaint(beginUndoStroke: false);

            Undo.CollapseUndoOperations(undoGroup);
        }

        private void ExecuteSplineBiomePaint(bool beginUndoStroke = true)
        {
            if (splineNodes == null || splineNodes.Count < 2)
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("Insufficient Path Nodes"), DPT_Localization.T("Please click on the terrain in SceneView to place at least 2 spline nodes first."), DPT_Localization.T("OK"));
                return;
            }

            if (beginUndoStroke)
            {
                DPT_UndoUtility.BeginStroke();
            }

            List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            _ = allTiles.RemoveAll(t => !IsTilePaintable(t.gameObject));
            if ((allTiles == null || allTiles.Count == 0) && targetObject != null && IsTilePaintable(targetObject))
            {
                MeshFilter mf = targetObject.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    allTiles = new List<DPT_GroundBrushUtility.TerrainTileContext>
                    {
                        new() { gameObject = targetObject, transform = targetObject.transform, meshFilter = mf, mesh = mf.sharedMesh, collider = targetObject.GetComponent<MeshCollider>() }
                    };
                }
            }

            bool isPaintingStairs =
                splineSculptMode == SplineSculptMode.Steps;

            DPT_SurfaceSplineUtility.PaintSplineBiome(
                            splineNodes,
                            isSplineClosed,
                            splineRoadWidth,
                            splineFalloffWidth,
                            brushSettings.activeGroundID,
                            allTiles,
                            groundLibrary,
                            brushSettings,
                            splineMaxVerticalDistance,
                            splineUseGradient,
                            splineGradientRamp,
                            splineEnableShoulder,
                            splineShoulderBiomeID,
                            splineShoulderWidthFraction,
                            allowSubdivision: !isPaintingStairs,
                            stairSurfaceMode: isPaintingStairs,
                            stairStepHeight: splineStepHeight,
                            stairStepDepth: splineStepDepth,
                            stairHeightOffset: splineHeightOffset,
                            stairRiserBevel: splineStepRiserBevel);
            Repaint();
            SceneView.RepaintAll();
        }

        private void ExecuteBridgePathCreate()
        {
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            tiles.RemoveAll(t => !IsTileSculptable(t.gameObject));
            EnsureTargetObjectInTiles(tiles);
            DPT_UndoUtility.ClearStrokeTracking();
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            DPT_UndoUtility.SetTerrainGroupName("Create Bridge Path");
            DPT_UndoUtility.RecordTilesUndo(tiles, "Create Bridge Path");
            try
            {
                if (!DPT_SurfaceTunnelUtility.CreateBridgeAlongPath(
                        splineNodes, isSplineClosed, tunnelRadius, brushSettings,
                        groundLibrary, tiles, out string failure, bridgeProfileShape))
                {
                    EditorUtility.DisplayDialog(DPT_Localization.T("Bridge Path Invalid"), DPT_Localization.T(failure), DPT_Localization.T("OK"));
                    return;
                }
                ClearEndpointFacePinsAfterCreation();
                DPT_GroundBrushUtility.MarkTileCacheDirty();
                SyncSceneTerrainTiles();
                Repaint();
                SceneView.RepaintAll();
            }
            finally { Undo.CollapseUndoOperations(group); }
        }


        private void ExecuteTunnelPathCarve(bool beginUndoStroke = true)
        {
            if (splineNodes == null || splineNodes.Count < 2)
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("Insufficient Path Nodes"), DPT_Localization.T("Please click on the terrain in SceneView to place at least 2 spline nodes first."), DPT_Localization.T("OK"));
                return;
            }

            List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            _ = allTiles.RemoveAll(t => !IsTileSculptable(t.gameObject));
            if ((allTiles == null || allTiles.Count == 0) && targetObject != null && IsTileSculptable(targetObject))
            {
                MeshFilter mf = targetObject.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    allTiles = new List<DPT_GroundBrushUtility.TerrainTileContext>
                    {
                        new() { gameObject = targetObject, transform = targetObject.transform, meshFilter = mf, mesh = mf.sharedMesh, collider = targetObject.GetComponent<MeshCollider>() }
                    };
                }
            }

            if (beginUndoStroke)
            {
                DPT_UndoUtility.BeginStroke();
                DPT_UndoUtility.SetTerrainGroupName("Carve Tunnel Path");
            }

            DPT_UndoUtility.RecordTilesUndo(allTiles, "Carve Tunnel Path");

            bool ok = DPT_SurfaceTunnelUtility.CarveTunnelAlongPath(
                splineNodes,
                isSplineClosed,
                tunnelRadius,
                tunnelMinCoverDepth,
                tunnelPaintWhileCarving,
                brushSettings,
                groundLibrary,
                allTiles,
                out string failureReason,
                tunnelProfileShape);

            if (!ok)
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("Tunnel Path Invalid"), DPT_Localization.T(failureReason ?? "The tunnel path could not be carved."), DPT_Localization.T("OK"));
                return;
            }

            ClearEndpointFacePinsAfterCreation();

            Repaint();
            SceneView.RepaintAll();
        }

        private void ExecuteTunnelPathPaint(bool beginUndoStroke = true)
        {
            if (splineNodes == null || splineNodes.Count < 2)
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("Insufficient Path Nodes"), DPT_Localization.T("Please place at least 2 spline nodes first."), DPT_Localization.T("OK"));
                return;
            }

            List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            _ = allTiles.RemoveAll(t => !IsTilePaintable(t.gameObject));

            if (beginUndoStroke)
            {
                DPT_UndoUtility.BeginStroke();
            }
            bool ok = DPT_SurfaceTunnelUtility.PaintTunnelAlongPath(
                splineNodes,
                isSplineClosed,
                tunnelRadius,
                brushSettings,
                groundLibrary,
                allTiles);

            if (!ok)
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("Paint Tunnel"), DPT_Localization.T("Could not paint tunnel walls. Ensure the tunnel has been carved first."), DPT_Localization.T("OK"));
            }
            Repaint();
            SceneView.RepaintAll();
        }

        private void ExecuteTunnelCreateAndPaint()
        {
            if (splineNodes == null || splineNodes.Count < 2)
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("Insufficient Path Nodes"), DPT_Localization.T("Please place at least 2 spline nodes first."), DPT_Localization.T("OK"));
                return;
            }

            DPT_UndoUtility.ClearStrokeTracking();
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            DPT_UndoUtility.SetTerrainGroupName("Create & Paint Tunnel Path");

            ExecuteTunnelPathCarve(beginUndoStroke: false);

            if (!tunnelPaintWhileCarving)
            {
                SyncSceneTerrainTiles();
                ExecuteTunnelPathPaint(beginUndoStroke: false);
            }

            Undo.CollapseUndoOperations(undoGroup);
        }

        private void ExecuteSplineTerrainCarve(bool beginUndoStroke = true)
        {
            if (splineNodes == null || splineNodes.Count < 2)
            {
                _ = EditorUtility.DisplayDialog(DPT_Localization.T("Insufficient Path Nodes"), DPT_Localization.T("Please click on the terrain in SceneView to place at least 2 spline nodes first."), DPT_Localization.T("OK"));
                return;
            }

            if (beginUndoStroke)
            {
                DPT_UndoUtility.BeginStroke();
            }

            List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            _ = allTiles.RemoveAll(t => !IsTileSculptable(t.gameObject));
            if ((allTiles == null || allTiles.Count == 0) && targetObject != null && IsTileSculptable(targetObject))
            {
                MeshFilter mf = targetObject.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    allTiles = new List<DPT_GroundBrushUtility.TerrainTileContext>
                    {
                        new() { gameObject = targetObject, transform = targetObject.transform, meshFilter = mf, mesh = mf.sharedMesh, collider = targetObject.GetComponent<MeshCollider>() }
                    };
                }
            }

            DPT_SurfaceSplineUtility.SculptSplineTerrain(
                                        splineNodes,
                                        isSplineClosed,
                                        splineRoadWidth,
                                        splineFalloffWidth,
                                        splineFlattenStrength,
                                        splineSculptMode,
                                        splineHeightOffset,
                                        splineCrossSection,
                                        splineCrownHeight,
                                        splineTrenchDepth,
                                        allTiles,
                                        brushSettings.isSmoothShaded,
                                        brushSettings.enableDynamicTopology,
                                        brushSettings.maxEdgeLength,
                                        splineMaxVerticalDistance,
                                        splineStepHeight,
                                        splineStepRiserBevel,
                                        brushSettings.falloffMode,
                                        splineEdgeSmoothing,
                                        splineStepDepth);
            Repaint();
            SceneView.RepaintAll();
        }

        private bool DrawSceneViewSplineTool(SceneView sceneView)
        {
            foreach (SplineNode node in splineNodes) node.useWorldSpacePath = IsVolumePathMode;
            Event e = Event.current;
            int controlID = GUIUtility.GetControlID("DPT_SplinePathTool".GetHashCode(), FocusType.Passive);
            bool cameraNavigation = e.alt || DPT_TerrainHotkeys.IsFlyCameraActive;
            if (cameraNavigation && e.type != EventType.Repaint) return false;
            if (!cameraNavigation) HandleUtility.AddDefaultControl(controlID);

            if (splineNodes.Count < 2) { FinishEndpointSelectionStroke(); _pendingEndpointFacePick = -1; }
            bool selectingEndpointFaces = _pendingEndpointFacePick >= 0 && IsVolumePathMode;
            if (selectingEndpointFaces && !cameraNavigation) return DrawEndpointSelectionSceneGUI(sceneView, controlID);
            if (endpointStrokeControl != 0) FinishEndpointSelectionStroke();

            Ray mouseRay = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            Vector3 hitPoint = Vector3.zero, hitNormal = Vector3.up;
            bool hasHit = false;
            if (!cameraNavigation)
                hasHit = DPT_GroundBrushUtility.TryRaycastActiveTerrain(mouseRay, 2000f,
                    out _, out hitPoint, out hitNormal, out _);

            Vector3 snappedPoint = hitPoint;
            Vector3 snappedNormal = hitNormal;

            if (hasHit && e.shift)
            {
                int refIndex = -1;
                if (_isDraggingSplineNode && selectedSplineNode > 0)
                {
                    refIndex = selectedSplineNode - 1;
                }
                else if (!_isDraggingSplineNode && splineNodes.Count > 0)
                {
                    refIndex = splineNodes.Count - 1;
                }

                if (refIndex >= 0 && refIndex < splineNodes.Count)
                {
                    Vector3 refPos = splineNodes[refIndex].position;
                    Vector3 diff = snappedPoint - refPos;

                    if (Mathf.Abs(diff.x) > Mathf.Abs(diff.z))
                    {
                        snappedPoint.z = refPos.z;
                    }
                    else
                    {
                        snappedPoint.x = refPos.x;
                    }
                    Ray verticalRay = new(new Vector3(snappedPoint.x, hitPoint.y + 5f, snappedPoint.z), Vector3.down);
                    if (DPT_GroundBrushUtility.TryRaycastActiveTerrain(verticalRay, 10f, out _,
                        out Vector3 vHitPoint, out Vector3 vHitNormal, out _))
                    {
                        snappedPoint = vHitPoint;
                        snappedNormal = vHitNormal;
                    }
                }
            }
            if (!cameraNavigation && !selectingEndpointFaces && selectedSplineNode >= 0 && selectedSplineNode < splineNodes.Count)
            {
                SplineNode selNode = splineNodes[selectedSplineNode];
                float selT = (float)selectedSplineNode / Mathf.Max(1, isSplineClosed ? splineNodes.Count : splineNodes.Count - 1);

                EditorGUI.BeginChangeCheck();
                bool pinnedEndpoint = IsVolumePathMode && selNode.hasPinnedFace && (selectedSplineNode == 0 || selectedSplineNode == splineNodes.Count - 1);
                Vector3 newPos = pinnedEndpoint ? selNode.position : Handles.PositionHandle(selNode.position, selNode.rotation);
                bool positionChanged = EditorGUI.EndChangeCheck();
                EditorGUI.BeginChangeCheck();
                Quaternion newRot = Handles.RotationHandle(
                    DPT_SurfaceSplineUtility.GetNodeHandleRotation(selectedSplineNode, splineNodes, isSplineClosed), selNode.position);
                bool rotationChanged = EditorGUI.EndChangeCheck();
                if (positionChanged || rotationChanged)
                {
                    Undo.RecordObject(this, "Transform Spline Node");
                    selNode.position = newPos;
                    if (rotationChanged) { selNode.rotation = newRot; selNode.hasCustomRotation = true; }
                    sceneView.Repaint();
                }
                Vector3 nodeUp = selNode.rotation * Vector3.up;
                Vector3 nodeTangent = Vector3.forward;
                if (splineNodes.Count >= 2)
                {
                    float dt = 0.005f;
                    Vector3 pA = DPT_SurfaceSplineUtility.EvaluatePath(Mathf.Clamp01(selT - dt), splineNodes, isSplineClosed);
                    Vector3 pB = DPT_SurfaceSplineUtility.EvaluatePath(Mathf.Clamp01(selT + dt), splineNodes, isSplineClosed);
                    nodeTangent = (pB - pA).normalized;
                }
                Vector3 nodeRight = Vector3.Cross(nodeUp, nodeTangent).normalized;
                if (nodeRight.sqrMagnitude < 0.001f)
                {
                    nodeRight = Vector3.Cross(Vector3.up, nodeTangent).normalized;
                }

                float currentHalfW = SplinePathHalfWidth * selNode.widthMultiplier;
                Vector3 rightHandlePos = selNode.position + (nodeRight * currentHalfW);
                Vector3 leftHandlePos = selNode.position - (nodeRight * currentHalfW);
                float handleCapSize = HandleUtility.GetHandleSize(rightHandlePos) * 0.12f;

                Handles.color = new Color(1f, 0.75f, 0.2f, 0.6f);
                Handles.DrawDottedLine(leftHandlePos, rightHandlePos, 3f);

                Handles.color = new Color(1f, 0.75f, 0.2f, 0.95f);
                EditorGUI.BeginChangeCheck();
                Vector3 newRightPos = Handles.Slider(rightHandlePos, nodeRight, handleCapSize, Handles.SphereHandleCap, 0.1f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(this, "Scale Node Width");
                    float newDist = Vector3.Dot(newRightPos - selNode.position, nodeRight);
                    selNode.widthMultiplier = Mathf.Clamp(newDist / Mathf.Max(0.1f, SplinePathHalfWidth), 0.05f, 15.0f);
                    sceneView.Repaint();
                    Repaint();
                }

                EditorGUI.BeginChangeCheck();
                Vector3 newLeftPos = Handles.Slider(leftHandlePos, -nodeRight, handleCapSize, Handles.SphereHandleCap, 0.1f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(this, "Scale Node Width");
                    float newDist = Vector3.Dot(selNode.position - newLeftPos, nodeRight);
                    selNode.widthMultiplier = Mathf.Clamp(newDist / Mathf.Max(0.1f, SplinePathHalfWidth), 0.05f, 15.0f);
                    sceneView.Repaint();
                    Repaint();
                }
            }

            if (!cameraNavigation && e.type == EventType.MouseDown && e.button == 0 && !selectingEndpointFaces)
            {
                if (GUIUtility.hotControl == 0)
                {
                    int clickedNode = -1;
                    float minScreenDist = 22f;

                    for (int i = 0; i < splineNodes.Count; i++)
                    {
                        Vector2 nodeScreenPos = HandleUtility.WorldToGUIPoint(splineNodes[i].position);
                        float screenDist = Vector2.Distance(e.mousePosition, nodeScreenPos);
                        if (screenDist < minScreenDist)
                        {
                            minScreenDist = screenDist;
                            clickedNode = i;
                        }
                    }

                    if (clickedNode != -1)
                    {
                        selectedSplineNode = clickedNode;
                        _isDraggingSplineNode = !IsVolumePathMode ||
                            ((clickedNode == 0 || clickedNode == splineNodes.Count - 1) && !splineNodes[clickedNode].hasPinnedFace);
                        e.Use();
                        Repaint();
                    }
                    else if (splineNodes.Count >= 2 && DPT_SurfaceSplineUtility.TryGetSplinePointUnderCursor(e.mousePosition, splineNodes, isSplineClosed, 16f, out float screenT, out _))
                    {
                        Undo.RecordObject(this, "Insert Spline Node");
                        int insertIdx = DPT_SurfaceSplineUtility.InsertNodeAtT(splineNodes, screenT, isSplineClosed);
                        selectedSplineNode = insertIdx;
                        _isDraggingSplineNode = false;
                        e.Use();
                        Repaint();
                        sceneView.Repaint();
                    }
                    else if (hasHit && HandleUtility.nearestControl == controlID)
                    {
                        bool insertedOnPath = false;
                        if (!IsVolumePathMode && splineNodes.Count >= 2)
                        {
                            List<(float distance, float t, Vector3 pos)> curLut = DPT_SurfaceSplineUtility.BuildArcLengthLUT(splineNodes, isSplineClosed, 25);
                            DPT_SurfaceSplineUtility.GetClosestPointOnSplinePlanar(snappedPoint, splineNodes, isSplineClosed, curLut, out float cT, out _, out _, out _, out float dist);
                            float nodeWidthMul = DPT_SurfaceSplineUtility.EvaluateWidthMultiplier(cT, splineNodes, isSplineClosed);
                            float roadRadius = (splineRoadWidth * 0.5f * nodeWidthMul) + (splineFalloffWidth * 0.5f);

                            if (dist <= roadRadius && cT > 0.015f && (isSplineClosed || cT < 0.985f))
                            {
                                Undo.RecordObject(this, "Insert Spline Node");
                                int segments = isSplineClosed ? splineNodes.Count : splineNodes.Count - 1;
                                float floatIndex = cT * segments;
                                int insertIdx = Mathf.Clamp(Mathf.FloorToInt(floatIndex) + 1, 1, splineNodes.Count);
                                splineNodes.Insert(insertIdx, new SplineNode(snappedPoint, snappedNormal, nodeWidthMul));
                                selectedSplineNode = insertIdx;
                                insertedOnPath = true;
                                e.Use();
                                Repaint();
                                sceneView.Repaint();
                            }
                        }

                        if (!insertedOnPath)
                        {
                            Undo.RecordObject(this, "Add Spline Node");
                            if (IsVolumePathMode && splineNodes.Count > 1)
                            {
                                splineNodes[^1].ClearPinnedFaces();
                            }
                            splineNodes.Add(new SplineNode(snappedPoint, snappedNormal));
                            selectedSplineNode = splineNodes.Count - 1;
                            _isDraggingSplineNode = true;
                            e.Use();
                            Repaint();
                        }
                    }
                }
            }
            else if (!cameraNavigation && e.type == EventType.MouseDrag && e.button == 0 && _isDraggingSplineNode && selectedSplineNode >= 0 && selectedSplineNode < splineNodes.Count)
            {
                bool isInteriorTunnelNode = IsVolumePathMode && selectedSplineNode > 0 && selectedSplineNode < splineNodes.Count - 1;
                if (hasHit && !isInteriorTunnelNode)
                {
                    Undo.RecordObject(this, "Drag Spline Node");
                    SplineNode draggedNode = splineNodes[selectedSplineNode];
                    draggedNode.position = snappedPoint;
                    draggedNode.normal = snappedNormal;
                    if (IsVolumePathMode && !draggedNode.hasPinnedFace &&
                        (selectedSplineNode == 0 || selectedSplineNode == splineNodes.Count - 1))
                    {
                        AlignAutomaticVolumeEndpointToSurface(draggedNode);
                    }

                    sceneView.Repaint();
                }
                e.Use();
            }
            else if (!cameraNavigation && e.type == EventType.MouseUp && e.button == 0 && _isDraggingSplineNode)
            {
                _isDraggingSplineNode = false;
                e.Use();
            }

            Color themeColor = brushSettings != null ? brushSettings.geometryBrushColor : LightLimeGreen;

            for (int i = 0; i < splineNodes.Count; i++)
            {
                float handleSize = HandleUtility.GetHandleSize(splineNodes[i].position);
                float visualRadius = handleSize * 0.25f;
                Vector3 nodeUp = splineNodes[i].rotation * Vector3.up;

                if (selectedSplineNode == i)
                {
                    Handles.color = new Color(themeColor.r, themeColor.g, themeColor.b, themeColor.a * 0.3f);
                    Handles.DrawSolidDisc(splineNodes[i].position, nodeUp, visualRadius);

                    Handles.color = new Color(themeColor.r, themeColor.g, themeColor.b, themeColor.a * 0.95f);
                    Handles.DrawWireDisc(splineNodes[i].position, nodeUp, visualRadius);
                    Handles.DrawWireDisc(splineNodes[i].position, nodeUp, visualRadius * 0.8f);
                }
                else
                {
                    Handles.color = new Color(themeColor.r, themeColor.g, themeColor.b, themeColor.a * 0.35f);
                    Handles.DrawSolidDisc(splineNodes[i].position, nodeUp, visualRadius);

                    Handles.color = new Color(themeColor.r, themeColor.g, themeColor.b, themeColor.a * 0.9f);
                    Handles.DrawWireDisc(splineNodes[i].position, nodeUp, visualRadius);
                }
            }

            if (e.type == EventType.Repaint)
            {
                int nodeCount = splineNodes.Count;
                DrawPinnedEndpointSelections();
                if (!IsVolumePathMode && nodeCount >= 2)
                {
                    ulong previewKey = DPT_PathPreviewCache.Signature(splineNodes, isSplineClosed, DPT_GroundBrushUtility.GetAllActiveTerrainTiles());
                    DPT_PathPreviewCache.Add(ref previewKey, splineRoadWidth.GetHashCode()); DPT_PathPreviewCache.Add(ref previewKey, splineFalloffWidth.GetHashCode());
                    DPT_PathPreviewCache.Add(ref previewKey, splineHeightOffset.GetHashCode()); DPT_PathPreviewCache.Add(ref previewKey, splineEnableShoulder.GetHashCode());
                    DPT_PathPreviewCache.Add(ref previewKey, splineShoulderWidthFraction.GetHashCode()); DPT_PathPreviewCache.Add(ref previewKey, splineUseGradient.GetHashCode());
                    DPT_PathPreviewCache.Add(ref previewKey, themeColor.GetHashCode());
                    if (brushSettings != null)
                    {
                        DPT_PathPreviewCache.Add(ref previewKey, brushSettings.strength.GetHashCode());
                        DPT_PathPreviewCache.Add(ref previewKey, brushSettings.blendSharpness.GetHashCode());
                        DPT_PathPreviewCache.Add(ref previewKey, brushSettings.falloffMode.GetHashCode());
                        DPT_PathPreviewCache.Add(ref previewKey, brushSettings.isDustingMode.GetHashCode());
                    }
                    DPT_PathPreviewCache.Add(ref previewKey, DPT_MeshQueryCache.Revision.GetHashCode());
                    if (splineUseGradient && splineGradientRamp != null) foreach (var stop in splineGradientRamp.stops)
                    {
                        DPT_PathPreviewCache.Add(ref previewKey, stop.position.GetHashCode()); DPT_PathPreviewCache.Add(ref previewKey, stop.biomeID);
                        var biome = groundLibrary != null ? groundLibrary.GetBiomeByID(stop.biomeID) : null;
                        DPT_PathPreviewCache.Add(ref previewKey, biome != null ? biome.directBaseColor.GetHashCode() : 0);
                    }
                    int samples = Mathf.Clamp(nodeCount * 25, 40, 300);
                    List<Vector3> centerLine = _roadPreviewCenter, leftEdge = _roadPreviewLeft, rightEdge = _roadPreviewRight,
                        leftFalloff = _roadPreviewLeftFalloff, rightFalloff = _roadPreviewRightFalloff,
                        leftShoulder = _roadPreviewLeftShoulder, rightShoulder = _roadPreviewRightShoulder;
                    List<Color> sampleColors = _roadPreviewColors;
                    if (centerLine == null || previewKey != _roadPreviewSignature)
                    {
                        DPT_SurfaceSplineUtility.ClearPlanetoidSphereCache();
                        centerLine = new(samples + 1); leftEdge = new(samples + 1); rightEdge = new(samples + 1);
                        leftFalloff = new(samples + 1); rightFalloff = new(samples + 1); leftShoulder = new(samples + 1); rightShoulder = new(samples + 1); sampleColors = new(samples + 1);
                        float halfRoad = splineRoadWidth * 0.5f;
                        List<Vector3> nodeUps = new(samples + 1);

                        for (int i = 0; i <= samples; i++)
                        {
                            float t = (float)i / samples;
                            Quaternion curRot = DPT_SurfaceSplineUtility.EvaluateRotation(t, splineNodes, isSplineClosed);
                            Vector3 nodeUp = curRot * Vector3.up;
                            Vector3 cPos = DPT_SurfaceSplineUtility.EvaluatePath(t, splineNodes, isSplineClosed) + (nodeUp * splineHeightOffset);
                            centerLine.Add(cPos);
                            nodeUps.Add(nodeUp);
                        }

                        for (int i = 0; i <= samples; i++)
                        {
                            Vector3 cPos = centerLine[i];
                            Vector3 nodeUp = nodeUps[i];

                            Vector3 tang;
                            if (isSplineClosed)
                            {
                                int prev = (i - 1 + samples) % samples;
                                int next = (i + 1) % samples;
                                tang = (centerLine[next] - centerLine[prev]).normalized;
                            }
                            else
                            {
                                if (i == 0)
                                {
                                    tang = (centerLine[1] - centerLine[0]).normalized;
                                }
                                else if (i == samples)
                                {
                                    tang = (centerLine[samples] - centerLine[samples - 1]).normalized;
                                }
                                else
                                {
                                    tang = (centerLine[i + 1] - centerLine[i - 1]).normalized;
                                }
                            }

                            if (tang.sqrMagnitude < 0.001f)
                            {
                                tang = Vector3.forward;
                            }

                            Vector3 right = Vector3.Cross(nodeUp, tang).normalized;
                            if (right.sqrMagnitude < 0.001f)
                            {
                                right = Vector3.Cross(Vector3.up, tang).normalized;
                                if (right.sqrMagnitude < 0.001f)
                                {
                                    right = Vector3.Cross(Vector3.right, tang).normalized;
                                }
                            }

                            float t = (float)i / samples;
                            float nodeWidthMul = DPT_SurfaceSplineUtility.EvaluateWidthMultiplier(t, splineNodes, isSplineClosed);
                            float localHalfRoad = halfRoad * nodeWidthMul;
                            float localTotalWidth = DPT_SurfaceSplineUtility.PathVisibleHalfWidth(localHalfRoad, splineFalloffWidth,
                                brushSettings != null ? brushSettings.falloffMode : BrushFalloffMode.Smooth,
                                brushSettings != null ? brushSettings.blendSharpness : 0.3f,
                                brushSettings != null ? Mathf.Pow(Mathf.Clamp01(brushSettings.strength), 1.3f) : 1f);

                            leftEdge.Add(cPos - (right * localHalfRoad));
                            rightEdge.Add(cPos + (right * localHalfRoad));
                            leftFalloff.Add(cPos - (right * localTotalWidth));
                            rightFalloff.Add(cPos + (right * localTotalWidth));

                            if (splineEnableShoulder && splineShoulderWidthFraction > 0.01f)
                            {
                                float innerDist = localHalfRoad * (1.0f - Mathf.Clamp01(splineShoulderWidthFraction) * 0.5f);
                                leftShoulder.Add(cPos - (right * innerDist));
                                rightShoulder.Add(cPos + (right * innerDist));
                            }

                            Color segCol = themeColor;
                            if (splineUseGradient && splineGradientRamp != null && splineGradientRamp.stops.Count > 0)
                            {
                                float gradientSharpness = brushSettings != null ? Mathf.Clamp01(brushSettings.blendSharpness) * 0.8f : 0.24f;
                                if (brushSettings != null && brushSettings.isDustingMode) gradientSharpness = Mathf.Min(gradientSharpness, 0.35f);
                                splineGradientRamp.Evaluate(t, gradientSharpness, out int bA, out int bB, out _, out float wB);
                                BiomePreset bpA = groundLibrary != null ? groundLibrary.GetBiomeByID(bA) : null;
                                BiomePreset bpB = groundLibrary != null ? groundLibrary.GetBiomeByID(bB) : null;
                                Color cA = bpA != null ? bpA.directBaseColor : themeColor;
                                Color cB = bpB != null ? bpB.directBaseColor : themeColor;
                                segCol = Color.Lerp(cA, cB, wB);
                            }
                            sampleColors.Add(segCol);
                        }

                        _roadPreviewCenter = centerLine; _roadPreviewLeft = leftEdge; _roadPreviewRight = rightEdge;
                        _roadPreviewLeftFalloff = leftFalloff; _roadPreviewRightFalloff = rightFalloff;
                        _roadPreviewLeftShoulder = leftShoulder; _roadPreviewRightShoulder = rightShoulder;
                        _roadPreviewColors = sampleColors; _roadPreviewSignature = previewKey;
                        _roadPreviewFill.Build(centerLine, rightEdge, sampleColors, splineFalloffWidth,
                            splineEnableShoulder && splineShoulderWidthFraction > 0.01f, splineShoulderWidthFraction, themeColor, brushSettings);
                    }

                    _roadPreviewFill.Draw();

                    Handles.color = new Color(themeColor.r, themeColor.g, themeColor.b, themeColor.a * 0.25f);
                    if (brushSettings == null || Mathf.Pow(Mathf.Clamp01(brushSettings.strength), 1.3f) >= DPT_SurfaceSplineUtility.PathPreviewVisibility)
                    {
                        Handles.DrawAAPolyLine(1.5f, leftFalloff.ToArray());
                        Handles.DrawAAPolyLine(1.5f, rightFalloff.ToArray());
                    }

                    Handles.color = new Color(themeColor.r, themeColor.g, themeColor.b, themeColor.a * 0.75f);
                    Handles.DrawAAPolyLine(2.5f, leftEdge.ToArray());
                    Handles.DrawAAPolyLine(2.5f, rightEdge.ToArray());

                    if (splineEnableShoulder && splineShoulderWidthFraction > 0.01f && leftShoulder.Count == samples + 1)
                    {
                        Handles.color = new Color(1f, 0.85f, 0.3f, 0.5f);
                        for (int i = 0; i < samples; i += 2)
                        {
                            Handles.DrawLine(leftShoulder[i], leftShoulder[i + 1]);
                            Handles.DrawLine(rightShoulder[i], rightShoulder[i + 1]);
                        }
                    }

                    Handles.color = new Color(themeColor.r, themeColor.g, themeColor.b, themeColor.a * 0.95f);
                    Handles.DrawAAPolyLine(4.0f, centerLine.ToArray());
                }
                else if (IsVolumePathMode && nodeCount >= 2)
                {
                    List<DPT_GroundBrushUtility.TerrainTileContext> previewTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                    _ = previewTiles.RemoveAll(t => !IsTileSculptable(t.gameObject));

                    float mouthClearance = tunnelRadius * 1.5f;

                    _volumePathPreview.Update(splineNodes, isSplineClosed, isBridgeMode, tunnelRadius, tunnelMinCoverDepth, previewTiles);
                    List<TunnelPathSample> tunnelSamples = _volumePathPreview.samples;
                    var selectedProfile = _volumePathPreview.profile;

                    for (int i = 0; i < tunnelSamples.Count - 1; i++)
                    {
                        bool segOk = tunnelSamples[i].isValid && tunnelSamples[i + 1].isValid;
                        Handles.color = segOk ? new Color(0.25f, 0.95f, 0.4f, 0.9f) : new Color(1f, 0.25f, 0.2f, 0.9f);
                        Handles.DrawAAPolyLine(5f, tunnelSamples[i].position, tunnelSamples[i + 1].position);
                    }

                    int ringStep = Mathf.Max(1, tunnelSamples.Count / 40);
                    for (int i = 0; i < tunnelSamples.Count; i += ringStep)
                    {
                        float sampleT = (float)i / Mathf.Max(1, tunnelSamples.Count - 1);
                        float widthMul = DPT_SurfaceSplineUtility.EvaluateWidthMultiplier(sampleT, splineNodes, isSplineClosed);
                        Handles.color = tunnelSamples[i].isValid ? new Color(0.25f, 0.95f, 0.4f, 0.25f) : new Color(1f, 0.25f, 0.2f, 0.35f);
                        if (selectedProfile != null)
                        {
                            if (tunnelSamples[i].tangent.sqrMagnitude > 0.0001f)
                            {
                                Vector3 up = DPT_SurfaceSplineUtility.EvaluateRotation(sampleT, splineNodes, isSplineClosed) * Vector3.up;
                                var section = DPT_SurfaceTunnelUtility.BuildSelectedFaceRing(selectedProfile,
                                    tunnelSamples[i].position, tunnelSamples[i].tangent, up, sampleT, widthMul, out _);
                                for (int j = 0; j < section.Count; j++) Handles.DrawLine(section[j], section[(j + 1) % section.Count]);
                            }
                        }
                        else if (isBridgeMode)
                        {
                            if (tunnelSamples[i].tangent.sqrMagnitude > 0.0001f)
                            {
                                Vector3 up = DPT_SurfaceSplineUtility.EvaluateRotation(sampleT, splineNodes, isSplineClosed) * Vector3.up;
                                List<Vector3> section = DPT_SurfaceTunnelUtility.BuildBridgeRing(
                                    tunnelSamples[i].position, tunnelSamples[i].tangent, up,
                                    tunnelRadius * widthMul, 16, bridgeProfileShape, out _);
                                for (int j = 0; j < section.Count; j++)
                                    Handles.DrawLine(section[j], section[(j + 1) % section.Count]);
                            }
                        }
                        else
                            Handles.DrawWireDisc(tunnelSamples[i].position, tunnelSamples[i].tangent, tunnelRadius * widthMul);
                    }
                }

                if (!cameraNavigation && !selectingEndpointFaces && !_isDraggingSplineNode && GUIUtility.hotControl == 0)
                {
                    bool hoverInsert = false;
                    Vector3 insertCuePos = Vector3.zero;
                    float cursorRadius = SplinePathHalfWidth;
                    if (nodeCount >= 2 && DPT_SurfaceSplineUtility.TryGetSplinePointUnderCursor(e.mousePosition, splineNodes, isSplineClosed, 16f, out _, out Vector3 screenCuePos))
                    {
                        hoverInsert = true;
                        insertCuePos = screenCuePos;
                    }
                    else if (!IsVolumePathMode && hasHit && nodeCount >= 2)
                    {
                        List<(float distance, float t, Vector3 pos)> curLut = DPT_SurfaceSplineUtility.BuildArcLengthLUT(splineNodes, isSplineClosed, 25);
                        DPT_SurfaceSplineUtility.GetClosestPointOnSplinePlanar(snappedPoint, splineNodes, isSplineClosed, curLut, out float hT, out Vector3 hPos, out _, out _, out float hDist);
                        float hNodeWidthMul = DPT_SurfaceSplineUtility.EvaluateWidthMultiplier(hT, splineNodes, isSplineClosed);
                        float hRoadRadius = (splineRoadWidth * 0.5f * hNodeWidthMul) + (splineFalloffWidth * 0.5f);

                        if (hDist <= hRoadRadius && hT > 0.015f && (isSplineClosed || hT < 0.985f))
                        {
                            hoverInsert = true;
                            insertCuePos = hPos;
                        }
                    }

                    if (hoverInsert)
                    {
                        float cueHandleSize = HandleUtility.GetHandleSize(insertCuePos);
                        Vector3 camFwd = Camera.current != null ? Camera.current.transform.forward : Vector3.forward;
                        Handles.color = new Color(1f, 0.9f, 0.2f, 0.95f);
                        Handles.DrawWireDisc(insertCuePos, camFwd, cueHandleSize * 0.25f);
                        Handles.color = new Color(1f, 0.9f, 0.2f, 0.35f);
                        Handles.DrawSolidDisc(insertCuePos, camFwd, cueHandleSize * 0.25f);
                    }
                    else if (hasHit)
                    {
                        if (nodeCount > 0 && !isSplineClosed)
                        {
                            Handles.color = new Color(themeColor.r, themeColor.g, themeColor.b, themeColor.a * 0.4f);
                            Handles.DrawDottedLine(splineNodes[^1].position, snappedPoint, 4f);
                        }

                        Handles.color = new Color(themeColor.r, themeColor.g, themeColor.b, themeColor.a * 0.6f);
                        Handles.DrawWireDisc(snappedPoint, snappedNormal, cursorRadius);
                        Handles.color = new Color(themeColor.r, themeColor.g, themeColor.b, themeColor.a * 0.15f);
                        Handles.DrawSolidDisc(snappedPoint, snappedNormal, cursorRadius);
                    }
                }

                Handles.BeginGUI();
                for (int i = 0; i < nodeCount; i++)
                {
                    Vector3 nPos = splineNodes[i].position;
                    Vector3 camPos = Camera.current != null ? Camera.current.transform.position : Vector3.zero;
                    Vector3 toCam = nPos - camPos;
                    if (Camera.current != null && Vector3.Dot(Camera.current.transform.forward, toCam) <= 0.1f)
                    {
                        continue;
                    }

                    Vector2 screenPos = HandleUtility.WorldToGUIPoint(nPos);
                    bool isSel = i == selectedSplineNode;
                    bool isFirst = i == 0;
                    bool isLast = i == nodeCount - 1 && !isSplineClosed;

                    string badgeText = isFirst ? "#1 Start" : (isLast ? $"#{i + 1} End" : $"#{i + 1}");
                    if (IsVolumePathMode && (isFirst || isLast) && splineNodes[i].hasPinnedFace)
                        badgeText += $" ({(splineNodes[i].pinnedFaceTriangles != null && splineNodes[i].pinnedFaceTriangles.Count > 0 ? splineNodes[i].pinnedFaceTriangles.Count : 1)} faces)";
                    Color textColor = isSel ? new Color(1f, 0.75f, 0.2f) : (isFirst ? new Color(0.3f, 1.0f, 0.6f) : (isLast ? new Color(1.0f, 0.6f, 0.3f) : Color.white));

                    GUIContent badgeContent = new(DPT_Localization.T(badgeText));
                    GUIStyle badgeStyle = new(EditorStyles.miniBoldLabel)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        normal = { textColor = textColor }
                    };

                    Vector2 bSize = badgeStyle.CalcSize(badgeContent) + new Vector2(12, 4);
                    Rect bRect = new(screenPos.x - (bSize.x * 0.5f), screenPos.y - 30f, bSize.x, bSize.y);

                    EditorGUI.DrawRect(new Rect(bRect.x - 1, bRect.y - 1, bRect.width + 2, bRect.height + 2), isSel ? new Color(1f, 0.6f, 0.1f, 0.9f) : new Color(0.2f, 0.25f, 0.35f, 0.8f));
                    EditorGUI.DrawRect(bRect, new Color(0.08f, 0.09f, 0.14f, 0.92f));
                    GUI.Label(bRect, badgeContent, badgeStyle);
                }

                string statusText = isBridgeMode
                    ? $"Bridge Path: {nodeCount} Nodes | Width: {SplinePathWidth:0.0}m | Exterior to exterior"
                    : isTunnelMode
                    ? $"Tunnel Path: {nodeCount} Nodes {(isSplineClosed ? "[Closed Loop]" : "")} | Width: {SplinePathWidth:0.0}m | Min Cover: {tunnelMinCoverDepth:0.0}m"
                    : $"Spline Path: {nodeCount} Nodes {(isSplineClosed ? "[Closed Loop]" : "")} | Width: {splineRoadWidth:0.0}m | Blend: {splineFalloffWidth:0.0}m";
                GUIContent hudContent = new(DPT_Localization.T(statusText));
                GUIStyle hudStyle = new(EditorStyles.helpBox)
                {
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = DPT_CoreGUI.BrandCyan },
                    alignment = TextAnchor.MiddleCenter
                };

                Vector2 hudSize = hudStyle.CalcSize(hudContent) + new Vector2(20, 8);
                Rect hudRect = new((sceneView.position.width - hudSize.x) * 0.5f, sceneView.position.height - hudSize.y - 28f, hudSize.x, hudSize.y);
                GUI.Label(hudRect, hudContent, hudStyle);
                Handles.EndGUI();
            }

            return false;
        }
    }
}
