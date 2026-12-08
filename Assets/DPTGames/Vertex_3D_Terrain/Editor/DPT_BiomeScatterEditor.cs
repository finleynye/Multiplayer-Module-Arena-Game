using DPT.Core.Editor;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace DPT.Vertex3DTerrain.Editor
{
    internal static class DPT_BiomeScatterEditor
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool expanded = true;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool settingsExpanded = false;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool advancedSettingsExpanded;

        private const string DPTScatterWindKeyword = "_DPT_SCATTER_WIND";
        private const string VCCoreWindToggleProperty = "_Wind_Movement";
        private const string VCCoreVertexColorProperty = "_Vertex_Colors";

        private static bool MaterialDeclaresDPTScatterWind(Material material)
        {
            if (material == null || material.shader == null)
            {
                return false;
            }

            if (material.HasProperty(DPTScatterWindKeyword))
            {
                return true;
            }

            LocalKeyword keyword =
                material.shader.keywordSpace.FindKeyword(DPTScatterWindKeyword);

            return keyword.isValid;
        }

        private static bool IsVCCoreMaterial(Material material)
        {
            if (material == null)
            {
                return false;
            }

            if (material.HasProperty(VCCoreWindToggleProperty) &&
                material.HasProperty(VCCoreVertexColorProperty))
            {
                return true;
            }

            string shaderName =
                material.shader != null ? material.shader.name : string.Empty;

            return shaderName.IndexOf(
                "VCCORE",
                System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool CanEnableDPTScatterWind(
            SerializedProperty definition,
            GameObject target,
            out string tooltip)
        {
            SerializedProperty variants =
                definition?.FindPropertyRelative("variants");

            if (variants == null || variants.arraySize == 0)
            {
                tooltip =
                    "Add at least one mesh variant and material before enabling DPT Scatter Wind.";
                return false;
            }

            bool foundMaterial = false;
            bool foundVCCore = false;
            bool foundNonVCCoreUnsupported = false;

            for (int i = 0; i < variants.arraySize; i++)
            {
                SerializedProperty variant =
                    variants.GetArrayElementAtIndex(i);

                SerializedProperty materialProperty =
                    variant.FindPropertyRelative("material");

                Material material =
                    materialProperty != null
                        ? materialProperty.objectReferenceValue as Material
                        : null;

                if (material == null)
                {
                    material = ResolveTerrainMaterial(target);
                }

                if (material == null)
                {
                    foundNonVCCoreUnsupported = true;
                    continue;
                }

                foundMaterial = true;

                if (IsVCCoreMaterial(material))
                {
                    foundVCCore = true;
                    continue;
                }

                if (!MaterialDeclaresDPTScatterWind(material))
                {
                    foundNonVCCoreUnsupported = true;
                }
            }

            if (!foundMaterial)
            {
                tooltip =
                    "Assign a material before enabling DPT Scatter Wind.";
                return false;
            }

            if (foundVCCore && !foundNonVCCoreUnsupported)
            {
                tooltip =
                    "VCCORE already handles wind from the mesh's authored wind data and its own Wind Waving system. " +
                    "Scatter does not need to enable wind for VCCORE materials. If wind was painted with a DPT tool " +
                    "or is already authored on a DPT asset, it is already controlled by the VCCORE material.";
                return false;
            }

            if (foundVCCore || foundNonVCCoreUnsupported)
            {
                tooltip =
                    "DPT Scatter Wind can only be enabled when every mesh variant uses a material whose shader " +
                    "declares the _DPT_SCATTER_WIND Boolean Keyword. Add the DPT Scatter Wind setup and a Boolean " +
                    "Keyword with reference _DPT_SCATTER_WIND to unsupported Shader Graphs. Shaders with their own " +
                    "independent wind system do not need this option.";
                return false;
            }

            tooltip =
                "Enables DPT Scatter Wind for this scatter object. The assigned shader supports this feature.";

            return true;
        }

        private static string T(string text)
        {
            return DPT_Localization.T(text);
        }

        private static GUIContent LocalizedContent(string label, string tooltip = null)
        {
            return string.IsNullOrEmpty(tooltip)
                ? new GUIContent(T(label))
                : new GUIContent(T(label), T(tooltip));
        }

        private static void DrawLocalizedPropertyField(
            SerializedProperty property,
            string label,
            string tooltip = null)
        {
            if (property == null)
            {
                return;
            }

            if (property.propertyType is SerializedPropertyType.Boolean or SerializedPropertyType.Integer or SerializedPropertyType.Float)
            {
                DrawCompactField(EditorGUILayout.GetControlRect(), property, label, tooltip);
                return;
            }

            if (property.propertyType == SerializedPropertyType.Enum)
            {
                string[] displayNames = property.enumDisplayNames;
                GUIContent[] localizedNames = new GUIContent[displayNames.Length];
                for (int i = 0; i < displayNames.Length; i++)
                {
                    localizedNames[i] = new GUIContent(T(displayNames[i]), property.name == "builtInPreset" ? T(PresetTooltip((DPT_ScatterProfile.BuiltInPreset)i)) : null);
                }

                property.enumValueIndex = EditorGUILayout.Popup(
                    LocalizedContent(label, tooltip),
                    property.enumValueIndex,
                    localizedNames,
                    EditorStyles.popup);
                return;
            }

            if (property.propertyType == SerializedPropertyType.Gradient)
            {
                EditorGUI.BeginChangeCheck();
                Gradient gradient = EditorGUILayout.GradientField(LocalizedContent(label, tooltip), property.gradientValue, true);
                if (EditorGUI.EndChangeCheck())
                {
                    property.gradientValue = gradient;
                }

                return;
            }
            _ = EditorGUILayout.PropertyField(
                property,
                LocalizedContent(label, tooltip));
        }

        private static void DrawCompactField(Rect rect, SerializedProperty property, string label, string tooltip)
        {
            GUIContent content = LocalizedContent(label, tooltip);
            if (property.propertyType == SerializedPropertyType.Boolean)
            {
                property.boolValue = DPT_ResponsiveGUI.ToggleButton(rect, content, property.boolValue);
                return;
            }
            float oldWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = Mathf.Max(90, EditorStyles.label.CalcSize(content).x + 8);
            if (property.propertyType == SerializedPropertyType.Enum)
            {
                string[] names = property.enumDisplayNames; GUIContent[] choices = new GUIContent[names.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    choices[i] = new GUIContent(T(names[i]));
                }

                property.enumValueIndex = EditorGUI.Popup(rect, content, property.enumValueIndex, choices);
            }
            else if (property.propertyType is SerializedPropertyType.Integer or SerializedPropertyType.Float)
            {
                (float minimum, float maximum) = property.name switch
                {
                    "density" => (0, 100),
                    "minimumBiomeWeight" or "maximumBiomeWeight" or "alignToNormal" or "roughness" or "metallic" or "farDensity" or "shadowDensity" => (0, 1),
                    "maximumSlope" => (0, 90),
                    "normalSmoothingAngle" => (0, 180),
                    "surfaceOffset" => (-2, 2),
                    "maximumDistance" => (1, 1000),
                    "shadowDistance" => (0, 1000),
                    "lodDistance" or "windFadeStart" or "windFadeEnd" => (0, 500),
                    "lodTransitionDistance" => (0, 200),
                    "liveScatterFadeRange" => (0.01f, 1),
                    "cellSize" => (1, 128),
                    "shapeSeed" => (0, 100),
                    "seed" => (0, 100000),
                    "maximumInstancesPerTile" => (1, 250000),
                    "maximumCandidatesPerTile" => (1, 2500000),
                    _ => (0, 10)
                };
                if (property.propertyType == SerializedPropertyType.Integer)
                {
                    property.intValue = EditorGUI.IntSlider(rect, content, property.intValue, Mathf.Min((int)minimum, property.intValue), Mathf.Max((int)maximum, property.intValue));
                }
                else
                {
                    property.floatValue = EditorGUI.Slider(rect, content, property.floatValue, Mathf.Min(minimum, property.floatValue), Mathf.Max(maximum, property.floatValue));
                }
            }
            else
            {
                _ = EditorGUI.PropertyField(rect, property, content);
            }

            EditorGUIUtility.labelWidth = oldWidth;
        }
        private static void DrawPair(SerializedProperty left, string leftLabel, string leftTooltip,
            SerializedProperty right, string rightLabel, string rightTooltip)
        {
            Rect row = EditorGUILayout.GetControlRect();
            if (EditorGUIUtility.currentViewWidth < 420)
            {
                DrawCompactField(row, left, leftLabel, leftTooltip);
                DrawCompactField(EditorGUILayout.GetControlRect(), right, rightLabel, rightTooltip);
                return;
            }
            float width = (row.width - 16) * .5f;
            DrawCompactField(new Rect(row.x, row.y, width, row.height), left, leftLabel, leftTooltip);
            DrawCompactField(new Rect(row.x + width + 16, row.y, width, row.height), right, rightLabel, rightTooltip);
        }
        private static void DrawMeshSourceRow(SerializedProperty choice)
        {
            Rect row = EditorGUILayout.GetControlRect();
            float previousWidth = EditorGUIUtility.labelWidth;
            var label = LocalizedContent("Mesh Source", "Use a DPT-generated preset or provide your own mesh.");
            EditorGUIUtility.labelWidth = Mathf.Min(row.width * .3f, EditorStyles.label.CalcSize(label).x + 8);
            Rect field = EditorGUI.PrefixLabel(row, label);
            EditorGUIUtility.labelWidth = previousWidth;
            var source = choice.FindPropertyRelative("meshSource");
            float sourceWidth = Mathf.Min(140, field.width * .42f);
            var sourceNames = source.enumDisplayNames;
            var options = new GUIContent[sourceNames.Length];
            for (int i = 0; i < options.Length; i++) options[i] = LocalizedContent(sourceNames[i]);
            source.enumValueIndex = EditorGUI.Popup(new Rect(field.x, field.y, sourceWidth, field.height), source.enumValueIndex, options);
            Rect value = new(field.x + sourceWidth + 4, field.y, Mathf.Max(1, field.width - sourceWidth - 4), field.height);
            if (source.enumValueIndex == (int)DPT_ScatterProfile.ScatterMeshSource.BuiltInPreset)
            {
                var preset = choice.FindPropertyRelative("builtInPreset");
                var names = preset.enumDisplayNames;
                var presets = new GUIContent[names.Length];
                for (int i = 0; i < names.Length; i++) presets[i] = LocalizedContent(names[i], PresetTooltip((DPT_ScatterProfile.BuiltInPreset)i));
                preset.enumValueIndex = EditorGUI.Popup(value, preset.enumValueIndex, presets);
            }
            else
                EditorGUI.PropertyField(value, choice.FindPropertyRelative("mesh"), GUIContent.none);
        }
        private static void DrawCoverageAndSlope(SerializedProperty definition)
        {
            Rect row = EditorGUILayout.GetControlRect();
            SerializedProperty minimum = definition.FindPropertyRelative("minimumBiomeWeight");
            SerializedProperty maximum = definition.FindPropertyRelative("maximumBiomeWeight");
            SerializedProperty slope = definition.FindPropertyRelative("maximumSlope");
            if (EditorGUIUtility.currentViewWidth < 600)
            {
                DrawCoverageRange(row, minimum, maximum);
                DrawCompactField(EditorGUILayout.GetControlRect(), slope, "Max Slope", "Maximum surface slope in degrees.");
                return;
            }
            float width = (row.width - 16) * .5f;
            DrawCoverageRange(new Rect(row.x, row.y, width, row.height), minimum, maximum);
            DrawCompactField(new Rect(row.x + width + 16, row.y, width, row.height), slope, "Max Slope", "Maximum surface slope in degrees.");
        }

        private static void DrawCoverageRange(Rect rect, SerializedProperty minimum, SerializedProperty maximum)
        {
            GUIContent content = LocalizedContent("Coverage", "Spawn only where combined coverage of the targeted biomes is within this range (0-1). Lower the maximum below 1 to exclude solid biome interiors. For water edges, target Water only.");
            float previous = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = Mathf.Max(90, EditorStyles.label.CalcSize(content).x + 8);
            Rect field = EditorGUI.PrefixLabel(rect, content);
            float min = Mathf.Clamp01(minimum.floatValue);
            float max = Mathf.Clamp(maximum.floatValue, min, 1f);
            GUIContent values = new($"{min:0.00}-{max:0.00}", content.tooltip);
            float readoutWidth = EditorStyles.miniLabel.CalcSize(values).x + 4;
            Rect slider = new(field.x, field.y, Mathf.Max(1, field.width - readoutWidth - 6), field.height);
            EditorGUI.BeginChangeCheck();
            EditorGUI.MinMaxSlider(slider, ref min, ref max, 0, 1);
            if (EditorGUI.EndChangeCheck())
            {
                minimum.floatValue = min;
                maximum.floatValue = max;
                values.text = $"{min:0.00}-{max:0.00}";
            }
            GUI.Label(new Rect(field.xMax - readoutWidth, field.y, readoutWidth, field.height), values, EditorStyles.miniLabel);
            GUI.Label(slider, new GUIContent(string.Empty, content.tooltip));
            EditorGUIUtility.labelWidth = previous;
        }

        private static void DrawScaleAndOffset(SerializedProperty definition)
        {
            Rect row = EditorGUILayout.GetControlRect();
            SerializedProperty scale = definition.FindPropertyRelative("scale");
            SerializedProperty offset = definition.FindPropertyRelative("surfaceOffset");
            if (EditorGUIUtility.currentViewWidth < 600)
            {
                DrawScaleRange(row, scale);
                DrawCompactField(EditorGUILayout.GetControlRect(), offset, "Offset", "Distance from the surface along its normal.");
                return;
            }
            float width = (row.width - 16) * .5f;
            DrawScaleRange(new Rect(row.x, row.y, width, row.height), scale);
            DrawCompactField(new Rect(row.x + width + 16, row.y, width, row.height), offset, "Offset", "Distance from the surface along its normal.");
        }

        private static void DrawScaleRange(Rect rect, SerializedProperty property)
        {
            Vector2 scale = property.vector2Value;
            float min = Mathf.Max(.001f, Mathf.Min(scale.x, scale.y));
            float max = Mathf.Max(min, Mathf.Max(scale.x, scale.y));
            float limit = Mathf.Max(5, Mathf.Ceil(max));
            GUIContent content = LocalizedContent("Scale", "Random scale range for scatter clumps. Drag either handle to set the minimum and maximum.");
            float previous = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = Mathf.Max(90, EditorStyles.label.CalcSize(content).x + 8);
            Rect field = EditorGUI.PrefixLabel(rect, content);
            GUIContent values = new($"{min:0.00}-{max:0.00}", content.tooltip);
            float readoutWidth = EditorStyles.miniLabel.CalcSize(values).x + 4;
            Rect slider = new(field.x, field.y, Mathf.Max(1, field.width - readoutWidth - 6), field.height);
            EditorGUI.BeginChangeCheck();
            EditorGUI.MinMaxSlider(slider, ref min, ref max, .001f, limit);
            if (EditorGUI.EndChangeCheck())
            {
                property.vector2Value = new Vector2(min, Mathf.Max(min, max));
                values.text = $"{min:0.00}-{max:0.00}";
            }
            GUI.Label(new Rect(field.xMax - readoutWidth, field.y, readoutWidth, field.height), values, EditorStyles.miniLabel);
            GUI.Label(slider, new GUIContent(string.Empty, content.tooltip));
            EditorGUIUtility.labelWidth = previous;
        }

        private static void DrawAlignmentAndAnimation(SerializedProperty definition, GameObject target)
        {
            Rect row = EditorGUILayout.GetControlRect();
            SerializedProperty alignment = definition.FindPropertyRelative("alignToNormal");
            const string alignmentTooltip = "0 keeps scatter aligned to the selected Up Mode. 1 fully follows the terrain normal.";
            if (EditorGUIUtility.currentViewWidth < Mathf.Max(600, AnimationButtonsWidth(definition) * 2 + 64))
            {
                DrawCompactField(row, alignment, "Alignment", alignmentTooltip);
                DrawAnimationButtons(EditorGUILayout.GetControlRect(), definition, target);
                return;
            }
            float width = (row.width - 16) * .5f;
            DrawCompactField(new Rect(row.x, row.y, width, row.height), alignment, "Alignment", alignmentTooltip);
            DrawAnimationButtons(new Rect(row.x + width + 16, row.y, width, row.height), definition, target);
        }

        private static bool HasMeshOutput(SerializedProperty definition)
            => definition.FindPropertyRelative("output").enumValueIndex == (int)DPT_ScatterProfile.ScatterOutput.Meshes ||
                definition.FindPropertyRelative("output").enumValueIndex == (int)DPT_ScatterProfile.ScatterOutput.Both;

        private static float AnimationButtonsWidth(SerializedProperty definition)
        {
            bool meshes = HasMeshOutput(definition);
            return EditorStyles.miniButtonLeft.CalcSize(new GUIContent(T("Enable Wind"))).x + 8f
                + (meshes ? EditorStyles.miniButtonMid : EditorStyles.miniButtonRight).CalcSize(new GUIContent(T("Static Scatter"))).x + 8f
                + (meshes ? EditorStyles.miniButtonRight.CalcSize(new GUIContent(T("Player Interaction"))).x + 8f : 0);
        }

        private static void DrawAnimationButtons(Rect row, SerializedProperty definition, GameObject target)
        {
            SerializedProperty enableWindProperty = definition.FindPropertyRelative("enableWind");
            bool canEnableWind = CanEnableDPTScatterWind(definition, target, out string windTooltip);
            GUIContent windContent = LocalizedContent("Enable Wind", windTooltip);
            GUIContent staticContent = LocalizedContent("Static Scatter",
                "Ignore dynamic biome animation for this group. Placement uses painted biome coverage, and animated density/colour/surface overrides are ignored. Static groups have priority at the shared instance limit. Painting and sculpting still update placement.");
            bool meshes = HasMeshOutput(definition);
            bool wrapWind = meshes && AnimationButtonsWidth(definition) > EditorGUIUtility.currentViewWidth - 56;
            float windWidth = Mathf.Min(row.width, EditorStyles.miniButtonLeft.CalcSize(windContent).x + 8f);
            Rect windRect = new(row.x, row.y, windWidth, row.height);
            GUIStyle staticStyle = meshes && !wrapWind ? EditorStyles.miniButtonMid : meshes ? EditorStyles.miniButtonLeft : EditorStyles.miniButtonRight;
            Rect remaining = wrapWind ? EditorGUILayout.GetControlRect()
                : new Rect(row.x + windWidth, row.y, Mathf.Max(0f, row.width - windWidth), row.height);
            float staticWidth = Mathf.Min(remaining.width, staticStyle.CalcSize(staticContent).x + 8f);
            Rect staticRect = new(remaining.x, remaining.y, staticWidth, remaining.height);
            using (new EditorGUI.DisabledScope(!canEnableWind || !meshes))
            {
                enableWindProperty.boolValue = DPT_ResponsiveGUI.ToggleButton(windRect, windContent, enableWindProperty.boolValue, EditorStyles.miniButtonLeft);
            }
            SerializedProperty staticScatterProperty = definition.FindPropertyRelative("staticScatter");
            staticScatterProperty.boolValue = DPT_ResponsiveGUI.ToggleButton(staticRect, staticContent, staticScatterProperty.boolValue, staticStyle);
            if (meshes)
            {
                GUIContent interactionContent = LocalizedContent("Player Interaction",
                    "Bend this object away from players with Scatter Interaction enabled in Player Surface Effects. Independent of wind and live biome animation. Requires a supported DPT shader.");
                Rect interactionRect = new(remaining.x + staticWidth, remaining.y, Mathf.Max(0f, remaining.width - staticWidth), remaining.height);
                SerializedProperty interaction = definition.FindPropertyRelative("enablePlayerInteraction");
                interaction.boolValue = DPT_ResponsiveGUI.ToggleButton(interactionRect, interactionContent, interaction.boolValue, EditorStyles.miniButtonRight);
            }
        }

        private static void DrawPreviewHeader(DPT_BiomeLibrary library, GameObject target)
        {
            DPT_ScatterRenderer renderer = SyncRenderer(library, target);
            SerializedObject controls = renderer != null ? new SerializedObject(renderer) : null;
            controls?.Update();
            SerializedProperty preview = controls?.FindProperty("editorPreview");
            SerializedProperty afterStroke = controls?.FindProperty("updateAfterStroke");
            bool showAfterStroke = preview?.boolValue == true;
            GUIContent title = LocalizedContent("3D Scatter", "Scatter objects are reusable. Configure the mesh and placement rules once, then add every TerrainAtlas biome the object should spawn on. Each biome target can have its own density multiplier.");
            GUIContent previewLabel = LocalizedContent("Preview", "Show scatter meshes and enabled particle previews outside Play mode. Does not affect runtime rendering.");
            GUIContent updateLabel = LocalizedContent("Update After Stroke", "Keep the current scatter placement during a terrain tool operation, then update affected sources when the operation finishes.");
            GUIStyle previewStyle = showAfterStroke ? EditorStyles.miniButtonLeft : EditorStyles.miniButton;
            float titleWidth = DPT_CoreGUI.FoldoutHeaderStyle.CalcSize(title).x + 20;
            float previewWidth = previewStyle.CalcSize(previewLabel).x + 8;
            float updateWidth = showAfterStroke ? EditorStyles.miniButtonRight.CalcSize(updateLabel).x + 8 : 0;
            Rect header = EditorGUILayout.GetControlRect(false, 22);
            float headerBudget = DPT_ResponsiveGUI.AvailableWidth > 0
                ? DPT_ResponsiveGUI.AvailableWidth : EditorGUIUtility.currentViewWidth - 24;
            bool below = titleWidth + previewWidth + updateWidth + 10 > headerBudget;
            expanded = EditorGUI.Foldout(new Rect(header.x, header.y, below ? header.width : titleWidth, header.height), expanded, title, true, DPT_CoreGUI.FoldoutHeaderStyle);
            Rect row = below ? EditorGUILayout.GetControlRect(false, 22) : new Rect(header.x + titleWidth + 10, header.y, Mathf.Max(0, header.width - titleWidth - 10), header.height);
            float available = Mathf.Min(row.width, previewWidth + updateWidth);
            float fittedPreview = showAfterStroke ? Mathf.Min(previewWidth, available * previewWidth / (previewWidth + updateWidth)) : available;
            Rect previewRect = new(row.x, row.y + 1, fittedPreview, row.height - 2);
            using (new EditorGUI.DisabledScope(renderer == null || Application.isPlaying))
            {
                bool value = DPT_ResponsiveGUI.ToggleButton(previewRect, previewLabel, preview?.boolValue == true, previewStyle);
                if (preview != null) preview.boolValue = value;
                if (showAfterStroke)
                {
                    Rect updateRect = new(previewRect.xMax, previewRect.y, Mathf.Max(0, available - fittedPreview), previewRect.height);
                    afterStroke.boolValue = DPT_ResponsiveGUI.ToggleButton(updateRect, updateLabel, afterStroke.boolValue, EditorStyles.miniButtonRight);
                }
            }
            if (controls != null && controls.ApplyModifiedProperties())
            { renderer.Rebuild(); renderer.Tick(); EditorUtility.SetDirty(renderer); SceneView.RepaintAll(); EditorApplication.QueuePlayerLoopUpdate(); }
            SceneView scene = SceneView.lastActiveSceneView;
            if (showAfterStroke && scene != null && (!scene.sceneViewState.fxEnabled || !scene.sceneViewState.showParticleSystems) && HasParticlePreview(library.scatterProfile))
            {
                EditorGUILayout.HelpBox(T("Scene view Effects or Particles are disabled. Enable them in the Scene view toolbar to see particle previews."), MessageType.Info);
                if (GUILayout.Button(T("Enable Scene Particles"), EditorStyles.miniButton, GUILayout.ExpandWidth(false)))
                { scene.sceneViewState.fxEnabled = true; scene.sceneViewState.showParticleSystems = true; scene.Repaint(); }
            }
        }

        private static bool HasParticlePreview(DPT_ScatterProfile profile)
        {
            if (profile == null || profile.scatterDefinitions == null)
                foreach (var definition in profile.scatterDefinitions)
                if (definition?.HasParticles == true)
                    for (int i = 0; i < definition.ParticleEffectCount; i++)
                    {
                        var effect = definition.GetParticleEffect(i);
                        if (effect?.previewInEditor == true && effect.trigger == DPT_ScatterProfile.ParticleTrigger.Continuous &&
                            ((effect.preset >= DPT_ParticlePreset.Pollen && effect.preset <= DPT_ParticlePreset.WaterfallSplash) ||
                             (effect.preset == DPT_ParticlePreset.Custom && effect.prefab != null))) return true;
                    }
            return false;
        }

        private static string PresetTooltip(DPT_ScatterProfile.BuiltInPreset preset)
        {
            return preset switch
            {
                DPT_ScatterProfile.BuiltInPreset.Grass => "9-blade near / 6-blade distant LOD",
                DPT_ScatterProfile.BuiltInPreset.Pebbles => "Worn, rounded pebble clusters with a simpler distant LOD.",
                DPT_ScatterProfile.BuiltInPreset.Rocks => "Angular rock clusters with broad fracture faces and a simpler distant LOD.",
                DPT_ScatterProfile.BuiltInPreset.Flowers => "3-flower near / 2-flower distant LOD",
                DPT_ScatterProfile.BuiltInPreset.Mushrooms => "3-mushroom near / 2-mushroom distant LOD",
                DPT_ScatterProfile.BuiltInPreset.ShortGrass => "Low grass tufts with a simpler distant LOD.",
                DPT_ScatterProfile.BuiltInPreset.TallGrass => "Tall curved grass blades with a simpler distant LOD.",
                DPT_ScatterProfile.BuiltInPreset.Ferns => "Leafy fern fronds with fewer leaflets in the distant LOD.",
                DPT_ScatterProfile.BuiltInPreset.Reeds => "Compact reeds with seed heads and a simpler distant LOD.",
                DPT_ScatterProfile.BuiltInPreset.Clover => "Low clover clusters with a simpler distant LOD.",
                DPT_ScatterProfile.BuiltInPreset.Shrubs => "Small leafy shrubs with a simpler distant LOD.",
                DPT_ScatterProfile.BuiltInPreset.Crystals => "Faceted crystal clusters with a simpler distant LOD.",
                DPT_ScatterProfile.BuiltInPreset.Lavender => "Slender lavender stems with purple flower spikes and a simpler distant LOD.",
                _ => "Ground-hugging fallen branches with two attached twigs and one in the distant LOD."
            };
        }

        internal static void DrawGlobalSettings(DPT_BiomeLibrary library, GameObject target)
        {
            if (library == null)
            {
                return;
            }

            DrawPreviewHeader(library, target);
            if (!expanded)
            {
                return;
            }

            DPT_ScatterProfile profile = library.scatterProfile;
            if (profile == null)
            {
                _ = EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.HelpBox(
                    T("Create a scatter library, then define reusable scatter objects and choose every biome each object can spawn on."),
                    MessageType.Info);

                if (GUILayout.Button(T("Create Scatter Library"), GUILayout.ExpandWidth(false)))
                {
                    profile = EnsureProfile(library);
                    if (profile != null)
                    {
                        AddScatterDefinition(profile, library, target);
                        _ = SyncRenderer(library, target);
                    }
                }

                EditorGUILayout.EndVertical();
                return;
            }

            if (profile.EnsureSerializedData())
            {
                EditorUtility.SetDirty(profile);
            }

            EnsureBuiltInGradientDefaults(profile);

            DrawScatterComponentSetup(library, target);

            _ = EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            SerializedObject serialized = new(profile);
            serialized.Update();

            SerializedProperty definitions = serialized.FindProperty("scatterDefinitions");
            if (definitions == null)
            {
                EditorGUILayout.HelpBox(
                    T("Scatter profile data could not be read. Reimport DPT_ScatterProfile.cs."),
                    MessageType.Error);
                EditorGUILayout.EndVertical();
                return;
            }

            for (int i = 0; i < definitions.arraySize; i++)
            {
                SerializedProperty definition = definitions.GetArrayElementAtIndex(i);
                SerializedProperty nameProperty = definition.FindPropertyRelative("name");
                string title = string.IsNullOrWhiteSpace(nameProperty.stringValue)
                    ? T($"Scatter Object {i + 1}")
                    : nameProperty.stringValue;

                definition.isExpanded = EditorGUILayout.Foldout(
                    definition.isExpanded,
                    title,
                    true);

                if (!definition.isExpanded)
                {
                    continue;
                }

                _ = EditorGUILayout.BeginVertical(EditorStyles.helpBox);

                DrawLocalizedPropertyField(
                    nameProperty,
                    "Scatter Object",
                    "Reusable scatter definition. One object can target any number of biomes.");

                DrawBiomeTargets(
                    library,
                    definition.FindPropertyRelative("targetBiomes"));

                SerializedProperty output = definition.FindPropertyRelative("output");
                int previousOutput = output.enumValueIndex;
                output.enumValueIndex = EditorGUILayout.Popup(
                    LocalizedContent("Scatter Output", "Choose the visible output. Scatter Audio is configured separately and can accompany any output."),
                    output.enumValueIndex, new[] { T("Meshes"), T("Particles"), T("Meshes + Particles"), T("Audio Only") });
                if (output.enumValueIndex != previousOutput) definition.FindPropertyRelative("particles").isExpanded = true;
                if (output.enumValueIndex != previousOutput && output.enumValueIndex == (int)DPT_ScatterProfile.ScatterOutput.Audio)
                {
                    definition.FindPropertyRelative("audio").isExpanded = true;
                    definition.FindPropertyRelative("audio").FindPropertyRelative("sound").FindPropertyRelative("enabled").boolValue = true;
                }

                EditorGUILayout.Space(3);
                EditorGUILayout.LabelField(T("Placement"), EditorStyles.miniBoldLabel);

                DrawPair(definition.FindPropertyRelative("density"), "Density", "Expected clumps per square metre. Each target biome can change this with its Density Multiplier.",
                    definition.FindPropertyRelative("minimumSpacing"), "Spacing", "Minimum world-space distance between clump centres in this scatter list, including across tile boundaries. 0 keeps unrestricted placement. Spacing can lower the final density.");
                DrawPair(definition.FindPropertyRelative("patchSize"), "Patch Size", "World size of the grass patches. 0 gives even coverage.",
                    definition.FindPropertyRelative("patchCoverage"), "Patch Coverage", "Lower values leave larger clear gaps between patches.");
                DrawCoverageAndSlope(definition);
                DrawScaleAndOffset(definition);
                DrawAlignmentAndAnimation(definition, target);
                if (HasMeshOutput(definition) && definition.FindPropertyRelative("enablePlayerInteraction").boolValue)
                    DrawCompactField(EditorGUILayout.GetControlRect(), definition.FindPropertyRelative("interactionBendDistance"), "Bend Distance",
                        "Maximum tip displacement in world metres. Roots stay anchored. Enable Scatter Interaction in the player's Player Surface Effects component.");
                if (HasMeshOutput(definition))
                {
                    EditorGUILayout.Space(3);
                    EditorGUILayout.LabelField(T("Shadows"), EditorStyles.miniBoldLabel);
                    DrawPair(definition.FindPropertyRelative("shadowDistance"), "Shadow Distance", "Maximum shadow caster distance in world metres. 0 uses the profile's Maximum Distance.",
                        definition.FindPropertyRelative("shadowDensity"), "Shadow Density", "Fraction of visible scatter retained as shadow casters. Reducing this leaves the visible meshes intact.");
                    var shadowMesh = definition.FindPropertyRelative("shadowMesh");
                    shadowMesh.enumValueIndex = EditorGUILayout.Popup(LocalizedContent("Shadow Mesh", "Match the visible scatter LOD, or use its cheaper distant mesh for all shadows when one is available."),
                        shadowMesh.enumValueIndex, new[] { T("Match Scatter"), T("Distant Mesh") });
                }

                EditorGUILayout.Space(3);
                if (HasMeshOutput(definition))
                    DrawVariants(definition.FindPropertyRelative("variants"), target);
                if (output.enumValueIndex == (int)DPT_ScatterProfile.ScatterOutput.Particles || output.enumValueIndex == (int)DPT_ScatterProfile.ScatterOutput.Both)
                    DPT_ParticleEffectEditor.DrawScatterLayers(definition);
                DPT_SurfaceAudioEditor.Scatter(definition.FindPropertyRelative("audio"));

                EditorGUILayout.Space(3);
                GUI.backgroundColor = new Color(1f, 0.72f, 0.72f);
                bool remove = GUILayout.Button(T("Remove Scatter Object"), GUILayout.ExpandWidth(false));
                GUI.backgroundColor = Color.white;

                EditorGUILayout.EndVertical();

                if (remove)
                {
                    definitions.DeleteArrayElementAtIndex(i);
                    break;
                }

                EditorGUILayout.Space(3);
            }

            if (GUILayout.Button(T("+ Add Scatter Object"), GUILayout.ExpandWidth(false)))
            {
                int newIndex = definitions.arraySize;
                definitions.arraySize++;
                SerializedProperty definition = definitions.GetArrayElementAtIndex(newIndex);

                definition.FindPropertyRelative("name").stringValue =
                    $"Scatter Object {newIndex + 1}";
                definition.FindPropertyRelative("density").floatValue = 1f;
                definition.FindPropertyRelative("output").enumValueIndex = 0;
                DPT_ParticleEffectEditor.ResetScatter(definition.FindPropertyRelative("particles"));
                definition.FindPropertyRelative("additionalParticleEffects").ClearArray();
                definition.FindPropertyRelative("sharedParticleLimit").intValue = 1000;
                DPT_SurfaceAudioEditor.ResetScatter(definition.FindPropertyRelative("audio"));
                definition.FindPropertyRelative("minimumSpacing").floatValue = 0f;
                definition.FindPropertyRelative("minimumBiomeWeight").floatValue = 0.05f;
                definition.FindPropertyRelative("staticScatter").boolValue = false;
                definition.FindPropertyRelative("maximumBiomeWeight").floatValue = 1f;
                definition.FindPropertyRelative("maximumSlope").floatValue = 55f;
                definition.FindPropertyRelative("scale").vector2Value = new Vector2(0.7f, 1.3f);
                definition.FindPropertyRelative("alignToNormal").floatValue = 1f;
                definition.FindPropertyRelative("surfaceOffset").floatValue = 0f;
                definition.FindPropertyRelative("enableWind").boolValue = false;
                definition.FindPropertyRelative("enablePlayerInteraction").boolValue = false;
                definition.FindPropertyRelative("interactionBendDistance").floatValue = 0.5f;
                definition.FindPropertyRelative("shadowDistance").floatValue = 0;
                definition.FindPropertyRelative("shadowDensity").floatValue = 1;
                definition.FindPropertyRelative("shadowMesh").intValue = 0;

                SerializedProperty targets = definition.FindPropertyRelative("targetBiomes");
                targets.arraySize = 1;
                SerializedProperty targetBiome = targets.GetArrayElementAtIndex(0);
                targetBiome.FindPropertyRelative("biomeID").intValue = FirstTerrainBiomeID(library);
                targetBiome.FindPropertyRelative("densityMultiplier").floatValue = 1f;

                SerializedProperty variants = definition.FindPropertyRelative("variants");
                variants.arraySize = 3;
                ConfigureNewVariant(variants.GetArrayElementAtIndex(0), target);
                variants.GetArrayElementAtIndex(0).FindPropertyRelative("probability").floatValue = 3;
                ConfigureNewVariant(variants.GetArrayElementAtIndex(1), target, 1);
                SerializedProperty shortGrass = variants.GetArrayElementAtIndex(1);
                shortGrass.FindPropertyRelative("shapeSeed").intValue = 11;
                shortGrass.FindPropertyRelative("builtInPreset").enumValueIndex = (int)DPT_ScatterProfile.BuiltInPreset.ShortGrass;
                shortGrass.FindPropertyRelative("heightGradient").gradientValue = DPT_ScatterProfile.CreateDefaultGradient(DPT_ScatterProfile.BuiltInPreset.ShortGrass);
                shortGrass.FindPropertyRelative("probability").floatValue = 2;
                ConfigureNewVariant(variants.GetArrayElementAtIndex(2), target, 2);
                SerializedProperty tallGrass = variants.GetArrayElementAtIndex(2);
                tallGrass.FindPropertyRelative("shapeSeed").intValue = 29;
                tallGrass.FindPropertyRelative("builtInPreset").enumValueIndex = (int)DPT_ScatterProfile.BuiltInPreset.TallGrass;
                tallGrass.FindPropertyRelative("heightGradient").gradientValue = DPT_ScatterProfile.CreateDefaultGradient(DPT_ScatterProfile.BuiltInPreset.TallGrass);
                tallGrass.FindPropertyRelative("probability").floatValue = .5f;

                definition.isExpanded = true;
            }

            bool changed = serialized.ApplyModifiedProperties();
            if (changed)
            {
                MarkProfileChanged(profile, target, library);
            }

            EditorGUILayout.Space(5);
            settingsExpanded = EditorGUILayout.Foldout(
                settingsExpanded,
                T("Scatter Settings"),
                true);

            if (settingsExpanded)
            {
                DrawSettings(profile, library, target);
            }

            EditorGUILayout.EndVertical();
        }

        private static void DrawBiomeTargets(
            DPT_BiomeLibrary library,
            SerializedProperty targets)
        {
            EditorGUILayout.Space(3);
            EditorGUILayout.LabelField(T("Target Biomes"), EditorStyles.miniBoldLabel);

            if (targets == null)
            {
                EditorGUILayout.HelpBox(T("Target biome data is missing."), MessageType.Error);
                return;
            }

            List<BiomePreset> biomes = library.terrainBiomes;
            if (biomes == null || biomes.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    T("The TerrainAtlas biome library is empty."),
                    MessageType.Warning);
                return;
            }

            string[] labels = new string[biomes.Count];
            int[] values = new int[biomes.Count];
            for (int i = 0; i < biomes.Count; i++)
            {
                BiomePreset biome = biomes[i];
                labels[i] = biome != null
                    ? $"{biome.name}  (#{biome.id})"
                    : T($"Missing Biome {i}");
                values[i] = biome != null ? biome.id : i;
            }

            HashSet<int> seen = new();
            for (int i = 0; i < targets.arraySize; i++)
            {
                SerializedProperty target = targets.GetArrayElementAtIndex(i);
                SerializedProperty biomeID = target.FindPropertyRelative("biomeID");
                SerializedProperty multiplier = target.FindPropertyRelative("densityMultiplier");

                Rect row = EditorGUILayout.GetControlRect();
                bool compact = EditorGUIUtility.currentViewWidth >= 600;
                float popupWidth = compact ? (row.width - 32) * .48f : row.width - 28;
                Rect popup = new(row.x, row.y, popupWidth, row.height);
                biomeID.intValue = EditorGUI.IntPopup(popup, biomeID.intValue, labels, values);
                GUI.Label(popup, new GUIContent(string.Empty, T("TerrainAtlas biome this scatter object may spawn on.")));
                Rect density = compact ? new Rect(row.x + popupWidth + 12, row.y, row.width - popupWidth - 44, row.height) : EditorGUILayout.GetControlRect();
                GUIContent multiplierLabel = LocalizedContent("Density Multiplier", "Multiplies this scatter object's base density only on this biome. 1 keeps the base density; 0 disables it on this biome.");
                float previous = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = Mathf.Min(EditorStyles.label.CalcSize(multiplierLabel).x + 6, density.width * .48f);
                multiplier.floatValue = EditorGUI.Slider(density, multiplierLabel, multiplier.floatValue, 0, 2);
                EditorGUIUtility.labelWidth = previous;
                if (GUI.Button(new Rect(row.xMax - 24, row.y, 24, row.height), new GUIContent("×", T("Remove Target Biome")), EditorStyles.miniButton))
                { targets.DeleteArrayElementAtIndex(i); break; }

                if (!seen.Add(biomeID.intValue))
                {
                    EditorGUILayout.HelpBox(
                        T("This biome is already targeted by this scatter object. Duplicate targets are ignored at runtime."),
                        MessageType.Warning);
                }

            }

            int addID = FirstUnusedBiomeID(library, targets);
            using (new EditorGUI.DisabledScope(addID < 0))
            {
                if (GUILayout.Button(
                    addID >= 0 ? T("+ Add Target Biome") : T("All Biomes Already Added"), GUILayout.ExpandWidth(false)))
                {
                    int index = targets.arraySize;
                    targets.arraySize++;
                    SerializedProperty target = targets.GetArrayElementAtIndex(index);
                    target.FindPropertyRelative("biomeID").intValue = addID;
                    target.FindPropertyRelative("densityMultiplier").floatValue = 1f;
                }
            }
        }

        private static void DrawVariants(
            SerializedProperty variants,
            GameObject target)
        {
            EditorGUILayout.LabelField(T("Mesh Variants"), EditorStyles.miniBoldLabel);

            for (int j = 0; j < variants.arraySize; j++)
            {
                SerializedProperty choice = variants.GetArrayElementAtIndex(j);
                _ = EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                choice.isExpanded = EditorGUILayout.Foldout(choice.isExpanded,
                    T($"Variant {j + 1}") + ": " + T(choice.FindPropertyRelative("meshSource").enumValueIndex == 0
                        ? choice.FindPropertyRelative("builtInPreset").enumDisplayNames[choice.FindPropertyRelative("builtInPreset").enumValueIndex]
                        : "Custom Mesh"), true);
                if (!choice.isExpanded) { EditorGUILayout.EndVertical(); continue; }

                SerializedProperty meshSourceProperty =
                    choice.FindPropertyRelative("meshSource");

                var previousPreset = (DPT_ScatterProfile.BuiltInPreset)choice.FindPropertyRelative("builtInPreset").enumValueIndex;
                DrawMeshSourceRow(choice);

                DPT_ScatterProfile.ScatterMeshSource meshSource =
                    (DPT_ScatterProfile.ScatterMeshSource)
                    meshSourceProperty.enumValueIndex;

                SerializedProperty meshOverride =
                    choice.FindPropertyRelative("mesh");
                SerializedProperty farMeshOverride =
                    choice.FindPropertyRelative("farMesh");
                SerializedProperty submeshProperty =
                    choice.FindPropertyRelative("submesh");

                if (meshSource == DPT_ScatterProfile.ScatterMeshSource.BuiltInPreset)
                {
                    SerializedProperty presetProperty =
                        choice.FindPropertyRelative("builtInPreset");
                    DPT_ScatterProfile.BuiltInPreset preset =
                        (DPT_ScatterProfile.BuiltInPreset)
                        presetProperty.enumValueIndex;

                    if (preset != previousPreset && choice.FindPropertyRelative("normalSmoothingAngle").floatValue == (previousPreset == DPT_ScatterProfile.BuiltInPreset.Crystals || previousPreset == DPT_ScatterProfile.BuiltInPreset.Rocks ? 0 : 180))
                    {
                        choice.FindPropertyRelative("normalSmoothingAngle").floatValue = preset == DPT_ScatterProfile.BuiltInPreset.Crystals || preset == DPT_ScatterProfile.BuiltInPreset.Rocks ? 0 : 180;
                    }

                    if (preset != previousPreset && MatchesDefaultRamp(choice.FindPropertyRelative("heightGradient").gradientValue, previousPreset))
                    {
                        choice.FindPropertyRelative("heightGradient").gradientValue = DPT_ScatterProfile.CreateDefaultGradient(preset);
                    }

                    DrawPair(choice.FindPropertyRelative("shapeSeed"), "Shape Seed", "Changes the generated shape without changing scatter placement. Use different seeds to mix natural-looking variations of the same preset.",
                        choice.FindPropertyRelative("normalSmoothingAngle"), "Smoothing Angle", "Maximum angle in degrees between faces whose normals are blended. 0 keeps faces flat; 180 smooths all adjoining faces. Custom meshes keep their authored normals.");
                    DrawLocalizedPropertyField(choice.FindPropertyRelative("heightGradient"), "Vertex Colour Ramp",
                        "Evaluated locally from bottom to top for each generated element. With Emissive enabled, HDR colours set glow brightness and ramp alpha sets glow coverage.");
                    DrawPair(choice.FindPropertyRelative("roughness"), "Smoothness", "Surface smoothness for generated meshes. Custom meshes retain their authored surface data.",
                        choice.FindPropertyRelative("metallic"), "Metallic", "Metallic value for generated meshes, packed into UV3.R. Custom meshes keep their authored UV3 data.");

                    submeshProperty.intValue = 0;
                }
                else
                {
                    Mesh customMesh = meshOverride.objectReferenceValue as Mesh;
                    if (customMesh == null)
                    {
                        EditorGUILayout.HelpBox(
                            T("Assign a custom mesh."),
                            MessageType.Info);
                    }
                    else if (customMesh.subMeshCount > 1)
                    {
                        int maxSubmesh = customMesh.subMeshCount - 1;
                        submeshProperty.intValue = EditorGUILayout.IntSlider(
                            LocalizedContent("Submesh Index"),
                            Mathf.Clamp(submeshProperty.intValue, 0, maxSubmesh),
                            0,
                            maxSubmesh);
                    }
                    else
                    {
                        submeshProperty.intValue = 0;
                    }

                    DrawLocalizedPropertyField(
                        farMeshOverride,
                        "Distant Mesh",
                        "Optional cheaper custom mesh used by the scatter LOD system.");

                    Mesh customFarMesh =
                        farMeshOverride.objectReferenceValue as Mesh;

                    if (customFarMesh != null &&
                        submeshProperty.intValue >= customFarMesh.subMeshCount)
                    {
                        EditorGUILayout.HelpBox(
                            T($"Submesh {submeshProperty.intValue} does not exist on the distant mesh."),
                            MessageType.Warning);
                    }


                }

                SerializedProperty materialOverride =
                    choice.FindPropertyRelative("material");

                if (materialOverride.objectReferenceValue == null)
                {
                    Material terrainMaterial = ResolveTerrainMaterial(target);
                    if (terrainMaterial != null)
                    {
                        materialOverride.objectReferenceValue = terrainMaterial;
                    }
                }

                DrawLocalizedPropertyField(
                    materialOverride,
                    "Material",
                    "Defaults to the active terrain material.");

                Material overrideMaterial =
                    materialOverride.objectReferenceValue as Material;

                if (overrideMaterial != null && !overrideMaterial.enableInstancing)
                {
                    EditorGUILayout.HelpBox(
                        T("This material must have GPU Instancing enabled."),
                        MessageType.Warning);

                    if (GUILayout.Button(T("Enable GPU Instancing"), GUILayout.ExpandWidth(false)))
                    {
                        Undo.RecordObject(
                            overrideMaterial,
                            T("Enable Scatter Instancing"));
                        overrideMaterial.enableInstancing = true;
                        EditorUtility.SetDirty(overrideMaterial);
                    }
                }

                if (meshSource == DPT_ScatterProfile.ScatterMeshSource.BuiltInPreset)
                {
                    DrawPair(choice.FindPropertyRelative("emissive"), "Emissive", "Use the colour ramp as emissive colour. HDR colours control brightness; ramp alpha controls glow coverage. The terrain material's emission controls also apply.",
                        choice.FindPropertyRelative("probability"), "Relative Chance", "A value of 2 is selected twice as often as a value of 1.");
                }
                else
                {
                    DrawLocalizedPropertyField(choice.FindPropertyRelative("probability"), "Relative Chance",
                    "A value of 2 is selected twice as often as a value of 1.");
                }

                Color previousColor = GUI.backgroundColor;
                GUI.backgroundColor = DPT_CoreGUI.ButtonRed;
                bool removeVariant =
                    GUILayout.Button(T("Remove Mesh Variant"), GUILayout.ExpandWidth(false));
                GUI.backgroundColor = previousColor;

                EditorGUILayout.EndVertical();

                if (removeVariant)
                {
                    variants.DeleteArrayElementAtIndex(j);
                    break;
                }
            }

            if (GUILayout.Button(T("+ Add Mesh Variant"), GUILayout.ExpandWidth(false)))
            {
                int index = variants.arraySize;
                variants.arraySize++;
                ConfigureNewVariant(
                    variants.GetArrayElementAtIndex(index),
                    target, index);
            }
        }

        private static void ConfigureNewVariant(
            SerializedProperty choice,
            GameObject target, int variantIndex = 0)
        {
            choice.isExpanded = true;
            choice.FindPropertyRelative("meshSource").enumValueIndex =
                (int)DPT_ScatterProfile.ScatterMeshSource.BuiltInPreset;
            choice.FindPropertyRelative("mesh").objectReferenceValue = null;
            choice.FindPropertyRelative("material").objectReferenceValue =
                ResolveTerrainMaterial(target);
            choice.FindPropertyRelative("farMesh").objectReferenceValue = null;
            choice.FindPropertyRelative("probability").floatValue = 1f;
            choice.FindPropertyRelative("shapeSeed").intValue = variantIndex * 17;
            choice.FindPropertyRelative("builtInGrassShading").enumValueIndex =
                (int)DPT_ScatterProfile.BuiltInGrassShading.Smooth;
            choice.FindPropertyRelative("builtInPebbleStyle").enumValueIndex =
                (int)DPT_ScatterProfile.BuiltInPebbleStyle.Smooth;
            choice.FindPropertyRelative("normalSmoothingAngle").floatValue = 180;
            choice.FindPropertyRelative("builtInPreset").enumValueIndex =
                (int)DPT_ScatterProfile.BuiltInPreset.Grass;
            choice.FindPropertyRelative("colorMode").enumValueIndex =
                (int)DPT_ScatterProfile.ScatterColorMode.HeightGradient;
            choice.FindPropertyRelative("heightGradient").gradientValue =
                DPT_ScatterProfile.CreateDefaultGrassGradient();
            choice.FindPropertyRelative("roughness").floatValue = 0.2f;
            choice.FindPropertyRelative("metallic").floatValue = 0f;
            choice.FindPropertyRelative("emissive").boolValue = false;
            choice.FindPropertyRelative("submesh").intValue = 0;
        }

        private static bool MatchesDefaultRamp(Gradient ramp, DPT_ScatterProfile.BuiltInPreset preset)
        {
            if (ramp == null)
            {
                return true;
            }

            Gradient expected = DPT_ScatterProfile.CreateDefaultGradient(preset);
            GradientColorKey[] actualColors = ramp.colorKeys; GradientColorKey[] expectedColors = expected.colorKeys;
            GradientAlphaKey[] actualAlpha = ramp.alphaKeys; GradientAlphaKey[] expectedAlpha = expected.alphaKeys;
            if (ramp.mode != expected.mode || actualColors.Length != expectedColors.Length || actualAlpha.Length != expectedAlpha.Length)
            {
                return false;
            }

            for (int i = 0; i < actualColors.Length; i++)
            {
                if (!actualColors[i].color.Equals(expectedColors[i].color) || actualColors[i].time != expectedColors[i].time)
                {
                    return false;
                }
            }

            for (int i = 0; i < actualAlpha.Length; i++)
            {
                if (actualAlpha[i].alpha != expectedAlpha[i].alpha || actualAlpha[i].time != expectedAlpha[i].time)
                {
                    return false;
                }
            }

            return true;
        }

        private static void DrawSettings(DPT_ScatterProfile profile, DPT_BiomeLibrary library, GameObject target)
        {
            SerializedObject controls = new(profile); controls.Update();
            DPT_ScatterRenderer renderer = SyncRenderer(library, target);
            SerializedObject rendering = renderer != null ? new SerializedObject(renderer) : null;
            rendering?.Update();
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(T("Distance & LOD"), EditorStyles.miniBoldLabel);
                DrawPair(controls.FindProperty("maximumDistance"), "Draw Distance", "Scatter is not submitted beyond this camera distance.",
                    controls.FindProperty("lodDistance"), "LOD Distance", "Centre point of the near-to-far scatter transition.");
                DrawPair(controls.FindProperty("lodTransitionDistance"), "Transition", "Width of the stochastic transition band.",
                    controls.FindProperty("farDensity"), "Far Density", "Fraction of instances retained after the LOD transition.");
                DrawPair(controls.FindProperty("windFadeStart"), "Wind Fade Start", "Camera distance in metres where DPT scatter wind starts fading. Used only when Wind Cutoff is greater than zero.",
                    controls.FindProperty("windFadeEnd"), "Wind Cutoff", "Camera distance in metres where DPT scatter wind stops. 0 keeps wind at every distance. Supported DPT shaders only.");
                DrawPair(controls.FindProperty("fadeLiveScatter"), "Live Shrinking", "Smoothly shrink and regrow scatter as live biome strength or scatter density changes. Uses supported DPT scatter shaders. Static scatter stays unchanged.",
                    controls.FindProperty("liveScatterFadeRange"), "Fade Range", "How much of the live density animation each instance takes to shrink or regrow. Larger values give softer, longer transitions.");
                DrawCompactField(EditorGUILayout.GetControlRect(), controls.FindProperty("seed"), "Seed", "Deterministic placement seed.");
                DrawLocalizedPropertyField(controls.FindProperty("maximumAudioSources"), "Shared Audio Source Limit",
                    "Maximum sound sources across all scatter groups on this renderer. Each group also has its own Audio Source Limit.");
            }
            if (rendering != null)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField(LocalizedContent("Preview & Shadows", renderer.terrainRoot != null ? renderer.terrainRoot.name : renderer.name), EditorStyles.miniBoldLabel);
                    DrawCompactField(EditorGUILayout.GetControlRect(), rendering.FindProperty("animateEditorPreview"), "Animate Preview",
                        "Continuously refresh the Scene view for wind or animated scatter materials. Disable for a static preview.");
                    DrawPair(rendering.FindProperty("shadows"), "Cast Shadows", null,
                        rendering.FindProperty("receiveShadows"), "Receive Shadows", null);
                    DrawPair(rendering.FindProperty("gpuRendering"), "GPU Rendering", "Use GPU visibility and LOD in URP. Unsupported materials use CPU instancing automatically.",
                        rendering.FindProperty("followTerrainMotion"), "Follow Terrain", "Keep scatter attached to moving terrain without regenerating placement. Scaling and independent up-reference changes still regenerate it.");
                }
            }
            advancedSettingsExpanded = EditorGUILayout.Foldout(advancedSettingsExpanded, T("Advanced"), true);
            if (advancedSettingsExpanded)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    DrawPair(controls.FindProperty("cellSize"), "Cell Size", "World-space size of scatter batching cells.",
                        controls.FindProperty("windBoundsPadding"), "Wind Bounds", "Extra culling bounds for wind displacement.");
                    DrawPair(controls.FindProperty("maximumInstancesPerTile"), "Instances / Tile", "Maximum retained instances on one source mesh. If requested placement exceeds this budget, valid instances are sampled uniformly across the full tile instead of cutting off part of the terrain.",
                        controls.FindProperty("maximumCandidatesPerTile"), "Candidates / Tile", "Maximum placement samples evaluated on one source mesh. If requested density exceeds this budget, candidate generation is thinned uniformly across the full tile.");
                    if (rendering != null)
                    {
                        DrawPair(rendering.FindProperty("slopeUp"), "Up Mode", "World Up for ordinary terrain, Root Up for rotated terrain, Radial for planetoids.",
                            rendering.FindProperty("autoDiscoverSources"), "Runtime Discovery", "Periodically discover new terrain sources during play. Usually leave off and call RefreshSources after changes to nested terrain hierarchies or LOD membership.");
                        if (rendering.FindProperty("slopeUp").enumValueIndex != 0)
                        {
                            DrawLocalizedPropertyField(rendering.FindProperty("upReference"), "Up Reference", "Optional reference transform for Root Up and Radial.");
                        }
                    }
                }
            }
            if (controls.ApplyModifiedProperties())
            {
                MarkProfileChanged(profile, target, library);
            }

            if (rendering != null && rendering.ApplyModifiedProperties())
            {
                renderer.Rebuild(); EditorUtility.SetDirty(renderer); SceneView.RepaintAll();
            }
            if (renderer == null)
            {
                EditorGUILayout.HelpBox(T("Select a terrain target to create and configure its scatter renderer automatically."), MessageType.Info);
                return;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(new GUIContent(T($"{renderer.InstanceCount:N0} instances on {renderer.TileCount} sources"), T(renderer.Status)), EditorStyles.miniLabel, GUILayout.MinWidth(0));
                if (GUILayout.Button(LocalizedContent("Rebuild Scatter", "Regenerate scatter placement using the current profile and source terrain."), EditorStyles.miniButton, GUILayout.Width(EditorGUIUtility.currentViewWidth < 420 ? 110 : 130)))
                { renderer.Rebuild(); SceneView.RepaintAll(); }
            }
        }


        private static int FirstTerrainBiomeID(
            DPT_BiomeLibrary library)
        {
            if (library == null || library.terrainBiomes == null)
            {
                return 0;
            }

            foreach (BiomePreset biome in library.terrainBiomes)
            {
                if (biome != null)
                {
                    return biome.id;
                }
            }

            return 0;
        }

        private static int FirstUnusedBiomeID(
            DPT_BiomeLibrary library,
            SerializedProperty targets)
        {
            if (library == null || library.terrainBiomes == null)
            {
                return -1;
            }

            HashSet<int> used = new();
            for (int i = 0; i < targets.arraySize; i++)
            {
                _ = used.Add(
                    targets.GetArrayElementAtIndex(i)
                        .FindPropertyRelative("biomeID")
                        .intValue);
            }

            foreach (BiomePreset biome in library.terrainBiomes)
            {
                if (biome != null && !used.Contains(biome.id))
                {
                    return biome.id;
                }
            }

            return -1;
        }

        private static DPT_ScatterProfile EnsureProfile(
            DPT_BiomeLibrary library)
        {
            if (library == null)
            {
                return null;
            }

            if (library.scatterProfile != null)
            {
                if (library.scatterProfile.EnsureSerializedData())
                {
                    EditorUtility.SetDirty(library.scatterProfile);
                }

                return library.scatterProfile;
            }

            string libraryPath =
                AssetDatabase.GetAssetPath(library);

            if (string.IsNullOrEmpty(libraryPath))
            {
                Debug.LogError(
                    T("The Biome Library must be saved as an asset before scatter can be added."));
                return null;
            }

            string directory =
                Path.GetDirectoryName(libraryPath)?.Replace('\\', '/');

            if (string.IsNullOrEmpty(directory))
            {
                directory = "Assets";
            }

            string baseName =
                Path.GetFileNameWithoutExtension(libraryPath);

            string profilePath =
                $"{directory}/{baseName}_Scatter.asset";

            DPT_ScatterProfile profile =
                AssetDatabase.LoadAssetAtPath<DPT_ScatterProfile>(
                    profilePath);

            if (profile == null)
            {
                profile =
                    ScriptableObject.CreateInstance<DPT_ScatterProfile>();
                profile.name =
                    baseName + " Scatter";
                AssetDatabase.CreateAsset(
                    profile,
                    profilePath);
            }

            Undo.RecordObject(
                library,
                T("Create Scatter Library"));

            library.scatterProfile =
                profile;

            EditorUtility.SetDirty(library);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            return profile;
        }

        private static void AddScatterDefinition(
            DPT_ScatterProfile profile,
            DPT_BiomeLibrary library,
            GameObject target)
        {
            if (profile == null)
            {
                return;
            }

            Undo.RecordObject(
                profile,
                T("Add Scatter Object"));

            DPT_ScatterProfile.ScatterDefinition scatter =
                new()
                {
                    name = "Grass",
                    density = 1f,
                    enableWind = false
                };

            scatter.targetBiomes.Add(
                new DPT_ScatterProfile.BiomeTarget
                {
                    biomeID = FirstTerrainBiomeID(library),
                    densityMultiplier = 1f
                });

            scatter.variants.Add(
                new DPT_ScatterProfile.Variant
                {
                    meshSource =
                        DPT_ScatterProfile.ScatterMeshSource.BuiltInPreset,
                    builtInPreset =
                        DPT_ScatterProfile.BuiltInPreset.Grass,
                    colorMode =
                        DPT_ScatterProfile.ScatterColorMode.HeightGradient,
                    heightGradient =
                        DPT_ScatterProfile.CreateDefaultGrassGradient(),
                    material =
                        ResolveTerrainMaterial(target),
                    probability = 3
                });
            scatter.variants.Add(new DPT_ScatterProfile.Variant
            {
                builtInPreset = DPT_ScatterProfile.BuiltInPreset.ShortGrass,
                shapeSeed = 11,
                probability = 2,
                colorMode = DPT_ScatterProfile.ScatterColorMode.HeightGradient,
                heightGradient = DPT_ScatterProfile.CreateDefaultGradient(DPT_ScatterProfile.BuiltInPreset.ShortGrass),
                material = ResolveTerrainMaterial(target)
            });
            scatter.variants.Add(new DPT_ScatterProfile.Variant
            {
                builtInPreset = DPT_ScatterProfile.BuiltInPreset.TallGrass,
                shapeSeed = 29,
                probability = .5f,
                colorMode = DPT_ScatterProfile.ScatterColorMode.HeightGradient,
                heightGradient = DPT_ScatterProfile.CreateDefaultGradient(DPT_ScatterProfile.BuiltInPreset.TallGrass),
                material = ResolveTerrainMaterial(target)
            });

            profile.scatterDefinitions.Add(scatter);
            profile.revision++;

            EditorUtility.SetDirty(profile);
            SceneView.RepaintAll();
        }

        private static bool HasScatter(
            DPT_ScatterProfile profile)
        {
            if (profile == null || profile.scatterDefinitions == null)
            {
                return false;
            }

            foreach (DPT_ScatterProfile.ScatterDefinition scatter
                     in profile.scatterDefinitions)
            {
                if (scatter != null)
                {
                    return true;
                }
            }

            return false;
        }

        private static void EnsureBuiltInGradientDefaults(
            DPT_ScatterProfile profile)
        {
            if (profile == null || profile.scatterDefinitions == null)
            {
                return;
            }

            bool changed = false;

            foreach (DPT_ScatterProfile.ScatterDefinition scatter
                     in profile.scatterDefinitions)
            {
                if (scatter?.variants == null)
                {
                    continue;
                }

                foreach (DPT_ScatterProfile.Variant variant
                         in scatter.variants)
                {
                    if (variant == null ||
                        variant.meshSource !=
                            DPT_ScatterProfile.ScatterMeshSource.BuiltInPreset ||
                        variant.colorMode !=
                            DPT_ScatterProfile.ScatterColorMode.None)
                    {
                        continue;
                    }

                    variant.colorMode =
                        DPT_ScatterProfile.ScatterColorMode.HeightGradient;

                    variant.heightGradient =
                        DPT_ScatterProfile.CreateDefaultGradient(
                            variant.builtInPreset);

                    changed = true;
                }
            }

            if (changed)
            {
                profile.revision++;
                EditorUtility.SetDirty(profile);
            }
        }

        private static void MarkProfileChanged(
            DPT_ScatterProfile profile,
            GameObject target,
            DPT_BiomeLibrary library)
        {
            if (profile == null)
            {
                return;
            }

            profile.revision++;
            EditorUtility.SetDirty(profile);

            if (library != null)
            {
                EditorUtility.SetDirty(library);
            }

            DPT_ScatterRenderer renderer =
                SyncRenderer(library, target);

            if (renderer != null)
            {
                renderer.Rebuild();
            }
            SceneView.RepaintAll();
        }

        private static Material ResolveTerrainMaterial(
            GameObject target)
        {
            if (target == null)
            {
                return null;
            }

            static Material FindOn(GameObject go)
            {
                if (go == null ||
                    !go.TryGetComponent(out MeshRenderer renderer))
                {
                    return null;
                }

                Material[] materials =
                    renderer.sharedMaterials;

                for (int i = 0; i < materials.Length; i++)
                {
                    Material material =
                        materials[i];

                    if (material != null &&
                        material.HasProperty("_Total_Grounds_Count"))
                    {
                        return material;
                    }
                }

                return renderer.sharedMaterial;
            }

            Material direct =
                FindOn(target);

            if (direct != null)
            {
                return direct;
            }

            Transform parent =
                target.transform.parent;

            while (parent != null)
            {
                Material parentMaterial =
                    FindOn(parent.gameObject);

                if (parentMaterial != null)
                {
                    return parentMaterial;
                }

                foreach (MeshRenderer renderer
                         in parent.GetComponentsInChildren<MeshRenderer>(true))
                {
                    Material[] materials =
                        renderer.sharedMaterials;

                    for (int i = 0; i < materials.Length; i++)
                    {
                        Material material =
                            materials[i];

                        if (material != null &&
                            material.HasProperty("_Total_Grounds_Count"))
                        {
                            return material;
                        }
                    }
                }

                parent = parent.parent;
            }

            return null;
        }

        private static void DrawScatterComponentSetup(
            DPT_BiomeLibrary library,
            GameObject target)
        {
            if (library == null ||
                !HasScatter(library.scatterProfile))
            {
                return;
            }

            if (target == null ||
                !target.scene.IsValid())
            {
                EditorGUILayout.HelpBox(
                    T("Select a terrain target to add the Biome Scatter component."),
                    MessageType.Info);
                return;
            }

            GameObject root =
                ResolveRendererRoot(target);

            if (root == null)
            {
                return;
            }

            if (root.TryGetComponent<DPT_ScatterRenderer>(out _))
            {
                return;
            }

            _ = EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            EditorGUILayout.HelpBox(
                T("This terrain does not have a Biome Scatter component yet. Scatter settings can be edited, but nothing will render until the component is added."),
                MessageType.Warning);

            if (GUILayout.Button(
                    T("Add Biome Scatter Component"), GUILayout.ExpandWidth(false),
                    GUILayout.Height(24f)))
            {
                DPT_ScatterRenderer renderer =
                    SyncRenderer(
                        library,
                        target);
                if (renderer != null)
                {
                    Selection.activeGameObject =
                        renderer.gameObject;

                    EditorGUIUtility.PingObject(
                        renderer);

                    SceneView.RepaintAll();
                }
            }

            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(3);
        }

        private static DPT_ScatterRenderer SyncRenderer(
            DPT_BiomeLibrary library,
            GameObject target)
        {
            if (library == null ||
                !HasScatter(library.scatterProfile) ||
                target == null ||
                !target.scene.IsValid())
            {
                return null;
            }

            GameObject root =
                ResolveRendererRoot(target);

            if (root == null)
            {
                return null;
            }

            EnsureTerrainMaterialInstancing(root);

            DPT_ScatterRenderer renderer =
                root.GetComponent<DPT_ScatterRenderer>();

            bool created = false;

            if (renderer == null)
            {
                renderer =
                    Undo.AddComponent<DPT_ScatterRenderer>(root);
                created = true;
            }

            bool changed = created;

            if (renderer.terrainRoot != root.transform)
            {
                if (!created)
                {
                    Undo.RecordObject(
                        renderer,
                        T("Configure Scatter Renderer"));
                }

                renderer.terrainRoot =
                    root.transform;

                changed = true;
            }

            if (renderer.profile != library.scatterProfile)
            {
                if (!created && !changed)
                {
                    Undo.RecordObject(
                        renderer,
                        T("Configure Scatter Renderer"));
                }

                renderer.profile =
                    library.scatterProfile;

                changed = true;
            }

            if (changed)
            {
                renderer.Rebuild();
                EditorUtility.SetDirty(renderer);
            }

            return renderer;
        }

        private static GameObject ResolveRendererRoot(
            GameObject target)
        {
            if (target == null)
            {
                return null;
            }

            DPT_ScatterRenderer existing =
                target.GetComponentInParent<DPT_ScatterRenderer>();

            return existing != null
                ? existing.gameObject
                : DPT_GroundBrushUtility.IsTerrainTile(target) &&
                target.transform.parent != null
                ? target.transform.parent.gameObject
                : target;
        }

        private static void EnsureTerrainMaterialInstancing(
            GameObject root)
        {
            if (root == null)
            {
                return;
            }

            foreach (MeshRenderer renderer
                     in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] materials =
                    renderer.sharedMaterials;

                for (int i = 0; i < materials.Length; i++)
                {
                    Material material =
                        materials[i];

                    if (material == null ||
                        !material.HasProperty("_Total_Grounds_Count") ||
                        material.enableInstancing)
                    {
                        continue;
                    }

                    material.enableInstancing = true;
                    EditorUtility.SetDirty(material);
                }
            }
        }
    }
}
