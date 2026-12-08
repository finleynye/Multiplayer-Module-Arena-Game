using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    public static partial class DPT_SurfaceGradientUtility
    {
        private struct ClusterInfo
        {
            public Vector3 color;
            public float rank;
            public int clusterIndex;
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool isDraggingSceneGradient = false;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3 sceneGradientStartPos = Vector3.zero;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3 sceneGradientEndPos = Vector3.zero;

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool _isConeVolumeActive = false;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3 _coneTopPos = Vector3.zero;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Vector3 _coneBottomPos = Vector3.down * 30f;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static float _coneTopRadius = 5.0f;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static float _coneBottomRadius = 35.0f;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static float _coneTiltAngle = 0f;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static float _coneTiltDirection = 0f;

        public static bool IsConeVolumeActive
        {
            get => DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.isConeVolumeActive : _isConeVolumeActive;
            set { if (DPT_Vertex3DTerrainUI.Instance != null) { DPT_Vertex3DTerrainUI.Instance.isConeVolumeActive = value; } _isConeVolumeActive = value; }
        }

        public static Vector3 ConeTopPos
        {
            get => DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.ConeTopPos : _coneTopPos;
            set { if (DPT_Vertex3DTerrainUI.Instance != null) { DPT_Vertex3DTerrainUI.Instance.ConeTopPos = value; } _coneTopPos = value; }
        }

        public static Vector3 ConeBottomPos
        {
            get => DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.ConeBottomPos : _coneBottomPos;
            set { if (DPT_Vertex3DTerrainUI.Instance != null) { DPT_Vertex3DTerrainUI.Instance.ConeBottomPos = value; } _coneBottomPos = value; }
        }

        public static float ConeTopRadius
        {
            get => DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.ConeTopRadius : _coneTopRadius;
            set { if (DPT_Vertex3DTerrainUI.Instance != null) { DPT_Vertex3DTerrainUI.Instance.ConeTopRadius = value; } _coneTopRadius = value; }
        }

        public static float ConeBottomRadius
        {
            get => DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.ConeBottomRadius : _coneBottomRadius;
            set { if (DPT_Vertex3DTerrainUI.Instance != null) { DPT_Vertex3DTerrainUI.Instance.ConeBottomRadius = value; } _coneBottomRadius = value; }
        }

        public static float ConeTiltAngle
        {
            get => DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.ConeTiltAngle : _coneTiltAngle;
            set { if (DPT_Vertex3DTerrainUI.Instance != null) { DPT_Vertex3DTerrainUI.Instance.ConeTiltAngle = value; } _coneTiltAngle = value; }
        }

        public static float ConeTiltDirection
        {
            get => DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.ConeTiltDirection : _coneTiltDirection;
            set { if (DPT_Vertex3DTerrainUI.Instance != null) { DPT_Vertex3DTerrainUI.Instance.ConeTiltDirection = value; } _coneTiltDirection = value; }
        }
        internal static void CancelGradientSceneInteraction()
        {
            if (isDraggingSceneGradient) GUIUtility.hotControl = 0;
            isDraggingSceneGradient = false;
        }

        public static void ClearConeGradientPreviewBackup() => RestoreGradientPreview();
        public static void RestoreConeGradientPreview() => RestoreGradientPreview();

        [InitializeOnLoadMethod]
        private static void RegisterGradientLifecycle()
        {
            EditorApplication.playModeStateChanged -= HandleGradientPlayModeChanged;
            EditorApplication.playModeStateChanged += HandleGradientPlayModeChanged;
            RegisterGradientPreviewLifecycle();
        }

        private static void HandleGradientPlayModeChanged(PlayModeStateChange change)
        {
            RestoreGradientPreview();
            CancelGradientSceneInteraction();
        }

        public static bool DrawSceneViewGradientTool(
            GameObject targetObject,
            Mesh mesh,
            int primaryGroundID,
            int secondaryGroundID,
            float sharpness,
            float strength,
            Action onRepaint, BiomeGradientRamp ramp = null, DPT_BiomeLibrary library = null,
            Action<Vector3, Vector3, bool> onLineChanged = null)
        {
            Event evt = Event.current;
            int controlID = GUIUtility.GetControlID(FocusType.Passive);
            bool modified = false;

            Ray ray = HandleUtility.GUIPointToWorldRay(evt.mousePosition);
            bool hasHit = Physics.Raycast(ray, out RaycastHit hit);

            var ui = DPT_Vertex3DTerrainUI.Instance;
            bool hasLine = onLineChanged != null && ui != null && ui.directionalGradientHasLine;
            if (hasLine && !isDraggingSceneGradient)
            {
                sceneGradientStartPos = ui.directionalGradientStart;
                sceneGradientEndPos = ui.directionalGradientEnd;
            }
            if (isDraggingSceneGradient || hasLine)
            {
                Handles.color = new Color(0.2f, 0.9f, 0.3f, 0.9f);
                Vector3 worldStart = sceneGradientStartPos;
                Handles.SphereHandleCap(0, worldStart, Quaternion.identity, 0.3f, EventType.Repaint);

                Vector3 currentWorldEnd = isDraggingSceneGradient && hasHit ? hit.point : sceneGradientEndPos;
                Vector3 worldEnd = currentWorldEnd;

                Handles.color = new Color(0.9f, 0.3f, 0.2f, 0.9f);
                Handles.SphereHandleCap(0, worldEnd, Quaternion.identity, 0.3f, EventType.Repaint);

                Handles.DrawDottedLine(worldStart, worldEnd, 4f);
                if (ramp?.stops != null)
                    foreach (BiomeRampStop stop in ramp.stops)
                    {
                        Vector3 point = Vector3.Lerp(worldStart, worldEnd, stop.position);
                        BiomePreset biome = library != null ? library.GetBiomeByID(stop.biomeID) : null;
                        Handles.Label(point, $"{(biome != null ? biome.name : "Biome " + stop.biomeID)} ({stop.position * 100f:0}%)");
                    }

                Vector3 dir = (worldEnd - worldStart).normalized;
                if (dir.sqrMagnitude > 0.001f)
                {
                    Handles.color = new Color(1f, 0.9f, 0.1f, 0.8f);
                    Handles.ConeHandleCap(0, worldEnd, Quaternion.LookRotation(dir), 0.6f, EventType.Repaint);
                }
            }

            if (evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Escape && (isDraggingSceneGradient || hasLine))
            {
                isDraggingSceneGradient = false;
                GUIUtility.hotControl = 0;
                RestoreGradientPreview();
                if (ui != null && onLineChanged != null)
                {
                    Undo.RecordObject(ui, "Place Directional Gradient");
                    ui.directionalGradientHasLine = false;
                }
                DPT_UndoUtility.ClearStrokeTracking();
                evt.Use();
                onRepaint?.Invoke();
                return false;
            }

            if (evt.type == EventType.MouseDown && evt.button == 0 && !evt.alt && hasHit)
            {
                RestoreGradientPreview();
                if (onLineChanged != null && ui != null) Undo.RecordObject(ui, "Place Directional Gradient");
                isDraggingSceneGradient = true;
                sceneGradientStartPos = hit.point;
                sceneGradientEndPos = hit.point;
                onLineChanged?.Invoke(sceneGradientStartPos, sceneGradientEndPos, false);
                GUIUtility.hotControl = controlID;
                evt.Use();
            }
            else if (evt.type == EventType.MouseDrag && isDraggingSceneGradient && GUIUtility.hotControl == controlID)
            {
                if (hasHit)
                {
                    sceneGradientEndPos = hit.point;
                }
                else
                {
                    Plane dragPlane = new(Vector3.up, sceneGradientStartPos);
                    if (dragPlane.Raycast(ray, out float enter))
                    {
                        sceneGradientEndPos = ray.GetPoint(enter);
                    }
                }
                onLineChanged?.Invoke(sceneGradientStartPos, sceneGradientEndPos, false);
                evt.Use();
                onRepaint?.Invoke();
            }
            else if (evt.type == EventType.MouseUp && isDraggingSceneGradient && GUIUtility.hotControl == controlID)
            {
                isDraggingSceneGradient = false;
                GUIUtility.hotControl = 0;

                Vector3 worldStart = sceneGradientStartPos;
                Vector3 worldEnd = sceneGradientEndPos;

                if (onLineChanged != null)
                {
                    onLineChanged(worldStart, worldEnd, true);
                }
                else if (Vector3.Distance(worldStart, worldEnd) > 0.01f)
                {
                    using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint(mesh, targetObject != null ? targetObject.transform : null);
                    const string undoLabel = "Apply Surface Gradient";
                    DPT_UndoUtility.BeginStroke();

                    List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                    if (allTiles != null)
                    {
                        _ = allTiles.RemoveAll(t => t.gameObject == null || !DPT_Vertex3DTerrainUI.IsTilePaintable(t.gameObject));
                    }

                    if (allTiles == null || allTiles.Count == 0)
                    {
                        if (targetObject != null && mesh != null && DPT_Vertex3DTerrainUI.IsTilePaintable(targetObject))
                        {
                            allTiles = new List<DPT_GroundBrushUtility.TerrainTileContext>
                            {
                                new() {
                                    gameObject = targetObject,
                                    transform = targetObject.transform,
                                    mesh = mesh
                                }
                            };
                        }
                    }

                    if (allTiles != null && allTiles.Count > 0)
                    {
                        DPT_UndoUtility.RecordTilesUndo(allTiles, undoLabel);

                        for (int i = 0; i < allTiles.Count; i++)
                        {
                            DPT_GroundBrushUtility.TerrainTileContext t = allTiles[i];
                            if (t.mesh == null)
                            {
                                continue;
                            }

                            if (ramp != null)
                                ApplyLinearGradient(t.mesh, t.transform, worldStart, worldEnd, ramp, library, sharpness, strength);
                            else ApplyLinearGradient(t.mesh, t.transform, worldStart, worldEnd, primaryGroundID, secondaryGroundID, sharpness, strength);
                            EditorUtility.SetDirty(t.mesh);
                        }

                        if (allTiles.Count > 1)
                        {
                            DPT_GroundBrushUtility.SynchronizeTileBoundaries(allTiles);
                        }

                        GameObject leadGo = targetObject != null ? targetObject : allTiles[0].gameObject;
                        string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(leadGo);
                        if (!string.IsNullOrEmpty(folder))
                        {
                            DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                        }

                        modified = true;
                    }
                }

                evt.Use();
                onRepaint?.Invoke();
            }

            return modified;
        }

        public static bool DrawSceneViewConeGradientTool(
            GameObject targetObject,
            BiomeGradientRamp ramp,
            DPT_BiomeLibrary library,
            GroundBrushSettings brushSettings,
            float edgeFalloff,
            Action onRepaint)
        {
            Event evt = Event.current;
            int controlID = GUIUtility.GetControlID(FocusType.Passive);
            bool modified = false;

            Ray ray = HandleUtility.GUIPointToWorldRay(evt.mousePosition);
            bool hasHit = Physics.Raycast(ray, out RaycastHit hit);

            if (!IsConeVolumeActive)
            {
                if (hasHit)
                {
                    Handles.color = new Color(0.35f, 0.65f, 1.0f, 0.8f);
                    Handles.DrawWireDisc(hit.point, hit.normal, ConeTopRadius);
                    Handles.Label(hit.point + (hit.normal * 0.8f), DPT_Localization.T("Click Peak to Place Cone Volume"), EditorStyles.whiteBoldLabel);
                    HandleUtility.Repaint();
                }

                if (evt.type == EventType.MouseDown && evt.button == 0 && !evt.alt && hasHit)
                {
                    DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;
                    if (ui != null)
                    {
                        Undo.RecordObject(ui, "Place Cone Volume");
                    }

                    IsConeVolumeActive = true;
                    ConeTopPos = hit.point;
                    if (brushSettings != null)
                    {
                        ConeTopRadius = brushSettings.GetSurfaceRadius();
                    }
                    ConeBottomRadius = ConeTopRadius * 3.5f;

                    float baseDrop = 30f;
                    if (targetObject != null)
                    {
                        MeshFilter mf = targetObject.GetComponent<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null)
                        {
                            float minY = targetObject.transform.TransformPoint(mf.sharedMesh.bounds.min).y;
                            baseDrop = Mathf.Max(5f, ConeTopPos.y - minY);
                        }
                    }
                    ConeBottomPos = new Vector3(ConeTopPos.x, ConeTopPos.y - baseDrop, ConeTopPos.z);

                    GUIUtility.hotControl = controlID;
                    evt.Use();
                    onRepaint?.Invoke();
                    return false;
                }
            }
            else
            {
                if (evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Escape)
                {
                    IsConeVolumeActive = false;
                    GUIUtility.hotControl = 0;
                    RestoreConeGradientPreview();
                    DPT_UndoUtility.ClearStrokeTracking();
                    evt.Use();
                    onRepaint?.Invoke();
                    return false;
                }

                if (evt.type == EventType.MouseDown && evt.button == 0 && evt.shift && hasHit)
                {
                    DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;
                    if (ui != null)
                    {
                        Undo.RecordObject(ui, "Relocate Cone Volume");
                    }

                    float currentHeight = ConeTopPos.y - ConeBottomPos.y;
                    ConeTopPos = hit.point;
                    ConeBottomPos = new Vector3(hit.point.x, hit.point.y - currentHeight, hit.point.z);
                    evt.Use();
                    onRepaint?.Invoke();
                    return false;
                }

                Vector3 axis = ConeTopPos - ConeBottomPos;
                float axisLen = axis.magnitude;
                Vector3 axisNorm = axisLen > 0.001f ? axis / axisLen : Vector3.up;

                Vector3 perp1 = Vector3.Cross(axisNorm, Vector3.up);
                if (perp1.sqrMagnitude < 0.001f)
                {
                    perp1 = Vector3.Cross(axisNorm, Vector3.right);
                }
                perp1.Normalize();
                Vector3 perp2 = Vector3.Cross(axisNorm, perp1).normalized;
                Handles.color = new Color(0.35f, 0.65f, 1.0f, 0.9f);
                Handles.DrawWireDisc(ConeTopPos, axisNorm, ConeTopRadius);
                Handles.color = new Color(0.35f, 0.65f, 1.0f, 0.6f);
                Handles.DrawWireDisc(ConeBottomPos, axisNorm, ConeBottomRadius);
                if (edgeFalloff > 0.01f)
                {
                    float baseInner = ConeBottomRadius * (1.0f - Mathf.Clamp(edgeFalloff, 0.0f, 0.95f));
                    Handles.color = new Color(0.35f, 0.85f, 1.0f, 0.3f);
                    Handles.DrawWireDisc(ConeBottomPos, axisNorm, baseInner);
                }
                Handles.color = new Color(0.35f, 0.65f, 1.0f, 0.4f);
                for (int a = 0; a < 8; a++)
                {
                    float rad = a * 45f * Mathf.Deg2Rad;
                    Vector3 dir = (perp1 * Mathf.Cos(rad)) + (perp2 * Mathf.Sin(rad));
                    Vector3 pTop = ConeTopPos + (dir * ConeTopRadius);
                    Vector3 pBot = ConeBottomPos + (dir * ConeBottomRadius);
                    Handles.DrawLine(pTop, pBot);
                }
                Quaternion tiltRot = Quaternion.AngleAxis(ConeTiltDirection, axisNorm) * Quaternion.AngleAxis(ConeTiltAngle, perp1);
                Vector3 sliceNormal = tiltRot * axisNorm;
                Vector3 labelSide = tiltRot * (-perp1);

                if (ramp != null && ramp.stops != null && ramp.stops.Count > 0)
                {
                    for (int s = 0; s < ramp.stops.Count; s++)
                    {
                        float t = ramp.stops[s].position;
                        Vector3 ringPos = Vector3.Lerp(ConeBottomPos, ConeTopPos, t);
                        float ringRad = Mathf.Lerp(ConeBottomRadius, ConeTopRadius, t);
                        Color ringCol = Color.white;
                        string bName = $"Biome {ramp.stops[s].biomeID}";
                        if (library != null)
                        {
                            BiomePreset bp = library.GetBiomeByID(ramp.stops[s].biomeID);
                            if (bp != null)
                            {
                                ringCol = bp.directBaseColor;
                                if (!string.IsNullOrEmpty(bp.name))
                                {
                                    bName = bp.name;
                                }
                            }
                        }
                        Handles.color = new Color(ringCol.r, ringCol.g, ringCol.b, 0.9f);
                        Handles.DrawWireDisc(ringPos, sliceNormal, ringRad);
                        Vector3 labelPos = ringPos + (labelSide * (ringRad + 0.5f));
                        Handles.Label(labelPos, DPT_Localization.T($" {bName} ({t * 100f:0}%)"), EditorStyles.whiteBoldLabel);
                    }
                }
                EditorGUI.BeginChangeCheck();
                Vector3 newTop = Handles.PositionHandle(ConeTopPos, Quaternion.identity);
                if (EditorGUI.EndChangeCheck())
                {
                    DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;
                    if (ui != null)
                    {
                        Undo.RecordObject(ui, "Move Cone Peak");
                    }

                    ConeTopPos = newTop;
                    onRepaint?.Invoke();
                }

                EditorGUI.BeginChangeCheck();
                Vector3 newBottom = Handles.PositionHandle(ConeBottomPos, Quaternion.identity);
                if (EditorGUI.EndChangeCheck())
                {
                    DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;
                    if (ui != null)
                    {
                        Undo.RecordObject(ui, "Move Cone Base");
                    }

                    ConeBottomPos = newBottom;
                    onRepaint?.Invoke();
                }
                Vector3 topEdge = ConeTopPos + (perp1 * ConeTopRadius);
                Handles.color = new Color(0.35f, 0.85f, 1.0f, 0.45f);
                Handles.DrawDottedLine(ConeTopPos, topEdge, 2f);

                EditorGUI.BeginChangeCheck();
                float topHSize = HandleUtility.GetHandleSize(topEdge) * 0.14f;
                Handles.color = new Color(0.35f, 0.85f, 1.0f, 0.95f);
                Vector3 newTopEdge = Handles.Slider(topEdge, perp1, topHSize, (id, pos, rotDir, size, eventType) =>
                {
                    Handles.ConeHandleCap(id, pos, Quaternion.LookRotation(perp1), size, eventType);
                }, 0.1f);
                if (EditorGUI.EndChangeCheck())
                {
                    DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;
                    if (ui != null)
                    {
                        Undo.RecordObject(ui, "Resize Cone Peak Radius");
                    }

                    ConeTopRadius = Mathf.Max(0.5f, Vector3.Dot(newTopEdge - ConeTopPos, perp1));
                    onRepaint?.Invoke();
                }

                Vector3 botEdge = ConeBottomPos + (perp1 * ConeBottomRadius);
                Handles.color = new Color(0.35f, 0.85f, 1.0f, 0.45f);
                Handles.DrawDottedLine(ConeBottomPos, botEdge, 2f);

                EditorGUI.BeginChangeCheck();
                float botHSize = HandleUtility.GetHandleSize(botEdge) * 0.14f;
                Handles.color = new Color(0.35f, 0.85f, 1.0f, 0.95f);
                Vector3 newBotEdge = Handles.Slider(botEdge, perp1, botHSize, (id, pos, rotDir, size, eventType) =>
                {
                    Handles.ConeHandleCap(id, pos, Quaternion.LookRotation(perp1), size, eventType);
                }, 0.1f);
                if (EditorGUI.EndChangeCheck())
                {
                    DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;
                    if (ui != null)
                    {
                        Undo.RecordObject(ui, "Resize Cone Base Radius");
                    }

                    ConeBottomRadius = Mathf.Max(0.5f, Vector3.Dot(newBotEdge - ConeBottomPos, perp1));
                    onRepaint?.Invoke();
                }

                Handles.Label(ConeTopPos + (axisNorm * 1.5f), DPT_Localization.T($"Peak [{ConeTopRadius:0.#}m] (Shift+Click to Relocate)"), EditorStyles.whiteBoldLabel);
                Handles.Label(ConeBottomPos - (axisNorm * 1.5f), DPT_Localization.T($"Base [{ConeBottomRadius:0.#}m]"), EditorStyles.whiteBoldLabel);
            }

            return modified;
        }
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly int[] _packIds = new int[4];
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly float[] _packWeights = new float[4];
        private static void PackBiomeSlots(int[] ids, float[] weights, int count, out byte slot0, out byte slot1, out byte slot2, out float weight0, out float weight1)
        {
            int unique = 0;
            for (int a = 0; a < count; a++)
            {
                int found = -1;
                for (int u = 0; u < unique; u++)
                {
                    if (ids[u] == ids[a])
                    {
                        found = u;
                        break;
                    }
                }

                if (found >= 0)
                {
                    weights[found] += weights[a];
                }
                else
                {
                    ids[unique] = ids[a];
                    weights[unique] = weights[a];
                    unique++;
                }
            }

            if (unique > 3)
            {
                int lightest = 0;
                for (int u = 1; u < unique; u++)
                {
                    if (weights[u] < weights[lightest])
                    {
                        lightest = u;
                    }
                }

                for (int u = lightest; u < unique - 1; u++)
                {
                    ids[u] = ids[u + 1];
                    weights[u] = weights[u + 1];
                }

                unique--;
            }

            float total = 0f;
            for (int u = 0; u < unique; u++)
            {
                total += weights[u];
            }

            if (total <= 0.00001f)
            {
                weights[0] = 1f;
                for (int u = 1; u < unique; u++)
                {
                    weights[u] = 0f;
                }

                total = 1f;
            }

            float inv = 1f / total;
            slot0 = (byte)ids[0];
            slot1 = (byte)(unique > 1 ? ids[1] : ids[0]);
            slot2 = (byte)(unique > 2 ? ids[2] : ids[0]);
            weight0 = weights[0] * inv;
            weight1 = unique > 1 ? weights[1] * inv : 0f;
        }

        private static bool EvaluateAndPaintMesh(
            Mesh mesh,
            Transform tr,
            Vector3 topPos,
            float topRadius,
            Vector3 bottomPos,
            float bottomRadius,
            BiomeGradientRamp ramp,
            DPT_BiomeLibrary library,
            float sharpness,
            bool enableSlopeFilter,
            int slopeBiomeID,
            float slopeThresholdAngle,
            float slopeSharpness,
            float edgeFalloffFraction)
        {
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint(mesh, tr);
            if (mesh == null)
            {
                return false;
            }

            Vector3 axis = topPos - bottomPos;
            float axisLength = axis.magnitude;
            if (axisLength < 0.001f)
            {
                return false;
            }

            Vector3 axisDir = axis / axisLength;

            Vector3 perp1 = Vector3.Cross(axisDir, Vector3.up);
            if (perp1.sqrMagnitude < 0.001f)
            {
                perp1 = Vector3.Cross(axisDir, Vector3.right);
            }

            perp1.Normalize();

            Quaternion tiltRot = Quaternion.AngleAxis(ConeTiltDirection, axisDir) * Quaternion.AngleAxis(ConeTiltAngle, perp1);
            Vector3 sliceNormal = tiltRot * axisDir;
            Vector3 coneCenter = (topPos + bottomPos) * 0.5f;

            _ = DPT_SurfaceVertexSharing.PrepareBrushFaces(mesh, tr, coneCenter, (axisLength * 0.5f) + Mathf.Max(topRadius, bottomRadius));
            Vector3[] verts = mesh.vertices;
            if (verts == null || verts.Length == 0)
            {
                return false;
            }

            Vector3[] normals = mesh.normals;
            int count = verts.Length;
            if (normals == null || normals.Length != count)
            {
                mesh.RecalculateNormals();
                normals = mesh.normals;
            }

            Color32[] colors = mesh.colors32;
            if (colors == null || colors.Length != count)
            {
                colors = new Color32[count];
            }

            List<Vector4> uv2List = new();
            mesh.GetUVs(2, uv2List);
            if (uv2List == null || uv2List.Count != count)
            {
                uv2List = new List<Vector4>(new Vector4[count]);
                for (int i = 0; i < count; i++)
                {
                    uv2List[i] = new Vector4(1f, -99.0f, 0f, 0f);
                }
            }

            bool tileModified = false;

            for (int i = 0; i < count; i++)
            {
                Vector3 wPos = tr != null ? tr.TransformPoint(verts[i]) : verts[i];
                float hAxis = Vector3.Dot(wPos - bottomPos, axisDir);
                float tAxis = hAxis / axisLength;
                if (tAxis is <= 0.0f or > 1.0f)
                {
                    continue;
                }

                float tAxisClamped = Mathf.Clamp01(tAxis);
                float radiusAtHeight = Mathf.Lerp(bottomRadius, topRadius, tAxisClamped);
                if (radiusAtHeight < 0.1f)
                {
                    radiusAtHeight = 0.1f;
                }

                Vector3 axisPoint = bottomPos + (axisDir * hAxis);
                float radialDist = Vector3.Distance(wPos, axisPoint);
                if (radialDist > radiusAtHeight)
                {
                    continue;
                }

                float hSlice = Vector3.Dot(wPos - coneCenter, sliceNormal);
                float tParam = 0.5f + (hSlice / axisLength);
                float tClamped = Mathf.Clamp01(tParam);

                float innerRadius = radiusAtHeight * (1.0f - Mathf.Clamp(edgeFalloffFraction, 0.0f, 0.95f));
                float radialFactor = (radialDist <= innerRadius)
                    ? 1.0f
                    : Mathf.SmoothStep(1.0f, 0.0f, (radialDist - innerRadius) / Mathf.Max(0.001f, radiusAtHeight - innerRadius));

                float influence = radialFactor;
                if (influence <= 0.001f)
                {
                    continue;
                }

                ramp.Evaluate(tClamped, sharpness, out int bA, out int bB, out float wA, out float wB);
                int bS = -1;
                float wS = 0f;
                if (enableSlopeFilter)
                {
                    Vector3 wNorm = tr != null ? tr.TransformDirection(normals[i]).normalized : normals[i];
                    float slopeAngle = Vector3.Angle(Vector3.up, wNorm);
                    if (slopeAngle > slopeThresholdAngle)
                    {
                        float slopeT = Mathf.Clamp01((slopeAngle - slopeThresholdAngle) / Mathf.Max(1f, 90f - slopeThresholdAngle)) * slopeSharpness;
                        slopeT = Mathf.Clamp01(slopeT);
                        if (slopeT > 0.01f)
                        {
                            if (bA == slopeBiomeID)
                            {
                                wA = Mathf.Lerp(wA, 1.0f, slopeT);
                                wB = 1.0f - wA;
                            }
                            else if (bB == slopeBiomeID)
                            {
                                wB = Mathf.Lerp(wB, 1.0f, slopeT);
                                wA = 1.0f - wB;
                            }
                            else
                            {
                                bS = slopeBiomeID;
                                wS = slopeT;
                                float keep = 1.0f - slopeT;
                                wA *= keep;
                                wB *= keep;
                            }
                        }
                    }
                }

                float vSharpness = Mathf.Clamp(sharpness, 0.1f, 3f);
                byte keepAlpha = colors[i].a;
                if (influence >= 0.999f)
                {
                    colors[i] = new Color32((byte)bA, (byte)bB, (byte)(bS >= 0 ? bS : bA), keepAlpha);
                    uv2List[i] = new Vector4(wA, -99.0f, vSharpness, wB);
                }
                else
                {
                    Color32 origCol = colors[i];
                    Vector4 origUV = uv2List[i];
                    float ow0 = Mathf.Clamp01(origUV.x);
                    float ow1 = Mathf.Clamp01(origUV.w);
                    float ow2 = Mathf.Clamp01(1f - ow0 - ow1);

                    int origDom = origCol.r;
                    float maxW = ow0;
                    if (ow1 > maxW) { origDom = origCol.g; maxW = ow1; }
                    if (ow2 > maxW)
                    {
                        origDom = origCol.b;
                    }

                    float targetWA = influence * wA;
                    float targetWB = influence * wB;
                    float targetWOrig = 1.0f - influence;

                    if (bS >= 0)
                    {
                        _packIds[0] = bA; _packWeights[0] = targetWA;
                        _packIds[1] = bB; _packWeights[1] = targetWB;
                        _packIds[2] = bS; _packWeights[2] = influence * wS;
                        _packIds[3] = origDom; _packWeights[3] = targetWOrig;
                        PackBiomeSlots(_packIds, _packWeights, 4, out byte s0, out byte s1, out byte s2, out float p0, out float p1);
                        colors[i] = new Color32(s0, s1, s2, keepAlpha);
                        uv2List[i] = new Vector4(p0, -99.0f, vSharpness, p1);
                    }
                    else if (bA == bB)
                    {
                        if (origDom == bA)
                        {
                            colors[i] = new Color32((byte)bA, (byte)bA, (byte)bA, keepAlpha);
                            uv2List[i] = new Vector4(1.0f, -99.0f, vSharpness, 0.0f);
                        }
                        else
                        {
                            colors[i] = new Color32((byte)origDom, (byte)bA, (byte)origDom, keepAlpha);
                            uv2List[i] = new Vector4(targetWOrig, -99.0f, vSharpness, influence);
                        }
                    }
                    else if (origDom == bA)
                    {
                        colors[i] = new Color32((byte)bA, (byte)bB, (byte)bA, keepAlpha);
                        uv2List[i] = new Vector4(targetWOrig + targetWA, -99.0f, vSharpness, targetWB);
                    }
                    else if (origDom == bB)
                    {
                        colors[i] = new Color32((byte)bA, (byte)bB, (byte)bB, keepAlpha);
                        uv2List[i] = new Vector4(targetWA, -99.0f, vSharpness, targetWOrig + targetWB);
                    }
                    else
                    {
                        colors[i] = new Color32((byte)bA, (byte)bB, (byte)origDom, keepAlpha);
                        uv2List[i] = new Vector4(targetWA, -99.0f, vSharpness, targetWB);
                    }
                }

                tileModified = true;
            }

            if (tileModified)
            {
                int[] tris = mesh.triangles;
                if (tris != null)
                {
                    for (int tri = 0; tri < tris.Length; tri += 3)
                    {
                        int i0 = tris[tri], i1 = tris[tri + 1], i2 = tris[tri + 2];
                        Color32 c0 = colors[i0], c1 = colors[i1], c2 = colors[i2];
                        if (c0.r == c1.r && c0.g == c1.g && c0.b == c1.b &&
                            c0.r == c2.r && c0.g == c2.g && c0.b == c2.b)
                        {
                            continue;
                        }

                        DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(i0, i1, i2, colors, uv2List, library);
                    }
                }

                mesh.colors32 = colors;
                mesh.SetUVs(2, uv2List);
                mesh.UploadMeshData(false);
                EditorUtility.SetDirty(mesh);
            }

            return tileModified;
        }

        public static bool ApplyConeVolumeGradient(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Vector3 topPos,
            float topRadius,
            Vector3 bottomPos,
            float bottomRadius,
            BiomeGradientRamp ramp,
            DPT_BiomeLibrary library,
            float sharpness,
            bool enableSlopeFilter,
            int slopeBiomeID,
            float slopeThresholdAngle,
            float slopeSharpness,
            float edgeFalloffFraction = 0.20f,
            bool enableDynamicTopology = false,
            float maxEdgeLength = 1.0f)
        {
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            if (tiles == null || tiles.Count == 0 || ramp == null)
            {
                return false;
            }

            RestoreConeGradientPreview();
            const string undoLabel = "Apply Cone Volume Gradient";
            DPT_UndoUtility.BeginStroke();
            DPT_UndoUtility.RecordTilesUndo(tiles, undoLabel);

            Vector3 axis = topPos - bottomPos;
            float axisLength = axis.magnitude;
            Vector3 coneCenter = (topPos + bottomPos) * 0.5f;
            float coneRadius = (axisLength * 0.5f) + Mathf.Max(topRadius, bottomRadius);

            bool anyModified = false;

            for (int t = 0; t < tiles.Count; t++)
            {
                DPT_GroundBrushUtility.TerrainTileContext tile = tiles[t];
                if (tile.mesh == null)
                {
                    continue;
                }

                bool modified = EvaluateAndPaintMesh(tile.mesh, tile.transform, topPos, topRadius, bottomPos, bottomRadius, ramp, library, sharpness, enableSlopeFilter, slopeBiomeID, slopeThresholdAngle, slopeSharpness, edgeFalloffFraction);
                if (enableDynamicTopology && maxEdgeLength > 0.05f)
                {
                    bool subdivided = DPT_SurfaceMathUtility.SubdivideBiomeBoundaryEdges(tile.mesh, coneCenter, coneRadius, maxEdgeLength, -1, tile.transform, true);
                    if (subdivided)
                    {
                        _ = EvaluateAndPaintMesh(tile.mesh, tile.transform, topPos, topRadius, bottomPos, bottomRadius, ramp, library, sharpness, enableSlopeFilter, slopeBiomeID, slopeThresholdAngle, slopeSharpness, edgeFalloffFraction);
                        modified = true;
                    }
                }

                if (modified)
                {
                    EditorUtility.SetDirty(tile.mesh);
                    anyModified = true;
                }
            }

            if (anyModified)
            {
                for (int t = 0; t < tiles.Count; t++)
                {
                    if (tiles[t].collider != null && tiles[t].mesh != null)
                    {
                        tiles[t].collider.sharedMesh = null;
                        tiles[t].collider.sharedMesh = tiles[t].mesh;
                    }
                }
            }

            if (anyModified && tiles.Count > 1)
            {
                DPT_GroundBrushUtility.SynchronizeTileBoundaries(tiles);
            }

            GameObject leadGo = tiles.Count > 0 ? tiles[0].gameObject : null;
            if (leadGo != null)
            {
                string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(leadGo);
                if (!string.IsNullOrEmpty(folder))
                {
                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                }
            }

            return anyModified;
        }

        public static bool ApplyConeVolumeGradientPreview(
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            Vector3 topPos,
            float topRadius,
            Vector3 bottomPos,
            float bottomRadius,
            BiomeGradientRamp ramp,
            DPT_BiomeLibrary library,
            float sharpness,
            bool enableSlopeFilter,
            int slopeBiomeID,
            float slopeThresholdAngle,
            float slopeSharpness,
            float edgeFalloffFraction = 0.20f)
        {
            return ApplyGradientPreview(tiles, (mesh, transform) =>
                EvaluateAndPaintMesh(mesh, transform, topPos, topRadius, bottomPos, bottomRadius,
                    ramp, library, sharpness, enableSlopeFilter, slopeBiomeID,
                    slopeThresholdAngle, slopeSharpness, edgeFalloffFraction));
        }

        public static void ApplyLinearGradient(
            Mesh mesh,
            Transform meshTransform,
            Vector3 worldStart,
            Vector3 worldEnd,
            int groundA_ID,
            int groundB_ID,
            float sharpness,
            float strength)
        {
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint(mesh, meshTransform);
            if (mesh == null)
            {
                return;
            }

            Vector3[] verts = mesh.vertices;
            if (verts == null || verts.Length == 0)
            {
                return;
            }

            Color32[] colors = mesh.colors32;
            if (colors == null || colors.Length != verts.Length)
            {
                colors = new Color32[verts.Length];
            }

            List<Vector4> uv2List = new();
            mesh.GetUVs(2, uv2List);
            if (uv2List == null || uv2List.Count != verts.Length)
            {
                uv2List = new List<Vector4>(new Vector4[verts.Length]);
            }

            Vector3 localStart = meshTransform != null ? meshTransform.InverseTransformPoint(worldStart) : worldStart;
            Vector3 localEnd = meshTransform != null ? meshTransform.InverseTransformPoint(worldEnd) : worldEnd;
            Vector3 localDir = localEnd - localStart;
            float sqrLen = localDir.sqrMagnitude;
            if (sqrLen < 0.000001f)
            {
                return;
            }

            for (int i = 0; i < verts.Length; i++)
            {
                float t = Mathf.Clamp01(Vector3.Dot(verts[i] - localStart, localDir) / sqrLen);
                if (sharpness is > 1.01f or < 0.99f)
                {
                    t = Mathf.Pow(t, Mathf.Max(0.01f, sharpness));
                }

                float wB = Mathf.Clamp01(t * strength);
                float wA = 1f - wB;

                colors[i] = new Color32((byte)groundA_ID, (byte)groundB_ID, 0, colors[i].a);
                uv2List[i] = new Vector4(wA, -99.0f, 0.0f, wB);
            }

            mesh.colors32 = colors;
            mesh.SetUVs(2, uv2List);
            mesh.UploadMeshData(false);
            EditorUtility.SetDirty(mesh);
        }

        public static void ApplyLinearGradient(
            Mesh mesh,
            Vector3 startLocalPos,
            Vector3 endLocalPos,
            int groundA_ID,
            int groundB_ID,
            float sharpness,
            float strength)
        {
            ApplyLinearGradient(mesh, null, startLocalPos, endLocalPos, groundA_ID, groundB_ID, sharpness, strength);
        }

        public static bool TryGetTerrainHeightRange(
            IList<DPT_GroundBrushUtility.TerrainTileContext> tiles, out float minY, out float maxY)
        {
            minY = float.PositiveInfinity;
            maxY = float.NegativeInfinity;
            if (tiles == null) return false;
            foreach (var tile in tiles)
            {
                if (tile.mesh == null || tile.transform == null) continue;
                foreach (Vector3 vertex in tile.mesh.vertices)
                {
                    float y = tile.transform.TransformPoint(vertex).y;
                    minY = Mathf.Min(minY, y);
                    maxY = Mathf.Max(maxY, y);
                }
            }
            return !float.IsInfinity(minY) && !float.IsInfinity(maxY);
        }

        public static void ApplyHeightGradient(
            Mesh mesh, Transform meshTransform, float minY, float maxY,
            BiomeGradientRamp ramp, DPT_BiomeLibrary library, float sharpness)
        {
            if (maxY < minY) return;
            ApplyBiomeRamp(mesh, meshTransform, ramp, library, sharpness, 1f,
                (vertex, normal) => maxY - minY > 0.00001f ? Mathf.InverseLerp(minY, maxY,
                    meshTransform != null ? meshTransform.TransformPoint(vertex).y : vertex.y) : 0f);
        }

        public static void ApplyLinearGradient(Mesh mesh, Transform meshTransform,
            Vector3 worldStart, Vector3 worldEnd, BiomeGradientRamp ramp,
            DPT_BiomeLibrary library, float sharpness, float strength)
        {
            Vector3 direction = worldEnd - worldStart;
            if (direction.sqrMagnitude < 0.000001f) return;
            ApplyBiomeRamp(mesh, meshTransform, ramp, library, sharpness, strength,
                (vertex, normal) => Mathf.Clamp01(Vector3.Dot(
                    (meshTransform != null ? meshTransform.TransformPoint(vertex) : vertex) - worldStart,
                    direction) / direction.sqrMagnitude));
        }

        public static void ApplySlopeGradient(Mesh mesh, Transform meshTransform,
            BiomeGradientRamp ramp, DPT_BiomeLibrary library, float sharpness)
        {
            Matrix4x4 normalMatrix = meshTransform != null ? meshTransform.worldToLocalMatrix.transpose : Matrix4x4.identity;
            ApplyBiomeRamp(mesh, meshTransform, ramp, library, sharpness, 1f,
                (vertex, normal) => Mathf.Clamp01(Vector3.Angle(Vector3.up,
                    normalMatrix.MultiplyVector(normal).normalized) / 90f));
        }

        private static void ApplyBiomeRamp(Mesh mesh, Transform meshTransform,
            BiomeGradientRamp ramp, DPT_BiomeLibrary library, float sharpness, float strength,
            Func<Vector3, Vector3, float> position)
        {
            strength = Mathf.Clamp01(strength);
            if (mesh == null || !mesh.isReadable || ramp?.stops == null || ramp.stops.Count == 0 || strength <= 0f) return;
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint(mesh, meshTransform);
            _ = DPT_SurfaceVertexSharing.PrepareFaces(mesh, meshTransform);
            Vector3[] vertices = mesh.vertices;
            if (vertices.Length == 0) return;
            Vector3[] normals = mesh.normals;
            if (normals.Length != vertices.Length) { mesh.RecalculateNormals(); normals = mesh.normals; }
            Color32[] colors = mesh.colors32;
            if (colors.Length != vertices.Length) colors = new Color32[vertices.Length];
            List<Vector4> weights = new();
            mesh.GetUVs(2, weights);
            if (weights.Count != vertices.Length)
                for (int i = weights.Count; i < vertices.Length; i++) weights.Add(new Vector4(1f, -99f, 0f, 0f));
            var blended = new Dictionary<int, float>(5);
            var ordered = new List<KeyValuePair<int, float>>(5);
            void Add(int id, float weight)
            {
                if (weight <= 0.00001f) return;
                blended[id] = blended.GetValueOrDefault(id) + weight;
            }
            for (int i = 0; i < vertices.Length; i++)
            {
                ramp.Evaluate(position(vertices[i], normals[i]), sharpness, out int a, out int b, out float wa, out float wb);
                if (strength >= 1f)
                {
                    colors[i] = new Color32((byte)a, (byte)b, (byte)a, colors[i].a);
                    weights[i] = new Vector4(wa, -99f, Mathf.Clamp(sharpness, 0.1f, 3f), wb);
                    continue;
                }
                blended.Clear();
                Color32 old = colors[i]; Vector4 u = weights[i];
                Add(old.r, Mathf.Clamp01(u.x) * (1f - strength));
                Add(old.g, Mathf.Clamp01(u.w) * (1f - strength));
                Add(old.b, Mathf.Clamp01(1f - u.x - u.w) * (1f - strength));
                Add(a, wa * strength); Add(b, wb * strength);
                ordered.Clear(); ordered.AddRange(blended);
                ordered.Sort((x, y) => { int order = y.Value.CompareTo(x.Value); return order != 0 ? order : x.Key.CompareTo(y.Key); });
                int count = Mathf.Min(3, ordered.Count);
                float sum = 0f; for (int j = 0; j < count; j++) sum += ordered[j].Value;
                int id0 = count > 0 ? ordered[0].Key : a;
                int id1 = count > 1 ? ordered[1].Key : id0;
                int id2 = count > 2 ? ordered[2].Key : id0;
                colors[i] = new Color32((byte)id0, (byte)id1, (byte)id2, old.a);
                weights[i] = new Vector4(count > 0 ? ordered[0].Value / sum : 1f, -99f,
                    Mathf.Clamp(sharpness, 0.1f, 3f), count > 1 ? ordered[1].Value / sum : 0f);
            }
            int[] triangles = mesh.triangles;
            for (int t = 0; t < triangles.Length; t += 3)
                DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(
                    triangles[t], triangles[t + 1], triangles[t + 2], colors, weights, library);
            mesh.colors32 = colors;
            mesh.SetUVs(2, weights);
            editingMaskPaint.Dispose();
            _ = DPT_SurfaceVertexSharing.CompactMesh(mesh, meshTransform);
            mesh.UploadMeshData(false);
            EditorUtility.SetDirty(mesh);
            DPT_ScatterRenderer.NotifyMeshChanged(mesh);
        }

        public static void ApplyHeightGradient(
            Mesh mesh,
            Transform meshTransform,
            float globalMinY,
            float globalMaxY,
            int groundA_ID,
            int groundB_ID,
            float sharpness,
            float strength)
        {
            if (mesh == null)
            {
                return;
            }

            Vector3 worldStart = new(0f, globalMinY, 0f);
            Vector3 worldEnd = new(0f, globalMaxY, 0f);
            ApplyLinearGradient(mesh, meshTransform, worldStart, worldEnd, groundA_ID, groundB_ID, sharpness, strength);
        }

        public static void ApplyHeightGradient(
            Mesh mesh,
            int groundA_ID,
            int groundB_ID,
            float sharpness,
            float strength)
        {
            if (mesh == null)
            {
                return;
            }

            Bounds bounds = mesh.bounds;
            Vector3 start = new(bounds.center.x, bounds.min.y, bounds.center.z);
            Vector3 end = new(bounds.center.x, bounds.max.y, bounds.center.z);

            ApplyLinearGradient(mesh, null, start, end, groundA_ID, groundB_ID, sharpness, strength);
        }

        public static void ApplySlopeGradient(
            Mesh mesh,
            Transform meshTransform,
            int flatGroundID,
            int steepGroundID,
            float slopeAngleThreshold,
            float sharpness)
        {
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint(mesh, meshTransform);
            if (mesh == null)
            {
                return;
            }

            Vector3[] normals = mesh.normals;
            Color32[] colors = mesh.colors32;
            int count = mesh.vertexCount;
            if (count == 0)
            {
                return;
            }

            if (normals == null || normals.Length != count)
            {
                mesh.RecalculateNormals();
                normals = mesh.normals;
            }

            if (colors == null || colors.Length != count)
            {
                colors = new Color32[count];
            }

            List<Vector4> uv2List = new();
            mesh.GetUVs(2, uv2List);
            if (uv2List == null || uv2List.Count != count)
            {
                uv2List = new List<Vector4>(new Vector4[count]);
            }

            for (int i = 0; i < count; i++)
            {
                Vector3 n = normals[i];
                Vector3 worldNormal = meshTransform != null ? meshTransform.TransformDirection(n).normalized : n;
                float angle = Vector3.Angle(Vector3.up, worldNormal);
                float t = Mathf.Clamp01((angle - slopeAngleThreshold) / Mathf.Max(1f, 90f - slopeAngleThreshold)) * sharpness;

                float wB = Mathf.Clamp01(t);
                float wA = 1f - wB;

                colors[i] = new Color32((byte)flatGroundID, (byte)steepGroundID, 0, colors[i].a);
                uv2List[i] = new Vector4(wA, -99.0f, 0.0f, wB);
            }

            mesh.colors32 = colors;
            mesh.SetUVs(2, uv2List);
            mesh.UploadMeshData(false);
            EditorUtility.SetDirty(mesh);
        }

        public static void ApplySlopeGradient(
            Mesh mesh,
            int flatGroundID,
            int steepGroundID,
            float slopeAngleThreshold,
            float sharpness)
        {
            ApplySlopeGradient(mesh, null, flatGroundID, steepGroundID, slopeAngleThreshold, sharpness);
        }

        public static void ApplySlopeGradientLocal(
            Mesh mesh,
            Transform meshTransform,
            Vector3 worldBrushCenter,
            float brushRadius,
            int flatGroundID,
            int steepGroundID,
            float slopeAngleThreshold,
            float sharpness,
            float opacity = 1.0f)
        {
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint(mesh, meshTransform);
            if (mesh == null)
            {
                return;
            }

            _ = DPT_SurfaceVertexSharing.PrepareBrushFaces(mesh, meshTransform, worldBrushCenter, brushRadius);
            Vector3[] verts = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Color32[] colors = mesh.colors32;
            int count = mesh.vertexCount;
            if (count == 0 || verts == null)
            {
                return;
            }

            if (normals == null || normals.Length != count)
            {
                mesh.RecalculateNormals();
                normals = mesh.normals;
            }

            if (colors == null || colors.Length != count)
            {
                colors = new Color32[count];
            }

            List<Vector4> uv2List = new();
            mesh.GetUVs(2, uv2List);
            if (uv2List == null || uv2List.Count != count)
            {
                uv2List = new List<Vector4>(new Vector4[count]);
            }

            float radSqr = brushRadius * brushRadius;
            bool anyChanged = false;

            for (int i = 0; i < count; i++)
            {
                Vector3 wPos = meshTransform != null ? meshTransform.TransformPoint(verts[i]) : verts[i];
                float dSqr = (wPos - worldBrushCenter).sqrMagnitude;
                if (dSqr > radSqr)
                {
                    continue;
                }

                float dist = Mathf.Sqrt(dSqr);
                float falloff = Mathf.SmoothStep(1.0f, 0.0f, dist / brushRadius) * opacity;
                if (falloff <= 0.001f)
                {
                    continue;
                }

                Vector3 n = normals[i];
                Vector3 worldNormal = meshTransform != null ? meshTransform.TransformDirection(n).normalized : n;
                float angle = Vector3.Angle(Vector3.up, worldNormal);
                float t = Mathf.Clamp01((angle - slopeAngleThreshold) / Mathf.Max(1f, 90f - slopeAngleThreshold)) * sharpness;

                float targetWB = Mathf.Clamp01(t);
                float targetWA = 1f - targetWB;

                Vector4 prevUV2 = uv2List[i];
                float curWA = prevUV2.x;
                float curWB = prevUV2.w;

                colors[i] = new Color32((byte)flatGroundID, (byte)steepGroundID, 0, colors[i].a);
                uv2List[i] = new Vector4(Mathf.Lerp(curWA, targetWA, falloff), -99.0f, 0.0f, Mathf.Lerp(curWB, targetWB, falloff));
                anyChanged = true;
            }

            if (anyChanged)
            {
                int[] triangles = mesh.triangles;
                DPT_BiomeLibrary library = DPT_Vertex3DTerrainUI.Instance != null ? DPT_Vertex3DTerrainUI.Instance.groundLibrary : null;
                for (int t = 0; t < triangles.Length; t += 3)
                {
                    int a = triangles[t], b = triangles[t + 1], c = triangles[t + 2];
                    Color32 ca = colors[a], cb = colors[b], cc = colors[c];
                    if (ca.r == cb.r && ca.g == cb.g && ca.b == cb.b && ca.r == cc.r && ca.g == cc.g && ca.b == cc.b)
                    {
                        continue;
                    }

                    DPT_GroundBrushUtility.HarmonizeTriangleBiomeSlots(a, b, c, colors, uv2List, library);
                }
                mesh.colors32 = colors;
                mesh.SetUVs(2, uv2List);
                mesh.UploadMeshData(false);
                EditorUtility.SetDirty(mesh);
            }
        }

        public static void ApplySlopeGradientLocalMultiTile(
            Vector3 worldBrushCenter,
            float brushRadius,
            List<DPT_GroundBrushUtility.TerrainTileContext> tiles,
            int flatGroundID,
            int steepGroundID,
            float slopeAngleThreshold,
            float sharpness,
            float opacity = 1.0f)
        {
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            if (tiles == null)
            {
                return;
            }

            for (int i = 0; i < tiles.Count; i++)
            {
                DPT_GroundBrushUtility.TerrainTileContext t = tiles[i];
                if (t.mesh != null && t.gameObject != null && DPT_Vertex3DTerrainUI.IsTilePaintable(t.gameObject))
                {
                    DPT_UndoUtility.RecordTileUndo(t.mesh, "Gradient Surface Brush", t.gameObject);
                    ApplySlopeGradientLocal(t.mesh, t.transform, worldBrushCenter, brushRadius, flatGroundID, steepGroundID, slopeAngleThreshold, sharpness, opacity);
                }
            }
        }

        private static Vector2 UnpackNormalXY(Color c)
        {
            return c.r > 0.85f && Mathf.Abs(c.a - 0.5f) > 0.05f
                ? new Vector2((c.a * 2f) - 1f, (c.g * 2f) - 1f)
                : new Vector2((c.r * 2f) - 1f, (c.g * 2f) - 1f);
        }

        private static float[] ComputeNormalRelief(Color[] normalPixels, int width, int height)
        {
            if (normalPixels == null || normalPixels.Length != width * height)
            {
                return null;
            }

            float[] div = new float[width * height];
            float[] relief = new float[width * height];

            for (int y = 0; y < height; y++)
            {
                int y0 = Mathf.Max(0, y - 1);
                int y1 = Mathf.Min(height - 1, y + 1);

                for (int x = 0; x < width; x++)
                {
                    int x0 = Mathf.Max(0, x - 1);
                    int x1 = Mathf.Min(width - 1, x + 1);

                    Vector2 nX0 = UnpackNormalXY(normalPixels[(y * width) + x0]);
                    Vector2 nX1 = UnpackNormalXY(normalPixels[(y * width) + x1]);
                    Vector2 nY0 = UnpackNormalXY(normalPixels[(y0 * width) + x]);
                    Vector2 nY1 = UnpackNormalXY(normalPixels[(y1 * width) + x]);

                    float dX = (nX1.x - nX0.x) / Mathf.Max(1, x1 - x0);
                    float dY = (nY1.y - nY0.y) / Mathf.Max(1, y1 - y0);

                    div[(y * width) + x] = dX + dY;
                }
            }

            float[] temp = new float[width * height];
            int radius = 5;
            float invKernel = 1f / ((radius * 2) + 1);

            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                float sum = 0f;
                for (int k = -radius; k <= radius; k++)
                {
                    sum += div[row + Mathf.Clamp(k, 0, width - 1)];
                }

                for (int x = 0; x < width; x++)
                {
                    temp[row + x] = sum * invKernel;
                    int left = Mathf.Clamp(x - radius, 0, width - 1);
                    int right = Mathf.Clamp(x + radius + 1, 0, width - 1);
                    sum += div[row + right] - div[row + left];
                }
            }

            for (int x = 0; x < width; x++)
            {
                float sum = 0f;
                for (int k = -radius; k <= radius; k++)
                {
                    sum += temp[(Mathf.Clamp(k, 0, height - 1) * width) + x];
                }

                for (int y = 0; y < height; y++)
                {
                    relief[(y * width) + x] = sum * invKernel;
                    int top = Mathf.Clamp(y - radius, 0, height - 1);
                    int bottom = Mathf.Clamp(y + radius + 1, 0, height - 1);
                    sum += temp[(bottom * width) + x] - temp[(top * width) + x];
                }
            }

            float minR = float.MaxValue;
            float maxR = float.MinValue;
            for (int i = 0; i < relief.Length; i++)
            {
                if (relief[i] < minR)
                {
                    minR = relief[i];
                }

                if (relief[i] > maxR)
                {
                    maxR = relief[i];
                }
            }
            float range = Mathf.Max(1e-5f, maxR - minR);
            for (int i = 0; i < relief.Length; i++)
            {
                relief[i] = (relief[i] - minR) / range;
            }

            return relief;
        }

        private static Vector3 ComputeRepresentativeColor(List<Color> pixels)
        {
            if (pixels == null || pixels.Count == 0)
            {
                return Vector3.zero;
            }

            int count = pixels.Count;
            if (count == 1)
            {
                return new Vector3(pixels[0].r, pixels[0].g, pixels[0].b);
            }

            double sumR = 0, sumG = 0, sumB = 0;
            for (int i = 0; i < count; i++)
            {
                sumR += pixels[i].r;
                sumG += pixels[i].g;
                sumB += pixels[i].b;
            }
            Vector3 mean = new((float)(sumR / count), (float)(sumG / count), (float)(sumB / count));

            float[] distances = new float[count];
            int[] indices = new int[count];
            for (int i = 0; i < count; i++)
            {
                Vector3 p = new(pixels[i].r, pixels[i].g, pixels[i].b);
                distances[i] = ColorDistance(p, mean);
                indices[i] = i;
            }

            Array.Sort(indices, (a, b) => distances[a].CompareTo(distances[b]));

            int keepCount = Mathf.Max(1, Mathf.FloorToInt(count * 0.70f));
            double coreR = 0, coreG = 0, coreB = 0;
            for (int i = 0; i < keepCount; i++)
            {
                Color c = pixels[indices[i]];
                coreR += c.r;
                coreG += c.g;
                coreB += c.b;
            }

            return new Vector3(
                (float)(coreR / keepCount),
                (float)(coreG / keepCount),
                (float)(coreB / keepCount));
        }

        private static ClusterInfo[] BuildHeightClusters(
            float[] heights,
            Color[] srcPixels,
            int k)
        {
            int n = heights.Length;
            k = Mathf.Min(k, n);

            if (k <= 0)
            {
                return Array.Empty<ClusterInfo>();
            }

            int[] order = new int[n];

            for (int i = 0; i < n; i++)
            {
                order[i] = i;
            }

            Array.Sort(
                order,
                (a, b) => heights[a].CompareTo(heights[b]));

            float[] centroids = new float[k];

            for (int c = 0; c < k; c++)
            {
                int idx = Mathf.Clamp(
                    Mathf.FloorToInt((c + 0.5f) / k * n),
                    0,
                    n - 1);

                centroids[c] = heights[order[idx]];
            }

            int[] assignment = new int[n];

            for (int iter = 0; iter < 25; iter++)
            {
                bool changed = false;

                for (int i = 0; i < n; i++)
                {
                    int best = 0;

                    float bestDist =
                        Mathf.Abs(heights[i] - centroids[0]);

                    for (int c = 1; c < k; c++)
                    {
                        float d =
                            Mathf.Abs(heights[i] - centroids[c]);

                        if (d < bestDist)
                        {
                            bestDist = d;
                            best = c;
                        }
                    }

                    if (assignment[i] != best)
                    {
                        assignment[i] = best;
                        changed = true;
                    }
                }

                double[] sumH = new double[k];
                int[] countH = new int[k];

                for (int i = 0; i < n; i++)
                {
                    int cluster = assignment[i];

                    sumH[cluster] += heights[i];
                    countH[cluster]++;
                }

                for (int c = 0; c < k; c++)
                {
                    if (countH[c] > 0)
                    {
                        centroids[c] =
                            (float)(sumH[c] / countH[c]);
                    }
                }

                if (!changed)
                {
                    break;
                }
            }

            List<Color>[] clusterPixels =
                new List<Color>[k];

            for (int c = 0; c < k; c++)
            {
                clusterPixels[c] = new List<Color>();
            }

            for (int i = 0; i < n; i++)
            {
                clusterPixels[assignment[i]].Add(srcPixels[i]);
            }

            List<ClusterInfo> result = new();

            for (int c = 0; c < k; c++)
            {
                if (clusterPixels[c].Count == 0)
                {
                    continue;
                }

                Vector3 representative =
                    ComputeRepresentativeColor(clusterPixels[c]);

                result.Add(new ClusterInfo
                {
                    color = representative,
                    rank = centroids[c],
                    clusterIndex = c
                });
            }

            result.Sort((a, b) => a.rank.CompareTo(b.rank));

            if (result.Count < 3)
            {
                return result.ToArray();
            }

            float[] jumps =
                new float[result.Count - 1];

            int transitionIndex = -1;
            float largestJump = 0f;

            for (int i = 1; i < result.Count; i++)
            {
                float jump = ColorDistance(
                    result[i - 1].color,
                    result[i].color);

                jumps[i - 1] = jump;

                if (jump > largestJump)
                {
                    largestJump = jump;
                    transitionIndex = i;
                }
            }

            bool hasMaterialTransition =
                IsStrongMaterialTransition(
                    jumps,
                    transitionIndex - 1,
                    out float transitionScore);

            if (!hasMaterialTransition)
            {
                return result.ToArray();
            }
            List<Color> baseMaterialPixels = new();
            List<Color> accentMaterialPixels = new();

            for (int i = 0; i < transitionIndex; i++)
            {
                int sourceCluster = result[i].clusterIndex;
                baseMaterialPixels.AddRange(clusterPixels[sourceCluster]);
            }

            for (int i = transitionIndex; i < result.Count; i++)
            {
                int sourceCluster = result[i].clusterIndex;
                accentMaterialPixels.AddRange(clusterPixels[sourceCluster]);
            }

            if (baseMaterialPixels.Count == 0 ||
                accentMaterialPixels.Count == 0)
            {
                return result.ToArray();
            }

            Vector3 baseReference =
                ComputeRepresentativeColor(baseMaterialPixels);

            Vector3 accentReference =
                ComputeRepresentativeColor(accentMaterialPixels);
            for (int i = 0; i < result.Count; i++)
            {
                int sourceCluster = result[i].clusterIndex;
                List<Color> pixels = clusterPixels[sourceCluster];
                if (pixels.Count == 0)
                {
                    continue;
                }

                int baseVotes = 0;
                int accentVotes = 0;
                for (int p = 0; p < pixels.Count; p++)
                {
                    Vector3 col = new(pixels[p].r, pixels[p].g, pixels[p].b);
                    if (ColorDistance(col, baseReference) <= ColorDistance(col, accentReference))
                    {
                        baseVotes++;
                    }
                    else
                    {
                        accentVotes++;
                    }
                }
                bool isAccentCluster = accentVotes > baseVotes;

                List<Color> filtered = new();
                foreach (Color pixel in pixels)
                {
                    Vector3 pixelColor = new(pixel.r, pixel.g, pixel.b);
                    float distanceToBase = ColorDistance(pixelColor, baseReference);
                    float distanceToAccent = ColorDistance(pixelColor, accentReference);

                    if (!isAccentCluster)
                    {
                        if (distanceToBase <= distanceToAccent * 1.15f)
                        {
                            filtered.Add(pixel);
                        }
                    }
                    else
                    {
                        if (distanceToAccent <= distanceToBase * 1.15f)
                        {
                            filtered.Add(pixel);
                        }
                    }
                }

                if (filtered.Count > 10)
                {
                    ClusterInfo info = result[i];
                    info.color = ComputeRepresentativeColor(filtered);
                    result[i] = info;
                }
            }

            return result.ToArray();
        }

        private static Color[] SampleTexturePixelsReadable(Texture2D tex, int width, int height)
        {
            return DPT_SurfaceTextureUtility.SampleTextureReadable(tex, width, height);
        }

        private static string GetGeneratedDetailPath(
            BiomePreset ground,
            string saveDir,
            string safeName)
        {
            string normalizedSaveDir =
                string.IsNullOrWhiteSpace(saveDir)
                    ? "Assets/DPTGames/Vertex_3D_Terrain/System_Files/Generated"
                    : saveDir.Replace('\\', '/').TrimEnd('/');

            string idPrefix =
                $"Biome_{ground.id:D2}_";
            if (ground.detailTexture != null)
            {
                string existingPath =
                    AssetDatabase.GetAssetPath(
                        ground.detailTexture);

                if (!string.IsNullOrEmpty(existingPath))
                {
                    existingPath =
                        existingPath.Replace('\\', '/');

                    string existingFileName =
                        Path.GetFileName(
                            existingPath);

                    bool isThisBiomeGeneratedDetail =
                        existingPath.StartsWith(
                            normalizedSaveDir + "/",
                            StringComparison.OrdinalIgnoreCase) &&
                        existingFileName.StartsWith(
                            "Biome_",
                            StringComparison.OrdinalIgnoreCase) &&
                        existingFileName.EndsWith(
                            "_Detail.png",
                            StringComparison.OrdinalIgnoreCase);

                    bool sharedByAnotherBiome = false;
                    foreach (DPT_BiomeLibrary library in Resources.FindObjectsOfTypeAll<DPT_BiomeLibrary>())
                    {
                        foreach (BiomePreset other in library.terrainBiomes)
                        {
                            if (!ReferenceEquals(other, ground) && other.detailTexture == ground.detailTexture)
                            { sharedByAnotherBiome = true; break; }
                        }
                        if (sharedByAnotherBiome)
                        {
                            break;
                        }
                    }
                    if (isThisBiomeGeneratedDetail && !sharedByAnotherBiome)
                    {
                        return existingPath;
                    }
                }
            }

            static bool PathIsOccupied(string path)
            {
                return File.Exists(path) ||
                    AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) != null;
            }

            string preferredPath =
                $"{normalizedSaveDir}/{idPrefix}{safeName}_Detail.png";
            if (!PathIsOccupied(preferredPath))
            {
                return preferredPath;
            }

            for (int suffix = 2; suffix < 10000; suffix++)
            {
                string candidate =
                    $"{normalizedSaveDir}/{idPrefix}{safeName}_{suffix}_Detail.png";

                if (!PathIsOccupied(candidate))
                {
                    return candidate;
                }
            }

            return
                $"{normalizedSaveDir}/{idPrefix}{safeName}_{Guid.NewGuid():N}_Detail.png";
        }
        public static bool ExtractGradientAndHeightmap(
            Texture2D sourceRGB,
            BiomePreset ground,
            bool useFixedMode,
            string saveDir = "Assets/DPTGames/Vertex_3D_Terrain/System_Files/Generated")
        {
            return ExtractGradientAndHeightmap(sourceRGB, ground, saveDir, useFixedMode);
        }

        public static bool ExtractGradientAndHeightmap(
            Texture2D sourceRGB,
            BiomePreset ground,
            string saveDir = "Assets/DPTGames/Vertex_3D_Terrain/System_Files/Generated",
            bool useFixedMode = false)
        {
            if (sourceRGB == null || ground == null)
            {
                return false;
            }

            int width =
                Mathf.Min(
                    512,
                    sourceRGB.width);

            int height =
                Mathf.Min(
                    512,
                    sourceRGB.height);

            int totalPixels =
                width * height;

            Color[] srcPixels =
                SampleTexturePixelsReadable(
                    sourceRGB,
                    width,
                    height);

            if (srcPixels == null ||
                srcPixels.Length != totalPixels)
            {
                return false;
            }

            string safeName =
                string.IsNullOrWhiteSpace(ground.name)
                    ? "Biome"
                    : ground.name
                        .Replace(" ", "_")
                        .Replace("/", "_")
                        .Replace("\\", "_");

            foreach (char invalidChar in Path.GetInvalidFileNameChars())
            {
                safeName =
                    safeName.Replace(
                        invalidChar,
                        '_');
            }

            string filePath =
                GetGeneratedDetailPath(
                    ground,
                    saveDir,
                    safeName);
            bool usePackedHeight = ground.pbrInputMode == PBRTextureInputMode.PackedTexture &&
                ground.packedMapping == PackedChannelMapping.StandardUnity_MRAOHeight &&
                ground.packedPBRMap != null && ground.parallaxDepthScale > 0f;
            Texture2D heightSource = ground.sourceHeightTexture;
            if (heightSource == null && ground.detailTexture != null && ground.detailTexture != sourceRGB)
            {
                string detailPath = AssetDatabase.GetAssetPath(ground.detailTexture).Replace('\\', '/');
                bool generated = Path.GetFileName(detailPath).StartsWith("Biome_", StringComparison.OrdinalIgnoreCase) &&
                    detailPath.EndsWith("_Detail.png", StringComparison.OrdinalIgnoreCase);
                if (!generated)
                {
                    heightSource = ground.detailTexture;
                }
            }
            Color[] sourceHeightPixels = !usePackedHeight && heightSource != null && ground.parallaxDepthScale > 0f
                ? SampleTexturePixelsReadable(heightSource, width, height) : null;
            if (!usePackedHeight && heightSource != null)
            {
                ground.sourceHeightTexture = heightSource;
            }

            Color[] normalPixels =
                ground.normalMap != null && ground.normalStrength > 0f
                    ? SampleTexturePixelsReadable(
                        ground.normalMap,
                        width,
                        height)
                    : null;

            float[] normalRelief =
                ComputeNormalRelief(
                    normalPixels,
                    width,
                    height);

            float[] normalSlope = null;

            if (normalPixels != null &&
                normalPixels.Length == totalPixels)
            {
                normalSlope =
                    new float[totalPixels];

                for (int i = 0;
                     i < totalPixels;
                     i++)
                {
                    Vector2 xy =
                        UnpackNormalXY(
                            normalPixels[i]);

                    normalSlope[i] =
                        Mathf.Clamp01(
                            xy.magnitude);
                }
            }

            Color[] packedPixels =
                ground.pbrInputMode ==
                    PBRTextureInputMode.PackedTexture &&
                ground.packedPBRMap != null
                    ? SampleTexturePixelsReadable(
                        ground.packedPBRMap,
                        width,
                        height)
                    : null;

            Color[] aoPixels =
                ground.occlusionMap != null && ground.ambientOcclusion > 0f
                    ? SampleTexturePixelsReadable(
                        ground.occlusionMap,
                        width,
                        height)
                    : null;

            Color[] smoothPixels =
                ground.pbrInputMode ==
                    PBRTextureInputMode.SeparateTextures &&
                ground.smoothnessMap != null && ground.roughness < 1f
                    ? SampleTexturePixelsReadable(
                        ground.smoothnessMap,
                        width,
                        height)
                    : null;

            Color[] metallicPixels =
                ground.pbrInputMode ==
                    PBRTextureInputMode.SeparateTextures &&
                ground.metallicMap != null && ground.metallic > 0f
                    ? SampleTexturePixelsReadable(
                        ground.metallicMap,
                        width,
                        height)
                    : null;

            Color[] emissivePixels =
                ground.emissiveMaskMap != null && ground.emissiveIntensity > 0f
                    ? SampleTexturePixelsReadable(
                        ground.emissiveMaskMap,
                        width,
                        height)
                    : null;

            float[] ao =
                (aoPixels != null ||
                 packedPixels != null)
                    ? new float[totalPixels]
                    : null;

            float[] smoothness =
                (smoothPixels != null ||
                 packedPixels != null)
                    ? new float[totalPixels]
                    : null;

            float[] metallic =
                (metallicPixels != null ||
                 packedPixels != null)
                    ? new float[totalPixels]
                    : null;

            float[] emissive =
                emissivePixels != null
                    ? new float[totalPixels]
                    : null;

            for (int i = 0;
                 i < totalPixels;
                 i++)
            {
                if (packedPixels != null)
                {
                    Color p =
                        packedPixels[i];

                    float packedAo =
                        p.g;

                    float packedSmooth =
                        p.a;

                    float packedMetal =
                        p.r;

                    switch (ground.packedMapping)
                    {
                        case PackedChannelMapping.StandardUnity_MRAO:
                        case PackedChannelMapping.StandardUnity_MRAOHeight:
                            packedMetal = p.r;
                            packedAo = p.g;
                            packedSmooth = p.a;
                            break;

                        case PackedChannelMapping.StandardUnity_MRAR:
                            packedMetal = p.r;
                            packedAo = p.g;
                            packedSmooth = 1f - p.a;
                            break;

                        case PackedChannelMapping.Unreal_ORM:
                            packedAo = p.r;
                            packedSmooth = 1f - p.g;
                            packedMetal = p.b;
                            break;

                        case PackedChannelMapping.Custom:
                            packedMetal = p.r;
                            packedSmooth = p.g;
                            packedAo = p.b;
                            break;
                    }

                    if (ao != null)
                    {
                        ao[i] =
                            Mathf.Clamp01(
                                packedAo);
                    }

                    if (smoothness != null)
                    {
                        smoothness[i] =
                            Mathf.Clamp01(
                                packedSmooth);
                    }

                    if (metallic != null)
                    {
                        metallic[i] =
                            Mathf.Clamp01(
                                packedMetal);
                    }
                    if (ao != null &&
                        aoPixels != null)
                    {
                        ao[i] =
                            Mathf.Clamp01(
                                aoPixels[i].r);
                    }
                }
                else
                {
                    if (ao != null &&
                        aoPixels != null)
                    {
                        ao[i] =
                            Mathf.Clamp01(
                                aoPixels[i].r);
                    }

                    if (smoothness != null &&
                        smoothPixels != null)
                    {
                        float value =
                            smoothPixels[i].r;

                        if (ground.isRoughnessMap)
                        {
                            value =
                                1f - value;
                        }

                        smoothness[i] =
                            Mathf.Clamp01(
                                value);
                    }

                    if (metallic != null &&
                        metallicPixels != null)
                    {
                        metallic[i] =
                            Mathf.Clamp01(
                                metallicPixels[i].r);
                    }
                }

                if (emissive != null)
                {
                    Color e =
                        emissivePixels[i];

                    emissive[i] =
                        Mathf.Clamp01(
                            Mathf.Max(
                                e.r,
                                Mathf.Max(
                                    e.g,
                                    e.b)));
                }
            }

            float[] RobustNormalize(
                float[] source)
            {
                if (source == null ||
                    source.Length == 0)
                {
                    return null;
                }

                float[] sorted =
                    (float[])source.Clone();

                Array.Sort(sorted);

                int loIndex =
                    Mathf.Clamp(
                        Mathf.FloorToInt(
                            sorted.Length *
                            0.005f),
                        0,
                        sorted.Length - 1);

                int hiIndex =
                    Mathf.Clamp(
                        Mathf.FloorToInt(
                            sorted.Length *
                            0.995f),
                        0,
                        sorted.Length - 1);

                float lo =
                    sorted[loIndex];

                float hi =
                    sorted[hiIndex];

                float range =
                    Mathf.Max(
                        0.001f,
                        hi - lo);

                float[] normalized =
                    new float[source.Length];

                for (int i = 0;
                     i < source.Length;
                     i++)
                {
                    normalized[i] =
                        Mathf.Clamp01(
                            (source[i] - lo) /
                            range);
                }

                return normalized;
            }

            float[] BuildColourScalar()
            {
                double sumR = 0.0;
                double sumG = 0.0;
                double sumB = 0.0;

                for (int i = 0;
                     i < totalPixels;
                     i++)
                {
                    sumR += srcPixels[i].r;
                    sumG += srcPixels[i].g;
                    sumB += srcPixels[i].b;
                }

                float meanR =
                    (float)(sumR /
                            totalPixels);

                float meanG =
                    (float)(sumG /
                            totalPixels);

                float meanB =
                    (float)(sumB /
                            totalPixels);

                double covRR = 0.0;
                double covRG = 0.0;
                double covRB = 0.0;
                double covGG = 0.0;
                double covGB = 0.0;
                double covBB = 0.0;

                for (int i = 0;
                     i < totalPixels;
                     i++)
                {
                    float dr =
                        srcPixels[i].r -
                        meanR;

                    float dg =
                        srcPixels[i].g -
                        meanG;

                    float db =
                        srcPixels[i].b -
                        meanB;

                    covRR += dr * dr;
                    covRG += dr * dg;
                    covRB += dr * db;
                    covGG += dg * dg;
                    covGB += dg * db;
                    covBB += db * db;
                }

                covRR /= totalPixels;
                covRG /= totalPixels;
                covRB /= totalPixels;
                covGG /= totalPixels;
                covGB /= totalPixels;
                covBB /= totalPixels;

                Vector3 v1 =
                    Vector3.one.normalized;

                for (int iter = 0;
                     iter < 20;
                     iter++)
                {
                    Vector3 next = new(
                        (float)((covRR * v1.x) +
                                (covRG * v1.y) +
                                (covRB * v1.z)),
                        (float)((covRG * v1.x) +
                                (covGG * v1.y) +
                                (covGB * v1.z)),
                        (float)((covRB * v1.x) +
                                (covGB * v1.y) +
                                (covBB * v1.z)));

                    if (next.sqrMagnitude >
                        1e-8f)
                    {
                        v1 =
                            next.normalized;
                    }
                }

                float lumDir =
                    (0.299f * v1.x) +
                    (0.587f * v1.y) +
                    (0.114f * v1.z);

                if (lumDir < 0f)
                {
                    v1 = -v1;
                }

                Vector3 arbitrary =
                    Mathf.Abs(v1.y) < 0.9f
                        ? Vector3.up
                        : Vector3.right;

                Vector3 v2 =
                    Vector3.Cross(
                        v1,
                        arbitrary)
                    .normalized;

                for (int iter = 0;
                     iter < 20;
                     iter++)
                {
                    Vector3 next = new(
                        (float)((covRR * v2.x) +
                                (covRG * v2.y) +
                                (covRB * v2.z)),
                        (float)((covRG * v2.x) +
                                (covGG * v2.y) +
                                (covGB * v2.z)),
                        (float)((covRB * v2.x) +
                                (covGB * v2.y) +
                                (covBB * v2.z)));

                    next -=
                        Vector3.Dot(
                            next,
                            v1) *
                        v1;

                    if (next.sqrMagnitude >
                        1e-8f)
                    {
                        v2 =
                            next.normalized;
                    }
                }

                float[] scores =
                    new float[totalPixels];

                for (int i = 0;
                     i < totalPixels;
                     i++)
                {
                    Color c =
                        srcPixels[i];

                    float dr =
                        c.r - meanR;

                    float dg =
                        c.g - meanG;

                    float db =
                        c.b - meanB;

                    float p1 =
                        (dr * v1.x) +
                        (dg * v1.y) +
                        (db * v1.z);

                    float p2 =
                        (dr * v2.x) +
                        (dg * v2.y) +
                        (db * v2.z);

                    float score =
                        p1 +
                        (p2 * 0.45f);
                    if (normalRelief != null)
                    {
                        score +=
                            (normalRelief[i] -
                             0.5f) *
                            (0.18f * Mathf.Clamp(ground.normalStrength, 0f, 2f));
                    }

                    scores[i] =
                        score;
                }

                return RobustNormalize(
                    scores);
            }

            float[] baseScalar;

            if ((usePackedHeight && packedPixels != null && packedPixels.Length == totalPixels) ||
                (sourceHeightPixels != null &&
                sourceHeightPixels.Length ==
                    totalPixels))
            {
                float[] sourceHeight =
                    new float[totalPixels];

                for (int i = 0;
                     i < totalPixels;
                     i++)
                {
                    if (usePackedHeight)
                    {
                        sourceHeight[i] = Mathf.Clamp01(packedPixels[i].b);
                    }
                    else
                    {
                        Color h = sourceHeightPixels[i];
                        sourceHeight[i] = (0.299f * h.r) + (0.587f * h.g) + (0.114f * h.b);
                    }
                }

                baseScalar = RobustNormalize(sourceHeight);
                float heightInfluence = Mathf.Clamp01(ground.parallaxDepthScale);
                if (heightInfluence < 1f)
                {
                    float[] colourScalar = BuildColourScalar();
                    for (int i = 0; i < totalPixels; i++)
                    {
                        baseScalar[i] = Mathf.Lerp(colourScalar[i], baseScalar[i], heightInfluence);
                    }
                }
            }
            else
            {
                baseScalar =
                    BuildColourScalar();
            }

            if (baseScalar == null)
            {
                return false;
            }
            float[] EdgeAwareSmooth(
                float[] source)
            {
                float[] result =
                    new float[source.Length];

                const float colorScale =
                    28f;

                const float normalScale =
                    18f;

                for (int y = 0;
                     y < height;
                     y++)
                {
                    for (int x = 0;
                         x < width;
                         x++)
                    {
                        int centerIndex =
                            (y * width) + x;

                        Color centerColor =
                            srcPixels[centerIndex];

                        Vector2 centerNormal =
                            normalPixels != null
                                ? UnpackNormalXY(
                                    normalPixels[
                                        centerIndex])
                                : Vector2.zero;

                        float sum = 0f;
                        float weightSum = 0f;

                        for (int oy = -1;
                             oy <= 1;
                             oy++)
                        {
                            int sy =
                                Mathf.Clamp(
                                    y + oy,
                                    0,
                                    height - 1);

                            for (int ox = -1;
                                 ox <= 1;
                                 ox++)
                            {
                                int sx =
                                    Mathf.Clamp(
                                        x + ox,
                                        0,
                                        width - 1);

                                int sampleIndex =
                                    (sy * width) +
                                    sx;

                                Color sampleColor =
                                    srcPixels[
                                        sampleIndex];

                                float dr =
                                    sampleColor.r -
                                    centerColor.r;

                                float dg =
                                    sampleColor.g -
                                    centerColor.g;

                                float db =
                                    sampleColor.b -
                                    centerColor.b;

                                float colorD2 =
                                    (dr * dr) +
                                    (dg * dg) +
                                    (db * db);

                                float weight =
                                    Mathf.Exp(
                                        -colorD2 *
                                        colorScale);

                                if (normalPixels != null)
                                {
                                    Vector2 sampleNormal =
                                        UnpackNormalXY(
                                            normalPixels[
                                                sampleIndex]);

                                    float normalD2 =
                                        (sampleNormal -
                                         centerNormal)
                                        .sqrMagnitude;

                                    weight *=
                                        Mathf.Exp(
                                            -normalD2 *
                                            normalScale);
                                }

                                if (ox != 0 ||
                                    oy != 0)
                                {
                                    weight *=
                                        ox == 0 ||
                                        oy == 0
                                            ? 0.75f
                                            : 0.55f;
                                }

                                sum +=
                                    source[
                                        sampleIndex] *
                                    weight;

                                weightSum +=
                                    weight;
                            }
                        }

                        result[centerIndex] =
                            weightSum > 1e-6f
                                ? sum /
                                  weightSum
                                : source[
                                    centerIndex];
                    }
                }

                return result;
            }

            float[] guidedScalar =
                EdgeAwareSmooth(
                    baseScalar);

            float[] srcR =
                new float[totalPixels];

            float[] srcG =
                new float[totalPixels];

            float[] srcB =
                new float[totalPixels];

            for (int i = 0;
                 i < totalPixels;
                 i++)
            {
                srcR[i] =
                    srcPixels[i].r;

                srcG[i] =
                    srcPixels[i].g;

                srcB[i] =
                    srcPixels[i].b;
            }

            DPT_PaletteRampBuilder.FeatureInput
                featureInput = new()
                {
                    scalarReadbackIsSrgb = QualitySettings.activeColorSpace == ColorSpace.Linear,
                    textureWidth = width,
                    normalInfluence = Mathf.Clamp(ground.normalStrength, 0f, 2f),
                    aoInfluence = Mathf.Clamp01(ground.ambientOcclusion),
                    smoothnessInfluence = Mathf.Clamp(1f - ground.roughness, 0f, 2f),
                    metallicInfluence = Mathf.Clamp(ground.metallic, 0f, 2f),
                    emissiveInfluence = Mathf.Clamp01(ground.emissiveIntensity),
                    normalRelief =
                        normalRelief,
                    normalSlope =
                        normalSlope,
                    ao =
                        ao,
                    smoothness =
                        smoothness,
                    metallic =
                        metallic,
                    emissive =
                        emissive
                };

            const int stopCount = 8;

            DPT_PaletteRampBuilder.Result
                paletteResult =
                    DPT_PaletteRampBuilder.Build(
                        srcR,
                        srcG,
                        srcB,
                        guidedScalar,
                        featureInput,
                        stopCount,
                        useFixedMode);

            float[] heights =
                paletteResult?.scalar != null &&
                paletteResult.scalar.Length ==
                    totalPixels
                    ? paletteResult.scalar
                    : guidedScalar;

            Color32[] detailHeightPixels =
                new Color32[totalPixels];

            for (int i = 0;
                 i < totalPixels;
                 i++)
            {
                float normH =
                    Mathf.Clamp01(
                        heights[i]);

                byte hByte =
                    (byte)Mathf.Clamp(
                        Mathf.RoundToInt(
                            normH * 255f),
                        0,
                        255);

                detailHeightPixels[i] =
                    new Color32(
                        hByte,
                        hByte,
                        hByte,
                        255);
            }

            GradientColorKey[] colKeys;
            GradientAlphaKey[] alpKeys;

            DPT_PaletteRampBuilder.RampKey[]
                fittedKeys =
                    paletteResult?.keys;

            if (fittedKeys != null &&
                fittedKeys.Length > 0)
            {
                int keyCount =
                    Mathf.Max(
                        2,
                        fittedKeys.Length);

                colKeys =
                    new GradientColorKey[
                        keyCount];

                alpKeys =
                    new GradientAlphaKey[
                        keyCount];

                for (int k = 0;
                     k < keyCount;
                     k++)
                {
                    DPT_PaletteRampBuilder.RampKey
                        key =
                            fittedKeys[
                                Mathf.Min(
                                    k,
                                    fittedKeys.Length -
                                    1)];

                    float time =
                        fittedKeys.Length == 1
                            ? (k == 0
                                ? 0f
                                : 1f)
                            : Mathf.Clamp01(
                                key.time);

                    if (k > 0)
                    {
                        time =
                            Mathf.Max(
                                time,
                                colKeys[k - 1]
                                .time +
                                0.001f);
                    }

                    if (k ==
                        keyCount - 1)
                    {
                        time =
                            Mathf.Min(
                                1f,
                                time);
                    }

                    Color color = new(
                        Mathf.Clamp01(key.r),
                        Mathf.Clamp01(key.g),
                        Mathf.Clamp01(key.b),
                        1f);

                    colKeys[k] =
                        new GradientColorKey(
                            color,
                            time);

                    alpKeys[k] =
                        new GradientAlphaKey(
                            1f,
                            time);
                }
            }
            else
            {
                ClusterInfo[] clusters =
                    BuildHeightClusters(
                        heights,
                        srcPixels,
                        2);

                colKeys =
                    new GradientColorKey[2];

                alpKeys =
                    new GradientAlphaKey[2];

                for (int k = 0;
                     k < 2;
                     k++)
                {
                    int sourceIndex =
                        Mathf.Min(
                            k,
                            Mathf.Max(
                                0,
                                clusters.Length - 1));

                    Vector3 c =
                        clusters.Length > 0
                            ? clusters[
                                sourceIndex]
                              .color
                            : Vector3.one *
                              0.5f;

                    float time =
                        k;

                    colKeys[k] =
                        new GradientColorKey(
                            new Color(
                                c.x,
                                c.y,
                                c.z,
                                1f),
                            time);

                    alpKeys[k] =
                        new GradientAlphaKey(
                            1f,
                            time);
                }
            }

            Texture2D synthesizedDetail =
                new(
                    width,
                    height,
                    TextureFormat.RGBA32,
                    true);

            byte[] pngBytes;
            try
            {
                synthesizedDetail.SetPixels32(detailHeightPixels);
                synthesizedDetail.Apply();
                if (!Directory.Exists(saveDir)) Directory.CreateDirectory(saveDir);
                pngBytes = synthesizedDetail.EncodeToPNG();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(synthesizedDetail);
            }
            string existingDetailPath = ground.detailTexture != null
                ? AssetDatabase.GetAssetPath(ground.detailTexture).Replace('\\', '/') : "";
            string normalizedSaveDir = saveDir.Replace('\\', '/').TrimEnd('/');
            bool unchangedDetail = existingDetailPath.StartsWith(normalizedSaveDir + "/", StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(existingDetailPath).StartsWith("Biome_", StringComparison.OrdinalIgnoreCase) &&
                existingDetailPath.EndsWith("_Detail.png", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(existingDetailPath) && GeneratedDetailBytesEqual(File.ReadAllBytes(existingDetailPath), pngBytes);
            if (unchangedDetail)
            {
                filePath = existingDetailPath;
            }
            else
            {
                File.WriteAllBytes(filePath, pngBytes);
                AssetDatabase.ImportAsset(filePath, ImportAssetOptions.ForceUpdate);
            }

            TextureImporter importer =
                AssetImporter.GetAtPath(
                    filePath)
                as TextureImporter;

            if (importer != null && (!unchangedDetail ||
                importer.textureType != TextureImporterType.Default || importer.sRGBTexture ||
                importer.alphaSource != TextureImporterAlphaSource.None ||
                importer.textureCompression != TextureImporterCompression.Uncompressed || importer.mipmapEnabled))
            {
                importer.textureType =
                    TextureImporterType.Default;

                importer.sRGBTexture =
                    false;

                importer.alphaSource =
                    TextureImporterAlphaSource.None;

                importer.textureCompression =
                    TextureImporterCompression
                    .Uncompressed;

                importer.mipmapEnabled =
                    false;

                importer.SaveAndReimport();
            }

            Texture2D savedTex =
                AssetDatabase.LoadAssetAtPath<
                    Texture2D>(
                    filePath);

            ground.detailTexture =
                savedTex;

            Gradient newRamp =
                new()
                {
                    mode =
                        useFixedMode
                            ? GradientMode.Fixed
                            : GradientMode.Blend
                };

            newRamp.SetKeys(
                colKeys,
                alpKeys);

            ground.colorRamp =
                newRamp;

            return true;
        }

        private static bool GeneratedDetailBytesEqual(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }

            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static float Median(float[] values)
        {
            if (values == null || values.Length == 0)
            {
                return 0f;
            }

            float[] sorted = (float[])values.Clone();
            Array.Sort(sorted);

            int middle = sorted.Length / 2;

            return (sorted.Length & 1) == 0 ? (sorted[middle - 1] + sorted[middle]) * 0.5f : sorted[middle];
        }
        private static bool IsStrongMaterialTransition(
    float[] jumps,
    int transitionIndex,
    out float transitionScore)
        {
            transitionScore = 0f;

            if (jumps == null ||
                jumps.Length < 3 ||
                transitionIndex < 0 ||
                transitionIndex >= jumps.Length)
            {
                return false;
            }

            float transitionJump = jumps[transitionIndex];
            float medianJump = Median(jumps);
            float[] deviations = new float[jumps.Length];

            for (int i = 0; i < jumps.Length; i++)
            {
                deviations[i] = Mathf.Abs(jumps[i] - medianJump);
            }

            float mad = Median(deviations);
            float robustScale = Mathf.Max(
                mad,
                medianJump * 0.05f,
                0.005f);

            transitionScore =
                (transitionJump - medianJump) / robustScale;
            float neighbourAverage = 0f;
            int neighbourCount = 0;

            if (transitionIndex > 0)
            {
                neighbourAverage += jumps[transitionIndex - 1];
                neighbourCount++;
            }

            if (transitionIndex < jumps.Length - 1)
            {
                neighbourAverage += jumps[transitionIndex + 1];
                neighbourCount++;
            }

            neighbourAverage /= Mathf.Max(1, neighbourCount);
            bool statisticalOutlier = transitionScore >= 4f;

            bool localDiscontinuity =
                transitionJump >= neighbourAverage * 1.75f;

            return statisticalOutlier && localDiscontinuity;
        }
        private static float ColorDistance(Vector3 a, Vector3 b)
        {
            float dr = a.x - b.x;
            float dg = a.y - b.y;
            float db = a.z - b.z;

            return Mathf.Sqrt(
                (dr * dr) +
                (dg * dg) +
                (db * db));
        }
    
#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            EditorApplication.playModeStateChanged -= HandleGradientPlayModeChanged;
            UnregisterGradientPreviewLifecycle();
            RestoreGradientPreview();
        }
#endif
    }
}
