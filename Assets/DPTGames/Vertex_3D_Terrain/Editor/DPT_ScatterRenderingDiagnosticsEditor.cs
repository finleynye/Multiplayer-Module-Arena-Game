using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    internal sealed partial class DPT_ScatterRendererEditor
    {
        private bool renderingBreakdown;
        private Camera captureCamera;
        private Vector2 captureScroll;

        private static string OperationName(DPT_ScatterRenderer.EditorRenderOperation operation)
        {
            return operation switch
            {
                DPT_ScatterRenderer.EditorRenderOperation.Culling => "Compute culling",
                DPT_ScatterRenderer.EditorRenderOperation.NearMesh => "Near mesh",
                DPT_ScatterRenderer.EditorRenderOperation.FarMesh => "Far mesh",
                DPT_ScatterRenderer.EditorRenderOperation.NearShadows => "Near shadows",
                _ => "Far shadows"
            };
        }

        private void DrawRenderingBreakdown()
        {
            renderingBreakdown = EditorGUILayout.Foldout(renderingBreakdown, DPT_Localization.T("Rendering Breakdown"), true);
            if (!renderingBreakdown)
            {
                return;
            }

            EditorGUILayout.HelpBox(DPT_Localization.T("Capture one Game camera render while playing, with Frame Debugger turned off. Counts show scatter submissions; URP can draw each submission in several passes or shadow cascades."), MessageType.None);
            using (new EditorGUI.DisabledScope(!Application.isPlaying))
            {
                captureCamera = (Camera)EditorGUILayout.ObjectField(new GUIContent(DPT_Localization.T("Camera"), DPT_Localization.T("Leave empty to use the Main Camera, or the first Game camera that renders.")), captureCamera, typeof(Camera), true);
                if (GUILayout.Button(DPT_Localization.T("Capture Next Frame")))
                {
                    foreach (var selected in targets)
                    {
                        DPT_ScatterRenderer renderer = (DPT_ScatterRenderer)selected;
                        _ = renderer.RequestEditorRenderingCapture(captureCamera != null ? captureCamera : Camera.main);
                    }
                }
            }
            bool hasCapture = false, waiting = false;
            foreach (var selected in targets)
            {
                DPT_ScatterRenderer renderer = (DPT_ScatterRenderer)selected;
                hasCapture |= renderer.EditorRenderingFrame >= 0;
                waiting |= renderer.EditorRenderingPending;
            }
            using (new EditorGUI.DisabledScope(!hasCapture || waiting))
            {
                if (GUILayout.Button(DPT_Localization.T("Copy Capture")))
                {
                    EditorGUIUtility.systemCopyBuffer = CaptureReport();
                }
            }

            if (waiting) { EditorGUILayout.LabelField(DPT_Localization.T("Waiting for capture / GPU counts...")); Repaint(); }
            foreach (var selected in targets)
            {
                DPT_ScatterRenderer renderer = (DPT_ScatterRenderer)selected;
                if (renderer.EditorRenderingFrame < 0)
                {
                    continue;
                }

                EditorGUILayout.HelpBox(renderer.EditorRenderingSceneState.ToString(), MessageType.None);
                break;
            }
            foreach (var selected in targets)
            {
                DPT_ScatterRenderer renderer = (DPT_ScatterRenderer)selected;
                if (renderer.EditorRenderingFrame < 0)
                {
                    continue;
                }

                int draws = 0, shadows = 0, dispatches = 0, empty = 0;
                IReadOnlyList<DPT_ScatterRenderer.EditorRenderRow> rows = renderer.EditorRenderingRows;
                foreach (DPT_ScatterRenderer.EditorRenderRow row in rows)
                {
                    if (row.operation == DPT_ScatterRenderer.EditorRenderOperation.Culling)
                    {
                        dispatches += row.submissions;
                    }
                    else
                    {
                        draws += row.submissions;
                        if ((int)row.operation >= (int)DPT_ScatterRenderer.EditorRenderOperation.NearShadows)
                        {
                            shadows += row.submissions;
                        }

                        empty += row.emptySubmissions;
                    }
                }
                EditorGUILayout.LabelField(renderer.name, EditorStyles.boldLabel);
                EditorGUILayout.LabelField($"{draws:N0} mesh submissions ({shadows:N0} shadows), {dispatches:N0} compute dispatches");
                EditorGUILayout.LabelField($"{empty:N0} confirmed empty submissions; frame {renderer.EditorRenderingFrame}");
                if (!string.IsNullOrEmpty(renderer.EditorRenderingStatus))
                {
                    EditorGUILayout.LabelField(DPT_Localization.T(renderer.EditorRenderingStatus));
                }
            }
            if (!hasCapture)
            {
                return;
            }

            int rowCount = 0;
            foreach (var selected in targets)
            {
                DPT_ScatterRenderer renderer = (DPT_ScatterRenderer)selected;
                rowCount += renderer.EditorRenderingRows?.Count ?? 0;
            }

            const float height = 64f;
            captureScroll = EditorGUILayout.BeginScrollView(captureScroll, GUILayout.Height(260));
            int first = Mathf.Max(0, Mathf.FloorToInt(captureScroll.y / height) - 1), last = Mathf.Min(rowCount, first + 7);
            GUILayout.Space(first * height);
            int cursor = 0;
            foreach (var selected in targets)
            {
                DPT_ScatterRenderer renderer = (DPT_ScatterRenderer)selected;
                IReadOnlyList<DPT_ScatterRenderer.EditorRenderRow> rows = renderer.EditorRenderingRows; if (rows == null)
                {
                    continue;
                }

                foreach (DPT_ScatterRenderer.EditorRenderRow row in rows)
                {
                    int index = cursor++; if (index < first || index >= last)
                    {
                        continue;
                    }

                    Rect rect = GUILayoutUtility.GetRect(0f, height, GUILayout.ExpandWidth(true));
                    rect.height = EditorGUIUtility.singleLineHeight;
                    EditorGUI.LabelField(rect, row.sourceName + " / " + row.scatterName, EditorStyles.boldLabel);
                    rect.y += EditorGUIUtility.singleLineHeight + 2f;
                    string label = OperationName(row.operation) + (row.gpu ? " (GPU)" : " (CPU)");
                    string tooltip = $"Biome {row.biome}\nMesh: {row.meshName}\nMaterial: {row.materialName}";
                    EditorGUI.LabelField(rect, new GUIContent(label, tooltip));
                    rect.y += EditorGUIUtility.singleLineHeight + 2f;
                    string units = row.operation == DPT_ScatterRenderer.EditorRenderOperation.Culling ? "candidates" : "instances";
                    string counts = row.instancesKnown ? $"{row.instances:N0} {units}" : "GPU count pending / unavailable";
                    EditorGUI.LabelField(rect, $"{row.submissions:N0} submissions; {counts}");
                }
            }
            GUILayout.Space(Mathf.Max(0, rowCount - last) * height);
            EditorGUILayout.EndScrollView();
        }

        private string CaptureReport()
        {
            StringBuilder text = new();
            _ = text.AppendLine("Scatter rendering capture: submitted graphics commands, not total URP passes.");
            foreach (var selected in targets)
            {
                DPT_ScatterRenderer renderer = (DPT_ScatterRenderer)selected;
                if (renderer.EditorRenderingFrame < 0)
                {
                    continue;
                }

                _ = text.Append("Scene state at frame ").Append(renderer.EditorRenderingFrame).Append(": ").AppendLine(renderer.EditorRenderingSceneState.ToString());
                break;
            }
            _ = text.AppendLine("Renderer\tCamera\tFrame\tTerrain\tScatter\tBiome\tOperation\tBackend\tSubmissions\tEmpty submissions\tInstances/candidates\tMesh\tMaterial");
            foreach (var selected in targets)
            {
                DPT_ScatterRenderer renderer = (DPT_ScatterRenderer)selected;
                IReadOnlyList<DPT_ScatterRenderer.EditorRenderRow> rows = renderer.EditorRenderingRows; if (rows == null)
                {
                    continue;
                }

                foreach (DPT_ScatterRenderer.EditorRenderRow row in rows)
                {
                    _ = text.Append(renderer.name).Append('\t').Append(renderer.EditorRenderingCamera != null ? renderer.EditorRenderingCamera.name : "None").Append('\t')
                        .Append(renderer.EditorRenderingFrame).Append('\t').Append(row.sourceName).Append('\t').Append(row.scatterName).Append('\t')
                        .Append(row.biome).Append('\t').Append(OperationName(row.operation)).Append('\t').Append(row.gpu ? "GPU" : "CPU").Append('\t')
                        .Append(row.submissions).Append('\t').Append(row.emptySubmissions).Append('\t').Append(row.instancesKnown ? row.instances.ToString() : "Unknown").Append('\t')
                        .Append(row.meshName).Append('\t').Append(row.materialName).AppendLine();
                }
            }
            return text.ToString();
        }
    }
}
