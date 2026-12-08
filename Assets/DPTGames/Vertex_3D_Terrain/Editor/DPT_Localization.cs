using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
#if !UNITY_6000_7_OR_NEWER
    [InitializeOnLoad]
#endif
    internal static partial class DPT_Localization
    {
        private const string PreferenceKey = "DPT.Vertex3DTerrain.EditorLanguage";
        private const string EnglishDocumentationUrl = "https://dptgames.github.io/vertex-terrain/index.html";
        [Serializable] internal sealed class Entry { public string english; public string translation; public bool translateArguments; }
        [Serializable]
        internal sealed class Catalog
        {
            public string code;
            public string nativeName;
            public string documentationUrl;
            public string colonSuffix;
            public string sentenceSuffix;
            public Entry[] entries;
            [NonSerialized] internal Dictionary<string, string> lookup;
            [NonSerialized] internal List<Pattern> patterns;
        }
        internal sealed class Pattern { internal Regex regex; internal string translation; internal int specificity; internal bool translateArguments; }
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly List<Catalog> languages = new();
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static readonly Dictionary<string, string> cache = new(StringComparer.Ordinal);
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static Catalog active;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static bool loaded;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        private static bool isReloading;
#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
        internal static string Language { get; private set; }
        internal static string DocumentationUrl => string.IsNullOrWhiteSpace(active?.documentationUrl)
            ? EnglishDocumentationUrl : active.documentationUrl;

#if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeLoaded]
        private static void InitializeStaticLifecycle()
#else
        static DPT_Localization()
#endif
        {
            Language = EditorPrefs.GetString(PreferenceKey, "en");
            EditorApplication.delayCall += Reload;
            EditorApplication.projectChanged += Reload;
        }

        internal static void Reload()
        {
            languages.Clear();
            languages.Add(new Catalog { code = "en", nativeName = "English" });
            HashSet<string> catalogGuids = new(AssetDatabase.FindAssets("DPT_VertexTerrainLanguage_ t:TextAsset"));
            catalogGuids.UnionWith(AssetDatabase.FindAssets("DPT_Vertex3DTerrainLanguage_ t:TextAsset"));
            foreach (string guid in catalogGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string filename = Path.GetFileName(path);
                if ((!filename.StartsWith("DPT_Vertex3DTerrainLanguage_", StringComparison.Ordinal) &&
                     !filename.StartsWith("DPT_VertexTerrainLanguage_", StringComparison.Ordinal)) ||
                    !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
                if (asset == null)
                {
                    continue;
                }

                try
                {
                    Catalog catalog = JsonUtility.FromJson<Catalog>(asset.text);
                    if (catalog == null || string.IsNullOrWhiteSpace(catalog.code) || string.IsNullOrWhiteSpace(catalog.nativeName) || catalog.code == "en" || languages.Exists(c => c.code == catalog.code))
                    {
                        continue;
                    }

                    catalog.lookup = new Dictionary<string, string>(StringComparer.Ordinal);
                    catalog.patterns = new List<Pattern>();
                    foreach (Entry entry in catalog.entries ?? Array.Empty<Entry>())
                    {
                        if (entry == null || string.IsNullOrEmpty(entry.english) || string.IsNullOrEmpty(entry.translation))
                        {
                            continue;
                        }

                        catalog.lookup[entry.english] = entry.translation;
                        if (!entry.english.Contains("{*}"))
                        {
                            continue;
                        }

                        int count = entry.english.Split(new[] { "{*}" }, StringSplitOptions.None).Length - 1;
                        int sequential = entry.translation.Split(new[] { "{*}" }, StringSplitOptions.None).Length - 1;
                        MatchCollection numbered = Regex.Matches(entry.translation, @"\{(\d+)\}");
                        HashSet<int> indices = new();
                        foreach (Match match in numbered)
                        {
                            if (int.TryParse(match.Groups[1].Value, out int index) && index < count)
                            {
                                _ = indices.Add(index);
                            }
                        }

                        bool valid = (sequential == count && numbered.Count == 0) || (sequential == 0 && numbered.Count == count && indices.Count == count);
                        if (!valid)
                        {
                            Debug.LogWarning($"[Vertex Terrain] Invalid translation placeholders in {path}: {entry.english}");
                            continue;
                        }
                        catalog.patterns.Add(new Pattern
                        {
                            regex = new Regex("\\A" + Regex.Escape(entry.english).Replace(Regex.Escape("{*}"), "(.*?)") + "\\z", RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(20)),
                            translation = entry.translation,
                            specificity = entry.english.Length - (count * 3),
                            translateArguments = entry.translateArguments
                        });
                    }
                    catalog.patterns.Sort((a, b) => b.specificity.CompareTo(a.specificity));
                    languages.Add(catalog);
                }
                catch (Exception exception) { Debug.LogWarning($"[Vertex Terrain] Could not load language file {path}: {exception.Message}"); }
            }
            languages.Sort((a, b) => a.code == b.code ? 0 : a.code == "en" ? -1 : b.code == "en" ? 1 : a.code == "ja" ? -1 : b.code == "ja" ? 1 : string.CompareOrdinal(a.code, b.code));
            active = languages.Find(c => c.code == Language && c.code != "en");
            cache.Clear();
            DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;
            if (ui != null)
            {
                ui.Repaint();
            }

            loaded = true;
            RepaintAllEditorWindows();
            SceneView.RepaintAll();
        }

        private static void EnsureLoaded()
        {
            if (loaded || isReloading)
            {
                return;
            }

            isReloading = true;
            try
            {
                Reload();
            }
            finally
            {
                isReloading = false;
            }
        }

        private static void RepaintAllEditorWindows()
        {
            EditorWindow[] windows = Resources.FindObjectsOfTypeAll<EditorWindow>();
            foreach (EditorWindow window in windows)
            {
                if (window != null)
                {
                    window.Repaint();
                }
            }
        }

        internal static void SelectLanguage(string code)
        {
            if (Language == code)
            {
                return;
            }

            Language = code;
            EditorPrefs.SetString(PreferenceKey, code);
            active = languages.Find(c => c.code == code && c.code != "en");
            cache.Clear();
            DPT_TooltipHelper.Clear();
            DPT_Vertex3DTerrainUI ui = DPT_Vertex3DTerrainUI.Instance;
            if (ui != null)
            {
                ui.Repaint();
            }

            loaded = true;
            RepaintAllEditorWindows();
            SceneView.RepaintAll();
        }

        private static GUIStyle LanguageButtonStyle(int index)
        {
            GUIStyle baseStyle = languages.Count == 1 ? EditorStyles.miniButton
                : index == 0 ? EditorStyles.miniButtonLeft
                : index == languages.Count - 1 ? EditorStyles.miniButtonRight
                : EditorStyles.miniButtonMid;
            int padding = Mathf.CeilToInt(baseStyle.CalcSize(new GUIContent("  ")).x
                - baseStyle.CalcSize(GUIContent.none).x);
            return new GUIStyle(baseStyle)
            {
                padding = new RectOffset(padding, padding, baseStyle.padding.top, baseStyle.padding.bottom)
            };
        }

        private static float LanguageButtonWidth(Catalog catalog, int index)
        {
            return Mathf.Ceil(LanguageButtonStyle(index).CalcSize(new GUIContent(catalog.nativeName)).x);
        }

        private static float LanguageButtonsRightInset => GUI.skin.verticalScrollbar.fixedWidth
            + GUI.skin.verticalScrollbar.margin.left + 4f;

        internal static float LanguageButtonsWidth
        {
            get
            {
                EnsureLoaded();
                float width = LanguageButtonsRightInset;
                for (int i = 0; i < languages.Count; i++)
                {
                    width += LanguageButtonWidth(languages[i], i);
                }

                return width;
            }
        }

        internal static void DrawLanguageButtons(Rect row)
        {
            EnsureLoaded();
            float x = row.xMax - LanguageButtonsWidth;
            for (int i = 0; i < languages.Count; i++)
            {
                Catalog catalog = languages[i];
                bool selected = active == null ? catalog.code == "en" : catalog.code == Language;
                GUIContent content = new(catalog.nativeName, catalog.code == "en" ? "Display the editor in English." : catalog.nativeName);
                float width = LanguageButtonWidth(catalog, i);
                bool pressed = GUI.Toggle(new Rect(x, row.y, width, row.height), selected, content, LanguageButtonStyle(i));
                if (pressed && !selected)
                {
                    SelectLanguage(catalog.code);
                    GUIUtility.ExitGUI();
                }
                x += width;
            }
        }

        internal static string T(string text)
        {
            EnsureLoaded();
            if (active == null || string.IsNullOrEmpty(text))
            {
                return text;
            }

            if (active.lookup.TryGetValue(text, out string translated))
            {
                return translated;
            }

            if (cache.TryGetValue(text, out translated))
            {
                return translated;
            }

            foreach (Pattern pattern in active.patterns)
            {
                Match match;
                try { match = pattern.regex.Match(text); }
                catch (RegexMatchTimeoutException) { continue; }
                if (!match.Success)
                {
                    continue;
                }

                int index = 1;
                translated = Regex.Replace(pattern.translation, @"\{(\*|\d+)\}", placeholder =>
                {
                    int argumentIndex = placeholder.Groups[1].Value == "*" ? index++ : int.Parse(placeholder.Groups[1].Value) + 1;
                    string argument = match.Groups[argumentIndex].Value;
                    return !pattern.translateArguments
                        ? argument
                        : active.lookup.TryGetValue(argument, out string value)
                        ? value
                        : T(argument);
                });
                if (cache.Count >= 2048)
                {
                    cache.Clear();
                }

                cache[text] = translated;
                return translated;
            }
            const string hotkey = " Hotkey: ";
            int suffix = text.LastIndexOf(hotkey, StringComparison.Ordinal);
            if (suffix > 0)
            {
                return T(text[..suffix]) + T(hotkey) + text[(suffix + hotkey.Length)..];
            }

            string trimmed = text.Trim();
            if (trimmed != text && active.lookup.TryGetValue(trimmed, out translated))
            {
                return text[..text.IndexOf(trimmed, StringComparison.Ordinal)] + translated + text[(text.IndexOf(trimmed, StringComparison.Ordinal) + trimmed.Length)..];
            }

            if (text.EndsWith(":", StringComparison.Ordinal) && active.lookup.TryGetValue(text[..^1], out translated))
            {
                return translated + (active.colonSuffix ?? ":");
            }

            if (text.EndsWith(".", StringComparison.Ordinal) && active.lookup.TryGetValue(text[..^1], out translated))
            {
                return translated + (active.sentenceSuffix ?? ".");
            }

            if (text.Contains("\n"))
            {
                string[] lines = text.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    lines[i] = T(lines[i]);
                }

                translated = string.Join("\n", lines);
            }
            else
            {
                translated = text;
            }

            if (cache.Count >= 2048)
            {
                cache.Clear();
            }

            cache[text] = translated;
            return translated;
        }

        internal static string[] T(string[] texts)
        {
            EnsureLoaded();
            if (active == null || texts == null)
            {
                return texts;
            }

            string[] translated = new string[texts.Length];
            for (int i = 0; i < texts.Length; i++)
            {
                translated[i] = T(texts[i]);
            }

            return translated;
        }
        internal static GUILayoutOption TextWidth(float width, string text, GUIStyle style)
        {
            return TextWidth(width, new GUIContent(text), style);
        }

        internal static GUILayoutOption TextWidth(float width, GUIContent content, GUIStyle style)
        {
            return GUILayout.Width(Mathf.Max(width, style.CalcSize(content).x));
        }
        internal static string EnumDisplayText(Enum value)
        {
            return T(value is PackedChannelMapping.StandardUnity_MRAOHeight
                ? "MRAO + Height (B)"
                : ObjectNames.NicifyVariableName(value.ToString()));
        }

        internal static Enum EnumPopup(Enum value, params GUILayoutOption[] options)
        {
            return EnumPopup((GUIContent)null, value, options);
        }

        internal static Enum EnumPopup(string label, Enum value, params GUILayoutOption[] options)
        {
            return EnumPopup(new GUIContent(T(label)), value, options);
        }

        internal static Enum EnumPopup(GUIContent label, Enum value, params GUILayoutOption[] options)
        {
            if (active == null && value is not PackedChannelMapping)
            {
                return label == null ? EditorGUILayout.EnumPopup(value, options) : EditorGUILayout.EnumPopup(label, value, options);
            }

            Array values = Enum.GetValues(value.GetType());
            GUIContent[] names = new GUIContent[values.Length];
            int selected = 0;
            for (int i = 0; i < values.Length; i++)
            {
                Enum item = (Enum)values.GetValue(i);
                names[i] = new GUIContent(EnumDisplayText(item));
                if (Equals(item, value))
                {
                    selected = i;
                }
            }
            int result = label == null ? EditorGUILayout.Popup(selected, names, options) : EditorGUILayout.Popup(label, selected, names, options);
            return (Enum)values.GetValue(result);
        }

#if UNITY_EDITOR && UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.OnCodeUnloading]
        private static void UnregisterStaticLifecycle()
        {
            EditorApplication.delayCall -= Reload;
            EditorApplication.projectChanged -= Reload;
        }
#endif
    }
}
