Shader "Terrain/Simple Terrain"
{
    Properties
    {
        _Ground_Micro_Atlas("Biome Colour Atlas", 2D) = "white" {}
        _GrassTextureBlend("Grass Texture Blend", Range(0,1)) = 0.22
        _RockTextureBlend("Rock / Dirt Texture Blend", Range(0,1)) = 0.9
        _GrassDetailScale("Grass Detail Scale", Range(0.1,2)) = 0.65
        _RockNormalStrength("Rock / Dirt Normal Strength", Range(0,1)) = 0.3
        _DetailFadeStart("Texture Fade Start (metres)", Float) = 20
        _DetailFadeEnd("Texture Fade End (metres)", Float) = 65
        _NormalFadeStart("Normal Fade Start (metres)", Float) = 10
        _NormalFadeEnd("Normal Fade End (metres)", Float) = 30
        [HideInInspector] _Ground_Detail_Array("Biome Detail Textures", 2DArray) = "" {}
        _Detail_Tiling_Scale("Detail Tiling", Float) = 1
        _Total_Grounds_Count("Biome Count", Float) = 14
        _BaseColor("Tint", Color) = (1,1,1,1)
        _GrassColor("Grass Colour", Color) = (0.382,0.552,0.258,1)
        _GrassBrightness("Grass Brightness", Range(1,2)) = 1
        _BlendSoftness("Biome Blend Softness", Range(0,1)) = 0.65
        _MacroVariation("Broad Colour Variation", Range(0,.25)) = .1
        _AmbientStrength("Ambient Light Strength", Range(0,1)) = 0.4
        _AmbientFloor("Minimum Ambient Light", Range(0,0.2)) = 0.015
        _SunStrength("Sunlight Strength", Range(0,2)) = 1
        _SunContrast("Sunlight Direction Contrast", Range(1,3)) = 1.5
        [HideInInspector] _BaseMap("Base Map", 2D) = "white" {}
        [HideInInspector] _Cutoff("Cutoff", Float) = 0.5
        [HideInInspector] _Cull("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_Ground_Micro_Atlas); SAMPLER(sampler_Ground_Micro_Atlas);
            TEXTURE2D_ARRAY(_Ground_Detail_Array); SAMPLER(sampler_Ground_Detail_Array);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _GrassColor;
                float4 _BaseMap_ST;
                float _Total_Grounds_Count;
                float _Detail_Tiling_Scale;
                float _GrassBrightness;
                float _BlendSoftness;
                float _MacroVariation;
                float _AmbientStrength;
                float _AmbientFloor;
                float _SunStrength;
                float _SunContrast;
                float _GrassTextureBlend;
                float _RockTextureBlend;
                float _GrassDetailScale;
                float _RockNormalStrength;
                float _DetailFadeStart;
                float _DetailFadeEnd;
                float _NormalFadeStart;
                float _NormalFadeEnd;
                float _Cutoff;
                float _Cull;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float3 normalOS:NORMAL; float4 color:COLOR; float4 weights:TEXCOORD2; float2 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float3 positionWS:TEXCOORD0; half3 normalWS:TEXCOORD1; float3 ids:TEXCOORD2; half fog:TEXCOORD3; float3 weights:TEXCOORD4; float2 uv:TEXCOORD5; };
            half3 BiomeColour(float id)
            {
                id=clamp(id,0,_Total_Grounds_Count-1);
                float rows=max(_Total_Grounds_Count*4,4);
                float rampRow=(id*4+1.5)/rows;
                half3 colour=SAMPLE_TEXTURE2D_LOD(_Ground_Micro_Atlas,sampler_Ground_Micro_Atlas,float2(.5,rampRow),0).rgb;
                if(id<0.5)colour=_GrassColor.rgb*max(_GrassBrightness,1.0);
                return colour;
            }
            float2 RotateBiomeUV(float2 uv, uint rotation)
            {
                if(rotation==1u)return float2(-uv.y,uv.x);
                if(rotation==2u)return -uv;
                if(rotation==3u)return float2(uv.y,-uv.x);
                return uv;
            }
            // Decode the existing Vertex3D atlas. Detail B stores height for the
            // colour ramp; RG stores normals. Biome IDs are not array slices.
            half3 SampleBiome(float id, float2 uv, float2 uvDx, float2 uvDy,
                float detailFade, float normalFade, out half3 normalTS)
            {
                id=clamp(id,0,_Total_Grounds_Count-1);
                half3 solid=BiomeColour(id);
                normalTS=half3(0,0,1);
                bool grass=id<0.5;
                float blend=(grass?_GrassTextureBlend:_RockTextureBlend)*detailFade;
                [branch] if(blend<=0.001)return solid;
                float rows=max(_Total_Grounds_Count*4,4);
                float dataRow=(id*4+3.5)/rows;
                float4 sliceData=SAMPLE_TEXTURE2D_LOD(_Ground_Micro_Atlas,sampler_Ground_Micro_Atlas,float2(.1,dataRow),0);
                float4 paramsData=SAMPLE_TEXTURE2D_LOD(_Ground_Micro_Atlas,sampler_Ground_Micro_Atlas,float2(.9,dataRow),0);
                float4 flagsData=SAMPLE_TEXTURE2D_LOD(_Ground_Micro_Atlas,sampler_Ground_Micro_Atlas,float2(.625,dataRow),0);
                uint flags=(uint)round(saturate(flagsData.a)*255.0);
                flags=flagsData.a>.5?255u-flags:flags;
                uint rotation=flags&3u;
                float scale=exp2(paramsData.r*12-6)*max(_Detail_Tiling_Scale,.001)*(grass?_GrassDetailScale:1);
                float slice=round(sliceData.a*255);
                float4 detail=SAMPLE_TEXTURE2D_ARRAY_GRAD(_Ground_Detail_Array,sampler_Ground_Detail_Array,
                    RotateBiomeUV(uv*scale,rotation),slice,RotateBiomeUV(uvDx*scale,rotation),RotateBiomeUV(uvDy*scale,rotation));
                float rampRow=(id*4+1.5)/rows;
                half3 textured=SAMPLE_TEXTURE2D_LOD(_Ground_Micro_Atlas,sampler_Ground_Micro_Atlas,float2(saturate(detail.b),rampRow),0).rgb;
                if(grass)
                {
                    // Keep the authored grass colour while softening its texture contrast.
                    half3 midpoint=SAMPLE_TEXTURE2D_LOD(_Ground_Micro_Atlas,sampler_Ground_Micro_Atlas,float2(.5,rampRow),0).rgb;
                    textured=solid*clamp(textured/max(midpoint,half3(.03,.03,.03)),.35,2.0);
                }
                else if(normalFade>.001 && _RockNormalStrength>.001)
                {
                    float2 xy=RotateBiomeUV(detail.rg*2-1,(4u-rotation)&3u);
                    xy*=saturate(_RockNormalStrength*normalFade*flagsData.g*2);
                    normalTS=normalize(half3(xy,sqrt(saturate(1-dot(xy,xy)))));
                }
                return lerp(solid,textured,saturate(blend));
            }
            float PatchHash(float2 p)
            {
                float3 q=frac(float3(p.xyx)*.1031);
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            Varyings Vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position=GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS=position.positionCS;output.positionWS=position.positionWS;
                output.normalWS=TransformObjectToWorldNormal(input.normalOS);
                output.ids=input.color.rgb*255;
                float3 weights=max(float3(input.weights.x,input.weights.w,1-input.weights.x-input.weights.w),0);
                weights/=max(dot(weights,float3(1,1,1)),.0001);
                output.weights=weights;output.uv=input.uv;
                output.fog=ComputeFogFactor(output.positionCS.z);
                return output;
            }
            half4 Frag(Varyings input):SV_Target
            {
                float3 ids=round(input.ids);
                float3 weights=max(input.weights,0);
                if(ids.x==ids.y){weights.x+=weights.y;weights.y=0;}
                if(ids.x==ids.z){weights.x+=weights.z;weights.z=0;}
                if(ids.y==ids.z){weights.y+=weights.z;weights.z=0;}
                // Reshape the painted blend, without adding detail-texture lookups.
                // 0 gives a crisp boundary; 1 broadens the existing transition.
                float exponent=exp2(lerp(3.0,-2.0,saturate(_BlendSoftness)));
                weights=pow(weights,exponent);
                weights/=max(dot(weights,float3(1,1,1)),.0001);
                // Sort the two strongest painted biomes; solid regions sample once.
                if(weights.y>weights.x){float w=weights.x;weights.x=weights.y;weights.y=w;float id=ids.x;ids.x=ids.y;ids.y=id;}
                if(weights.z>weights.x){float w=weights.x;weights.x=weights.z;weights.z=w;float id=ids.x;ids.x=ids.z;ids.z=id;}
                if(weights.z>weights.y){weights.y=weights.z;ids.y=ids.z;}
                float distanceToCamera=distance(input.positionWS,_WorldSpaceCameraPos);
                float detailFade=1-smoothstep(_DetailFadeStart,max(_DetailFadeEnd,_DetailFadeStart+.01),distanceToCamera);
                float normalFade=(1-smoothstep(_NormalFadeStart,max(_NormalFadeEnd,_NormalFadeStart+.01),distanceToCamera))*detailFade;
                // Derivatives stay outside divergent biome/distance branches.
                float2 uvDx=ddx(input.uv),uvDy=ddy(input.uv);
                float3 positionDx=ddx(input.positionWS),positionDy=ddy(input.positionWS);
                half3 normalTS;
                half3 colour=SampleBiome(ids.x,input.uv,uvDx,uvDy,detailFade,normalFade,normalTS);
                [branch] if(weights.y>.02)
                {
                    half3 secondNormal;
                    half3 secondColour=SampleBiome(ids.y,input.uv,uvDx,uvDy,detailFade,normalFade,secondNormal);
                    float blend=weights.y/max(weights.x+weights.y,.0001);
                    colour=lerp(colour,secondColour,blend);
                    normalTS=normalize(lerp(normalTS,secondNormal,blend));
                }
                float2 cell=input.positionWS.xz*.19;
                float2 whole=floor(cell), blend=frac(cell);
                blend=blend*blend*(3-2*blend);
                float patch=lerp(lerp(PatchHash(whole),PatchHash(whole+float2(1,0)),blend.x),
                    lerp(PatchHash(whole+float2(0,1)),PatchHash(whole+1),blend.x),blend.y);
                colour*=lerp(1-_MacroVariation,1+_MacroVariation,patch);
                half3 normal=normalize(input.normalWS);
                [branch] if(normalFade>.001 && _RockNormalStrength>.001 && dot(normalTS.xy,normalTS.xy)>.000001)
                {
                    float3 pDy=cross(positionDy,normal),pDx=cross(normal,positionDx);
                    float3 tangent=pDy*uvDx.x+pDx*uvDy.x;
                    float3 bitangent=pDy*uvDx.y+pDx*uvDy.y;
                    float invScale=rsqrt(max(max(dot(tangent,tangent),dot(bitangent,bitangent)),1e-12));
                    normal=normalize((tangent*normalTS.x+bitangent*normalTS.y)*invScale+normal*normalTS.z);
                }
                Light light=GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half diffuse=pow(saturate(dot(normal,light.direction)),_SunContrast);
                AmbientOcclusionFactor ao=GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(input.positionCS));
                // Ambient is fill, rather than a brightness floor that washes out
                // the sun. Use the renderer's AO to ground nearby intersections.
                half3 ambient=max(SampleSH(normal)*_AmbientStrength,_AmbientFloor.xxx);
                half3 lighting=ambient*ao.indirectAmbientOcclusion
                    +light.color*diffuse*light.shadowAttenuation*light.distanceAttenuation*_SunStrength*ao.directAmbientOcclusion;
                return half4(MixFog(colour*_BaseColor.rgb*lighting,input.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Simple Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Simple Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Simple Lit/DepthNormals"
    }
}
