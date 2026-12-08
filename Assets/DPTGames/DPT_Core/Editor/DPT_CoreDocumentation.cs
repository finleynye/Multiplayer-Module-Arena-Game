using UnityEditor;
using UnityEngine;

namespace DPT.Core.Editor
{
    public static class DPT_CoreDocumentation
    {
        private static bool HasHarvestableNature() => AssetDatabase.FindAssets("DPT_Marker_HarvestableNature t:MonoScript").Length > 0;
        private static bool HasPrefabPainter() => AssetDatabase.FindAssets("DPT_Marker_PrefabPainter t:MonoScript").Length > 0;
        private static bool HasInteractiveProps() => AssetDatabase.FindAssets("DPT_Marker_InteractiveProps t:MonoScript").Length > 0;
        private static bool HasSiegeWeapons() => AssetDatabase.FindAssets("DPT_Marker_SiegeWeapons t:MonoScript").Length > 0;
        private static bool HasRecolorTool() => AssetDatabase.FindAssets("DPT_Marker_StylizedColorSwapper t:MonoScript").Length > 0;
        private static bool HasVertexTerrain() => AssetDatabase.FindAssets("DPT_Marker_VertexTerrain t:MonoScript").Length > 0;
        [MenuItem("Tools/DPT Games/DPT Games Homepage", false, 0)]
        public static void OpenHomepage()
        {
            Application.OpenURL("https://dptgames.github.io/");
        }

        [MenuItem("Tools/DPT Games/Documentation/VCCORE Material System", false, 1)]
        public static void OpenMainDocs()
        {
            Application.OpenURL("https://dptgames.github.io/core/index.html");
        }

        [MenuItem("Tools/DPT Games/Documentation/Stylized Harvestable Nature", false, 11)]
        public static void OpenNatureDocs()
        {
            Application.OpenURL("https://dptgames.github.io/harvestable-nature/index.html");
        }

        [MenuItem("Tools/DPT Games/Documentation/Stylized Harvestable Nature", true)]
        public static bool ValidateNatureDocs() => HasHarvestableNature();

        [MenuItem("Tools/DPT Games/Documentation/Prefab Painter", false, 12)]
        public static void OpenPrefabPainterDocs()
        {
            Application.OpenURL("https://dptgames.github.io/prefab-painter/index.html");
        }

        [MenuItem("Tools/DPT Games/Documentation/Prefab Painter", true)]
        public static bool ValidatePrefabPainterDocs() => HasPrefabPainter();

        [MenuItem("Tools/DPT Games/Documentation/Interactive Props", false, 13)]
        public static void OpenPropsDocs()
        {
            Application.OpenURL("https://dptgames.github.io/interactive-props/index.html");
        }

        [MenuItem("Tools/DPT Games/Documentation/Interactive Props", true)]
        public static bool ValidatePropsDocs() => HasInteractiveProps();

        [MenuItem("Tools/DPT Games/Documentation/Functional Siege Weapons", false, 14)]
        public static void OpenSiegeDocs()
        {
            Application.OpenURL("https://dptgames.github.io/functional-siege-weapons/index.html");
        }

        [MenuItem("Tools/DPT Games/Documentation/Functional Siege Weapons", true)]

        public static bool ValidateSiegeDocs() => HasSiegeWeapons();

        [MenuItem("Tools/DPT Games/Documentation/Stylized Color Swapper", false, 15)]
        public static void OpenRecolorDocs()
        {
            Application.OpenURL("https://dptgames.github.io/stylized-color-swapper/index.html");
        }

        [MenuItem("Tools/DPT Games/Documentation/Stylized Color Swapper", true)]

        public static bool ValidateRecolorDocs() => HasRecolorTool();

        [MenuItem("Tools/DPT Games/Documentation/Vertex Terrain", false, 15)]
        public static void OpenVertexTerrainDocs()
        {
            Application.OpenURL("https://dptgames.github.io/vertex-terrain/index.html");
        }

        [MenuItem("Tools/DPT Games/Documentation/Vertex Terrain", true)]

        public static bool ValidateVertexTerrainDocs() => HasVertexTerrain();

    }
}