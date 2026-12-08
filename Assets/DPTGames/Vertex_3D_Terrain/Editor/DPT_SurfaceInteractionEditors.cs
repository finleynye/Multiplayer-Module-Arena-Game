#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace DPT.Vertex3DTerrain.Editor
{
    internal abstract class DPT_LocalizedSurfaceComponentEditor : UnityEditor.Editor
    {
        internal static GUIContent LabelFor(SerializedProperty property)
        {
            return new GUIContent(
                DPT_Localization.T(property.displayName),
                DPT_Localization.T(property.tooltip));
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            SerializedProperty iterator = serializedObject.GetIterator();
            bool enterChildren = true;
            while (iterator.NextVisible(enterChildren))
            {
                if (iterator.propertyPath == "m_Script")
                {
                    using (new EditorGUI.DisabledScope(true))
                    {
                        _ = EditorGUILayout.PropertyField(iterator);
                    }
                }
                else
                {
                    _ = EditorGUILayout.PropertyField(iterator, LabelFor(iterator), true);
                }
                enterChildren = false;
            }
            _ = serializedObject.ApplyModifiedProperties();
        }
    }

    [CustomPropertyDrawer(typeof(DPT_PlayerSurfaceEffects.SurfaceEffect))]
    internal sealed class DPT_SurfaceEffectDrawer : PropertyDrawer
    {
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static readonly string[] Fields =
        {
            "name", "biomeID", "preset", "prefab", "emissionsPerMetre",
            "minimumMovementSpeed", "surfaceOffset", "scale"
        };

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float height = EditorGUIUtility.singleLineHeight;
            if (!property.isExpanded)
            {
                return height;
            }

            foreach (string field in Fields)
            {
                SerializedProperty child = property.FindPropertyRelative(field);
                if (child != null)
                {
                    height += EditorGUIUtility.standardVerticalSpacing + EditorGUI.GetPropertyHeight(child, true);
                }
            }
            return height;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            _ = EditorGUI.BeginProperty(position, label, property);

            Rect line = new(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            GUIContent title = new(DPT_Localization.T(label.text), DPT_Localization.T(label.tooltip));
            property.isExpanded = EditorGUI.Foldout(line, property.isExpanded, title, true);

            if (property.isExpanded)
            {
                EditorGUI.indentLevel++;
                float y = line.yMax;
                foreach (string field in Fields)
                {
                    SerializedProperty child = property.FindPropertyRelative(field);
                    if (child == null)
                    {
                        continue;
                    }

                    float height = EditorGUI.GetPropertyHeight(child, true);
                    y += EditorGUIUtility.standardVerticalSpacing;
                    _ = EditorGUI.PropertyField(new Rect(position.x, y, position.width, height),
                        child, DPT_LocalizedSurfaceComponentEditor.LabelFor(child), true);
                    y += height;
                }
                EditorGUI.indentLevel--;
            }

            EditorGUI.EndProperty();
        }
    }
}
#endif
