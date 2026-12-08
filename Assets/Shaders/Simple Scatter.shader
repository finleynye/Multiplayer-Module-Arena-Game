Shader "Terrain/Simple Scatter"
{
    Properties
    {
        _BaseColor("Tint", Color) = (1,1,1,1)
        _GrassColor("Grass Colour", Color) = (0.382,0.552,0.258,1)
        _Wind_Strength("Wind Strength", Range(0,1)) = 0.25
        _Wind_Direction("Wind Direction", Vector) = (1,0,0.4,0)
        [Toggle(_DPT_SCATTER_WIND)] _DPT_SCATTER_WIND("Wind", Float) = 1
        [HideInInspector] _DPT_ScatterIndirect("GPU Scatter", Float) = 1
        [HideInInspector] _DPT_ScatterFadeSupport("Distance Fade", Float) = 1
        [HideInInspector] _DPT_ScatterWindFadeSupport("Wind Fade", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Assets/DPTGames/Vertex_3D_Terrain/Shaders/DPT_ScatterInstancing.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _GrassColor;
            float4 _Wind_Direction;
            float _Wind_Strength;
        CBUFFER_END
        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            half4 color : COLOR;
            float4 scatter : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            half3 normalWS : TEXCOORD1;
            half3 color : TEXCOORD2;
            half fog : TEXCOORD3;
        };
        Varyings Vert(Attributes input)
        {
            UNITY_SETUP_INSTANCE_ID(input);
            Varyings output;
            float3 position;
            //keep the package's GPU placement and distance fade
            DPT_ScatterVertex_float(input.positionOS.xyz, position);
            #if defined(_DPT_SCATTER_WIND)
                float3 wind;
                DPT_ScatterWind_float(_Wind_Strength, _Wind_Direction.xyz,
                    saturate(input.positionOS.y * 2), TransformObjectToWorld(position),
                    _Time.y, input.scatter.y < -100.1 ? 1 : 0, wind);
                position += wind;
            #endif
            VertexPositionInputs vertex = GetVertexPositionInputs(position);
            output.positionCS = vertex.positionCS;
            output.positionWS = vertex.positionWS;
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            //fade from darker roots to the grass colour at the tips
            output.color = _GrassColor.rgb * _BaseColor.rgb * lerp(0.75, 1.0, saturate(input.positionOS.y * 2));
            output.fog = ComputeFogFactor(vertex.positionCS.z);
            return output;
        }
        half4 Frag(Varyings input) : SV_Target
        {
            //light the blades like the ground so the olive colour stays consistent
            half3 normal = half3(0,1,0);
            Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
            half diffuse = pow(saturate(dot(normal, sun.direction)), 1.5);
            half3 lighting = max(SampleSH(normal) * 0.4, 0.015) + sun.color * diffuse * sun.shadowAttenuation;
            return half4(MixFog(input.color * lighting, input.fog), 1);
        }
        half4 Depth(Varyings input) : SV_Target { return 0; }
        half4 Normals(Varyings input) : SV_Target
        {
            half3 normal = normalize(input.normalWS);
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = PackNormalOctQuadEncode(normal);
                return half4(PackFloat2To888(saturate(oct * 0.5 + 0.5)), 0);
            #else
                return half4(normal, 0);
            #endif
        }
        ENDHLSL
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma instancing_options procedural:DPT_ScatterSetup
            #pragma shader_feature_local _DPT_SCATTER_WIND
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Depth
            #pragma multi_compile_instancing
            #pragma instancing_options procedural:DPT_ScatterSetup
            #pragma shader_feature_local _DPT_SCATTER_WIND
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Normals
            #pragma multi_compile_instancing
            #pragma instancing_options procedural:DPT_ScatterSetup
            #pragma shader_feature_local _DPT_SCATTER_WIND
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            ENDHLSL
        }
    }
}
