using DPT.Core.Editor;
using UnityEditor;
using UnityEngine;
using PremiumStyles = DPT.Core.Editor.DPT_CoreGUI.PremiumStyles;

namespace DPT.Vertex3DTerrain.Editor
{
    public partial class DPT_Vertex3DTerrainUI
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly string[] GeometryButtonLabels = { "None", "Sculpt", "Inflate", "Smooth", "Grab", "Cave", "Clean-Up", "Path", "Mask" };
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly string[] SurfaceButtonLabels = { "None", "Paint", "Dusting", "Fill", "Smear", "Blend", "Gradient", "Eyedropper" };

        private static float BrushColorGroupWidth
        {
            get
            {
                float label = Mathf.Max(40f, GUI.skin.label.CalcSize(new GUIContent(DPT_Localization.T("Brush:"))).x);
                DPT_ResponsiveRowLayout row = new(1000f);
                row.Add(label, GUI.skin.label.margin.left, GUI.skin.label.margin.right, out _);
                row.Add(48f, EditorStyles.numberField.margin.left, EditorStyles.numberField.margin.right, out _);
                return Mathf.Ceil(row.Occupied);
            }
        }
        private static bool BrushColorsNeedSeparateRow(float width)
        {
            return !BrushToolbarFits(GeometryButtonLabels, width) || !BrushToolbarFits(SurfaceButtonLabels, width);
        }
        private static bool BrushToolbarFits(string[] labels, float width)
        {
            DPT_ResponsiveRowLayout row = new(width);
            float toolsWidth = Mathf.Max(45f, GUI.skin.label.CalcSize(new GUIContent(DPT_Localization.T("Tools:"))).x);
            if (row.Add(toolsWidth, GUI.skin.label.margin.left, GUI.skin.label.margin.right, out _)) return false;
            for (int i = 0; i < labels.Length; i++)
            {
                GUIStyle style = i == 0 ? PremiumStyles.MiniBtnLeft : i == labels.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid;
                if (row.Add(style.CalcSize(new GUIContent(DPT_Localization.T(labels[i]))).x, style.margin.left, style.margin.right, out _)) return false;
            }
            return !row.Add(BrushColorGroupWidth, out _);
        }

        private void DrawBrushSection()
        {
            foldoutBrush = EditorGUI.Foldout(EditorGUILayout.GetControlRect(false), foldoutBrush, DPT_Localization.T("Brush & Tool Settings"), true, DPT_CoreGUI.FoldoutHeaderStyle);
            if (!foldoutBrush)
            {
                return;
            }

            _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.Panel);
            if (ActiveGeometryMode != GeometryToolMode.FaceMask) faceMaskTool?.DrawEditingMaskControls(this);
            float oldLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 140f;
            _ = DPT_ResponsiveGUI.BeginHorizontal();
            GUI.backgroundColor = brushSettings.linkBrushRadius ? DPT_CoreGUI.ButtonBlue : Color.white;
            string linkText = brushSettings.linkBrushRadius ? "Linked" : "Independent";
            string linkTip = brushSettings.linkBrushRadius
                ? "Radii Linked: Geometry and Paint radii scale together. Click to set independently."
                : "Radii Independent: Geometry and Paint radii scale independently. Click to link.";
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content(linkText, linkTip), PremiumStyles.MiniBtnLeft, DPT_Localization.TextWidth(95, DPT_TerrainHotkeys.Content(linkText, linkTip), PremiumStyles.MiniBtnLeft), GUILayout.Height(20)))
            {
                brushSettings.linkBrushRadius = !brushSettings.linkBrushRadius;
                if (brushSettings.linkBrushRadius)
                {
                    brushSettings.geometryRadius = brushSettings.radius;
                    brushSettings.surfaceRadius = brushSettings.radius;
                }
            }
            DPT_TooltipHelper.Set(linkTip);
            GUI.backgroundColor = brushSettings.enablePenPressure ? DPT_CoreGUI.ButtonBlue : Color.white;
            string penTip = "Pen Pressure: Toggles stylus pressure sensitivity for graphics tablets.";
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Pen Pressure", penTip), PremiumStyles.MiniBtnMid, DPT_Localization.TextWidth(95, DPT_TerrainHotkeys.Content("Pen Pressure", penTip), PremiumStyles.MiniBtnMid), GUILayout.Height(20)))
            {
                brushSettings.enablePenPressure = !brushSettings.enablePenPressure;
            }
            DPT_TooltipHelper.Set(penTip);
            bool isDynTopoForced = brushSettings.isCaveMode || (isPathMode && isTunnelMode);
            GUI.backgroundColor = (brushSettings.enableDynamicTopology || isDynTopoForced) ? DPT_CoreGUI.ButtonBlue : Color.white;
            string dynText = "Dynamic Topology";
            string dynTip = isDynTopoForced
                ? "Dynamic Topology: Automatically enforced during caving and tunneling to guarantee clean walls and seamless breakthrough exits."
                : DPT_TerrainHotkeys.Tip("scene.Topology", "Dynamic Topology: Automatically subdivides and tessellates edges longer than Max Edge Length during sculpt and paint strokes.");
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content(dynText, dynTip), PremiumStyles.MiniBtnMid, GUILayout.ExpandWidth(false), GUILayout.Height(20)))
            {
                if (!isDynTopoForced)
                {
                    brushSettings.enableDynamicTopology = !brushSettings.enableDynamicTopology;
                }
            }
            DPT_TooltipHelper.Set(dynTip);
            bool isWorklight = IsWorklightActive;
            GUI.backgroundColor = isWorklight ? DPT_CoreGUI.ButtonBlue : Color.white;
            string wlTip = DPT_TerrainHotkeys.Tip("scene.Worklight", "Cave Worklight: Toggles SceneView Cave Worklight / Full Ambient Studio Lighting. Eliminates pitch-black cave shadows and self-shadowing artifacts for crystal-clear subterranean visibility.");
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Worklight", wlTip), PremiumStyles.MiniBtnMid, DPT_Localization.TextWidth(85, DPT_TerrainHotkeys.Content("Worklight", wlTip), PremiumStyles.MiniBtnMid), GUILayout.Height(20)))
            {
                ToggleSceneWorklight();
            }
            DPT_TooltipHelper.Set(wlTip);

            DPT_ResponsiveGUI.KeepTogether(Mathf.Max(85f, PremiumStyles.MiniBtnMid.CalcSize(new GUIContent(DPT_Localization.T("Scene HUD"))).x) +
                PremiumStyles.MiniBtnRight.CalcSize(new GUIContent(DPT_Localization.T(brushSettings.isSmoothShaded ? "Smooth" : "Sharp"))).x + 8f);
            bool isSceneHud = DPT_Vertex3DTerrainSceneTools.Enabled;
            GUI.backgroundColor = isSceneHud ? DPT_CoreGUI.ButtonBlue : Color.white;
            string hudTip = isSceneHud
                ? DPT_TerrainHotkeys.Tip("scene.Hud", "Scene Tools HUD: Visible in Scene View. Click to hide it.")
                : DPT_TerrainHotkeys.Tip("scene.Hud", "Scene Tools HUD: Hidden. Click to show the compact geometry and paint toolbar in Scene View.");
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Scene HUD", hudTip), PremiumStyles.MiniBtnMid, DPT_Localization.TextWidth(85, DPT_TerrainHotkeys.Content("Scene HUD", hudTip), PremiumStyles.MiniBtnMid), GUILayout.Height(20)))
            {
                DPT_Vertex3DTerrainSceneTools.Enabled = !isSceneHud;
            }
            DPT_TooltipHelper.Set(hudTip);
            GUI.backgroundColor = brushSettings.isSmoothShaded ? DPT_CoreGUI.ButtonBlue : Color.white;
            if (DPT_ResponsiveGUI.Button(new GUIContent(DPT_Localization.T(brushSettings.isSmoothShaded ? "Smooth" : "Sharp"), DPT_Localization.T("Toggles between smooth organic normal shading and sharp faceted flat shading across the mesh.")), PremiumStyles.MiniBtnRight, GUILayout.Height(20)))
                ToggleMeshShading();

            GUI.backgroundColor = Color.white;
            DPT_ResponsiveGUI.FlexibleSpace();
            DPT_ResponsiveGUI.EndHorizontal();
            if (brushSettings.enablePenPressure)
            {
                EditorGUILayout.Space(2);
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Label(DPT_Localization.T("Pen Mode:"), EditorStyles.miniLabel, DPT_Localization.TextWidth(65, DPT_Localization.T("Pen Mode:"), EditorStyles.miniLabel));
                brushSettings.penPressureMode = (PenPressureMode)DPT_ResponsiveGUI.EnumPopup(brushSettings.penPressureMode, GUILayout.Width(80));
                DPT_TooltipHelper.Set("Adjust pen pressure mode.");
                DPT_ResponsiveGUI.Space(8);
                DPT_ResponsiveGUI.Label(DPT_Localization.T("Floor:"), EditorStyles.miniLabel, DPT_Localization.TextWidth(35, DPT_Localization.T("Floor:"), EditorStyles.miniLabel));
                brushSettings.minPressure = DPT_ResponsiveGUI.Slider(brushSettings.minPressure, 0.01f, 0.5f);
                DPT_TooltipHelper.Set("Adjust min pressure.");
                DPT_ResponsiveGUI.EndHorizontal();
            }
            if (brushSettings.enableDynamicTopology || isDynTopoForced)
            {
                EditorGUILayout.Space(2);
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Max Edge Length:", DPT_TerrainHotkeys.Tip("scene.Topology", "Maximum polygon edge length before subdivision in metres.")), DPT_Localization.TextWidth(115, DPT_TerrainHotkeys.Content("Max Edge Length:", DPT_TerrainHotkeys.Tip("scene.Topology", "Maximum polygon edge length before subdivision in metres.")), GUI.skin.label));
                brushSettings.maxEdgeLength = DPT_ResponsiveGUI.Slider(brushSettings.maxEdgeLength, 0.2f, 5.0f);

                DPT_TooltipHelper.Set("Maximum edge length before subdivision. Ctrl/Cmd + Shift + T toggles Dynamic Topology.");
                DPT_ResponsiveGUI.Space(6);
                float[] edgePresets = { 0.5f, 1f, 2f, 5f };
                for (int ep = 0; ep < edgePresets.Length; ep++)
                {
                    float pVal = edgePresets[ep];
                    bool isCur = Mathf.Approximately(brushSettings.maxEdgeLength, pVal);
                    GUI.backgroundColor = isCur ? DPT_CoreGUI.ButtonBlue : Color.white;
                    GUIStyle epStyle = (ep == 0) ? PremiumStyles.MiniBtnLeft : (ep == edgePresets.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                    if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content($"{pVal}m", DPT_TerrainHotkeys.Tip("scene.Topology", "Set the maximum Dynamic Topology edge length to this many metres.")), epStyle, GUILayout.ExpandWidth(false), GUILayout.Height(18)))
                    {
                        brushSettings.maxEdgeLength = pVal;
                    }
                }
                GUI.backgroundColor = Color.white;
                DPT_ResponsiveGUI.EndHorizontal();
            }

            EditorGUILayout.Space(4);
            _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.InnerPanel);
            using (new DPT_ResponsiveGUI.ToggleThemeScope(DPT_CoreGUI.ButtonGreen))
            {
                DPT_ResponsiveGUI.Label(DPT_Localization.T("<b>Geometry Settings:</b>"), RichLabelStyle);
                EditorGUILayout.Space(2);

                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Tools:", "Select active 3D mesh shaping or sculpting tool."), DPT_Localization.TextWidth(45, DPT_TerrainHotkeys.Content("Tools:", "Select active 3D mesh shaping or sculpting tool."), GUI.skin.label));
                GeometryToolMode curGeo = ActiveGeometryMode;
                string[] geoNames = GeometryButtonLabels;
                bool geometryColorOnOwnRow = BrushColorsNeedSeparateRow(DPT_ResponsiveGUI.AvailableWidth);
                GeometryToolMode[] geoModes = {
                    GeometryToolMode.None,
                    GeometryToolMode.Sculpt,
                    GeometryToolMode.Inflate,
                    GeometryToolMode.Smooth,
                    GeometryToolMode.Grab,
                    GeometryToolMode.Cave,
                    GeometryToolMode.CleanUp,
                    GeometryToolMode.Path,
                    GeometryToolMode.FaceMask
                };
                string[] geoTips = {
                    "None: No geometry deformation (pure surface painting/blending only).",
                    "Sculpt Mode: Click & Drag to raise hills and overhangs, Ctrl+Drag to lower valleys, Shift+Drag to smooth.",
                    "Inflate Mode: Balloons the clicked surface outward with a coherent surface-oriented bulge, avoiding neighbouring faces folding into each other. Ctrl+Drag deflates inward.",
                    "Smooth Mode: Smooths and relaxes 3D terrain elevation and cave walls in all 3 dimensions.",
                    "Grab Mode: Click & Drag to grab and translate surface geometry in 3D parallel to the camera view.",
                    "Cave Digger: Click any mountain or cliff face to punch and carve an organic subterranean cave chamber.",
                    "Clean-Up Brush: Paint over dense flat areas to locally decimate and simplify polygons while strictly preserving biome blend borders.",
                    "Path Splines: Click in SceneView to place curve nodes, carve driveable roads or riverbeds, and burn path biomes.",
                    "Face Mask: Click faces in SceneView to mask geometry and extrude instant boulders."
                };
                for (int i = 0; i < geoTips.Length; i++) geoTips[i] = DPT_TerrainHotkeys.Tip("geometry." + geoModes[i], geoTips[i]);

                for (int t = 0; t < geoNames.Length; t++)
                {
                    GeometryToolMode m = geoModes[t];
                    bool isSel = curGeo == m;
                    GUI.backgroundColor = isSel ? LightLimeGreen : Color.white;
                    GUIStyle style = (t == 0) ? PremiumStyles.MiniBtnLeft : (t == geoNames.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                    bool clicked = DPT_ResponsiveGUI.Toggle(isSel, new GUIContent(DPT_Localization.T(geoNames[t]), DPT_Localization.T(geoTips[t])), style, GUILayout.ExpandWidth(false));
                    if (clicked != isSel)
                    {
                        ActiveGeometryMode = clicked ? m : GeometryToolMode.None;
                    }
                    DPT_TooltipHelper.Set(geoTips[t]);
                }
                GUI.backgroundColor = Color.white;
                if (geometryColorOnOwnRow) DPT_ResponsiveGUI.NewLine();
                DPT_ResponsiveGUI.FlexibleSpace();
                _ = DPT_ResponsiveGUI.BeginHorizontal(GUILayout.Width(BrushColorGroupWidth));
                DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Brush:", "Geometry brush and selection colour."), DPT_Localization.TextWidth(40, DPT_TerrainHotkeys.Content("Brush:", "Geometry brush and selection colour."), GUI.skin.label));
                EditorGUI.BeginChangeCheck();
                Color geometryBrushColor = DPT_ResponsiveGUI.ColorField(DPT_TerrainHotkeys.Content("", "Geometry brush colour and preview opacity."), brushSettings.geometryBrushColor, false, true, false, GUILayout.Width(48));
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(this, "Change Geometry Brush Color");
                    brushSettings.geometryBrushColor = geometryBrushColor;
                    SceneView.RepaintAll();
                }
                DPT_ResponsiveGUI.EndHorizontal();
                DPT_ResponsiveGUI.EndHorizontal();

                if (curGeo != GeometryToolMode.None)
                {
                    if (isPathMode)
                    {
                        DrawPathSplineControls();
                    }
                    else if (curGeo == GeometryToolMode.FaceMask)
                    {
                        faceMaskTool.DrawFaceMaskControls(this);
                    }
                    else
                    {
                        EditorGUILayout.Space(2);

                        float curGeoRadius = brushSettings.linkBrushRadius ? brushSettings.radius : brushSettings.geometryRadius;
                        string geoRadTip = DPT_TerrainHotkeys.RadiusTip;
                        float newGeoRadius = DPT_ResponsiveGUI.Slider(new GUIContent(DPT_Localization.T(brushSettings.linkBrushRadius ? "Radius" : "Geometry Radius"), DPT_Localization.T(geoRadTip)), curGeoRadius, 0.2f, 200f);
                        if (!Mathf.Approximately(newGeoRadius, curGeoRadius))
                        {
                            if (brushSettings.linkBrushRadius)
                            {
                                brushSettings.radius = newGeoRadius;
                                brushSettings.geometryRadius = newGeoRadius;
                                brushSettings.surfaceRadius = newGeoRadius;
                            }
                            else
                            {
                                brushSettings.geometryRadius = newGeoRadius;
                            }
                        }
                        DPT_TooltipHelper.Set(geoRadTip);

                        _ = DPT_ResponsiveGUI.BeginHorizontal();
                        DPT_ResponsiveGUI.Space(EditorGUIUtility.labelWidth);
                        float[] quickSizesGeo = { 0.5f, 2.0f, 6.0f, 15.0f, 50.0f, 100.0f };
                        for (int q = 0; q < quickSizesGeo.Length; q++)
                        {
                            float qs = quickSizesGeo[q];
                            float activeVal = brushSettings.linkBrushRadius ? brushSettings.radius : brushSettings.geometryRadius;
                            bool isCur = Mathf.Approximately(activeVal, qs);
                            GUI.backgroundColor = isCur ? LightLimeGreen : Color.white;
                            GUIStyle style = (q == 0) ? PremiumStyles.MiniBtnLeft : (q == quickSizesGeo.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content($"{qs:0.#}m", "Set brush radius in metres. [ / ] adjusts radius; Shift + ScrollWheel also adjusts it."), style, GUILayout.ExpandWidth(false)))
                            {
                                if (brushSettings.linkBrushRadius)
                                {
                                    brushSettings.radius = qs;
                                    brushSettings.geometryRadius = qs;
                                    brushSettings.surfaceRadius = qs;
                                }
                                else
                                {
                                    brushSettings.geometryRadius = qs;
                                }
                            }
                        }
                        GUI.backgroundColor = Color.white;
                        DPT_ResponsiveGUI.FlexibleSpace();
                        DPT_ResponsiveGUI.EndHorizontal();

                        EditorGUILayout.Space(2);

                        if (curGeo == GeometryToolMode.CleanUp)
                        {
                            string cleanupTip = DPT_TerrainHotkeys.Tips("Limits how much eligible geometry each cleanup sample removes. Low strength preserves more vertices; 1 performs full cleanup; 0 makes no changes. Paint borders, tile edges and sharp features remain protected.", "brush.SpeedDecrease", "brush.SpeedIncrease", "brush.StrengthDecrease", "brush.StrengthIncrease");
                            brushSettings.cleanupStrength = DPT_ResponsiveGUI.Slider(new GUIContent(DPT_Localization.T("Cleanup Strength"), DPT_Localization.T(cleanupTip)), brushSettings.cleanupStrength, 0f, 1f);
                            DPT_TooltipHelper.Set(cleanupTip);
                        }
                        else
                        {
                            brushSettings.sculptStrength = DPT_ResponsiveGUI.Slider(new GUIContent(DPT_Localization.T(curGeo == GeometryToolMode.Inflate ? "Inflate Speed" : "Sculpt Speed"), DPT_Localization.T(DPT_TerrainHotkeys.SpeedTip)), brushSettings.sculptStrength, 0.01f, GroundBrushSettings.MaxSculptStrength);
                            DPT_TooltipHelper.Set(DPT_TerrainHotkeys.SpeedTip);
                        }

                        _ = DPT_ResponsiveGUI.BeginHorizontal();
                        DPT_ResponsiveGUI.Label(DPT_Localization.T("Geometry Falloff:"), DPT_Localization.TextWidth(140, DPT_Localization.T("Geometry Falloff:"), GUI.skin.label));
                        string[] geoFalloffLabels = { "Smooth", "Linear", "Hard" };
                        for (int f = 0; f < geoFalloffLabels.Length; f++)
                        {
                            bool isSelected = (int)brushSettings.geometryFalloff == f;
                            GUI.backgroundColor = isSelected ? LightLimeGreen : Color.white;
                            GUIStyle style = (f == 0) ? PremiumStyles.MiniBtnLeft : (f == geoFalloffLabels.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                            if (DPT_ResponsiveGUI.Toggle(isSelected, new GUIContent(DPT_Localization.T(geoFalloffLabels[f]), DPT_Localization.T("Controls how influence falls from the brush centre to its edge: " + geoFalloffLabels[f] + ".")), style, GUILayout.ExpandWidth(false)) && !isSelected)
                            {
                                brushSettings.geometryFalloff = (BrushFalloffMode)f;
                            }
                        }
                        GUI.backgroundColor = Color.white;
                        DPT_ResponsiveGUI.FlexibleSpace();
                        DPT_ResponsiveGUI.EndHorizontal();

                        _ = DPT_ResponsiveGUI.BeginHorizontal();
                        DPT_ResponsiveGUI.Label(DPT_Localization.T("Geometry Shape:"), DPT_Localization.TextWidth(140, DPT_Localization.T("Geometry Shape:"), GUI.skin.label));
                        string[] geoShapeLabels = { "Circle", "Square", "Diamond", "Jitter" };
                        for (int s = 0; s < geoShapeLabels.Length; s++)
                        {
                            bool isSelected = (int)brushSettings.geometryShape == s;
                            GUI.backgroundColor = isSelected ? LightLimeGreen : Color.white;
                            GUIStyle style = (s == 0) ? PremiumStyles.MiniBtnLeft : (s == geoShapeLabels.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                            if (DPT_ResponsiveGUI.Toggle(isSelected, new GUIContent(DPT_Localization.T(geoShapeLabels[s]), DPT_Localization.T(DPT_TerrainHotkeys.Tip("shape." + (BrushShape)s, "Select the " + geoShapeLabels[s] + " brush footprint."))), style, GUILayout.ExpandWidth(false)) && !isSelected)
                            {
                                brushSettings.geometryShape = (BrushShape)s;
                            }
                        }
                        GUI.backgroundColor = Color.white;
                        DPT_ResponsiveGUI.FlexibleSpace();
                        DPT_ResponsiveGUI.EndHorizontal();

                        if (brushSettings.isSculptMode)
                        {
                            EditorGUILayout.Space(2);
                            _ = DPT_ResponsiveGUI.BeginHorizontal();
                            DPT_ResponsiveGUI.Label(DPT_Localization.T("Vector Direction:"), DPT_Localization.TextWidth(140, DPT_Localization.T("Vector Direction:"), GUI.skin.label));
                            string[] dirLabels = { "Up Y", "Surface Normal", "View Direction" };
                            for (int d = 0; d < dirLabels.Length; d++)
                            {
                                bool isCurDir = (int)brushSettings.sculptDirection == d;
                                GUI.backgroundColor = isCurDir ? LightLimeGreen : Color.white;
                                GUIStyle style = (d == 0) ? PremiumStyles.MiniBtnLeft : (d == dirLabels.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                                if (DPT_ResponsiveGUI.Toggle(isCurDir, new GUIContent(DPT_Localization.T(dirLabels[d]), DPT_Localization.T("Geometry displacement direction: " + dirLabels[d] + ".")), style, GUILayout.ExpandWidth(false)) && !isCurDir)
                                {
                                    brushSettings.sculptDirection = (SculptDirection)d;
                                }
                            }
                            GUI.backgroundColor = Color.white;
                            DPT_ResponsiveGUI.FlexibleSpace();
                            DPT_ResponsiveGUI.EndHorizontal();
                        }

                        if (brushSettings.isCaveMode)
                        {
                            EditorGUILayout.Space(2);
                            _ = DPT_ResponsiveGUI.BeginHorizontal();
                            brushSettings.allowCaveConnections = DPT_ResponsiveGUI.Toggle(brushSettings.allowCaveConnections, DPT_TerrainHotkeys.Content("Allow Cave Connections", "Allows subterranean caves to connect to other surfaces."), GUILayout.ExpandWidth(false));
                            DPT_ResponsiveGUI.FlexibleSpace();
                            GUIStyle dynStatusStyle = new(EditorStyles.miniLabel)
                            {
                                fontStyle = FontStyle.Bold,
                                normal = { textColor = DPT_CoreGUI.BrandCyan }
                            };
                            DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("DynTopo: Always On", "Dynamic topology is automatically on during cave sculpting and breakthrough."), dynStatusStyle);
                            DPT_ResponsiveGUI.EndHorizontal();
                        }


                    }
                }
            }
            DPT_ResponsiveGUI.EndVertical();
            EditorGUILayout.Space(4);
            _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.InnerPanel);
            DPT_ResponsiveGUI.Label(DPT_Localization.T("<b>Paint Settings:</b>"), RichLabelStyle);
            EditorGUILayout.Space(2);

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Tools:", "Select active biome painting or blending tool."), DPT_Localization.TextWidth(45, DPT_TerrainHotkeys.Content("Tools:", "Select active biome painting or blending tool."), GUI.skin.label));
            SurfaceToolMode curSurf = ActiveSurfaceMode;
            string[] surfNames = SurfaceButtonLabels;
            bool surfaceColorOnOwnRow = BrushColorsNeedSeparateRow(DPT_ResponsiveGUI.AvailableWidth);
            SurfaceToolMode[] surfModes = {
                SurfaceToolMode.None,
                SurfaceToolMode.Paint,
                SurfaceToolMode.Dusting,
                SurfaceToolMode.Fill,
                SurfaceToolMode.Smear,
                SurfaceToolMode.Blend,
                SurfaceToolMode.Gradient,
                SurfaceToolMode.Eyedropper
            };
            string[] surfTips = {
                "None: No surface painting (pure geometry sculpting/smoothing only).",
                "Paint Mode: Left-click and drag to paint active biome directly onto mesh.",
                "Dusting: Paint or fill surface effect layers (Dusting/Snow, Wetness, Emissive Pulse, or Clear). Each vertex or patch can only have 1 active layer at a time.",
                "Fill Paint: Click a biome patch to flood-fill the contiguous patch with the selected biome (or multi-biome blend).",
                "Smear Brush: Click and drag across biomes to smudge and pull biomes in the stroke direction.",
                "Biome Blend: Softens and diffuses existing biome transitions and weights across edges without introducing new biomes.",
                "Gradient Mode: Draw linear and procedural gradients between Biome A and Biome B.",
                "Eyedropper: Click any terrain polygon to sample its active Biome ID."
            };
            for (int i = 0; i < surfTips.Length; i++) surfTips[i] = DPT_TerrainHotkeys.Tip("surface." + surfModes[i], surfTips[i]);

            for (int t = 0; t < surfNames.Length; t++)
            {
                SurfaceToolMode m = surfModes[t];
                bool isSel = curSurf == m;
                GUI.backgroundColor = isSel ? DPT_CoreGUI.ButtonBlue : Color.white;
                GUIStyle style = (t == 0) ? PremiumStyles.MiniBtnLeft : (t == surfNames.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                bool clicked = DPT_ResponsiveGUI.Toggle(isSel, new GUIContent(DPT_Localization.T(surfNames[t]), DPT_Localization.T(surfTips[t])), style, GUILayout.ExpandWidth(false));
                if (clicked != isSel)
                {
                    ActiveSurfaceMode = clicked ? m : SurfaceToolMode.None;
                }
                DPT_TooltipHelper.Set(surfTips[t]);
            }
            GUI.backgroundColor = Color.white;
            if (surfaceColorOnOwnRow) DPT_ResponsiveGUI.NewLine();
            DPT_ResponsiveGUI.FlexibleSpace();
            _ = DPT_ResponsiveGUI.BeginHorizontal(GUILayout.Width(BrushColorGroupWidth));
            DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Brush:", "Paint brush colour."), DPT_Localization.TextWidth(40, DPT_TerrainHotkeys.Content("Brush:", "Paint brush colour."), GUI.skin.label));
            EditorGUI.BeginChangeCheck();
            Color surfaceBrushColor = DPT_ResponsiveGUI.ColorField(DPT_TerrainHotkeys.Content("", "Paint brush colour and preview opacity."), brushSettings.surfaceBrushColor, false, true, false, GUILayout.Width(48));
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(this, "Change Paint Brush Color");
                brushSettings.surfaceBrushColor = surfaceBrushColor;
                SceneView.RepaintAll();
            }
            DPT_ResponsiveGUI.EndHorizontal();
            DPT_ResponsiveGUI.EndHorizontal();
            if (curSurf != SurfaceToolMode.None)
            {
                if (isGradientMode)
                {
                    DrawGradientControls();
                }

                EditorGUILayout.Space(2);
                if (!brushSettings.isDustingMode)
                {
                    DrawBiomeQuickPaletteRow();
                    EditorGUILayout.Space(4);
                }

                if (brushSettings.isDustingMode)
                {
                    DrawDustingControls();
                }
                else if (brushSettings.isFillMode)
                {
                    EditorGUILayout.Space(2);
                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    DPT_ResponsiveGUI.Label(DPT_Localization.T("Fill Mode:"), DPT_Localization.TextWidth(140, DPT_Localization.T("Fill Mode:"), GUI.skin.label));
                    GUI.backgroundColor = brushSettings.enableMultiBiomeBrush ? DPT_CoreGUI.ButtonBlue : Color.white;
                    string multiBtnText = brushSettings.enableMultiBiomeBrush ? "Multi Biome" : "Single Biome";
                    string multiTip = DPT_TerrainHotkeys.Tip("paint.Multi", "Toggle between Single Biome filling and 2-Biome procedural noise fill.");
                    if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content(multiBtnText, multiTip), EditorStyles.miniButton, DPT_Localization.TextWidth(100, DPT_TerrainHotkeys.Content(multiBtnText, multiTip), EditorStyles.miniButton), GUILayout.Height(18)))
                    {
                        brushSettings.enableMultiBiomeBrush = !brushSettings.enableMultiBiomeBrush;
                    }
                    GUI.backgroundColor = Color.white;
                    DPT_TooltipHelper.Set(multiTip);

                    DPT_ResponsiveGUI.FlexibleSpace();
                    DPT_ResponsiveGUI.EndHorizontal();

                    EditorGUILayout.Space(2);
                    string opacityTip = @"Fill Opacity applied to the target patch:
- Low Opacity (0.1 - 0.5): Leaves existing biomes showing through in smooth blend proportions.
- Full Opacity (1.0): Completely replaces the target biome with 100% active biome weight.";
                    brushSettings.paintOpacity = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Fill Opacity", opacityTip), brushSettings.paintOpacity, 0.01f, 1f);
                    brushSettings.strength = brushSettings.paintOpacity;
                    DPT_TooltipHelper.Set(opacityTip);
                    string edgeBlendTip = @"Edge Blend width along the perimeter of the filled biome patch:
- 0.0: Sharp, hard transition at the patch boundary.
- 0.5 - 1.0: Feathers perimeter vertices smoothly into adjacent neighbor biomes.";
                    brushSettings.boundaryBlendWidth = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Edge Blend", edgeBlendTip), brushSettings.boundaryBlendWidth, 0f, 1f);
                    DPT_TooltipHelper.Set(edgeBlendTip);
                    brushSettings.blendSharpness = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Blend Sharpness", "Controls heightmap contrast at transition borders. 0.0 = Soft gradual gradient, 1.0 = Crisp stylized border."), brushSettings.blendSharpness, 0f, 1f);
                    DPT_TooltipHelper.Set("Blend Sharpness: Controls transition contrast (0.0 = Soft gradient, 1.0 = Crisp stylized border).");
                }

                if (!brushSettings.isFillMode && !(brushSettings.isDustingMode && brushSettings.dustingFillMode))
                {
                    float curSurfRadius = brushSettings.linkBrushRadius ? brushSettings.radius : brushSettings.surfaceRadius;
                    string surfRadTip = DPT_TerrainHotkeys.RadiusTip;
                    float newSurfRadius = DPT_ResponsiveGUI.Slider(new GUIContent(DPT_Localization.T(brushSettings.linkBrushRadius ? "Radius" : "Paint Radius"), DPT_Localization.T(surfRadTip)), curSurfRadius, 0.2f, 200f);
                    if (!Mathf.Approximately(newSurfRadius, curSurfRadius))
                    {
                        if (brushSettings.linkBrushRadius)
                        {
                            brushSettings.radius = newSurfRadius;
                            brushSettings.geometryRadius = newSurfRadius;
                            brushSettings.surfaceRadius = newSurfRadius;
                        }
                        else
                        {
                            brushSettings.surfaceRadius = newSurfRadius;
                        }
                    }
                    DPT_TooltipHelper.Set(surfRadTip);

                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    DPT_ResponsiveGUI.Space(145);
                    float[] quickSizesSurf = { 0.5f, 2.0f, 6.0f, 15.0f, 50.0f, 100.0f };
                    for (int q = 0; q < quickSizesSurf.Length; q++)
                    {
                        float qs = quickSizesSurf[q];
                        float activeVal = brushSettings.linkBrushRadius ? brushSettings.radius : brushSettings.surfaceRadius;
                        bool isCur = Mathf.Approximately(activeVal, qs);
                        GUI.backgroundColor = isCur ? DPT_CoreGUI.ButtonBlue : Color.white;
                        GUIStyle style = (q == 0) ? PremiumStyles.MiniBtnLeft : (q == quickSizesSurf.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                        if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content($"{qs:0.#}m", "Set brush radius in metres. [ / ] adjusts radius; Shift + ScrollWheel also adjusts it."), style, GUILayout.ExpandWidth(false)))
                        {
                            if (brushSettings.linkBrushRadius)
                            {
                                brushSettings.radius = qs;
                                brushSettings.geometryRadius = qs;
                                brushSettings.surfaceRadius = qs;
                            }
                            else
                            {
                                brushSettings.surfaceRadius = qs;
                            }
                        }
                    }
                    GUI.backgroundColor = Color.white;
                    DPT_ResponsiveGUI.FlexibleSpace();
                    DPT_ResponsiveGUI.EndHorizontal();

                    EditorGUILayout.Space(2);
                    if (!brushSettings.isDustingMode)
                    {
                        EditorGUILayout.Space(2);

                        string flowTooltip = DPT_TerrainHotkeys.Tips(@"Target Opacity applied to the painted biome:
- Low Opacity (0.1 - 0.5): Leaves underlying biomes showing through in smooth blend proportions.
- Full Opacity (1.0): Fully covers the surface up to 100% target weight.", "brush.OpacityDecrease", "brush.OpacityIncrease", "brush.StrengthDecrease", "brush.StrengthIncrease");
                        brushSettings.paintOpacity = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Paint Opacity", flowTooltip), brushSettings.paintOpacity, 0.01f, 1f);
                        brushSettings.strength = brushSettings.paintOpacity;
                        DPT_TooltipHelper.Set(flowTooltip);
                    }
                    else
                    {
                        EditorGUILayout.Space(2);
                        brushSettings.strength = DPT_ResponsiveGUI.Slider(new GUIContent(DPT_Localization.T("Brush Strength"), DPT_Localization.T(DPT_TerrainHotkeys.OpacityTip)), brushSettings.strength, 0.05f, 1f);
                        DPT_TooltipHelper.Set("Brush Strength: Rate of dusting application and softening blend strength.");
                    }

                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    DPT_ResponsiveGUI.Label(DPT_Localization.T("Paint Falloff:"), DPT_Localization.TextWidth(140, DPT_Localization.T("Paint Falloff:"), GUI.skin.label));
                    string[] paintFalloffLabels = { "Smooth", "Linear", "Hard" };
                    for (int f = 0; f < paintFalloffLabels.Length; f++)
                    {
                        bool isSelected = (int)brushSettings.surfaceFalloff == f;
                        GUI.backgroundColor = isSelected ? DPT_CoreGUI.ButtonBlue : Color.white;
                        GUIStyle style = (f == 0) ? PremiumStyles.MiniBtnLeft : (f == paintFalloffLabels.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                        if (DPT_ResponsiveGUI.Toggle(isSelected, new GUIContent(DPT_Localization.T(paintFalloffLabels[f]), DPT_Localization.T("Controls how influence falls from the brush centre to its edge: " + paintFalloffLabels[f] + ".")), style, GUILayout.ExpandWidth(false)) && !isSelected)
                        {
                            brushSettings.surfaceFalloff = (BrushFalloffMode)f;
                            brushSettings.falloffMode = (BrushFalloffMode)f;
                        }
                    }
                    GUI.backgroundColor = Color.white;

                    if (!brushSettings.isDustingMode)
                    {
                        DPT_ResponsiveGUI.Space(12);
                        GUI.backgroundColor = brushSettings.enableMultiBiomeBrush ? DPT_CoreGUI.ButtonBlue : Color.white;
                        string multiBtnText = brushSettings.enableMultiBiomeBrush ? "Multi Biome" : "Single Biome";
                        string multiTip = DPT_TerrainHotkeys.Tip("paint.Multi", "Toggle between Single Biome painting and Multi Biome noise scatter blend.");
                        if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content(multiBtnText, multiTip), EditorStyles.miniButton, DPT_Localization.TextWidth(95, DPT_TerrainHotkeys.Content(multiBtnText, multiTip), EditorStyles.miniButton), GUILayout.Height(18)))
                        {
                            brushSettings.enableMultiBiomeBrush = !brushSettings.enableMultiBiomeBrush;
                        }
                        GUI.backgroundColor = Color.white;
                        DPT_TooltipHelper.Set(multiTip);
                    }

                    DPT_ResponsiveGUI.FlexibleSpace();
                    DPT_ResponsiveGUI.EndHorizontal();

                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    DPT_ResponsiveGUI.Label(DPT_Localization.T("Paint Shape:"), DPT_Localization.TextWidth(140, DPT_Localization.T("Paint Shape:"), GUI.skin.label));
                    string[] paintShapeLabels = { "Circle", "Square", "Diamond", "Jitter" };
                    for (int s = 0; s < paintShapeLabels.Length; s++)
                    {
                        bool isSelected = (int)brushSettings.surfaceShape == s;
                        GUI.backgroundColor = isSelected ? DPT_CoreGUI.ButtonBlue : Color.white;
                        GUIStyle style = (s == 0) ? PremiumStyles.MiniBtnLeft : (s == paintShapeLabels.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                        if (DPT_ResponsiveGUI.Toggle(isSelected, new GUIContent(DPT_Localization.T(paintShapeLabels[s]), DPT_Localization.T(DPT_TerrainHotkeys.Tip("shape." + (BrushShape)s, "Select the " + paintShapeLabels[s] + " brush footprint."))), style, GUILayout.ExpandWidth(false)) && !isSelected)
                        {
                            brushSettings.surfaceShape = (BrushShape)s;
                            brushSettings.shape = (BrushShape)s;
                        }
                    }
                    GUI.backgroundColor = Color.white;
                    DPT_ResponsiveGUI.FlexibleSpace();
                    DPT_ResponsiveGUI.EndHorizontal();

                    if (!brushSettings.isDustingMode)
                    {
                        brushSettings.blendSharpness = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Blend Sharpness", "Controls transition contrast between biomes. 0.0 = Soft gradual gradient, 1.0 = Crisp stylized border."), brushSettings.blendSharpness, 0f, 1.0f);
                        DPT_TooltipHelper.Set("Blend Sharpness: Controls transition contrast (0.0 = Soft gradient, 1.0 = Crisp stylized border).");
                    }
                }

                if (brushSettings.enableMultiBiomeBrush && !brushSettings.isDustingMode)
                {
                    while (brushSettings.multiBiomeSelection.Count > 2)
                    {
                        brushSettings.multiBiomeSelection.RemoveAt(brushSettings.multiBiomeSelection.Count - 1);
                    }

                    EditorGUILayout.Space(2);
                    _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.InnerPanel);

                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    DPT_ResponsiveGUI.Label(DPT_Localization.T("<b>Scatter Palette:</b>"), RichLabelStyle);
                    DPT_ResponsiveGUI.FlexibleSpace();
                    if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Equalize Weights", "Give every selected biome the same multi-biome brush weight."), EditorStyles.miniButton, DPT_Localization.TextWidth(105, DPT_TerrainHotkeys.Content("Equalize Weights", "Give every selected biome the same multi-biome brush weight."), EditorStyles.miniButton), GUILayout.Height(16)))
                    {
                        for (int w = 0; w < brushSettings.multiBiomeSelection.Count; w++)
                        {
                            brushSettings.multiBiomeSelection[w].weight = 50;
                        }
                    }
                    if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Clear", "Remove all biomes from the multi-biome brush selection."), EditorStyles.miniButton, DPT_Localization.TextWidth(45, DPT_TerrainHotkeys.Content("Clear", "Remove all biomes from the multi-biome brush selection."), EditorStyles.miniButton), GUILayout.Height(16)))
                    {
                        brushSettings.multiBiomeSelection.Clear();
                    }
                    DPT_ResponsiveGUI.EndHorizontal();

                    if (brushSettings.multiBiomeSelection.Count == 0)
                    {
                        EditorGUILayout.HelpBox(DPT_Localization.T("Select 2 biomes using hotkeys Alt + Shift + 1-0 or the palette below to paint an organic dual-biome noise blend."), MessageType.Info);
                    }
                    else if (brushSettings.multiBiomeSelection.Count == 1)
                    {
                        BiomeScatterEntry entryA = brushSettings.multiBiomeSelection[0];
                        BiomePreset gpA = groundLibrary != null ? groundLibrary.GetBiomeByID(entryA.biomeID) : null;
                        string nameA = gpA != null ? gpA.name : $"Biome #{entryA.biomeID}";

                        _ = DPT_ResponsiveGUI.BeginHorizontal();
                        DPT_ResponsiveGUI.Label(DPT_Localization.T($"<b>Biome A:</b> #{entryA.biomeID:D2} {nameA}"), RichLabelStyle, GUILayout.ExpandWidth(false));
                        DPT_ResponsiveGUI.Space(4);
                        GUI.backgroundColor = DPT_CoreGUI.ButtonRed;
                        if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("✕", "Remove this biome from the multi-biome brush selection."), EditorStyles.miniButton, DPT_Localization.TextWidth(18, DPT_TerrainHotkeys.Content("✕", "Remove this biome from the multi-biome brush selection."), EditorStyles.miniButton), GUILayout.Height(16)))
                        {
                            brushSettings.multiBiomeSelection.Clear();
                        }
                        GUI.backgroundColor = Color.white;
                        DPT_ResponsiveGUI.FlexibleSpace();
                        DPT_ResponsiveGUI.EndHorizontal();

                        EditorGUILayout.HelpBox(DPT_Localization.T("Select a 2nd biome using hotkeys Alt + Shift + 1-0 or the palette below to blend."), MessageType.Info);
                    }
                    else if (brushSettings.multiBiomeSelection.Count == 2)
                    {
                        BiomeScatterEntry entryA = brushSettings.multiBiomeSelection[0];
                        BiomeScatterEntry entryB = brushSettings.multiBiomeSelection[1];
                        BiomePreset gpA = groundLibrary != null ? groundLibrary.GetBiomeByID(entryA.biomeID) : null;
                        BiomePreset gpB = groundLibrary != null ? groundLibrary.GetBiomeByID(entryB.biomeID) : null;
                        string nameA = gpA != null ? gpA.name : $"Biome #{entryA.biomeID}";
                        string nameB = gpB != null ? gpB.name : $"Biome #{entryB.biomeID}";

                        int weightA = Mathf.Clamp(entryA.weight, 1, 99);
                        entryA.weight = weightA;
                        entryB.weight = 100 - weightA;

                        _ = DPT_ResponsiveGUI.BeginHorizontal();
                        DPT_ResponsiveGUI.Label(DPT_Localization.T($"<b>A:</b> #{entryA.biomeID:D2} {nameA}"), RichLabelStyle, GUILayout.ExpandWidth(false));
                        DPT_ResponsiveGUI.Space(4);
                        GUI.backgroundColor = DPT_CoreGUI.ButtonRed;
                        if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("✕", "Remove this biome from the multi-biome brush selection."), EditorStyles.miniButton, DPT_Localization.TextWidth(18, DPT_TerrainHotkeys.Content("✕", "Remove this biome from the multi-biome brush selection."), EditorStyles.miniButton), GUILayout.Height(16)))
                        {
                            brushSettings.multiBiomeSelection.RemoveAt(0);
                        }
                        GUI.backgroundColor = Color.white;

                        DPT_ResponsiveGUI.Space(20);

                        DPT_ResponsiveGUI.Label(DPT_Localization.T($"<b>B:</b> #{entryB.biomeID:D2} {nameB}"), RichLabelStyle, GUILayout.ExpandWidth(false));
                        DPT_ResponsiveGUI.Space(4);
                        GUI.backgroundColor = DPT_CoreGUI.ButtonRed;
                        if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("✕", "Remove this biome from the multi-biome brush selection."), EditorStyles.miniButton, DPT_Localization.TextWidth(18, DPT_TerrainHotkeys.Content("✕", "Remove this biome from the multi-biome brush selection."), EditorStyles.miniButton), GUILayout.Height(16)))
                        {
                            brushSettings.multiBiomeSelection.RemoveAt(1);
                        }
                        GUI.backgroundColor = Color.white;
                        DPT_ResponsiveGUI.FlexibleSpace();
                        DPT_ResponsiveGUI.EndHorizontal();

                        EditorGUILayout.Space(2);

                        _ = DPT_ResponsiveGUI.BeginHorizontal();
                        DPT_ResponsiveGUI.Label(DPT_Localization.T("Balance:"), DPT_Localization.TextWidth(140, DPT_Localization.T("Balance:"), GUI.skin.label));
                        int newWeightA = DPT_ResponsiveGUI.IntSlider(weightA, 1, 99);
                        DPT_TooltipHelper.Set("Adjust new weight a.");
                        if (newWeightA != weightA)
                        {
                            entryA.weight = newWeightA;
                            entryB.weight = 100 - newWeightA;
                        }
                        DPT_ResponsiveGUI.EndHorizontal();
                    }
                    if (brushSettings.multiBiomeSelection.Count > 0)
                    {
                        _ = DPT_ResponsiveGUI.BeginHorizontal();
                        DPT_ResponsiveGUI.Label(DPT_Localization.T("Patch Frequency:"), DPT_Localization.TextWidth(140, DPT_Localization.T("Patch Frequency:"), GUI.skin.label));
                        brushSettings.multiBiomeNoiseScale = DPT_ResponsiveGUI.Slider(brushSettings.multiBiomeNoiseScale, 0.02f, 1.0f);
                        DPT_TooltipHelper.Set("Adjust multi biome noise scale.");
                        DPT_ResponsiveGUI.EndHorizontal();
                    }

                    DPT_ResponsiveGUI.EndVertical();
                    EditorGUILayout.Space(2);
                }
            }

            DPT_ResponsiveGUI.EndVertical();
            EditorGUILayout.Space(4);

            EditorGUIUtility.labelWidth = oldLabelWidth;
            DPT_ResponsiveGUI.EndVertical();
        }
        private void DrawDustingControls()
        {
            if (brushSettings == null || !brushSettings.isDustingMode)
            {
                return;
            }

            EditorGUILayout.Space(2);
            DPT_ResponsiveGUI.BeginVertical(EditorStyles.helpBox);

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_Localization.T("<b>Dusting Tool:</b> <color=#999999></color>"), RichLabelStyle);
            DPT_ResponsiveGUI.FlexibleSpace();
            DPT_ResponsiveGUI.EndHorizontal();

            EditorGUILayout.Space(4);

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_Localization.T("Action:"), DPT_Localization.TextWidth(70, DPT_Localization.T("Action:"), GUI.skin.label));

            bool isPainting = brushSettings.activeEffectLayer == SurfaceEffectLayer.Dusting && !brushSettings.isBlendMode && !brushSettings.dustingFillMode;
            bool isSoftening = brushSettings.isBlendMode && brushSettings.isDustingMode;
            bool isClearing = brushSettings.activeEffectLayer == SurfaceEffectLayer.None && !brushSettings.isBlendMode && !brushSettings.dustingFillMode;
            bool isFill = brushSettings.dustingFillMode;

            GUI.backgroundColor = isPainting ? DPT_CoreGUI.ButtonBlue : Color.white;
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Paint", DPT_TerrainHotkeys.Tip("dusting.Action0", "Paint dusting overlay directly onto terrain vertices.")), PremiumStyles.MiniBtnLeft, DPT_Localization.TextWidth(80, DPT_TerrainHotkeys.Content("Paint", DPT_TerrainHotkeys.Tip("dusting.Action0", "Paint dusting overlay directly onto terrain vertices.")), PremiumStyles.MiniBtnLeft), GUILayout.Height(20)))
            {
                SetDustingAction(0);
            }
            DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("dusting.Action0", "Paint: Paint dusting overlay directly onto terrain vertices."));

            GUI.backgroundColor = isSoftening ? DPT_CoreGUI.ButtonBlue : Color.white;
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Soften / Blend", DPT_TerrainHotkeys.Tip("dusting.Action1", "Soften and blend dusting edges without altering the biomes underneath.")), PremiumStyles.MiniBtnMid, DPT_Localization.TextWidth(110, DPT_TerrainHotkeys.Content("Soften / Blend", DPT_TerrainHotkeys.Tip("dusting.Action1", "Soften and blend dusting edges without altering the biomes underneath.")), PremiumStyles.MiniBtnMid), GUILayout.Height(20)))
            {
                SetDustingAction(1);
            }
            DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("dusting.Action1", "Soften / Blend: Soften and blend dusting edges without altering the biomes underneath."));

            GUI.backgroundColor = isClearing ? DPT_CoreGUI.ButtonBlue : Color.white;
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Clear", DPT_TerrainHotkeys.Tip("dusting.Action2", "Erase dusting back to neutral ground.")), PremiumStyles.MiniBtnMid, DPT_Localization.TextWidth(75, DPT_TerrainHotkeys.Content("Clear", DPT_TerrainHotkeys.Tip("dusting.Action2", "Erase dusting back to neutral ground.")), PremiumStyles.MiniBtnMid), GUILayout.Height(20)))
            {
                SetDustingAction(2);
            }
            DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("dusting.Action2", "Clear: Erase dusting back to neutral ground."));

            GUI.backgroundColor = isFill ? DPT_CoreGUI.ButtonBlue : Color.white;
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Fill Biome", DPT_TerrainHotkeys.Tip("dusting.Action3", "Flood-fill a biome patch with dusting and cleanly feathered boundaries.")), PremiumStyles.MiniBtnRight, DPT_Localization.TextWidth(85, DPT_TerrainHotkeys.Content("Fill Biome", DPT_TerrainHotkeys.Tip("dusting.Action3", "Flood-fill a biome patch with dusting and cleanly feathered boundaries.")), PremiumStyles.MiniBtnRight), GUILayout.Height(20)))
            {
                SetDustingAction(3);
            }
            DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("dusting.Action3", "Fill Biome: Flood-fill a biome patch with dusting and cleanly feathered boundaries."));

            GUI.backgroundColor = Color.white;
            DPT_ResponsiveGUI.FlexibleSpace();
            DPT_ResponsiveGUI.EndHorizontal();

            EditorGUILayout.Space(4);
            if (isFill)
            {
                EditorGUILayout.HelpBox(DPT_Localization.T("Click any terrain patch in the Scene view to fill the entire contiguous patch with dusting. Perimeter boundary vertices will smoothly blend into neighbor biomes."), MessageType.Info);
            }
            else if (isSoftening)
            {
                EditorGUILayout.HelpBox(DPT_Localization.T("Drag over dusting boundaries to soften and relax them into neutral ground without altering the biomes underneath. Hotkey: Hold Shift in Paint mode."), MessageType.Info);
            }
            else
            {
                EditorGUILayout.HelpBox(DPT_Localization.T("• Paint: Drag to coat terrain with dusting gradient.\n• Soften / Blend: Diffuse dusting boundaries across quads (Hotkey: Shift + Drag).\n• Clear: Erase dusting back to neutral ground.\n• Fill Biome: Flood-fill biome with feathered boundary."), MessageType.None);
            }

            DPT_ResponsiveGUI.EndVertical();
            EditorGUILayout.Space(2);
        }
    }
}
