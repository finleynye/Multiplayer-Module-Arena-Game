Shader "Blort/Hoodie"
{
    Properties
    {
        [Header(Fabric)]
        _Body ("Body", Color) = (1,1,1,1)
        _Sleeves ("Sleeves", Color) = (1,1,1,1)
        _Hood ("Hood", Color) = (1,1,1,1)
        _Cuffs ("Cuffs", Color) = (1,1,1,1)
        _Hem ("Waistband", Color) = (1,1,1,1)
        _Cord ("Drawstrings", Color) = (1,1,1,1)
        _Pocket ("Pocket", Color) = (1,1,1,1)
        _Lining ("Inner hood", Color) = (1,1,1,1)
        _Shoulder ("Upper sleeves", Color) = (1,1,1,1)
        _Smoothness ("Smoothness", Range(0,1)) = 0.2
        [Header(Design)]
        [NoScaleOffset] _Panels ("Panels (R) and stripe (G)", 2D) = "black" {}
        _PanelColor ("Panel", Color) = (1,1,1,1)
        _StripeColor ("Stripe", Color) = (1,1,1,1)
        [NoScaleOffset] _Artwork ("Artwork with transparent background", 2D) = "black" {}
        _PrintStrength ("Artwork opacity", Range(0,1)) = 0
        [Header(Shared masks)]
        [NoScaleOffset] _Regions ("Sleeves Hood Cuffs Cords", 2D) = "black" {}
        [NoScaleOffset] _Details ("Pocket Lining Hem Shoulder", 2D) = "black" {}
        [NoScaleOffset] _Overlay ("Heavy Light Dasher Dasher edge", 2D) = "black" {}
        _ClassStrength ("Class contrast", Range(0,1)) = 1
        [HideInInspector] _ClassWeights ("Class weights", Vector) = (0,0,0,0)
        [HideInInspector] _Tint ("Lobby tint", Vector) = (0.5,0.5,0.5,1)
        [HideInInspector] _BaseMap ("Base", 2D) = "white" {}
        [HideInInspector] _BaseColor ("Base colour", Color) = (1,1,1,1)
        [HideInInspector] _Cull ("Cull", Float) = 0
        [HideInInspector] _ZWrite ("Depth", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        Pass
        {
            Name "Fabric"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LitPassVertex
            #pragma fragment LitPassFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"

            TEXTURE2D(_Regions); SAMPLER(sampler_Regions);
            TEXTURE2D(_Details);
            TEXTURE2D(_Panels);
            TEXTURE2D(_Overlay);
            TEXTURE2D(_Artwork);
            half4 _Body, _Sleeves, _Hood, _Cuffs, _Cord, _Pocket, _Hem, _Shoulder, _Lining;
            half4 _PanelColor, _StripeColor, _Tint, _ClassWeights;
            half _ClassStrength, _PrintStrength;

            void HoodieSurface(float2 uv, out SurfaceData surface)
            {
                surface = (SurfaceData)0;
                half4 regions = SAMPLE_TEXTURE2D(_Regions, sampler_Regions, uv);
                half4 details = SAMPLE_TEXTURE2D(_Details, sampler_Regions, uv);
                half4 panels = SAMPLE_TEXTURE2D(_Panels, sampler_Regions, uv);
                half4 overlay = SAMPLE_TEXTURE2D(_Overlay, sampler_Regions, uv);

                half3 fabric = lerp(_Body.rgb, _Sleeves.rgb, regions.r);
                fabric = lerp(fabric, _Shoulder.rgb, details.a);
                fabric = lerp(fabric, _Hood.rgb, regions.g);
                fabric = lerp(fabric, _Cuffs.rgb, regions.b);
                fabric = lerp(fabric, _Hem.rgb, details.b);
                fabric = lerp(fabric, _Pocket.rgb, details.r);
                fabric = lerp(fabric, _PanelColor.rgb, panels.r);
                fabric = lerp(fabric, _StripeColor.rgb, panels.g);
                //keep the preset at the midpoint and allow each channel to reach black or white
                fabric *= saturate(_Tint.rgb * 2);
                fabric = lerp(fabric, half3(1,1,1), saturate(_Tint.rgb * 2 - 1));
                fabric = lerp(fabric, _Lining.rgb, details.g);
                fabric = lerp(fabric, _Cord.rgb, regions.a);

                half4 marks = overlay * _ClassWeights * _ClassStrength;
                fabric *= 1 - 0.65h * marks.r - 0.6h * marks.a;
                fabric = lerp(fabric, half3(1,1,1), 0.28h * marks.g + 0.55h * marks.b);
                half4 printColour = SAMPLE_TEXTURE2D(_Artwork, sampler_Regions, uv);
                surface.albedo = lerp(fabric, printColour.rgb, printColour.a * _PrintStrength);
                surface.normalTS = half3(0,0,1);
                surface.smoothness = _Smoothness;
                surface.occlusion = 1;
                surface.alpha = 1;
            }
            #define InitializeStandardLitSurfaceData HoodieSurface
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
        UsePass "Universal Render Pipeline/Lit/MotionVectors"
    }
}
