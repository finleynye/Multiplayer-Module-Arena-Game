using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    internal static class DPT_ParticleEffectEditor
    {
        internal static GUIContent L(string label, string tooltip = "") => new(DPT_Localization.T(label), DPT_Localization.T(tooltip));
        internal static void Field(SerializedProperty property, string label, string tooltip)
        {
            if (property.propertyType == SerializedPropertyType.Boolean)
            {
                property.boolValue = DPT_ResponsiveGUI.ToggleButton(EditorGUILayout.GetControlRect(false, 22), L(label, tooltip), property.boolValue);
                return;
            }
            float previous = EditorGUIUtility.labelWidth;
            GUIContent content = L(label, tooltip);
            float measured = EditorStyles.label.CalcSize(content).x + 8;
            EditorGUIUtility.labelWidth = Mathf.Min(Mathf.Min(220, EditorGUIUtility.currentViewWidth * .6f),
                Mathf.Max(100, Mathf.Max(measured, EditorGUIUtility.currentViewWidth * .4f)));
            EditorGUILayout.PropertyField(property, content);
            EditorGUIUtility.labelWidth = previous;
        }
        internal static void Presets(SerializedProperty preset, SerializedProperty prefab, bool allowNone = false)
        {
            string[] labels = { "Custom", "Pollen", "Grass Flecks", "Water Splash", "Mist", "Rock Dust", "Sand Dust", "Snow Puffs", "Embers", "Waterfall Splash" };
            int[] values = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 };
            if (allowNone || preset.intValue == (int)DPT_ParticlePreset.None)
            {
                var choices = new string[labels.Length + 1]; choices[0] = "None"; labels.CopyTo(choices, 1); labels = choices;
                var ids = new int[values.Length + 1]; ids[0] = (int)DPT_ParticlePreset.None; values.CopyTo(ids, 1); values = ids;
            }
            bool mixed = preset.hasMultipleDifferentValues;
            for (int i = 0; i < labels.Length; i++) labels[i] = DPT_Localization.T(labels[i]);
            float previous = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = Mathf.Min(180, Mathf.Max(100, EditorGUIUtility.currentViewWidth * .4f));
            bool previousMixed = EditorGUI.showMixedValue;
            EditorGUI.showMixedValue = mixed;
            EditorGUI.BeginChangeCheck();
            int selected = System.Array.IndexOf(values, preset.intValue);
            int choiceIndex = EditorGUILayout.Popup(allowNone
                ? L("Particle Preset", "Choose None for footprints or audio alone, a procedural particle effect, or Custom to assign a particle prefab.")
                : L("Particle Preset", "Choose a procedural effect, or Custom to assign your own particle prefab."), Mathf.Max(0, selected), labels);
            int choice = values[choiceIndex];
            bool changed = EditorGUI.EndChangeCheck();
            EditorGUI.showMixedValue = previousMixed;
            EditorGUIUtility.labelWidth = previous;
            if (changed || !mixed)
            {
                preset.intValue = choice;
                if (changed || choice != 0) prefab.objectReferenceValue = null;
            }
            if (choice == 0 && !mixed) Field(prefab, "Particle Prefab", "Shape, colour, lifetime and motion come from this particle prefab.");
            if (!mixed && choice == (int)DPT_ParticlePreset.WaterSplash)
                EditorGUILayout.HelpBox(DPT_Localization.T("Water Splash: a brief burst of droplets and expanding surface ripples for footsteps or small impacts."), MessageType.Info);
            else if (!mixed && choice == (int)DPT_ParticlePreset.WaterfallSplash)
                EditorGUILayout.HelpBox(DPT_Localization.T("Waterfall Splash: denser impact spray, surface foam, ripples and drifting mist. Use continuous emission at the waterfall base."), MessageType.Info);
        }
        internal static void DrawScatterLayers(SerializedProperty definition)
        {
            Field(definition.FindPropertyRelative("sharedParticleLimit"), "Shared Particle Limit",
                "Maximum living particles across every effect in this scatter group. Each effect retains its own Particle Limit. Capacity is divided proportionally between effects, preventing their combined counts from exceeding this limit.");
            DrawScatter(definition.FindPropertyRelative("particles"));
            SerializedProperty additional = definition.FindPropertyRelative("additionalParticleEffects");
            if (additional == null) return;
            for (int i = 0; i < additional.arraySize; i++)
            {
                SerializedProperty layer = additional.GetArrayElementAtIndex(i);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        layer.isExpanded = EditorGUILayout.Foldout(layer.isExpanded,
                            L("Particle Effect " + (i + 2)), true);
                        Color previousColor = GUI.backgroundColor;
                        GUI.backgroundColor = DPT.Core.Editor.DPT_CoreGUI.ButtonRed;
                        bool remove = GUILayout.Button(L("Remove Effect", "Remove this additional particle effect."), GUILayout.Width(110));
                        GUI.backgroundColor = previousColor;
                        if (remove)
                        {
                            additional.DeleteArrayElementAtIndex(i);
                            return;
                        }
                    }
                    if (layer.isExpanded) DrawScatterSettings(layer);
                }
            }
            if (GUILayout.Button(L("+ Add Particle Effect",
                "Add another independent particle effect using the same scatter placements."),
                GUILayout.ExpandWidth(false)))
            {
                int index = additional.arraySize++;
                ResetScatter(additional.GetArrayElementAtIndex(index));
            }
        }
        internal static void DrawScatter(SerializedProperty particles)
        {
            particles.isExpanded = EditorGUILayout.Foldout(particles.isExpanded, L("Particle Effect 1"), true);
            if (particles.isExpanded) DrawScatterSettings(particles);
        }
        private static void DrawScatterSettings(SerializedProperty particles)
        {
            Presets(particles.FindPropertyRelative("preset"), particles.FindPropertyRelative("prefab"));
            Colors(particles);
            if (particles.FindPropertyRelative("preset").intValue != 0) Noise(particles.FindPropertyRelative("noiseQuality"));
            SerializedProperty trigger = particles.FindPropertyRelative("trigger");
            trigger.enumValueIndex = EditorGUILayout.Popup(L("Emission Trigger", "Emit continuously, or near moving players with Player Surface Effects and Scatter Interaction enabled."),
                trigger.enumValueIndex, new[] { DPT_Localization.T("Continuous"), DPT_Localization.T("Player Movement") });
            bool movementTriggered = trigger.enumValueIndex == (int)DPT_ScatterProfile.ParticleTrigger.PlayerMovement;
            if (movementTriggered)
            {
                particles.FindPropertyRelative("previewInEditor").boolValue = false;
                Field(particles.FindPropertyRelative("minimumMovementSpeed"), "Minimum Movement Speed", "Minimum movement in metres per second. Standing still does not emit particles.");
                EditorGUILayout.HelpBox(DPT_Localization.T("Player Movement requires Player Surface Effects with Scatter Interaction enabled near the placements. Mesh bending is optional."), MessageType.Info);
            }
            Field(particles.FindPropertyRelative("emitterFraction"), "Emitter Fraction", "Fraction of scatter placements that emit particles. The selection is stable across live biome changes.");
            Field(particles.FindPropertyRelative("ratePerEmitter"), "Rate / Emitter", "Emissions per second at each selected placement. Live biome strength and scatter density multiply this rate.");
            Field(particles.FindPropertyRelative("offset"), "Emission Offset", "Offset from the placement in its local axes, including its scale.");
            Field(particles.FindPropertyRelative("rotation"), "Emission Rotation", "Additional rotation in degrees. Built-in presets automatically align their emission with the scatter surface; leave at zero for normal upward emission. Custom prefabs use their authored orientation.");
            Field(particles.FindPropertyRelative("maximumDistance"), "Particle Distance", "Maximum distance from the viewing camera for new emissions. Existing particles finish their lifetimes.");
            Field(particles.FindPropertyRelative("maximumEmitters"), "Emitter Limit", "Maximum nearby emission points used by this effect at once.");
            Field(particles.FindPropertyRelative("maximumParticles"), "Particle Limit", "Maximum living particles for this effect, including child particle systems. Also constrained by the parent scatter group's Shared Particle Limit.");
            if (!movementTriggered)
                Field(particles.FindPropertyRelative("previewInEditor"), "Preview Particles", "Animate continuously emitted particles in the Scene view. Disabled by default.");
        }
        internal static void ResetScatter(SerializedProperty particles)
        {
            particles.FindPropertyRelative("prefab").objectReferenceValue = null;
            particles.FindPropertyRelative("preset").intValue = (int)DPT_ParticlePreset.Pollen;
            particles.FindPropertyRelative("noiseQuality").intValue = 0;
            ResetColors(particles);
            particles.FindPropertyRelative("trigger").enumValueIndex = 0;
            particles.FindPropertyRelative("minimumMovementSpeed").floatValue = .1f;
            particles.FindPropertyRelative("emitterFraction").floatValue = .35f;
            particles.FindPropertyRelative("ratePerEmitter").floatValue = 6;
            particles.FindPropertyRelative("offset").vector3Value = Vector3.zero;
            particles.FindPropertyRelative("rotation").vector3Value = Vector3.zero;
            particles.FindPropertyRelative("maximumDistance").floatValue = 40;
            particles.FindPropertyRelative("maximumEmitters").intValue = 128;
            particles.FindPropertyRelative("maximumParticles").intValue = 1000;
            particles.FindPropertyRelative("previewInEditor").boolValue = false;
            particles.isExpanded = true;
        }
        internal static void ResetColors(SerializedProperty settings)
        {
            settings.FindPropertyRelative("colorMode").intValue = (int)DPT_ParticleColorMode.Preset;
            settings.FindPropertyRelative("color").colorValue = Color.white;
            settings.FindPropertyRelative("color2").colorValue = Color.white;
        }
        internal static void Colors(SerializedProperty settings)
            => Colors(settings.FindPropertyRelative("colorMode"), settings.FindPropertyRelative("color"), settings.FindPropertyRelative("color2"));
        internal static void Colors(SerializedProperty mode, SerializedProperty color, SerializedProperty color2)
        {
            float previousWidth = EditorGUIUtility.labelWidth;
            bool previousMixed = EditorGUI.showMixedValue;
            EditorGUIUtility.labelWidth = Mathf.Min(180, Mathf.Max(100, EditorGUIUtility.currentViewWidth * .4f));
            EditorGUI.showMixedValue = mode.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            int selected = EditorGUILayout.Popup(L("Particle Colors", "Keep preset or prefab colors, choose one color, or give each new particle a random color between two colors. Color alpha multiplies the effect's original opacity; lifetime fading is preserved. Custom materials and lifetime colors can further modify the result."),
                Mathf.Clamp(mode.intValue, 0, 2), new[] { DPT_Localization.T("Preset Colors"), DPT_Localization.T("Single Color"), DPT_Localization.T("Random Between Two Colors") });
            if (EditorGUI.EndChangeCheck()) mode.intValue = selected;
            EditorGUI.showMixedValue = previousMixed;
            EditorGUIUtility.labelWidth = previousWidth;
            if (mode.hasMultipleDifferentValues) return;
            if (selected != (int)DPT_ParticleColorMode.Preset)
                Field(color, selected == (int)DPT_ParticleColorMode.SingleColor ? "Particle Color" : "Particle Color A", "Color for new particles. Alpha multiplies the effect's original opacity. Existing particles retain their spawn color.");
            if (selected == (int)DPT_ParticleColorMode.RandomBetweenTwoColors)
                Field(color2, "Particle Color B", "Second color for random particle variation. Each new particle receives a color between A and B.");
        }
        internal static void Noise(SerializedProperty quality)
        {
            bool previousMixed = EditorGUI.showMixedValue;
            EditorGUI.showMixedValue = quality.hasMultipleDifferentValues;
            EditorGUI.BeginChangeCheck();
            int selected = EditorGUILayout.Popup(L("Particle Noise", "Quality of procedural turbulence. Lower settings reduce simulation work; Off removes turbulence. Custom effects keep their authored settings."),
                Mathf.Clamp(quality.intValue, 0, 3), new[] { DPT_Localization.T("High"), DPT_Localization.T("Medium"), DPT_Localization.T("Low"), DPT_Localization.T("Off") });
            if (EditorGUI.EndChangeCheck() || !quality.hasMultipleDifferentValues) quality.intValue = selected;
            EditorGUI.showMixedValue = previousMixed;
        }
    }

    [CustomEditor(typeof(DPT_WaterfallSplashEmitter)), CanEditMultipleObjects]
    internal sealed class DPT_WaterfallSplashEmitterEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            DPT_ParticleEffectEditor.Presets(serializedObject.FindProperty("particlePreset"), serializedObject.FindProperty("particlePrefab"));
            DPT_ParticleEffectEditor.Colors(serializedObject.FindProperty("colorMode"), serializedObject.FindProperty("color"), serializedObject.FindProperty("color2"));
            if (serializedObject.FindProperty("particlePreset").intValue != 0) DPT_ParticleEffectEditor.Noise(serializedObject.FindProperty("noiseQuality"));
            DPT_ParticleEffectEditor.Field(serializedObject.FindProperty("width"), "Splash Width", "Width of the impact area along this object's local X axis.");
            DPT_ParticleEffectEditor.Field(serializedObject.FindProperty("depth"), "Splash Depth", "Depth of the impact area along this object's local Z axis.");
            DPT_ParticleEffectEditor.Field(serializedObject.FindProperty("sprayDirection"), "Spray Direction", "Direction in this object's local axes. Upwards is (0, 1, 0).");
            DPT_ParticleEffectEditor.Field(serializedObject.FindProperty("emissionRate"), "Emission Rate", "Emissions per second across the whole splash area.");
            DPT_ParticleEffectEditor.Field(serializedObject.FindProperty("maximumDistance"), "Particle Distance", "Maximum distance from the viewing camera for new emissions. Existing particles finish their lifetimes.");
            DPT_ParticleEffectEditor.Field(serializedObject.FindProperty("maximumParticles"), "Particle Limit", "Maximum living particles across this effect, including child particle systems.");
            DPT_ParticleEffectEditor.Field(serializedObject.FindProperty("previewInEditor"), "Preview Particles", "Animate particles in the Scene view. Disabled by default.");
            DPT_ParticleEffectEditor.Field(serializedObject.FindProperty("followLiveBiome"), "Follow Live Biome", "Multiply splash emission by the linked biome's live strength and scatter density.");
            if (serializedObject.FindProperty("followLiveBiome").boolValue)
            {
                DPT_ParticleEffectEditor.Field(serializedObject.FindProperty("terrainMaterial"), "Terrain Material", "Material whose live biome modifiers control this effect.");
                DPT_ParticleEffectEditor.Field(serializedObject.FindProperty("biomeID"), "Biome ID", "Water biome targeted by the live biome modifiers.");
                DPT_ParticleEffectEditor.Field(serializedObject.FindProperty("followFlowSpeed"), "Follow Flow Speed", "Reduce emission with flow speed. Stopped flow and Lake mode stop new splash emissions.");
                if (serializedObject.FindProperty("followFlowSpeed").boolValue)
                    DPT_ParticleEffectEditor.Field(serializedObject.FindProperty("fullEmissionFlowSpeed"), "Full Emission Speed", "Absolute flow speed that gives the full splash emission rate.");
            }
            serializedObject.ApplyModifiedProperties();
        }
    }
}
