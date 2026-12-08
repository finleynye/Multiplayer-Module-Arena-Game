using UnityEditor;
using UnityEngine;

namespace DPT.Core.Editor
{
    public static class DPT_CoreGUI
    {
        public static readonly Color BrandCyan = new(0.2f, 0.8f, 1f);
        public static readonly Color BrightBrandCyan = new(0.4f, 1.2f, 1.5f);
        public static readonly Color ButtonBlue = new(0.6f, 0.8f, 1.4f);
        public static readonly Color ButtonRed = new(1f, 0.6f, 0.6f);
        public static readonly Color ButtonGreen = new(0.6f, 1f, 0.6f);
        public static readonly Color ButtonOrange = new(1.2f, 0.78f, 0.4f);
        public static readonly Color VividStartGreen = new(0.4f, 1.8f, 0.5f);
        public static readonly Color VividStopRed = new(2f, 0.4f, 0.4f);

        public static class PremiumStyles
        {
            public static GUIStyle Panel;
            public static GUIStyle InnerPanel;
            public static GUIStyle Header;
            public static GUIStyle SubHeader;
            public static GUIStyle MiniBtnLeft;
            public static GUIStyle MiniBtnMid;
            public static GUIStyle MiniBtnRight;
            public static GUIStyle MiniBtn;
            public static GUIStyle StandardBtn;
            public static GUIStyle ToolbarBtn;

            private static bool initialized = false;
            public static void Init()
            {
                if (initialized)
                {
                    return;
                }

                Texture2D panelTex = MakeTex(2, 2, EditorGUIUtility.isProSkin ? new(0.2f, 0.2f, 0.2f, 1f) : new(0.9f, 0.9f, 0.9f, 1f));
                Texture2D innerPanelTex = MakeTex(2, 2, EditorGUIUtility.isProSkin ? new(0.25f, 0.25f, 0.25f, 1f) : new(0.85f, 0.85f, 0.85f, 1f));

                Panel = new();
                Panel.normal.background = panelTex;
                Panel.padding = new(16, 16, 16, 16);
                Panel.margin = new(8, 8, 8, 8);
                Panel.border = new(0, 0, 0, 0);
                InnerPanel = new();
                InnerPanel.normal.background = innerPanelTex;
                InnerPanel.padding = new(12, 12, 12, 12);
                InnerPanel.margin = new(2, 2, 6, 6);
                InnerPanel.border = new(0, 0, 0, 0);
                Header = new(EditorStyles.label)
                {
                    fontStyle = FontStyle.Bold,
                    fontSize = 15
                };
                Header.normal.textColor = BrandCyan;
                Header.margin = new(0, 0, 0, 10);
                SubHeader = new(EditorStyles.boldLabel);
                SubHeader.normal.textColor = EditorGUIUtility.isProSkin ? new(0.8f, 0.8f, 0.8f) : new(0.2f, 0.2f, 0.2f);
                SubHeader.margin = new(0, 0, 0, 5);
                int extraWidth = 4;

                MiniBtnLeft = new(EditorStyles.miniButtonLeft);
                MiniBtnLeft.padding = new(MiniBtnLeft.padding.left + extraWidth, MiniBtnLeft.padding.right + extraWidth, MiniBtnLeft.padding.top, MiniBtnLeft.padding.bottom);

                MiniBtnMid = new(EditorStyles.miniButtonMid);
                MiniBtnMid.padding = new(MiniBtnMid.padding.left + extraWidth, MiniBtnMid.padding.right + extraWidth, MiniBtnMid.padding.top, MiniBtnMid.padding.bottom);

                MiniBtnRight = new(EditorStyles.miniButtonRight);
                MiniBtnRight.padding = new(MiniBtnRight.padding.left + extraWidth, MiniBtnRight.padding.right + extraWidth, MiniBtnRight.padding.top, MiniBtnRight.padding.bottom);
                MiniBtn = new(EditorStyles.miniButton);
                MiniBtn.padding = new(MiniBtn.padding.left + extraWidth, MiniBtn.padding.right + extraWidth, MiniBtn.padding.top, MiniBtn.padding.bottom);
                StandardBtn = new(GUI.skin.button);
                StandardBtn.padding = new(StandardBtn.padding.left + extraWidth, StandardBtn.padding.right + extraWidth, StandardBtn.padding.top, StandardBtn.padding.bottom);

                ToolbarBtn = new(EditorStyles.toolbarButton);
                ToolbarBtn.padding = new(ToolbarBtn.padding.left + extraWidth, ToolbarBtn.padding.right + extraWidth, ToolbarBtn.padding.top, ToolbarBtn.padding.bottom);

                initialized = true;
            }

            private static Texture2D MakeTex(int width, int height, Color col)
            {
                Color32[] pix = new Color32[width * height];
                for (int i = 0; i < pix.Length; ++i)
                {
                    pix[i] = col;
                }

                Texture2D result = new(width, height);
                result.SetPixels32(pix);
                result.Apply();
                return result;
            }
        }
        public static bool DrawHeaderFoldout(bool foldout, string content)
        {
            return EditorGUILayout.Foldout(foldout, content, true, FoldoutHeaderStyle);
        }
        private static GUIStyle _sectionHeaderStyle;
        public static GUIStyle SectionHeaderStyle
        {
            get
            {
                _sectionHeaderStyle ??= new GUIStyle(EditorStyles.label)
                {
                    alignment = TextAnchor.MiddleLeft,
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    margin = new RectOffset(4, 0, 2, 2),
                    normal = { textColor = BrandCyan }
                };
                return _sectionHeaderStyle;
            }
        }

        private static GUIStyle _foldoutHeaderStyle;
        public static GUIStyle FoldoutHeaderStyle
        {
            get
            {
                _foldoutHeaderStyle ??= new GUIStyle(EditorStyles.foldoutHeader)
                {
                    fontStyle = FontStyle.Bold,
                    margin = new RectOffset(0, 0, 2, 2),
                    normal = { textColor = BrandCyan },
                    onNormal = { textColor = BrandCyan },
                    focused = { textColor = BrandCyan },
                    onFocused = { textColor = BrandCyan },
                    hover = { textColor = BrightBrandCyan },
                    onHover = { textColor = BrightBrandCyan }
                };
                return _foldoutHeaderStyle;
            }
        }

        public static void DrawDPTHeader(string subtitle, string docUrl = "https://dptgames.github.io/")
        {
            DrawDPTHeader(subtitle, docUrl, new GUIContent("Documentation"));
        }

        public static void DrawDPTHeader(string subtitle, string docUrl, GUIContent documentationContent)
        {
            DrawDPTHeader(subtitle, docUrl, documentationContent, null);
        }

        public static void DrawDPTHeader(string subtitle, string docUrl, GUIContent documentationContent,
            System.Action<Rect> drawRightControls, float rightControlsWidth = 0f)
        {
            PremiumStyles.Init();
            documentationContent ??= new GUIContent("Documentation");

            GUIStyle titleHeaderStyle = new(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 18,
                fontStyle = FontStyle.Bold,
                normal = { textColor = BrandCyan }
            };

            GUIStyle documentationStyle = new(EditorStyles.miniButton)
            {
                alignment = TextAnchor.MiddleCenter,
                margin = new RectOffset(0, 0, 0, 0)
            };

            float documentationWidth = Mathf.Max(110f, documentationStyle.CalcSize(documentationContent).x + 12f);
            float headerWidth = Mathf.Max(160f, documentationWidth);

            GUILayout.Space(5);

            float controlGap = rightControlsWidth > 0f ? 8f : 0f;
            bool stackControls = rightControlsWidth > 0f &&
                EditorGUIUtility.currentViewWidth - 40f < headerWidth + rightControlsWidth + controlGap;
            Rect headerRow = GUILayoutUtility.GetRect(0f, stackControls ? 49f : 23f, GUILayout.ExpandWidth(true));
            Rect controlsRow = new(headerRow.x, headerRow.y, headerRow.width, 23f);
            Rect titleRow = new(headerRow.x, headerRow.y + (stackControls ? 26f : 0f), headerRow.width, 23f);
            float inlineControlsWidth = stackControls ? 0f : rightControlsWidth;
            float titleWidth = Mathf.Min(headerWidth, Mathf.Max(0f, titleRow.width - inlineControlsWidth - (stackControls ? 0f : controlGap)));
            float titleX = titleRow.x + (titleRow.width - titleWidth) * 0.5f;
            if (inlineControlsWidth > 0f)
            {
                titleX = Mathf.Min(titleX, titleRow.xMax - rightControlsWidth - controlGap - titleWidth);
            }
            GUI.Label(
                new Rect(titleX, titleRow.y, titleWidth, titleRow.height),
                "DPT GAMES",
                titleHeaderStyle
            );
            drawRightControls?.Invoke(controlsRow);
            GUI.backgroundColor = ButtonBlue;

            _ = EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();

            if (GUILayout.Button(
                documentationContent,
                documentationStyle,
                GUILayout.Width(documentationWidth),
                GUILayout.Height(22)
            ))
            {
                Application.OpenURL(docUrl);
            }

            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            GUI.backgroundColor = Color.white;

            GUILayout.Space(10);
        }

    }
}
