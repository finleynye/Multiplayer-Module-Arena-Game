using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public partial class DPT_Vertex3DTerrainUI
    {
        [SerializeField] private float endpointSelectionRadius = 1f;
        [SerializeField] private int endpointSelectionMode;
        private readonly DPT_PathEndpointSelection.Preview[] endpointPreviews = { new(), new() };
        private int endpointStrokeGroup = -1, endpointStrokeControl;
        private bool endpointStrokeRecorded;

        private void FinishEndpointSelectionStroke(bool afterUndo = false)
        {
            if (!afterUndo && endpointStrokeGroup >= 0 && endpointStrokeRecorded)
                Undo.CollapseUndoOperations(endpointStrokeGroup);
            if (endpointStrokeControl != 0 && GUIUtility.hotControl == endpointStrokeControl) GUIUtility.hotControl = 0;
            endpointStrokeGroup = -1; endpointStrokeControl = 0; endpointStrokeRecorded = false;
        }

        private void HandleEndpointSelectionUndo()
        {
            FinishEndpointSelectionStroke(afterUndo: true);
            _pendingEndpointFacePick = -1;
            _isDraggingSplineNode = false;
            foreach (var preview in endpointPreviews) preview.Clear();
            if (isPathMode) { Repaint(); SceneView.RepaintAll(); }
        }

        private void DrawPinnedEndpointSelections()
        {
            if (!IsVolumePathMode || splineNodes.Count < 2) return;
            endpointPreviews[0].Draw(splineNodes[0], new Color(.2f, 1f, .5f, .9f));
            endpointPreviews[1].Draw(splineNodes[^1], new Color(1f, .65f, .2f, .9f));
        }
        private bool ApplyEndpointSelectionStamp(SplineNode endpoint, GameObject tile, Mesh mesh,
            Vector3 point, Vector3 normal, int face, bool remove)
        {
            if (endpoint.hasPinnedFace && endpoint.pinnedFaceTile != tile) return false;
            List<int> stamp = endpointSelectionMode == 2 ? new List<int> { face }
                : DPT_PathEndpointSelection.BrushFaces(tile, mesh, point, normal, endpointSelectionRadius, endpointSelectionMode == 1, face);
            var selected = new HashSet<int>(endpoint.GetPinnedFaceTriangles());
            int faceCount = mesh.subMeshCount > 0 ? (int)mesh.GetIndexCount(0) / 3 : 0;
            bool changed = selected.RemoveWhere(candidate => candidate < 0 || candidate >= faceCount) > 0;
            foreach (int candidate in stamp) if (candidate >= 0 && candidate < faceCount)
                changed |= remove ? selected.Remove(candidate) : selected.Add(candidate);
            if (!changed) return false;
            if (!endpointStrokeRecorded)
            {
                Undo.RegisterCompleteObjectUndo(this, "Select Endpoint Faces");
                endpointStrokeRecorded = true;
            }
            var ordered = new List<int>(selected); ordered.Sort();
            SetEndpointFaces(endpoint, tile, ordered);
            EditorUtility.SetDirty(this);
            return true;
        }

        private bool DrawEndpointSelectionSceneGUI(SceneView sceneView, int controlID)
        {
            Event e = Event.current;
            if (e.type == EventType.MouseUp && e.button == 0 && endpointStrokeControl != 0)
            {
                FinishEndpointSelectionStroke(); e.Use(); sceneView.Repaint(); return false;
            }
            if (e.type == EventType.Ignore || e.type == EventType.MouseLeaveWindow)
                FinishEndpointSelectionStroke();
            if ((e.alt || e.control || e.command) && e.type != EventType.Repaint)
            {
                if (e.alt) FinishEndpointSelectionStroke();
                return false;
            }
            if (e.type == EventType.ScrollWheel && e.shift)
            {
                endpointSelectionRadius = Mathf.Clamp(endpointSelectionRadius - e.delta.y * .1f, .01f, 200f);
                e.Use(); sceneView.Repaint(); return true;
            }
            bool input = e.type == EventType.MouseDown || e.type == EventType.MouseDrag;
            if (input && (e.button != 0 || e.type == EventType.MouseDrag && endpointStrokeControl != controlID)) return false;
            if (e.type != EventType.Repaint && e.type != EventType.MouseMove && !input) return false;
            if (e.type == EventType.MouseDown)
            {
                FinishEndpointSelectionStroke();
                Undo.IncrementCurrentGroup(); endpointStrokeGroup = Undo.GetCurrentGroup();
                endpointStrokeControl = controlID; GUIUtility.hotControl = controlID;
                _isDraggingSplineNode = false;
            }
            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            float nearest = float.MaxValue;
            GameObject picked = null; Mesh mesh = null; int face = -1;
            Vector3 point = Vector3.zero, normal = Vector3.up;
            var tiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            EnsureTargetObjectInTiles(tiles);
            foreach (var tile in tiles)
            {
                if (tile.mesh == null || tile.transform == null || !IsTileSculptable(tile.gameObject)) continue;
                if (!DPT_GroundBrushUtility.RaycastMeshWorld(ray, tile.mesh, tile.transform, out var p, out var n, out int f) || f < 0) continue;
                float distance = (p - ray.origin).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance; picked = tile.gameObject; mesh = tile.mesh; point = p; normal = n; face = f;
            }
            if (e.type == EventType.Repaint)
            {
                DrawPinnedEndpointSelections();
                Handles.color = new Color(.2f, .9f, 1f, .75f);
                for (int i = 1; i < splineNodes.Count; i++) Handles.DrawLine(splineNodes[i - 1].position, splineNodes[i].position);
                if (picked != null)
                {
                    Handles.color = e.shift ? new Color(1f, .4f, .2f) : new Color(.3f, 1f, .5f);
                    if (endpointSelectionMode == 0) Handles.DrawWireDisc(point, normal, endpointSelectionRadius);
                    else if (endpointSelectionMode == 1)
                    {
                        Vector3 tangent = Vector3.Cross(normal, Vector3.up);
                        if (tangent.sqrMagnitude < .001f) tangent = Vector3.Cross(normal, Vector3.forward);
                        tangent = tangent.normalized * endpointSelectionRadius;
                        Vector3 across = Vector3.Cross(normal.normalized, tangent);
                        Handles.DrawAAPolyLine(2f, point - tangent - across, point + tangent - across,
                            point + tangent + across, point - tangent + across, point - tangent - across);
                    }
                    else
                    {
                        var data = DPT_PathEndpointSelection.WorldGeometry(mesh, picked.transform.localToWorldMatrix);
                        if (data != null && face >= 0 && face < data.triangles.Length / 3) Handles.DrawAAPolyLine(2f, data.vertices[data.triangles[face * 3]],
                            data.vertices[data.triangles[face * 3 + 1]], data.vertices[data.triangles[face * 3 + 2]], data.vertices[data.triangles[face * 3]]);
                    }
                }
                return false;
            }
            if (!input) return false;
            bool changed = false;
            if (picked != null)
            {
                var endpoint = splineNodes[_pendingEndpointFacePick == 0 ? 0 : splineNodes.Count - 1];
                if (endpoint.hasPinnedFace && endpoint.pinnedFaceTile != picked)
                {
                    if (e.type == EventType.MouseDown)
                        Debug.LogWarning(DPT_Localization.T("Each endpoint uses one terrain object. Clear this selection to choose another object."), this);
                }
                else changed = ApplyEndpointSelectionStamp(endpoint, picked, mesh, point, normal, face, e.shift);
            }
            e.Use();
            if (changed) sceneView.Repaint();
            return changed;
        }
    }
}
