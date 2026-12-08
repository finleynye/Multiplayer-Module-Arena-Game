using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    internal static partial class DPT_ResponsiveGUI
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static Color toggleColor = DPT.Core.Editor.DPT_CoreGUI.ButtonBlue;

        internal readonly struct ToggleThemeScope : global::System.IDisposable
        {
            private readonly Color previous;
            internal ToggleThemeScope(Color color) { previous = toggleColor; toggleColor = color; }
            public void Dispose() { toggleColor = previous; }
        }

        internal static bool ToggleButton(Rect rect, GUIContent content, bool value, GUIStyle style = null)
        {
            style ??= EditorStyles.miniButton;
            rect.width = Mathf.Min(rect.width, style.CalcSize(content).x + 8f);
            Color previous = GUI.backgroundColor;
            try
            {
                GUI.backgroundColor = value ? toggleColor : Color.white;
                return GUI.Toggle(rect, value, content, style);
            }
            finally { GUI.backgroundColor = previous; }
        }

        private static GUILayoutOption[] CompactButtonOptions(GUILayoutOption[] options)
        {
            var compact = new GUILayoutOption[options.Length + 1];
            compact[0] = GUILayout.ExpandWidth(false);
            global::System.Array.Copy(options, 0, compact, 1, options.Length);
            return compact;
        }

        private static GUILayoutOption[] ButtonControlOptions(GUIContent content, GUIStyle style, GUILayoutOption[] options)
        {
            float natural = TextSize(content, style);
            bool expand = false;
            if (optionType != null && optionValue != null)
                foreach (var option in options)
                    if (global::System.Convert.ToInt32(optionType.GetValue(option)) == 6)
                        expand = global::System.Convert.ToInt32(optionValue.GetValue(option)) != 0;
            float width = Mathf.Min(Mathf.Max(natural, RequestedWidth(natural, options)), enabled ? AvailableWidth : EditorGUIUtility.currentViewWidth);
            var fitted = ControlOptions(natural, options, style, textControl: true);
            if (expand) return fitted;
            var compact = new GUILayoutOption[fitted.Length + 1];
            global::System.Array.Copy(fitted, compact, fitted.Length);
            compact[fitted.Length] = GUILayout.Width(width);
            return compact;
        }

        internal static bool Button(global::UnityEngine.GUIContent @content, params global::UnityEngine.GUILayoutOption[] @options)
        {
            @options = CompactButtonOptions(@options);
            GUIStyle style = ButtonStyle(@content, GUI.skin.button, ref @options);
            @options = ButtonControlOptions(@content, style, @options);
            return UnityEngine.GUILayout.Button(@content, style, @options);
        }
        internal static bool Button(global::UnityEngine.GUIContent @content, global::UnityEngine.GUIStyle @style, params global::UnityEngine.GUILayoutOption[] @options)
        {
            @options = CompactButtonOptions(@options);
            @style = ButtonStyle(@content, @style, ref @options);
            @options = ButtonControlOptions(@content, @style, @options);
            return UnityEngine.GUILayout.Button(@content, @style, @options);
        }
        internal static global::UnityEngine.Color ColorField(global::UnityEngine.Color @value, params global::UnityEngine.GUILayoutOption[] @options)
        {
            @options = ControlOptions(EditorGUIUtility.fieldWidth, @options, stretch: true);
            return UnityEditor.EditorGUILayout.ColorField(@value, @options);
        }
        internal static global::UnityEngine.Color ColorField(global::UnityEngine.GUIContent @label, global::UnityEngine.Color @value, bool @showEyedropper, bool @showAlpha, bool @hdr, params global::UnityEngine.GUILayoutOption[] @options)
        {
            using var labelScope = new FieldLabelScope(ref @label);
            @options = ControlOptions(FieldSize(@label, EditorGUIUtility.fieldWidth), @options, stretch: true);
            return UnityEditor.EditorGUILayout.ColorField(@label, @value, @showEyedropper, @showAlpha, @hdr, @options);
        }
        internal static float FloatField(global::UnityEngine.GUIContent @label, float @value, params global::UnityEngine.GUILayoutOption[] @options)
        {
            using var labelScope = new FieldLabelScope(ref @label);
            @options = ControlOptions(FieldSize(@label, EditorGUIUtility.fieldWidth), @options, stretch: true);
            return UnityEditor.EditorGUILayout.FloatField(@label, @value, @options);
        }
        internal static global::UnityEngine.Gradient GradientField(global::UnityEngine.Gradient @value, params global::UnityEngine.GUILayoutOption[] @options)
        {
            @options = ControlOptions(EditorGUIUtility.fieldWidth, @options, stretch: true);
            return UnityEditor.EditorGUILayout.GradientField(@value, @options);
        }
        internal static int IntField(int @value, params global::UnityEngine.GUILayoutOption[] @options)
        {
            @options = ControlOptions(EditorGUIUtility.fieldWidth, @options, stretch: true);
            return UnityEditor.EditorGUILayout.IntField(@value, @options);
        }
        internal static int IntSlider(int @value, int @leftValue, int @rightValue, params global::UnityEngine.GUILayoutOption[] @options)
        {
            @options = ControlOptions(EditorGUIUtility.fieldWidth + 45f, @options, stretch: true);
            return UnityEditor.EditorGUILayout.IntSlider(@value, @leftValue, @rightValue, @options);
        }
        internal static int IntSlider(global::UnityEngine.GUIContent @label, int @value, int @leftValue, int @rightValue, params global::UnityEngine.GUILayoutOption[] @options)
        {
            using var labelScope = new FieldLabelScope(ref @label, slider: true);
            @options = ControlOptions(FieldSize(@label, EditorGUIUtility.fieldWidth + 45f), @options, stretch: true);
            return UnityEditor.EditorGUILayout.IntSlider(@label, @value, @leftValue, @rightValue, @options);
        }
        internal static void Label(string @text, params global::UnityEngine.GUILayoutOption[] @options)
        {
            @options = ControlOptions(TextSize(@text, EditorStyles.label), @options, EditorStyles.label, textControl: true);
            GUILayout.Label(@text, LabelStyle(@text, EditorStyles.label), @options);
        }
        internal static void Label(string @text, global::UnityEngine.GUIStyle @style, params global::UnityEngine.GUILayoutOption[] @options)
        {
            @style = LabelStyle(@text, @style);
            @options = ControlOptions(TextSize(@text, @style), @options, @style, textControl: true);
            UnityEngine.GUILayout.Label(@text, @style, @options);
        }
        internal static void Label(global::UnityEngine.GUIContent @content, params global::UnityEngine.GUILayoutOption[] @options)
        {
            @options = ControlOptions(TextSize(@content, EditorStyles.label), @options, EditorStyles.label, textControl: true);
            GUILayout.Label(@content, LabelStyle(@content, EditorStyles.label), @options);
        }
        internal static void Label(global::UnityEngine.GUIContent @content, global::UnityEngine.GUIStyle @style, params global::UnityEngine.GUILayoutOption[] @options)
        {
            @style = LabelStyle(@content, @style);
            @options = ControlOptions(TextSize(@content, @style), @options, @style, textControl: true);
            UnityEngine.GUILayout.Label(@content, @style, @options);
        }
        internal static void LabelField(string @label, string @label2, params global::UnityEngine.GUILayoutOption[] @options)
        {
            using var labelScope = new FieldLabelScope(ref @label);
            @options = ControlOptions(FieldSize(@label, EditorGUIUtility.fieldWidth), @options, stretch: true);
            UnityEditor.EditorGUILayout.LabelField(@label, @label2, @options);
        }
        internal static void LabelField(string @label, global::UnityEngine.GUIStyle @style, params global::UnityEngine.GUILayoutOption[] @options)
        {
            using var labelScope = new FieldLabelScope(ref @label);
            @options = ControlOptions(FieldSize(@label, EditorGUIUtility.fieldWidth), @options, stretch: true);
            UnityEditor.EditorGUILayout.LabelField(@label, @style, @options);
        }
        internal static void LabelField(global::UnityEngine.GUIContent @label, global::UnityEngine.GUIContent @label2, params global::UnityEngine.GUILayoutOption[] @options)
        {
            using var labelScope = new FieldLabelScope(ref @label);
            @options = ControlOptions(FieldSize(@label, EditorGUIUtility.fieldWidth), @options, stretch: true);
            UnityEditor.EditorGUILayout.LabelField(@label, @label2, @options);
        }
        internal static global::UnityEngine.Object ObjectField(global::UnityEngine.GUIContent @label, global::UnityEngine.Object @obj, global::System.Type @objType, bool @allowSceneObjects, params global::UnityEngine.GUILayoutOption[] @options)
        {
            using var labelScope = new FieldLabelScope(ref @label);
            @options = ControlOptions(FieldSize(@label, 150f), @options, stretch: true);
            Rect rect = EditorGUILayout.GetControlRect(true, EditorGUIUtility.singleLineHeight, @options);
            return EditorGUI.ObjectField(rect, @label, @obj, @objType, @allowSceneObjects);
        }
        internal static global::UnityEngine.Object ObjectField(global::UnityEngine.Object @obj, global::System.Type @objType, bool @allowSceneObjects, params global::UnityEngine.GUILayoutOption[] @options)
        {
            @options = ControlOptions(150f, @options, stretch: true);
            Rect rect = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight, @options);
            return EditorGUI.ObjectField(rect, @obj, @objType, @allowSceneObjects);
        }
        internal static int Popup(int @selectedIndex, string[] @displayedOptions, params global::UnityEngine.GUILayoutOption[] @options)
        {
            @options = ControlOptions(150f, @options, stretch: true);
            return UnityEditor.EditorGUILayout.Popup(@selectedIndex, @displayedOptions, @options);
        }
        internal static int Popup(int @selectedIndex, global::UnityEngine.GUIContent[] @displayedOptions, params global::UnityEngine.GUILayoutOption[] @options)
        {
            @options = ControlOptions(150f, @options, stretch: true);
            return UnityEditor.EditorGUILayout.Popup(@selectedIndex, @displayedOptions, @options);
        }
        internal static float Slider(float @value, float @leftValue, float @rightValue, params global::UnityEngine.GUILayoutOption[] @options)
        {
            @options = ControlOptions(EditorGUIUtility.fieldWidth + 45f, @options, stretch: true);
            return UnityEditor.EditorGUILayout.Slider(@value, @leftValue, @rightValue, @options);
        }
        internal static float Slider(global::UnityEngine.GUIContent @label, float @value, float @leftValue, float @rightValue, params global::UnityEngine.GUILayoutOption[] @options)
        {
            using var labelScope = new FieldLabelScope(ref @label, slider: true);
            @options = ControlOptions(FieldSize(@label, EditorGUIUtility.fieldWidth + 45f), @options, stretch: true);
            return UnityEditor.EditorGUILayout.Slider(@label, @value, @leftValue, @rightValue, @options);
        }
        internal static string TextField(string @text, params global::UnityEngine.GUILayoutOption[] @options)
        {
            @options = ControlOptions(150f, @options, stretch: true);
            return UnityEditor.EditorGUILayout.TextField(@text, @options);
        }
        internal static string TextField(global::UnityEngine.GUIContent @label, string @text, params global::UnityEngine.GUILayoutOption[] @options)
        {
            using var labelScope = new FieldLabelScope(ref @label);
            @options = ControlOptions(FieldSize(@label, 150f), @options, stretch: true);
            return UnityEditor.EditorGUILayout.TextField(@label, @text, @options);
        }
        internal static bool Toggle(global::UnityEngine.GUIContent @label, bool @value, params global::UnityEngine.GUILayoutOption[] @options)
        {
            return Toggle(@value, @label, EditorStyles.miniButton, @options);
        }
        internal static bool Toggle(bool @value, global::UnityEngine.GUIContent @content, params global::UnityEngine.GUILayoutOption[] @options)
        {
            return Toggle(@value, @content, EditorStyles.miniButton, @options);
        }
        internal static bool Toggle(bool @value, global::UnityEngine.GUIContent @content, global::UnityEngine.GUIStyle @style, params global::UnityEngine.GUILayoutOption[] @options)
        {
            @options = CompactButtonOptions(@options);
            @style = ButtonStyle(@content, @style, ref @options);
            @options = ButtonControlOptions(@content, @style, @options);
            Color previous = GUI.backgroundColor;
            try
            {
                GUI.backgroundColor = @value ? toggleColor : Color.white;
                return UnityEngine.GUILayout.Toggle(@value, @content, @style, @options);
            }
            finally { GUI.backgroundColor = previous; }
        }
        internal static bool ToggleLeft(global::UnityEngine.GUIContent @label, bool @value, params global::UnityEngine.GUILayoutOption[] @options)
        {
            return Toggle(@value, @label, EditorStyles.miniButton, @options);
        }
        internal static global::UnityEngine.Vector3 Vector3Field(global::UnityEngine.GUIContent @label, global::UnityEngine.Vector3 @value, params global::UnityEngine.GUILayoutOption[] @options)
        {
            using var labelScope = new FieldLabelScope(ref @label);
            @options = ControlOptions(FieldSize(@label, 180f), @options, stretch: true);
            return UnityEditor.EditorGUILayout.Vector3Field(@label, @value, @options);
        }
    }
}
