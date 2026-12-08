using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using DPT.Vertex3DTerrain.Editor;
using static DPT.Core.Editor.DPT_CoreGUI;

namespace DPT.Vertex3DTerrain.Editor
{
    public class DPT_TerrainShaderGUI : ShaderGUI
    {
        private static bool DrawToggleButton(GUIContent label, bool value)
        {
            return DPT_ResponsiveGUI.Toggle(label, value);
        }

        private static bool DrawToggleButton(string label, bool value)
        {
            return DPT_ResponsiveGUI.Toggle(new GUIContent(label), value);
        }

        private const string KW_STYLIZED_LIGHTING = "_STYLIZED_LIGHTING";
        private const string KW_DPT_SCATTER_WIND = "_DPT_SCATTER_WIND";

        private const string PROP_USE_STYLIZED_LIGHTING = "_Stylized_Lighting";
        private const string PROP_SHADOW_TERMINATOR = "_Shadow_Terminator";
        private const string PROP_LIGHT_TERMINATOR = "_Light_Terminator";
        private const string PROP_SHADOW_TINT = "_Shadow_Tint";
        private const string PROP_SHADOW_STRENGTH = "_Shadow_Strength";
        private const string PROP_BOOST = "_Boost";
        private const string PROP_LIGHT_NORMAL_SMOOTHNESS = "_Light_Normal_Smoothness";
        private const string PROP_CAST_SHADOW_MIN = "_Cast_Shadow_Min";
        private const string PROP_CAST_SHADOW_MAX = "_Cast_Shadow_Max";
        private const string PROP_RIM_COLOR = "_Rim_Color";
        private const string PROP_RIM_POWER = "_Rim_Power";
        private const string PROP_RIM_STRENGTH = "_Rim_Strength";

        private const string PROP_WIND_STRENGTH = "_Wind_Strength";
        private const string PROP_WIND_DIRECTION = "_Wind_Direction";
        private const string PROP_HEIGHT_TO_TIP = "_Height_To_Tip";
        private const string PROP_GROUND_MICRO_ATLAS = "_Ground_Micro_Atlas";
        private const string PROP_GROUND_DETAIL_ARRAY = "_Ground_Detail_Array";
        private const string PROP_TOTAL_GROUNDS_COUNT = "_Total_Grounds_Count";
        private const string PROP_DETAIL_TILING_SCALE = "_Detail_Tiling_Scale";
        private const string PROP_SURFACE_NORMAL_STRENGTH = "_Surface_Normal_Strength";
        private const string PROP_SURFACE_METALLIC_STRENGTH = "_Surface_Metallic_Strength";
        private const string PROP_SURFACE_SMOOTHNESS_STRENGTH = "_Surface_Smoothness_Strength";
        private const string PROP_SURFACE_AO_STRENGTH = "_Surface_AO_Strength";
        private const string PROP_SURFACE_EMISSIVE_STRENGTH = "_Surface_Emissive_Strength";
        private const string PROP_SURFACE_HEIGHT = "_Surface_Height";
        private const string PROP_PARALLAX_SCALE = "_Parallax_Scale";
        private const string PROP_ROTATION_PATCH_SCALE = "_Rotation_Patch_Scale";
        private const string PROP_COLOR_PATCH_SCALE = "_Color_Patch_Scale";
        private const string PROP_COLOR_RAMP_SHIFT = "_Color_Ramp_Shift";
        private const string PROP_BRIGHTNESS_CONTRAST = "_Brightness_Contrast";
        private const string PROP_SURFACE_FADE_DISTANCES = "_Surface_Fade_Distances";

        private const string PROP_ENABLE_DYNAMIC_BIOMES = "_Enable_Dynamic_Biomes";
        private const string PROP_DYNAMIC_BIOME_SLOT1 = "_Dynamic_Biome_Slot1";
        private const string PROP_DYNAMIC_BIOME_SLOT2 = "_Dynamic_Biome_Slot2";
        private const string PROP_DYNAMIC_BIOME_SLOT3 = "_Dynamic_Biome_Slot3";
        private const string PROP_DYNAMIC_BIOME_SLOT4 = "_Dynamic_Biome_Slot4";
        private const string PROP_DYNAMIC_BIOME_SLOT1_PARAMS = "_Dynamic_Biome_Slot1_Params";
        private const string PROP_DYNAMIC_BIOME_SLOT2_PARAMS = "_Dynamic_Biome_Slot2_Params";
        private const string PROP_DYNAMIC_BIOME_SLOT3_PARAMS = "_Dynamic_Biome_Slot3_Params";
        private const string PROP_DYNAMIC_BIOME_SLOT4_PARAMS = "_Dynamic_Biome_Slot4_Params";
        private const string PROP_DYNAMIC_BIOME_SLOT1_FLOW = "_Dynamic_Biome_Slot1_Flow";
        private const string PROP_DYNAMIC_BIOME_SLOT2_FLOW = "_Dynamic_Biome_Slot2_Flow";
        private const string PROP_DYNAMIC_BIOME_SLOT3_FLOW = "_Dynamic_Biome_Slot3_Flow";
        private const string PROP_DYNAMIC_BIOME_SLOT4_FLOW = "_Dynamic_Biome_Slot4_Flow";
        private const string PROP_DYNAMIC_BIOME_SLOT1_DUSTING = "_Dynamic_Biome_Slot1_Dusting";
        private const string PROP_DYNAMIC_BIOME_SLOT2_DUSTING = "_Dynamic_Biome_Slot2_Dusting";
        private const string PROP_DYNAMIC_BIOME_SLOT3_DUSTING = "_Dynamic_Biome_Slot3_Dusting";
        private const string PROP_DYNAMIC_BIOME_SLOT4_DUSTING = "_Dynamic_Biome_Slot4_Dusting";
        private const string PROP_DYNAMIC_BIOME_SLOT1_SCATTER = "_Dynamic_Biome_Slot1_Scatter";
        private const string PROP_DYNAMIC_BIOME_SLOT2_SCATTER = "_Dynamic_Biome_Slot2_Scatter";
        private const string PROP_DYNAMIC_BIOME_SLOT3_SCATTER = "_Dynamic_Biome_Slot3_Scatter";
        private const string PROP_DYNAMIC_BIOME_SLOT4_SCATTER = "_Dynamic_Biome_Slot4_Scatter";

        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool s_LightingFoldout = true;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool s_WindFoldout = true;
        #if UNITY_6000_7_OR_NEWER
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        #endif
        private static bool s_BiomesFoldout = true;

        private static string T(string text) => DPT_Localization.T(text);
        private static GUIContent L(string label) => new(T(label));
        private static GUIContent L(string label, string tooltip) => new(T(label), T(tooltip));
        private bool GetBool(Material mat, string propName, bool defaultVal = false)
        {
            if (mat.HasProperty(propName))
            {
                return mat.GetFloat(propName) > 0.5f;
            }

            string upper = propName.ToUpperInvariant();
            return mat.HasProperty(upper) ? mat.GetFloat(upper) > 0.5f : defaultVal;
        }

        private void DrawSlotDustingControls(MaterialEditor editor, MaterialProperty dustingProp)
        {
            if (dustingProp == null)
            {
                return;
            }

            Vector4 d = dustingProp.vectorValue;
            bool active = d.w > 0.5f;

            EditorGUI.indentLevel++;
            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField(T("Dusting Layer"), EditorStyles.miniBoldLabel);

            EditorGUI.BeginChangeCheck();
            active = DrawToggleButton(L("Enable Dusting", "When enabled, painting over this target biome coats it with the specified Dusting Biome."), active);
            if (EditorGUI.EndChangeCheck())
            {
                if (editor != null)
                {
                    editor.RegisterPropertyChangeUndo("Toggle Biome Dusting");
                }

                d.w = active ? 1.0f : 0.0f;
            }

            if (active)
            {
                EditorGUI.BeginChangeCheck();
                int dustingID = EditorGUILayout.IntField(L("Dusting Biome ID", "Biome from Ground Library to overlay as dusting on this target biome (e.g. Snow over Grass, Ice over Water)."), (int)d.x);
                float strength = EditorGUILayout.Slider(L("Dusting Strength", "Intensity of the dusting overlay."), d.y, 0.0f, 2.0f);
                float slope = EditorGUILayout.Slider(L("Slope Threshold", "Minimum upward slope angle to hold dusting (0 = all angles, 0.35 = ground/gentle slopes, 0.7 = flat only)."), d.z, 0.0f, 1.0f);

                if (EditorGUI.EndChangeCheck())
                {
                    if (editor != null)
                    {
                        editor.RegisterPropertyChangeUndo("Modify Biome Dusting");
                    }

                    d.x = dustingID;
                    d.y = strength;
                    d.z = slope;
                }
            }
            EditorGUI.indentLevel--;
            dustingProp.vectorValue = d;
        }

        private void DrawSlotFlowControls(MaterialEditor editor, MaterialProperty flowProp, MaterialProperty slotProp)
        {
            if (flowProp == null)
            {
                return;
            }

            Vector4 flow = flowProp.vectorValue;
            bool flowActive = flow.w > 0.5f;

            EditorGUI.indentLevel++;
            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField(T("UV Flow Animation"), EditorStyles.miniBoldLabel);

            EditorGUI.BeginChangeCheck();
            flowActive = DrawToggleButton(T("Enable Flow"), flowActive);
            if (EditorGUI.EndChangeCheck())
            {
                if (editor != null)
                {
                    editor.RegisterPropertyChangeUndo("Toggle Biome Flow");
                }

                flow.w = flowActive ? Mathf.Clamp(Mathf.Round(flow.w), 1f, 3f) : 0.0f;
            }

            if (flowActive)
            {
                int flowMode = Mathf.Clamp(Mathf.RoundToInt(flow.w) - 1, 0, 2);
                EditorGUI.BeginChangeCheck();
                flowMode = EditorGUILayout.Popup(
                    L("Flow Mode", "Directional streams along the heading. Back and Forth surges like a tide. Lake uses gentle overlapping ripples with steady wave strength."),
                    flowMode,
                    new[] { L("Directional"), L("Back and Forth"), L("Lake") });
                if (EditorGUI.EndChangeCheck())
                {
                    if (editor != null)
                    {
                        editor.RegisterPropertyChangeUndo("Change Biome Flow Mode");
                    }

                    flow.w = flowMode + 1;
                }

                if (slotProp != null)
                {
                    Vector4 slot = slotProp.vectorValue;
                    bool waterfallProjection = slot.w > 0.5f;

                    using (new EditorGUI.DisabledScope(flowMode == 2))
                    {
                        EditorGUI.BeginChangeCheck();
                        waterfallProjection = DrawToggleButton(
                            L(
                                "Waterfall Projection",
                                "Enables the special world-up waterfall projection on steep surfaces. Leave disabled for ordinary UV flow, curved terrain and planetoids. Lake mode does not use waterfall projection."),
                            waterfallProjection
                        );

                        if (EditorGUI.EndChangeCheck())
                        {
                            if (editor != null)
                            {
                                editor.RegisterPropertyChangeUndo(
                                    "Toggle Waterfall Projection");
                            }

                            slot.w =
                                waterfallProjection
                                    ? 1.0f
                                    : 0.0f;

                            slotProp.vectorValue = slot;

                            if (editor != null)
                            {
                                editor.PropertiesChanged();
                            }
                        }
                    }
                }

                Vector2 dir = new(flow.x, flow.y);
                if (dir.sqrMagnitude < 0.0001f)
                {
                    dir = new Vector2(1f, 0f);
                }

                float currentHeading = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                if (currentHeading < 0f)
                {
                    currentHeading += 360f;
                }

                if (currentHeading < 0.001f)
                {
                    currentHeading = 0f;
                }

                if (currentHeading > 359f)
                {
                    currentHeading = 359f;
                }

                EditorGUI.BeginChangeCheck();
                float newHeading = EditorGUILayout.Slider(
                                    L("Compass Heading", "Direction of the UV flow in degrees (0° to 359°):\n• 0° = East (+U)\n• 90° = North (+V)\n• 180° = West (-U)\n• 270° = South (-V)"),
                                    currentHeading,
                                    0f,
                                    359f
                                );

                float speed = EditorGUILayout.Slider(
                    flowMode == 2
                        ? L("Ripple Speed", "Rate of lake ripple motion. Zero stops animation; negative values reverse the motion. Wave strength stays steady.")
                        : L("Flow Speed", "Rate of UV offset over time."),
                    flow.z,
                    -1.0f,
                    1.0f
                );

                if (EditorGUI.EndChangeCheck())
                {
                    if (editor != null)
                    {
                        editor.RegisterPropertyChangeUndo("Modify Biome Flow");
                    }

                    float headingRad = newHeading * Mathf.Deg2Rad;
                    float vx = Mathf.Abs(Mathf.Cos(headingRad)) < 0.00001f ? 0f : Mathf.Cos(headingRad);
                    float vy = Mathf.Abs(Mathf.Sin(headingRad)) < 0.00001f ? 0f : Mathf.Sin(headingRad);

                    flow.x = vx;
                    flow.y = vy;
                    flow.z = speed;
                }
            }
            EditorGUI.indentLevel--;

            flowProp.vectorValue = flow;
        }

        private void DrawSlotParamsSliders(MaterialEditor materialEditor, MaterialProperty paramsProp)
        {
            if (paramsProp == null)
            {
                return;
            }

            Vector4 p = paramsProp.vectorValue;

            EditorGUI.indentLevel++;
            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField(T("Surface Overrides"), EditorStyles.miniBoldLabel);

            EditorGUI.BeginChangeCheck();
            p.x = EditorGUILayout.Slider(T("Smoothness Mult"), p.x, 0.0f, 3.0f);
            p.y = EditorGUILayout.Slider(T("Normal Strength Mult"), p.y, 0.0f, 3.0f);
            p.z = EditorGUILayout.Slider(T("Parallax Depth Mult"), p.z, 0.0f, 3.0f);
            p.w = EditorGUILayout.Slider(T("Emissive Mult"), p.w, 0.0f, 10.0f);

            if (EditorGUI.EndChangeCheck())
            {
                materialEditor.RegisterPropertyChangeUndo("Modify Slot Surface Overrides");
                paramsProp.vectorValue = p;
                materialEditor.PropertiesChanged();
            }
            EditorGUI.indentLevel--;
        }

        private void DrawRemappedSlider(MaterialEditor editor, MaterialProperty prop, string label, string tooltip)
        {
            if (prop == null)
            {
                return;
            }

            float maxValue = 1.0f;
            if (prop.propertyType == UnityEngine.Rendering.ShaderPropertyType.Range)
            {
                maxValue = prop.rangeLimits.y;
            }

            float actualVal = prop.floatValue;
            float displayVal = Mathf.Clamp01(actualVal / maxValue);

            EditorGUI.BeginChangeCheck();
            displayVal = EditorGUILayout.Slider(L(label, tooltip), displayVal, 0.0f, 1.0f);

            if (EditorGUI.EndChangeCheck())
            {
                editor.RegisterPropertyChangeUndo($"Modify {label}");
                prop.floatValue = displayVal * maxValue;
            }
        }
        private static float PackBiomeIDs(IReadOnlyList<int> biomeIDs)
        {
            uint packed = 0u;

            int count = Mathf.Min(biomeIDs.Count, 3);

            for (int i = 0; i < count; i++)
            {
                int id = Mathf.Clamp(biomeIDs[i], 0, 255);
                packed |= (uint)id << (i * 8);
            }

            return packed;
        }

        private static int[] UnpackBiomeIDs(float packedValue, int count)
        {
            uint packed = (uint)Mathf.Clamp(
                Mathf.RoundToInt(packedValue),
                0,
                16777215
            );

            count = Mathf.Clamp(count, 0, 3);

            int[] ids = new int[count];

            for (int i = 0; i < count; i++)
            {
                ids[i] = (int)((packed >> (i * 8)) & 0xFFu);
            }

            return ids;
        }
        private void DrawSlotScatterControls(MaterialEditor editor, MaterialProperty scatterProp)
        {
            if (scatterProp == null)
            {
                return;
            }

            Vector4 response = scatterProp.vectorValue;
            float density = Mathf.Clamp01(response.w);
            Color colourMultiplier = new(response.x, response.y, response.z, 1f);

            EditorGUI.indentLevel++;
            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField(T("Scatter Response"), EditorStyles.miniBoldLabel);

            EditorGUI.BeginChangeCheck();
            density = EditorGUILayout.Slider(
                L(
                    "Scatter Density",
                    "Live multiplier for scatter lists owned by the target biome. 1 keeps the configured density; 0 hides all of that biome's scatter without rebuilding placement."),
                density,
                0f,
                1f);

            colourMultiplier = EditorGUILayout.ColorField(
                L(
                    "Colour Multiplier",
                    "Live RGB multiplier for generated scatter belonging to the target biome. White is neutral. HDR values above 1 can brighten the baked vertex-colour ramp."),
                colourMultiplier,
                true,
                false,
                true);

            if (EditorGUI.EndChangeCheck())
            {
                if (editor != null)
                {
                    editor.RegisterPropertyChangeUndo("Modify Scatter Response");
                }
                scatterProp.vectorValue = new Vector4(
                    Mathf.Max(0f, colourMultiplier.r),
                    Mathf.Max(0f, colourMultiplier.g),
                    Mathf.Max(0f, colourMultiplier.b),
                    density);
                if (editor != null)
                {
                    editor.PropertiesChanged();
                }
            }

            EditorGUI.indentLevel--;
        }

        private void DrawMultiBiomeDynamicSlot(
     MaterialEditor materialEditor,
     MaterialProperty slotProp,
     MaterialProperty paramsProp,
     MaterialProperty flowProp,
     MaterialProperty dustingProp,
     MaterialProperty scatterProp,
     int slotIndex)
        {
            if (slotProp == null)
            {
                return;
            }

            Vector4 slot = slotProp.vectorValue;

            int count = Mathf.Clamp(
                Mathf.RoundToInt(slot.x),
                0,
                3
            );

            bool active = count > 0;

            int[] ids = UnpackBiomeIDs(slot.y, count);

            _ = EditorGUILayout.BeginVertical("box");

            string activeText = active
                ? T($"Biomes {string.Join(", ", ids)}")
                : T("Disabled");

            EditorGUI.BeginChangeCheck();

            bool newActive = DrawToggleButton(
                T($"Modifier Slot {slotIndex} ({activeText})"),
                active
            );

            if (EditorGUI.EndChangeCheck())
            {
                materialEditor.RegisterPropertyChangeUndo(
                    $"Toggle Biome Slot {slotIndex}"
                );

                if (!newActive)
                {
                    count = 0;
                    ids = System.Array.Empty<int>();
                }
                else if (count == 0)
                {
                    count = 1;
                    ids = new[] { 0 };
                }

                slot.x = count;
                slot.y = PackBiomeIDs(ids);

                slotProp.vectorValue = slot;
                materialEditor.PropertiesChanged();
            }

            if (newActive)
            {
                EditorGUI.BeginChangeCheck();

                int newCount = EditorGUILayout.IntSlider(
                    T("Target Biomes"),
                    Mathf.Clamp(count, 1, 3),
                    1,
                    3
                );

                if (newCount != count)
                {
                    int[] newIDs = new int[newCount];

                    for (int i = 0; i < Mathf.Min(count, newCount); i++)
                    {
                        newIDs[i] = ids[i];
                    }

                    ids = newIDs;
                    count = newCount;
                }

                for (int i = 0; i < count; i++)
                {
                    ids[i] = Mathf.Clamp(
                        EditorGUILayout.IntField(
                            T($"Target Biome {i + 1}"),
                            ids[i]
                        ),
                        0,
                        255
                    );
                }

                float newWeight = EditorGUILayout.Slider(
                    T("Weight Multiplier"),
                    slot.z,
                    0.0f,
                    5.0f
                );

                if (EditorGUI.EndChangeCheck())
                {
                    materialEditor.RegisterPropertyChangeUndo(
                        $"Modify Dynamic Biome Slot {slotIndex}"
                    );

                    slot.x = count;
                    slot.y = PackBiomeIDs(ids);
                    slot.z = newWeight;

                    slotProp.vectorValue = slot;

                    materialEditor.PropertiesChanged();
                }

                DrawSlotParamsSliders(materialEditor, paramsProp);
                DrawSlotFlowControls(materialEditor, flowProp, slotProp);
                DrawSlotDustingControls(materialEditor, dustingProp);
                DrawSlotScatterControls(materialEditor, scatterProp);
            }

            EditorGUILayout.EndVertical();
        }

        private bool SetBool(Material mat, string propName, bool val)
        {
            if (mat == null)
            {
                return false;
            }

            bool changed = false;
            float desired = val ? 1.0f : 0.0f;

            if (mat.HasProperty(propName) && !Mathf.Approximately(mat.GetFloat(propName), desired))
            {
                mat.SetFloat(propName, desired);
                changed = true;
            }

            string upper = propName.ToUpperInvariant();
            if (!string.Equals(upper, propName, System.StringComparison.Ordinal) &&
                mat.HasProperty(upper) &&
                !Mathf.Approximately(mat.GetFloat(upper), desired))
            {
                mat.SetFloat(upper, desired);
                changed = true;
            }

            return changed;
        }

        private static bool SetKeywordIfDifferent(Material mat, string keyword, bool enabled)
        {
            if (mat == null || string.IsNullOrEmpty(keyword) || mat.IsKeywordEnabled(keyword) == enabled)
            {
                return false;
            }

            if (enabled)
            {
                mat.EnableKeyword(keyword);
            }
            else
            {
                mat.DisableKeyword(keyword);
            }

            return true;
        }

        private static bool SetKeywordFeature(Material mat, string keyword, bool enabled)
        {
            bool changed = SetKeywordIfDifferent(mat, keyword, enabled);
            float value = enabled ? 1f : 0f;
            if (mat != null && mat.HasProperty(keyword) && mat.GetFloat(keyword) != value)
            {
                mat.SetFloat(keyword, value);
                changed = true;
            }
            return changed;
        }

        private bool SyncKeywords(Material mat)
        {
            if (mat == null)
            {
                return false;
            }

            bool changed = false;

            if (mat.HasProperty(PROP_USE_STYLIZED_LIGHTING))
            {
                changed |= SetKeywordIfDifferent(
                    mat,
                    KW_STYLIZED_LIGHTING,
                    GetBool(mat, PROP_USE_STYLIZED_LIGHTING));
            }

            return changed;
        }

        private bool DrawFeatureToggle(
            MaterialEditor editor,
            string label,
            string propName,
            bool currentValue,
            UnityEngine.Object[] targets,
            string tooltip = "")
        {
            EditorGUI.BeginChangeCheck();

            bool newValue = string.IsNullOrEmpty(tooltip)
                ? DrawToggleButton(T(label), currentValue)
                : DrawToggleButton(L(label, tooltip), currentValue);

            if (EditorGUI.EndChangeCheck())
            {
                editor.RegisterPropertyChangeUndo("Toggle " + label);

                foreach (UnityEngine.Object target in targets)
                {
                    Material mat = target as Material;
                    if (mat == null)
                    {
                        continue;
                    }

                    _ = SetBool(mat, propName, newValue);
                    _ = SyncKeywords(mat);
                    EditorUtility.SetDirty(mat);
                }
            }

            return newValue;
        }

        private bool DrawKeywordFeatureToggle(
            MaterialEditor editor,
            string label,
            string keyword,
            bool currentValue,
            UnityEngine.Object[] targets,
            string tooltip = "")
        {
            EditorGUI.BeginChangeCheck();

            bool newValue = string.IsNullOrEmpty(tooltip)
                ? DrawToggleButton(T(label), currentValue)
                : DrawToggleButton(L(label, tooltip), currentValue);

            if (EditorGUI.EndChangeCheck())
            {
                editor.RegisterPropertyChangeUndo("Toggle " + label);

                foreach (UnityEngine.Object target in targets)
                {
                    Material mat = target as Material;
                    if (mat == null)
                    {
                        continue;
                    }

                    _ = SetKeywordFeature(mat, keyword, newValue);
                    EditorUtility.SetDirty(mat);
                }

                editor.PropertiesChanged();
            }

            return newValue;
        }

        private void TrySetDefaultFloat(Material mat, string propName, float value)
        {
            if (mat != null && mat.HasProperty(propName))
            {
                mat.SetFloat(propName, value);
            }
        }

        private void TrySetDefaultColor(Material mat, string propName, Color value)
        {
            if (mat != null && mat.HasProperty(propName))
            {
                mat.SetColor(propName, value);
            }
        }

        private void TrySetDefaultVector(Material mat, string propName, Vector4 value)
        {
            if (mat != null && mat.HasProperty(propName))
            {
                mat.SetVector(propName, value);
            }
        }

        public override void AssignNewShaderToMaterial(Material material, Shader oldShader, Shader newShader)
        {
            base.AssignNewShaderToMaterial(material, oldShader, newShader);

            if (material.HasProperty(PROP_USE_STYLIZED_LIGHTING))
            {
                _ = SetBool(material, PROP_USE_STYLIZED_LIGHTING, false);
            }
            TrySetDefaultFloat(material, PROP_SHADOW_TERMINATOR, 0.3f);
            TrySetDefaultFloat(material, PROP_LIGHT_TERMINATOR, 0.5f);
            TrySetDefaultColor(material, PROP_SHADOW_TINT, Color.black);
            TrySetDefaultFloat(material, PROP_SHADOW_STRENGTH, 1.0f);
            TrySetDefaultFloat(material, PROP_BOOST, 1.0f);
            TrySetDefaultFloat(material, PROP_LIGHT_NORMAL_SMOOTHNESS, 0.5f);
            TrySetDefaultFloat(material, PROP_CAST_SHADOW_MIN, 0.3f);
            TrySetDefaultFloat(material, PROP_CAST_SHADOW_MAX, 0.5f);
            TrySetDefaultColor(material, PROP_RIM_COLOR, new Color(0.1f, 0.3f, 0.8f, 1.0f));
            TrySetDefaultFloat(material, PROP_RIM_POWER, 3.5f);
            TrySetDefaultFloat(material, PROP_RIM_STRENGTH, 1.0f);

            TrySetDefaultFloat(material, PROP_SURFACE_HEIGHT, 0.5f);
            TrySetDefaultFloat(material, PROP_PARALLAX_SCALE, 0.02f);
            TrySetDefaultFloat(material, PROP_ROTATION_PATCH_SCALE, 0.15f);
            TrySetDefaultFloat(material, PROP_COLOR_PATCH_SCALE, 0.04f);
            TrySetDefaultFloat(material, PROP_COLOR_RAMP_SHIFT, 0.18f);
            TrySetDefaultFloat(material, PROP_BRIGHTNESS_CONTRAST, 0.15f);
            TrySetDefaultFloat(material, PROP_ENABLE_DYNAMIC_BIOMES, 0.0f);
            TrySetDefaultVector(material, PROP_DYNAMIC_BIOME_SLOT1, new Vector4(1f, 0f, 1f, 0f));
            TrySetDefaultVector(material, PROP_DYNAMIC_BIOME_SLOT2, new Vector4(1f, 1f, 1f, 0f));
            TrySetDefaultVector(material, PROP_DYNAMIC_BIOME_SLOT3, new Vector4(1f, 2f, 1f, 0f));
            TrySetDefaultVector(material, PROP_DYNAMIC_BIOME_SLOT4, new Vector4(1f, 3f, 1f, 0f));
            TrySetDefaultVector(material, PROP_SURFACE_FADE_DISTANCES, new Vector4(50f, 50f, 50f, 50f));
            TrySetDefaultColor(material, PROP_DYNAMIC_BIOME_SLOT1_PARAMS, new Color(1f, 1f, 1f, 1f));
            TrySetDefaultColor(material, PROP_DYNAMIC_BIOME_SLOT2_PARAMS, new Color(1f, 1f, 1f, 1f));
            TrySetDefaultColor(material, PROP_DYNAMIC_BIOME_SLOT3_PARAMS, new Color(1f, 1f, 1f, 1f));
            TrySetDefaultColor(material, PROP_DYNAMIC_BIOME_SLOT4_PARAMS, new Color(1f, 1f, 1f, 1f));
            TrySetDefaultColor(material, PROP_DYNAMIC_BIOME_SLOT1_FLOW, new Color(1f, 0f, 0.1f, 0f));
            TrySetDefaultColor(material, PROP_DYNAMIC_BIOME_SLOT2_FLOW, new Color(1f, 0f, 0.1f, 0f));
            TrySetDefaultColor(material, PROP_DYNAMIC_BIOME_SLOT3_FLOW, new Color(1f, 0f, 0.1f, 0f));
            TrySetDefaultColor(material, PROP_DYNAMIC_BIOME_SLOT4_FLOW, new Color(1f, 0f, 0.1f, 0f));
            TrySetDefaultColor(material, PROP_DYNAMIC_BIOME_SLOT1_DUSTING, new Color(0f, 1f, 0.35f, 0f));
            TrySetDefaultColor(material, PROP_DYNAMIC_BIOME_SLOT2_DUSTING, new Color(0f, 1f, 0.35f, 0f));
            TrySetDefaultColor(material, PROP_DYNAMIC_BIOME_SLOT3_DUSTING, new Color(0f, 1f, 0.35f, 0f));
            TrySetDefaultColor(material, PROP_DYNAMIC_BIOME_SLOT4_DUSTING, new Color(0f, 1f, 0.35f, 0f));
            TrySetDefaultVector(material, PROP_DYNAMIC_BIOME_SLOT1_SCATTER, Vector4.one);
            TrySetDefaultVector(material, PROP_DYNAMIC_BIOME_SLOT2_SCATTER, Vector4.one);
            TrySetDefaultVector(material, PROP_DYNAMIC_BIOME_SLOT3_SCATTER, Vector4.one);
            TrySetDefaultVector(material, PROP_DYNAMIC_BIOME_SLOT4_SCATTER, Vector4.one);

            _ = SyncKeywords(material);
            EditorUtility.SetDirty(material);
        }

        public override void ValidateMaterial(Material material)
        {
            if (material != null && material.IsKeywordEnabled(KW_DPT_SCATTER_WIND))
                _ = SetKeywordFeature(material, KW_DPT_SCATTER_WIND, true);
            base.ValidateMaterial(material);

            if (SyncKeywords(material))
            {
                EditorUtility.SetDirty(material);
            }
        }

        public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] properties)
        {
            DrawDPTHeader(
                T("Vertex 3D Terrain Material System"),
                "https://dptgames.github.io/vertex-terrain/terrain-material-settings.html");

            EditorGUILayout.Space(3);
            Rect languageRow = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight);
            DPT_Localization.DrawLanguageButtons(languageRow);
            EditorGUILayout.Space(4);

            Material material = materialEditor.target as Material;
            if (material == null)
            {
                return;
            }

            UnityEngine.Object[] targets = materialEditor.targets;

            MaterialProperty groundMicroAtlas = FindProperty(PROP_GROUND_MICRO_ATLAS, properties, false);
            MaterialProperty groundDetailArray = FindProperty(PROP_GROUND_DETAIL_ARRAY, properties, false);
            MaterialProperty totalGroundsCount = FindProperty(PROP_TOTAL_GROUNDS_COUNT, properties, false);
            MaterialProperty detailTilingScale = FindProperty(PROP_DETAIL_TILING_SCALE, properties, false);
            MaterialProperty surfaceNormalStrength = FindProperty(PROP_SURFACE_NORMAL_STRENGTH, properties, false);
            MaterialProperty surfaceMetallicStrength = FindProperty(PROP_SURFACE_METALLIC_STRENGTH, properties, false);
            MaterialProperty surfaceSmoothnessStrength = FindProperty(PROP_SURFACE_SMOOTHNESS_STRENGTH, properties, false);
            MaterialProperty surfaceAOStrength = FindProperty(PROP_SURFACE_AO_STRENGTH, properties, false);
            MaterialProperty surfaceEmissiveStrength = FindProperty(PROP_SURFACE_EMISSIVE_STRENGTH, properties, false);
            MaterialProperty surfaceHeight = FindProperty(PROP_SURFACE_HEIGHT, properties, false);
            MaterialProperty parallaxScale = FindProperty(PROP_PARALLAX_SCALE, properties, false);
            MaterialProperty surfaceFadeDistances = FindProperty(PROP_SURFACE_FADE_DISTANCES, properties, false);
            MaterialProperty rotPatchScale = FindProperty(PROP_ROTATION_PATCH_SCALE, properties, false);
            MaterialProperty colorPatchScale = FindProperty(PROP_COLOR_PATCH_SCALE, properties, false);
            MaterialProperty colorRampShift = FindProperty(PROP_COLOR_RAMP_SHIFT, properties, false);
            MaterialProperty brightnessContrast = FindProperty(PROP_BRIGHTNESS_CONTRAST, properties, false);

            MaterialProperty shadowTerminator = FindProperty(PROP_SHADOW_TERMINATOR, properties, false);
            MaterialProperty lightTerminator = FindProperty(PROP_LIGHT_TERMINATOR, properties, false);
            MaterialProperty shadowTint = FindProperty(PROP_SHADOW_TINT, properties, false);
            MaterialProperty shadowStrength = FindProperty(PROP_SHADOW_STRENGTH, properties, false);
            MaterialProperty boost = FindProperty(PROP_BOOST, properties, false);
            MaterialProperty lightNormalSmoothness = FindProperty(PROP_LIGHT_NORMAL_SMOOTHNESS, properties, false);
            MaterialProperty castShadowMin = FindProperty(PROP_CAST_SHADOW_MIN, properties, false);
            MaterialProperty castShadowMax = FindProperty(PROP_CAST_SHADOW_MAX, properties, false);
            MaterialProperty rimColor = FindProperty(PROP_RIM_COLOR, properties, false);
            MaterialProperty rimPower = FindProperty(PROP_RIM_POWER, properties, false);
            MaterialProperty rimStrength = FindProperty(PROP_RIM_STRENGTH, properties, false);
            MaterialProperty useStylizedLighting = FindProperty(PROP_USE_STYLIZED_LIGHTING, properties, false);

            MaterialProperty windStrength = FindProperty(PROP_WIND_STRENGTH, properties, false);
            MaterialProperty windDirection = FindProperty(PROP_WIND_DIRECTION, properties, false);
            MaterialProperty heightToTip = FindProperty(PROP_HEIGHT_TO_TIP, properties, false);
            EditorGUILayout.Space(10);
            s_LightingFoldout = DrawHeaderFoldout(s_LightingFoldout, T("Stylized Lighting"));
            if (s_LightingFoldout)
            {
                bool isStylizedLightingEnabled = useStylizedLighting == null || GetBool(material, PROP_USE_STYLIZED_LIGHTING);

                if (useStylizedLighting != null)
                {
                    isStylizedLightingEnabled = DrawFeatureToggle(
                        materialEditor,
                        "Stylized Lighting",
                        PROP_USE_STYLIZED_LIGHTING,
                        isStylizedLightingEnabled,
                        targets);
                }

                if (isStylizedLightingEnabled)
                {
                    EditorGUI.indentLevel++;

                    if (shadowTerminator != null && lightTerminator != null)
                    {
                        float shadowVal = shadowTerminator.floatValue;
                        float lightVal = lightTerminator.floatValue;

                        EditorGUI.BeginChangeCheck();
                        shadowVal = EditorGUILayout.Slider(L("Shadow Terminator", "Sets the threshold where the shadow reaches maximum darkness."), shadowVal, 0.0f, 1.0f);
                        if (EditorGUI.EndChangeCheck())
                        {
                            materialEditor.RegisterPropertyChangeUndo("Modify Shadow Terminator");
                            if (shadowVal > lightVal)
                            {
                                lightVal = shadowVal;
                            }

                            shadowTerminator.floatValue = shadowVal;
                            lightTerminator.floatValue = lightVal;
                        }

                        EditorGUI.BeginChangeCheck();
                        lightVal = EditorGUILayout.Slider(L("Light Terminator", "Sets the threshold where the surface becomes fully lit. The gap controls transition softness."), lightVal, 0.0f, 1.0f);
                        if (EditorGUI.EndChangeCheck())
                        {
                            materialEditor.RegisterPropertyChangeUndo("Modify Light Terminator");
                            if (lightVal < shadowVal)
                            {
                                shadowVal = lightVal;
                            }

                            shadowTerminator.floatValue = shadowVal;
                            lightTerminator.floatValue = lightVal;
                        }
                    }

                    EditorGUILayout.Space(5);
                    if (castShadowMin != null && castShadowMax != null)
                    {
                        float minVal = castShadowMin.floatValue;
                        float maxVal = castShadowMax.floatValue;

                        EditorGUI.BeginChangeCheck();
                        minVal = EditorGUILayout.Slider(L("Cast Shadow Min", "Sets the starting threshold for real-time cast shadows."), minVal, 0.0f, 1.0f);
                        if (EditorGUI.EndChangeCheck())
                        {
                            materialEditor.RegisterPropertyChangeUndo("Modify Cast Shadow Min");
                            if (minVal > maxVal)
                            {
                                maxVal = minVal;
                            }

                            castShadowMin.floatValue = minVal;
                            castShadowMax.floatValue = maxVal;
                        }

                        EditorGUI.BeginChangeCheck();
                        maxVal = EditorGUILayout.Slider(L("Cast Shadow Max", "Sets the ending threshold for real-time cast shadows. The gap controls edge softness."), maxVal, 0.0f, 1.0f);
                        if (EditorGUI.EndChangeCheck())
                        {
                            materialEditor.RegisterPropertyChangeUndo("Modify Cast Shadow Max");
                            if (maxVal < minVal)
                            {
                                minVal = maxVal;
                            }

                            castShadowMin.floatValue = minVal;
                            castShadowMax.floatValue = maxVal;
                        }

                        EditorGUILayout.Space(5);
                    }

                    if (lightNormalSmoothness != null)
                    {
                        materialEditor.ShaderProperty(lightNormalSmoothness, L("Normal Smoothness", "Blends between detailed normals and smooth vertex geometry for stylized lighting calculations."));
                    }
                    if (shadowTint != null)
                    {
                        materialEditor.ShaderProperty(shadowTint, L("Shadow Tint", "Color applied to stylized shadowed regions."));
                    }
                    if (shadowStrength != null)
                    {
                        materialEditor.ShaderProperty(shadowStrength, L("Shadow Strength", "Controls the overall opacity and density of the Shadow Tint."));
                    }
                    if (boost != null)
                    {
                        materialEditor.ShaderProperty(boost, L("Boost", "Multiplies the brightness of sunlit areas while leaving stylized shadows unaffected."));
                    }

                    EditorGUILayout.Space(5);
                    if (rimColor != null)
                    {
                        materialEditor.ShaderProperty(rimColor, L("Shadow Rim Color", "Bounce-light color applied to the shadowed silhouette."));
                    }
                    if (rimPower != null)
                    {
                        materialEditor.ShaderProperty(rimPower, L("Shadow Rim Sharpness", "Controls how tightly the shadow rim hugs the silhouette."));
                    }
                    if (rimStrength != null)
                    {
                        materialEditor.ShaderProperty(rimStrength, L("Shadow Rim Strength", "Controls the brightness of the shadow rim."));
                    }

                    EditorGUI.indentLevel--;
                }
            }

            EditorGUILayout.Space(10);
            s_WindFoldout = DrawHeaderFoldout(s_WindFoldout, T("Wind"));
            if (s_WindFoldout)
            {
                bool isScatterWindEnabled =
                    material.IsKeywordEnabled(KW_DPT_SCATTER_WIND);

                isScatterWindEnabled = DrawKeywordFeatureToggle(
                    materialEditor,
                    "Enable Wind",
                    KW_DPT_SCATTER_WIND,
                    isScatterWindEnabled,
                    targets);

                if (isScatterWindEnabled)
                {
                    EditorGUI.indentLevel++;

                    if (windStrength != null)
                    {
                        materialEditor.ShaderProperty(
                            windStrength,
                            L("Wind Strength", "Overall strength of wind displacement."));
                    }

                    if (heightToTip != null)
                    {
                        materialEditor.ShaderProperty(
                            heightToTip,
                            L(
                                "Height To Tip",
                                "Controls the object-space height used to normalise the root-to-tip wind mask. Set this to the approximate height of the scatter mesh so the base stays anchored and the tip reaches full wind strength."));
                    }

                    if (windDirection != null)
                    {
                        Vector4 dir = windDirection.vectorValue;
                        if (dir.sqrMagnitude < 0.0001f)
                        {
                            dir = new Vector4(1f, 0f, 0f, 0f);
                        }

                        float currentPitch = Mathf.Asin(Mathf.Clamp(dir.y, -1f, 1f)) * Mathf.Rad2Deg;
                        if (Mathf.Abs(currentPitch) < 0.001f)
                        {
                            currentPitch = 0f;
                        }

                        float currentYaw = Mathf.Atan2(dir.z, dir.x) * Mathf.Rad2Deg;
                        if (currentYaw < 0f)
                        {
                            currentYaw += 360f;
                        }

                        if (currentYaw < 0.001f)
                        {
                            currentYaw = 0f;
                        }

                        if (currentYaw > 359f)
                        {
                            currentYaw = 359f;
                        }

                        EditorGUI.BeginChangeCheck();
                        EditorGUILayout.Space(2);
                        EditorGUILayout.LabelField(
                            L(
                                "Wind Direction",
                                "Compass heading and vertical pitch for scatter wind movement and wave propagation."),
                            EditorStyles.boldLabel);

                        EditorGUI.indentLevel++;

                        float newYaw = EditorGUILayout.Slider(
                            L(
                                "Compass Heading",
                                "Horizontal direction of the wind in degrees (0° to 359°):\n• 0° = East (+X)\n• 90° = North (+Z)\n• 180° = West (-X)\n• 270° = South (-Z)"),
                            currentYaw,
                            0f,
                            359f);

                        float newPitch = EditorGUILayout.Slider(
                            L(
                                "Vertical Pitch",
                                "Vertical tilt / angle of the wind:\n• 0° = Horizontal breeze\n• +45° = Upward draft\n• -45° = Downward draft"),
                            currentPitch,
                            -45f,
                            45f);

                        EditorGUI.indentLevel--;

                        if (EditorGUI.EndChangeCheck())
                        {
                            materialEditor.RegisterPropertyChangeUndo("Modify Wind Direction");

                            float yawRad = newYaw * Mathf.Deg2Rad;
                            float pitchRad = newPitch * Mathf.Deg2Rad;
                            float cosPitch = Mathf.Cos(pitchRad);

                            float vx =
                                (Mathf.Abs(Mathf.Cos(yawRad)) < 0.00001f ? 0f : Mathf.Cos(yawRad)) *
                                cosPitch;

                            float vy =
                                Mathf.Abs(Mathf.Sin(pitchRad)) < 0.00001f
                                    ? 0f
                                    : Mathf.Sin(pitchRad);

                            float vz =
                                (Mathf.Abs(Mathf.Sin(yawRad)) < 0.00001f ? 0f : Mathf.Sin(yawRad)) *
                                cosPitch;

                            windDirection.vectorValue = new Vector4(vx, vy, vz, 0f);
                        }
                    }

                    EditorGUI.indentLevel--;
                }
            }

            EditorGUILayout.Space(10);
            s_BiomesFoldout = DrawHeaderFoldout(s_BiomesFoldout, T("Terrain Surfaces & Biomes"));
            if (s_BiomesFoldout)
            {
                EditorGUI.indentLevel++;

                if (groundMicroAtlas != null)
                {
                    materialEditor.ShaderProperty(groundMicroAtlas, L("Ground Color Ramp Atlas", "Color ramp micro-atlas generated from GroundLibrary."));
                }

                if (groundDetailArray != null)
                {
                    materialEditor.ShaderProperty(groundDetailArray, L("Ground Detail Array", "Unified Texture2DArray storing Metallic, Normal XY, and Smoothness for all biomes."));
                }

                if (totalGroundsCount != null)
                {
                    materialEditor.ShaderProperty(totalGroundsCount, L("Total Grounds Count", "Total number of biome layers compiled into the micro-atlas."));
                }

                if (detailTilingScale != null)
                {
                    materialEditor.ShaderProperty(detailTilingScale, L("Detail Tiling Scale", "Global tiling multiplier for all biome ground details."));
                }

                if (surfaceNormalStrength != null)
                {
                    materialEditor.ShaderProperty(surfaceNormalStrength, L("Surface Normal Strength", "Multiplier for terrain surface normal bump relief."));
                }

                if (surfaceMetallicStrength != null)
                {
                    materialEditor.ShaderProperty(surfaceMetallicStrength, L("Surface Metallic Strength", "Multiplier for terrain surface metallic reflectivity."));
                }

                if (surfaceSmoothnessStrength != null)
                {
                    materialEditor.ShaderProperty(surfaceSmoothnessStrength, L("Surface Smoothness Strength", "Multiplier for terrain surface smoothness / glossiness."));
                }

                if (surfaceAOStrength != null)
                {
                    materialEditor.ShaderProperty(surfaceAOStrength, L("Surface AO Strength", "Multiplier for terrain ambient occlusion shadowing contrast."));
                }

                if (surfaceEmissiveStrength != null)
                {
                    materialEditor.ShaderProperty(surfaceEmissiveStrength, L("Surface Emissive Strength", "Multiplier for terrain surface emissive veins and glow."));
                }

                if (surfaceHeight != null)
                {
                    materialEditor.ShaderProperty(surfaceHeight, L("Surface Height Contrast", "Controls the sharpness of height-based splat blending between ground layers."));
                }

                if (parallaxScale != null)
                {
                    float displayVal = parallaxScale.floatValue * 10.0f;
                    EditorGUI.BeginChangeCheck();
                    displayVal = EditorGUILayout.Slider(
                        L("Parallax Extrusion Scale", "Controls visual depth from Parallax Occlusion Mapping. Terrain geometry and colliders stay unchanged. Set to 0 to bypass depth raymarching."),
                        displayVal,
                        0.0f,
                        1.0f);

                    if (EditorGUI.EndChangeCheck())
                    {
                        materialEditor.RegisterPropertyChangeUndo("Modify Parallax Extrusion Scale");
                        parallaxScale.floatValue = displayVal * 0.1f;
                    }
                }

                if (surfaceFadeDistances != null)
                {
                    EditorGUILayout.Space(6);
                    EditorGUILayout.LabelField(T("Distance Fade Controls"), SectionHeaderStyle);

                    Vector4 fadeDistances = surfaceFadeDistances.vectorValue;
                    EditorGUI.BeginChangeCheck();

                    fadeDistances.x = EditorGUILayout.Slider(
                        L("Parallax Fade Distance", "Distance over which Parallax Occlusion Mapping fades out. Set to 0 to disable."),
                        fadeDistances.x, 0f, 50f);

                    fadeDistances.y = EditorGUILayout.Slider(
                        L("Anti-Tiling Fade Distance", "Distance over which procedural anti-tiling fades out. Set to 0 to disable."),
                        fadeDistances.y, 0f, 50f);

                    fadeDistances.z = EditorGUILayout.Slider(
                        L("Seam Blend Fade Distance", "Distance over which terrain seam blending fades out. Set to 0 to disable seam blending."),
                        fadeDistances.z, 0f, 50f);

                    fadeDistances.w = EditorGUILayout.Slider(
                        L("Normal Fade Distance", "Distance over which terrain surface normal detail fades out. Set to 0 to disable."),
                        fadeDistances.w, 0f, 50f);

                    if (EditorGUI.EndChangeCheck())
                    {
                        materialEditor.RegisterPropertyChangeUndo("Modify Surface Fade Distances");
                        surfaceFadeDistances.vectorValue = fadeDistances;
                    }
                }

                if (rotPatchScale != null || colorPatchScale != null || colorRampShift != null || brightnessContrast != null)
                {
                    EditorGUILayout.Space(6);
                    EditorGUILayout.LabelField(T("Anti Tiling Controls"), SectionHeaderStyle);
                    DrawRemappedSlider(materialEditor, rotPatchScale, "Rotation Patch Scale", "Controls the scale of procedural rotation islands.");
                    DrawRemappedSlider(materialEditor, colorPatchScale, "Color Patch Scale", "Controls the scale of organic color variation patches.");
                    DrawRemappedSlider(materialEditor, colorRampShift, "Color Ramp Shift", "Controls the intensity of color shifts along the MicroAtlas ramp.");
                    DrawRemappedSlider(materialEditor, brightnessContrast, "Brightness Contrast", "Controls the lightness/darkness contrast between patches.");
                }

                MaterialProperty enableDynamic = FindProperty(PROP_ENABLE_DYNAMIC_BIOMES, properties, false);
                MaterialProperty slot1Prop = FindProperty(PROP_DYNAMIC_BIOME_SLOT1, properties, false);
                MaterialProperty slot2Prop = FindProperty(PROP_DYNAMIC_BIOME_SLOT2, properties, false);
                MaterialProperty slot3Prop = FindProperty(PROP_DYNAMIC_BIOME_SLOT3, properties, false);
                MaterialProperty slot4Prop = FindProperty(PROP_DYNAMIC_BIOME_SLOT4, properties, false);
                MaterialProperty slot1Params = FindProperty(PROP_DYNAMIC_BIOME_SLOT1_PARAMS, properties, false);
                MaterialProperty slot2Params = FindProperty(PROP_DYNAMIC_BIOME_SLOT2_PARAMS, properties, false);
                MaterialProperty slot3Params = FindProperty(PROP_DYNAMIC_BIOME_SLOT3_PARAMS, properties, false);
                MaterialProperty slot4Params = FindProperty(PROP_DYNAMIC_BIOME_SLOT4_PARAMS, properties, false);
                MaterialProperty slot1Flow = FindProperty(PROP_DYNAMIC_BIOME_SLOT1_FLOW, properties, false);
                MaterialProperty slot2Flow = FindProperty(PROP_DYNAMIC_BIOME_SLOT2_FLOW, properties, false);
                MaterialProperty slot3Flow = FindProperty(PROP_DYNAMIC_BIOME_SLOT3_FLOW, properties, false);
                MaterialProperty slot4Flow = FindProperty(PROP_DYNAMIC_BIOME_SLOT4_FLOW, properties, false);
                MaterialProperty slot1Dusting = FindProperty(PROP_DYNAMIC_BIOME_SLOT1_DUSTING, properties, false);
                MaterialProperty slot2Dusting = FindProperty(PROP_DYNAMIC_BIOME_SLOT2_DUSTING, properties, false);
                MaterialProperty slot3Dusting = FindProperty(PROP_DYNAMIC_BIOME_SLOT3_DUSTING, properties, false);
                MaterialProperty slot4Dusting = FindProperty(PROP_DYNAMIC_BIOME_SLOT4_DUSTING, properties, false);
                MaterialProperty slot1Scatter = FindProperty(PROP_DYNAMIC_BIOME_SLOT1_SCATTER, properties, false);
                MaterialProperty slot2Scatter = FindProperty(PROP_DYNAMIC_BIOME_SLOT2_SCATTER, properties, false);
                MaterialProperty slot3Scatter = FindProperty(PROP_DYNAMIC_BIOME_SLOT3_SCATTER, properties, false);
                MaterialProperty slot4Scatter = FindProperty(PROP_DYNAMIC_BIOME_SLOT4_SCATTER, properties, false);

                if (enableDynamic != null && slot1Prop != null)
                {
                    EditorGUILayout.Space(6);
                    bool masterOn = enableDynamic.floatValue > 0.5f;
                    EditorGUI.BeginChangeCheck();
                    masterOn = DrawToggleButton(T("Enable Live Biome Modifiers"), masterOn);

                    if (EditorGUI.EndChangeCheck())
                    {
                        materialEditor.RegisterPropertyChangeUndo("Toggle Dynamic Biomes Master");
                        enableDynamic.floatValue = masterOn ? 1.0f : 0.0f;
                    }

                    if (masterOn)
                    {
                        EditorGUI.indentLevel++;
                        DrawMultiBiomeDynamicSlot(materialEditor, slot1Prop, slot1Params, slot1Flow, slot1Dusting, slot1Scatter, 1);
                        EditorGUILayout.Space(2);
                        DrawMultiBiomeDynamicSlot(materialEditor, slot2Prop, slot2Params, slot2Flow, slot2Dusting, slot2Scatter, 2);
                        EditorGUILayout.Space(2);
                        DrawMultiBiomeDynamicSlot(materialEditor, slot3Prop, slot3Params, slot3Flow, slot3Dusting, slot3Scatter, 3);
                        EditorGUILayout.Space(2);
                        DrawMultiBiomeDynamicSlot(materialEditor, slot4Prop, slot4Params, slot4Flow, slot4Dusting, slot4Scatter, 4);
                        EditorGUI.indentLevel--;
                    }
                }

                EditorGUI.indentLevel--;
            }
            _ = SyncKeywords(material);
        }
    }
}
