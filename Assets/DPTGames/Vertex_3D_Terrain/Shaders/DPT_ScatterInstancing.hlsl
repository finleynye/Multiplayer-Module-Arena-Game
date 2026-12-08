#ifndef DPT_SCATTER_INSTANCING_INCLUDED
#define DPT_SCATTER_INSTANCING_INCLUDED

float4 _DPT_ScatterWindFade;
float4 _DPT_ScatterWindCamera;

float3 DPT_ScatterWindDirectionOS(float3 direction)
{
#if defined(UNITY_SPACE_TRANSFORMS_INCLUDED)
    return TransformWorldToObjectDir(direction, true);
#else
#if defined(UNITY_MATRIX_I_M)
    direction = mul((float3x3)UNITY_MATRIX_I_M, direction);
#endif
    return direction * rsqrt(max(1.175494351e-38, dot(direction, direction)));
#endif
}

void DPT_ScatterWind_float(float WindStrength, float3 WindDirection, float WindMask,
    float3 PositionWS, float Time, float WindEnabled, out float3 OffsetOS)
{
    OffsetOS = 0;
    [branch] if (WindEnabled < 0.5) return;
    float distanceFade = 1;
#if defined(UNITY_MATRIX_M) && !defined(SHADERGRAPH_PREVIEW)
    [branch] if (_DPT_ScatterWindFade.w > 0.5)
    {
        float3 root = mul(UNITY_MATRIX_M, float4(0, 0, 0, 1)).xyz;
        float3 delta = root - _DPT_ScatterWindCamera.xyz;
        float distanceSquared = dot(delta, delta);
        [branch] if (distanceSquared >= _DPT_ScatterWindFade.y * _DPT_ScatterWindFade.y) return;
        [branch] if (distanceSquared > _DPT_ScatterWindFade.x * _DPT_ScatterWindFade.x)
        {
            float fade = saturate((sqrt(distanceSquared) - _DPT_ScatterWindFade.x) * _DPT_ScatterWindFade.z);
            distanceFade = 1 - fade * fade * (3 - 2 * fade);
        }
    }
#endif
    float phase = dot(PositionWS, WindDirection) * 0.2;
    float firstTime = (WindStrength * 3.0) * Time;
    float firstWave = (WindStrength * sin(firstTime + phase)) * 0.25;
    float secondTime = (WindStrength * Time) * 2.0;
    float secondWave = 0.24 * sin(phase * 1.5 + secondTime);
    float combined = firstWave + secondWave;
    float3 directionOS = DPT_ScatterWindDirectionOS(WindDirection.xyz);
    OffsetOS = (combined * directionOS) * saturate(WindMask);
    [branch] if (distanceFade < 1) OffsetOS *= distanceFade;
}
void DPT_ScatterWind_half(half WindStrength, half3 WindDirection, half WindMask,
    half3 PositionWS, half Time, half WindEnabled, out half3 OffsetOS)
{
    float3 value;
    DPT_ScatterWind_float(WindStrength, WindDirection, WindMask, PositionWS, Time, WindEnabled, value);
    OffsetOS = value;
}

float _DPT_ScatterFadeEnabled;
float _DPT_ScatterFadeFromDensity;
float _DPT_ScatterFadeDensity;
float _DPT_ScatterFadeRange;
float4 _DPT_ScatterFadeCamera;
float4 _DPT_ScatterFadeDistances;
float2 _DPT_ScatterFadeBounds;
#if defined(UNITY_INSTANCING_BUFFER_START) && defined(UNITY_INSTANCING_BUFFER_END) && defined(UNITY_DEFINE_INSTANCED_PROP) && defined(UNITY_ACCESS_INSTANCED_PROP)
#define DPT_SCATTER_HAS_INSTANCING_MACROS
UNITY_INSTANCING_BUFFER_START(DPTScatterFade)
    UNITY_DEFINE_INSTANCED_PROP(float, _DPT_ScatterVisibility)
UNITY_INSTANCING_BUFFER_END(DPTScatterFade)
#else
float _DPT_ScatterVisibility;
#endif

#if defined(UNITY_PROCEDURAL_INSTANCING_ENABLED)
struct DPT_ScatterInstance
{
    float4 objectToSource0, objectToSource1, objectToSource2;
    float4 sourceToObject0, sourceToObject1, sourceToObject2;
    float4 sphere;
    float4 random;
};
StructuredBuffer<DPT_ScatterInstance> _DPT_ScatterInstances;
StructuredBuffer<uint> _DPT_ScatterVisible;
StructuredBuffer<float4> _DPT_ScatterPushes;
float _DPT_ScatterComputedInteraction, _DPT_ScatterFarInteraction, _DPT_ScatterPushStride;
float4x4 _DPT_ScatterSourceToWorld;
float4x4 _DPT_ScatterWorldToSource;
float4x4 _DPT_ScatterPreviousSourceToWorld;
float4x4 _DPT_ScatterPreviousWorldToSource;

void DPT_ScatterSetup()
{
    DPT_ScatterInstance instance = _DPT_ScatterInstances[_DPT_ScatterVisible[unity_InstanceID]];
    float4x4 objectToSource = float4x4(instance.objectToSource0, instance.objectToSource1, instance.objectToSource2, float4(0, 0, 0, 1));
    float4x4 sourceToObject = float4x4(instance.sourceToObject0, instance.sourceToObject1, instance.sourceToObject2, float4(0, 0, 0, 1));
    unity_ObjectToWorld = mul(_DPT_ScatterSourceToWorld, objectToSource);
    unity_WorldToObject = mul(sourceToObject, _DPT_ScatterWorldToSource);
    unity_MatrixPreviousM = mul(_DPT_ScatterPreviousSourceToWorld, objectToSource);
    unity_MatrixPreviousMI = mul(sourceToObject, _DPT_ScatterPreviousWorldToSource);
    unity_WorldTransformParams.w = determinant((float3x3)unity_ObjectToWorld) < 0 ? -1 : 1;
}
#else
void DPT_ScatterSetup() {}
#endif
float4 _DPT_ScatterInteraction;
int _DPT_ScatterInteractorCount;
float4 _DPT_ScatterInteractors[8];
float4 _DPT_ScatterInteractorSettings[8];
float DPT_GetScatterVisibility()
{
#if defined(UNITY_PROCEDURAL_INSTANCING_ENABLED)
    DPT_ScatterInstance instance = _DPT_ScatterInstances[_DPT_ScatterVisible[unity_InstanceID]];
    if (_DPT_ScatterFadeFromDensity > 0.5)
    {
       
        float3 centre = mul(_DPT_ScatterSourceToWorld, float4(instance.sphere.xyz, 1)).xyz;
        float radius = instance.sphere.w * _DPT_ScatterFadeBounds.x + max(0, _DPT_ScatterFadeBounds.y);
        float distance = max(0, length(centre - _DPT_ScatterFadeCamera.xyz) - radius);
        float lod = _DPT_ScatterFadeDistances.z <= 0.0001 ? step(_DPT_ScatterFadeDistances.y, distance) :
            smoothstep(_DPT_ScatterFadeDistances.y - _DPT_ScatterFadeDistances.z * 0.5,
                       _DPT_ScatterFadeDistances.y + _DPT_ScatterFadeDistances.z * 0.5, distance);
        float lodDensity = lerp(1, _DPT_ScatterFadeDistances.w, lod);
        float threshold = saturate(instance.random.x);
        float liveDensity = saturate(_DPT_ScatterFadeDensity);
        float density = liveDensity * lodDensity;
        if (threshold <= density)
            return 1.0;
        float fadeWidth = min(clamp(_DPT_ScatterFadeRange, 0.01, 1.0), min(liveDensity, 1.0 - liveDensity)) * lodDensity;
        return saturate((density + fadeWidth - threshold) / max(fadeWidth, 0.000001));
    }
    return instance.random.z;
#elif defined(DPT_SCATTER_HAS_INSTANCING_MACROS)
    return UNITY_ACCESS_INSTANCED_PROP(DPTScatterFade, _DPT_ScatterVisibility);
#else
    return _DPT_ScatterVisibility;
#endif
}

void DPT_ScatterVertex_float(float3 Position, out float3 OutPosition)
{
    OutPosition = Position;
    float fadeScale = 1.0;
#if !defined(SHADERGRAPH_PREVIEW)
    [branch] if (_DPT_ScatterFadeEnabled > 0.5)
    {
        float visibility = saturate(DPT_GetScatterVisibility());
        fadeScale = visibility * visibility * (3.0 - 2.0 * visibility);
        float fadeWidth = sqrt(fadeScale);
        OutPosition = float3(Position.x * fadeWidth,
                             Position.y * fadeScale,
                             Position.z * fadeWidth);
    }
#endif
#if defined(UNITY_MATRIX_M) && !defined(SHADERGRAPH_PREVIEW)
    if (_DPT_ScatterInteraction.x <= 0 || _DPT_ScatterInteractorCount <= 0) return;
    float height = saturate((Position.y - _DPT_ScatterInteraction.y) / max(_DPT_ScatterInteraction.z, 0.001));
    if (height <= 0) return;
    float3 push = 0;
#if defined(UNITY_PROCEDURAL_INSTANCING_ENABLED)
    [branch] if (_DPT_ScatterComputedInteraction > 0.5)
    {
        uint stride = (uint)_DPT_ScatterPushStride;
        uint index = _DPT_ScatterVisible[unity_InstanceID] * stride + (stride > 1 && _DPT_ScatterFarInteraction > 0.5 ? 1 : 0);
        push = _DPT_ScatterPushes[index].xyz;
    }
    else
#endif
    {
    float3 root = mul(UNITY_MATRIX_M, float4(0, _DPT_ScatterInteraction.y, 0, 1)).xyz;
    float3 up = normalize(mul((float3x3)UNITY_MATRIX_M, float3(0, 1, 0)));
    [loop] for (int i = 0; i < min(_DPT_ScatterInteractorCount, 8); i++)
    {
        float3 delta = root - _DPT_ScatterInteractors[i].xyz;
        float vertical = dot(delta, up);
        float3 lateral = delta - up * vertical;
        float distance = length(lateral);
        float radial = saturate(1 - distance / max(_DPT_ScatterInteractors[i].w, 0.01));
        float elevation = saturate(1 - abs(vertical) / max(_DPT_ScatterInteractorSettings[i].y, 0.01));
        float influence = radial * radial * (3 - 2 * radial) * elevation * elevation * (3 - 2 * elevation);
        float3 direction = lateral / max(distance, max(0.01, _DPT_ScatterInteractors[i].w * 0.1));
        push += direction * influence * saturate(_DPT_ScatterInteractorSettings[i].x);
    }
    push /= max(1, length(push));
    }
    float3 displacement = push * _DPT_ScatterInteraction.x * height * height;
    OutPosition += mul((float3x3)UNITY_MATRIX_I_M, displacement) * fadeScale;
#endif
}
void DPT_ScatterVertex_half(half3 Position, out half3 OutPosition)
{
    float3 value;
    DPT_ScatterVertex_float(Position, value);
    OutPosition = value;
}

#endif
