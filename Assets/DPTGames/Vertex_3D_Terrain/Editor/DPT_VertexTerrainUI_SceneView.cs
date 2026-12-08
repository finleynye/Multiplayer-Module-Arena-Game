using DPT.Core.Editor;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public partial class DPT_Vertex3DTerrainUI
    {
        public static bool IsWorklightActive
        {
            get => _isWorklightActive;
            set
            {
                _isWorklightActive = value;
                if (!value)
                {
                    DPT_GroundBrushUtility.UpdateWorklight(Vector3.zero, Vector3.up, false);
                }

                if (SceneView.lastActiveSceneView != null)
                {
                    SceneView.lastActiveSceneView.Repaint();
                }
            }
        }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _isWorklightActive = false;

        public static void ToggleSceneWorklight()
        {
            IsWorklightActive = !IsWorklightActive;
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.Repaint();
            }
        }

        private void DrawFaceMaskSceneView(List<DPT_GroundBrushUtility.TerrainTileContext> allTiles, SceneView sceneView)
        {
            faceMaskTool.DrawFaceMaskSceneView(allTiles, sceneView, this);
        }

        private bool ProcessKeyboardShortcuts(Event e, bool isSceneView)
        {
            if (faceMaskTool != null && faceMaskTool.TryCancelMaskTransform(e, this)) return true;
            if (DPT_TerrainHotkeys.HandleCaptureEvent(e)) return true;
            if (DPT_TerrainHotkeys.IsRecording) return false;
            if (e == null || DPT_TerrainHotkeys.IsTextInputActive ||
                (isSceneView && DPT_TerrainHotkeys.IsFlyCameraActive))
            {
                return false;
            }

            if (e.type == EventType.ValidateCommand && (e.commandName == "Undo" || e.commandName == "Redo")) { e.Use(); return true; }
            if (e.type == EventType.ExecuteCommand)
            {
                if (e.commandName == "Undo") { FinishEndpointSelectionStroke(); faceMaskTool?.FinishMaskTransform(this); Undo.PerformUndo(); }
                else if (e.commandName == "Redo") { FinishEndpointSelectionStroke(); faceMaskTool?.FinishMaskTransform(this); Undo.PerformRedo(); }
                else if (e.commandName != "UndoRedoPerformed")
                {
                    return false;
                }

                e.Use(); return true;
            }
            if (e.type != EventType.KeyDown || brushSettings == null)
            {
                return false;
            }

            bool modifier = e.control || e.command;
            if (modifier && !e.alt && e.keyCode == KeyCode.Z)
            {
                FinishEndpointSelectionStroke(); faceMaskTool?.FinishMaskTransform(this);
                if (e.shift)
                {
                    Undo.PerformRedo();
                }
                else
                {
                    Undo.PerformUndo();
                }

                e.Use(); return true;
            }
            if (modifier && !e.alt && !e.shift && e.keyCode == KeyCode.Y) { FinishEndpointSelectionStroke(); faceMaskTool?.FinishMaskTransform(this); Undo.PerformRedo(); e.Use(); return true; }
            bool handled = TryToolHotkey(e);
            if (handled) { e.Use(); Repaint(); SceneView.RepaintAll(); }
            return handled;
        }

        private void AdjustHotkeyOpacity(float delta)
        {
            if (ActiveSurfaceMode == SurfaceToolMode.Dusting)
            {
                brushSettings.strength = Mathf.Clamp(brushSettings.strength + delta, .01f, 1f);
            }
            else { brushSettings.paintOpacity = Mathf.Clamp(brushSettings.paintOpacity + delta, .01f, 1f); brushSettings.strength = brushSettings.paintOpacity; }
        }
        private void AdjustHotkeyRadius(float delta)
        {
            if (DPT_GroundBrushUtility.IsFillOnly(brushSettings))
            {
                return;
            }

            if (isPathMode && _pendingEndpointFacePick >= 0)
            {
                endpointSelectionRadius = Mathf.Clamp(endpointSelectionRadius + delta, .01f, 200f);
            }
            else if (isPathMode)
            {
                Undo.RecordObject(this, "Adjust Path Width");
                SplinePathWidth = Mathf.Clamp(SplinePathWidth + delta, SplinePathMinWidth, SplinePathMaxWidth);
            }
            else if (brushSettings.linkBrushRadius)
            {
                brushSettings.radius = Mathf.Clamp(brushSettings.radius + delta, .2f, 200f);
                brushSettings.geometryRadius = brushSettings.surfaceRadius = brushSettings.radius;
            }
            else
            {
                if (ActiveGeometryMode != GeometryToolMode.None)
                {
                    brushSettings.geometryRadius = Mathf.Clamp(brushSettings.geometryRadius + delta, .2f, 200f);
                }

                if (ActiveSurfaceMode != SurfaceToolMode.None)
                {
                    brushSettings.surfaceRadius = Mathf.Clamp(brushSettings.surfaceRadius + delta, .2f, 200f);
                }

                if (ActiveGeometryMode == GeometryToolMode.None && ActiveSurfaceMode == SurfaceToolMode.None)
                {
                    brushSettings.radius = Mathf.Clamp(brushSettings.radius + delta, .2f, 200f);
                }
            }
        }

        private readonly DPT_SceneSelectionRebuildGuard sceneSelectionRebuildGuard = new();

        private void OnSceneGUI(SceneView sceneView)
        {
            Event evt = Event.current;
            faceMaskTool?.DrawEditingMaskPreview();
            var input = new DPT_SceneSelectionRebuildGuard.InputSnapshot(evt);
            try { DrawTerrainSceneGUI(sceneView); }
            finally { sceneSelectionRebuildGuard.End(input, evt); }
        }

        private void DrawTerrainSceneGUI(SceneView sceneView)
        {
            faceMaskTool?.FinishMaskTransformIfIdle(this);
            if (DPT_TerrainHotkeys.IsFlyCameraActive && Event.current.type != EventType.Repaint)
            {
                return;
            }

            if (sceneView != null)
            {
                sceneView.wantsMouseMove = true;
            }

            if (targetObject == null && !isPathMode)
            {
                return;
            }

            Event evt = Event.current;
            if (evt.type == EventType.MouseDown)
            {
                GUIUtility.keyboardControl = 0;
            }
            if (ProcessKeyboardShortcuts(evt, isSceneView: true))
            {
                return;
            }

            if (isPathMode)
            {
                if (DrawSceneViewSplineTool(sceneView))
                {
                    Repaint();
                }
                if (evt.type == EventType.MouseMove)
                {
                    sceneView.Repaint();
                }
                return;
            }

            if (targetObject != null && !IsTileActive(targetObject))
            {
                targetObject = null;
                if (targetTiles != null)
                {
                    for (int i = 0; i < targetTiles.Count; i++)
                    {
                        if (targetTiles[i] != null &&
                            targetTiles[i].tile != null &&
                            targetTiles[i].tile.activeInHierarchy &&
                            targetTiles[i].isActive)
                        {
                            targetObject = targetTiles[i].tile;
                            break;
                        }
                    }
                }
            }

            if (targetObject == null && !isPathMode)
            {
                return;
            }

            Mesh targetMesh = null;
            if (targetObject != null)
            {
                if (targetObject.TryGetComponent(out MeshFilter filter))
                {
                    targetMesh = DPT_SurfaceGradientUtility.OriginalGradientMesh(filter.sharedMesh);
                }

                if (targetMesh == null && targetObject.TryGetComponent(out SkinnedMeshRenderer skinned))
                {
                    targetMesh = skinned.sharedMesh;
                }
            }

            if (targetMesh == null && targetTiles != null && targetTiles.Count > 0)
            {
                for (int i = 0; i < targetTiles.Count; i++)
                {
                    if (targetTiles[i]?.tile != null &&
                        targetTiles[i].tile.activeInHierarchy &&
                        targetTiles[i].isActive &&
                        targetTiles[i].tile.TryGetComponent(out MeshFilter mf) &&
                        mf.sharedMesh != null)
                    {
                        targetObject = targetTiles[i].tile;
                        targetMesh = mf.sharedMesh;
                        break;
                    }
                }
            }
            if (brushSettings != null && brushSettings.isDustingMode && evt.type == EventType.Repaint)
            {
                DPT_GroundBrushUtility.DrawDustingLayersSceneViewOverlay(brushSettings);
            }

            if (targetMesh != null)
            {
                if (ActiveGeometryMode == GeometryToolMode.FaceMask)
                {
                    List<DPT_GroundBrushUtility.TerrainTileContext> allSceneTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                    if (allSceneTiles.Count == 0 && targetObject != null)
                    {
                        allSceneTiles.Add(new DPT_GroundBrushUtility.TerrainTileContext
                        {
                            gameObject = targetObject,
                            transform = targetObject.transform,
                            meshFilter = targetObject.GetComponent<MeshFilter>(),
                            mesh = targetMesh,
                            collider = targetObject.GetComponent<MeshCollider>()
                        });
                    }

                    DrawFaceMaskSceneView(allSceneTiles, sceneView);
                    if (evt.type == EventType.MouseMove)
                    {
                        HandleUtility.Repaint();
                        sceneView.Repaint();
                    }
                    return;
                }

                bool useDragGradientTool = isGradientMode && ActiveGeometryMode == GeometryToolMode.None;
                bool modified = false;
                if (useDragGradientTool)
                {
                    if (gradientSubMode == GradientSubMode.ConeVolume)
                        modified = DPT_SurfaceGradientUtility.DrawSceneViewConeGradientTool(
                            targetObject, biomeGradientRamp, groundLibrary, brushSettings, coneEdgeFalloff,
                            () => { if (liveGradientPreview) ApplyConeVolumeGradientPreviewAction(); sceneView.Repaint(); });
                    else if (gradientSubMode == GradientSubMode.DirectionalLine)
                        modified = DPT_SurfaceGradientUtility.DrawSceneViewGradientTool(
                            targetObject, targetMesh, brushSettings.activeGroundID, gradientSecondaryGroundID,
                            gradientSharpness, gradientStrength, () => sceneView.Repaint(),
                            GetDirectionalBiomeRamp(), groundLibrary, UpdateDirectionalGradientLine);
                }
                else
                    modified = DPT_GroundBrushUtility.DrawSceneViewBrush(targetObject, targetMesh,
                        brushSettings, groundLibrary, () => { EditorUtility.SetDirty(targetMesh); sceneView.Repaint(); });
                if (modified)
                {
                    Repaint();
                }
            }

            if (evt.type == EventType.MouseMove)
            {
                HandleUtility.Repaint();
                sceneView.Repaint();
            }
        }
    }

    internal static class DPT_TooltipHelper
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static string activeTooltip = "";
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Rect activeRect;

        internal static void Clear() { activeTooltip = string.Empty; activeRect = default; }

        public static void Set(string tip)
        {
            if (!string.IsNullOrEmpty(tip))
            {
                Rect r = GUILayoutUtility.GetLastRect();
                if (r.Contains(Event.current.mousePosition))
                {
                    activeTooltip = DPT_Localization.T(tip);
                    activeRect = r;
                }
            }
        }

        public static void ResetOnLayout()
        {
            if (Event.current.type == EventType.Layout)
            {
                if (!activeRect.Contains(Event.current.mousePosition))
                {
                    activeTooltip = "";
                }
            }
        }

        public static void Draw(Rect windowPos)
        {
            if (Event.current.type != EventType.Repaint)
            {
                return;
            }

            string tip = !string.IsNullOrEmpty(activeTooltip) ? activeTooltip : GUI.tooltip;
            if (string.IsNullOrEmpty(tip))
            {
                return;
            }

            Vector2 mousePos = Event.current.mousePosition;
            if (!activeRect.Contains(mousePos) && string.IsNullOrEmpty(GUI.tooltip))
            {
                activeTooltip = "";
                return;
            }

            GUIContent tipContent = new(DPT_Localization.T(tip));
            GUIStyle tipStyle = new(EditorStyles.miniLabel)
            {
                fontSize = 11,
                richText = true,
                wordWrap = true,
                normal = { textColor = EditorGUIUtility.isProSkin ? Color.white : new Color(0.1f, 0.1f, 0.1f) }
            };

            float maxWidth = 300f;
            float height = tipStyle.CalcHeight(tipContent, maxWidth) + 12f;
            float width = Mathf.Min(maxWidth, tipStyle.CalcSize(tipContent).x + 18f);

            float posX = mousePos.x + 15f;
            if (posX + width > windowPos.width - 10f)
            {
                posX = mousePos.x - width - 12f;
            }

            float posY = mousePos.y + 15f;
            if (posY + height > windowPos.height - 10f)
            {
                posY = mousePos.y - height - 12f;
            }

            Rect tipRect = new(posX, posY, width, height);

            EditorGUI.DrawRect(new Rect(tipRect.x - 1, tipRect.y - 1, tipRect.width + 2, tipRect.height + 2), DPT_CoreGUI.BrandCyan);
            EditorGUI.DrawRect(tipRect, EditorGUIUtility.isProSkin ? new Color(0.11f, 0.11f, 0.13f, 0.97f) : new Color(0.96f, 0.96f, 0.98f, 0.97f));

            GUI.Label(new Rect(tipRect.x + 8f, tipRect.y + 6f, tipRect.width - 16f, tipRect.height - 10f), tipContent, tipStyle);
        }
    }
}
