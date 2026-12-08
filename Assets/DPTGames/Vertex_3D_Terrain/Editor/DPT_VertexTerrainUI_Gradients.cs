using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

using DPT.Core.Editor;
using PremiumStyles = DPT.Core.Editor.DPT_CoreGUI.PremiumStyles;

namespace DPT.Vertex3DTerrain.Editor
{
    public partial class DPT_Vertex3DTerrainUI
    {
        private void DrawGradientControls()
        {
            EditorGUILayout.Space(2);
            _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.InnerPanel);
            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_Localization.T("Gradient Mode:"), DPT_Localization.TextWidth(95, DPT_Localization.T("Gradient Mode:"), GUI.skin.label));

            GradientSubMode[] subModes = {
                GradientSubMode.ConeVolume,
                GradientSubMode.DirectionalLine,
                GradientSubMode.WholeAltitude,
                GradientSubMode.WholeSlope
            };
            string[] subModeLabels = { "Cone Volume", "Directional", "Altitude", "Slope" };
            string[] subModeTips = {
                "3D Cone Volume: Localized mountain/hill gradient with custom elevation ramp and radii.",
                "Directional: Drag a linear gradient line across terrain.",
                "Altitude: Apply a vertical height gradient across the entire terrain.",
                "Slope: Apply a slope angle gradient (flat vs steep) across the entire terrain."
            };
            for (int i = 0; i < subModeTips.Length; i++) subModeTips[i] = DPT_TerrainHotkeys.Tip("gradient.Mode" + i, subModeTips[i]);

            for (int m = 0; m < subModes.Length; m++)
            {
                bool isCur = gradientSubMode == subModes[m];
                GUI.backgroundColor = isCur ? DPT_CoreGUI.ButtonBlue : Color.white;
                GUIStyle style = (m == 0) ? PremiumStyles.MiniBtnLeft : (m == subModes.Length - 1 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                if (DPT_ResponsiveGUI.Button(new GUIContent(DPT_Localization.T(subModeLabels[m]), DPT_Localization.T(subModeTips[m])), style, GUILayout.ExpandWidth(false)))
                {
                    SetGradientSubMode(subModes[m]);
                    SceneView.RepaintAll();
                }
                DPT_TooltipHelper.Set(subModeTips[m]);
            }
            GUI.backgroundColor = Color.white;
            DPT_ResponsiveGUI.FlexibleSpace();
            DPT_ResponsiveGUI.EndHorizontal();
            EditorGUILayout.Space(3);

            if (gradientSubMode == GradientSubMode.ConeVolume)
            {
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Label(DPT_Localization.T("Cone Actions:"), DPT_Localization.TextWidth(95, DPT_Localization.T("Cone Actions:"), GUI.skin.label));
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Fit Mountain", "Fits the cone volume bounds to the active selected terrain mesh."), EditorStyles.miniButton, DPT_Localization.TextWidth(85, DPT_TerrainHotkeys.Content("Fit Mountain", "Fits the cone volume bounds to the active selected terrain mesh."), EditorStyles.miniButton)))
                {
                    Undo.RecordObject(this, "Fit Mountain Cone");
                    FitConeToTarget();
                }
                DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("gradient.Fit", "Fit Mountain: Automatically sizes and centers the cone around the selected mountain."));
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Snap to Peak", "Snaps the cone top position to the highest elevation vertex of the mesh."), EditorStyles.miniButton, DPT_Localization.TextWidth(85, DPT_TerrainHotkeys.Content("Snap to Peak", "Snaps the cone top position to the highest elevation vertex of the mesh."), EditorStyles.miniButton)))
                {
                    Undo.RecordObject(this, "Snap Cone Peak");
                    SnapConePeakToHighest();
                }
                DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("gradient.Peak", "Snap to Peak: Positions the cone top node at the highest peak vertex."));
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Reset", "Resets cone to brush location."), EditorStyles.miniButton, DPT_Localization.TextWidth(50, DPT_TerrainHotkeys.Content("Reset", "Resets cone to brush location."), EditorStyles.miniButton)))
                {
                    Undo.RecordObject(this, "Reset Cone");
                    DPT_SurfaceGradientUtility.RestoreConeGradientPreview();
                    DPT_SurfaceGradientUtility.IsConeVolumeActive = false;
                    SceneView.RepaintAll();
                }
                DPT_TooltipHelper.Set("Reset: Clears active cone so you can click anywhere to place a new one.");
                DPT_ResponsiveGUI.FlexibleSpace();
                DPT_ResponsiveGUI.EndHorizontal();

                Undo.RecordObject(this, "Adjust Gradient Settings");
                EditorGUI.BeginChangeCheck();
                DPT_SurfaceGradientUtility.ConeTopRadius = DPT_ResponsiveGUI.Slider(
                    DPT_TerrainHotkeys.Content("Peak Radius (m)", "Radius of the top circle at the mountain peak in meters."),
                    DPT_SurfaceGradientUtility.ConeTopRadius, 0.5f, 200f);
                DPT_TooltipHelper.Set("Peak Radius: Width of the top circular volume at the mountain peak.");

                DPT_SurfaceGradientUtility.ConeBottomRadius = DPT_ResponsiveGUI.Slider(
                    DPT_TerrainHotkeys.Content("Base Radius (m)", "Radius of the bottom circle at the mountain base in meters."),
                    DPT_SurfaceGradientUtility.ConeBottomRadius, 1f, 500f);
                DPT_TooltipHelper.Set("Base Radius: Width of the bottom circular footprint at the base of the mountain.");

                coneEdgeFalloff = DPT_ResponsiveGUI.Slider(
                    DPT_TerrainHotkeys.Content("Edge Falloff", "Fraction of the cone radius over which biomes blend into surrounding terrain."),
                    coneEdgeFalloff, 0.0f, 0.5f);
                DPT_TooltipHelper.Set("Edge Falloff: Soft blend transition at the cone perimeter to prevent hard seams.");

                gradientSharpness = DPT_ResponsiveGUI.Slider(
                    DPT_TerrainHotkeys.Content("Sharpness", "Transition contrast between adjacent biome stops."),
                    gradientSharpness, 0.1f, 5f);
                DPT_TooltipHelper.Set("Sharpness: Steepness of transitions between elevation stops.");
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Tilt Angle:", "Slants the elevation stops so snow and rock layers finish at an angle across the mountain."), DPT_Localization.TextWidth(95, DPT_TerrainHotkeys.Content("Tilt Angle:", "Slants the elevation stops so snow and rock layers finish at an angle across the mountain."), GUI.skin.label));
                DPT_SurfaceGradientUtility.ConeTiltAngle = DPT_ResponsiveGUI.Slider(DPT_SurfaceGradientUtility.ConeTiltAngle, -60f, 60f);
                DPT_TooltipHelper.Set("Tilt Angle: Slants the elevation stops so snow and rock finish at an angle.");
                DPT_ResponsiveGUI.EndHorizontal();

                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Tilt Heading:", "Compass direction (0-360 degrees) the tilted strata slant toward."), DPT_Localization.TextWidth(95, DPT_TerrainHotkeys.Content("Tilt Heading:", "Compass direction (0-360 degrees) the tilted strata slant toward."), GUI.skin.label));
                DPT_SurfaceGradientUtility.ConeTiltDirection = DPT_ResponsiveGUI.Slider(DPT_SurfaceGradientUtility.ConeTiltDirection, 0f, 360f);
                DPT_TooltipHelper.Set("Tilt Heading: Compass direction the tilted strata slant toward.");
                DPT_ResponsiveGUI.EndHorizontal();

                EditorGUILayout.Space(3);
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Label(DPT_Localization.T("<b>Elevation Biome Ramp:</b>"), RichLabelStyle);
                DPT_ResponsiveGUI.FlexibleSpace();
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("+ Add Stop", "Adds a new elevation stop to the ramp."), EditorStyles.miniButton, DPT_Localization.TextWidth(75, DPT_TerrainHotkeys.Content("+ Add Stop", "Adds a new elevation stop to the ramp."), EditorStyles.miniButton)))
                {
                    Undo.RecordObject(this, "Add Elevation Stop");
                    float newPos = 0.5f;
                    if (biomeGradientRamp.stops.Count > 0)
                    {
                        newPos = Mathf.Clamp01(biomeGradientRamp.stops[^1].position * 0.5f);
                    }
                    biomeGradientRamp.stops.Add(new BiomeRampStop(newPos, brushSettings.activeGroundID));
                    biomeGradientRamp.SortStops();
                }
                DPT_TooltipHelper.Set("Add Stop: Adds another elevation layer to the mountain gradient.");

                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Reset to Dual", "Resets to 2 stops using active biome and Biome B."), EditorStyles.miniButton, DPT_Localization.TextWidth(90, DPT_TerrainHotkeys.Content("Reset to Dual", "Resets to 2 stops using active biome and Biome B."), EditorStyles.miniButton)))
                {
                    Undo.RecordObject(this, "Reset Elevation Ramp");
                    biomeGradientRamp.InitDual(brushSettings.activeGroundID, gradientSecondaryGroundID);
                }
                DPT_TooltipHelper.Set("Reset to Dual: Resets ramp to 2 biomes.");
                DPT_ResponsiveGUI.EndHorizontal();
                for (int s = 0; s < biomeGradientRamp.stops.Count; s++)
                {
                    _ = DPT_ResponsiveGUI.BeginHorizontal();
                    DPT_ResponsiveGUI.Label(DPT_Localization.T($"Stop {s + 1}:"), DPT_Localization.TextWidth(45, DPT_Localization.T($"Stop {s + 1}:"), GUI.skin.label));
                    biomeGradientRamp.stops[s].position = DPT_ResponsiveGUI.Slider(biomeGradientRamp.stops[s].position, 0f, 1f);
                    DPT_TooltipHelper.Set("Adjust position.");
                    biomeGradientRamp.stops[s].biomeID = DPT_ResponsiveGUI.IntField(biomeGradientRamp.stops[s].biomeID, GUILayout.Width(26));
                    DPT_TooltipHelper.Set("Adjust biome id.");
                    BiomePreset bp = groundLibrary != null ? groundLibrary.GetBiomeByID(biomeGradientRamp.stops[s].biomeID) : null;
                    string bName = (bp != null && !string.IsNullOrEmpty(bp.name)) ? bp.name : $"Biome {biomeGradientRamp.stops[s].biomeID}";
                    DPT_ResponsiveGUI.Label(bName, GUILayout.Width(90));
                    if (biomeGradientRamp.stops.Count > 2)
                    {
                        if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("-", "Remove this gradient ramp stop."), EditorStyles.miniButton, DPT_Localization.TextWidth(20, DPT_TerrainHotkeys.Content("-", "Remove this gradient ramp stop."), EditorStyles.miniButton)))
                        {
                            Undo.RecordObject(this, "Remove Elevation Stop");
                            biomeGradientRamp.stops.RemoveAt(s--);
                            GUI.changed = true;
                        }
                    }
                    DPT_ResponsiveGUI.EndHorizontal();
                }

                EditorGUILayout.Space(3);
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                gradientEnableSlopeFilter = DPT_ResponsiveGUI.ToggleLeft(
                    DPT_TerrainHotkeys.Content("Cliff Rock on Steep Slopes", "Automatically replaces elevation biomes with cliff rock on slopes steeper than threshold."),
                    gradientEnableSlopeFilter, GUILayout.Width(190));
                DPT_TooltipHelper.Set("Cliff Rock Filter: Keeps steep cliff faces bare rock even in high snow altitudes.");
                if (gradientEnableSlopeFilter)
                {
                    DPT_ResponsiveGUI.Label(DPT_Localization.T("Cliff Biome:"), DPT_Localization.TextWidth(70, DPT_Localization.T("Cliff Biome:"), GUI.skin.label));
                    gradientSlopeBiomeID = DPT_ResponsiveGUI.IntField(gradientSlopeBiomeID, GUILayout.Width(26));
                    DPT_TooltipHelper.Set("Adjust gradient slope biome id.");
                    BiomePreset cBp = groundLibrary != null ? groundLibrary.GetBiomeByID(gradientSlopeBiomeID) : null;
                    string cName = (cBp != null && !string.IsNullOrEmpty(cBp.name)) ? cBp.name : $"Biome {gradientSlopeBiomeID}";
                    DPT_ResponsiveGUI.Label(cName, GUILayout.Width(80));
                }
                DPT_ResponsiveGUI.EndHorizontal();

                if (gradientEnableSlopeFilter)
                {
                    gradientSlopeThresholdAngle = DPT_ResponsiveGUI.Slider(
                        DPT_TerrainHotkeys.Content("Min Slope Angle", "Surface angles steeper than this threshold receive cliff biome."),
                        gradientSlopeThresholdAngle, 15f, 75f);
                    DPT_TooltipHelper.Set("Min Slope Angle: Angle where cliff rock begins taking over.");

                    gradientSlopeSharpness = DPT_ResponsiveGUI.Slider(
                        DPT_TerrainHotkeys.Content("Cliff Sharpness", "Transition sharpness from flat elevation biome to steep cliff biome."),
                        gradientSlopeSharpness, 0.2f, 3f);
                    DPT_TooltipHelper.Set("Cliff Sharpness: Contrast of cliff rock transitions.");
                }

                EditorGUILayout.Space(3);
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                liveGradientPreview = DPT_ResponsiveGUI.ToggleLeft(
                    DPT_TerrainHotkeys.Content("Live Preview", "Updates surface biome preview in real time as you adjust cone handles and sliders."),
                    liveGradientPreview, GUILayout.Width(105));
                DPT_TooltipHelper.Set("Live Preview: Instantly updates surface colors in SceneView as you tweak cone parameters.");

                gradientSubdivideBoundaries = DPT_ResponsiveGUI.ToggleLeft(
                    DPT_TerrainHotkeys.Content("Subdivide Biome Boundaries (Dynamic Topology)", "Tessellates boundary polygon edges during gradient application for crisp boundaries."),
                    gradientSubdivideBoundaries);
                DPT_TooltipHelper.Set("Dynamic Topology: Automatically subdivides polygon edges crossing biome boundaries according to Max Edge Length.");
                DPT_ResponsiveGUI.EndHorizontal();

                if (EditorGUI.EndChangeCheck())
                {
                    if (liveGradientPreview)
                    {
                        ApplyConeVolumeGradientPreviewAction();
                    }
                    else
                    {
                        DPT_SurfaceGradientUtility.RestoreConeGradientPreview();
                    }
                    SceneView.RepaintAll();
                }

                EditorGUILayout.Space(4);
                GUI.backgroundColor = DPT_CoreGUI.ButtonBlue;
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Apply Cone Gradient", "Paints the mountain elevation gradient within the cone volume across all active tiles."), GUILayout.Height(26)))
                {
                    ApplyConeVolumeGradientAction();
                }
                DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("gradient.Apply", "Apply Cone Gradient: Evaluates the 3D volume gradient and applies to the terrain."));
                GUI.backgroundColor = Color.white;
            }
            else if (gradientSubMode == GradientSubMode.DirectionalLine)
            {
                DrawDirectionalGradientControls();
            }
            else if (gradientSubMode == GradientSubMode.WholeAltitude)
            {
                DrawAltitudeGradientControls();
            }
            else if (gradientSubMode == GradientSubMode.WholeSlope)
            {
                DrawSlopeGradientControls();
            }

            DPT_ResponsiveGUI.EndVertical();
            EditorGUILayout.Space(2);
        }

        private void ApplyConeVolumeGradientAction()
        {
            DPT_SurfaceGradientUtility.RestoreGradientPreview();
            List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            if (allTiles == null || allTiles.Count == 0)
            {
                if (targetObject != null)
                {
                    MeshFilter mf = targetObject.GetComponent<MeshFilter>();
                    Mesh mesh = mf != null ? mf.sharedMesh : null;
                    if (mesh != null)
                    {
                        allTiles = new List<DPT_GroundBrushUtility.TerrainTileContext>
                        {
                            new()
                            {
                                gameObject = targetObject,
                                transform = targetObject.transform,
                                mesh = mesh
                            }
                        };
                    }
                }
            }

            if (allTiles == null || allTiles.Count == 0)
            {
                return;
            }

            if (!DPT_SurfaceGradientUtility.IsConeVolumeActive)
            {
                FitConeToTarget();
            }

            bool modified = DPT_SurfaceGradientUtility.ApplyConeVolumeGradient(
                allTiles,
                DPT_SurfaceGradientUtility.ConeTopPos,
                DPT_SurfaceGradientUtility.ConeTopRadius,
                DPT_SurfaceGradientUtility.ConeBottomPos,
                DPT_SurfaceGradientUtility.ConeBottomRadius,
                biomeGradientRamp,
                groundLibrary,
                gradientSharpness,
                gradientEnableSlopeFilter,
                gradientSlopeBiomeID,
                gradientSlopeThresholdAngle,
                gradientSlopeSharpness,
                coneEdgeFalloff,
                gradientSubdivideBoundaries,
                brushSettings.maxEdgeLength);

            if (modified)
            {
                for (int i = 0; i < allTiles.Count; i++)
                {
                    if (allTiles[i].mesh != null)
                    {
                        EditorUtility.SetDirty(allTiles[i].mesh);
                        if (allTiles[i].collider != null)
                        {
                            allTiles[i].collider.sharedMesh = null;
                            allTiles[i].collider.sharedMesh = allTiles[i].mesh;
                        }
                    }
                }
                if (allTiles.Count > 1)
                {
                    DPT_GroundBrushUtility.SynchronizeTileBoundaries(allTiles);
                }
                SceneView.RepaintAll();
            }
        }

        public void ApplyConeVolumeGradientPreviewAction()
        {
            if (!isGradientMode || gradientSubMode != GradientSubMode.ConeVolume || !liveGradientPreview) return;
            var allTiles = GetAltitudeGradientTiles();

            if (allTiles == null || allTiles.Count == 0 || !DPT_SurfaceGradientUtility.IsConeVolumeActive)
            {
                return;
            }

            _ = DPT_SurfaceGradientUtility.ApplyConeVolumeGradientPreview(
                allTiles,
                DPT_SurfaceGradientUtility.ConeTopPos,
                DPT_SurfaceGradientUtility.ConeTopRadius,
                DPT_SurfaceGradientUtility.ConeBottomPos,
                DPT_SurfaceGradientUtility.ConeBottomRadius,
                biomeGradientRamp,
                groundLibrary,
                gradientSharpness,
                gradientEnableSlopeFilter,
                gradientSlopeBiomeID,
                gradientSlopeThresholdAngle,
                gradientSlopeSharpness,
                coneEdgeFalloff);
        }

        private void FitConeToTarget()
        {
            if (targetObject == null)
            {
                return;
            }

            MeshFilter mf = targetObject.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null)
            {
                return;
            }

            Undo.RecordObject(this, "Fit Mountain Cone");

            Bounds b = mf.sharedMesh.bounds;
            Transform tr = targetObject.transform;
            Vector3 centerW = tr.TransformPoint(b.center);
            Vector3 minW = tr.TransformPoint(b.min);
            Vector3 maxW = tr.TransformPoint(b.max);

            DPT_SurfaceGradientUtility.IsConeVolumeActive = true;
            DPT_SurfaceGradientUtility.ConeTopPos = new Vector3(centerW.x, maxW.y, centerW.z);
            DPT_SurfaceGradientUtility.ConeBottomPos = new Vector3(centerW.x, minW.y, centerW.z);
            float maxExt = Mathf.Max(b.extents.x * tr.lossyScale.x, b.extents.z * tr.lossyScale.z);
            DPT_SurfaceGradientUtility.ConeTopRadius = Mathf.Max(2f, maxExt * 0.35f);
            DPT_SurfaceGradientUtility.ConeBottomRadius = Mathf.Max(5f, maxExt * 1.15f);

            if (liveGradientPreview)
            {
                ApplyConeVolumeGradientPreviewAction();
            }
            SceneView.RepaintAll();
        }

        private void SnapConePeakToHighest()
        {
            if (targetObject == null)
            {
                return;
            }

            MeshFilter mf = targetObject.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null)
            {
                return;
            }

            Undo.RecordObject(this, "Snap Cone Peak");

            Vector3[] verts = mf.sharedMesh.vertices;
            if (verts == null || verts.Length == 0)
            {
                return;
            }

            Transform tr = targetObject.transform;
            Vector3 highest = tr.TransformPoint(verts[0]);
            for (int i = 1; i < verts.Length; i++)
            {
                Vector3 w = tr.TransformPoint(verts[i]);
                if (w.y > highest.y)
                {
                    highest = w;
                }
            }

            float currentH = DPT_SurfaceGradientUtility.ConeTopPos.y - DPT_SurfaceGradientUtility.ConeBottomPos.y;
            if (currentH < 1f)
            {
                currentH = 30f;
            }

            DPT_SurfaceGradientUtility.IsConeVolumeActive = true;
            DPT_SurfaceGradientUtility.ConeTopPos = highest;
            DPT_SurfaceGradientUtility.ConeBottomPos = new Vector3(highest.x, highest.y - currentH, highest.z);

            if (liveGradientPreview)
            {
                ApplyConeVolumeGradientPreviewAction();
            }
            SceneView.RepaintAll();
        }

        private void SetGradientSubMode(GradientSubMode mode)
        {
            if (gradientSubMode == mode) return;
            DPT_SurfaceGradientUtility.CancelGradientSceneInteraction();
            DPT_SurfaceGradientUtility.RestoreGradientPreview();
            gradientSubMode = mode;
            if (mode == GradientSubMode.ConeVolume && !isConeVolumeActive) FitConeToTarget();
            else RefreshActiveGradientPreviewAction();
        }

        private void DrawGradientPreviewToggle(ref bool enabled)
        {
            enabled = DPT_ResponsiveGUI.ToggleLeft(DPT_TerrainHotkeys.Content("Live Preview",
                "Shows temporary biome paint as you adjust this gradient. Apply commits it; turning preview off restores the terrain."), enabled);
        }

        public void RefreshActiveGradientPreviewAction()
        {
            if (!isGradientMode) { DPT_SurfaceGradientUtility.RestoreGradientPreview(); return; }
            if (gradientSubMode == GradientSubMode.ConeVolume && liveGradientPreview)
            {
                ApplyConeVolumeGradientPreviewAction();
                return;
            }
            var tiles = GetAltitudeGradientTiles();
            if (gradientSubMode == GradientSubMode.WholeAltitude && altitudeGradientPreview)
            {
                float min = altitudeBottomHeight, max = altitudeTopHeight;
                bool valid = altitudeFitTerrainHeights ? DPT_SurfaceGradientUtility.TryGetTerrainHeightRange(tiles, out min, out max) : max > min;
                if (valid)
                {
                    DPT_SurfaceGradientUtility.ApplyGradientPreview(tiles, (mesh, tr) =>
                        DPT_SurfaceGradientUtility.ApplyHeightGradient(mesh, tr, min, max, GetAltitudeBiomeRamp(), groundLibrary, gradientSharpness));
                    SceneView.RepaintAll(); return;
                }
            }
            else if (gradientSubMode == GradientSubMode.WholeSlope && slopeGradientPreview)
            {
                DPT_SurfaceGradientUtility.ApplyGradientPreview(tiles, (mesh, tr) =>
                    DPT_SurfaceGradientUtility.ApplySlopeGradient(mesh, tr, GetSlopeBiomeRamp(), groundLibrary, gradientSharpness));
                SceneView.RepaintAll(); return;
            }
            else if (gradientSubMode == GradientSubMode.DirectionalLine && directionalGradientPreview && directionalGradientHasLine)
            {
                DPT_SurfaceGradientUtility.ApplyGradientPreview(tiles, (mesh, tr) =>
                    DPT_SurfaceGradientUtility.ApplyLinearGradient(mesh, tr, directionalGradientStart, directionalGradientEnd,
                        GetDirectionalBiomeRamp(), groundLibrary, gradientSharpness, gradientStrength));
                SceneView.RepaintAll(); return;
            }
            DPT_SurfaceGradientUtility.RestoreGradientPreview();
            SceneView.RepaintAll();
        }

        private void UpdateDirectionalGradientLine(Vector3 start, Vector3 end, bool finished)
        {
            Undo.RecordObject(this, "Place Directional Gradient");
            directionalGradientStart = start;
            directionalGradientEnd = end;
            directionalGradientHasLine = (end - start).sqrMagnitude > 0.0001f;
            if (directionalGradientPreview) RefreshActiveGradientPreviewAction();
            else if (finished) ApplyDirectionalGradientAction();
            Repaint();
        }

        private void ApplyDirectionalGradientAction()
        {
            DPT_SurfaceGradientUtility.RestoreGradientPreview();
            if (!directionalGradientHasLine) return;
            var tiles = GetAltitudeGradientTiles();
            if (tiles.Count == 0) return;
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            using var action = DPT_UndoUtility.BeginTerrainAction("Apply Surface Gradient");
            DPT_UndoUtility.RecordTilesUndo(tiles, "Apply Surface Gradient");
            foreach (var tile in tiles)
                DPT_SurfaceGradientUtility.ApplyLinearGradient(tile.mesh, tile.transform,
                    directionalGradientStart, directionalGradientEnd, GetDirectionalBiomeRamp(),
                    groundLibrary, gradientSharpness, gradientStrength);
            if (tiles.Count > 1) DPT_GroundBrushUtility.SynchronizeTileBoundaries(tiles);
            string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(tiles[0].gameObject);
            if (!string.IsNullOrEmpty(folder)) DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
            SceneView.RepaintAll();
        }

        private BiomeGradientRamp GetDirectionalBiomeRamp()
        {
            if (!directionalRampInitialized || directionalBiomeRamp == null)
            {
                directionalBiomeRamp = new BiomeGradientRamp();
                directionalBiomeRamp.InitDual(brushSettings.activeGroundID, gradientSecondaryGroundID);
                directionalRampInitialized = true;
            }
            return directionalBiomeRamp;
        }

        private BiomeGradientRamp GetSlopeBiomeRamp()
        {
            if (!slopeRampInitialized || slopeBiomeRamp == null)
            {
                slopeBiomeRamp = new BiomeGradientRamp();
                slopeBiomeRamp.InitDual(brushSettings.activeGroundID, gradientSecondaryGroundID);
                slopeBiomeRamp.stops[0].position = Mathf.Clamp01(slopeAngleThreshold / 90f);
                slopeRampInitialized = true;
            }
            return slopeBiomeRamp;
        }

        private void DrawDirectionalGradientControls()
        {
            var ramp = GetDirectionalBiomeRamp();
            Undo.RecordObject(this, "Adjust Directional Gradient");
            EditorGUI.BeginChangeCheck();
            gradientSharpness = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content(
                "Transition Sharpness", "Controls how smoothly adjacent biomes blend."), gradientSharpness, 0.1f, 5f);
            gradientStrength = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content(
                "Paint Strength", "Blends the gradient with existing biome paint. 100% replaces it."),
                gradientStrength * 100f, 0f, 100f) * 0.01f;
            DrawGradientRampStops(ramp, "Directional Biomes (start to end)", "Position (%)", 100f,
                "0% is the start of the dragged line; 100% is the end. Points beyond the line use the endpoint biomes.");
            DrawGradientPreviewToggle(ref directionalGradientPreview);
            if (EditorGUI.EndChangeCheck()) RefreshActiveGradientPreviewAction();
            EditorGUILayout.HelpBox(DPT_Localization.T(
                "Drag a line across terrain in the SceneView. Biomes follow the line from 0% to 100%."), MessageType.None);
            using (new EditorGUI.DisabledScope(!directionalGradientHasLine))
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Apply Directional Gradient",
                    "Applies the biome ramp along the last drawn line to all target terrain tiles."), GUILayout.Height(26)))
                    ApplyDirectionalGradientAction();
            DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("gradient.Apply", "Applies the directional biome ramp."));
        }

        private void DrawSlopeGradientControls()
        {
            var ramp = GetSlopeBiomeRamp();
            Undo.RecordObject(this, "Adjust Slope Gradient");
            EditorGUI.BeginChangeCheck();
            gradientSharpness = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content(
                "Transition Sharpness", "Controls how smoothly adjacent biomes blend."), gradientSharpness, 0.1f, 5f);
            DrawGradientRampStops(ramp, "Slope Biomes (flat to vertical)", "Slope Angle (degrees)", 90f,
                "0 degrees is flat upward-facing terrain; 90 degrees is vertical. Undersides use the steepest biome.");
            DrawGradientPreviewToggle(ref slopeGradientPreview);
            if (EditorGUI.EndChangeCheck()) RefreshActiveGradientPreviewAction();
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content(
                "Apply Whole Slope", "Paints the slope biome ramp across all target terrain tiles."), GUILayout.Height(26)))
                ApplySlopeGradientAction();
            DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("gradient.Apply", "Apply Whole Slope: Paints biomes by world slope angle."));
        }

        private void DrawGradientRampStops(BiomeGradientRamp ramp, string heading, string positionLabel,
            float positionScale, string positionTooltip)
        {
            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_Localization.T(heading), EditorStyles.boldLabel);
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("+ Add Biome",
                "Adds a biome stop in the largest gap in the ramp."), EditorStyles.miniButton))
            {
                ramp.SortStops();
                float position = 0.5f, largest = -1f, previous = 0f;
                foreach (var stop in ramp.stops)
                {
                    float gap = stop.position - previous;
                    if (gap > largest) { largest = gap; position = (stop.position + previous) * 0.5f; }
                    previous = stop.position;
                }
                if (1f - previous > largest) position = (previous + 1f) * 0.5f;
                ramp.stops.Add(new BiomeRampStop(position, brushSettings.activeGroundID));
                ramp.SortStops();
                GUI.changed = true;
            }
            DPT_ResponsiveGUI.EndHorizontal();
            for (int i = 0; i < ramp.stops.Count; i++)
            {
                var stop = ramp.stops[i];
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                stop.position = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content(positionLabel, positionTooltip),
                    stop.position * positionScale, 0f, positionScale) / positionScale;
                DrawGradientBiomeSelector(stop);
                if (ramp.stops.Count > 2 && DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content(
                    "Remove", "Removes this biome stop."), EditorStyles.miniButton))
                {
                    ramp.stops.RemoveAt(i--);
                    GUI.changed = true;
                }
                DPT_ResponsiveGUI.EndHorizontal();
            }
            if (Event.current.type == EventType.MouseUp) ramp.SortStops();
        }

        private BiomeGradientRamp GetAltitudeBiomeRamp()
        {
            if (!altitudeRampInitialized || altitudeBiomeRamp == null)
            {
                altitudeBiomeRamp = new BiomeGradientRamp();
                altitudeBiomeRamp.InitDual(brushSettings.activeGroundID, gradientSecondaryGroundID);
                altitudeRampInitialized = true;
            }
            return altitudeBiomeRamp;
        }

        private List<DPT_GroundBrushUtility.TerrainTileContext> GetAltitudeGradientTiles()
        {
            var tiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            if (tiles != null && tiles.Count > 0)
            {
                tiles.RemoveAll(t => t.gameObject == null || !IsTilePaintable(t.gameObject));
                return tiles;
            }
            if (targetObject == null || !IsTilePaintable(targetObject) || !targetObject.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
                return new List<DPT_GroundBrushUtility.TerrainTileContext>();
            return new List<DPT_GroundBrushUtility.TerrainTileContext> {
                new() { gameObject = targetObject, transform = targetObject.transform, meshFilter = filter,
                    mesh = DPT_SurfaceGradientUtility.OriginalGradientMesh(filter.sharedMesh), collider = targetObject.GetComponent<MeshCollider>() }
            };
        }

        private void DrawGradientBiomeSelector(BiomeRampStop stop)
        {
            List<GUIContent> names = new();
            List<int> ids = new();
            var biomes = groundLibrary != null ? groundLibrary.GetActiveBiomes(brushSettings.pipelineMode) : null;
            if (biomes != null)
                foreach (BiomePreset biome in biomes)
                {
                    if (biome == null || biome.id < 0 || biome.id > 255) continue;
                    ids.Add(biome.id);
                    names.Add(new GUIContent(string.IsNullOrEmpty(biome.name) ? $"Biome {biome.id}" : biome.name));
                }
            int selected = ids.IndexOf(stop.biomeID);
            if (selected < 0)
            {
                selected = ids.Count;
                ids.Add(stop.biomeID);
                names.Add(new GUIContent(DPT_Localization.T($"Missing biome ({stop.biomeID})")));
            }
            selected = DPT_ResponsiveGUI.Popup(selected, names.ToArray(), GUILayout.MinWidth(110), GUILayout.ExpandWidth(true));
            stop.biomeID = ids[selected];
            DPT_TooltipHelper.Set("Choose the biome at this stop. Biomes blend between adjacent stops.");
        }

        private void DrawAltitudeGradientControls()
        {
            var ramp = GetAltitudeBiomeRamp();
            Undo.RecordObject(this, "Adjust Altitude Gradient");
            EditorGUI.BeginChangeCheck();
            altitudeFitTerrainHeights = DPT_ResponsiveGUI.ToggleLeft(
                DPT_TerrainHotkeys.Content("Fit Height Range to Terrain", "Uses the lowest and highest world height across all target tiles when applying the gradient."), altitudeFitTerrainHeights);
            DPT_TooltipHelper.Set("0% is the lowest terrain point; 100% is the highest. All target tiles share one height range.");
            if (!altitudeFitTerrainHeights)
            {
                altitudeBottomHeight = DPT_ResponsiveGUI.FloatField(
                    DPT_TerrainHotkeys.Content("Bottom Height (m)", "World height of the 0% stop. Points below this use the lowest biome."), altitudeBottomHeight);
                altitudeTopHeight = DPT_ResponsiveGUI.FloatField(
                    DPT_TerrainHotkeys.Content("Top Height (m)", "World height of the 100% stop. Points above this use the highest biome."), altitudeTopHeight);
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Fit Terrain Heights", "Copies the current terrain's lowest and highest world heights into the manual range.")))
                {
                    if (DPT_SurfaceGradientUtility.TryGetTerrainHeightRange(GetAltitudeGradientTiles(), out float min, out float max))
                    {
                        altitudeBottomHeight = min;
                        altitudeTopHeight = max > min ? max : min + 1f;
                    }
                }
            }
            gradientSharpness = DPT_ResponsiveGUI.Slider(
                DPT_TerrainHotkeys.Content("Transition Sharpness", "Controls how smoothly adjacent altitude biomes blend. Higher values create sharper transitions."), gradientSharpness, 0.1f, 5f);
            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_Localization.T("Altitude Biomes (low to high)"), EditorStyles.boldLabel);
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("+ Add Biome", "Adds a biome stop in the largest gap in the altitude ramp."), EditorStyles.miniButton))
            {
                ramp.SortStops();
                float position = 0.5f, largest = -1f, previous = 0f;
                foreach (var stop in ramp.stops)
                {
                    float gap = stop.position - previous;
                    if (gap > largest) { largest = gap; position = (stop.position + previous) * 0.5f; }
                    previous = stop.position;
                }
                if (1f - previous > largest) position = (previous + 1f) * 0.5f;
                ramp.stops.Add(new BiomeRampStop(position, brushSettings.activeGroundID));
                ramp.SortStops();
                GUI.changed = true;
            }
            DPT_ResponsiveGUI.EndHorizontal();
            for (int i = 0; i < ramp.stops.Count; i++)
            {
                var stop = ramp.stops[i];
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                stop.position = DPT_ResponsiveGUI.Slider(
                    DPT_TerrainHotkeys.Content("Height (%)", "0% is the bottom of the height range; 100% is the top. Move stops to set the altitude bands."), stop.position * 100f, 0f, 100f) * 0.01f;
                DrawGradientBiomeSelector(stop);
                if (ramp.stops.Count > 2 && DPT_ResponsiveGUI.Button(
                    DPT_TerrainHotkeys.Content("Remove", "Removes this altitude biome stop."), EditorStyles.miniButton))
                {
                    ramp.stops.RemoveAt(i--);
                    GUI.changed = true;
                }
                DPT_ResponsiveGUI.EndHorizontal();
            }
            if (Event.current.type == EventType.MouseUp) ramp.SortStops();
            DrawGradientPreviewToggle(ref altitudeGradientPreview);
            if (EditorGUI.EndChangeCheck()) RefreshActiveGradientPreviewAction();
            bool validRange = altitudeFitTerrainHeights || altitudeTopHeight > altitudeBottomHeight;
            if (!validRange)
                EditorGUILayout.HelpBox(DPT_Localization.T("Top Height must be higher than Bottom Height."), MessageType.Warning);
            using (new EditorGUI.DisabledScope(!validRange || ramp.stops.Count == 0))
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Apply Altitude Gradient", "Applies every altitude biome stop to all target terrain tiles."), GUILayout.Height(26)))
                    ApplyHeightGradientAction();
            DPT_TooltipHelper.Set(DPT_TerrainHotkeys.Tip("gradient.Apply", "Apply Altitude Gradient: Paints the biome ramp from low to high across all target tiles."));
        }

        private void ApplyHeightGradientAction()
        {
            DPT_SurfaceGradientUtility.RestoreGradientPreview();
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            var allTiles = GetAltitudeGradientTiles();
            if (allTiles.Count == 0) return;
            float globalMinY = altitudeBottomHeight;
            float globalMaxY = altitudeTopHeight;
            if (altitudeFitTerrainHeights)
            {
                if (!DPT_SurfaceGradientUtility.TryGetTerrainHeightRange(allTiles, out globalMinY, out globalMaxY)) return;
            }
            else if (globalMaxY <= globalMinY) return;
            var ramp = GetAltitudeBiomeRamp();
            if (ramp.stops.Count == 0) return;
            const string undoLabel = "Apply Altitude Gradient";
            DPT_UndoUtility.BeginStroke();
            DPT_UndoUtility.RecordTilesUndo(allTiles, undoLabel);

            for (int i = 0; i < allTiles.Count; i++)
            {
                Mesh m = allTiles[i].mesh;
                Transform tr = allTiles[i].transform;
                if (m == null)
                {
                    continue;
                }

                DPT_SurfaceGradientUtility.ApplyHeightGradient(m, tr, globalMinY, globalMaxY, ramp, groundLibrary, gradientSharpness);
                EditorUtility.SetDirty(m);
            }

            if (allTiles.Count > 1)
            {
                DPT_GroundBrushUtility.SynchronizeTileBoundaries(allTiles);
            }

            GameObject leadGo = targetObject != null ? targetObject : (allTiles.Count > 0 ? allTiles[0].gameObject : null);
            if (leadGo != null)
            {
                string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(leadGo);
                if (!string.IsNullOrEmpty(folder))
                {
                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                }
            }
            SceneView.RepaintAll();
        }

        private void ApplySlopeGradientAction()
        {
            DPT_SurfaceGradientUtility.RestoreGradientPreview();
            using var editingMaskPaint = DPT_EditingMaskUtility.ProtectPaint();
            var allTiles = GetAltitudeGradientTiles();
            if (allTiles.Count == 0) return;

            const string undoLabel = "Apply Slope Gradient";
            DPT_UndoUtility.BeginStroke();
            DPT_UndoUtility.RecordTilesUndo(allTiles, undoLabel);

            for (int i = 0; i < allTiles.Count; i++)
            {
                Mesh m = allTiles[i].mesh;
                Transform tr = allTiles[i].transform;
                if (m == null)
                {
                    continue;
                }

                DPT_SurfaceGradientUtility.ApplySlopeGradient(m, tr, GetSlopeBiomeRamp(), groundLibrary, gradientSharpness);
                EditorUtility.SetDirty(m);
            }

            if (allTiles.Count > 1)
            {
                DPT_GroundBrushUtility.SynchronizeTileBoundaries(allTiles);
            }

            GameObject leadGo = targetObject != null ? targetObject : (allTiles.Count > 0 ? allTiles[0].gameObject : null);
            if (leadGo != null)
            {
                string folder = DPT_TileSeamLedger.GetTerrainFolderForTile(leadGo);
                if (!string.IsNullOrEmpty(folder))
                {
                    DPT_TileSeamLedger.SyncLedgerAssetFromActiveSeams(folder);
                }
            }
            SceneView.RepaintAll();
        }
    }
}
