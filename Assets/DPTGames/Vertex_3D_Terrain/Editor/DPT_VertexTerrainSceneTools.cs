using DPT.Core.Editor;
using UnityEditor;
using UnityEngine;
using PremiumStyles = DPT.Core.Editor.DPT_CoreGUI.PremiumStyles;

namespace DPT.Vertex3DTerrain.Editor
{
#if !UNITY_6000_7_OR_NEWER
    [InitializeOnLoad]
#endif
    public static partial class DPT_Vertex3DTerrainSceneTools
    {
        private const string EnabledPref = "DPT.Vertex3DTerrain.SceneTools.Enabled";
        private const string WindowXPref = "DPT.Vertex3DTerrain.SceneTools.X";
        private const string WindowYPref = "DPT.Vertex3DTerrain.SceneTools.Y";
        private const string DockPref = "DPT.Vertex3DTerrain.SceneTools.Dock";

        private const int WindowId = 0x44505456;
        private const float ToolButtonWidth = 40f;
        private const float ToolButtonHeight = 40f;
        private const float ToolbarShortSize = 60f;
        private const float ToolbarLongSize = 640f;
        private const float CategorySpacing = 6f;
        private const float DockSnapDistance = 44f;
        private const float DockReleaseDistance = 90f;
        private const float DragThreshold = 4f;
        private const float SceneEdgePadding = 8f;
        private const string IconAtlasGuid = "c6ea1ffaa4d74364b8e337465e21249a";
        private const string IconAtlasPath = "Assets/DPTGames/Vertex_3D_Terrain/System_Files/Icons/Icons.png";
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly float[] IconColumns = { 6f, 312f, 614f, 920f };
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly float[] IconRows = { 19f, 312f, 611f, 909f };

        private enum ToolbarDock
        {
            Floating = 0,
            Top = 1,
            Bottom = 2
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Texture2D _iconAtlas;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static double _nextIconLoad;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector2 _toolScroll;

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Rect _windowRect;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector2 _preferredPosition;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector2 _lastViewportSize;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _windowRectInitialized;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static GUIStyle _toolButtonStyle;

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector2 _sceneMousePosition;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _toolbarMouseDown;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _toolbarDragging;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _toolbarDragEndedThisFrame;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _toolbarDragMovedSinceMouseDown;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector2 _toolbarDragAccumulated;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static int _toolbarDragControl;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static int _pressedIcon = -1;

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly DPT_SceneSelectionRebuildGuard SceneSelectionRebuildGuard = new();

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeLoaded]
        private static void InitializeStaticLifecycle()
#else
        static DPT_Vertex3DTerrainSceneTools()
#endif
        {
            SceneView.duringSceneGui -= DuringSceneGUI;
            SceneView.duringSceneGui += DuringSceneGUI;
            EditorApplication.playModeStateChanged -= HandlePlayModeChanged;
            EditorApplication.playModeStateChanged += HandlePlayModeChanged;
        }

        private static void HandlePlayModeChanged(PlayModeStateChange change)
        {
            SceneSelectionRebuildGuard.Cancel();
            _toolbarMouseDown = _toolbarDragging = _toolbarDragEndedThisFrame = _toolbarDragMovedSinceMouseDown = false;
            _toolbarDragAccumulated = Vector2.zero;
            _toolbarDragControl = 0;
            _pressedIcon = -1;
        }

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(EnabledPref, false);
            set
            {
                if (value == Enabled)
                {
                    return;
                }

                EditorPrefs.SetBool(EnabledPref, value);
                if (!value)
                {
                    SceneSelectionRebuildGuard.Cancel();
                }

                SceneView.RepaintAll();
                DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;
                if (ui != null)
                {
                    ui.Repaint();
                }
            }
        }

        private static void DuringSceneGUI(SceneView sceneView)
        {
            Event evt = Event.current;
            DPT_SceneSelectionRebuildGuard.InputSnapshot input = new(evt);
            try { DrawSceneToolsGUI(sceneView); }
            finally { SceneSelectionRebuildGuard.End(input, evt); }
        }

        private static void DrawSceneToolsGUI(SceneView sceneView)
        {
            if (sceneView == null)
            {
                return;
            }
            Event e = Event.current;
            if (DPT_TerrainHotkeys.HandleCaptureEvent(e) || DPT_TerrainHotkeys.IsRecording) return;
            if (!DPT_TerrainHotkeys.IsTextInputActive && !DPT_TerrainHotkeys.IsFlyCameraActive && DPT_TerrainHotkeys.Matches("scene.Hud", e))
            {
                Enabled = !Enabled;
                e.Use();
                SceneView.RepaintAll();

                if (!Enabled)
                {
                    return;
                }
            }

            if (!Enabled)
            {
                return;
            }

            DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;
            if (ui == null || ui.brushSettings == null)
            {
                return;
            }

            _sceneMousePosition = e != null ? e.mousePosition : Vector2.zero;
            _toolbarDragEndedThisFrame = false;

            EnsureWindowRect(sceneView);

            if (e != null && (_windowRect.Contains(e.mousePosition) || _toolbarMouseDown || _toolbarDragging))
            {
                HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));
            }

            Handles.BeginGUI();
            _ = GUI.Window(WindowId, _windowRect, DrawWindow, GUIContent.none, EditorStyles.helpBox);

            UpdateDockFromDrag(sceneView);
            ApplyWindowSize(sceneView);
            if (!_toolbarMouseDown && !_toolbarDragging)
            {
                ClampWindowToScene(sceneView);
            }
            if (_toolbarDragging || _toolbarDragEndedThisFrame)
            {
                _preferredPosition = _windowRect.position;
                EditorPrefs.SetFloat(WindowXPref, _windowRect.x);
                EditorPrefs.SetFloat(WindowYPref, _windowRect.y);
            }

            Handles.EndGUI();
        }

        private static void DrawWindow(int id)
        {
            EnsureStyles();

            DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;
            if (ui == null || ui.brushSettings == null)
            {
                return;
            }
            HandleToolbarDragInput(Event.current);

            bool horizontal = IsHorizontalLayout;
            GUILayout.BeginVertical();

            if (horizontal)
            {
                _toolScroll = GUILayout.BeginScrollView(
                    _toolScroll,
                    false,
                    false,
                    GUI.skin.horizontalScrollbar,
                    GUIStyle.none,
                    GUILayout.Height(Mathf.Max(ToolButtonHeight, _windowRect.height - 8f)));

                GUILayout.BeginHorizontal();
                DrawAllToolButtons(ui);
                GUILayout.EndHorizontal();

                GUILayout.EndScrollView();
            }
            else
            {
                _toolScroll = GUILayout.BeginScrollView(
                    _toolScroll,
                    false,
                    false,
                    GUIStyle.none,
                    GUI.skin.verticalScrollbar,
                    GUILayout.Height(Mathf.Max(ToolButtonHeight, _windowRect.height - 8f)));

                DrawAllToolButtons(ui);

                GUILayout.EndScrollView();
            }

            GUILayout.EndVertical();
            Rect dragRect = new(0f, 0f, _windowRect.width, _windowRect.height);
            EditorGUIUtility.AddCursorRect(dragRect, MouseCursor.MoveArrow);
        }

        private static void DrawAllToolButtons(DPT_Vertex3DTerrainUI ui)
        {
            DrawGeometryButton(ui, DPT_Vertex3DTerrainUI.GeometryToolMode.Sculpt, "Sculpt", "Sculpt",
                DPT_TerrainHotkeys.Tips("Click & Drag to raise terrain, Ctrl+Drag to lower and Shift+Drag to smooth.", "brush.SpeedDecrease", "brush.SpeedIncrease", "brush.RadiusDecrease", "brush.RadiusIncrease"),
                _toolButtonStyle);
            DrawGeometryButton(ui, DPT_Vertex3DTerrainUI.GeometryToolMode.Inflate, "Inflate", "Inflate",
                DPT_TerrainHotkeys.Tips("Balloon the clicked surface outward with a coherent bulge. Ctrl+Drag deflates inward.", "brush.SpeedDecrease", "brush.SpeedIncrease", "brush.RadiusDecrease", "brush.RadiusIncrease"),
                _toolButtonStyle);
            DrawGeometryButton(ui, DPT_Vertex3DTerrainUI.GeometryToolMode.Smooth, "Smooth", "Smooth",
                DPT_TerrainHotkeys.Tips("Smooths and relaxes terrain and cave walls.", "brush.SpeedDecrease", "brush.SpeedIncrease", "brush.RadiusDecrease", "brush.RadiusIncrease"),
                _toolButtonStyle);
            DrawGeometryButton(ui, DPT_Vertex3DTerrainUI.GeometryToolMode.Grab, "Grab", "Grab",
                DPT_TerrainHotkeys.Tips("Grab and translate surface geometry parallel to the camera view.", "brush.SpeedDecrease", "brush.SpeedIncrease", "brush.RadiusDecrease", "brush.RadiusIncrease"),
                _toolButtonStyle);
            DrawGeometryButton(ui, DPT_Vertex3DTerrainUI.GeometryToolMode.Cave, "Cave", "Cave",
                DPT_TerrainHotkeys.Tips("Punch and carve organic subterranean cave chambers.", "brush.SpeedDecrease", "brush.SpeedIncrease", "brush.RadiusDecrease", "brush.RadiusIncrease"),
                _toolButtonStyle);
            DrawGeometryButton(ui, DPT_Vertex3DTerrainUI.GeometryToolMode.CleanUp, "Clean-Up", "Clean-Up",
                DPT_TerrainHotkeys.Tips("Simplify dense flat geometry while preserving biome blend borders.", "brush.SpeedDecrease", "brush.SpeedIncrease", "brush.RadiusDecrease", "brush.RadiusIncrease"),
                _toolButtonStyle);
            DrawGeometryButton(ui, DPT_Vertex3DTerrainUI.GeometryToolMode.Path, "Path", "Path",
                "Place spline nodes for roads, riverbeds, tunnels, bridges and other spline geometry.",
                _toolButtonStyle);
            DrawGeometryButton(ui, DPT_Vertex3DTerrainUI.GeometryToolMode.FaceMask, "Face Mask", "Face Mask",
                "Select terrain faces for geometry operations and extrusion.",
                _toolButtonStyle);
            GUILayout.Space(CategorySpacing);

            DrawSurfaceButton(ui, DPT_Vertex3DTerrainUI.SurfaceToolMode.Paint, "Paint", "Paint",
                DPT_TerrainHotkeys.Tips("Paint the active biome directly onto the mesh.", "brush.OpacityDecrease", "brush.OpacityIncrease", "brush.RadiusDecrease", "brush.RadiusIncrease"),
                _toolButtonStyle);
            DrawSurfaceButton(ui, DPT_Vertex3DTerrainUI.SurfaceToolMode.Dusting, "Dusting", "Dusting",
                DPT_TerrainHotkeys.Tips("Paint surface effect layers such as snow, wetness and emissive effects.", "brush.OpacityDecrease", "brush.OpacityIncrease", "brush.RadiusDecrease", "brush.RadiusIncrease"),
                _toolButtonStyle);
            DrawSurfaceButton(ui, DPT_Vertex3DTerrainUI.SurfaceToolMode.Fill, "Fill", "Fill",
                DPT_TerrainHotkeys.Tips("Flood-fill the contiguous biome patch.", "brush.OpacityDecrease", "brush.OpacityIncrease"),
                _toolButtonStyle);
            DrawSurfaceButton(ui, DPT_Vertex3DTerrainUI.SurfaceToolMode.Smear, "Smear", "Smear",
                DPT_TerrainHotkeys.Tips("Smudge and pull biome weights in the stroke direction.", "brush.OpacityDecrease", "brush.OpacityIncrease", "brush.RadiusDecrease", "brush.RadiusIncrease"),
                _toolButtonStyle);
            DrawSurfaceButton(ui, DPT_Vertex3DTerrainUI.SurfaceToolMode.Blend, "Blend", "Blend",
                DPT_TerrainHotkeys.Tips("Soften and diffuse existing biome transitions.", "brush.OpacityDecrease", "brush.OpacityIncrease", "brush.RadiusDecrease", "brush.RadiusIncrease"),
                _toolButtonStyle);
            DrawSurfaceButton(ui, DPT_Vertex3DTerrainUI.SurfaceToolMode.Gradient, "Gradient", "Gradient",
                "Draw linear and procedural gradients between biomes.",
                _toolButtonStyle);
            DrawSurfaceButton(ui, DPT_Vertex3DTerrainUI.SurfaceToolMode.Eyedropper, "Eyedropper", "Eyedropper",
                "Sample the active Biome ID from terrain.",
                _toolButtonStyle);
        }

        private static void HandleToolbarDragInput(Event e)
        {
            if (e == null)
            {
                return;
            }
            Rect localWindow = new(0f, 0f, _windowRect.width, _windowRect.height);
            int dragControl = GUIUtility.GetControlID(WindowId + 1, FocusType.Passive, localWindow);

            if (e.type == EventType.MouseDown && e.button == 0 && localWindow.Contains(e.mousePosition))
            {
                _toolbarMouseDown = true;
                _toolbarDragging = false;
                _toolbarDragMovedSinceMouseDown = false;
                _toolbarDragAccumulated = Vector2.zero;
                _toolbarDragControl = dragControl;
                GUIUtility.hotControl = dragControl;
                return;
            }

            if (e.type == EventType.MouseDrag && e.button == 0 && _toolbarMouseDown)
            {
                _toolbarDragAccumulated += e.delta;

                if (!_toolbarDragging)
                {
                    if (_toolbarDragAccumulated.sqrMagnitude < DragThreshold * DragThreshold)
                    {
                        return;
                    }

                    _toolbarDragging = true;
                    _toolbarDragMovedSinceMouseDown = true;
                    _pressedIcon = -1;
                }
                _windowRect.position += e.delta;
                SceneView.RepaintAll();
                e.Use();
                return;
            }

            if (e.rawType == EventType.MouseUp && e.button == 0 && (_toolbarMouseDown || _toolbarDragging))
            {
                bool wasDrag = _toolbarDragging || _toolbarDragMovedSinceMouseDown;
                _toolbarDragEndedThisFrame = wasDrag;
                _toolbarMouseDown = false;
                _toolbarDragging = false;
                _toolbarDragAccumulated = Vector2.zero;
                if (GUIUtility.hotControl == _toolbarDragControl)
                {
                    GUIUtility.hotControl = 0;
                }

                _toolbarDragControl = 0;

                if (wasDrag)
                {
                    _pressedIcon = -1;
                    SceneView.RepaintAll();
                    e.Use();
                }
            }
        }

        private static void DrawGeometryButton(
            DPT_Vertex3DTerrainUI ui,
            DPT_Vertex3DTerrainUI.GeometryToolMode mode,
            string standInText,
            string name,
            string tooltip,
            GUIStyle style)
        {
            bool selected = ui.ActiveGeometryMode == mode;
            Color oldBackground = GUI.backgroundColor;
            GUI.backgroundColor = selected ? DPT_Vertex3DTerrainUI.LightLimeGreen : Color.white;

            GUIContent content = new(DPT_Localization.T(standInText), DPT_Localization.T(DPT_TerrainHotkeys.Tip("geometry." + mode, name + "\n" + tooltip)));
            int icon = mode switch
            {
                DPT_Vertex3DTerrainUI.GeometryToolMode.Sculpt => 0,
                DPT_Vertex3DTerrainUI.GeometryToolMode.Inflate => 1,
                DPT_Vertex3DTerrainUI.GeometryToolMode.Smooth => 2,
                DPT_Vertex3DTerrainUI.GeometryToolMode.Grab => 3,
                DPT_Vertex3DTerrainUI.GeometryToolMode.Cave => 4,
                DPT_Vertex3DTerrainUI.GeometryToolMode.CleanUp => 5,
                DPT_Vertex3DTerrainUI.GeometryToolMode.Path => 6,
                DPT_Vertex3DTerrainUI.GeometryToolMode.FaceMask => 7,
                _ => -1
            };
            bool pressed = DrawToolToggle(selected, content, style, icon, DPT_Vertex3DTerrainUI.LightLimeGreen);

            GUI.backgroundColor = oldBackground;

            if (pressed != selected)
            {
                ui.ActiveGeometryMode = pressed ? mode : DPT_Vertex3DTerrainUI.GeometryToolMode.None;
                ToolChanged(ui);
            }
        }

        private static void DrawSurfaceButton(
            DPT_Vertex3DTerrainUI ui,
            DPT_Vertex3DTerrainUI.SurfaceToolMode mode,
            string standInText,
            string name,
            string tooltip,
            GUIStyle style)
        {
            bool selected = ui.ActiveSurfaceMode == mode;
            Color oldBackground = GUI.backgroundColor;
            GUI.backgroundColor = selected ? DPT_CoreGUI.ButtonBlue : Color.white;

            GUIContent content = new(DPT_Localization.T(standInText), DPT_Localization.T(DPT_TerrainHotkeys.Tip("surface." + mode, name + "\n" + tooltip)));
            int icon = mode switch
            {
                DPT_Vertex3DTerrainUI.SurfaceToolMode.Paint => 8,
                DPT_Vertex3DTerrainUI.SurfaceToolMode.Dusting => 9,
                DPT_Vertex3DTerrainUI.SurfaceToolMode.Fill => 10,
                DPT_Vertex3DTerrainUI.SurfaceToolMode.Smear => 11,
                DPT_Vertex3DTerrainUI.SurfaceToolMode.Blend => 12,
                DPT_Vertex3DTerrainUI.SurfaceToolMode.Gradient => 13,
                DPT_Vertex3DTerrainUI.SurfaceToolMode.Eyedropper => 14,
                _ => -1
            };
            bool pressed = DrawToolToggle(selected, content, style, icon, DPT_CoreGUI.ButtonBlue);

            GUI.backgroundColor = oldBackground;

            if (pressed != selected)
            {
                ui.ActiveSurfaceMode = pressed ? mode : DPT_Vertex3DTerrainUI.SurfaceToolMode.None;
                ToolChanged(ui);
            }
        }

        private static void ToolChanged(DPT_Vertex3DTerrainUI ui)
        {
            GUI.FocusControl(null);
            ui.Repaint();
            SceneView.RepaintAll();
        }

        private static Texture2D IconAtlas
        {
            get
            {
                if (_iconAtlas != null || EditorApplication.timeSinceStartup < _nextIconLoad)
                {
                    return _iconAtlas;
                }

                _nextIconLoad = EditorApplication.timeSinceStartup + 2d;
                string path = AssetDatabase.GUIDToAssetPath(IconAtlasGuid);
                _iconAtlas = AssetDatabase.LoadAssetAtPath<Texture2D>(string.IsNullOrEmpty(path) ? IconAtlasPath : path);
                return _iconAtlas;
            }
        }

        private static ToolbarDock DockState
        {
            get
            {
                int raw = EditorPrefs.GetInt(DockPref, (int)ToolbarDock.Floating);
                return raw is ((int)ToolbarDock.Top) or ((int)ToolbarDock.Bottom)
                    ? (ToolbarDock)raw
                    : ToolbarDock.Floating;
            }
        }

        private static bool IsHorizontalLayout => IconAtlas != null && DockState != ToolbarDock.Floating;

        private static Vector2 WindowSize(SceneView sceneView)
        {
            Vector2 viewport = SceneViewportSize(sceneView);

            if (IsHorizontalLayout)
            {
                float width = Mathf.Min(
                    ToolbarLongSize,
                    Mathf.Max(ToolbarShortSize, viewport.x - (SceneEdgePadding * 2f)));
                return new Vector2(width, ToolbarShortSize);
            }

            float verticalWidth = IconAtlas != null ? ToolbarShortSize : 100f;
            float preferredHeight = IconAtlas != null ? ToolbarLongSize : 362f;
            float height = Mathf.Min(
                preferredHeight,
                Mathf.Max(ToolbarShortSize, viewport.y - (SceneEdgePadding * 2f)));
            return new Vector2(verticalWidth, height);
        }

        private static Vector2 SceneViewportSize(SceneView sceneView)
        {
            Camera camera = sceneView.camera;
            float pixelsPerPoint = EditorGUIUtility.pixelsPerPoint;
            Vector2 window = sceneView.position.size;
            Vector2 viewport = camera != null
                ? new Vector2(camera.pixelWidth / pixelsPerPoint, camera.pixelHeight / pixelsPerPoint) : window;
            return viewport.x >= window.x * 0.5f && viewport.y >= window.y * 0.5f ? viewport : window;
        }

        private static Rect IconUVRect(int index)
        {
            const float sheetSize = 1180f, width = 255f, height = 252f;
            return new Rect(IconColumns[index % 4] / sheetSize,
                (sheetSize - IconRows[index / 4] - height) / sheetSize, width / sheetSize, height / sheetSize);
        }

        private static bool DrawToolToggle(bool selected, GUIContent content, GUIStyle style, int icon, Color activeColor)
        {
            Texture2D atlas = IconAtlas;
            bool hasIcon = atlas != null && icon >= 0 && icon < 15;
            float width = hasIcon ? ToolButtonWidth : 88f;
            float height = hasIcon ? ToolButtonHeight : 22f;
            style.fixedHeight = height;

            Rect rect = ReserveToolRect(width, height);
            Event e = Event.current;
            bool hover = e != null && rect.Contains(e.mousePosition);
            GUI.Label(rect, new GUIContent(DPT_Localization.T(string.Empty), DPT_Localization.T(content.tooltip)), GUIStyle.none);

            if (e != null && e.type == EventType.MouseDown && e.button == 0 && hover && !_toolbarDragging)
            {
                _pressedIcon = icon;
            }

            bool pressed = selected;
            if (e != null && e.type == EventType.MouseUp && e.button == 0 && _pressedIcon == icon)
            {
                bool activate = hover && !_toolbarDragMovedSinceMouseDown;
                _pressedIcon = -1;

                if (activate)
                {
                    pressed = !selected;
                    e.Use();
                }
            }

            if (e != null && e.type == EventType.Repaint)
            {
                if (hasIcon)
                {
                    GUI.DrawTextureWithTexCoords(rect, atlas, IconUVRect(icon), true);
                }
                else
                {
                    style.Draw(rect, content, hover, false, selected, false);
                }

                if (selected)
                {
                    const float selectionThickness = 2f;
                    EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, selectionThickness), activeColor);
                    EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - selectionThickness, rect.width, selectionThickness), activeColor);
                    EditorGUI.DrawRect(new Rect(rect.x, rect.y, selectionThickness, rect.height), activeColor);
                    EditorGUI.DrawRect(new Rect(rect.xMax - selectionThickness, rect.y, selectionThickness, rect.height), activeColor);
                }
            }

            return pressed;
        }

        private static Rect ReserveToolRect(float width, float height)
        {
            if (IsHorizontalLayout)
            {
                return GUILayoutUtility.GetRect(
                    width,
                    height,
                    GUILayout.Width(width),
                    GUILayout.Height(height));
            }

            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            Rect rect = GUILayoutUtility.GetRect(
                width,
                height,
                GUILayout.Width(width),
                GUILayout.Height(height));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            return rect;
        }

        private static void EnsureWindowRect(SceneView sceneView)
        {
            Vector2 viewport = SceneViewportSize(sceneView);
            if (_windowRectInitialized)
            {
                if (!_toolbarMouseDown && !_toolbarDragging)
                {
                    if (viewport != _lastViewportSize)
                    {
                        _windowRect.position = _preferredPosition;
                    }

                    ClampWindowToScene(sceneView);
                }
                _lastViewportSize = viewport;
                return;
            }

            Vector2 size = WindowSize(sceneView);
            float defaultX = 12f;
            float defaultY = 48f;

            float x = EditorPrefs.GetFloat(WindowXPref, defaultX);
            float y = EditorPrefs.GetFloat(WindowYPref, defaultY);
            _preferredPosition = new Vector2(x, y);
            _lastViewportSize = viewport;
            _windowRect = new Rect(x, y, size.x, size.y);
            _windowRectInitialized = true;
            ClampWindowToScene(sceneView);
        }

        private static void UpdateDockFromDrag(SceneView sceneView)
        {
            if (sceneView == null || (!_toolbarMouseDown && !_toolbarDragging && !_toolbarDragEndedThisFrame))
            {
                return;
            }

            Vector2 viewport = SceneViewportSize(sceneView);
            ToolbarDock current = DockState;
            ToolbarDock target = current;

            if (_toolbarDragging || _toolbarDragEndedThisFrame)
            {
                if (current == ToolbarDock.Top)
                {
                    if (_sceneMousePosition.y > DockReleaseDistance)
                    {
                        target = ToolbarDock.Floating;
                    }
                }
                else if (current == ToolbarDock.Bottom)
                {
                    if (_sceneMousePosition.y < viewport.y - DockReleaseDistance)
                    {
                        target = ToolbarDock.Floating;
                    }
                }
                else
                {
                    if (_sceneMousePosition.y <= DockSnapDistance)
                    {
                        target = ToolbarDock.Top;
                    }
                    else if (_sceneMousePosition.y >= viewport.y - DockSnapDistance)
                    {
                        target = ToolbarDock.Bottom;
                    }
                }
            }

            if (target != current)
            {
                ChangeDock(sceneView, target);
            }

            if (_toolbarDragEndedThisFrame)
            {
                SnapDockedWindow(sceneView);
            }
        }

        private static void ChangeDock(SceneView sceneView, ToolbarDock newDock)
        {
            Rect oldRect = _windowRect;
            Vector2 mouse = _sceneMousePosition;

            float anchorX = oldRect.width > 0f ? Mathf.Clamp01((mouse.x - oldRect.x) / oldRect.width) : 0.5f;
            float anchorY = oldRect.height > 0f ? Mathf.Clamp01((mouse.y - oldRect.y) / oldRect.height) : 0.5f;

            EditorPrefs.SetInt(DockPref, (int)newDock);
            _toolScroll = Vector2.zero;

            Vector2 newSize = WindowSize(sceneView);
            _windowRect.size = newSize;
            _windowRect.x = mouse.x - (newSize.x * anchorX);
            _windowRect.y = mouse.y - (newSize.y * anchorY);
        }

        private static void ApplyWindowSize(SceneView sceneView)
        {
            if (sceneView == null)
            {
                return;
            }

            _windowRect.size = WindowSize(sceneView);
        }

        private static void SnapDockedWindow(SceneView sceneView)
        {
            if (sceneView == null)
            {
                return;
            }

            ApplyWindowSize(sceneView);
            Vector2 viewport = SceneViewportSize(sceneView);

            if (DockState == ToolbarDock.Top)
            {
                _windowRect.y = SceneEdgePadding;
            }
            else if (DockState == ToolbarDock.Bottom)
            {
                _windowRect.y = Mathf.Max(
                    SceneEdgePadding,
                    viewport.y - _windowRect.height - SceneEdgePadding);
            }
        }

        private static void ClampWindowToScene(SceneView sceneView)
        {
            if (sceneView == null)
            {
                return;
            }

            ApplyWindowSize(sceneView);

            Vector2 viewport = SceneViewportSize(sceneView);
            float maxX = Mathf.Max(SceneEdgePadding, viewport.x - _windowRect.width - SceneEdgePadding);
            float maxY = Mathf.Max(SceneEdgePadding, viewport.y - _windowRect.height - SceneEdgePadding);

            _windowRect.x = Mathf.Clamp(_windowRect.x, SceneEdgePadding, maxX);

            _windowRect.y = DockState == ToolbarDock.Top
                ? SceneEdgePadding
                : DockState == ToolbarDock.Bottom ? maxY : Mathf.Clamp(_windowRect.y, SceneEdgePadding, maxY);
        }

        private static void EnsureStyles()
        {
            if (_toolButtonStyle == null)
            {
                GUIStyle preferred = PremiumStyles.MiniBtnLeft ?? PremiumStyles.MiniBtn;
                GUIStyle fallback = EditorStyles.miniButton ?? GUI.skin.button;
                _toolButtonStyle = CreateConnectedToolStyle(preferred, fallback);
            }
        }

        private static GUIStyle CreateConnectedToolStyle(GUIStyle preferred, GUIStyle fallback)
        {
            GUIStyle source = preferred ?? fallback ?? GUI.skin.button;
            GUIStyle style = new(source)
            {
                alignment = TextAnchor.MiddleCenter,
                fixedHeight = ToolButtonHeight,
                padding = new RectOffset(5, 5, 1, 1),
                margin = new RectOffset(0, 0, 0, 0)
            };
            return style;
        }
    
#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            SceneView.duringSceneGui -= DuringSceneGUI;
            EditorApplication.playModeStateChanged -= HandlePlayModeChanged;
        }
#endif
    }
}
