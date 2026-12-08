using DPT.Core.Editor;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using PremiumStyles = DPT.Core.Editor.DPT_CoreGUI.PremiumStyles;

namespace DPT.Vertex3DTerrain.Editor
{
    public partial class DPT_Vertex3DTerrainUI
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
        #endif
        private static int dragFolderTargetBiomeID = -1;
        private float biomeMergeRatio = 0.5f;
        private float biomeMergeBlendSoftness = 0.33f;
        private float biomeMergePatchSize = 5f;
        private float biomeMergePatchIrregularity = 0.5f;

        private sealed class RampTransformState
        {
            public GradientColorKey[] baselineColorKeys;
            public GradientAlphaKey[] baselineAlphaKeys;
            public GradientMode baselineMode;
            public float hueShift;
            public float saturationShift;
            public float brightnessShift;
            public int lastAppliedSignature;
        }
        private readonly Dictionary<BiomePreset, RampTransformState> rampTransformStates = new();

        private static int GetGradientSignature(Gradient gradient)
        {
            if (gradient == null)
            {
                return 0;
            }

            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + gradient.mode.GetHashCode();

                GradientColorKey[] colorKeys = gradient.colorKeys;
                hash = (hash * 31) + colorKeys.Length;
                for (int i = 0; i < colorKeys.Length; i++)
                {
                    hash = (hash * 31) + colorKeys[i].time.GetHashCode();
                    hash = (hash * 31) + colorKeys[i].color.GetHashCode();
                }

                GradientAlphaKey[] alphaKeys = gradient.alphaKeys;
                hash = (hash * 31) + alphaKeys.Length;
                for (int i = 0; i < alphaKeys.Length; i++)
                {
                    hash = (hash * 31) + alphaKeys[i].time.GetHashCode();
                    hash = (hash * 31) + alphaKeys[i].alpha.GetHashCode();
                }

                return hash;
            }
        }

        private static void CaptureRampTransformBaseline(
            Gradient gradient,
            RampTransformState state)
        {
            if (gradient == null || state == null)
            {
                return;
            }

            state.baselineColorKeys =
                (GradientColorKey[])gradient.colorKeys.Clone();

            state.baselineAlphaKeys =
                (GradientAlphaKey[])gradient.alphaKeys.Clone();

            state.baselineMode =
                gradient.mode;

            state.hueShift =
                0f;

            state.saturationShift =
                0f;

            state.brightnessShift =
                0f;

            state.lastAppliedSignature =
                GetGradientSignature(
                    gradient);
        }

        private RampTransformState GetRampTransformState(
            BiomePreset ground)
        {
            if (ground == null ||
                ground.colorRamp == null)
            {
                return null;
            }

            if (!rampTransformStates.TryGetValue(
                    ground,
                    out RampTransformState state))
            {
                state =
                    new RampTransformState();

                CaptureRampTransformBaseline(
                    ground.colorRamp,
                    state);

                rampTransformStates[ground] =
                    state;

                return state;
            }
            int currentSignature =
                GetGradientSignature(
                    ground.colorRamp);

            if (currentSignature !=
                state.lastAppliedSignature)
            {
                CaptureRampTransformBaseline(
                    ground.colorRamp,
                    state);
            }

            return state;
        }

        private static Gradient CreateGradientFromBaseline(
            RampTransformState state)
        {
            if (state == null ||
                state.baselineColorKeys == null ||
                state.baselineAlphaKeys == null)
            {
                return null;
            }

            Gradient gradient =
                new()
                {
                    mode =
                        state.baselineMode
                };

            gradient.SetKeys(
                (GradientColorKey[])state.baselineColorKeys.Clone(),
                (GradientAlphaKey[])state.baselineAlphaKeys.Clone());

            return gradient;
        }

        private void RefreshRampMicroAtlas(
            BiomePreset ground)
        {
            if (ground == null)
            {
                return;
            }

            if (gradientTextureCache.TryGetValue(
                    ground.id,
                    out Texture2D cached))
            {
                DestroyImmediate(
                    cached);

                _ = gradientTextureCache.Remove(
                    ground.id);
            }

            EditorUtility.SetDirty(
                groundLibrary);

            QueueTargetMicroAtlasCompileAfterInteraction();

            SceneView.RepaintAll();
            Repaint();
        }

        private void ApplyRampTransform(
            BiomePreset ground,
            RampTransformState state)
        {
            if (ground == null ||
                state == null ||
                state.baselineColorKeys == null ||
                state.baselineAlphaKeys == null)
            {
                return;
            }

            GradientColorKey[] transformed =
                new GradientColorKey[
                    state.baselineColorKeys.Length];
            float hueOffset =
                state.hueShift *
                0.5f;
            float saturationMultiplier =
                1f +
                state.saturationShift;

            for (int i = 0;
                 i < state.baselineColorKeys.Length;
                 i++)
            {
                GradientColorKey source =
                    state.baselineColorKeys[i];

                Color.RGBToHSV(
                    source.color,
                    out float h,
                    out float s,
                    out float v);

                h =
                    Mathf.Repeat(
                        h + hueOffset,
                        1f);

                s =
                    Mathf.Clamp01(
                        s *
                        saturationMultiplier);

                v =
                    Mathf.Clamp01(
                        v +
                        state.brightnessShift);

                Color shifted =
                    Color.HSVToRGB(
                        h,
                        s,
                        v);

                shifted.a =
                    source.color.a;

                transformed[i] =
                    new GradientColorKey(
                        shifted,
                        source.time);
            }

            Gradient result =
                new()
                {
                    mode =
                        state.baselineMode
                };

            result.SetKeys(
                transformed,
                (GradientAlphaKey[])state.baselineAlphaKeys.Clone());

            ground.colorRamp =
                result;

            state.lastAppliedSignature =
                GetGradientSignature(
                    ground.colorRamp);

            RefreshRampMicroAtlas(
                ground);
        }

        private void DrawRampTransformControls(
            BiomePreset ground)
        {
            RampTransformState state =
                GetRampTransformState(
                    ground);

            if (state == null)
            {
                return;
            }

            EditorGUILayout.Space(3);
            _ = DPT_ResponsiveGUI.BeginVertical(
                EditorStyles.helpBox);

            _ = DPT_ResponsiveGUI.BeginHorizontal();

            DPT_ResponsiveGUI.Label(
                new GUIContent(
                    DPT_Localization.T("Ramp Transform"),
                    DPT_Localization.T("Shift every color key together from the same captured baseline. Key positions and alpha are preserved.")),
                EditorStyles.miniBoldLabel);

            DPT_ResponsiveGUI.FlexibleSpace();

            bool hasTransform =
                Mathf.Abs(
                    state.hueShift) >
                    0.001f ||
                Mathf.Abs(
                    state.saturationShift) >
                    0.001f ||
                Mathf.Abs(
                    state.brightnessShift) >
                    0.001f;

            bool previousEnabled =
                GUI.enabled;

            GUI.enabled =
                previousEnabled &&
                hasTransform;

            if (DPT_ResponsiveGUI.Button(
                    new GUIContent(
                        DPT_Localization.T("Reset"),
                        DPT_Localization.T("Restore the ramp captured before the current transform and return all transform controls to neutral.")),
                    EditorStyles.miniButton,
                    DPT_Localization.TextWidth(55f, new GUIContent(
                        DPT_Localization.T("Reset"),
                        DPT_Localization.T("Restore the ramp captured before the current transform and return all transform controls to neutral.")), EditorStyles.miniButton)))
            {
                Undo.RecordObject(
                    groundLibrary,
                    "Reset Color Ramp Transform");

                Gradient baseline =
                    CreateGradientFromBaseline(
                        state);

                if (baseline != null)
                {
                    ground.colorRamp =
                        baseline;

                    CaptureRampTransformBaseline(
                        ground.colorRamp,
                        state);

                    RefreshRampMicroAtlas(
                        ground);
                }

                GUI.FocusControl(
                    null);
            }

            GUI.enabled =
                previousEnabled;

            DPT_ResponsiveGUI.EndHorizontal();

            EditorGUI.BeginChangeCheck();

            float oldLabelWidth =
                EditorGUIUtility.labelWidth;

            EditorGUIUtility.labelWidth =
                78f;

            state.hueShift =
                DPT_ResponsiveGUI.Slider(
                    new GUIContent(
                        DPT_Localization.T("Hue"),
                        DPT_Localization.T("Shift every ramp key around the hue wheel. -1 = -180 degrees, 0 = unchanged, +1 = +180 degrees.")),
                    state.hueShift,
                    -1f,
                    1f);

            state.saturationShift =
                DPT_ResponsiveGUI.Slider(
                    new GUIContent(
                        DPT_Localization.T("Saturation"),
                        DPT_Localization.T("Adjust every ramp key relative to its original saturation. -1 = grayscale, 0 = unchanged, +1 = 2x saturation.")),
                    state.saturationShift,
                    -1f,
                    1f);

            state.brightnessShift =
                DPT_ResponsiveGUI.Slider(
                    new GUIContent(
                        DPT_Localization.T("Brightness"),
                        DPT_Localization.T("Shift every ramp key's HSV value. -1 = darkest, 0 = unchanged, +1 = brightest.")),
                    state.brightnessShift,
                    -1f,
                    1f);

            EditorGUIUtility.labelWidth =
                oldLabelWidth;

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(
                    groundLibrary,
                    "Transform Color Ramp");

                ApplyRampTransform(
                    ground,
                    state);
            }

            DPT_ResponsiveGUI.EndVertical();
        }

        private void DrawBiomeQuickPaletteRow()
        {
            List<BiomePreset> activeGroundsList = groundLibrary != null ? groundLibrary.GetActiveBiomes(brushSettings.pipelineMode) : null;
            if (activeGroundsList == null || activeGroundsList.Count == 0)
            {
                return;
            }

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_Localization.T("Biomes:"), DPT_Localization.TextWidth(55, DPT_Localization.T("Biomes:"), GUI.skin.label));

            int totalCount = activeGroundsList.Count;
            int totalGroups = Mathf.Max(1, Mathf.CeilToInt(totalCount / 10f));
            int maxPage = Mathf.Max(0, totalGroups - 1);
            palettePageIndex = Mathf.Clamp(palettePageIndex, 0, maxPage);

            string gxLabel = $"G{palettePageIndex + 1}";
            string gxTip = $"Active Biome Group {palettePageIndex + 1}. Click to switch group or expand in library.";

            if (maxPage > 0)
            {
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("<", DPT_TerrainHotkeys.Tip("palette.Previous", "Previous Biome Group")), PremiumStyles.MiniBtnLeft, DPT_Localization.TextWidth(20, DPT_TerrainHotkeys.Content("<", DPT_TerrainHotkeys.Tip("palette.Previous", "Previous Biome Group")), PremiumStyles.MiniBtnLeft), GUILayout.Height(18)))
                {
                    palettePageIndex = Mathf.Max(0, palettePageIndex - 1);
                }
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content(gxLabel, gxTip), PremiumStyles.MiniBtnMid, DPT_Localization.TextWidth(32, DPT_TerrainHotkeys.Content(gxLabel, gxTip), PremiumStyles.MiniBtnMid), GUILayout.Height(18)))
                {
                    JumpToBiomeGroup(palettePageIndex, totalGroups, totalCount);
                }
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content(">", DPT_TerrainHotkeys.Tip("palette.Next", "Next Biome Group")), PremiumStyles.MiniBtnRight, DPT_Localization.TextWidth(20, DPT_TerrainHotkeys.Content(">", DPT_TerrainHotkeys.Tip("palette.Next", "Next Biome Group")), PremiumStyles.MiniBtnRight), GUILayout.Height(18)))
                {
                    palettePageIndex = Mathf.Min(maxPage, palettePageIndex + 1);
                }
                DPT_ResponsiveGUI.Space(6);
            }
            else
            {
                if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content(gxLabel, gxTip), PremiumStyles.MiniBtn, DPT_Localization.TextWidth(32, DPT_TerrainHotkeys.Content(gxLabel, gxTip), PremiumStyles.MiniBtn), GUILayout.Height(18)))
                {
                    JumpToBiomeGroup(palettePageIndex, totalGroups, totalCount);
                }
                DPT_ResponsiveGUI.Space(6);
            }

            int startIdx = palettePageIndex * 10;
            int countInPage = Mathf.Min(10, totalCount - startIdx);

            for (int slot = 0; slot < 10; slot++)
            {
                int gIdx = startIdx + slot;
                string keyLabel = (slot == 9) ? "0" : (slot + 1).ToString();
                if (slot < countInPage)
                {
                    BiomePreset g = activeGroundsList[gIdx];
                    bool isMulti = brushSettings.enableMultiBiomeBrush && !isPathMode;
                    bool isSelected = isMulti
                        ? brushSettings.multiBiomeSelection.Exists(m => m.biomeID == g.id)
                        : (brushSettings.activeGroundID == g.id);
                    GUI.backgroundColor = isSelected ? DPT_CoreGUI.ButtonBlue : Color.white;
                    GUIStyle style = (slot == 0) ? PremiumStyles.MiniBtnLeft : (slot == 9 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                    string tip = DPT_TerrainHotkeys.Tip("palette.Slot" + slot, $"Select Biome #{g.id:D2}: {g.name}");
                    if (DPT_ResponsiveGUI.Toggle(isSelected, DPT_TerrainHotkeys.Content(keyLabel, tip), style, DPT_Localization.TextWidth(20, DPT_TerrainHotkeys.Content(keyLabel, tip), style), GUILayout.Height(18)) != isSelected)
                    {
                        if (isMulti)
                        {
                            brushSettings.ToggleBiomeInMultiSelect(g.id);
                        }
                        else
                        {
                            brushSettings.activeGroundID = g.id;
                        }
                        editingGroundID = g.id;
                        showGroundEditor = true;
                        SceneView.RepaintAll();
                    }
                }
                else
                {
                    GUI.backgroundColor = new Color(0.7f, 0.7f, 0.7f, 0.4f);
                    GUIStyle style = (slot == 0) ? PremiumStyles.MiniBtnLeft : (slot == 9 ? PremiumStyles.MiniBtnRight : PremiumStyles.MiniBtnMid);
                    DPT_ResponsiveGUI.Label(DPT_Localization.T(keyLabel), style, DPT_Localization.TextWidth(20, DPT_Localization.T(keyLabel), style), GUILayout.Height(18));
                }
            }
            GUI.backgroundColor = Color.white;
            DPT_ResponsiveGUI.FlexibleSpace();
            DPT_ResponsiveGUI.EndHorizontal();
        }

        private void JumpToBiomeGroup(int groupIdx, int totalGroups, int totalCount)
        {
            foldoutGrounds = true;
            while (groupFoldouts.Count <= groupIdx)
            {
                groupFoldouts.Add(true);
            }
            groupFoldouts[groupIdx] = true;

            if (totalGroups > 1)
            {
                GenericMenu menu = new();
                for (int g = 0; g < totalGroups; g++)
                {
                    int grp = g;
                    int sId = grp * 10;
                    int eId = Mathf.Min(totalCount - 1, sId + 9);
                    string item = $"Group {grp + 1} (Biomes #{sId:D2} - #{eId:D2})";
                    menu.AddItem(new GUIContent(DPT_Localization.T(item)), palettePageIndex == grp, () =>
                    {
                        palettePageIndex = grp;
                        foldoutGrounds = true;
                        while (groupFoldouts.Count <= grp)
                        {
                            groupFoldouts.Add(true);
                        }
                        groupFoldouts[grp] = true;
                        Repaint();
                    });
                }
                menu.ShowAsContext();
            }
            Repaint();
        }

        private void DrawGroundsSection(float availableWidth)
        {
            if (groundLibrary == null)
            {
                EnsureLibraryLoaded();
                if (groundLibrary == null)
                {
                    EditorGUILayout.HelpBox(DPT_Localization.T("Loading Ground Library..."), MessageType.Info);
                    return;
                }
            }

            List<BiomePreset> activeGrounds = groundLibrary.GetActiveBiomes(brushSettings.pipelineMode);
            int count = activeGrounds.Count;
            string headerTitle = brushSettings.pipelineMode == SurfacePipelineMode.DirectVertexColor ? "Direct Biomes Palette" : "Terrain Biomes Palette (Textures)";

            Rect headerRect = EditorGUILayout.GetControlRect(false, 22f);
            float textWidth = DPT_CoreGUI.FoldoutHeaderStyle.CalcSize(new GUIContent(DPT_Localization.T(headerTitle))).x + 20f;
            float addWidth = Mathf.Max(100f, PremiumStyles.MiniBtnLeft.CalcSize(new GUIContent(DPT_Localization.T("+ New Biome"))).x);
            float folderWidth = Mathf.Max(130f, PremiumStyles.MiniBtnRight.CalcSize(new GUIContent(DPT_Localization.T("+ Folder Biome"))).x);
            float headerBudget = DPT_ResponsiveGUI.AvailableWidth;
            DPT_ResponsiveRowLayout.PaletteHeaderPlan headerPlan = new(headerBudget, textWidth, addWidth, folderWidth);
            bool headerButtonsBelow = headerPlan.buttonsBelow;
            Rect foldoutRect = new(headerRect.x, headerRect.y, headerButtonsBelow ? headerRect.width : textWidth, headerRect.height);

            foldoutGrounds = EditorGUI.Foldout(foldoutRect, foldoutGrounds, DPT_Localization.T(headerTitle), true, DPT_CoreGUI.FoldoutHeaderStyle);

            Rect buttonRow = headerButtonsBelow ? EditorGUILayout.GetControlRect(false, 22f) : headerRect;
            bool stackHeaderButtons = headerPlan.stackButtons;
            Rect addBtnRect = new(headerButtonsBelow ? buttonRow.x : headerRect.x + textWidth + 10f,
                buttonRow.y + 1f, Mathf.Min(addWidth, buttonRow.width), buttonRow.height - 2f);
            if (GUI.Button(addBtnRect, DPT_Localization.T("+ New Biome"), stackHeaderButtons ? PremiumStyles.MiniBtn : PremiumStyles.MiniBtnLeft))
            {
                _ = AddNewGroundPreset();
            }

            Rect folderRow = stackHeaderButtons ? EditorGUILayout.GetControlRect(false, 22f) : buttonRow;
            Rect folderBtnRect = new(stackHeaderButtons ? folderRow.x : addBtnRect.xMax,
                folderRow.y + 1f, Mathf.Min(folderWidth, folderRow.width), folderRow.height - 2f);
            Event evtHeader = Event.current;
            bool isFolderOverHeader = folderBtnRect.Contains(evtHeader.mousePosition);

            switch (evtHeader.type)
            {
                case EventType.DragUpdated:
                    if (isFolderOverHeader && IsFolderBeingDragged(out _))
                    {
                        DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                        evtHeader.Use();
                    }
                    break;
                case EventType.DragPerform:
                    if (isFolderOverHeader && IsFolderBeingDragged(out string folderPath))
                    {
                        DragAndDrop.AcceptDrag();
                        BiomePreset newBiome = AddNewGroundPreset();
                        if (newBiome != null)
                        {
                            AutoPopulateBiomeFromFolder(newBiome, folderPath);
                        }
                        evtHeader.Use();
                        GUIUtility.ExitGUI();
                    }
                    break;
            }

            if (GUI.Button(folderBtnRect, DPT_TerrainHotkeys.Content("+ Folder Biome", "Drop a texture folder here or click to browse. Automatically creates a new biome with all textures populated from the folder."), stackHeaderButtons ? PremiumStyles.MiniBtn : PremiumStyles.MiniBtnRight))
            {
                string selectedFolder = EditorUtility.OpenFolderPanel("Select Biome Texture Folder", "Assets", "");
                if (!string.IsNullOrEmpty(selectedFolder))
                {
                    if (selectedFolder.StartsWith(Application.dataPath))
                    {
                        selectedFolder = "Assets" + selectedFolder[Application.dataPath.Length..];
                    }
                    BiomePreset newBiome = AddNewGroundPreset();
                    if (newBiome != null)
                    {
                        AutoPopulateBiomeFromFolder(newBiome, selectedFolder);
                        GUIUtility.ExitGUI();
                    }
                }
            }

            if (!foldoutGrounds)
            {
                return;
            }

            _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.Panel);

            int totalGroups = Mathf.Max(1, Mathf.CeilToInt(count / 10f));
            while (groupFoldouts.Count < totalGroups)
            {
                groupFoldouts.Add(true);
            }

            float netWidth = Mathf.Max(1f, DPT_ResponsiveGUI.AvailableWidth);
            int columns = Mathf.Max(1, Mathf.FloorToInt((netWidth + 6f) / 206f));
            float cardWidth = (netWidth - ((columns - 1) * 6f)) / columns;

            for (int b = 0; b < totalGroups; b++)
            {
                int startID = b * 10;
                int endID = Mathf.Min(count - 1, startID + 9);
                bool isHotkeyGroup = palettePageIndex == b;
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                string groupTitle = $"Group {b + 1}: Biomes #{startID:D2} - #{endID:D2}";
                groupFoldouts[b] = DPT_ResponsiveGUI.Foldout(groupFoldouts[b], DPT_Localization.T(groupTitle), true, EditorStyles.foldoutHeader);

                bool activate = DPT_ResponsiveGUI.Toggle(isHotkeyGroup,
                    DPT_TerrainHotkeys.Content(isHotkeyGroup ? "Active" : "Set Active", DPT_TerrainHotkeys.Tips("Set this palette page active.", "palette.Next", "palette.Previous")),
                    EditorStyles.miniButton, GUILayout.Width(Mathf.Max(75f, EditorStyles.miniButton.CalcSize(new GUIContent(DPT_Localization.T("Set Active"))).x)), GUILayout.Height(18));
                if (activate && !isHotkeyGroup) palettePageIndex = b;
                DPT_ResponsiveGUI.EndHorizontal();

                if (groupFoldouts[b])
                {
                    EditorGUILayout.Space(2);
                    int groupStart = b * 10;
                    int groupEnd = Mathf.Min(count, groupStart + 10);

                    for (int i = groupStart; i < groupEnd; i += columns)
                    {
                        _ = DPT_ResponsiveGUI.BeginHorizontal();
                        for (int c = 0; c < columns; c++)
                        {
                            int gIdx = i + c;
                            if (gIdx < groupEnd)
                            {
                                DrawGroundCard(activeGrounds[gIdx], cardWidth, gIdx);
                            }
                            else
                            {
                                DPT_ResponsiveGUI.FlexibleSpace();
                            }
                        }
                        DPT_ResponsiveGUI.EndHorizontal();
                        EditorGUILayout.Space(3);
                    }
                    EditorGUILayout.Space(4);
                }
            }

            DPT_ResponsiveGUI.EndVertical();
            EditorGUILayout.Space(4);
        }

        private void DrawGroundCard(BiomePreset ground, float cardWidth, int groundIndex)
        {
            bool isActiveToPaint = brushSettings.activeGroundID == ground.id;
            bool isBeingEdited = selectedGroundIDs.Contains(ground.id);

            float cardHeight = 72f;
            Rect cardRect = EditorGUILayout.GetControlRect(false, cardHeight, GUILayout.Width(cardWidth));

            Event evt = Event.current;
            bool isHovered = cardRect.Contains(evt.mousePosition);
            EditorGUIUtility.AddCursorRect(cardRect, MouseCursor.Link);
            int controlID = GUIUtility.GetControlID(FocusType.Passive);
            switch (evt.GetTypeForControl(controlID))
            {
                case EventType.MouseDown:
                    if (cardRect.Contains(evt.mousePosition) && evt.button == 0)
                    {
                        dragSourceIndex = groundIndex;
                        GUIUtility.hotControl = controlID;

                        if (evt.control || evt.command)
                        {
                            if (selectedGroundIDs.Contains(ground.id))
                            {
                                if (selectedGroundIDs.Count > 1)
                                {
                                    _ = selectedGroundIDs.Remove(ground.id);
                                }
                            }
                            else
                            {
                                selectedGroundIDs.Add(ground.id);
                            }
                            editingGroundID = ground.id;
                        }
                        else if (evt.shift && selectedGroundIDs.Count > 0)
                        {
                            int min = Mathf.Min(editingGroundID, ground.id);
                            int max = Mathf.Max(editingGroundID, ground.id);
                            for (int id = min; id <= max; id++)
                            {
                                if (!selectedGroundIDs.Contains(id))
                                {
                                    selectedGroundIDs.Add(id);
                                }
                            }
                        }
                        else
                        {
                            selectedGroundIDs.Clear();
                            selectedGroundIDs.Add(ground.id);
                            if (brushSettings.enableMultiBiomeBrush && !isPathMode)
                            {
                                brushSettings.ToggleBiomeInMultiSelect(ground.id);
                            }
                            else
                            {
                                brushSettings.activeGroundID = ground.id;
                            }
                            editingGroundID = ground.id;
                        }

                        palettePageIndex = ground.id / 10;
                        showGroundEditor = true;
                        GUI.FocusControl(null);
                        evt.Use();
                        Repaint();
                        SceneView.RepaintAll();
                    }
                    break;

                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == controlID && dragSourceIndex == groundIndex)
                    {
                        DragAndDrop.PrepareStartDrag();
                        DragAndDrop.SetGenericData("GroundIndex", groundIndex);
                        DragAndDrop.StartDrag($"Move #{ground.id} {ground.name}");
                        evt.Use();
                    }
                    break;

                case EventType.DragUpdated:
                    if (cardRect.Contains(evt.mousePosition))
                    {
                        if (IsFolderBeingDragged(out _))
                        {
                            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                            dragFolderTargetBiomeID = ground.id;
                            evt.Use();
                            Repaint();
                        }
                        else
                        {
                            DragAndDrop.visualMode = DragAndDropVisualMode.Move;
                            dragTargetIndex = groundIndex;
                            evt.Use();
                            Repaint();
                        }
                    }
                    break;

                case EventType.DragPerform:
                    if (cardRect.Contains(evt.mousePosition))
                    {
                        if (IsFolderBeingDragged(out string folderPath))
                        {
                            DragAndDrop.AcceptDrag();
                            AutoPopulateBiomeFromFolder(ground, folderPath);
                            dragFolderTargetBiomeID = -1;
                            GUIUtility.hotControl = 0;
                            evt.Use();
                            Repaint();
                            GUIUtility.ExitGUI();
                        }
                        else
                        {
                            DragAndDrop.AcceptDrag();
                            object data = DragAndDrop.GetGenericData("GroundIndex");
                            if (data is int srcIdx && srcIdx != groundIndex)
                            {
                                ReorderGroundPresets(srcIdx, groundIndex);
                            }
                            dragSourceIndex = -1;
                            dragTargetIndex = -1;
                            GUIUtility.hotControl = 0;
                            evt.Use();
                            Repaint();
                        }
                    }
                    break;

                case EventType.DragExited:
                case EventType.MouseUp:
                    if (GUIUtility.hotControl == controlID)
                    {
                        GUIUtility.hotControl = 0;
                        dragSourceIndex = -1;
                        dragTargetIndex = -1;
                    }
                    dragFolderTargetBiomeID = -1;
                    break;
            }

            bool inScatter = brushSettings.enableMultiBiomeBrush && !isPathMode && brushSettings.IsBiomeInMultiSelect(ground.id);
            Color bgCol = EditorGUIUtility.isProSkin ? new Color(0.13f, 0.13f, 0.14f, 1f) : new Color(0.92f, 0.92f, 0.93f, 1f);
            if (dragFolderTargetBiomeID == ground.id)
            {
                bgCol = EditorGUIUtility.isProSkin ? new Color(0.10f, 0.22f, 0.28f, 1f) : new Color(0.85f, 0.95f, 1f, 1f);
            }
            else if (inScatter)
            {
                bgCol = EditorGUIUtility.isProSkin ? new Color(0.12f, 0.16f, 0.18f, 1f) : new Color(0.85f, 0.93f, 0.96f, 1f);
            }
            else if (isActiveToPaint)
            {
                bgCol = EditorGUIUtility.isProSkin ? new Color(0.14f, 0.16f, 0.14f, 1f) : new Color(0.88f, 0.94f, 0.88f, 1f);
            }
            else if (isBeingEdited)
            {
                bgCol = EditorGUIUtility.isProSkin ? new Color(0.14f, 0.15f, 0.17f, 1f) : new Color(0.88f, 0.91f, 0.95f, 1f);
            }
            else if (isHovered)
            {
                bgCol = EditorGUIUtility.isProSkin ? new Color(0.16f, 0.16f, 0.18f, 1f) : new Color(0.95f, 0.95f, 0.96f, 1f);
            }

            EditorGUI.DrawRect(cardRect, bgCol);
            Color borderCol = new(0.22f, 0.22f, 0.24f, 1f);
            if (dragFolderTargetBiomeID == ground.id)
            {
                borderCol = DPT_CoreGUI.BrandCyan;
            }
            else if (inScatter)
            {
                borderCol = DPT_CoreGUI.BrandCyan;
            }
            else if (isActiveToPaint)
            {
                borderCol = DPT_CoreGUI.VividStartGreen;
            }
            else if (isBeingEdited)
            {
                borderCol = DPT_CoreGUI.BrandCyan;
            }
            else if (isHovered)
            {
                borderCol = new Color(0.35f, 0.45f, 0.6f, 1f);
            }

            DrawCardBorder(cardRect, borderCol, (isActiveToPaint || inScatter || dragFolderTargetBiomeID == ground.id) ? 2 : 1);
            if (DragAndDrop.visualMode == DragAndDropVisualMode.Move && dragTargetIndex == groundIndex)
            {
                EditorGUI.DrawRect(new Rect(cardRect.x, cardRect.y, 3f, cardRect.height), DPT_CoreGUI.BrandCyan);
            }
            float padX = 6f;
            float padY = 5f;
            string idStr = $"#{ground.id:D2}";

            GUIStyle idChipStyle = new(EditorStyles.miniBoldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 9,
                normal = { textColor = inScatter ? DPT_CoreGUI.BrandCyan : (isActiveToPaint ? DPT_CoreGUI.VividStartGreen : (isBeingEdited ? DPT_CoreGUI.BrandCyan : new Color(0.7f, 0.7f, 0.75f))) }
            };
            Rect idRect = new(cardRect.x + padX, cardRect.y + padY, 28f, 15f);
            EditorGUI.DrawRect(idRect, EditorGUIUtility.isProSkin ? new Color(0.08f, 0.08f, 0.09f, 0.85f) : new Color(0.8f, 0.8f, 0.82f));
            GUI.Label(idRect, DPT_Localization.T(idStr), idChipStyle);
            GUIStyle nameStyle = new(EditorStyles.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize = 11,
                normal = { textColor = EditorGUIUtility.isProSkin ? new Color(0.92f, 0.92f, 0.94f) : new Color(0.1f, 0.1f, 0.1f) }
            };
            bool showScatterBadges = brushSettings.enableMultiBiomeBrush && !isPathMode;
            float nameW = cardWidth - (padX * 2) - 34f - ((isActiveToPaint || showScatterBadges) ? 58f : 0f);
            Rect nameRect = new(cardRect.x + padX + 32f, cardRect.y + padY - 1f, nameW, 16f);
            GUI.Label(nameRect, ground.name, nameStyle);
            if (showScatterBadges)
            {
                Rect scatterBadgeRect = new(cardRect.xMax - padX - 56f, cardRect.y + padY, 56f, 14f);
                if (inScatter)
                {
                    EditorGUI.DrawRect(scatterBadgeRect, new Color(0.08f, 0.32f, 0.42f, 0.9f));
                    GUIStyle scTxtStyle = new(EditorStyles.miniBoldLabel)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        fontSize = 9,
                        normal = { textColor = new Color(0.3f, 0.95f, 1.0f) }
                    };
                    GUI.Label(scatterBadgeRect, DPT_Localization.T("SCATTER"), scTxtStyle);
                }
                else
                {
                    EditorGUI.DrawRect(scatterBadgeRect, EditorGUIUtility.isProSkin ? new Color(0.18f, 0.18f, 0.2f, 0.7f) : new Color(0.8f, 0.8f, 0.82f));
                    GUIStyle scTxtStyle = new(EditorStyles.miniLabel)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        fontSize = 9,
                        normal = { textColor = EditorGUIUtility.isProSkin ? new Color(0.6f, 0.6f, 0.65f) : new Color(0.4f, 0.4f, 0.4f) }
                    };
                    GUI.Label(scatterBadgeRect, DPT_Localization.T("+ ADD"), scTxtStyle);
                }
            }
            else if (isActiveToPaint)
            {
                Rect activeRect = new(cardRect.xMax - padX - 44f, cardRect.y + padY, 44f, 14f);
                EditorGUI.DrawRect(activeRect, new Color(0.1f, 0.35f, 0.15f, 0.9f));
                GUIStyle activeTxtStyle = new(EditorStyles.miniBoldLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 9,
                    normal = { textColor = new Color(0.4f, 1.8f, 0.5f) }
                };
                GUI.Label(activeRect, DPT_Localization.T("ACTIVE"), activeTxtStyle);
            }
            float rampY = cardRect.y + 24f;
            float rampH = 20f;
            float rampW = cardWidth - (padX * 2);
            Rect rampRect = new(cardRect.x + padX, rampY, rampW, rampH);
            EditorGUI.DrawRect(new Rect(rampRect.x - 1, rampRect.y - 1, rampRect.width + 2, rampRect.height + 2), new Color(0.08f, 0.08f, 0.08f, 0.95f));

            float footY = cardRect.y + 48f;
            float footH = 18f;
            float pillW = (rampW - 6f) * 0.5f;
            GUIStyle footStyle = new(EditorStyles.miniLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                richText = true,
                fontSize = 10,
                normal = { textColor = EditorGUIUtility.isProSkin ? new Color(0.75f, 0.75f, 0.8f) : new Color(0.2f, 0.2f, 0.2f) }
            };

            if (brushSettings.pipelineMode == SurfacePipelineMode.DirectVertexColor)
            {
                EditorGUI.DrawRect(rampRect, ground.directBaseColor);
            }
            else
            {
                DrawGradientRampPreview(rampRect, ground.colorRamp, ground.id);
            }

            Rect scaleRect = new(cardRect.x + padX, footY, pillW, footH);
            EditorGUI.DrawRect(scaleRect, EditorGUIUtility.isProSkin ? new Color(0.09f, 0.09f, 0.1f, 0.7f) : new Color(0.85f, 0.85f, 0.87f));
            GUI.Label(scaleRect, DPT_Localization.T($"Scale: <b>{ground.tilingScale:0.###}x</b>"), footStyle);

            Rect roughRect = new(cardRect.x + padX + pillW + 6f, footY, pillW, footH);
            EditorGUI.DrawRect(roughRect, EditorGUIUtility.isProSkin ? new Color(0.09f, 0.09f, 0.1f, 0.7f) : new Color(0.85f, 0.85f, 0.87f));
            GUI.Label(roughRect, DPT_Localization.T($"Smooth: <b>{1.0f - ground.roughness:F2}</b>"), footStyle);
        }

        private static void DrawCardBorder(Rect r, Color col, int thickness)
        {
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, thickness), col);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - thickness, r.width, thickness), col);
            EditorGUI.DrawRect(new Rect(r.x, r.y, thickness, r.height), col);
            EditorGUI.DrawRect(new Rect(r.xMax - thickness, r.y, thickness, r.height), col);
        }

        private void ReorderGroundPresets(int fromIndex, int toIndex)
        {
            if (groundLibrary == null)
            {
                return;
            }

            if (!groundLibrary.ReorderBiome(fromIndex, toIndex, brushSettings.pipelineMode))
            {
                return;
            }

            brushSettings.activeGroundID = toIndex;
            RemapGenerationBiomeSelections(id => id == fromIndex ? toIndex :
                fromIndex < toIndex && id > fromIndex && id <= toIndex ? id - 1 :
                fromIndex > toIndex && id >= toIndex && id < fromIndex ? id + 1 : id);
            editingGroundID = toIndex;
            palettePageIndex = toIndex / 10;

            ClearTextureCache();
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static GUIStyle compactBiomePanel;
        private static GUIStyle CompactBiomePanel => compactBiomePanel ??= new GUIStyle(PremiumStyles.InnerPanel)
        {
            padding = new RectOffset(8, 8, 5, 5),
            margin = new RectOffset(2, 2, 2, 2)
        };

        private void DrawSelectedGroundEditor()
        {
            List<BiomePreset> selectedPresets = new();
            foreach (int id in selectedGroundIDs)
            {
                BiomePreset p = groundLibrary.GetBiomeByID(id, brushSettings.pipelineMode);
                if (p != null)
                {
                    selectedPresets.Add(p);
                }
            }

            if (selectedPresets.Count == 0)
            {
                return;
            }

            if (selectedPresets.Count > 1)
            {
                DrawMultiGroundEditor(selectedPresets);
                return;
            }

            BiomePreset ground = selectedPresets[0];
            string title = $"Biome Inspector: #{ground.id} - {ground.name}";
            showGroundEditor = EditorGUI.Foldout(EditorGUILayout.GetControlRect(false), showGroundEditor, DPT_Localization.T(title), true, DPT_CoreGUI.FoldoutHeaderStyle);
            if (!showGroundEditor)
            {
                return;
            }

            _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.Panel);
            if (groundLibrary != null)
            {
                Undo.RecordObject(groundLibrary, "Edit Biome Settings");
            }
            float oldLabelWidth = EditorGUIUtility.labelWidth;
            _ = DPT_ResponsiveGUI.BeginHorizontal();
            DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Biome Name:", "Display name for this Biome preset."), DPT_Localization.TextWidth(85, DPT_TerrainHotkeys.Content("Biome Name:", "Display name for this Biome preset."), GUI.skin.label));
            ground.name = DPT_ResponsiveGUI.TextField(ground.name, GUILayout.MinWidth(100), GUILayout.MaxWidth(200));
            DrawAutoFolderButton(ground);
            DPT_ResponsiveGUI.Space(4);
            if (DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Duplicate", "Creates an exact clone of this Biome preset in the library."), PremiumStyles.MiniBtn, GUILayout.ExpandWidth(false)))
            {
                DuplicateGroundPreset(ground);
            }
            int totalCount = groundLibrary.GetActiveBiomes(brushSettings.pipelineMode).Count;
            if (totalCount > 1 && DPT_ResponsiveGUI.Button(DPT_TerrainHotkeys.Content("Delete", "Deletes this Biome preset and shifts subsequent biome IDs down."), PremiumStyles.MiniBtn, GUILayout.ExpandWidth(false)))
            {
                DeleteGroundPreset(ground);
                GUIUtility.ExitGUI();
            }
            DPT_ResponsiveGUI.FlexibleSpace();
            DPT_ResponsiveGUI.EndHorizontal();

            if (brushSettings.pipelineMode == SurfacePipelineMode.DirectVertexColor)
            {
                EditorGUILayout.Space(4);
                _ = DPT_ResponsiveGUI.BeginVertical(CompactBiomePanel);

                EditorGUI.BeginChangeCheck();
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.Label(DPT_TerrainHotkeys.Content("Direct RGB:", "Base color written directly to mesh vertex colors (mesh.colors32)."), DPT_Localization.TextWidth(85, DPT_TerrainHotkeys.Content("Direct RGB:", "Base color written directly to mesh vertex colors (mesh.colors32)."), GUI.skin.label));
                ground.directBaseColor = DPT_ResponsiveGUI.ColorField(ground.directBaseColor, GUILayout.MinWidth(140), GUILayout.MaxWidth(220));
                DPT_TooltipHelper.Set("Direct RGB: Base color written directly to mesh vertex colors (mesh.colors32).");
                DPT_ResponsiveGUI.Space(12);
                ground.enableBoundaryBlend = DPT_ResponsiveGUI.ToggleLeft(DPT_TerrainHotkeys.Content("Auto Seam Blend", "Automatically offsets Feature ID at biome borders for seamless edge blending."), ground.enableBoundaryBlend, GUILayout.MinWidth(140), GUILayout.MaxWidth(200));
                DPT_TooltipHelper.Set("Auto Seam Blend: Automatically offsets Feature ID at biome borders for seamless edge blending.");
                DPT_ResponsiveGUI.FlexibleSpace();
                DPT_ResponsiveGUI.EndHorizontal();

                EditorGUILayout.Space(4);
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                EditorGUIUtility.labelWidth = 75f;
                float currSmooth = 1.0f - ground.roughness;
                float newSmooth = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Smoothness", "PBR surface smoothness (0 = Matte Rough, 1 = Mirror Gloss)."), currSmooth, 0f, 1f, GUILayout.MinWidth(140), GUILayout.MaxWidth(260));
                ground.roughness = 1.0f - newSmooth;
                DPT_TooltipHelper.Set("Smoothness: PBR surface smoothness / gloss (0 = Matte Rough, 1 = Mirror Gloss).");
                DPT_ResponsiveGUI.Space(12);
                ground.metallic = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Metallic", "PBR metallic reflectivity (0 = Dielectric, 1 = Pure Metal)."), ground.metallic, 0f, 1f, GUILayout.MinWidth(140), GUILayout.MaxWidth(260));
                DPT_TooltipHelper.Set("Metallic: PBR metallic reflectivity (0 = Non-Metal, 1 = Pure Metal).");
                DPT_ResponsiveGUI.FlexibleSpace();
                DPT_ResponsiveGUI.EndHorizontal();

                _ = DPT_ResponsiveGUI.BeginHorizontal();
                EditorGUIUtility.labelWidth = 75f;
                ground.ambientOcclusion = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("AO Strength", "Ambient occlusion contrast multiplier applied to this ground biome."), ground.ambientOcclusion, 0f, 1f, GUILayout.MinWidth(140), GUILayout.MaxWidth(260));
                DPT_TooltipHelper.Set("AO Strength: Ambient occlusion contrast multiplier applied to this ground biome.");
                DPT_ResponsiveGUI.Space(12);
                ground.parallaxDepthScale = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Parallax", "How much of this biome's height variation the parallax effect uses (0 = flat, 1 = default, 2 = deep relief)."), ground.parallaxDepthScale, 0f, 2f, GUILayout.MinWidth(140), GUILayout.MaxWidth(260));
                DPT_TooltipHelper.Set("Parallax: How much of this biome's height variation the parallax effect uses (0 = flat, 1 = full depth). Independent of AO Strength.");
                DPT_ResponsiveGUI.Space(12);
                ground.emissiveIntensity = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content("Emissive", "Emissive glow multiplier for painted ground vertices (0 = Off, 1 = Full Glow)."), ground.emissiveIntensity, 0f, 1f, GUILayout.MinWidth(140), GUILayout.MaxWidth(260));
                DPT_TooltipHelper.Set("Emissive: Emissive glow intensity multiplier for painted ground vertices (0 = Off, 1 = Full Glow).");
                DPT_ResponsiveGUI.Space(8);
                EditorGUIUtility.labelWidth = 40f;
                ground.enablePulse = DPT_ResponsiveGUI.Toggle(DPT_TerrainHotkeys.Content("Pulse", "When enabled, painted ground vertices will rhythmically pulse with emissive light."), ground.enablePulse, GUILayout.Width(60));
                DPT_TooltipHelper.Set("Pulse: When enabled, painted ground vertices will rhythmically pulse with emissive light.");
                DPT_ResponsiveGUI.FlexibleSpace();
                DPT_ResponsiveGUI.EndHorizontal();

                _ = DPT_ResponsiveGUI.BeginHorizontal();
                EditorGUIUtility.labelWidth = 75f;
                ground.tilingScale = DrawBalancedBiomeScaleSlider(DPT_TerrainHotkeys.Content("Scale", "UV scale multiplier stored in UV3. The slider is logarithmically balanced around 1x for finer control below and above the default scale."), ground.tilingScale, 0.1f, 10f, GUILayout.MinWidth(140), GUILayout.MaxWidth(260));
                DPT_TooltipHelper.Set("Scale: UV scale multiplier stored in UV3.");
                DPT_ResponsiveGUI.FlexibleSpace();
                DPT_ResponsiveGUI.EndHorizontal();

                if (EditorGUI.EndChangeCheck())
                {
                    ground.InitDefaultGradient(ground.directBaseColor, ground.directBaseColor);
                    EditorUtility.SetDirty(groundLibrary);
                    SceneView.RepaintAll();
                }

                DPT_ResponsiveGUI.EndVertical();
            }
            else
            {
                EditorGUILayout.Space(4);
                _ = DPT_ResponsiveGUI.BeginVertical(CompactBiomePanel);
                DPT_ResponsiveGUI.Label(DPT_Localization.T("Texture Sources"), EditorStyles.miniBoldLabel);

                DrawBiomeFieldRow(r =>
                {
                    EditorGUI.BeginChangeCheck();
                    ground.sourceRGBTexture = (Texture2D)EditorGUI.ObjectField(r,
                        DPT_TerrainHotkeys.Content("Source RGB:", "Full-color diffuse/albedo source used to auto-generate the Color Ramp and processed Detail texture."), ground.sourceRGBTexture, typeof(Texture2D), false);

                    if (EditorGUI.EndChangeCheck() && ground.sourceRGBTexture != null)
                    {
                        if (DPT_SurfaceGradientUtility.ExtractGradientAndHeightmap(
                            ground.sourceRGBTexture,
                            ground,
                            autoRampAsFixed))
                        {
                            if (gradientTextureCache.TryGetValue(ground.id, out Texture2D tex))
                            {
                                DestroyImmediate(tex);
                                _ = gradientTextureCache.Remove(ground.id);
                            }

                            EditorUtility.SetDirty(groundLibrary);
                            AutoCompileAndBindLibrary();
                        }
                    }

                }, r =>
                {
                    EditorGUI.BeginChangeCheck();
                    ground.detailTexture = (Texture2D)EditorGUI.ObjectField(r,
                        DPT_TerrainHotkeys.Content("Generated Tex:", "Generated detail texture used by the terrain shader."), ground.detailTexture, typeof(Texture2D), false);

                    if (EditorGUI.EndChangeCheck())
                    {
                        EditorUtility.SetDirty(groundLibrary);
                        AutoCompileAndBindLibrary();
                        SceneView.RepaintAll();
                    }

                });

                EditorGUI.BeginChangeCheck();
                bool newInvert = DPT_ResponsiveGUI.Toggle(
                    ground.invertHeight,
                    new GUIContent(
                        DPT_Localization.T("Invert Height"),
                        DPT_Localization.T("Flips generated height extraction so dark areas become peaks and bright areas become pits.")),
                    GUILayout.ExpandWidth(false));

                if (EditorGUI.EndChangeCheck())
                {
                    ground.invertHeight = newInvert;

                    if (ground.sourceRGBTexture != null)
                    {
                        if (DPT_SurfaceGradientUtility.ExtractGradientAndHeightmap(
                            ground.sourceRGBTexture,
                            ground,
                            autoRampAsFixed))
                        {
                            if (gradientTextureCache.TryGetValue(ground.id, out Texture2D tex))
                            {
                                DestroyImmediate(tex);
                                _ = gradientTextureCache.Remove(ground.id);
                            }

                            EditorUtility.SetDirty(groundLibrary);
                            AutoCompileAndBindLibrary();
                        }
                    }
                    else
                    {
                        EditorUtility.SetDirty(groundLibrary);
                    }
                }

                DPT_ResponsiveGUI.EndVertical();
                EditorGUILayout.Space(4);
                _ = DPT_ResponsiveGUI.BeginVertical(CompactBiomePanel);
                DPT_ResponsiveGUI.Label(DPT_Localization.T("Colour"), EditorStyles.miniBoldLabel);
                bool hasTexture = ground.detailTexture != null || ground.sourceRGBTexture != null;

                if (hasTexture)
                {
                    _ = DPT_ResponsiveGUI.BeginHorizontal();

                    DPT_ResponsiveGUI.Label(
                        new GUIContent(
                            DPT_Localization.T("Color Ramp:"),
                            DPT_Localization.T("Vibrant gradient evaluated across micro-detail levels (Left = Deep shadow crevices, Right = Surface highlights).")),
                        DPT_Localization.TextWidth(85, new GUIContent(
                            DPT_Localization.T("Color Ramp:"),
                            DPT_Localization.T("Vibrant gradient evaluated across micro-detail levels (Left = Deep shadow crevices, Right = Surface highlights).")), GUI.skin.label));

                    EditorGUI.BeginChangeCheck();
                    ground.colorRamp = DPT_ResponsiveGUI.GradientField(
                        ground.colorRamp,
                        GUILayout.MinWidth(140),
                        GUILayout.MaxWidth(320));

                    if (EditorGUI.EndChangeCheck())
                    {
                        if (ground.colorRamp != null)
                        {
                            GradientColorKey[] cKeys = ground.colorRamp.colorKeys;
                            GradientAlphaKey[] aKeys = ground.colorRamp.alphaKeys;

                            if (cKeys != null && cKeys.Length > 8)
                            {
                                Array.Resize(ref cKeys, 8);
                                ground.colorRamp.colorKeys = cKeys;
                            }

                            if (aKeys != null && aKeys.Length > 8)
                            {
                                Array.Resize(ref aKeys, 8);
                                ground.colorRamp.alphaKeys = aKeys;
                            }
                        }

                        if (gradientTextureCache.TryGetValue(ground.id, out Texture2D tex))
                        {
                            DestroyImmediate(tex);
                            _ = gradientTextureCache.Remove(ground.id);
                        }

                        EditorUtility.SetDirty(groundLibrary);

                        QueueTargetMicroAtlasCompileAfterInteraction();
                    }

                    DPT_ResponsiveGUI.Space(8);
                    GUI.backgroundColor = DPT_CoreGUI.ButtonGreen;

                    if (DPT_ResponsiveGUI.Button(
                        new GUIContent(
                            DPT_Localization.T("Auto Generate"),
                            DPT_Localization.T("Regenerates Color Ramp and Detail using Source RGB and the current Normal, AO, Smoothness, Metallic, Emissive and Parallax strengths. Zero excludes the corresponding source map from generation.")),
                        EditorStyles.miniButton,
                        DPT_Localization.TextWidth(110, new GUIContent(
                            DPT_Localization.T("Auto Generate"),
                            DPT_Localization.T("Regenerates Color Ramp and Detail using Source RGB and the current Normal, AO, Smoothness, Metallic, Emissive and Parallax strengths. Zero excludes the corresponding source map from generation.")), EditorStyles.miniButton),
                        GUILayout.Height(18)))
                    {
                        if (ground.sourceRGBTexture != null)
                        {
                            if (DPT_SurfaceGradientUtility.ExtractGradientAndHeightmap(
                                ground.sourceRGBTexture,
                                ground,
                                autoRampAsFixed))
                            {
                                if (gradientTextureCache.TryGetValue(
                                    ground.id,
                                    out Texture2D tex))
                                {
                                    DestroyImmediate(tex);
                                    _ = gradientTextureCache.Remove(ground.id);
                                }

                                EditorUtility.SetDirty(groundLibrary);
                                AutoCompileAndBindLibrary();
                            }
                        }
                        else
                        {
                            _ = EditorUtility.DisplayDialog(
                                DPT_Localization.T("No Source RGB Texture"),
                                DPT_Localization.T("Please assign an RGB Texture into the 'Source RGB' field first."),
                                DPT_Localization.T("OK"));
                        }
                    }

                    GUI.backgroundColor = Color.white;
                    DPT_TooltipHelper.Set(
                        "Auto Generate: Regenerates Color Ramp and Detail using Source RGB and the current Normal, AO, Smoothness, Metallic, Emissive and Parallax strengths. Zero excludes the corresponding source map from generation.");

                    DPT_ResponsiveGUI.Space(6);
                    autoRampAsFixed = DPT_ResponsiveGUI.Toggle(
                        autoRampAsFixed,
                        new GUIContent(
                            DPT_Localization.T("Fixed"),
                            DPT_Localization.T("Checked = stepped/fixed ramp. Unchecked = smooth blended ramp.")),
                        GUILayout.ExpandWidth(false));

                    DPT_TooltipHelper.Set(
                        "Fixed Mode: Checked = Fixed stepped bands, unchecked = smooth Blend mode.");

                    DPT_ResponsiveGUI.FlexibleSpace();
                    DPT_ResponsiveGUI.EndHorizontal();

                    DrawRampTransformControls(
                        ground);
                }
                else
                {
                    _ = DPT_ResponsiveGUI.BeginHorizontal();

                    DPT_ResponsiveGUI.Label(
                        new GUIContent(
                            DPT_Localization.T("Base Color:"),
                            DPT_Localization.T("Flat surface tint color used when no RGB/Detail texture is assigned.")),
                        DPT_Localization.TextWidth(85, new GUIContent(
                            DPT_Localization.T("Base Color:"),
                            DPT_Localization.T("Flat surface tint color used when no RGB/Detail texture is assigned.")), GUI.skin.label));

                    EditorGUI.BeginChangeCheck();
                    Color currentFlatCol =
                        ground.colorRamp != null
                            ? ground.colorRamp.Evaluate(0.5f)
                            : Color.white;

                    Color newFlatCol = DPT_ResponsiveGUI.ColorField(
                        currentFlatCol,
                        GUILayout.MinWidth(140),
                        GUILayout.MaxWidth(220));

                    if (EditorGUI.EndChangeCheck())
                    {
                        ground.InitDefaultGradient(newFlatCol, newFlatCol);
                        ground.directBaseColor = newFlatCol;

                        if (gradientTextureCache.TryGetValue(
                            ground.id,
                            out Texture2D tex))
                        {
                            DestroyImmediate(tex);
                            _ = gradientTextureCache.Remove(ground.id);
                        }

                        EditorUtility.SetDirty(groundLibrary);

                        QueueTargetMicroAtlasCompileAfterInteraction();
                    }

                    DPT_TooltipHelper.Set("Base Color: Flat surface color for this biome.");
                    DPT_ResponsiveGUI.FlexibleSpace();
                    DPT_ResponsiveGUI.EndHorizontal();
                }
                DPT_ResponsiveGUI.EndVertical();
                EditorGUILayout.Space(4);
                _ = DPT_ResponsiveGUI.BeginVertical(CompactBiomePanel);
                DPT_ResponsiveGUI.Label(DPT_Localization.T("Surface Maps"), EditorStyles.miniBoldLabel);
                EditorGUI.BeginChangeCheck();
                DrawBiomeFieldRow(
                    r => ground.sourceHeightTexture = (Texture2D)EditorGUI.ObjectField(r, DPT_TerrainHotkeys.Content("Source Height:", "Original height/displacement texture detected by Auto Folder. Kept as a source reference and does not replace generated Detail."), ground.sourceHeightTexture, typeof(Texture2D), false),
                    r => ground.normalMap = (Texture2D)EditorGUI.ObjectField(r, DPT_TerrainHotkeys.Content("Normal:", "Optional tangent-space normal map."), ground.normalMap, typeof(Texture2D), false));
                ground.emissiveMaskMap = (Texture2D)DPT_ResponsiveGUI.ObjectField(DPT_TerrainHotkeys.Content("Emissive:", "Optional emission mask. When a Metallic or packed PBR map is also assigned, this mask controls both emission and metallic coverage."), ground.emissiveMaskMap, typeof(Texture2D), false);

                bool commonMapChanged = EditorGUI.EndChangeCheck();
                if (commonMapChanged)
                {
                    EditorUtility.SetDirty(groundLibrary);
                    AutoCompileAndBindLibrary();
                    SceneView.RepaintAll();
                }
                EditorGUILayout.Space(3);
                bool previouslyHadMetalTexture = ground.HasMetallicTexture;
                EditorGUI.BeginChangeCheck();

                DrawBiomeFieldRow(
                    r => ground.pbrInputMode = (PBRTextureInputMode)EditorGUI.Popup(r, DPT_TerrainHotkeys.Content("PBR Mode:", "Use separate Metallic/Smoothness/AO maps or one packed PBR map."), (int)ground.pbrInputMode, Array.ConvertAll(Enum.GetNames(typeof(PBRTextureInputMode)), n => new GUIContent(DPT_Localization.T(ObjectNames.NicifyVariableName(n))))),
                    r => { if (ground.pbrInputMode == PBRTextureInputMode.PackedTexture) ground.packedMapping = (PackedChannelMapping)EditorGUI.Popup(r, DPT_TerrainHotkeys.Content("Mapping:", "Packed channel mapping format. MRAO + Height (B): R metallic, G AO, B height, A smoothness. Auto Generate uses B as its height source, weighted by Parallax."), (int)ground.packedMapping, Array.ConvertAll((PackedChannelMapping[])Enum.GetValues(typeof(PackedChannelMapping)), n => new GUIContent(DPT_Localization.EnumDisplayText(n)))); });
                if (ground.pbrInputMode == PBRTextureInputMode.PackedTexture)
                    ground.packedPBRMap = (Texture2D)DPT_ResponsiveGUI.ObjectField(DPT_TerrainHotkeys.Content("Packed PBR:", "Packed surface map containing Metallic, AO and Smoothness/Roughness channels."), ground.packedPBRMap, typeof(Texture2D), false);
                else
                {
                    DrawBiomeFieldRow(
                        r => ground.metallicMap = (Texture2D)EditorGUI.ObjectField(r, DPT_TerrainHotkeys.Content("Metallic:", "Optional separate grayscale metallic map."), ground.metallicMap, typeof(Texture2D), false),
                        r => ground.smoothnessMap = (Texture2D)EditorGUI.ObjectField(r, DPT_TerrainHotkeys.Content("Smooth/Rough:", "Optional separate smoothness or roughness map."), ground.smoothnessMap, typeof(Texture2D), false));
                    DrawBiomeFieldRow(
                        r => ground.occlusionMap = (Texture2D)EditorGUI.ObjectField(r, DPT_TerrainHotkeys.Content("AO:", "Optional separate ambient occlusion map."), ground.occlusionMap, typeof(Texture2D), false),
                        r => ground.isRoughnessMap = DPT_ResponsiveGUI.ToggleButton(r, DPT_TerrainHotkeys.Content("Roughness", "Checked when the supplied texture stores roughness rather than smoothness."), ground.isRoughnessMap));
                }

                if (EditorGUI.EndChangeCheck())
                {
                    ground.UpdateMetallicTextureDefault(previouslyHadMetalTexture);

                    EditorUtility.SetDirty(groundLibrary);
                    AutoCompileAndBindLibrary();
                    SceneView.RepaintAll();
                }

                DPT_ResponsiveGUI.EndVertical();
                _ = DPT_ResponsiveGUI.BeginVertical(CompactBiomePanel);
                DPT_ResponsiveGUI.Label(DPT_Localization.T("Surface Properties"), EditorStyles.miniBoldLabel);
                EditorGUILayout.Space(4);
                int oldMicroAtlasSignature = GetBiomeMicroAtlasParameterSignature(ground);
                float oldEmInt = ground.emissiveIntensity;
                bool oldPulse = ground.enablePulse;
                float oldSeamBlend = ground.seamBlendStrength;

                EditorGUI.BeginChangeCheck();
                bool hasMetalTexture = ground.HasMetallicTexture;
                bool hasSmoothTexture = (ground.pbrInputMode == PBRTextureInputMode.PackedTexture && ground.packedPBRMap != null) ||
                                        (ground.pbrInputMode == PBRTextureInputMode.SeparateTextures && ground.smoothnessMap != null);
                DrawBiomeFieldRow(
                    r => ground.tilingScale = DrawBalancedBiomeScaleSlider(r, DPT_TerrainHotkeys.Content("Scale", "World-space UV tiling frequency. Lower values make textures larger; higher values make them smaller. The slider is logarithmically balanced around 1x."), ground.tilingScale, BiomePreset.MinTextureTilingScale, 10f),
                    r => ground.ambientOcclusion = EditorGUI.Slider(r, DPT_TerrainHotkeys.Content("AO Strength", "Ambient occlusion contrast multiplier applied to this ground biome."), ground.ambientOcclusion, 0f, 1f));
                DrawBiomeFieldRow(
                    r => ground.parallaxDepthScale = EditorGUI.Slider(r, DPT_TerrainHotkeys.Content("Parallax", "How much of this biome's height variation the parallax effect uses (0 = flat, 1 = default, 2 = deep relief)."), ground.parallaxDepthScale, 0f, 2f),
                    r => { if (ground.normalMap != null) ground.normalStrength = EditorGUI.Slider(r, DPT_TerrainHotkeys.Content("Normal", "Normal map intensity for this ground biome (0 = Flat, 1 = Default, 2 = Strong)."), ground.normalStrength, 0f, 2f); });
                DrawBiomeFieldRow(
                    r => ground.roughness = 1f - EditorGUI.Slider(r, DPT_TerrainHotkeys.Content("Smoothness", hasSmoothTexture ? "PBR surface smoothness multiplier (1 = 100% of texture, up to 2 to boost/override)." : "PBR surface smoothness (0 = Matte Rough, 1 = Mirror Gloss)."), 1f-ground.roughness, 0f, hasSmoothTexture ? 2f : 1f),
                    r => ground.metallic = EditorGUI.Slider(r, DPT_TerrainHotkeys.Content("Metallic", hasMetalTexture ? "Texture Metallic multiplier (1 = 100% of texture, up to 2 to boost/override)." : "PBR metallic reflectivity (0 = Non-Metal, 1 = Pure Metal)."), ground.metallic, 0f, hasMetalTexture ? 2f : 1f));
                DrawBiomeFieldRow(
                    r => ground.emissiveIntensity = EditorGUI.Slider(r, DPT_TerrainHotkeys.Content("Emissive", "Emissive glow multiplier for painted ground vertices (0 = Off, 1 = Full Glow)."), ground.emissiveIntensity, 0f, 1f),
                    r => ground.antiTilingAmount = EditorGUI.Slider(r, DPT_TerrainHotkeys.Content("Anti-Tiling", "Procedural UV rotation patches and variation to break up repetition (0 = Off, 1 = Max)."), ground.antiTilingAmount, 0f, 1f));
                _ = DPT_ResponsiveGUI.BeginHorizontal();
                ground.textureRotation = DrawBiomeRotationPopup(Mathf.Clamp(ground.textureRotation, 0, 3), "Texture orientation: 0, 90, 180 or 270 degrees clockwise. Duplicated biomes retain the same texture-array slice.");
                ground.enablePulse = DPT_ResponsiveGUI.Toggle(DPT_TerrainHotkeys.Content("Pulse", "When enabled, painted ground vertices will rhythmically pulse with emissive light."), ground.enablePulse);
                DPT_ResponsiveGUI.FlexibleSpace();
                DPT_ResponsiveGUI.EndHorizontal();
                ground.enableTileRotation = ground.antiTilingAmount > .001f;
                DrawBiomeFieldRow(
                    r => ground.seamBlendStrength = EditorGUI.Slider(r, DPT_TerrainHotkeys.Content("Seam Blend", "Controls UV projection seam blending for this biome across sharp cliff and cave entrance angles (0.0 = Hard Cut, 1.0 = Full Smooth Blend)."), ground.seamBlendStrength, 0f, 1f),
                    r => ground.surfacePriority = EditorGUI.IntSlider(r, DPT_TerrainHotkeys.Content("Priority", "Determines which biome takes precedence when baking SurfaceData (for footsteps, VFX, decals, physics). Higher values override base terrain once coverage exceeds 10% (e.g. rocks scattered on sand, or a dusting of snow)."), ground.surfacePriority, 0, 100));
                if (EditorGUI.EndChangeCheck())
                {
                    EditorUtility.SetDirty(groundLibrary);

                    bool microAtlasChanged =
                        GetBiomeMicroAtlasParameterSignature(ground) != oldMicroAtlasSignature;

                    if (microAtlasChanged)
                    {
                        QueueTargetMicroAtlasCompileAfterInteraction();
                    }

                    if (Mathf.Abs(ground.seamBlendStrength - oldSeamBlend) > 0.0001f)
                    {
                        List<DPT_GroundBrushUtility.TerrainTileContext> allTiles =
                            DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                        EnsureTargetObjectInTiles(allTiles);
                        DPT_SurfaceMeshProcessor.UpdateSeamBlendWeightsRealtime(allTiles, groundLibrary);

                        for (int i = 0; i < allTiles.Count; i++)
                        {
                            if (allTiles[i].mesh != null)
                            {
                                EditorUtility.SetDirty(allTiles[i].mesh);
                            }
                        }
                    }

                    if (Mathf.Abs(ground.emissiveIntensity - oldEmInt) > 0.001f ||
                        ground.enablePulse != oldPulse)
                    {
                        DPT_SurfaceMeshProcessor.RebakeAllSceneTerrainEmission(groundLibrary);
                    }

                    SceneView.RepaintAll();
                }
                DPT_ResponsiveGUI.EndVertical();
            }

            EditorGUIUtility.labelWidth = oldLabelWidth;
            DPT_ResponsiveGUI.EndVertical();
            EditorGUILayout.Space(4);
        }

        private void DrawMultiGroundEditor(List<BiomePreset> presets)
        {
            string title = $"Multi-Biome Inspector ({presets.Count} Biomes Selected)";
            showGroundEditor = EditorGUI.Foldout(EditorGUILayout.GetControlRect(false), showGroundEditor, DPT_Localization.T(title), true, DPT_CoreGUI.FoldoutHeaderStyle);
            if (!showGroundEditor)
            {
                return;
            }

            _ = DPT_ResponsiveGUI.BeginVertical(PremiumStyles.Panel);
            if (groundLibrary != null)
            {
                Undo.RecordObject(groundLibrary, "Edit Biome Settings");
            }
            float oldLabelWidth = EditorGUIUtility.labelWidth;

            EditorGUILayout.HelpBox(DPT_Localization.T($"Batch editing parameters for {presets.Count} biomes."), MessageType.Info);

            bool canDeleteSelection = presets.Count < groundLibrary.GetActiveBiomes(brushSettings.pipelineMode).Count;
            using (new EditorGUI.DisabledScope(!canDeleteSelection))
            {
                if (DPT_ResponsiveGUI.Button(new GUIContent(DPT_Localization.T("Delete Selected"),
                    DPT_Localization.T("Delete the selected biome presets and remap terrain and scatter biome IDs. This can be undone.")),
                    PremiumStyles.MiniBtn, GUILayout.ExpandWidth(false)))
                {
                    DeleteGroundPresets(presets);
                    GUIUtility.ExitGUI();
                }
            }
            if (!canDeleteSelection)
                EditorGUILayout.HelpBox(DPT_Localization.T("Keep at least one biome in the library. Deselect a biome to delete the others."), MessageType.Info);

            if (presets.Count == 2)
            {
                BiomePreset mergeA = presets[0];
                BiomePreset mergeB = presets[1];

                EditorGUILayout.Space(4);
                _ = DPT_ResponsiveGUI.BeginVertical(EditorStyles.helpBox);

                DPT_ResponsiveGUI.Label(
                    new GUIContent(
                        DPT_Localization.T("Merge Biomes"),
                        DPT_Localization.T("Bake the two selected biomes into one new transition biome.")),
                    EditorStyles.boldLabel);

                DPT_ResponsiveGUI.LabelField(
                    DPT_Localization.T($"{mergeA.name}  ↔  {mergeB.name}"),
                    EditorStyles.miniLabel);

                float oldMergeLabelWidth =
                    EditorGUIUtility.labelWidth;

                EditorGUIUtility.labelWidth =
                    105f;

                biomeMergeRatio =
                    DPT_ResponsiveGUI.Slider(
                        new GUIContent(
                            DPT_Localization.T("Mix Ratio"),
                            DPT_Localization.T($"Controls the amount of each source biome. Minimum 10% of either source is retained.")),
                        biomeMergeRatio,
                        0.10f,
                        0.90f);

                int percentB =
                    Mathf.RoundToInt(
                        biomeMergeRatio *
                        100f);

                int percentA =
                    100 -
                    percentB;

                DPT_ResponsiveGUI.LabelField(
                    DPT_Localization.T($"{percentA}% {mergeA.name}  /  {percentB}% {mergeB.name}"),
                    EditorStyles.miniLabel);

                biomeMergeBlendSoftness =
                    DPT_ResponsiveGUI.Slider(
                        new GUIContent(
                            DPT_Localization.T("Blend Softness"),
                            DPT_Localization.T("Controls the width of the smooth transition between the two materials. 0 = crisp boundaries; 1 = broader feathering. Extreme mix ratios automatically protect a pure core of the minority material.")),
                        biomeMergeBlendSoftness,
                        0f,
                        1f);

                biomeMergePatchSize =
                    DPT_ResponsiveGUI.Slider(
                        new GUIContent(
                            DPT_Localization.T("Patch Size"),
                            DPT_Localization.T("Controls the scale of the generated material patches. Higher values create larger, broader regions; lower values create smaller, busier patches.")),
                        biomeMergePatchSize,
                        1f,
                        9f);

                biomeMergePatchIrregularity =
                    DPT_ResponsiveGUI.Slider(
                        new GUIContent(
                            DPT_Localization.T("Irregularity"),
                            DPT_Localization.T("Controls patch shape. 0 = smoother rounded regions; 0.5 = current organic shape; 1 = heavily warped, jagged and varied boundaries.")),
                        biomeMergePatchIrregularity,
                        0f,
                        1f);

                EditorGUIUtility.labelWidth =
                    oldMergeLabelWidth;

                EditorGUILayout.Space(2);

                _ = DPT_ResponsiveGUI.BeginHorizontal();
                DPT_ResponsiveGUI.FlexibleSpace();

                if (DPT_ResponsiveGUI.Button(
                        new GUIContent(
                            DPT_Localization.T("Merge into New Biome"),
                            DPT_Localization.T("Bakes a new biome using the ratio, softness, patch size and irregularity settings above. The source biomes are not modified.")),
                        PremiumStyles.MiniBtn,
                        GUILayout.ExpandWidth(false)))
                {
                    MergeSelectedGroundPresets(
                        mergeA,
                        mergeB,
                        biomeMergeRatio,
                        biomeMergeBlendSoftness,
                        biomeMergePatchSize,
                        biomeMergePatchIrregularity,
                        autoRampAsFixed);
                }

                DPT_ResponsiveGUI.EndHorizontal();
                DPT_ResponsiveGUI.EndVertical();
            }

            EditorGUILayout.Space(4);

            int oldMicroAtlasSignature = GetBiomeMicroAtlasParameterSignature(presets);
            int oldEmissionSignature = GetBiomeEmissionSignature(presets);
            int oldSeamBlendSignature = GetBiomeSeamBlendSignature(presets);
            EditorGUI.BeginChangeCheck();
            _ = DPT_ResponsiveGUI.BeginHorizontal();
            EditorGUIUtility.labelWidth = 75f;
            DrawMixedBalancedBiomeScaleSlider("Scale", "UV tiling frequency. Lower values make textures larger; higher values make them smaller. The slider is logarithmically balanced around 1x.", presets,
                brushSettings.pipelineMode == SurfacePipelineMode.DirectVertexColor ? 0.1f : BiomePreset.MinTextureTilingScale, 10f);
            DPT_ResponsiveGUI.Space(12);
            DrawMixedSlider("AO Strength", "Ambient occlusion contrast multiplier.", presets, b => b.ambientOcclusion, (b, v) => b.ambientOcclusion = v, 0f, 1f);
            DPT_ResponsiveGUI.Space(12);
            DrawMixedSlider("Parallax", "Parallax height variation scale (0 = flat, 1 = default, 2 = deep relief).", presets, b => b.parallaxDepthScale, (b, v) => b.parallaxDepthScale = v, 0f, 2f);
            DPT_ResponsiveGUI.Space(12);
            DrawMixedSlider("Seam Blend", "Seam blending strength.", presets, b => b.seamBlendStrength, (b, v) => b.seamBlendStrength = v, 0f, 1f);
            DPT_ResponsiveGUI.FlexibleSpace();
            DPT_ResponsiveGUI.EndHorizontal();

            bool anyMetal = presets.Exists(b => (b.pbrInputMode == PBRTextureInputMode.PackedTexture && b.packedPBRMap != null) || (b.pbrInputMode == PBRTextureInputMode.SeparateTextures && b.metallicMap != null));
            bool anySmooth = presets.Exists(b => (b.pbrInputMode == PBRTextureInputMode.PackedTexture && b.packedPBRMap != null) || (b.pbrInputMode == PBRTextureInputMode.SeparateTextures && b.smoothnessMap != null));
            float multiMaxSmooth = anySmooth ? 2.0f : 1.0f;
            float multiMaxMetal = anyMetal ? 2.0f : 1.0f;

            bool anyNormal = presets.Exists(b => b.normalMap != null);

            _ = DPT_ResponsiveGUI.BeginHorizontal();
            EditorGUIUtility.labelWidth = 75f;
            if (anyNormal)
            {
                DrawMixedSlider("Normal", "Normal map intensity.", presets, b => b.normalStrength, (b, v) => b.normalStrength = v, 0f, 2f);
                DPT_ResponsiveGUI.Space(12);
            }
            DrawMixedSlider("Smoothness", "PBR surface smoothness.", presets, b => 1.0f - b.roughness, (b, v) => b.roughness = 1.0f - v, 0f, multiMaxSmooth);
            DPT_ResponsiveGUI.Space(12);
            DrawMixedSlider("Metallic", "PBR metallic reflectivity.", presets, b => b.metallic, (b, v) => b.metallic = v, 0f, multiMaxMetal);
            DPT_ResponsiveGUI.FlexibleSpace();
            DPT_ResponsiveGUI.EndHorizontal();
            _ = DPT_ResponsiveGUI.BeginHorizontal();
            EditorGUIUtility.labelWidth = 75f;
            DrawMixedSlider("Emissive", "Emissive glow multiplier.", presets, b => b.emissiveIntensity, (b, v) => b.emissiveIntensity = v, 0f, 1f);
            DPT_ResponsiveGUI.Space(12);
            DrawMixedIntSlider("Priority", "Determines which biome takes precedence when baking SurfaceData (for footsteps, VFX, decals, physics). Higher values override base terrain once coverage >= 10%.", presets, b => b.surfacePriority, (b, v) => b.surfacePriority = v, 0, 100);
            DPT_ResponsiveGUI.Space(12);
            if (brushSettings.pipelineMode == SurfacePipelineMode.TerrainAtlas)
            {
                int rotation = Mathf.Clamp(presets[0].textureRotation, 0, 3);
                EditorGUI.showMixedValue = presets.Exists(b => b.textureRotation != rotation);
                EditorGUI.BeginChangeCheck();
                int newRotation = DrawBiomeRotationPopup(rotation, "Texture orientation in clockwise quarter turns; texture-array slices remain shared.");
                if (EditorGUI.EndChangeCheck())
                {
                    foreach (BiomePreset b in presets)
                    {
                        b.textureRotation = newRotation;
                    }
                }

                EditorGUI.showMixedValue = false;
                DPT_TooltipHelper.Set("Rotation: Texture orientation in clockwise quarter turns; texture-array slices remain shared.");
                DPT_ResponsiveGUI.Space(12);
            }
            DrawMixedSlider("Anti-Tiling", "Procedural UV rotation patches and variation to break up repetition (0 = Off, 1 = Max).", presets, b => b.antiTilingAmount, (b, v) => { b.antiTilingAmount = v; b.enableTileRotation = v > 0.001f; }, 0f, 1f);
            DPT_ResponsiveGUI.FlexibleSpace();
            DPT_ResponsiveGUI.EndHorizontal();

            if (EditorGUI.EndChangeCheck())
            {
                EditorUtility.SetDirty(groundLibrary);

                bool microAtlasChanged =
                    GetBiomeMicroAtlasParameterSignature(presets) != oldMicroAtlasSignature;
                bool emissionChanged =
                    GetBiomeEmissionSignature(presets) != oldEmissionSignature;
                bool seamBlendChanged =
                    GetBiomeSeamBlendSignature(presets) != oldSeamBlendSignature;

                if (microAtlasChanged)
                {
                    QueueTargetMicroAtlasCompileAfterInteraction();
                }

                if (emissionChanged)
                {
                    DPT_SurfaceMeshProcessor.RebakeAllSceneTerrainEmission(groundLibrary);
                }

                if (seamBlendChanged)
                {
                    List<DPT_GroundBrushUtility.TerrainTileContext> allTiles =
                        DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
                    EnsureTargetObjectInTiles(allTiles);
                    DPT_SurfaceMeshProcessor.UpdateSeamBlendWeightsRealtime(allTiles, groundLibrary);

                    for (int i = 0; i < allTiles.Count; i++)
                    {
                        if (allTiles[i].mesh != null)
                        {
                            EditorUtility.SetDirty(allTiles[i].mesh);
                        }
                    }
                }

                SceneView.RepaintAll();
            }

            EditorGUIUtility.labelWidth = oldLabelWidth;
            DPT_ResponsiveGUI.EndVertical();
            EditorGUILayout.Space(4);
        }

        public void EnsureTargetObjectInTiles(List<DPT_GroundBrushUtility.TerrainTileContext> tiles)
        {
            if (tiles == null || targetObject == null)
            {
                return;
            }

            if (!tiles.Exists(t => t.gameObject == targetObject))
            {
                if (targetObject.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                {
                    _ = targetObject.TryGetComponent(out MeshCollider mc);
                    tiles.Add(new DPT_GroundBrushUtility.TerrainTileContext
                    {
                        gameObject = targetObject,
                        transform = targetObject.transform,
                        meshFilter = mf,
                        mesh = mf.sharedMesh,
                        collider = mc
                    });
                }
            }
        }

        private static float BiomeScaleToBalancedSliderPosition(float value, float min, float max)
        {
            min = Mathf.Max(0.0001f, min);
            max = Mathf.Max(min, max);
            value = Mathf.Clamp(value, min, max);
            if (min < 1f && max > 1f)
            {
                if (value <= 1f)
                {
                    float denominator = Mathf.Log(1f / min);
                    return denominator > 0.000001f
                        ? 0.5f * Mathf.Log(value / min) / denominator
                        : 0.5f;
                }

                float upperDenominator = Mathf.Log(max);
                return upperDenominator > 0.000001f
                    ? 0.5f + (0.5f * Mathf.Log(value) / upperDenominator)
                    : 0.5f;
            }
            float logMin = Mathf.Log(min);
            float logMax = Mathf.Log(max);
            return Mathf.InverseLerp(logMin, logMax, Mathf.Log(value));
        }

        private static float BalancedSliderPositionToBiomeScale(float position, float min, float max)
        {
            min = Mathf.Max(0.0001f, min);
            max = Mathf.Max(min, max);
            position = Mathf.Clamp01(position);

            if (min < 1f && max > 1f)
            {
                if (position <= 0.5f)
                {
                    float lowerT = position * 2f;
                    return min * Mathf.Exp(Mathf.Log(1f / min) * lowerT);
                }

                float upperT = (position - 0.5f) * 2f;
                return Mathf.Exp(Mathf.Log(max) * upperT);
            }

            return Mathf.Exp(Mathf.Lerp(Mathf.Log(min), Mathf.Log(max), position));
        }

        private static void DrawBiomeFieldRow(Action<Rect> left, Action<Rect> right)
        {
            float previous = EditorGUIUtility.labelWidth;
            try
            {
                EditorGUIUtility.labelWidth = Mathf.Max(100f, EditorStyles.label.CalcSize(new GUIContent(DPT_Localization.T("AO Strength"))).x + 8f);
                if (DPT_ResponsiveGUI.AvailableWidth < 480f)
                {
                    left(EditorGUILayout.GetControlRect());
                    right(EditorGUILayout.GetControlRect());
                }
                else
                {
                    Rect row = EditorGUILayout.GetControlRect();
                    float width = (row.width - 16f) * .5f;
                    left(new Rect(row.x, row.y, width, row.height));
                    right(new Rect(row.x + width + 16f, row.y, width, row.height));
                }
            }
            finally { EditorGUIUtility.labelWidth = previous; }
        }

        private static float DrawBalancedBiomeScaleSlider(GUIContent content, float value, float min, float max, params GUILayoutOption[] options)
        {
            min = Mathf.Max(0.0001f, min);
            max = Mathf.Max(min, max);
            value = Mathf.Clamp(value, min, max);

            Rect rect = EditorGUILayout.GetControlRect(true, EditorGUIUtility.singleLineHeight, options);
            return DrawBalancedBiomeScaleSlider(rect, content, value, min, max);
        }

        private static float DrawBalancedBiomeScaleSlider(Rect rect, GUIContent content, float value, float min, float max)
        {
            min = Mathf.Max(.0001f, min); max = Mathf.Max(min, max); value = Mathf.Clamp(value, min, max);
            Rect contentRect = EditorGUI.PrefixLabel(rect, content);

            const float gap = 4f;
            float fieldWidth = Mathf.Clamp(contentRect.width * 0.28f, 42f, 58f);
            Rect sliderRect = new(contentRect.x, contentRect.y + 2f, Mathf.Max(1f, contentRect.width - fieldWidth - gap), contentRect.height - 4f);
            Rect fieldRect = new(sliderRect.xMax + gap, contentRect.y, fieldWidth, contentRect.height);

            float position = BiomeScaleToBalancedSliderPosition(value, min, max);

            EditorGUI.BeginChangeCheck();
            float newPosition = GUI.HorizontalSlider(sliderRect, position, 0f, 1f);
            float sliderValue = BalancedSliderPositionToBiomeScale(newPosition, min, max);
            if (!Mathf.Approximately(newPosition, position))
            {
                sliderValue = Mathf.Round(sliderValue * 1000f) / 1000f;
            }

            float newValue = EditorGUI.FloatField(fieldRect, sliderValue);
            if (EditorGUI.EndChangeCheck())
            {
                return Mathf.Clamp(newValue, min, max);
            }

            return value;
        }

        private static void DrawMixedBalancedBiomeScaleSlider(string label, string tooltip, List<BiomePreset> presets, float min, float max)
        {
            bool isMixed = false;
            float firstVal = presets[0].tilingScale;
            for (int i = 1; i < presets.Count; i++)
            {
                if (Mathf.Abs(presets[i].tilingScale - firstVal) > 0.0001f)
                {
                    isMixed = true;
                    break;
                }
            }

            EditorGUI.showMixedValue = isMixed;
            EditorGUI.BeginChangeCheck();
            float newVal = DrawBalancedBiomeScaleSlider(
                DPT_TerrainHotkeys.Content(label, tooltip),
                firstVal,
                min,
                max,
                GUILayout.MinWidth(140),
                GUILayout.MaxWidth(260));

            if (EditorGUI.EndChangeCheck())
            {
                foreach (BiomePreset b in presets)
                {
                    b.tilingScale = newVal;
                }
            }

            DPT_TooltipHelper.Set(label + ": " + tooltip);
            EditorGUI.showMixedValue = false;
        }

        private static void DrawMixedSlider(string label, string tooltip, List<BiomePreset> presets, Func<BiomePreset, float> getter, Action<BiomePreset, float> setter, float min, float max)
        {
            bool isMixed = false;
            float firstVal = getter(presets[0]);
            for (int i = 1; i < presets.Count; i++)
            {
                if (Mathf.Abs(getter(presets[i]) - firstVal) > 0.0001f)
                {
                    isMixed = true;
                    break;
                }
            }

            EditorGUI.showMixedValue = isMixed;
            EditorGUI.BeginChangeCheck();
            float newVal = DPT_ResponsiveGUI.Slider(DPT_TerrainHotkeys.Content(label, tooltip), firstVal, min, max, GUILayout.MinWidth(140), GUILayout.MaxWidth(260));
            if (EditorGUI.EndChangeCheck())
            {
                foreach (BiomePreset b in presets)
                {
                    setter(b, newVal);
                }
            }
            DPT_TooltipHelper.Set(label + ": " + tooltip);
            EditorGUI.showMixedValue = false;
        }

        private static void DrawMixedIntSlider(string label, string tooltip, List<BiomePreset> presets, Func<BiomePreset, int> getter, Action<BiomePreset, int> setter, int min, int max)
        {
            bool isMixed = false;
            int firstVal = getter(presets[0]);
            for (int i = 1; i < presets.Count; i++)
            {
                if (getter(presets[i]) != firstVal)
                {
                    isMixed = true;
                    break;
                }
            }

            EditorGUI.showMixedValue = isMixed;
            EditorGUI.BeginChangeCheck();
            int newVal = DPT_ResponsiveGUI.IntSlider(DPT_TerrainHotkeys.Content(label, tooltip), firstVal, min, max, GUILayout.MinWidth(140), GUILayout.MaxWidth(260));
            if (EditorGUI.EndChangeCheck())
            {
                foreach (BiomePreset b in presets)
                {
                    setter(b, newVal);
                }
            }
            DPT_TooltipHelper.Set(label + ": " + tooltip);
            EditorGUI.showMixedValue = false;
        }

        private void UpdateMaterialPipelineVariant(GameObject target, SurfacePipelineMode mode, bool recompileLibrary = true)
        {
            List<GameObject> targets = new();
            HashSet<GameObject> seen = new();

            void TryAdd(GameObject go)
            {
                if (go != null && seen.Add(go))
                {
                    MeshRenderer mr = go.GetComponent<MeshRenderer>();
                    if (mr != null && mr.sharedMaterial != null && mr.sharedMaterial.shader != null && mr.sharedMaterial.shader.name.Contains("VCTerrain"))
                    {
                        targets.Add(go);
                    }
                }
            }

            if (target != null)
            {
                TryAdd(target);
            }

            if (Selection.activeGameObject != null)
            {
                TryAdd(Selection.activeGameObject);
            }

            foreach (GameObject go in Selection.gameObjects)
            {
                TryAdd(go);
            }
            if (targets.Count == 0)
            {
                MeshRenderer[] allRenderers = DPT_EditorCompat.FindSceneObjects<MeshRenderer>(FindObjectsInactive.Exclude);
                foreach (MeshRenderer r in allRenderers)
                {
                    if (r != null && DPT_GroundBrushUtility.IsTerrainTile(r.gameObject))
                    {
                        TryAdd(r.gameObject);
                        if (targetObject == null)
                        {
                            targetObject = r.gameObject;
                        }
                    }
                }
            }

            DPT_GroundAtlasCompiler.ApplyPipelineModeToObjects(targets, mode, groundLibrary);

            if (recompileLibrary && mode == SurfacePipelineMode.TerrainAtlas)
            {
                AutoCompileAndBindLibrary();
            }

            SceneView.RepaintAll();
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        private void DrawGradientRampPreview(Rect rect, Gradient gradient, int groundID)
        {
            if (gradient == null)
            {
                return;
            }

            if (!gradientTextureCache.TryGetValue(groundID, out Texture2D rampTex) || rampTex == null)
            {
                BiomePreset preset = groundLibrary != null ? groundLibrary.GetBiomeByID(groundID, brushSettings.pipelineMode) : null;
                rampTex = new Texture2D(128, 1, TextureFormat.RGBA32, false)
                {
                    filterMode = gradient.mode == GradientMode.Fixed ? FilterMode.Point : FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };

                for (int x = 0; x < 128; x++)
                {
                    float t = x / 127f;
                    rampTex.SetPixel(x, 0, preset != null ? preset.EvaluateRamp(t) : gradient.Evaluate(t));
                }
                rampTex.Apply();
                gradientTextureCache[groundID] = rampTex;
            }

            EditorGUI.DrawRect(new Rect(rect.x - 1, rect.y - 1, rect.width + 2, rect.height + 2), new Color(0.1f, 0.1f, 0.1f, 0.9f));
            GUI.DrawTexture(rect, rampTex);
        }

        private BiomePreset AddNewGroundPreset()
        {
            if (groundLibrary == null)
            {
                return null;
            }

            BiomePreset newGround = groundLibrary.AddBiome(brushSettings.pipelineMode);
            editingGroundID = newGround.id;
            showGroundEditor = true;
            if (brushSettings.pipelineMode == SurfacePipelineMode.TerrainAtlas)
            {
                AutoCompileAndBindLibrary();
            }
            return newGround;
        }

        private static bool IsFolderBeingDragged(out string folderPath)
        {
            folderPath = null;
            if (DragAndDrop.paths != null && DragAndDrop.paths.Length > 0)
            {
                for (int i = 0; i < DragAndDrop.paths.Length; i++)
                {
                    string p = DragAndDrop.paths[i];
                    if (!string.IsNullOrEmpty(p) && AssetDatabase.IsValidFolder(p))
                    {
                        folderPath = p;
                        return true;
                    }
                }
            }

            if (DragAndDrop.objectReferences != null && DragAndDrop.objectReferences.Length > 0)
            {
                for (int i = 0; i < DragAndDrop.objectReferences.Length; i++)
                {
                    UnityEngine.Object obj = DragAndDrop.objectReferences[i];
                    if (obj != null)
                    {
                        string p = AssetDatabase.GetAssetPath(obj);
                        if (!string.IsNullOrEmpty(p) && AssetDatabase.IsValidFolder(p))
                        {
                            folderPath = p;
                            return true;
                        }
                    }
                }
            }
            return false;
        }

        private static void ClassifyFolderTextures(
            List<Texture2D> textures,
            out Texture2D outPackedMRAO,
            out PackedChannelMapping outMapping,
            out Texture2D outNormal,
            out Texture2D outEmissive,
            out Texture2D outAlbedo,
            out Texture2D outHeight,
            out Texture2D outMetallic,
            out Texture2D outSmoothness,
            out bool outIsRoughness,
            out Texture2D outAO)
        {
            outPackedMRAO = null;
            outMapping = PackedChannelMapping.StandardUnity_MRAO;
            outNormal = null;
            outEmissive = null;
            outAlbedo = null;
            outHeight = null;
            outMetallic = null;
            outSmoothness = null;
            outIsRoughness = true;
            outAO = null;

            if (textures == null || textures.Count == 0)
            {
                return;
            }

            foreach (Texture2D tex in textures)
            {
                if (tex == null)
                {
                    continue;
                }

                string rawName = tex.name.ToLowerInvariant();
                char[] seps = { '_', '-', ' ', '.', '@' };
                string[] rawTokens = rawName.Split(seps, StringSplitOptions.RemoveEmptyEntries);

                List<string> tokens = new();
                for (int i = 0; i < rawTokens.Length; i++)
                {
                    string t = rawTokens[i];
                    if (t is "4k" or "2k" or "1k" or "8k" or "512" or "1024" or "2048" or "4096" or
                        "png" or "tga" or "jpg" or "jpeg" or "tif" or "tiff" or "exr" or
                        "preview" or "tex" or "texture")
                    {
                        continue;
                    }
                    tokens.Add(t);
                }

                bool matched = false;
                for (int i = tokens.Count - 1; i >= 0 && !matched; i--)
                {
                    string tok = tokens[i];

                    if (tok is "mrao" or "packed" or "maskmap" or "orm" or "arm" or "rma" or "pbr" or "pbrpacked" or "packedpbr")
                    {
                        outPackedMRAO = tex;
                        outMapping = tok is "orm" or "arm"
                            ? PackedChannelMapping.Unreal_ORM
                            : tok == "mrar" ? PackedChannelMapping.StandardUnity_MRAR : PackedChannelMapping.StandardUnity_MRAO;
                        matched = true;
                        break;
                    }

                    if (tok is "normal" or "norm" or "nrm" or "normalgl" or "normaldx" or "nor" or "ddna" or "n")
                    {
                        outNormal = tex;
                        matched = true;
                        break;
                    }

                    if (tok is "emissive" or "emission" or "emit" or "glow" or "em")
                    {
                        outEmissive = tex;
                        matched = true;
                        break;
                    }

                    if (tok is "roughness" or "rough" or "r")
                    {
                        outSmoothness = tex;
                        outIsRoughness = true;
                        matched = true;
                        break;
                    }

                    if (tok is "smoothness" or "smooth" or "gloss" or "glossiness" or "s")
                    {
                        outSmoothness = tex;
                        outIsRoughness = false;
                        matched = true;
                        break;
                    }

                    if (tok is "metallic" or "metalness" or "metal" or "met" or "m")
                    {
                        outMetallic = tex;
                        matched = true;
                        break;
                    }

                    if (tok is "ao" or "occlusion" or "ambientocclusion" or "occ")
                    {
                        outAO = tex;
                        matched = true;
                        break;
                    }

                    if (tok is "height" or "displacement" or "disp" or "detail" or "bump" or "h")
                    {
                        outHeight = tex;
                        matched = true;
                        break;
                    }

                    if (tok is "albedo" or "basecolor" or "diffuse" or "diff" or "color" or "col" or "d" or "bc")
                    {
                        outAlbedo = tex;
                        matched = true;
                        break;
                    }
                }

                if (!matched)
                {
                    if (rawName.Contains("mrao") || rawName.Contains("packed") || rawName.Contains("maskmap"))
                    {
                        outPackedMRAO = tex;
                        outMapping = PackedChannelMapping.StandardUnity_MRAO;
                    }
                    else if (rawName.Contains("normal") || rawName.Contains("norm") || rawName.Contains("nrm"))
                    {
                        outNormal = tex;
                    }
                    else if (rawName.Contains("emissive") || rawName.Contains("emission") || rawName.Contains("glow"))
                    {
                        outEmissive = tex;
                    }
                    else if (rawName.Contains("roughness") || rawName.Contains("rough"))
                    {
                        outSmoothness = tex;
                        outIsRoughness = true;
                    }
                    else if (rawName.Contains("smoothness") || rawName.Contains("smooth") || rawName.Contains("gloss"))
                    {
                        outSmoothness = tex;
                        outIsRoughness = false;
                    }
                    else if (rawName.Contains("metallic") || rawName.Contains("metalness"))
                    {
                        outMetallic = tex;
                    }
                    else if (rawName.Contains("occlusion") || rawName.Contains("ambientocclusion") || rawName.EndsWith("ao"))
                    {
                        outAO = tex;
                    }
                    else if (rawName.Contains("height") || rawName.Contains("displacement") || rawName.Contains("detail"))
                    {
                        outHeight = tex;
                    }
                    else if (rawName.Contains("albedo") || rawName.Contains("basecolor") || rawName.Contains("diffuse") || rawName.Contains("color"))
                    {
                        outAlbedo = tex;
                    }
                }
            }
        }

        private static Texture2D ConfigureAutoImportedTexture(
            Texture2D texture,
            TextureImporterType textureType,
            bool sRGB)
        {
            if (texture == null)
            {
                return null;
            }

            string assetPath = AssetDatabase.GetAssetPath(texture);
            if (string.IsNullOrEmpty(assetPath))
            {
                return texture;
            }

            if (AssetImporter.GetAtPath(assetPath) is not TextureImporter importer)
            {
                return texture;
            }

            bool changed = false;

            if (importer.textureType != textureType)
            {
                importer.textureType = textureType;
                changed = true;
            }

            if (importer.sRGBTexture != sRGB)
            {
                importer.sRGBTexture = sRGB;
                changed = true;
            }

            if (changed)
            {
                importer.SaveAndReimport();
                Texture2D reloaded = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
                if (reloaded != null)
                {
                    return reloaded;
                }
            }

            return texture;
        }

        private string GetUniqueAutoBiomeName(
            BiomePreset targetGround,
            string baseName)
        {
            if (groundLibrary == null ||
                string.IsNullOrWhiteSpace(baseName))
            {
                return baseName;
            }

            List<BiomePreset> biomes =
                groundLibrary.GetActiveBiomes(
                    brushSettings.pipelineMode);

            bool NameExists(string candidate)
            {
                for (int i = 0; i < biomes.Count; i++)
                {
                    BiomePreset biome = biomes[i];
                    if (biome == null ||
                        ReferenceEquals(biome, targetGround))
                    {
                        continue;
                    }

                    if (string.Equals(
                        biome.name,
                        candidate,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }

                return false;
            }

            if (!NameExists(baseName))
            {
                return baseName;
            }

            for (int suffix = 2; suffix < 10000; suffix++)
            {
                string candidate =
                    $"{baseName} {suffix}";

                if (!NameExists(candidate))
                {
                    return candidate;
                }
            }

            return $"{baseName} {Guid.NewGuid():N}";
        }

        private void AutoPopulateBiomeFromFolder(BiomePreset ground, string folderPath)
        {
            if (ground == null || string.IsNullOrEmpty(folderPath) || groundLibrary == null)
            {
                return;
            }

            Undo.RecordObject(groundLibrary, "Auto-Populate Biome from Folder");

            string folderName = Path.GetFileName(folderPath.TrimEnd('/', '\\'));
            if (!string.IsNullOrEmpty(folderName))
            {
                string formattedName = folderName.Replace('_', ' ').Trim();
                string requestedName =
                    string.IsNullOrEmpty(formattedName)
                        ? folderName
                        : formattedName;

                ground.name =
                    GetUniqueAutoBiomeName(
                        ground,
                        requestedName);
            }

            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folderPath });
            List<Texture2D> textures = new();
            for (int i = 0; i < guids.Length; i++)
            {
                string p = AssetDatabase.GUIDToAssetPath(guids[i]);
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                if (tex != null && !textures.Contains(tex))
                {
                    textures.Add(tex);
                }
            }

            if (textures.Count == 0)
            {
                Debug.LogWarning(DPT_Localization.T($"No textures found in '{folderName}'"), this);
                return;
            }

            ClassifyFolderTextures(
                textures,
                out Texture2D packedMRAO,
                out PackedChannelMapping mapping,
                out Texture2D normal,
                out Texture2D emissive,
                out Texture2D albedo,
                out Texture2D height,
                out Texture2D metallic,
                out Texture2D smoothness,
                out bool isRoughness,
                out Texture2D ao);
            albedo = ConfigureAutoImportedTexture(
                albedo,
                TextureImporterType.Default,
                true);

            normal = ConfigureAutoImportedTexture(
                normal,
                TextureImporterType.NormalMap,
                false);

            height = ConfigureAutoImportedTexture(
                height,
                TextureImporterType.Default,
                false);

            metallic = ConfigureAutoImportedTexture(
                metallic,
                TextureImporterType.Default,
                false);

            smoothness = ConfigureAutoImportedTexture(
                smoothness,
                TextureImporterType.Default,
                false);

            ao = ConfigureAutoImportedTexture(
                ao,
                TextureImporterType.Default,
                false);

            emissive = ConfigureAutoImportedTexture(
                emissive,
                TextureImporterType.Default,
                false);

            packedMRAO = ConfigureAutoImportedTexture(
                packedMRAO,
                TextureImporterType.Default,
                false);

            bool previouslyHadMetalTexture = ground.HasMetallicTexture;
            if (packedMRAO != null)
            {
                ground.pbrInputMode = PBRTextureInputMode.PackedTexture;
                ground.packedPBRMap = packedMRAO;
                ground.packedMapping = mapping;
            }
            else if (metallic != null || smoothness != null || ao != null)
            {
                ground.pbrInputMode = PBRTextureInputMode.SeparateTextures;
                if (metallic != null)
                {
                    ground.metallicMap = metallic;
                }
                if (smoothness != null)
                {
                    ground.smoothnessMap = smoothness;
                    ground.isRoughnessMap = isRoughness;
                }
                if (ao != null)
                {
                    ground.occlusionMap = ao;
                }
            }

            ground.UpdateMetallicTextureDefault(previouslyHadMetalTexture);

            if (normal != null)
            {
                ground.normalMap = normal;
            }

            if (emissive != null)
            {
                ground.emissiveMaskMap = emissive;
                if (ground.emissiveIntensity < 0.1f)
                {
                    ground.emissiveIntensity = 1.0f;
                }
            }
            ground.sourceHeightTexture = height;

            if (albedo != null)
            {
                ground.sourceRGBTexture = albedo;
                _ = DPT_SurfaceGradientUtility.ExtractGradientAndHeightmap(
                    ground.sourceRGBTexture,
                    ground,
                    autoRampAsFixed);
            }
            else if (height != null)
            {
                ground.detailTexture = height;
            }

            if (gradientTextureCache.TryGetValue(ground.id, out Texture2D oldTex))
            {
                DestroyImmediate(oldTex);
                _ = gradientTextureCache.Remove(ground.id);
            }

            EditorUtility.SetDirty(groundLibrary);
            AutoCompileAndBindLibrary();

            SceneView.RepaintAll();
            Repaint();
        }

        private void DrawAutoFolderButton(BiomePreset ground)
        {
            GUIContent content = new(
                DPT_Localization.T("Auto Folder"),
                DPT_Localization.T("Click to browse for a biome texture folder, or drag a folder directly onto this button."));

            Rect buttonRect = GUILayoutUtility.GetRect(
                content,
                PremiumStyles.MiniBtn,
                GUILayout.Width(90f),
                GUILayout.Height(18f));

            Event evt = Event.current;
            bool isHovered = buttonRect.Contains(evt.mousePosition);

            string draggedFolderPath = null;
            bool isFolderDrag = false;

            if (evt.type is EventType.DragUpdated or
                EventType.DragPerform)
            {
                isFolderDrag = IsFolderBeingDragged(out draggedFolderPath);
            }

            Color oldBackground = GUI.backgroundColor;

            if (isHovered && isFolderDrag)
            {
                GUI.backgroundColor = DPT_CoreGUI.ButtonBlue;

                if (evt.type == EventType.DragUpdated)
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                    evt.Use();
                }
                else if (evt.type == EventType.DragPerform)
                {
                    DragAndDrop.AcceptDrag();
                    AutoPopulateBiomeFromFolder(ground, draggedFolderPath);
                    evt.Use();
                    GUI.backgroundColor = oldBackground;
                    GUIUtility.ExitGUI();
                }
            }

            if (GUI.Button(buttonRect, content, PremiumStyles.MiniBtn))
            {
                string selectedFolder =
                    EditorUtility.OpenFolderPanel(
                        "Select Biome Texture Folder",
                        "Assets",
                        "");

                if (!string.IsNullOrEmpty(selectedFolder))
                {
                    if (selectedFolder.StartsWith(Application.dataPath))
                    {
                        selectedFolder =
                            "Assets" + selectedFolder[Application.dataPath.Length..];
                    }

                    AutoPopulateBiomeFromFolder(ground, selectedFolder);
                    GUI.backgroundColor = oldBackground;
                    GUIUtility.ExitGUI();
                }
            }

            GUI.backgroundColor = oldBackground;
        }

        private void DuplicateGroundPreset(BiomePreset ground)
        {
            if (groundLibrary == null || ground == null)
            {
                return;
            }

            BiomePreset clone = groundLibrary.DuplicateBiome(ground, brushSettings.pipelineMode);
            if (clone == null)
            {
                return;
            }

            editingGroundID = clone.id;
            if (brushSettings.pipelineMode == SurfacePipelineMode.TerrainAtlas)
            {
                AutoCompileAndBindLibrary();
            }
        }

        private void DeleteGroundPresets(List<BiomePreset> presets)
        {
            if (groundLibrary == null || presets == null) return;
            List<BiomePreset> active = groundLibrary.GetActiveBiomes(brushSettings.pipelineMode);
            List<BiomePreset> deleting = new();
            foreach (BiomePreset preset in presets)
                if (preset != null && active.Contains(preset) && !deleting.Contains(preset)) deleting.Add(preset);
            if (deleting.Count == 0 || deleting.Count >= active.Count) return;
            deleting.Sort((a, b) => b.id.CompareTo(a.id));
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Delete Selected Biomes");
            try
            {
                foreach (BiomePreset preset in deleting) DeleteGroundPreset(preset);
                if (selectedGroundIDs.Count == 0) selectedGroundIDs.Add(editingGroundID);
            }
            finally { Undo.CollapseUndoOperations(undoGroup); }
            Repaint();
        }

        private void DeleteGroundPreset(BiomePreset ground)
        {
            if (groundLibrary == null || ground == null)
            {
                return;
            }

            Undo.RegisterCompleteObjectUndo(this, "Delete Biome");
            List<BiomePreset> activeBiomes =
                groundLibrary.GetActiveBiomes(
                    brushSettings.pipelineMode);

            int oldBiomeCount =
                activeBiomes != null
                    ? activeBiomes.Count
                    : 0;

            int deletedBiomeID =
                ground.id;
            if (brushSettings.pipelineMode ==
                    SurfacePipelineMode.TerrainAtlas &&
                oldBiomeCount > 1)
            {
                RemapTerrainBiomeIDsAfterDelete(
                    deletedBiomeID,
                    oldBiomeCount);
            }

            int remainingCount =
                groundLibrary.DeleteBiome(
                    ground,
                    brushSettings.pipelineMode);

            int RemapSelection(int id)
            {
                return id < 0 ? id : Mathf.Clamp(id > deletedBiomeID ? id - 1 : id, 0, Mathf.Max(0, remainingCount - 1));
            }

            editingGroundID = RemapSelection(editingGroundID);
            RemapGenerationBiomeSelections(RemapSelection);
            brushSettings.activeGroundID = RemapSelection(brushSettings.activeGroundID);
            brushSettings.secondaryGroundID = RemapSelection(brushSettings.secondaryGroundID);
            gradientSecondaryGroundID = RemapSelection(gradientSecondaryGroundID);
            gradientSlopeBiomeID = RemapSelection(gradientSlopeBiomeID);
            splineShoulderBiomeID = RemapSelection(splineShoulderBiomeID);
            MaskSelectBiomeID = RemapSelection(MaskSelectBiomeID);
            foreach (BiomeGradientRamp ramp in new[] { biomeGradientRamp, altitudeBiomeRamp, directionalBiomeRamp, slopeBiomeRamp, splineGradientRamp })
            {
                if (ramp?.stops != null)
                {
                    foreach (BiomeRampStop stop in ramp.stops)
                    {
                        stop.biomeID = RemapSelection(stop.biomeID);
                    }
                }
            }

            HashSet<int> nextSelection = new();
            foreach (int id in selectedGroundIDs)
            {
                if (id != deletedBiomeID)
                {
                    _ = nextSelection.Add(RemapSelection(id));
                }
            }

            selectedGroundIDs.Clear(); foreach (int id in nextSelection)
            {
                selectedGroundIDs.Add(id);
            }

            if (brushSettings.multiBiomeSelection != null)
            {
                _ = brushSettings.multiBiomeSelection.RemoveAll(entry => entry.biomeID == deletedBiomeID);
                foreach (BiomeScatterEntry entry in brushSettings.multiBiomeSelection)
                {
                    entry.biomeID = RemapSelection(entry.biomeID);
                }
            }
            palettePageIndex = editingGroundID / 10;

            ClearTextureCache();

            if (brushSettings.pipelineMode ==
                SurfacePipelineMode.TerrainAtlas)
            {
                AutoCompileAndBindLibrary();
            }

            SceneView.RepaintAll();
        }

        private void RemapTerrainBiomeIDsAfterDelete(
            int deletedBiomeID,
            int oldBiomeCount)
        {
            if (deletedBiomeID < 0 ||
                oldBiomeCount <= 1)
            {
                return;
            }

            bool deletedWasLast =
                deletedBiomeID ==
                oldBiomeCount - 1;

            int deletedReplacementID =
                deletedWasLast
                    ? 0
                    : deletedBiomeID;

            int RemapID(int id)
            {
                if (id == deletedBiomeID)
                {
                    return deletedReplacementID;
                }
                return id > deletedBiomeID &&
                    id < oldBiomeCount
                    ? id - 1
                    : id;
            }

            HashSet<Mesh> processedMeshes =
                new();

            List<Mesh> meshes =
                new();

            void AddMesh(GameObject go)
            {
                if (go == null ||
                    !go.TryGetComponent(
                        out MeshFilter mf) ||
                    mf.sharedMesh == null ||
                    !processedMeshes.Add(
                        mf.sharedMesh))
                {
                    return;
                }

                meshes.Add(
                    mf.sharedMesh);
            }
            if (targetTiles != null)
            {
                for (int i = 0;
                     i < targetTiles.Count;
                     i++)
                {
                    TerrainTileEntry entry =
                        targetTiles[i];

                    if (entry != null)
                    {
                        AddMesh(
                            entry.tile);
                    }
                }
            }
            List<DPT_GroundBrushUtility.TerrainTileContext> activeTiles =
                DPT_GroundBrushUtility.GetAllActiveTerrainTiles();

            for (int i = 0;
                 i < activeTiles.Count;
                 i++)
            {
                if (activeTiles[i].mesh != null &&
                    processedMeshes.Add(
                        activeTiles[i].mesh))
                {
                    meshes.Add(
                        activeTiles[i].mesh);
                }
            }

            AddMesh(
                targetObject);

            List<Color32> colors =
                new();

            List<Vector4> uv2 =
                new();

            for (int meshIndex = 0;
                 meshIndex < meshes.Count;
                 meshIndex++)
            {
                Mesh mesh =
                    meshes[meshIndex];

                if (mesh == null ||
                    mesh.vertexCount <= 0)
                {
                    continue;
                }

                mesh.GetColors(
                    colors);

                if (colors.Count !=
                    mesh.vertexCount)
                {
                    continue;
                }

                mesh.GetUVs(
                    2,
                    uv2);

                if (uv2.Count !=
                    mesh.vertexCount)
                {
                    continue;
                }

                Undo.RegisterCompleteObjectUndo(
                    mesh,
                    "Delete Biome");

                bool changed = false;
                for (int v = 0; v < colors.Count; v++)
                {
                    Color32 c = colors[v];
                    Color32 mapped = new((byte)RemapID(c.r), (byte)RemapID(c.g), (byte)RemapID(c.b), c.a);
                    if (mapped.r == c.r && mapped.g == c.g && mapped.b == c.b)
                    {
                        continue;
                    }

                    colors[v] = mapped; changed = true;
                }
                if (!changed)
                {
                    continue;
                }

                mesh.SetColors(colors);
                mesh.UploadMeshData(false);
                EditorUtility.SetDirty(mesh);
            }
        }

        private void MergeSelectedGroundPresets(
            BiomePreset a,
            BiomePreset b,
            float ratio,
            float blendSoftness,
            float patchSize,
            float patchIrregularity,
            bool autoRampFixed)
        {
            if (groundLibrary == null || a == null || b == null)
            {
                return;
            }

            BiomePreset merged =
                groundLibrary.MergeBiomes(
                    a,
                    b,
                    brushSettings.pipelineMode,
                    ratio,
                    blendSoftness,
                    patchSize,
                    patchIrregularity,
                    autoRampFixed);
            if (merged == null)
            {
                return;
            }

            selectedGroundIDs.Clear();
            selectedGroundIDs.Add(merged.id);
            editingGroundID = merged.id;
            palettePageIndex = merged.id / 10;
            showGroundEditor = true;
            ClearTextureCache();

            if (brushSettings.pipelineMode == SurfacePipelineMode.TerrainAtlas)
            {
                AutoCompileAndBindLibrary();
            }
        }

        private void SwapGroundOrder(int indexA, int indexB)
        {
            if (groundLibrary == null)
            {
                return;
            }

            if (!groundLibrary.SwapBiomeOrder(indexA, indexB, brushSettings.pipelineMode))
            {
                return;
            }

            RemapGenerationBiomeSelections(id => id == indexA ? indexB : id == indexB ? indexA : id);
            editingGroundID = indexB;
            ClearTextureCache();
            if (brushSettings.pipelineMode == SurfacePipelineMode.TerrainAtlas)
            {
                AutoCompileAndBindLibrary();
            }
        }
        private string GetTargetMaterialFolderAndPrefix(out string filePrefix, out Material targetMat)
        {
            targetMat = targetObject != null && targetObject.TryGetComponent(out MeshRenderer renderer)
                ? renderer.sharedMaterial : null;
            return DPT_GroundAtlasCompiler.GetMaterialOutputFolderAndPrefix(targetMat, out filePrefix);
        }
        private bool autoCompileQueued;
        private bool microAtlasCompileQueued;
        private bool microAtlasCompileAfterInteractionQueued;
        private bool liveMicroAtlasPreviewDirty;
        private Texture2D liveMicroAtlasPreview;
        private Material liveMicroAtlasPreviewMaterial;
        private Texture liveMicroAtlasPersistentTexture;
        private double nextLiveMicroAtlasPreviewTime;
        private const double LiveMicroAtlasPreviewInterval = 0.075;

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly string[] BiomeRotationLabels = { "0°", "90°", "180°", "270°" };

        private static int DrawBiomeRotationPopup(int rotation, string tooltip)
        {
            GUIContent label = DPT_TerrainHotkeys.Content("Rotation", tooltip);
            float labelWidth = Mathf.Max(75f, EditorStyles.label.CalcSize(label).x + 4f);
            DPT_ResponsiveGUI.KeepTogether(labelWidth + 70f);
            DPT_ResponsiveGUI.Label(label, GUILayout.Width(labelWidth));
            return DPT_ResponsiveGUI.Popup(rotation, Array.ConvertAll(DPT_Localization.T(BiomeRotationLabels), text => new GUIContent(text)), GUILayout.Width(64f));
        }

        private static int GetBiomeMicroAtlasParameterSignature(BiomePreset biome)
        {
            if (biome == null)
            {
                return 0;
            }

            unchecked
            {
                int hash = 17;
                hash = (hash * 31) + biome.tilingScale.GetHashCode();
                hash = (hash * 31) + biome.textureRotation.GetHashCode();
                hash = (hash * 31) + biome.ambientOcclusion.GetHashCode();
                hash = (hash * 31) + biome.parallaxDepthScale.GetHashCode();
                hash = (hash * 31) + biome.normalStrength.GetHashCode();
                hash = (hash * 31) + biome.roughness.GetHashCode();
                hash = (hash * 31) + biome.metallic.GetHashCode();
                hash = (hash * 31) + biome.emissiveColor.GetHashCode();
                hash = (hash * 31) + biome.emissiveIntensity.GetHashCode();
                hash = (hash * 31) + biome.enableTileRotation.GetHashCode();
                hash = (hash * 31) + biome.antiTilingAmount.GetHashCode();
                return hash;
            }
        }

        private static int GetBiomeMicroAtlasParameterSignature(List<BiomePreset> biomes)
        {
            if (biomes == null)
            {
                return 0;
            }

            unchecked
            {
                int hash = 17;
                for (int i = 0; i < biomes.Count; i++)
                {
                    hash = (hash * 31) + GetBiomeMicroAtlasParameterSignature(biomes[i]);
                }
                return hash;
            }
        }

        private static int GetBiomeEmissionSignature(List<BiomePreset> biomes)
        {
            if (biomes == null)
            {
                return 0;
            }

            unchecked
            {
                int hash = 17;
                for (int i = 0; i < biomes.Count; i++)
                {
                    BiomePreset biome = biomes[i];
                    if (biome == null)
                    {
                        hash *= 31;
                        continue;
                    }

                    hash = (hash * 31) + biome.emissiveIntensity.GetHashCode();
                    hash = (hash * 31) + biome.enablePulse.GetHashCode();
                }
                return hash;
            }
        }

        private static int GetBiomeSeamBlendSignature(List<BiomePreset> biomes)
        {
            if (biomes == null)
            {
                return 0;
            }

            unchecked
            {
                int hash = 17;
                for (int i = 0; i < biomes.Count; i++)
                {
                    BiomePreset biome = biomes[i];
                    hash = (hash * 31) +
                           (biome != null ? biome.seamBlendStrength.GetHashCode() : 0);
                }
                return hash;
            }
        }

        internal void PrepareBiomeUndoRefresh()
        {
            EditorApplication.delayCall -= RunQueuedAutoCompileAndBindLibrary;
            EditorApplication.delayCall -= RunQueuedTargetMicroAtlasCompile;
            EditorApplication.update -= RunQueuedTargetMicroAtlasCompileAfterInteraction;
            autoCompileQueued = false;
            microAtlasCompileQueued = false;
            microAtlasCompileAfterInteractionQueued = false;
            liveMicroAtlasPreviewDirty = false;
            RestorePersistentMicroAtlasAndDisposePreview();
            ClearTextureCache();
            if (groundLibrary != null && brushSettings.pipelineMode == SurfacePipelineMode.TerrainAtlas)
            {
                string folder = GetTargetMaterialFolderAndPrefix(out string prefix, out Material material);
                DPT_UndoUtility.RegisterBiomeUndoBinding(groundLibrary, folder, prefix, material);
            }
            Repaint();
        }

        private void AutoCompileAndBindLibrary()
        {
            if (autoCompileQueued)
            {
                return;
            }
            CancelQueuedTargetMicroAtlasCompileAfterInteraction();
            if (microAtlasCompileQueued)
            {
                EditorApplication.delayCall -= RunQueuedTargetMicroAtlasCompile;
                microAtlasCompileQueued = false;
            }

            autoCompileQueued = true;
            EditorApplication.delayCall += RunQueuedAutoCompileAndBindLibrary;
        }

        private void RunQueuedAutoCompileAndBindLibrary()
        {
            autoCompileQueued = false;

            if (this == null || groundLibrary == null)
            {
                return;
            }

            AutoCompileAndBindLibraryImmediate();
            DisposeLiveMicroAtlasPreviewAfterPersistentBind();
            Repaint();
            SceneView.RepaintAll();
        }

        private void QueueTargetMicroAtlasCompileAfterInteraction()
        {
            if (autoCompileQueued)
            {
                return;
            }

            if (GUIUtility.hotControl == 0)
            {
                QueueTargetMicroAtlasCompile();
                return;
            }
            liveMicroAtlasPreviewDirty = true;

            if (!microAtlasCompileAfterInteractionQueued)
            {
                microAtlasCompileAfterInteractionQueued = true;
                nextLiveMicroAtlasPreviewTime = 0.0;
                EditorApplication.update += RunQueuedTargetMicroAtlasCompileAfterInteraction;
            }

            TryRefreshLiveMicroAtlasPreview();
        }

        private void RunQueuedTargetMicroAtlasCompileAfterInteraction()
        {
            if (this == null || groundLibrary == null)
            {
                CancelQueuedTargetMicroAtlasCompileAfterInteraction();
                RestorePersistentMicroAtlasAndDisposePreview();
                return;
            }

            if (GUIUtility.hotControl != 0)
            {
                TryRefreshLiveMicroAtlasPreview();
                return;
            }
            liveMicroAtlasPreviewDirty = true;
            TryRefreshLiveMicroAtlasPreview(force: true);
            CancelQueuedTargetMicroAtlasCompileAfterInteraction();
            QueueTargetMicroAtlasCompile();
        }

        private void TryRefreshLiveMicroAtlasPreview(bool force = false)
        {
            if (!liveMicroAtlasPreviewDirty || groundLibrary == null)
            {
                return;
            }

            double now = EditorApplication.timeSinceStartup;
            if (!force && now < nextLiveMicroAtlasPreviewTime)
            {
                return;
            }

            if (targetObject == null ||
                !targetObject.TryGetComponent(out MeshRenderer mr) ||
                mr.sharedMaterial == null ||
                !mr.sharedMaterial.HasProperty("_Ground_Micro_Atlas"))
            {
                return;
            }

            Texture2D preview = DPT_GroundAtlasCompiler.BuildMicroAtlasTexture(
                groundLibrary,
                128,
                4,
                "DPT_Ground_MicroAtlas_LivePreview");

            if (preview == null)
            {
                return;
            }

            Texture2D previousPreview = liveMicroAtlasPreview;
            if (liveMicroAtlasPreviewMaterial != mr.sharedMaterial)
            {
                RestorePersistentMicroAtlasAndDisposePreview();
                previousPreview = null;
                liveMicroAtlasPreviewMaterial = mr.sharedMaterial;
                liveMicroAtlasPersistentTexture = mr.sharedMaterial.GetTexture("_Ground_Micro_Atlas");
            }
            liveMicroAtlasPreview = preview;
            liveMicroAtlasPreviewDirty = false;
            nextLiveMicroAtlasPreviewTime = now + LiveMicroAtlasPreviewInterval;

            mr.sharedMaterial.SetTexture("_Ground_Micro_Atlas", liveMicroAtlasPreview);

            if (previousPreview != null && previousPreview != liveMicroAtlasPreview)
            {
                DestroyImmediate(previousPreview);
            }

            SceneView.RepaintAll();
        }

        private void CancelQueuedTargetMicroAtlasCompileAfterInteraction()
        {
            if (!microAtlasCompileAfterInteractionQueued)
            {
                return;
            }

            EditorApplication.update -= RunQueuedTargetMicroAtlasCompileAfterInteraction;
            microAtlasCompileAfterInteractionQueued = false;
            liveMicroAtlasPreviewDirty = false;
        }

        private void RestorePersistentMicroAtlasAndDisposePreview()
        {
            if (liveMicroAtlasPreview == null)
            {
                liveMicroAtlasPreviewMaterial = null;
                liveMicroAtlasPersistentTexture = null;
                return;
            }

            if (liveMicroAtlasPreviewMaterial != null &&
                liveMicroAtlasPreviewMaterial.GetTexture("_Ground_Micro_Atlas") == liveMicroAtlasPreview)
            {
                liveMicroAtlasPreviewMaterial.SetTexture("_Ground_Micro_Atlas", liveMicroAtlasPersistentTexture);
            }

            DestroyImmediate(liveMicroAtlasPreview);
            liveMicroAtlasPreview = null;
            liveMicroAtlasPreviewMaterial = null;
            liveMicroAtlasPersistentTexture = null;
        }

        private void DisposeLiveMicroAtlasPreviewAfterPersistentBind()
        {
            RestorePersistentMicroAtlasAndDisposePreview();
        }

        internal static void PruneOrphanedLiveMicroAtlasPreviews()
        {
            HashSet<Texture2D> owned = new();
            foreach (DPT_Vertex3DTerrainUI window in Resources.FindObjectsOfTypeAll<DPT_Vertex3DTerrainUI>())
            {
                if (window.liveMicroAtlasPreview != null)
                {
                    _ = owned.Add(window.liveMicroAtlasPreview);
                }
            }

            Material[] materials = null;
            foreach (Texture2D preview in Resources.FindObjectsOfTypeAll<Texture2D>())
            {
                if (preview.name != "DPT_Ground_MicroAtlas_LivePreview" || owned.Contains(preview))
                {
                    continue;
                }

                materials ??= Resources.FindObjectsOfTypeAll<Material>();
                bool stillReferenced = false;
                foreach (Material material in materials)
                {
                    if (!material.HasProperty("_Ground_Micro_Atlas") || material.GetTexture("_Ground_Micro_Atlas") != preview)
                    {
                        continue;
                    }

                    Texture2D persistent = null;
                    if (material.HasProperty("_Ground_Detail_Array"))
                    {
                        string detailPath = AssetDatabase.GetAssetPath(material.GetTexture("_Ground_Detail_Array"));
                        const string detailSuffix = "_DetailArray.asset";
                        if (Path.GetFileName(detailPath).StartsWith("SYS_") && detailPath.EndsWith(detailSuffix))
                        {
                            persistent = AssetDatabase.LoadAssetAtPath<Texture2D>(
                                detailPath[..^detailSuffix.Length] + "_MicroAtlas.png");
                        }
                    }
                    if (persistent == null)
                    {
                        string folder = DPT_GroundAtlasCompiler.GetMaterialOutputFolderAndPrefix(material, out string prefix);
                        persistent = AssetDatabase.LoadAssetAtPath<Texture2D>(folder + "/SYS_" + prefix + "_MicroAtlas.png");
                    }
                    if (persistent != null)
                    {
                        material.SetTexture("_Ground_Micro_Atlas", persistent);
                    }
                    else
                    {
                        stillReferenced = true;
                    }
                }
                if (!stillReferenced)
                {
                    DestroyImmediate(preview);
                }
            }
        }

        private void QueueTargetMicroAtlasCompile()
        {
            CancelQueuedTargetMicroAtlasCompileAfterInteraction();

            if (autoCompileQueued || microAtlasCompileQueued)
            {
                return;
            }

            microAtlasCompileQueued = true;
            EditorApplication.delayCall += RunQueuedTargetMicroAtlasCompile;
        }

        private void RunQueuedTargetMicroAtlasCompile()
        {
            microAtlasCompileQueued = false;

            if (this == null || groundLibrary == null)
            {
                RestorePersistentMicroAtlasAndDisposePreview();
                return;
            }

            Texture2D fastAtlas = CompileTargetMicroAtlasImmediate();

            if (targetObject != null &&
                targetObject.TryGetComponent(out MeshRenderer mr) &&
                mr.sharedMaterial != null &&
                fastAtlas != null &&
                mr.sharedMaterial.HasProperty("_Ground_Micro_Atlas"))
            {
                mr.sharedMaterial.SetTexture("_Ground_Micro_Atlas", fastAtlas);
                EditorUtility.SetDirty(mr.sharedMaterial);
            }

            DisposeLiveMicroAtlasPreviewAfterPersistentBind();
            Repaint();
            SceneView.RepaintAll();
        }

        private void AutoCompileAndBindLibraryImmediate()
        {
            if (groundLibrary == null)
            {
                return;
            }

            string targetFolder = GetTargetMaterialFolderAndPrefix(out string prefix, out Material targetMat);
            DPT_UndoUtility.RegisterBiomeUndoBinding(groundLibrary, targetFolder, prefix, targetMat);
            DPT_SurfaceIOUtility.EnsureDirectoryExists(targetFolder);

            string atlasFile = $"SYS_{prefix}_MicroAtlas.png";
            string detailFile = $"SYS_{prefix}_DetailArray.asset";

            Texture2D microAtlas = DPT_GroundAtlasCompiler.CompileMicroAtlas(groundLibrary, targetFolder, atlasFile);
            Texture2DArray detailArray = DPT_GroundAtlasCompiler.CompileDetailArray(groundLibrary, targetFolder, detailFile);

            if (targetMat != null)
            {
                DPT_GroundAtlasCompiler.BindCompiledAssetsToMaterial(targetMat, microAtlas, detailArray, groundLibrary.terrainBiomes.Count);
                DPT_SurfaceMeshProcessor.RebakeAllSceneTerrainEmission(groundLibrary);
                SceneView.RepaintAll();
            }
        }

        private void RebakeWorldUVs()
        {
            using DPT_UndoUtility.TerrainActionScope undoScope = DPT_UndoUtility.BeginTerrainAction("Rebake World UVs");
            List<DPT_GroundBrushUtility.TerrainTileContext> allTiles = DPT_GroundBrushUtility.GetAllActiveTerrainTiles();
            DPT_SurfaceMeshProcessor.RebakeWorldUVs(allTiles, null, brushSettings.isSmoothShaded, groundLibrary, recalculateNormals: false);
            SceneView.RepaintAll();
            Repaint();
        }

        private void RebuildLibraryAssets()
        {
            if (groundLibrary == null)
            {
                return;
            }

            string targetFolder = GetTargetMaterialFolderAndPrefix(out string prefix, out Material targetMat);
            DPT_UndoUtility.RegisterBiomeUndoBinding(groundLibrary, targetFolder, prefix, targetMat);
            DPT_SurfaceIOUtility.EnsureDirectoryExists(targetFolder);

            string atlasFile = $"SYS_{prefix}_MicroAtlas.png";
            string detailFile = $"SYS_{prefix}_DetailArray.asset";

            EditorUtility.DisplayProgressBar("Compiling Grounds", "Building Micro-Atlas...", 0.2f);
            Texture2D microAtlas = DPT_GroundAtlasCompiler.CompileMicroAtlas(groundLibrary, targetFolder, atlasFile);

            EditorUtility.DisplayProgressBar("Compiling Grounds", "Building Unified Detail Array...", 0.8f);
            Texture2DArray detailArray = DPT_GroundAtlasCompiler.CompileDetailArray(groundLibrary, targetFolder, detailFile);
            if (targetMat != null)
            {
                DPT_GroundAtlasCompiler.BindCompiledAssetsToMaterial(targetMat, microAtlas, detailArray, groundLibrary.terrainBiomes.Count);
            }

            DPT_SurfaceMeshProcessor.RebakeAllSceneTerrainEmission(groundLibrary);

            EditorUtility.ClearProgressBar();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            ClearTextureCache();

            Repaint();
            SceneView.RepaintAll();
        }

        private Texture2D CompileTargetMicroAtlasImmediate()
        {
            if (groundLibrary == null)
            {
                return null;
            }

            string targetFolder = GetTargetMaterialFolderAndPrefix(out string prefix, out Material targetMat);
            DPT_UndoUtility.RegisterBiomeUndoBinding(groundLibrary, targetFolder, prefix, targetMat);
            DPT_SurfaceIOUtility.EnsureDirectoryExists(targetFolder);
            string atlasFile = $"SYS_{prefix}_MicroAtlas.png";

            return DPT_GroundAtlasCompiler.CompileMicroAtlas(groundLibrary, targetFolder, atlasFile);
        }
    }
}
