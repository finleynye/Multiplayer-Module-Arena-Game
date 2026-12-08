using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    internal static class DPT_SurfaceAudioEditor
    {
        static void Field(SerializedProperty parent, string field, string label, string help = "")
            => DPT_ParticleEffectEditor.Field(parent.FindPropertyRelative(field), label, help);
        internal static bool Sound(SerializedProperty sound, string title)
        {
            Field(sound, "enabled", title, "Enable spatial audio using your assigned clips.");
            if (!sound.FindPropertyRelative("enabled").boolValue) return false;
            var clips = sound.FindPropertyRelative("clips");
            EditorGUILayout.PropertyField(clips, DPT_ParticleEffectEditor.L("Audio Clips", "Choose one or more audio tracks. A clip is selected at random for each new sound."), true);
            bool assigned = false; for (int i = 0; i < clips.arraySize; i++) if (clips.GetArrayElementAtIndex(i).objectReferenceValue != null) { assigned = true; break; }
            if (!assigned) EditorGUILayout.HelpBox(DPT_Localization.T("Assign one or more audio clips to hear this effect."), MessageType.Info);
            Field(sound, "volume", "Volume"); Field(sound, "pitch", "Pitch Range");
            Field(sound, "minimumDistance", "Near Distance", "Full volume within this distance. Sound fades toward Audio Distance.");
            Field(sound, "maximumDistance", "Audio Distance", "Maximum audible distance in metres. Uses spatial attenuation.");
            return true;
        }
        internal static void Scatter(SerializedProperty audio)
        {
            audio.isExpanded = EditorGUILayout.Foldout(audio.isExpanded, DPT_ParticleEffectEditor.L("Scatter Audio"), true);
            if (!audio.isExpanded) return;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                if (!Sound(audio.FindPropertyRelative("sound"), "Enable Audio")) return;
                var trigger = audio.FindPropertyRelative("trigger");
                trigger.enumValueIndex = EditorGUILayout.Popup(DPT_ParticleEffectEditor.L("Audio Trigger", "Loop continuously, or play when a moving player with Scatter Interaction enabled reaches a placement."),
                    trigger.enumValueIndex, new[] { DPT_Localization.T("Continuous"), DPT_Localization.T("Player Movement") });
                if (trigger.enumValueIndex == (int)DPT_ScatterProfile.ParticleTrigger.PlayerMovement)
                {
                    Field(audio, "minimumMovementSpeed", "Minimum Movement Speed"); Field(audio, "cooldown", "Sound Cooldown");
                    EditorGUILayout.HelpBox(DPT_Localization.T("Player Movement audio requires Player Surface Effects with Scatter Interaction enabled near the placements."), MessageType.Info);
                }
                Field(audio, "emitterFraction", "Audio Emitter Fraction", "Fraction of placements used as sound locations. Selected locations stay stable while the player moves.");
                Field(audio, "maximumSources", "Audio Source Limit", "Maximum simultaneous sound sources for this scatter group, within the profile's shared audio limit.");
                Field(audio, "offset", "Audio Offset");
                EditorGUILayout.HelpBox(DPT_Localization.T("Audio plays in Play mode through an active Audio Listener."), MessageType.Info);
                EditorGUILayout.HelpBox(DPT_Localization.T("For footsteps and footprints, add Player Surface Effects to the player."), MessageType.Info);
            }
        }
        internal static void Footprints(SerializedProperty settings)
        {
            Field(settings, "enabled", "Footprints", "Generate mathematical footprints without decals, textures or mesh assets.");
            if (!settings.FindPropertyRelative("enabled").boolValue) return;
            var shape = settings.FindPropertyRelative("shape");
            shape.enumValueIndex = EditorGUILayout.Popup(DPT_ParticleEffectEditor.L("Footprint Shape"), shape.enumValueIndex,
                new[] { DPT_Localization.T("Shoe"), DPT_Localization.T("Bare Foot") });
            Field(settings, "size", "Footprint Size", "Width and length in metres.");
            Field(settings, "color", "Footprint Colour"); Field(settings, "lifetime", "Footprint Lifetime");
            Field(settings, "fadeDuration", "Footprint Fade", "Seconds spent fading at the end of the footprint's lifetime.");
            Field(settings, "surfaceOffset", "Footprint Offset", "Small separation from the hit surface to avoid flickering.");
        }
        internal static void ResetSound(SerializedProperty sound)
        {
            sound.FindPropertyRelative("enabled").boolValue = false; var clips = sound.FindPropertyRelative("clips"); clips.ClearArray(); clips.isExpanded = true;
            sound.FindPropertyRelative("volume").floatValue = .5f; sound.FindPropertyRelative("pitch").vector2Value = new Vector2(.95f, 1.05f);
            sound.FindPropertyRelative("minimumDistance").floatValue = 1; sound.FindPropertyRelative("maximumDistance").floatValue = 25;
        }
        internal static void ResetScatter(SerializedProperty audio)
        {
            ResetSound(audio.FindPropertyRelative("sound")); audio.isExpanded = true;
            audio.FindPropertyRelative("trigger").intValue = 0; audio.FindPropertyRelative("emitterFraction").floatValue = .2f;
            audio.FindPropertyRelative("maximumSources").intValue = 8; audio.FindPropertyRelative("minimumMovementSpeed").floatValue = .1f;
            audio.FindPropertyRelative("cooldown").floatValue = .4f; audio.FindPropertyRelative("offset").vector3Value = Vector3.zero;
        }
        internal static void ResetFootprints(SerializedProperty settings)
        {
            settings.FindPropertyRelative("enabled").boolValue = false; settings.FindPropertyRelative("shape").intValue = 0;
            settings.FindPropertyRelative("size").vector2Value = new Vector2(.12f, .32f);
            settings.FindPropertyRelative("color").colorValue = new Color(.12f, .09f, .06f, .6f);
            settings.FindPropertyRelative("lifetime").floatValue = 20; settings.FindPropertyRelative("fadeDuration").floatValue = 5;
            settings.FindPropertyRelative("surfaceOffset").floatValue = .003f;
        }
    }
}
