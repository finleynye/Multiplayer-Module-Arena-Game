using System.Collections.Generic;
using DPT.Core.Editor;
using UnityEditor;
using UnityEngine;
using PremiumStyles = DPT.Core.Editor.DPT_CoreGUI.PremiumStyles;

namespace DPT.Vertex3DTerrain.Editor
{
    public partial class DPT_FaceMaskTool
    {
        public enum MaskTransformMode { Select, Move, Rotate }
        public enum MaskLevelAxis { Y, X, Z }
        public MaskTransformMode maskTransformMode;
        public MaskLevelAxis maskLevelAxis;

        private DPT_MaskedFaceUtility.FaceTransform maskTransform;
        private DPT_UndoUtility.TerrainActionScope maskTransformUndo;
        private List<DPT_GroundBrushUtility.TerrainTileContext> maskTransformTiles;
        private SceneView maskTransformView;
        private bool maskPivotValid;
        private int maskTransformControl;
        private bool maskHidesObjectTools, maskPreviousToolsHidden;
        private Vector3 maskHandlePosition, maskStartPivot;
        private Quaternion maskHandleRotation = Quaternion.identity;

        private void DrawMaskSurfaceEditingControls(DPT_Vertex3DTerrainUI ui)
        {
            DPT_ResponsiveGUI.Label(DPT_Localization.T("Surface Editing"), DPT_Vertex3DTerrainUI.RichLabelStyle);
            DrawMaskTransformControls(ui);
            maskScale = DPT_ResponsiveGUI.Vector3Field(DPT_TerrainHotkeys.Content("Scale Factors", "World X/Y/Z scale factors around the centre of the masked selection. 1 leaves an axis unchanged. Welded boundary copies move together."), maskScale);
            EditorGUI.BeginDisabledGroup(TotalMaskedFaceCount == 0 || maskScale.x <= 0 || maskScale.y <= 0 || maskScale.z <= 0 || maskScale == Vector3.one);
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Scale Mask", "Applies these scale factors to the selected geometry. Connected faces follow the selected boundary vertices."), GUILayout.Height(20)))
            {
                ExecuteScale(ui);
            }

            EditorGUI.EndDisabledGroup();
            _ = DPT_ResponsiveGUI.BeginHorizontal();

            EditorGUI.BeginDisabledGroup(TotalMaskedFaceCount == 0);
            DPT_ResponsiveGUI.KeepTogether(PremiumStyles.MiniBtnLeft.CalcSize(DPT_TerrainHotkeys.Content("Level")).x + 58);
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Level", "Aligns masked vertices to their average coordinate along the selected world axis. Connected faces follow their shared vertices."), EditorStyles.miniButton, GUILayout.Height(20)))
            {
                ExecuteLevel(ui);
            }
            DrawMaskLevelAxisControl();

            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Flatten", "Flattens the selection onto a plane through its centre, aligned to the average surface normal. Works on slopes, walls and planets. Welded copies move together."), PremiumStyles.MiniBtnLeft, GUILayout.Height(20)))
            {
                ExecuteFlatten(ui);
            }

            if (DPT_ResponsiveGUI.Button(new GUIContent(DPT_Localization.T("Paint"), DPT_Localization.T(DPT_TerrainHotkeys.Tip("mask.Paint", "Paints the active biome across all masked faces."))), PremiumStyles.MiniBtnRight, GUILayout.Height(20)))
            {
                ExecuteFill(ui.brushSettings != null ? ui.brushSettings.activeGroundID : 0, ui);
            }

            DPT_ResponsiveGUI.EndHorizontal();
            EditorGUI.EndDisabledGroup();
        }

        private void DrawMaskTransformControls(DPT_Vertex3DTerrainUI ui)
        {
            const string tip = "Select paints the face mask. Move and Rotate show a scene handle at the selection centre. Shared boundary vertices move with neighbouring faces.";
            var mode = maskTransformMode;
            _ = DPT_ResponsiveGUI.BeginHorizontal();
            if (DPT_ResponsiveGUI.Toggle(maskTransformMode == MaskTransformMode.Select,
                DPT_TerrainHotkeys.Content("Select", tip), DPT_CoreGUI.PremiumStyles.MiniBtnLeft, GUILayout.Height(20))) mode = MaskTransformMode.Select;
            if (DPT_ResponsiveGUI.Toggle(maskTransformMode == MaskTransformMode.Move,
                DPT_TerrainHotkeys.Content("Move", tip), DPT_CoreGUI.PremiumStyles.MiniBtnMid, GUILayout.Height(20))) mode = MaskTransformMode.Move;
            if (DPT_ResponsiveGUI.Toggle(maskTransformMode == MaskTransformMode.Rotate,
                DPT_TerrainHotkeys.Content("Rotate", tip), DPT_CoreGUI.PremiumStyles.MiniBtnRight, GUILayout.Height(20))) mode = MaskTransformMode.Rotate;
            DPT_ResponsiveGUI.EndHorizontal();
            if (mode != maskTransformMode)
            {
                FinishMaskTransform(ui);
                maskTransformMode = mode;
                maskPivotValid = false;
                UpdateMaskTransformTools(ui);
                SceneView.RepaintAll();
            }
        }

        private void DrawMaskLevelAxisControl()
        {
            maskLevelAxis = (MaskLevelAxis)DPT_ResponsiveGUI.EnumPopup(maskLevelAxis, GUILayout.Width(46), GUILayout.Height(20));
            DPT_TooltipHelper.Set("Align selected vertices to their average world coordinate. Y levels height; X or Z aligns walls horizontally.");
        }

        private void DrawMaskTransformHandles(List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            SceneView view, DPT_Vertex3DTerrainUI ui)
        {
            if (maskTransformMode == MaskTransformMode.Select) { FinishMaskTransform(ui); return; }
            Event e = Event.current;
            if (maskTransform != null && !maskTransform.IsValid) { FinishMaskTransform(ui); return; }
            if (TryCancelMaskTransform(e, ui)) return;
            if (maskTransform != null && maskTransformView != view) return;
            if (!maskPivotValid && maskTransform == null)
            {
                if (!DPT_MaskedFaceUtility.TryGetSelectionPivot(tiles, maskedFacesByTile, out maskHandlePosition)) return;
                maskHandleRotation = Quaternion.identity;
                maskPivotValid = true;
            }
            EditorGUI.BeginChangeCheck();
            Vector3 position = maskHandlePosition;
            Quaternion rotation = maskHandleRotation;
            using (new Handles.DrawingScope(Matrix4x4.identity))
            {
                if (maskTransformMode == MaskTransformMode.Move)
                    position = Handles.PositionHandle(position, Quaternion.identity);
                else
                    rotation = Handles.RotationHandle(rotation, position);
            }
            if (EditorGUI.EndChangeCheck())
            {
                if (maskTransform == null)
                {
                    string label = maskTransformMode == MaskTransformMode.Move ? "Move Mask Selection" : "Rotate Mask Selection";
                    maskTransformUndo = DPT_UndoUtility.BeginTerrainAction(label);
                    maskTransformTiles = new(tiles);
                    maskTransform = DPT_MaskedFaceUtility.CreateFaceTransform(maskTransformTiles, maskedFacesByTile, label);
                    if (!maskTransform.HasVertices) { FinishMaskTransform(ui); return; }
                    RecordMaskUndo(ui, label);
                    DPT_UndoUtility.RecordTilesUndo(maskTransformTiles, label);
                    maskTransformView = view;
                    maskTransformControl = GUIUtility.hotControl;
                    maskStartPivot = maskHandlePosition;
                }
                maskHandlePosition = position; maskHandleRotation = rotation;
                Vector3 offset = position - maskStartPivot;
                maskTransform.Apply(p => maskStartPivot + rotation * (p - maskStartPivot) + offset, true);
                SceneView.RepaintAll();
            }
            if (maskTransform != null && (e.rawType == EventType.MouseUp || GUIUtility.hotControl == 0))
                FinishMaskTransform(ui);
        }
        public bool TryCancelMaskTransform(Event e, DPT_Vertex3DTerrainUI ui)
        {
            if (maskTransform == null || e == null || e.type != EventType.KeyDown || e.keyCode != KeyCode.Escape) return false;
            maskTransform.Apply(p => p, true);
            GUIUtility.hotControl = 0;
            FinishMaskTransform(ui);
            e.Use(); return true;
        }

        public void FinishMaskTransform(DPT_Vertex3DTerrainUI ui = null)
        {
            if (maskTransformUndo == null) return;
            var undo = maskTransformUndo;
            var transform = maskTransform;
            var tiles = maskTransformTiles;
            if (maskTransformControl != 0 && GUIUtility.hotControl == maskTransformControl) GUIUtility.hotControl = 0;
            maskTransformControl = 0;
            maskTransformUndo = null; maskTransform = null;
            maskTransformTiles = null; maskTransformView = null;
            maskPivotValid = false;
            try
            {
                if (transform != null && transform.IsValid && transform.ChangedTiles.Count > 0)
                    FinishTransformedSelection(tiles, transform.ChangedTiles, ui);
            }
            finally { undo.Dispose(); }
            SceneView.RepaintAll();
        }

        public void FinishMaskTransformIfIdle(DPT_Vertex3DTerrainUI ui)
        {
            if (maskTransform != null && (GUIUtility.hotControl == 0 || ui.isPathMode ||
                ui.ActiveGeometryMode != DPT_Vertex3DTerrainUI.GeometryToolMode.FaceMask)) FinishMaskTransform(ui);
            UpdateMaskTransformTools(ui);
        }

        private void UpdateMaskTransformTools(DPT_Vertex3DTerrainUI ui)
        {
            bool hide = ui != null && !EditorApplication.isPlayingOrWillChangePlaymode &&
                ui.ActiveGeometryMode == DPT_Vertex3DTerrainUI.GeometryToolMode.FaceMask &&
                maskTransformMode != MaskTransformMode.Select && TotalMaskedFaceCount > 0;
            if (hide && !maskHidesObjectTools)
            { maskPreviousToolsHidden = Tools.hidden; maskHidesObjectTools = true; Tools.hidden = true; }
            else if (!hide) RestoreMaskTransformTools();
        }

        public void RestoreMaskTransformTools()
        {
            if (!maskHidesObjectTools) return;
            Tools.hidden = maskPreviousToolsHidden; maskHidesObjectTools = false;
        }

        private void FinishTransformedSelection(List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            List<GameObject> changed, DPT_Vertex3DTerrainUI ui)
        {
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            bool smooth = ResolveSmoothShading(ui);
            DPT_SurfaceMeshProcessor.RebakeWorldUVs(changed, smooth, ui != null ? ui.groundLibrary : null, recordUndo: false);
            DPT_TileSeamLedger.SynchronizeSeams(tiles, smooth);
            ReapplyTerrainShading(tiles, smooth);
            foreach (var go in changed)
                if (go != null && go.TryGetComponent(out MeshFilter filter) && filter.sharedMesh != null)
                {
                    DPT_GroundBrushUtility.ClearMeshGeometryCache(filter.sharedMesh);
                    if (go.TryGetComponent(out MeshCollider collider))
                    { collider.sharedMesh = null; collider.sharedMesh = filter.sharedMesh; }
                }
            var folders = new HashSet<string>();
            foreach (var tile in changed) folders.Add(DPT_TileSeamLedger.GetTerrainFolderForTile(tile));
            foreach (string folder in folders)
                if (!string.IsNullOrEmpty(folder)) DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
            SaveMaskState();
            if (ui != null) ui.Repaint();
        }
    }
}
