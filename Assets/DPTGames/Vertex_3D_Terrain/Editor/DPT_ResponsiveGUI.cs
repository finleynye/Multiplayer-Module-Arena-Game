using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    internal static partial class DPT_ResponsiveGUI
    {
        private sealed class Group
        {
            internal float width;
            internal DPT_ResponsiveRowLayout row;
        }

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly Stack<Group> groups = new();
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly FieldInfo optionType = typeof(GUILayoutOption).GetField("type", BindingFlags.Instance | BindingFlags.NonPublic);
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly FieldInfo optionValue = typeof(GUILayoutOption).GetField("value", BindingFlags.Instance | BindingFlags.NonPublic);
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static float windowWidth;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static float outerWindowWidth;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static float observedViewportInset = -1f;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool enabled;
        internal static void ResetTransientState()
        {
            groups.Clear();
            windowWidth = outerWindowWidth = 0;
            observedViewportInset = -1f;
            enabled = false;
        }
        internal static float AvailableWidth => groups.Count > 0 ? groups.Peek().width : windowWidth;

        internal sealed class WindowScope : IDisposable
        {
            private readonly float oldLabelWidth = EditorGUIUtility.labelWidth;
            private readonly bool oldWideMode = EditorGUIUtility.wideMode;
            internal WindowScope(float width)
            {
                if (Event.current.type == EventType.Layout || windowWidth <= 0f)
                {
                    outerWindowWidth = width;
                    float inset = observedViewportInset >= 0f ? observedViewportInset
                        : GUI.skin.verticalScrollbar.fixedWidth + GUI.skin.verticalScrollbar.margin.left + 2f;
                    windowWidth = Mathf.Max(100f, width - inset);
                }
                groups.Clear();
                enabled = true;
                EditorGUIUtility.labelWidth = LabelWidth(oldLabelWidth);
                EditorGUIUtility.wideMode = windowWidth >= 440f;
            }
            public void Dispose()
            {
                enabled = false;
                groups.Clear();
                EditorGUIUtility.labelWidth = oldLabelWidth;
                EditorGUIUtility.wideMode = oldWideMode;
            }
        }

        internal static float LabelWidth(float preferred)
        {
            return enabled ? Mathf.Min(preferred, AvailableWidth * 0.45f) : preferred;
        }

        internal static void ObserveViewport(Rect viewport)
        {
            if (!enabled || Event.current.type != EventType.Repaint || viewport.width <= 0f)
            {
                return;
            }

            float inset = Mathf.Max(0f, outerWindowWidth - viewport.width)
                + GUI.skin.verticalScrollbar.fixedWidth + GUI.skin.verticalScrollbar.margin.left;
            if (Mathf.Abs(observedViewportInset - inset) < 0.5f)
            {
                return;
            }

            observedViewportInset = inset;
            DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;
            if (ui != null)
            {
                ui.Repaint();
            }
        }

        private static float RequestedWidth(float natural, GUILayoutOption[] options)
        {
            if (options == null || optionType == null || optionValue == null)
            {
                return natural;
            }

            foreach (GUILayoutOption option in options)
            {
                int type = Convert.ToInt32(optionType.GetValue(option));
                if (type == 0)
                {
                    return Convert.ToSingle(optionValue.GetValue(option));
                }

                if (type == 2)
                {
                    natural = Mathf.Max(natural, Convert.ToSingle(optionValue.GetValue(option)));
                }

                if (type == 3)
                {
                    natural = Mathf.Min(natural, Convert.ToSingle(optionValue.GetValue(option)));
                }
            }
            return natural;
        }

        private static bool HasFixedWidth(GUILayoutOption[] options)
        {
            if (options == null || optionType == null)
            {
                return false;
            }

            foreach (GUILayoutOption option in options)
            {
                if (Convert.ToInt32(optionType.GetValue(option)) == 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasMaximumWidth(GUILayoutOption[] options)
        {
            if (options == null || optionType == null)
            {
                return false;
            }

            foreach (GUILayoutOption option in options)
            {
                if (Convert.ToInt32(optionType.GetValue(option)) == 3)
                {
                    return true;
                }
            }

            return false;
        }

        private static GUILayoutOption[] ControlOptions(float natural, GUILayoutOption[] options, GUIStyle style = null, bool stretch = false, bool textControl = false)
        {
            if (!enabled)
            {
                return options;
            }

            style ??= EditorStyles.numberField;
            float requested = RequestedWidth(natural, options);
            if (textControl)
            {
                requested = Mathf.Max(requested, natural);
            }

            float width = Mathf.Clamp(requested, 1f, AvailableWidth);
            bool inRow = groups.Count > 0 && groups.Peek().row != null;
            if (inRow && groups.Peek().row.Add(width, style.margin.left, style.margin.right, out width))
            {
                EditorGUILayout.EndHorizontal();
                _ = EditorGUILayout.BeginHorizontal();
            }
            List<GUILayoutOption> fitted = new(options ?? Array.Empty<GUILayoutOption>());
            if ((inRow && (!stretch || HasFixedWidth(options))) || (HasFixedWidth(options) && requested > AvailableWidth))
            {
                fitted.Add(GUILayout.Width(width));
            }
            else
            {
                if (inRow)
                {
                    fitted.Add(GUILayout.MinWidth(width));
                }
                if (!HasMaximumWidth(options))
                {
                    fitted.Add(GUILayout.MaxWidth(AvailableWidth));
                }
            }
            return fitted.ToArray();
        }

        private static float TextSize(GUIContent content, GUIStyle style)
        {
            return Mathf.Ceil(style.CalcSize(content ?? GUIContent.none).x);
        }

        private static float TextSize(string text, GUIStyle style)
        {
            return TextSize(new GUIContent(text), style);
        }

        private static float FieldSize(GUIContent label, float valueWidth)
        {
            return label != null && !string.IsNullOrEmpty(label.text)
                    ? Mathf.Max(EditorGUIUtility.labelWidth, TextSize(label, EditorStyles.label)) + valueWidth : valueWidth;
        }

        private static float FieldSize(string label, float valueWidth)
        {
            return FieldSize(new GUIContent(label), valueWidth);
        }

        private static GUIStyle LabelStyle(GUIContent content, GUIStyle style)
        {
            return enabled && TextSize(content, style) > AvailableWidth
                    ? new GUIStyle(style) { wordWrap = true } : style;
        }

        private static GUIStyle LabelStyle(string content, GUIStyle style)
        {
            return LabelStyle(new GUIContent(content), style);
        }

        private static GUIStyle ButtonStyle(GUIContent content, GUIStyle style, ref GUILayoutOption[] options)
        {
            if (!enabled || TextSize(content, style) <= AvailableWidth - style.margin.horizontal)
            {
                return style;
            }

            GUIStyle wrapped = new(style) { wordWrap = true };
            List<GUILayoutOption> fitted = new(options ?? Array.Empty<GUILayoutOption>())
            {
                GUILayout.Height(Mathf.Ceil(wrapped.CalcHeight(content, Mathf.Max(1f, AvailableWidth - style.margin.horizontal))))
            };
            options = fitted.ToArray();
            return wrapped;
        }

        private sealed class FieldLabelScope : IDisposable
        {
            private readonly float oldWidth = EditorGUIUtility.labelWidth;
            internal FieldLabelScope(ref GUIContent label, bool slider = false)
            {
                if (!enabled || label == null || string.IsNullOrEmpty(label.text))
                {
                    return;
                }

                float textWidth = TextSize(label, EditorStyles.label);
                if (textWidth > AvailableWidth - 100f || slider && AvailableWidth < 360f)
                {
                    GUIStyle wrapped = new(EditorStyles.label) { wordWrap = true };
                    GUILayout.Label(label, wrapped, ControlOptions(AvailableWidth, Array.Empty<GUILayoutOption>()));
                    label = GUIContent.none;
                }
                else
                {
                    EditorGUIUtility.labelWidth = Mathf.Min(AvailableWidth - 100f, Mathf.Max(oldWidth, textWidth));
                }
            }
            internal FieldLabelScope(ref string label)
            {
                GUIContent content = new(label);
                using (new FieldLabelScope(ref content))
                {
                    label = content.text;
                }

                if (enabled && !string.IsNullOrEmpty(label))
                {
                    EditorGUIUtility.labelWidth = Mathf.Min(AvailableWidth - 100f, Mathf.Max(oldWidth, TextSize(label, EditorStyles.label)));
                }
            }
            public void Dispose()
            {
                EditorGUIUtility.labelWidth = oldWidth;
            }
        }

        internal static Enum EnumPopup(Enum value, params GUILayoutOption[] options)
        {
            return DPT_Localization.EnumPopup(value, ControlOptions(100f, options, EditorStyles.popup, stretch: true));
        }
        internal static Enum EnumPopup(string label, Enum value, params GUILayoutOption[] options)
        {
            using FieldLabelScope labelScope = new(ref label);
            return DPT_Localization.EnumPopup(label, value, ControlOptions(FieldSize(label, 100f), options, EditorStyles.popup, stretch: true));
        }
        internal static Enum EnumPopup(GUIContent label, Enum value, params GUILayoutOption[] options)
        {
            using FieldLabelScope labelScope = new(ref label);
            return DPT_Localization.EnumPopup(label, value, ControlOptions(FieldSize(label, 100f), options, EditorStyles.popup, stretch: true));
        }
        internal static bool Foldout(bool expanded, string label, bool toggleOnLabelClick, GUIStyle style)
        {
            return Foldout(expanded, new GUIContent(label), toggleOnLabelClick, style);
        }

        internal static bool Foldout(bool expanded, GUIContent label, bool toggleOnLabelClick, GUIStyle style)
        {
            Rect rect = GUILayoutUtility.GetRect(label, style, ControlOptions(TextSize(label, style) + 16f, Array.Empty<GUILayoutOption>(), style, textControl: true));
            return EditorGUI.Foldout(rect, expanded, label, toggleOnLabelClick, style);
        }
        internal static bool Foldout(bool expanded, string label, bool toggleOnLabelClick = false)
        {
            return Foldout(expanded, new GUIContent(label), toggleOnLabelClick, EditorStyles.foldout);
        }

        internal static bool Foldout(bool expanded, GUIContent label, bool toggleOnLabelClick = false)
        {
            return Foldout(expanded, label, toggleOnLabelClick, EditorStyles.foldout);
        }

        internal static Rect BeginHorizontal(params GUILayoutOption[] options)
        {
            return BeginHorizontal(GUIStyle.none, options);
        }

        internal static Rect BeginHorizontal(GUIStyle style, params GUILayoutOption[] options)
        {
            if (!enabled)
            {
                return EditorGUILayout.BeginHorizontal(style, options);
            }

            float width = Mathf.Min(AvailableWidth, RequestedWidth(AvailableWidth, options));
            if (groups.Count > 0 && groups.Peek().row != null)
            {
                options = ControlOptions(width, options, style);
            }

            Rect rect = EditorGUILayout.BeginVertical(style, options);
            width = Mathf.Max(1f, width - style.padding.horizontal - style.margin.horizontal);
            groups.Push(new Group { width = width, row = new DPT_ResponsiveRowLayout(width) });
            _ = EditorGUILayout.BeginHorizontal();
            return rect;
        }
        internal static void EndHorizontal()
        {
            if (!enabled) { EditorGUILayout.EndHorizontal(); return; }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
            _ = groups.Pop();
        }
        internal static Rect BeginVertical(params GUILayoutOption[] options)
        {
            return BeginVertical(GUIStyle.none, options);
        }

        internal static Rect BeginVertical(GUIStyle style, params GUILayoutOption[] options)
        {
            if (!enabled)
            {
                return EditorGUILayout.BeginVertical(style, options);
            }

            float width = Mathf.Min(AvailableWidth, RequestedWidth(AvailableWidth, options));
            GUILayoutOption[] fitted = groups.Count > 0 && groups.Peek().row != null ? ControlOptions(width, options, style) : options;
            Rect rect = EditorGUILayout.BeginVertical(style, fitted);
            groups.Push(new Group { width = Mathf.Max(1f, width - style.padding.horizontal - style.margin.horizontal) });
            return rect;
        }
        internal static void EndVertical()
        {
            EditorGUILayout.EndVertical();
            if (enabled)
            {
                _ = groups.Pop();
            }
        }
        internal static void Space(float pixels)
        {
            if (!enabled || groups.Count == 0 || groups.Peek().row == null) { GUILayout.Space(pixels); return; }
            if (pixels >= 30f)
            {
                return;
            }

            if (groups.Peek().row.used + pixels + 4f <= AvailableWidth)
            {
                groups.Peek().row.used += pixels;
                GUILayout.Space(pixels);
            }
        }
        internal static void FlexibleSpace()
        {
            if (!enabled || groups.Count == 0 || groups.Peek().row == null || groups.Peek().row.used < AvailableWidth - 8f)
            {
                GUILayout.FlexibleSpace();
            }
        }
        internal static void KeepTogether(float requestedWidth)
        {
            if (!enabled || groups.Count == 0 || groups.Peek().row == null || requestedWidth <= 0f)
            {
                return;
            }

            DPT_ResponsiveRowLayout row = groups.Peek().row;
            float required = Mathf.Min(requestedWidth, AvailableWidth);
            if (row.used > 0f && row.Occupied + required > AvailableWidth)
            {
                NewLine();
            }
        }

        internal static void NewLine()
        {
            if (!enabled || groups.Count == 0 || groups.Peek().row == null || groups.Peek().row.used <= 0f)
            {
                return;
            }

            EditorGUILayout.EndHorizontal();
            _ = EditorGUILayout.BeginHorizontal();
            groups.Peek().row = new DPT_ResponsiveRowLayout(AvailableWidth);
        }
        internal sealed class HorizontalScope : IDisposable
        {
            internal HorizontalScope(params GUILayoutOption[] options)
            {
                _ = BeginHorizontal(options);
            }

            internal HorizontalScope(GUIStyle style, params GUILayoutOption[] options)
            {
                _ = BeginHorizontal(style, options);
            }

            public void Dispose()
            {
                EndHorizontal();
            }
        }
        internal sealed class VerticalScope : IDisposable
        {
            internal VerticalScope(params GUILayoutOption[] options)
            {
                _ = BeginVertical(options);
            }

            internal VerticalScope(GUIStyle style, params GUILayoutOption[] options)
            {
                _ = BeginVertical(style, options);
            }

            public void Dispose()
            {
                EndVertical();
            }
        }
    }
}
