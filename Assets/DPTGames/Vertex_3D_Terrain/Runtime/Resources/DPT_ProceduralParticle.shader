Shader "DPT/Procedural Particles"
{
    Properties
    {
        _Shape ("Shape", Float) = 0
        [HideInInspector] _FootprintMode ("Footprint", Float) = 0
        [HideInInspector] _DepthOffset ("Depth Offset", Float) = 0
        [HideInInspector] _FootprintColor ("Footprint Colour", Color) = (0.12,0.09,0.06,0.6)
        [HideInInspector] _FootprintData ("Footprint Shape", Vector) = (0,0,0,0)
        [HideInInspector] _FootprintTime ("Footprint Time", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset [_DepthOffset], [_DepthOffset]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #define _SURFACE_TYPE_TRANSPARENT 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Shape;
                float _FootprintMode;
                float _DepthOffset;
                float _FootprintTime;
            CBUFFER_END
            UNITY_INSTANCING_BUFFER_START(Footprints)
                UNITY_DEFINE_INSTANCED_PROP(float4, _FootprintColor)
                UNITY_DEFINE_INSTANCED_PROP(float4, _FootprintData)
            UNITY_INSTANCING_BUFFER_END(Footprints)
            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                half fog : TEXCOORD1;
                float3 positionWS : TEXCOORD2;
                half3 normalWS : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(float3(0, 0, 1));
                output.color = input.color; output.uv = input.uv;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }
            float FoamHash(float2 p)
            {
                return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
            }
            float FoamNoise(float2 p)
            {
                float2 cell = floor(p), offset = frac(p);
                offset = offset * offset * (3 - 2 * offset);
                return lerp(lerp(FoamHash(cell), FoamHash(cell + float2(1, 0)), offset.x),
                    lerp(FoamHash(cell + float2(0, 1)), FoamHash(cell + 1), offset.x), offset.y);
            }
            float FootprintEllipse(float2 p, float2 centre, float2 radius)
            { return (length((p - centre) / radius) - 1) * min(radius.x, radius.y); }
            float FootprintShoe(float2 p)
            {
                float width = lerp(.5, .72, smoothstep(-.63, .1, p.y));
                float centre = .03 * smoothstep(-.63, .35, p.y);
                float cap = max((p.y - .35) / .58, (-.63 - p.y) / .3);
                p.x += .12 * exp2(-18 * (p.y + .22) * (p.y + .22)) * smoothstep(-.1, .5, p.x);
                return (length(float2((p.x - centre) / width, max(0, cap))) - 1) * .3;
            }
            float FootprintBareFoot(float2 p)
            {
                float sole = min(FootprintEllipse(p, float2(-.08, .13), float2(.58, .48)), FootprintEllipse(p, float2(-.14, -.34), float2(.36, .47)));
                sole = min(sole, FootprintEllipse(p, float2(-.09, -.7), float2(.38, .24)));
                sole = max(sole, -FootprintEllipse(p, float2(.48, -.28), float2(.37, .33)));
                sole = min(sole, FootprintEllipse(p, float2(-.4, .76), float2(.2, .21)));
                sole = min(sole, FootprintEllipse(p, float2(-.04, .83), float2(.13, .16)));
                sole = min(sole, FootprintEllipse(p, float2(.23, .78), float2(.12, .15)));
                sole = min(sole, FootprintEllipse(p, float2(.46, .65), float2(.1, .13)));
                return min(sole, FootprintEllipse(p, float2(.64, .49), float2(.085, .11)));
            }
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 p = input.uv * 2 - 1;
                if (_FootprintMode > .5)
                {
                    half4 footprintColor = UNITY_ACCESS_INSTANCED_PROP(Footprints, _FootprintColor);
                    float4 data = UNITY_ACCESS_INSTANCED_PROP(Footprints, _FootprintData);
                    float fade = min(data.w, data.z);
                    if (fade > 0) footprintColor.a *= saturate((data.y + data.z - _FootprintTime) / fade);
                    float distance = data.x > .5 ? FootprintBareFoot(p) : FootprintShoe(p);
                    float edge = max(fwidth(distance), .001);
                    float coverage = 1 - smoothstep(-edge, edge, distance);
                    footprintColor.a *= coverage;
                    half3 normalWS = normalize(input.normalWS);
                    Light mainLight = GetMainLight(TransformWorldToShadowCoord(input.positionWS), input.positionWS, half4(1, 1, 1, 1));
                    half3 lighting = SampleSH(normalWS) + mainLight.color * saturate(dot(normalWS, mainLight.direction))
                        * mainLight.distanceAttenuation * mainLight.shadowAttenuation;
                    footprintColor.rgb = MixFog(footprintColor.rgb * lighting, input.fog);
                    return footprintColor;
                }
                float r = dot(p, p);
                float alpha = saturate(1 - r);
                half4 color = input.color;
                if (_Shape > .5 && _Shape < 1.5)
                    alpha = 1 - smoothstep(.65, 1, abs(p.x) + p.y * p.y);
                else if (_Shape > 1.5 && _Shape < 2.5)
                {
                    alpha = 1 - smoothstep(.2, 1, r);
                    float2 glintPosition = p + float2(.3, -.3);
                    float glint = pow(saturate(1 - dot(glintPosition, glintPosition) * 5), 4);
                    color.rgb *= .65 + glint * .85;
                }
                else if (_Shape > 2.5 && _Shape < 3.5) alpha = alpha * alpha * alpha;
                else if (_Shape > 3.5 && _Shape < 4.5)
                {
                    float radius = length(p);
                    float wave = .012 * sin(p.x * 15 + p.y * 9);
                    alpha = (1 - smoothstep(.025, .08, abs(radius - .78 - wave)))
                        + .3 * (1 - smoothstep(.018, .055, abs(radius - .55 + wave)));
                }
                else if (_Shape > 4.5 && _Shape < 5.5)
                {
                    float foam = .65 * FoamNoise(p * 5.5 + 4.2) + .35 * FoamNoise(p * 13.7 - 2.8);
                    float flecks = smoothstep(.38, .67, foam);
                    alpha = flecks * (1 - smoothstep(.3, 1, r));
                    color.rgb *= .82 + .18 * foam;
                }
                else if (_Shape > 5.5)
                {
                    float cloud = .7 + .17 * sin(p.x * 7 + sin(p.y * 6)) + .13 * sin(p.y * 10 - p.x * 4);
                    alpha = saturate(1 - r) * saturate(1 - r) * cloud;
                }
                else alpha *= alpha;
                color.a *= alpha;
                color.rgb = MixFog(color.rgb, input.fog);
                return color;
            }
            ENDHLSL
        }
    }
}
