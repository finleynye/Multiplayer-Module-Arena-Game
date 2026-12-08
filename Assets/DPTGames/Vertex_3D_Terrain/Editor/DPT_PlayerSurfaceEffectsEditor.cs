using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    [CustomEditor(typeof(DPT_PlayerSurfaceEffects), true)]
    internal sealed class DPT_PlayerSurfaceEffectsEditor : UnityEditor.Editor
    {
        double nextSurfaceDataScan;
        bool sceneHasSurfaceData;

        void OnEnable()
        {
            serializedObject.Update();
            var effects = serializedObject.FindProperty("effects");
            for (int i = 0; i < effects.arraySize; i++)
            {
                var rule = effects.GetArrayElementAtIndex(i);
                if (rule.FindPropertyRelative("footprints").FindPropertyRelative("enabled").boolValue &&
                    rule.FindPropertyRelative("preset").intValue == 0 && rule.FindPropertyRelative("prefab").objectReferenceValue == null)
                    rule.FindPropertyRelative("preset").intValue = (int)DPT_ParticlePreset.None;
            }
            serializedObject.ApplyModifiedProperties();
        }
        void Field(string property, string label, string tooltip = null)
        {
            var field = serializedObject.FindProperty(property);
            string help = string.IsNullOrEmpty(tooltip) ? field.tooltip : tooltip;
            DPT_ParticleEffectEditor.Field(field, label, DPT_Localization.T(help));
        }

        static void EffectField(SerializedProperty rule, string property, string label)
        {
            var field = rule.FindPropertyRelative(property);
            DPT_ParticleEffectEditor.Field(field, label, DPT_Localization.T(field.tooltip));
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.LabelField(DPT_Localization.T("Scatter Interaction"), EditorStyles.boldLabel);
            Field("enableScatterInteraction", "Enable Scatter Interaction");
            if (serializedObject.FindProperty("enableScatterInteraction").boolValue)
            {
                Field("interactionOrigin", "Interaction Origin");
                Field("centreOffset", "Interaction Offset"); Field("radius", "Interaction Radius");
                Field("heightTolerance", "Interaction Height"); Field("strength", "Interaction Strength");
                Field("maximumInteractionMovementStep", "Scatter Teleport Distance");
            }
            EditorGUILayout.Space(4);
            Field("enableSurfaceEffects", "Enable Surface Effects");
            if (!serializedObject.FindProperty("enableSurfaceEffects").boolValue && serializedObject.FindProperty("effects").arraySize > 0)
                EditorGUILayout.HelpBox(DPT_Localization.T("Surface effects are switched off. Enable Surface Effects to play these particles, footprints and sounds."), MessageType.Warning);
            EditorGUILayout.HelpBox(DPT_Localization.T("Use one surface effect for several biomes. Combine particles, footprints and audio in the same entry. Choose None for particles when you only want footprints or audio."), MessageType.Info);
            Field("footOrigin", "Foot Point");
            Field("footOffset", "Foot Offset");
            DrawStatus();
            var detection = serializedObject.FindProperty("surfaceLayers");
            detection.isExpanded = EditorGUILayout.Foldout(detection.isExpanded, DPT_ParticleEffectEditor.L("Surface Detection"), true);
            if (detection.isExpanded)
            {
                Field("surfaceLayers", "Surface Layers");
                Field("probeLift", "Probe Lift");
                Field("surfaceReach", "Surface Reach");
                Field("footContactDistance", "Foot Contact Distance");
                Field("maximumMovementStep", "Movement Teleport Distance");
            }
            var limits = serializedObject.FindProperty("maximumParticles");
            limits.isExpanded = EditorGUILayout.Foldout(limits.isExpanded, DPT_ParticleEffectEditor.L("Effect Limits and Quality"), true);
            if (limits.isExpanded)
            {
                var layer = serializedObject.FindProperty("visualLayer");
                layer.intValue = EditorGUILayout.LayerField(DPT_ParticleEffectEditor.L("Visual Layer", layer.tooltip), layer.intValue);
                Field("maximumDistance", "Particle Distance");
                Field("maximumParticles", "Particle Limit");
                DPT_ParticleEffectEditor.Noise(serializedObject.FindProperty("noiseQuality"));
                Field("maximumFootprints", "Footprint Limit"); Field("footprintDistance", "Footprint Distance");
                Field("maximumFootstepSounds", "Footstep Sound Limit");
            }
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField(DPT_Localization.T("Footsteps and Footprints"), EditorStyles.boldLabel);
            var timing = serializedObject.FindProperty("footstepTiming");
            timing.enumValueIndex = EditorGUILayout.Popup(DPT_ParticleEffectEditor.L("Footstep Timing"), timing.enumValueIndex,
                new[] { DPT_Localization.T("Distance Travelled"), DPT_Localization.T("Animation Events") });
            if (timing.enumValueIndex == (int)DPT_FootstepTiming.Distance) Field("stepDistance", "Step Distance");
            else EditorGUILayout.HelpBox(DPT_Localization.T("Call EmitFootstep from an animation event at each foot contact."), MessageType.Info);
            Field("footSpacing", "Foot Spacing");
            var sources = serializedObject.FindProperty("surfaceDataSources");
            EditorGUILayout.PropertyField(sources, DPT_ParticleEffectEditor.L("Surface Data Sources", "Baked surface data is required for particles, footsteps and footprints, including editor Play mode. Assign it here or on each terrain's Surface Target. Use Bake Surface Data in Vertex 3D Terrain after painting or sculpting."), true);
            if (GUILayout.Button(DPT_Localization.T("Load Scene Terrain Data")))
            {
                var found = new HashSet<DPT_TerrainSurfaceData>();
                for (int i = 0; i < sources.arraySize; i++)
                {
                    var data = sources.GetArrayElementAtIndex(i).objectReferenceValue as DPT_TerrainSurfaceData;
                    if (data != null) found.Add(data);
                }
                foreach (var surface in DPT_EditorCompat.FindSceneObjects<DPT_TerrainSurfaceTarget>(FindObjectsInactive.Include))
                {
                    if (surface.surfaceData == null || !found.Add(surface.surfaceData)) continue;
                    int index = sources.arraySize++;
                    sources.GetArrayElementAtIndex(index).objectReferenceValue = surface.surfaceData;
                }
                sources.isExpanded = true;
            }
            BuildBiomeChoices(sources, out var biomeLabels, out var biomeValues);
            var effects = serializedObject.FindProperty("effects");
            if (effects.arraySize == 0)
                EditorGUILayout.HelpBox(DPT_Localization.T("Add a Surface Effect below, assign its biomes, then choose particles, footprints or audio."), MessageType.Info);
            for (int i = 0; i < effects.arraySize; i++)
            {
                var rule = effects.GetArrayElementAtIndex(i);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    string ruleName = rule.FindPropertyRelative("name").stringValue;
                    var ruleHeader = new GUIContent(
                        string.IsNullOrEmpty(ruleName) ? DPT_Localization.T("Surface Effect") : ruleName,
                        DPT_Localization.T(effects.tooltip));
                    rule.isExpanded = EditorGUILayout.Foldout(rule.isExpanded, ruleHeader, true);
                    if (!rule.isExpanded) continue;
                    EffectField(rule, "name", "Name");
                    DrawBiomes(rule, biomeLabels, biomeValues);
                    var footprintSettings = rule.FindPropertyRelative("footprints");
                    var preset = rule.FindPropertyRelative("preset"); var prefab = rule.FindPropertyRelative("prefab");
                    DPT_ParticleEffectEditor.Presets(preset, prefab, true);
                    DPT_SurfaceAudioEditor.Footprints(footprintSettings);
                    bool hasParticles = preset.intValue != (int)DPT_ParticlePreset.None && (preset.intValue != 0 || prefab.objectReferenceValue != null);
                    EffectField(rule, "minimumMovementSpeed", "Minimum Movement Speed");
                    if (hasParticles)
                    {
                        DPT_ParticleEffectEditor.Colors(rule);
                        EffectField(rule, "emissionsPerMetre", "Emissions Per Metre");
                        EffectField(rule, "surfaceOffset", "Surface Offset");
                        EffectField(rule, "scale", "Scale");
                    }
                    EditorGUILayout.Space(4);
                    DPT_SurfaceAudioEditor.Sound(rule.FindPropertyRelative("footstepAudio"), "Footstep Audio");
                    Color previousColor = GUI.backgroundColor;
                    GUI.backgroundColor = DPT.Core.Editor.DPT_CoreGUI.ButtonRed;
                    bool remove = GUILayout.Button(DPT_Localization.T("Remove Surface Effect"));
                    GUI.backgroundColor = previousColor;
                    if (remove)
                    { effects.DeleteArrayElementAtIndex(i); break; }
                }
            }
            if (GUILayout.Button(DPT_Localization.T("Add Surface Effect")))
                AddSurfaceEffect(effects);
            serializedObject.ApplyModifiedProperties();
        }

        internal static void AddSurfaceEffect(SerializedProperty effects)
        {
            bool copyPrevious = effects.arraySize > 0;
            int index = effects.arraySize++;
            var rule = effects.GetArrayElementAtIndex(index);
            rule.FindPropertyRelative("name").stringValue = "Surface Effect";
            rule.FindPropertyRelative("biomeID").intValue = -1;
            var biomes = rule.FindPropertyRelative("biomeIDs"); biomes.ClearArray(); biomes.arraySize = 1; biomes.GetArrayElementAtIndex(0).intValue = -1;
            if (!copyPrevious)
            {
                rule.FindPropertyRelative("prefab").objectReferenceValue = null;
                rule.FindPropertyRelative("preset").intValue = (int)DPT_ParticlePreset.GrassFlecks;
                DPT_ParticleEffectEditor.ResetColors(rule);
                DPT_SurfaceAudioEditor.ResetSound(rule.FindPropertyRelative("footstepAudio"));
                DPT_SurfaceAudioEditor.ResetFootprints(rule.FindPropertyRelative("footprints"));
                rule.FindPropertyRelative("emissionsPerMetre").floatValue = 8;
                rule.FindPropertyRelative("minimumMovementSpeed").floatValue = .1f;
                rule.FindPropertyRelative("surfaceOffset").floatValue = .03f;
                rule.FindPropertyRelative("scale").floatValue = 1;
            }
            else if (rule.FindPropertyRelative("preset").intValue == 0 && rule.FindPropertyRelative("prefab").objectReferenceValue == null)
                rule.FindPropertyRelative("preset").intValue = rule.FindPropertyRelative("footprints").FindPropertyRelative("enabled").boolValue
                    ? (int)DPT_ParticlePreset.None : (int)DPT_ParticlePreset.GrassFlecks;
            rule.isExpanded = true;
        }

        public override bool RequiresConstantRepaint() => Application.isPlaying;
        void DrawStatus()
        {
            var player = target as DPT_PlayerSurfaceEffects;
            if (player == null || !serializedObject.FindProperty("enableSurfaceEffects").boolValue) return;
            if (!Application.isPlaying)
            {
                if (!HasEditorSurfaceData()) DrawMissingSurfaceData();
                return;
            }
            if (!player.isActiveAndEnabled) return;
            if (player.MissingSurfaceData)
                DrawMissingSurfaceData();
            else if (!player.HasSurfaceContact)
                EditorGUILayout.HelpBox(DPT_Localization.T("No terrain surface found. Check Foot Point, Foot Offset, Surface Layers and Surface Reach."), MessageType.Warning);
            else
            {
                EditorGUILayout.LabelField(DPT_Localization.T("Biome") + " " + player.CurrentBiome + "  |  " + player.SurfaceGap.ToString("0.000") + " m  |  " + player.SurfaceSpeed.ToString("0.00") + " m/s");
                EditorGUILayout.LabelField(DPT_Localization.T("Particles") + ": " + player.ParticleCount + "  |  " + DPT_Localization.T("Footprints") + ": " + player.FootprintCount);
                bool matched = false;
                if (player.effects != null) foreach (var effect in player.effects) if (effect != null && effect.MatchesBiome(player.CurrentBiome)) { matched = true; break; }
                if (!matched) EditorGUILayout.HelpBox(DPT_Localization.T("Assign the detected biome to a surface effect below."), MessageType.Warning);
                var camera = Camera.main;
                if (camera != null && (camera.cullingMask & (1 << player.visualLayer)) == 0)
                    EditorGUILayout.HelpBox(DPT_Localization.T("The camera excludes Visual Layer. Choose a visible layer under Effect Limits and Quality."), MessageType.Warning);
            }
        }

        static bool HasUsableSurfaceData(DPT_TerrainSurfaceData data)
        {
            return data != null && data.totalTriangles > 0 && data.triangleBiomes != null &&
                data.triangleBiomes.Length >= data.totalTriangles;
        }

        bool HasEditorSurfaceData()
        {
            var sources = serializedObject.FindProperty("surfaceDataSources");
            for (int i = 0; i < sources.arraySize; i++)
                if (HasUsableSurfaceData(sources.GetArrayElementAtIndex(i).objectReferenceValue as DPT_TerrainSurfaceData)) return true;
            if (EditorApplication.timeSinceStartup >= nextSurfaceDataScan)
            {
                nextSurfaceDataScan = EditorApplication.timeSinceStartup + 1;
                sceneHasSurfaceData = false;
                foreach (var surface in DPT_EditorCompat.FindSceneObjects<DPT_TerrainSurfaceTarget>())
                {
                    if (!HasUsableSurfaceData(surface.surfaceData)) continue;
                    sceneHasSurfaceData = true;
                    break;
                }
            }
            return sceneHasSurfaceData;
        }

        static void DrawMissingSurfaceData()
        {
            EditorGUILayout.HelpBox(DPT_Localization.T("Baked terrain surface data is missing or does not match the terrain. Footprints, footsteps and particles need it, including editor Play mode. Select the terrain in Vertex 3D Terrain and click Bake Surface Data."), MessageType.Warning);
        }

        static void DrawBiomes(SerializedProperty rule, List<GUIContent> biomeLabels, List<int> biomeValues)
        {
            var biomes = rule.FindPropertyRelative("biomeIDs");
            var previous = rule.FindPropertyRelative("biomeID");
            if (biomes.arraySize == 0 && previous.intValue >= 0)
            { biomes.arraySize = 1; biomes.GetArrayElementAtIndex(0).intValue = previous.intValue; previous.intValue = -1; }
            EditorGUILayout.LabelField(DPT_ParticleEffectEditor.L("Biomes", biomes.tooltip), EditorStyles.boldLabel);
            for (int i = 0; i < biomes.arraySize; i++)
            {
                var biome = biomes.GetArrayElementAtIndex(i);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (biomeValues.Count > 1)
                    {
                        var labels = new List<GUIContent>(biomeLabels); var values = new List<int>(biomeValues);
                        if (!values.Contains(biome.intValue)) { labels.Add(new GUIContent(DPT_Localization.T("Biome") + " " + biome.intValue)); values.Add(biome.intValue); }
                        biome.intValue = EditorGUILayout.IntPopup(biome.intValue, labels.ToArray(), values.ToArray());
                    }
                    else biome.intValue = Mathf.Clamp(EditorGUILayout.IntField(DPT_ParticleEffectEditor.L("Biome ID"), biome.intValue), -1, 255);
                    Color previousColor = GUI.backgroundColor;
                    GUI.backgroundColor = DPT.Core.Editor.DPT_CoreGUI.ButtonRed;
                    bool remove = GUILayout.Button(DPT_ParticleEffectEditor.L("Remove"), GUILayout.Width(70));
                    GUI.backgroundColor = previousColor;
                    if (remove)
                    { biomes.DeleteArrayElementAtIndex(i); previous.intValue = -1; break; }
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(DPT_ParticleEffectEditor.L("Add Biome"), EditorStyles.miniButtonLeft))
                { int index = biomes.arraySize++; biomes.GetArrayElementAtIndex(index).intValue = -1; }
                using (new EditorGUI.DisabledScope(biomeValues.Count <= 1))
                    if (GUILayout.Button(DPT_ParticleEffectEditor.L("Add All", "Add every biome from the loaded terrain data without duplicates."), EditorStyles.miniButtonRight))
                        AddAllBiomes(rule, biomeValues);
            }
        }

        internal static void AddAllBiomes(SerializedProperty rule, List<int> values)
        {
            var biomes = rule.FindPropertyRelative("biomeIDs"); var selected = new HashSet<int>();
            for (int i = biomes.arraySize - 1; i >= 0; i--)
            {
                int id = biomes.GetArrayElementAtIndex(i).intValue;
                if (id < 0 || !selected.Add(id)) biomes.DeleteArrayElementAtIndex(i);
            }
            var previous = rule.FindPropertyRelative("biomeID");
            if (previous.intValue >= 0 && selected.Add(previous.intValue))
            { int index = biomes.arraySize++; biomes.GetArrayElementAtIndex(index).intValue = previous.intValue; }
            previous.intValue = -1;
            foreach (int id in values) if (id >= 0 && selected.Add(id))
            { int index = biomes.arraySize++; biomes.GetArrayElementAtIndex(index).intValue = id; }
        }

        internal static void BuildBiomeChoices(SerializedProperty sources, out List<GUIContent> labels, out List<int> values)
        {
            var names = new SortedDictionary<int, List<string>>();
            for (int source = 0; source < sources.arraySize; source++)
            {
                var data = sources.GetArrayElementAtIndex(source).objectReferenceValue as DPT_TerrainSurfaceData;
                if (data == null || data.biomeNames == null) continue;
                for (int id = 0; id < data.biomeNames.Length && id <= 255; id++)
                {
                    string name = data.biomeNames[id];
                    if (string.IsNullOrEmpty(name)) continue;
                    if (!names.TryGetValue(id, out var aliases)) names[id] = aliases = new List<string>();
                    if (!aliases.Contains(name)) aliases.Add(name);
                }
            }
            labels = new List<GUIContent> { DPT_ParticleEffectEditor.L("Choose Biome") };
            values = new List<int> { -1 };
            foreach (var entry in names)
            {
                labels.Add(new GUIContent(string.Join(" / ", entry.Value) + " (" + entry.Key + ")"));
                values.Add(entry.Key);
            }
        }
    }
}
