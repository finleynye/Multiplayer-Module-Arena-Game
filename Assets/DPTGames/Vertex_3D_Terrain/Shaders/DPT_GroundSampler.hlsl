#ifndef DPT_GROUND_SAMPLER_INCLUDED
#define DPT_GROUND_SAMPLER_INCLUDED
#include "DPT_ScatterInstancing.hlsl"
#ifndef DPT_FLOW_MAX_STRETCH
#define DPT_FLOW_MAX_STRETCH 6.0 
#endif
#ifndef DPT_FLOW_WATERFALL_SPEED
#define DPT_FLOW_WATERFALL_SPEED 2.5 
#endif
#ifndef DPT_FLOW_FALL_DIR
#define DPT_FLOW_FALL_DIR 1.0 
#endif
struct DPT_SeamFrame
{
    float3 normal;
    float3 tangent;
    float3 bitangent;
    float3 worldDx;
    float3 worldDy;
    float2 uvDx;
    float2 uvDy;
};

float3 DPT_SeamProjectionWeights(float3 smoothNormal, float3 worldDx, float3 worldDy)
{
    float3 weights = abs(smoothNormal);
    weights /= max(weights.x + weights.y + weights.z, 0.00001);
    weights = max(weights - 0.02, 0.0);
    float3 area = abs(cross(worldDx, worldDy));
    float largestArea = max(area.x, max(area.y, area.z));
    if (largestArea > 0.0)
    {
        float3 validProjection = saturate((area / largestArea) * 10.0);
        weights *= validProjection;
        if (weights.x + weights.y + weights.z < 0.00001)
            weights = area / largestArea;
    }
    return weights / max(weights.x + weights.y + weights.z, 0.00001);
}

float3 DPT_SeamNormalToTangent(float3 worldNormal, DPT_SeamFrame frame)
{
    float3 t = cross(frame.bitangent, frame.normal);
    float3 b = cross(frame.normal, frame.tangent);
    float3 n = cross(frame.tangent, frame.bitangent);
    float determinant = dot(frame.tangent, t);
    if (abs(determinant) < 0.00001)
        return float3(0, 0, 1);
    return normalize(float3(dot(worldNormal, t), dot(worldNormal, b), dot(worldNormal, n)) / determinant);
}

float3 DPT_SeamNormalGradient(float2 packedNormal, float3 u, float3 v)
{
    float2 xy = packedNormal * 2.0 - 1.0;
    float z = sqrt(max(0.0, 1.0 - dot(xy, xy)));
    return (xy.x * u + xy.y * v) / max(z, 0.1);
}

struct DPT_GroundLayerSample
{
    float3 albedo;
    float3 normal;
    float ao;
    float metallic;
    float smoothness;
    float emissiveMask;
    float3 emissiveTint;
    float height;
    float2 parallaxOffset;
};

float DPT_FastWorldHash(float2 worldUV)
{
    float2 p = frac(worldUV * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

struct DPT_BiomeFlow
{
    float2 offset0;
    float2 offset1;
    float weight;
    float enabled;
    float parallaxMod;
    float2 wallTangent;
    float2 wallTangentDx;
    float2 wallTangentDy;
    float fall0;
    float fall1;
    float waterfallEnabled;
    float2 lakeDirection;
};
bool DPT_SlotContainsBiome(float3 slot, uint targetBiomeID)
{
    uint count = (uint) clamp(round(slot.x), 0.0, 3.0);
    uint packed = (uint) round(slot.y);

    [unroll]
    for (uint i = 0u; i < 3u; i++)
    {
        if (i >= count)
            break;

        uint biomeID = (packed >> (i * 8u)) & 0xFFu;

        if (biomeID == targetBiomeID)
            return true;
    }

    return false;
}
DPT_BiomeFlow DPT_CalculateBiomeFlow(
    float4 flow,
    float time,
    float3 worldNormal,
    float waterfallEnabled,
    float3 normalDx = float3(0, 0, 0),
    float3 normalDy = float3(0, 0, 0))
{
    DPT_BiomeFlow o = (DPT_BiomeFlow) 0;
    o.offset0 = float2(0.0, 0.0);
    o.offset1 = float2(0.0, 0.0);
    o.weight = 0.0;
    o.enabled = 0.0;
    o.parallaxMod = 1.0;
    o.wallTangent = float2(1.0, 0.0);
    o.wallTangentDx = float2(0.0, 0.0);
    o.wallTangentDy = float2(0.0, 0.0);
    o.fall0 = 0.0;
    o.fall1 = 0.0;
    o.waterfallEnabled = 0.0;
    o.lakeDirection = float2(0.0, 0.0);

    if (flow.w <= 0.5 || (flow.w <= 2.5 && abs(flow.z) <= 0.0001))
        return o;

    float2 downhill = -worldNormal.xz;
    float slopeLen = length(downhill);
    float dirLen = length(flow.xy);
    float2 defaultDir = (dirLen > 0.0001) ? (flow.xy / dirLen) : float2(0.0, 0.0);
    float forwardAlignment = (slopeLen > 0.001 && dirLen > 0.0001) ? dot(downhill / slopeLen, defaultDir) : 0.0;
    float slopeSensitivity = 1.0;
    float slopeAmount = saturate(slopeLen * slopeSensitivity);

    float slopeWeight =
    (dirLen > 0.0001)
    ? smoothstep(0.0, 0.5, forwardAlignment)
      * slopeAmount
    : 1.0;

    float2 slopeDir = (slopeLen > 0.001) ? (downhill / slopeLen) : defaultDir;
    float2 blendedFlowDir = lerp(defaultDir, slopeDir, slopeWeight);
    float blendedFlowLen = length(blendedFlowDir);
    float2 flowDir = (blendedFlowLen > 0.0001)
        ? (blendedFlowDir / blendedFlowLen)
        : float2(1.0, 0.0);
    float speed = flow.z * 0.35;
    float cycleTime = time * abs(speed);
    float2 dir = flowDir * sign(speed);

    if (flow.w > 2.5)
    {
        float2 lakeDir = dirLen > 0.0001 ? defaultDir : float2(1.0, 0.0);
        float2 lakeSide = float2(-lakeDir.y, lakeDir.x);
        float phase = time * speed * 6.2831853;
        o.offset0 = lakeDir * (sin(phase) * 0.025)
                  + lakeSide * (cos(phase * 0.83) * 0.012);
        o.offset1 = float2(0.137, 0.193)
                  + lakeSide * (sin(phase * 1.31 + 1.7) * 0.022)
                  + lakeDir * (cos(phase * 0.71 + 0.6) * 0.010);
        o.weight = 0.5;
        o.lakeDirection = lakeDir;
        o.enabled = 1.0;
        return o;
    }
    else if (flow.w > 1.5)
    {
        float speedMag = abs(flow.z);
        float amplitude = lerp(0.18, 1.0, speedMag * speedMag);
        float t = frac(cycleTime);
        float wave = sin(t * 6.2831853 - 1.5707963) * 0.5 + 0.5;
        wave = smoothstep(0.0, 1.0, wave);
        float surge = (wave * 2.0 - 1.0) * amplitude;
        o.parallaxMod = lerp(0.4, 1.8, wave);

        float2 sideDir = float2(-dir.y, dir.x);
        float sideSwell = sin(t * 6.2831853) * (0.02 * speedMag);

        float2 mainDisplacement = dir * surge + sideDir * sideSwell;
        o.offset0 = mainDisplacement;
        o.offset1 = mainDisplacement + dir * 0.08;
        o.weight = 0.5;
        o.fall0 = surge;
        o.fall1 = surge + 0.08;
    }
    else
    {
        float progress0 = frac(cycleTime);
        float progress1 = frac(cycleTime + 0.5);

        o.offset0 = dir * progress0;
        o.offset1 = dir * progress1;
        o.fall0 = progress0 * sign(speed);
        o.fall1 = progress1 * sign(speed);

        float rawWeight = abs(2.0 * progress0 - 1.0);
        o.weight = smoothstep(0.0, 1.0, rawWeight);
        o.parallaxMod = 1.0;
    }
    o.waterfallEnabled = waterfallEnabled > 0.5 ? 1.0 : 0.0;

    if (o.waterfallEnabled > 0.5)
    {
        float2 stableFlowDir =
            (dirLen > 0.0001)
                ? defaultDir
                : ((slopeLen > 0.001)
                    ? (downhill / slopeLen)
                    : float2(1.0, 0.0));

        o.wallTangent =
            float2(
                -stableFlowDir.y,
                stableFlowDir.x);
        if (dirLen <= 0.0001 && slopeLen > 0.001)
        {
            float2 dirDx = (-normalDx.xz - stableFlowDir * dot(stableFlowDir, -normalDx.xz)) / slopeLen;
            float2 dirDy = (-normalDy.xz - stableFlowDir * dot(stableFlowDir, -normalDy.xz)) / slopeLen;
            o.wallTangentDx = float2(-dirDx.y, dirDx.x);
            o.wallTangentDy = float2(-dirDy.y, dirDy.x);
        }
    }

    o.enabled = 1.0;
    return o;
}
DPT_BiomeFlow DPT_GetDynamicBiomeFlow(
    uint targetBiomeID,
    float enableMaster,
    float4 slot1, float4 flow1,
    float4 slot2, float4 flow2,
    float4 slot3, float4 flow3,
    float4 slot4, float4 flow4,
    float time,
    float3 worldNormal,
    float3 normalDx = float3(0, 0, 0),
    float3 normalDy = float3(0, 0, 0))
{
    DPT_BiomeFlow flowData = (DPT_BiomeFlow) 0;
    flowData.offset0 = float2(0.0, 0.0);
    flowData.offset1 = float2(0.0, 0.0);
    flowData.weight = 0.0;
    flowData.enabled = 0.0;
    flowData.parallaxMod = 1.0;
    flowData.wallTangent = float2(1.0, 0.0);
    flowData.wallTangentDx = float2(0.0, 0.0);
    flowData.wallTangentDy = float2(0.0, 0.0);
    flowData.fall0 = 0.0;
    flowData.fall1 = 0.0;
    flowData.waterfallEnabled = 0.0;
    flowData.lakeDirection = float2(0.0, 0.0);

    if (enableMaster <= 0.5)
        return flowData;
    float4 selectedFlow = 0.0;
    float selectedWaterfall = 0.0;
    if (DPT_SlotContainsBiome(slot1.xyz, targetBiomeID) && flow1.w > 0.5)
    {
        selectedFlow = flow1;
        selectedWaterfall = slot1.w;
    }
    else if (DPT_SlotContainsBiome(slot2.xyz, targetBiomeID) && flow2.w > 0.5)
    {
        selectedFlow = flow2;
        selectedWaterfall = slot2.w;
    }
    else if (DPT_SlotContainsBiome(slot3.xyz, targetBiomeID) && flow3.w > 0.5)
    {
        selectedFlow = flow3;
        selectedWaterfall = slot3.w;
    }
    else if (DPT_SlotContainsBiome(slot4.xyz, targetBiomeID) && flow4.w > 0.5)
    {
        selectedFlow = flow4;
        selectedWaterfall = slot4.w;
    }
    else
        return flowData;

    return DPT_CalculateBiomeFlow(selectedFlow, time, worldNormal, selectedWaterfall, normalDx, normalDy);
}
float DPT_SmoothNoise(float2 st)
{
    float2 i = floor(st);
    float2 f = frac(st);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = DPT_FastWorldHash(i);
    float b = DPT_FastWorldHash(i + float2(1.0, 0.0));
    float c = DPT_FastWorldHash(i + float2(0.0, 1.0));
    float d = DPT_FastWorldHash(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}
float2 DPT_AntiTilingPatchWarp(float2 p)
{
    float2 phaseA = float2(
        p.y * 0.37 + 0.17,
        p.x * 0.41 + 0.63);

    float2 phaseB = float2(
        p.x * 0.13 + p.y * 0.23 + 0.31,
        p.x * 0.19 - p.y * 0.11 + 0.79);

    float2 triA = 1.0 - 4.0 * abs(frac(phaseA) - 0.5);
    float2 triB = 1.0 - 4.0 * abs(frac(phaseB) - 0.5);

    return (triA + triB * 0.45) * 0.22;
}
float2 DPT_AntiTilingTransformUV(float2 uv, uint transformIndex)
{
    if (transformIndex == 0u)
        return float2(1.0 - uv.y, uv.x);
    if (transformIndex == 1u)
        return float2(1.0 - uv.x, 1.0 - uv.y);
    if (transformIndex == 2u)
        return float2(1.0 - uv.x, uv.y);
    return float2(uv.x, 1.0 - uv.y);
}

float2 DPT_AntiTilingTransformVector(float2 v, uint transformIndex)
{
    if (transformIndex == 0u)
        return float2(-v.y, v.x);
    if (transformIndex == 1u)
        return -v;
    if (transformIndex == 2u)
        return float2(-v.x, v.y);
    return float2(v.x, -v.y);
}

float2 DPT_AntiTilingNormalToBase(float2 packedNormal, uint transformIndex)
{
    float2 n = packedNormal * 2.0 - 1.0;
    if (transformIndex == 0u)
        n = float2(n.y, -n.x);
    else if (transformIndex == 1u)
        n = -n;
    else if (transformIndex == 2u)
        n = float2(-n.x, n.y);
    else
        n = float2(n.x, -n.y);

    return n * 0.5 + 0.5;
}
float2 DPT_RotateBiomeVector(float2 v, uint quarterTurns)
{
    if (quarterTurns == 1u)
        return float2(-v.y, v.x);
    if (quarterTurns == 2u)
        return -v;
    if (quarterTurns == 3u)
        return float2(v.y, -v.x);
    return v;
}

float2 DPT_BiomeNormalToBase(float2 packedNormal, uint quarterTurns)
{
    float2 n = packedNormal * 2.0 - 1.0;
    n = DPT_RotateBiomeVector(n, (4u - quarterTurns) & 3u);
    return n * 0.5 + 0.5;
}

float DPT_RemapParallaxHeight(float rawH, float parallaxDepthScale)
{
    if (parallaxDepthScale <= 0.0001)
        return 1.0;
    return (rawH > 0.5) ? (0.5 + ((rawH - 0.5) / (1.0 + (rawH - 0.5) * 3.5)) * 2.75) : rawH;
}

float2 DPT_CalculateParallaxUV(float2 uvScaled, float3 viewDirTangent, float parallaxHeightScale, float parallaxDepthScale, float slice, UnityTexture2DArray DetailArray, UnitySamplerState Sampler_DetailArray, float2 uvDx = float2(0, 0), float2 uvDy = float2(0, 0))
{
    if (parallaxHeightScale <= 0.0001 || parallaxDepthScale <= 0.0001)
        return uvScaled;

    float trueZ = abs(viewDirTangent.z);
    float grazingFade = smoothstep(0.08, 0.45, trueZ);
    float viewAngle = max(trueZ, 0.35);
    float effectiveScale = parallaxHeightScale * grazingFade;
    if (effectiveScale <= 0.0001)
        return uvScaled;
    uint textureWidth, textureHeight, textureLayers, textureMipCount;
    DetailArray.tex.GetDimensions(0u, textureWidth, textureHeight, textureLayers, textureMipCount);
    float2 textureSize = float2(textureWidth, textureHeight);
    float2 texelDx = uvDx * textureSize;
    float2 texelDy = uvDy * textureSize;
    float footprintSq = max(dot(texelDx, texelDx), dot(texelDy, texelDy));
    float searchLOD = clamp(0.5 * log2(max(footprintSq, 1.0)),
        0.0, (float) max(textureMipCount, 1u) - 1.0);

    float minSteps = 4.0;
    float maxSteps = 8.0;
    int numSteps = (int) round(lerp(maxSteps, minSteps, saturate(viewAngle)));
    float stepSize = 1.0 / numSteps;
    float2 deltaUV = (-viewDirTangent.xy / viewAngle) * effectiveScale / numSteps;
    float currentLayerDepth = 0.0;
    float2 currentUV = uvScaled;
    float rawH = DetailArray.SampleLevel(Sampler_DetailArray, float3(currentUV, slice), searchLOD).b;
    float currentHeight = DPT_RemapParallaxHeight(rawH, parallaxDepthScale);

    float2 previousUV = currentUV;
    float previousLayerDepth = currentLayerDepth;
    float previousSurfaceDepth = 1.0 - currentHeight;

    [loop]
    for (int i = 0; i < 10; i++)
    {
        if (i >= numSteps || currentLayerDepth >= (1.0 - currentHeight))
            break;

        previousUV = currentUV;
        previousLayerDepth = currentLayerDepth;
        previousSurfaceDepth = 1.0 - currentHeight;

        currentUV += deltaUV;
        currentLayerDepth += stepSize;
        rawH = DetailArray.SampleLevel(Sampler_DetailArray, float3(currentUV, slice), searchLOD).b;
        currentHeight = DPT_RemapParallaxHeight(rawH, parallaxDepthScale);
    }

    float currentSurfaceDepth = 1.0 - currentHeight;
    if (previousSurfaceDepth >= previousLayerDepth &&
        currentSurfaceDepth <= currentLayerDepth &&
        currentLayerDepth > previousLayerDepth)
    {
        [unroll]
        for (int refinement = 0; refinement < 2; refinement++)
        {
            float2 midUV = (previousUV + currentUV) * 0.5;
            float midLayerDepth = (previousLayerDepth + currentLayerDepth) * 0.5;
            float midRawHeight = DetailArray.SampleLevel(
                Sampler_DetailArray, float3(midUV, slice), searchLOD).b;
            float midSurfaceDepth = 1.0 - DPT_RemapParallaxHeight(midRawHeight, parallaxDepthScale);
            if (midSurfaceDepth > midLayerDepth)
            {
                previousUV = midUV;
                previousLayerDepth = midLayerDepth;
                previousSurfaceDepth = midSurfaceDepth;
            }
            else
            {
                currentUV = midUV;
                currentLayerDepth = midLayerDepth;
                currentSurfaceDepth = midSurfaceDepth;
            }
        }
    }

    float beforeDiff = previousSurfaceDepth - previousLayerDepth;
    float afterDiff = currentSurfaceDepth - currentLayerDepth;
    float denom = beforeDiff - afterDiff;
    float crossing = abs(denom) > 0.00001 ? saturate(beforeDiff / denom) : 1.0;

    return lerp(previousUV, currentUV, crossing);
}
float4 DPT_SampleFlowProjection(
    float2 uvBase,
    float2 dx,
    float2 dy,
    float2 off0,
    float2 off1,
    float crossfade,
    float2 wavePos,
    float parallaxScale,
    float depthScale,
    float rotBlendWeight,
    uint antiTilingTransform,
    float3 viewDirTangent,
    float slice,
    UnityTexture2DArray DetailArray,
    UnitySamplerState Sampler_DetailArray,
    uint biomeRotation = 0u,
    float2 lakeDirection = float2(0.0, 0.0))
{
    float2 uv0 = uvBase + off0;
    float2 uv1 = uvBase + off1;

    float2 flowDelta = off1 - off0;
    float flowDeltaLen = length(flowDelta);
    float2 waveDir = (flowDeltaLen > 0.0001) ? (flowDelta / flowDeltaLen) : float2(1.0, 0.0);
    bool lake = dot(lakeDirection, lakeDirection) > 0.5;
    if (lake)
        waveDir = lakeDirection;

    float spatialPhase = dot(wavePos, waveDir) * 2.0;
    float temporalPhase = dot(off0, waveDir) * 36.0;
    float wave = sin(spatialPhase + temporalPhase);
    float noise = DPT_SmoothNoise(wavePos * 0.5);
    wave += (noise - 0.5) * 0.15;

    float2 sideDir = float2(-waveDir.y, waveDir.x);
    float2 waveOffset = waveDir * wave * 0.009 + sideDir * wave * 0.0035;
    uv0 += waveOffset;
    if (lake)
    {
        float secondWave = sin(dot(wavePos, sideDir) * 2.7 + dot(off1, sideDir) * 43.0);
        uv1 += sideDir * secondWave * 0.009 - waveDir * secondWave * 0.0035;
    }
    else
        uv1 += waveOffset;
    uv0 = DPT_RotateBiomeVector(uv0, biomeRotation);
    uv1 = DPT_RotateBiomeVector(uv1, biomeRotation);
    uvBase = DPT_RotateBiomeVector(uvBase, biomeRotation);
    off0 = DPT_RotateBiomeVector(off0, biomeRotation);
    off1 = DPT_RotateBiomeVector(off1, biomeRotation);
    dx = DPT_RotateBiomeVector(dx, biomeRotation);
    dy = DPT_RotateBiomeVector(dy, biomeRotation);
    viewDirTangent.xy = DPT_RotateBiomeVector(viewDirTangent.xy, biomeRotation);

    if (parallaxScale > 0.0001)
    {
        float2 parallaxUV0 = DPT_CalculateParallaxUV(
            uv0, viewDirTangent, parallaxScale, depthScale, slice,
            DetailArray, Sampler_DetailArray, dx, dy);
        float2 parallaxOffset = parallaxUV0 - uv0;
        uv0 = parallaxUV0;
        uv1 += parallaxOffset;
    }

    float4 det0 = DetailArray.SampleGrad(Sampler_DetailArray, float3(uv0, slice), dx, dy);
    float4 det1 = DetailArray.SampleGrad(Sampler_DetailArray, float3(uv1, slice), dx, dy);
    float4 det = lerp(det0, det1, crossfade);

    if (rotBlendWeight > 0.001)
    {
        float2 uvAltBase = DPT_AntiTilingTransformUV(uvBase, antiTilingTransform);
        float2 dxAlt = DPT_AntiTilingTransformVector(dx, antiTilingTransform);
        float2 dyAlt = DPT_AntiTilingTransformVector(dy, antiTilingTransform);

        float2 uvAlt0 =
            uvAltBase +
            DPT_AntiTilingTransformVector(off0, antiTilingTransform);
        float2 uvAlt1 =
            uvAltBase +
            DPT_AntiTilingTransformVector(off1, antiTilingTransform);

        float4 detAlt0 = DetailArray.SampleGrad(
            Sampler_DetailArray, float3(uvAlt0, slice), dxAlt, dyAlt);
        float4 detAlt1 = DetailArray.SampleGrad(
            Sampler_DetailArray, float3(uvAlt1, slice), dxAlt, dyAlt);
        float4 detAlt = lerp(detAlt0, detAlt1, crossfade);

        detAlt.rg = DPT_AntiTilingNormalToBase(detAlt.rg, antiTilingTransform);

        float altHeightBlend =
            saturate((rotBlendWeight - 0.5) * 4.0 + 0.5 + (detAlt.b - det.b) * 2.5);
        det = lerp(det, detAlt, altHeightBlend * saturate(rotBlendWeight * 10.0));
    }

    det.rg = DPT_BiomeNormalToBase(det.rg, biomeRotation);
    return det;
}

DPT_GroundLayerSample DPT_SampleGroundLayer(
    uint groundID,
    float2 UV0,
    float DetailTilingScale,
    float ParallaxScale,
    float3 viewDirTangent,
    UnityTexture2DArray DetailArray,
    UnitySamplerState Sampler_DetailArray,
    UnityTexture2D MicroAtlas,
    UnitySamplerState Sampler_MicroAtlas,
    float groundCount,
    float normStrength,
    float metStrength,
    float smoothStrength,
    float aoStrength,
    float patchScale,
    float colorPatchScale,
    float colorRampShift,
    float brightnessContrast,
    float seamBlend = 0.0,
    float2 seamWorldUV = float2(0, 0),
    float3 seamTriWeights = float3(0, 1, 0),
    float2 seamUV_X = float2(0, 0),
    float2 seamUV_Z = float2(0, 0),
    DPT_BiomeFlow flowData = (DPT_BiomeFlow) 0,
    float4 fxModifiers = float4(1.0, 1.0, 1.0, 1.0),
    float antiTilingFade = 1.0,
    DPT_SeamFrame seamFrame = (DPT_SeamFrame) 0)
{
    DPT_GroundLayerSample o;
    float totalRows = max(groundCount * 4.0, 4.0);
    float vRamp = ((float) groundID * 4.0 + 1.5) / totalRows;
    float vEmissive = ((float) groundID * 4.0 + 3.5) / totalRows;
    float4 atlasEmissive = MicroAtlas.SampleLevel(Sampler_MicroAtlas, float2(0.1, vEmissive), 0);
    float4 atlasParams = MicroAtlas.SampleLevel(Sampler_MicroAtlas, float2(0.9, vEmissive), 0);
    float4 atlasParallax = MicroAtlas.SampleLevel(Sampler_MicroAtlas, float2(0.625, vEmissive), 0);
    float3 emissiveTint = atlasEmissive.rgb * fxModifiers.w;
    bool isEmissiveBiome = dot(emissiveTint, emissiveTint) > 0.0001;
    bool hasPackedTexture = atlasParallax.a > 0.5;
    uint packedFlags = (uint) floor(saturate(atlasParallax.a) * 255.0 + 0.5);
    uint biomeFlags = hasPackedTexture ? 255u - packedFlags : packedFlags;
    uint biomeRotation = biomeFlags & 3u;
    bool hasEmissionMask = (biomeFlags & 16u) != 0u
        ? (biomeFlags & 4u) != 0u : isEmissiveBiome;
    float slice = floor(atlasEmissive.a * 255.0 + 0.5);
    float antiTilingStrength = atlasParallax.b;
    float effectiveAntiTilingStrength = antiTilingStrength * antiTilingFade;
    float biomeNormStrength = atlasParallax.g * 2.0;
    biomeNormStrength *= fxModifiers.y;
    float rawScale = atlasParams.r;
    float biomeScale = exp2(rawScale * 12.0 - 6.0);
    float biomeAO = atlasParams.g * 2.0;
    float sliderSmooth = atlasParams.b * 2.0 * fxModifiers.x;
    float sliderMetal = atlasParams.a * 2.0;
    float parallaxDepthScale = atlasParallax.r * 2.0 * fxModifiers.z;
    float tiling = DetailTilingScale > 0.001 ? DetailTilingScale : 1.0;
    float2 uvBase = UV0 * tiling * biomeScale;
    float uvScaleForGradients = tiling * biomeScale;
    float2 dx0 = seamFrame.uvDx * uvScaleForGradients;
    float2 dy0 = seamFrame.uvDy * uvScaleForGradients;
    float2 antiTilingUV = UV0;
    if (flowData.enabled > 0.5 && flowData.waterfallEnabled > 0.5)
    {
        float2 waterfallFlowDir = float2(flowData.wallTangent.y, -flowData.wallTangent.x);
        antiTilingUV = float2(
            dot(seamWorldUV, flowData.wallTangent),
            dot(seamWorldUV, waterfallFlowDir) + seamUV_X.y / DPT_FLOW_MAX_STRETCH);
    }

    float blendWeight = 0.0;
    uint antiTilingTransform = 0u;
    if (effectiveAntiTilingStrength > 0.001)
    {
        float2 patchUV = antiTilingUV * max(patchScale, 0.001);
        patchUV += DPT_AntiTilingPatchWarp(patchUV);

        float2 patchCell = floor(patchUV);
        float2 patchFrac = frac(patchUV);
        float patchHash = DPT_FastWorldHash(patchCell);

        float2 edgeDist = min(patchFrac, 1.0 - patchFrac);
        float edgeMin = min(edgeDist.x, edgeDist.y);
        float edgeMax = max(edgeDist.x, edgeDist.y);
        float edgeMetric = edgeMin + edgeMax * 0.14;
        float edgeMask = smoothstep(0.02, 0.35, edgeMetric);
        float transformHash = frac(patchHash * 7.137 + 0.371);
        antiTilingTransform =
            (uint) min(floor(transformHash * 4.0), 3.0);

        blendWeight =
            (patchHash > 0.4)
                ? edgeMask * saturate(effectiveAntiTilingStrength * 1.5)
                : 0.0;
    }
    float effectiveParallaxScale = ParallaxScale * parallaxDepthScale;
    float4 det;
    float2 parallaxOffset = float2(0.0, 0.0);
    float primaryColourHeight;
    float3 seamColourHeights = 0.0;
    float seamEmissiveMask = 1.0;
    float3 seamNormalTS = float3(0, 0, 1);
    float3 waterfallNormalTS = float3(0, 0, 1);
    float waterfallNormalOverride = 0.0;

    if (flowData.enabled > 0.5)
    {
        float flowParallaxScale = effectiveParallaxScale * flowData.parallaxMod;
        float flowDepthScale = parallaxDepthScale * flowData.parallaxMod;
        float2 flowUV = uvBase;
        float2 flowDx = dx0;
        float2 flowDy = dy0;
        float2 flowOffset0 = flowData.offset0;
        float2 flowOffset1 = flowData.offset1;
        float2 flowWavePosition = UV0;
        float2 waterfallFlowDir = float2(flowData.wallTangent.y, -flowData.wallTangent.x);
        if (flowData.waterfallEnabled > 0.5)
        {
            float2 flowDirDx = float2(flowData.wallTangentDx.y, -flowData.wallTangentDx.x);
            float2 flowDirDy = float2(flowData.wallTangentDy.y, -flowData.wallTangentDy.x);
            flowUV = antiTilingUV * tiling * biomeScale;
            flowDx = float2(
                dot(seamFrame.worldDx.xz, flowData.wallTangent) + dot(seamWorldUV, flowData.wallTangentDx),
                dot(seamFrame.worldDx.xz, waterfallFlowDir) + dot(seamWorldUV, flowDirDx) + seamFrame.worldDx.y / DPT_FLOW_MAX_STRETCH) * uvScaleForGradients;
            flowDy = float2(
                dot(seamFrame.worldDy.xz, flowData.wallTangent) + dot(seamWorldUV, flowData.wallTangentDy),
                dot(seamFrame.worldDy.xz, waterfallFlowDir) + dot(seamWorldUV, flowDirDy) + seamFrame.worldDy.y / DPT_FLOW_MAX_STRETCH) * uvScaleForGradients;
            flowOffset0 = float2(0.0, flowData.fall0 * DPT_FLOW_FALL_DIR * DPT_FLOW_WATERFALL_SPEED);
            flowOffset1 = float2(0.0, flowData.fall1 * DPT_FLOW_FALL_DIR * DPT_FLOW_WATERFALL_SPEED);
            flowWavePosition = antiTilingUV;
            flowParallaxScale = 0.0;
            flowDepthScale = 0.0;
        }

        det = DPT_SampleFlowProjection(
            flowUV, flowDx, flowDy,
            flowOffset0, flowOffset1, flowData.weight,
            flowWavePosition, flowParallaxScale, flowDepthScale, blendWeight,
            antiTilingTransform,
            viewDirTangent, slice, DetailArray, Sampler_DetailArray, biomeRotation, flowData.lakeDirection);

        if (flowData.waterfallEnabled > 0.5)
        {
            float3 waterfallGradU = float3(flowData.wallTangent.x, 0.0, flowData.wallTangent.y);
            float3 waterfallGradV = float3(waterfallFlowDir.x, 1.0 / DPT_FLOW_MAX_STRETCH, waterfallFlowDir.y);
            float3 waterfallN = seamFrame.normal;
            float3 projectedU = waterfallGradU - waterfallN * dot(waterfallGradU, waterfallN);
            float3 projectedV = waterfallGradV - waterfallN * dot(waterfallGradV, waterfallN);
            float uu = dot(projectedU, projectedU);
            float uv = dot(projectedU, projectedV);
            float vv = dot(projectedV, projectedV);
            float metricDet = uu * vv - uv * uv;
            if (metricDet > 0.0000001)
            {
                float3 waterfallTangent = (vv * projectedU - uv * projectedV) / metricDet;
                float3 waterfallBitangentHint = (uu * projectedV - uv * projectedU) / metricDet;
                float tangentLenSq = dot(waterfallTangent, waterfallTangent);
                if (tangentLenSq > 0.0000001)
                {
                    waterfallTangent *= rsqrt(tangentLenSq);
                    float3 waterfallBitangent = cross(waterfallN, waterfallTangent);
                    if (dot(waterfallBitangent, waterfallBitangentHint) < 0.0)
                        waterfallBitangent = -waterfallBitangent;

                    float2 waterfallNXY = det.rg * 2.0 - 1.0;
                    float waterfallNZ = sqrt(max(0.0, 1.0 - dot(waterfallNXY, waterfallNXY)));
                    float3 waterfallNormalWS = normalize(
                        waterfallTangent * waterfallNXY.x +
                        waterfallBitangent * waterfallNXY.y +
                        waterfallN * waterfallNZ);

                    waterfallNormalTS = DPT_SeamNormalToTangent(waterfallNormalWS, seamFrame);
                    waterfallNormalOverride = 1.0;
                }
            }
        }
    }
    else
    {
        float2 rotatedBase = DPT_RotateBiomeVector(uvBase, biomeRotation);
        dx0 = DPT_RotateBiomeVector(dx0, biomeRotation);
        dy0 = DPT_RotateBiomeVector(dy0, biomeRotation);
        float3 rotatedView = float3(DPT_RotateBiomeVector(viewDirTangent.xy, biomeRotation), viewDirTangent.z);
        float2 uvScaled = rotatedBase;

        if (effectiveParallaxScale > 0.0001)
        {
            uvScaled = DPT_CalculateParallaxUV(
            uvScaled,
            rotatedView,
            effectiveParallaxScale,
            parallaxDepthScale,
            slice,
            DetailArray,
            Sampler_DetailArray,
            dx0,
            dy0
        );

            parallaxOffset = uvScaled - rotatedBase;
        }

        det = DetailArray.SampleGrad(
        Sampler_DetailArray,
        float3(uvScaled, slice),
        dx0,
        dy0
    );

        if (blendWeight > 0.001)
        {
            float2 uvAltBase =
                DPT_AntiTilingTransformUV(rotatedBase, antiTilingTransform);

            float2 localAltUV =
                uvAltBase +
                DPT_AntiTilingTransformVector(
                    parallaxOffset,
                    antiTilingTransform);

            float2 dxAlt =
                DPT_AntiTilingTransformVector(dx0, antiTilingTransform);
            float2 dyAlt =
                DPT_AntiTilingTransformVector(dy0, antiTilingTransform);

            float4 detAlt = DetailArray.SampleGrad(
                Sampler_DetailArray,
                float3(localAltUV, slice),
                dxAlt,
                dyAlt
            );

            detAlt.rg =
                DPT_AntiTilingNormalToBase(
                    detAlt.rg,
                    antiTilingTransform);

            float altBlend = saturate(
                (blendWeight - 0.5) * 4.0 +
                0.5 +
                (detAlt.b - det.b) * 2.5
            );

            det = lerp(
                det,
                detAlt,
                altBlend * saturate(blendWeight * 10.0)
            );
        }
        det.rg = DPT_BiomeNormalToBase(det.rg, biomeRotation);
    }
    float packedVal = saturate(det.a);
    float packedMask = packedVal >= 0.5 ? 1.0 : 0.0;
    float texSmooth = packedVal * 2.0 - packedMask;
    float texMetalMask = packedMask;

    primaryColourHeight = saturate(det.b);
    seamEmissiveMask =
    hasEmissionMask
        ? (det.a >= 0.5 ? 1.0 : 0.0)
        : 1.0;
    if (flowData.waterfallEnabled > 0.5)
        seamBlend = 0.0;

[branch]
    if (seamBlend > 0.005)
    {
        float2 altBase_x = DPT_RotateBiomeVector(seamUV_X * uvScaleForGradients, biomeRotation);
        float2 altBase_y = DPT_RotateBiomeVector(seamWorldUV * uvScaleForGradients, biomeRotation);
        float2 altBase_z = DPT_RotateBiomeVector(seamUV_Z * uvScaleForGradients, biomeRotation);
        float4 sX = det;
        [branch]
        if (seamTriWeights.x > 0.0)
        {
            sX = DetailArray.SampleGrad(
            Sampler_DetailArray,
            float3(altBase_x, slice),
            DPT_RotateBiomeVector(seamFrame.worldDx.zy * uvScaleForGradients, biomeRotation),
            DPT_RotateBiomeVector(seamFrame.worldDy.zy * uvScaleForGradients, biomeRotation)
        );
        }

        float4 sY = det;
        [branch]
        if (seamTriWeights.y > 0.0)
        {
            sY = DetailArray.SampleGrad(
            Sampler_DetailArray,
            float3(altBase_y, slice),
            DPT_RotateBiomeVector(seamFrame.worldDx.xz * uvScaleForGradients, biomeRotation),
            DPT_RotateBiomeVector(seamFrame.worldDy.xz * uvScaleForGradients, biomeRotation)
        );
        }

        float4 sZ = det;
        [branch]
        if (seamTriWeights.z > 0.0)
        {
            sZ = DetailArray.SampleGrad(
            Sampler_DetailArray,
            float3(altBase_z, slice),
            DPT_RotateBiomeVector(seamFrame.worldDx.xy * uvScaleForGradients, biomeRotation),
            DPT_RotateBiomeVector(seamFrame.worldDy.xy * uvScaleForGradients, biomeRotation)
        );
        }

        sX.rg = DPT_BiomeNormalToBase(sX.rg, biomeRotation);
        sY.rg = DPT_BiomeNormalToBase(sY.rg, biomeRotation);
        sZ.rg = DPT_BiomeNormalToBase(sZ.rg, biomeRotation);
        seamColourHeights = saturate(float3(sX.b, sY.b, sZ.b));
        float4 detSeam =
          sX * seamTriWeights.x
        + sY * seamTriWeights.y
        + sZ * seamTriWeights.z;

        float3 gradient =
            DPT_SeamNormalGradient(sX.rg, float3(0, 0, 1), float3(0, 1, 0)) * seamTriWeights.x +
            DPT_SeamNormalGradient(sY.rg, float3(1, 0, 0), float3(0, 0, 1)) * seamTriWeights.y +
            DPT_SeamNormalGradient(sZ.rg, float3(1, 0, 0), float3(0, 1, 0)) * seamTriWeights.z;
        gradient -= seamFrame.normal * dot(gradient, seamFrame.normal);
        seamNormalTS = DPT_SeamNormalToTangent(normalize(seamFrame.normal + gradient), seamFrame);

        if (hasEmissionMask)
        {
            float triEmissiveMask =
              (sX.a >= 0.5 ? 1.0 : 0.0) * seamTriWeights.x
            + (sY.a >= 0.5 ? 1.0 : 0.0) * seamTriWeights.y
            + (sZ.a >= 0.5 ? 1.0 : 0.0) * seamTriWeights.z;

            float baseEmissiveMask =
            det.a >= 0.5 ? 1.0 : 0.0;

            seamEmissiveMask =
            lerp(baseEmissiveMask, triEmissiveMask, seamBlend);
        }

        if (hasPackedTexture)
        {
            float triMetal =
              (sX.a >= 0.5 ? 1.0 : 0.0) * seamTriWeights.x
            + (sY.a >= 0.5 ? 1.0 : 0.0) * seamTriWeights.y
            + (sZ.a >= 0.5 ? 1.0 : 0.0) * seamTriWeights.z;

            float triSmooth =
              (sX.a >= 0.5 ? (sX.a - 0.5) * 2.0 : sX.a * 2.0) * seamTriWeights.x
            + (sY.a >= 0.5 ? (sY.a - 0.5) * 2.0 : sY.a * 2.0) * seamTriWeights.y
            + (sZ.a >= 0.5 ? (sZ.a - 0.5) * 2.0 : sZ.a * 2.0) * seamTriWeights.z;

            texMetalMask = lerp(texMetalMask, triMetal, seamBlend);
            texSmooth = lerp(texSmooth, triSmooth, seamBlend);
        }
        det.b = lerp(det.b, detSeam.b, seamBlend);
    }

    float height = saturate(det.b);
    float2 nXY = det.rg * 2.0 - 1.0;
    float nZ = sqrt(max(0.0, 1.0 - dot(nXY, nXY)));
    float3 normSample = float3(nXY.x, nXY.y, nZ);
    if (waterfallNormalOverride > 0.5)
        normSample = waterfallNormalTS;
    if (seamBlend > 0.005)
        normSample = normalize(lerp(normSample, seamNormalTS, seamBlend));
    float emissiveMask = isEmissiveBiome ? seamEmissiveMask : 1.0;
    float rawSmooth = 0.0;
    
    if (hasPackedTexture)
    {
        float texPart = texSmooth * min(sliderSmooth, 1.0);
        float overridePart = max(0.0, sliderSmooth - 1.0);
        rawSmooth = saturate(texPart + overridePart);
    }
    else
    {
        rawSmooth = saturate(sliderSmooth);
    }
    
    float rawMetal = 0.0;
    if (hasPackedTexture)
    {
        float texPart = texMetalMask * min(sliderMetal, 1.0);
        float overridePart = max(0.0, sliderMetal - 1.0);
        rawMetal = saturate(texPart + overridePart);
    }
    else
    {
        rawMetal = saturate(sliderMetal);
    }
    
    float smoothColorNoise = 0.5;
    if (effectiveAntiTilingStrength > 0.001)
    {
        float uvColorNoise = DPT_SmoothNoise(
            (antiTilingUV + float2(43.1, 19.7)) *
            colorPatchScale * 12
        );

        float triplanarColorNoise = uvColorNoise;
        if (seamBlend > 0.001)
        {
            float noiseX = 0.5;
            if (seamTriWeights.x > 0.0)
            {
                noiseX = DPT_SmoothNoise(
                    (seamUV_X + float2(43.1, 19.7)) *
                    colorPatchScale * 12
                );
            }

            float noiseY = 0.5;
            if (seamTriWeights.y > 0.0)
            {
                noiseY = DPT_SmoothNoise(
                    (seamWorldUV + float2(43.1, 19.7)) *
                    colorPatchScale * 12
                );
            }

            float noiseZ = 0.5;
            if (seamTriWeights.z > 0.0)
            {
                noiseZ = DPT_SmoothNoise(
                    (seamUV_Z + float2(43.1, 19.7)) *
                    colorPatchScale * 12
                );
            }

            triplanarColorNoise =
                  noiseX * seamTriWeights.x
                + noiseY * seamTriWeights.y
                + noiseZ * seamTriWeights.z;
        }
        float seamNoiseBlend = smoothstep(0.05, 0.75, seamBlend);
        smoothColorNoise = lerp(uvColorNoise, triplanarColorNoise, seamNoiseBlend);
    }
    float colorShift =
    (smoothColorNoise - 0.5) *
    effectiveAntiTilingStrength *
    colorRampShift;
    float variedHeight = saturate(primaryColourHeight + colorShift);
    float3 albedo = MicroAtlas.SampleLevel(Sampler_MicroAtlas, float2(variedHeight, vRamp), 0).rgb;
    if (seamBlend > 0.005)
    {
        float3 seamAlbedo = 0.0;
        if (seamTriWeights.x > 0.0)
            seamAlbedo += MicroAtlas.SampleLevel(Sampler_MicroAtlas,
                float2(saturate(seamColourHeights.x + colorShift), vRamp), 0).rgb * seamTriWeights.x;
        if (seamTriWeights.y > 0.0)
            seamAlbedo += MicroAtlas.SampleLevel(Sampler_MicroAtlas,
                float2(saturate(seamColourHeights.y + colorShift), vRamp), 0).rgb * seamTriWeights.y;
        if (seamTriWeights.z > 0.0)
            seamAlbedo += MicroAtlas.SampleLevel(Sampler_MicroAtlas,
                float2(saturate(seamColourHeights.z + colorShift), vRamp), 0).rgb * seamTriWeights.z;
        albedo = lerp(albedo, seamAlbedo, seamBlend);
    }
    
    albedo *= 1.0 +
    (smoothColorNoise - 0.5) *
    effectiveAntiTilingStrength *
    brightnessContrast;
    
    o.albedo = albedo;
    float flowNormMod = (flowData.enabled > 0.5) ? flowData.parallaxMod : 1.0;
    float effectiveNormStrength = max(0.0, normStrength * biomeNormStrength * flowNormMod);
    if (effectiveNormStrength <= 1.0)
    {
        o.normal = normalize(lerp(float3(0, 0, 1), normSample, effectiveNormStrength));
    }
    else
    {
        o.normal = normalize(float3(
            normSample.xy * effectiveNormStrength,
            normSample.z));
    }
    o.ao = lerp(1.0, lerp(0.5, 1.0, height), biomeAO * aoStrength);
    o.metallic = rawMetal * metStrength;
    o.smoothness = rawSmooth * smoothStrength;
    o.emissiveMask = emissiveMask;
    o.emissiveTint = emissiveTint;
    o.height = saturate(height * flowNormMod);
    float uvScale = max(tiling * biomeScale, 0.0001);
    o.parallaxOffset = DPT_RotateBiomeVector(parallaxOffset, (4u - biomeRotation) & 3u) / uvScale;
    return o;
}

void DPT_ApplyBiomeModifier(
    float3 slot,
    uint3 faceIDs,
    inout float w0,
    inout float w1,
    inout float w2)
{
    if (slot.x > 0.5)
    {
        float scale = slot.z;

        if (DPT_SlotContainsBiome(slot, faceIDs.x))
            w0 *= scale;

        if (DPT_SlotContainsBiome(slot, faceIDs.y))
            w1 *= scale;

        if (DPT_SlotContainsBiome(slot, faceIDs.z))
            w2 *= scale;
    }
}

float4 DPT_GetDynamicBiomeFX(uint targetBiomeID, float enableMaster, float3 slot1, float4 fx1, float3 slot2, float4 fx2, float3 slot3, float4 fx3, float3 slot4, float4 fx4)
{
    float4 fx = float4(1.0, 1.0, 1.0, 1.0);
    if (enableMaster <= 0.5)
        return fx;
    if (slot1.x > 0.5 && DPT_SlotContainsBiome(slot1, targetBiomeID))
        fx *= fx1;

    if (slot2.x > 0.5 && DPT_SlotContainsBiome(slot2, targetBiomeID))
        fx *= fx2;

    if (slot3.x > 0.5 && DPT_SlotContainsBiome(slot3, targetBiomeID))
        fx *= fx3;

    if (slot4.x > 0.5 && DPT_SlotContainsBiome(slot4, targetBiomeID))
        fx *= fx4;
    return fx;
}


struct DPT_BiomeDusting
{
    uint dustingBiomeID;
    float strength;
    float slopeThreshold;
    float enabled;
};

DPT_BiomeDusting DPT_GetBiomeDustingConfig(
    uint targetBiomeID,
    float enableMaster,
    float3 slot1, float4 dusting1,
    float3 slot2, float4 dusting2,
    float3 slot3, float4 dusting3,
    float3 slot4, float4 dusting4)
{
    DPT_BiomeDusting cfg;
    cfg.dustingBiomeID = 0;
    cfg.strength = 1.0;
    cfg.slopeThreshold = 0.35;
    cfg.enabled = 0.0;

    if (enableMaster <= 0.5)
        return cfg;

    if (DPT_SlotContainsBiome(slot1, targetBiomeID) && dusting1.w > 0.5)
    {
        cfg.dustingBiomeID = (uint) round(dusting1.x);
        cfg.strength = dusting1.y;
        cfg.slopeThreshold = dusting1.z;
        cfg.enabled = 1.0;
        return cfg;
    }

    if (DPT_SlotContainsBiome(slot2, targetBiomeID) && dusting2.w > 0.5)
    {
        cfg.dustingBiomeID = (uint) round(dusting2.x);
        cfg.strength = dusting2.y;
        cfg.slopeThreshold = dusting2.z;
        cfg.enabled = 1.0;
        return cfg;
    }

    if (DPT_SlotContainsBiome(slot3, targetBiomeID) && dusting3.w > 0.5)
    {
        cfg.dustingBiomeID = (uint) round(dusting3.x);
        cfg.strength = dusting3.y;
        cfg.slopeThreshold = dusting3.z;
        cfg.enabled = 1.0;
        return cfg;
    }

    if (DPT_SlotContainsBiome(slot4, targetBiomeID) && dusting4.w > 0.5)
    {
        cfg.dustingBiomeID = (uint) round(dusting4.x);
        cfg.strength = dusting4.y;
        cfg.slopeThreshold = dusting4.z;
        cfg.enabled = 1.0;
        return cfg;
    }

    return cfg;
}

void DPT_ApplyBiomeDustingToLayer(
    inout DPT_GroundLayerSample s,
    uint baseBiomeID,
    float rawDustWeight,
    float upDot,
    float3 WorldPos,
    float EnableDynamicBiomes,
    float3 DynamicBiomeSlot1, float4 DynamicBiomeSlot1_Dusting,
    float3 DynamicBiomeSlot2, float4 DynamicBiomeSlot2_Dusting,
    float3 DynamicBiomeSlot3, float4 DynamicBiomeSlot3_Dusting,
    float3 DynamicBiomeSlot4, float4 DynamicBiomeSlot4_Dusting,
    float2 UV0,
    float DetailTilingScale,
    float activeParallaxScale,
    float3 viewDirNorm,
    UnityTexture2DArray DetailArray,
    UnitySamplerState Sampler_DetailArray,
    UnityTexture2D MicroAtlas,
    UnitySamplerState Sampler_MicroAtlas,
    float TotalGroundsCount,
    float activeNormalStrength,
    float SurfaceMetallicStrength,
    float SurfaceSmoothnessStrength,
    float SurfaceAOStrength,
    float AntiTilingRotationPatchScale,
    float AntiTilingColorPatchScale,
    float AntiTilingColorRampShift,
    float AntiTilingBrightnessContrast,
    float SurfaceHeightContrast,
    float seamBlend,
    float2 seamWorldUV,
    float3 seamTriWeights,
    float2 seamUV_X,
    float2 seamUV_Z,
    float antiTilingDistanceFade,
    DPT_SeamFrame seamFrame)
{
    if (rawDustWeight <= 0.005)
        return;

    DPT_BiomeDusting cfg = DPT_GetBiomeDustingConfig(
        baseBiomeID,
        EnableDynamicBiomes,
        DynamicBiomeSlot1.xyz, DynamicBiomeSlot1_Dusting,
        DynamicBiomeSlot2.xyz, DynamicBiomeSlot2_Dusting,
        DynamicBiomeSlot3.xyz, DynamicBiomeSlot3_Dusting,
        DynamicBiomeSlot4.xyz, DynamicBiomeSlot4_Dusting
    );
    if (cfg.enabled <= 0.5 || cfg.dustingBiomeID >= (uint) TotalGroundsCount)
        return;

    float slopeThresh = cfg.slopeThreshold;
    float slopeMask = (slopeThresh <= 0.01) ? 1.0 : smoothstep(max(0.0, slopeThresh - 0.15), min(1.0, slopeThresh + 0.15), upDot);

    float effectiveDust = saturate(rawDustWeight * slopeMask * cfg.strength);
    if (effectiveDust <= 0.001)
        return;

    DPT_BiomeFlow flowEmpty = (DPT_BiomeFlow) 0;
    float4 fxOne = float4(1.0, 1.0, 1.0, 1.0);
    float2 dustedUV = UV0 + s.parallaxOffset;

    DPT_GroundLayerSample ds = DPT_SampleGroundLayer(
        cfg.dustingBiomeID,
        dustedUV,
        DetailTilingScale,
        0.0,
        viewDirNorm,
        DetailArray, Sampler_DetailArray, MicroAtlas, Sampler_MicroAtlas,
        TotalGroundsCount, activeNormalStrength, SurfaceMetallicStrength,
        SurfaceSmoothnessStrength, SurfaceAOStrength, AntiTilingRotationPatchScale,
        AntiTilingColorPatchScale, AntiTilingColorRampShift, AntiTilingBrightnessContrast,
        seamBlend, seamWorldUV, seamTriWeights, seamUV_X, seamUV_Z, flowEmpty, fxOne, antiTilingDistanceFade, seamFrame);

    float sharpness = saturate(SurfaceHeightContrast);
    float heightMod = sharpness * saturate(SurfaceHeightContrast) * 1.5;
    float hwBase = (1.0 - effectiveDust) * (1.0 + (s.height - 0.5) * heightMod);
    float hwDust = effectiveDust * (1.0 + (ds.height - 0.5) * heightMod);

    float p = 1.0 + sharpness * 4.0;
    float bW = pow(max(hwBase, 0.00001), p);
    float dW = pow(max(hwDust, 0.00001), p);
    float blendDust = dW / (bW + dW);

    s.albedo = lerp(s.albedo, ds.albedo, blendDust);
    s.normal = normalize(lerp(s.normal, ds.normal, blendDust));
    s.smoothness = lerp(s.smoothness, ds.smoothness, blendDust);
    s.metallic = lerp(s.metallic, ds.metallic, blendDust);
    s.ao = lerp(s.ao, ds.ao, blendDust);
    s.height = lerp(s.height, ds.height, blendDust);
    s.emissiveMask = lerp(s.emissiveMask, ds.emissiveMask, blendDust);
    s.emissiveTint = lerp(s.emissiveTint, ds.emissiveTint, blendDust);
}

void DPT_ApplyDynamicSurfaceWetnessAndPulse(
    float3 InPackedData,
    float4 VertexColor,
    float FeatureID,
    float3 WorldPos,
    float3 InWorldNormal,
    float Time,
    inout float3 OutAlbedo,
    inout float3 OutNormal,
    inout float OutSmoothness,
    inout float OutVertexAlpha)
{
    float rawWetWeight = 0.0;
    float pulseWeight = 0.0;

    bool isTerrain =
    FeatureID >= -99.5 &&
    FeatureID <= -98.5;

    if (isTerrain)
    {
        float zone = 1.0;

        if (InPackedData.x > 0.5)
        {
            zone = max(InPackedData.y, 0.0);
        }
        else
        {
            float rawAlpha255 = VertexColor.a * 255.0;
            uint byteVal = (uint) clamp(round(rawAlpha255), 0.0, 255.0);

            bool isPacked = (byteVal & 1u) != 0u;

            if (isPacked)
            {
                zone = (float) ((byteVal >> 1) & 7u);
            }
        }
        pulseWeight = 1.0 - smoothstep(0.0, 0.25, zone);
    }

    if (rawWetWeight > 0.005)
    {
        float upDot = saturate(normalize(InWorldNormal).y);
        float poolMask = pow(upDot, 3.0);
        float puddleNoise = DPT_SmoothNoise(WorldPos.xz * 1.25);
        float wetCoverage = saturate(smoothstep(0.3, 0.7, rawWetWeight + (puddleNoise - 0.5) * 0.25));

        if (wetCoverage > 0.001)
        {
            float darken = lerp(1.0, 0.62, wetCoverage * 0.9);
            OutAlbedo *= darken;
            float targetSmooth = lerp(0.72, 0.96, poolMask);
            OutSmoothness = lerp(OutSmoothness, targetSmooth, wetCoverage);
            OutNormal = normalize(lerp(OutNormal, float3(0, 0, 1), wetCoverage * poolMask * 0.85));
        }
    }

    if (pulseWeight > 0.001)
    {
        float pulse = sin(Time * 3.5) * 0.5 + 0.5;
        float pulseMultiplier = lerp(0.15, 1.85, pulse);
        float finalMultiplier = lerp(1.0, pulseMultiplier, pulseWeight);

        OutVertexAlpha *= finalMultiplier;
    }
}

void DPT_SampleGrounds_float(
    float3 InPackedData,
    float EnableDynamicBiomes,
    float4 DynamicBiomeSlot1, float4 DynamicBiomeSlot1_Params, float4 DynamicBiomeSlot1_Flow, float4 DynamicBiomeSlot1_Dusting, float4 DynamicBiomeSlot1_Scatter,
    float4 DynamicBiomeSlot2, float4 DynamicBiomeSlot2_Params, float4 DynamicBiomeSlot2_Flow, float4 DynamicBiomeSlot2_Dusting, float4 DynamicBiomeSlot2_Scatter,
    float4 DynamicBiomeSlot3, float4 DynamicBiomeSlot3_Params, float4 DynamicBiomeSlot3_Flow, float4 DynamicBiomeSlot3_Dusting, float4 DynamicBiomeSlot3_Scatter,
    float4 DynamicBiomeSlot4, float4 DynamicBiomeSlot4_Params, float4 DynamicBiomeSlot4_Flow, float4 DynamicBiomeSlot4_Dusting, float4 DynamicBiomeSlot4_Scatter,
    float Time,
    float3 WorldPos,
    float3 InWorldNormal,
    float AntiTilingRotationPatchScale,
    float AntiTilingColorPatchScale,
    float AntiTilingColorRampShift,
    float AntiTilingBrightnessContrast,
    float SurfaceNormalStrength,
    float SurfaceMetallicStrength,
    float SurfaceSmoothnessStrength,
    float SurfaceAOStrength,
    float SurfaceEmissiveStrength,
    float SurfaceHeightContrast,
    float ParallaxScale,
    float4 SurfaceFadeDistances,
    float3 InTangentViewDir,
    float4 VertexColor,
    float2 UV0,
    float4 InUV2,
    UnityTexture2D MicroAtlas,
    UnitySamplerState Sampler_MicroAtlas,
    UnityTexture2DArray DetailArray,
    UnitySamplerState Sampler_DetailArray,
    float TotalGroundsCount,
    float DetailTilingScale,
    float3 InBaseColor,
    float3 InNormal,
    float InAO,
    float InMetallic,
    float InVertexAlpha,
    float InSmoothness,
    float3 InWorldTangent,
    float3 InWorldBitangent,
    out float3 OutAlbedo,
    out float3 OutNormal,
    out float OutAO,
    out float OutMetallic,
    out float OutSmoothness,
    out float OutVertexAlpha)
{
    OutAlbedo = InBaseColor;
    OutNormal = InNormal;
    OutAO = InAO;
    OutMetallic = InMetallic;
    OutSmoothness = InSmoothness;
    OutVertexAlpha = InVertexAlpha;

    float3 dWPdx = ddx(WorldPos);
    float3 dWPdy = ddy(WorldPos);
    float2 dUVdx = ddx(UV0);
    float2 dUVdy = ddy(UV0);
    float3 dNormalDx = float3(0, 0, 0);
    float3 dNormalDy = float3(0, 0, 0);
    [branch]
    if (EnableDynamicBiomes > 0.5)
    {
        dNormalDx = ddx(InWorldNormal);
        dNormalDy = ddy(InWorldNormal);
    }
    uint id0 = (uint) clamp(round(VertexColor.r * 255.0), 0.0, 255.0);
    uint id1 = (uint) clamp(round(VertexColor.g * 255.0), 0.0, 255.0);
    uint id2 = (uint) clamp(round(VertexColor.b * 255.0), 0.0, 255.0);
    float featureID = InUV2.y;
   
    if (featureID < -99.5 || featureID > -98.5 || TotalGroundsCount < 0.5 || id0 >= (uint) TotalGroundsCount)
    {
        float3 scatterColourMultiplier = float3(1.0, 1.0, 1.0);
        bool isScatter =
            featureID >= -100.50 &&
            featureID <= -99.75;

        if (isScatter && EnableDynamicBiomes > 0.5)
        {
            uint scatterBiomeID =
                (uint) clamp(round(InUV2.x), 0.0, 255.0);

            if (DPT_SlotContainsBiome(DynamicBiomeSlot1.xyz, scatterBiomeID))
                scatterColourMultiplier *= max(DynamicBiomeSlot1_Scatter.rgb, 0.0);

            if (DPT_SlotContainsBiome(DynamicBiomeSlot2.xyz, scatterBiomeID))
                scatterColourMultiplier *= max(DynamicBiomeSlot2_Scatter.rgb, 0.0);

            if (DPT_SlotContainsBiome(DynamicBiomeSlot3.xyz, scatterBiomeID))
                scatterColourMultiplier *= max(DynamicBiomeSlot3_Scatter.rgb, 0.0);

            if (DPT_SlotContainsBiome(DynamicBiomeSlot4.xyz, scatterBiomeID))
                scatterColourMultiplier *= max(DynamicBiomeSlot4_Scatter.rgb, 0.0);
        }

        OutAlbedo = InBaseColor * scatterColourMultiplier;
        OutNormal = InNormal;
        OutAO = InAO;
        OutMetallic = InMetallic;
        OutSmoothness = InSmoothness;
        OutVertexAlpha = InVertexAlpha;
        return;
    }
    
    float vertFactor = (InVertexAlpha >= 0.0) ? saturate(InVertexAlpha / 10.0) : 1.0;
    float seamBlend = saturate(abs(featureID - (-99.0)) / 0.49);
    float2 seamWorldUV = WorldPos.xz;
    DPT_SeamFrame seamFrame;
    seamFrame.worldDx = dWPdx;
    seamFrame.worldDy = dWPdy;
    seamFrame.uvDx = dUVdx;
    seamFrame.uvDy = dUVdy;
    float normalLength = dot(InWorldNormal, InWorldNormal);
    seamFrame.normal = normalLength > 0.0 ? InWorldNormal * rsqrt(normalLength) : float3(0, 1, 0);
    seamFrame.tangent = InWorldTangent;
    seamFrame.bitangent = InWorldBitangent;
    if (dot(seamFrame.tangent, seamFrame.tangent) < 0.00001 ||
        dot(seamFrame.bitangent, seamFrame.bitangent) < 0.00001)
    {
        float3 face = cross(dWPdy, dWPdx);
        if (dot(face, seamFrame.normal) < 0.0)
            face = -face;
        float3 axis = abs(face);
        float3 u = axis.y >= axis.x && axis.y >= axis.z ? float3(face.y >= 0.0 ? 1 : -1, 0, 0) :
                   axis.x >= axis.z ? float3(0, 0, face.x >= 0.0 ? 1 : -1) : float3(face.z >= 0.0 ? -1 : 1, 0, 0);
        float3 v = axis.y >= axis.x && axis.y >= axis.z ? float3(0, 0, 1) : float3(0, 1, 0);
        seamFrame.tangent = normalize(u - seamFrame.normal * dot(u, seamFrame.normal));
        float3 b = cross(seamFrame.normal, seamFrame.tangent);
        seamFrame.bitangent = b * (dot(b, v) < 0.0 ? -1 : 1);
    }
    float3 seamTriWeights = DPT_SeamProjectionWeights(seamFrame.normal, dWPdx, dWPdy);
    float2 seamUV_X = WorldPos.zy;
    float2 seamUV_Z = WorldPos.xy;
    float3 viewDirNorm = normalize(InTangentViewDir);
    float pixelFootprint = max(length(dWPdx), length(dWPdy));
    float parallaxFootprint = pixelFootprint / max(0.0001, SurfaceFadeDistances.x);
    float parallaxFade = 1.0 - smoothstep(0.02, 0.06, parallaxFootprint);
    float nearParallaxScale = 1.0;
#ifndef SHADERGRAPH_PREVIEW
    float3 toCamera = GetCameraPositionWS() - WorldPos;
    float cameraDistanceSq = dot(toCamera, toCamera);
    nearParallaxScale = lerp(0.35, 1.0, smoothstep(0.01, 0.25, cameraDistanceSq));
#endif
    float activeParallaxScale = ParallaxScale * parallaxFade * nearParallaxScale;
    float antiTilingFootprint =
    pixelFootprint / max(0.0001, SurfaceFadeDistances.y);

    float antiTilingDistanceFade =
    1.0 - smoothstep(0.01, 0.08, antiTilingFootprint);
    float seamDistanceFade = 0.0;

    if (SurfaceFadeDistances.z > 0.0001)
    {
        float seamBlendFootprint = pixelFootprint / SurfaceFadeDistances.z;
        seamDistanceFade = 1.0 - smoothstep(0.03, 0.15, seamBlendFootprint);
    }

    seamBlend *= seamDistanceFade;
    float normalFootprint = pixelFootprint / max(0.0001, SurfaceFadeDistances.w);
    float normalDistanceFade = 1.0 - smoothstep(0.12, 0.24, normalFootprint);
    float activeNormalStrength = SurfaceNormalStrength * normalDistanceFade;
    float rawDustWeight = 0.0;
    
    if (InPackedData.x > 0.5)
    {
        float zone = InPackedData.y;
        if (zone >= 1.0)
            rawDustWeight = saturate((zone - 1.0) / 6.0);
    }
    else
    {
        float rawAlpha255 = VertexColor.a * 255.0;
        uint byteVal = (uint) clamp(round(rawAlpha255), 0.0, 255.0);
        bool isPacked = (byteVal & 1u) != 0u;
        uint zone = isPacked ? ((byteVal >> 1) & 7u) : 1u;
        if (zone >= 1u)
            rawDustWeight = saturate(((float) zone - 1.0) / 6.0);
    }
    float upDot = saturate(normalize(InWorldNormal).y);

    float4 fx0 = DPT_GetDynamicBiomeFX(id0, EnableDynamicBiomes, DynamicBiomeSlot1.xyz, DynamicBiomeSlot1_Params, DynamicBiomeSlot2.xyz, DynamicBiomeSlot2_Params, DynamicBiomeSlot3.xyz, DynamicBiomeSlot3_Params, DynamicBiomeSlot4.xyz, DynamicBiomeSlot4_Params);
    DPT_BiomeFlow flow0 = DPT_GetDynamicBiomeFlow(
        id0,
        EnableDynamicBiomes,
        DynamicBiomeSlot1, DynamicBiomeSlot1_Flow,
        DynamicBiomeSlot2, DynamicBiomeSlot2_Flow,
        DynamicBiomeSlot3, DynamicBiomeSlot3_Flow,
        DynamicBiomeSlot4, DynamicBiomeSlot4_Flow,
        Time,
        InWorldNormal, dNormalDx, dNormalDy
    );
    DPT_GroundLayerSample s0 = DPT_SampleGroundLayer(
        id0, UV0, DetailTilingScale, activeParallaxScale, viewDirNorm,
        DetailArray, Sampler_DetailArray, MicroAtlas, Sampler_MicroAtlas,
        TotalGroundsCount, activeNormalStrength, SurfaceMetallicStrength,
        SurfaceSmoothnessStrength, SurfaceAOStrength, AntiTilingRotationPatchScale,
        AntiTilingColorPatchScale, AntiTilingColorRampShift, AntiTilingBrightnessContrast,
        seamBlend, seamWorldUV, seamTriWeights, seamUV_X, seamUV_Z, flow0, fx0, antiTilingDistanceFade, seamFrame);

    DPT_ApplyBiomeDustingToLayer(
        s0, id0, rawDustWeight, upDot, WorldPos,
        EnableDynamicBiomes,
        DynamicBiomeSlot1.xyz, DynamicBiomeSlot1_Dusting,
        DynamicBiomeSlot2.xyz, DynamicBiomeSlot2_Dusting,
        DynamicBiomeSlot3.xyz, DynamicBiomeSlot3_Dusting,
        DynamicBiomeSlot4.xyz, DynamicBiomeSlot4_Dusting,
        UV0, DetailTilingScale, activeParallaxScale, viewDirNorm,
        DetailArray, Sampler_DetailArray, MicroAtlas, Sampler_MicroAtlas,
        TotalGroundsCount, activeNormalStrength, SurfaceMetallicStrength,
        SurfaceSmoothnessStrength, SurfaceAOStrength, AntiTilingRotationPatchScale,
        AntiTilingColorPatchScale, AntiTilingColorRampShift, AntiTilingBrightnessContrast, SurfaceHeightContrast,
        seamBlend, seamWorldUV, seamTriWeights, seamUV_X, seamUV_Z, antiTilingDistanceFade, seamFrame);

    if (id0 == id1 && id1 == id2)
    {
        OutAlbedo = s0.albedo;
        OutNormal = s0.normal;
        OutAO = s0.ao;
        OutMetallic = s0.metallic;
        OutSmoothness = s0.smoothness;
        float tintBrightness = max(s0.emissiveTint.r, max(s0.emissiveTint.g, s0.emissiveTint.b));
        OutVertexAlpha = s0.emissiveMask * tintBrightness * vertFactor * (SurfaceEmissiveStrength * 10.0);

        DPT_ApplyDynamicSurfaceWetnessAndPulse(
    InPackedData,
    VertexColor,
    featureID,
    WorldPos,
    InWorldNormal,
    Time,
    OutAlbedo,
    OutNormal,
    OutSmoothness,
    OutVertexAlpha);
        return;
    }
    
    float w0 = saturate(InUV2.x);
    float w1 = saturate(InUV2.w);
    float w2 = saturate(1.0 - w0 - w1);
    
    if (EnableDynamicBiomes > 0.5)
    {
        uint3 faceIDs = uint3(id0, id1, id2);
        DPT_ApplyBiomeModifier(DynamicBiomeSlot1.xyz, faceIDs, w0, w1, w2);
        DPT_ApplyBiomeModifier(DynamicBiomeSlot2.xyz, faceIDs, w0, w1, w2);
        DPT_ApplyBiomeModifier(DynamicBiomeSlot3.xyz, faceIDs, w0, w1, w2);
        DPT_ApplyBiomeModifier(DynamicBiomeSlot4.xyz, faceIDs, w0, w1, w2);
    }
    
    float sumW = w0 + w1 + w2;
    if (sumW > 0.0001)
    {
        w0 /= sumW;
        w1 /= sumW;
        w2 /= sumW;
    }
    else
    {
        w0 = 1.0;
        w1 = 0.0;
        w2 = 0.0;
    }
    
    if (id0 == id1)
    {
        w0 += w1;
        w1 = 0.0;
    }
    if (id1 == id2)
    {
        w1 += w2;
        w2 = 0.0;
    }
    if (id0 == id2)
    {
        w0 += w2;
        w2 = 0.0;
    }

    DPT_GroundLayerSample s1;
    if (w1 > 0.02)
    {
        float4 fx1 = DPT_GetDynamicBiomeFX(id1, EnableDynamicBiomes, DynamicBiomeSlot1.xyz, DynamicBiomeSlot1_Params, DynamicBiomeSlot2.xyz, DynamicBiomeSlot2_Params, DynamicBiomeSlot3.xyz, DynamicBiomeSlot3_Params, DynamicBiomeSlot4.xyz, DynamicBiomeSlot4_Params);
        DPT_BiomeFlow flow1 = DPT_GetDynamicBiomeFlow(
            id1,
            EnableDynamicBiomes,
            DynamicBiomeSlot1, DynamicBiomeSlot1_Flow,
            DynamicBiomeSlot2, DynamicBiomeSlot2_Flow,
            DynamicBiomeSlot3, DynamicBiomeSlot3_Flow,
            DynamicBiomeSlot4, DynamicBiomeSlot4_Flow,
            Time,
            InWorldNormal, dNormalDx, dNormalDy
        );

        s1 = DPT_SampleGroundLayer(
            id1, UV0, DetailTilingScale, activeParallaxScale, viewDirNorm,
            DetailArray, Sampler_DetailArray, MicroAtlas, Sampler_MicroAtlas,
            TotalGroundsCount, activeNormalStrength, SurfaceMetallicStrength,
            SurfaceSmoothnessStrength, SurfaceAOStrength, AntiTilingRotationPatchScale,
            AntiTilingColorPatchScale, AntiTilingColorRampShift, AntiTilingBrightnessContrast,
            seamBlend, seamWorldUV, seamTriWeights, seamUV_X, seamUV_Z, flow1, fx1, antiTilingDistanceFade, seamFrame);

        DPT_ApplyBiomeDustingToLayer(
            s1, id1, rawDustWeight, upDot, WorldPos,
            EnableDynamicBiomes,
            DynamicBiomeSlot1.xyz, DynamicBiomeSlot1_Dusting,
            DynamicBiomeSlot2.xyz, DynamicBiomeSlot2_Dusting,
            DynamicBiomeSlot3.xyz, DynamicBiomeSlot3_Dusting,
            DynamicBiomeSlot4.xyz, DynamicBiomeSlot4_Dusting,
            UV0, DetailTilingScale, activeParallaxScale, viewDirNorm,
            DetailArray, Sampler_DetailArray, MicroAtlas, Sampler_MicroAtlas,
            TotalGroundsCount, activeNormalStrength, SurfaceMetallicStrength,
            SurfaceSmoothnessStrength, SurfaceAOStrength, AntiTilingRotationPatchScale,
            AntiTilingColorPatchScale, AntiTilingColorRampShift, AntiTilingBrightnessContrast, SurfaceHeightContrast,
            seamBlend, seamWorldUV, seamTriWeights, seamUV_X, seamUV_Z, antiTilingDistanceFade, seamFrame);
    }
    else
    {
        s1.albedo = float3(0, 0, 0);
        s1.normal = float3(0, 0, 1);
        s1.ao = 1.0;
        s1.metallic = 0.0;
        s1.smoothness = 0.0;
        s1.emissiveMask = 0.0;
        s1.emissiveTint = float3(0, 0, 0);
        s1.height = 0.0;
    }
    
    DPT_GroundLayerSample s2;
    if (w2 > 0.02)
    {
        float4 fx2 = DPT_GetDynamicBiomeFX(id2, EnableDynamicBiomes, DynamicBiomeSlot1.xyz, DynamicBiomeSlot1_Params, DynamicBiomeSlot2.xyz, DynamicBiomeSlot2_Params, DynamicBiomeSlot3.xyz, DynamicBiomeSlot3_Params, DynamicBiomeSlot4.xyz, DynamicBiomeSlot4_Params);
        DPT_BiomeFlow flow2 = DPT_GetDynamicBiomeFlow(
            id2,
            EnableDynamicBiomes,
            DynamicBiomeSlot1, DynamicBiomeSlot1_Flow,
            DynamicBiomeSlot2, DynamicBiomeSlot2_Flow,
            DynamicBiomeSlot3, DynamicBiomeSlot3_Flow,
            DynamicBiomeSlot4, DynamicBiomeSlot4_Flow,
            Time,
            InWorldNormal, dNormalDx, dNormalDy
        );

        s2 = DPT_SampleGroundLayer(
            id2, UV0, DetailTilingScale, activeParallaxScale, viewDirNorm,
            DetailArray, Sampler_DetailArray, MicroAtlas, Sampler_MicroAtlas,
            TotalGroundsCount, activeNormalStrength, SurfaceMetallicStrength,
            SurfaceSmoothnessStrength, SurfaceAOStrength, AntiTilingRotationPatchScale,
            AntiTilingColorPatchScale, AntiTilingColorRampShift, AntiTilingBrightnessContrast,
            seamBlend, seamWorldUV, seamTriWeights, seamUV_X, seamUV_Z, flow2, fx2, antiTilingDistanceFade, seamFrame);

        DPT_ApplyBiomeDustingToLayer(
            s2, id2, rawDustWeight, upDot, WorldPos,
            EnableDynamicBiomes,
            DynamicBiomeSlot1.xyz, DynamicBiomeSlot1_Dusting,
            DynamicBiomeSlot2.xyz, DynamicBiomeSlot2_Dusting,
            DynamicBiomeSlot3.xyz, DynamicBiomeSlot3_Dusting,
            DynamicBiomeSlot4.xyz, DynamicBiomeSlot4_Dusting,
            UV0, DetailTilingScale, activeParallaxScale, viewDirNorm,
            DetailArray, Sampler_DetailArray, MicroAtlas, Sampler_MicroAtlas,
            TotalGroundsCount, activeNormalStrength, SurfaceMetallicStrength,
            SurfaceSmoothnessStrength, SurfaceAOStrength, AntiTilingRotationPatchScale,
            AntiTilingColorPatchScale, AntiTilingColorRampShift, AntiTilingBrightnessContrast, SurfaceHeightContrast,
            seamBlend, seamWorldUV, seamTriWeights, seamUV_X, seamUV_Z, antiTilingDistanceFade, seamFrame);
    }
    else
    {
        s2.albedo = float3(0, 0, 0);
        s2.normal = float3(0, 0, 1);
        s2.ao = 1.0;
        s2.metallic = 0.0;
        s2.smoothness = 0.0;
        s2.emissiveMask = 0.0;
        s2.emissiveTint = float3(0, 0, 0);
        s2.height = 0.0;
    }
    
    float sharpness = saturate(max(SurfaceHeightContrast, InUV2.z));
    float heightMod = sharpness * saturate(SurfaceHeightContrast);
    float hw0 = w0 * (1.0 + (s0.height - 0.5) * heightMod * 1.5);
    float hw1 = w1 * (1.0 + (s1.height - 0.5) * heightMod * 1.5);
    float hw2 = w2 * (1.0 + (s2.height - 0.5) * heightMod * 1.5);
    float p = 1.0 + sharpness * 15.0;
    float3 hw = max(float3(hw0, hw1, hw2), float3(0.00001, 0.00001, 0.00001));
    float maxHW = max(hw.x, max(hw.y, hw.z));
    float3 scaledHW = hw / max(maxHW, 0.00001);
    float3 adjW = float3(
        pow(scaledHW.x, p),
        pow(scaledHW.y, p),
        pow(scaledHW.z, p));
    float adjSum = adjW.x + adjW.y + adjW.z;
    adjW /= max(adjSum, 0.00001);
    
    OutAlbedo = s0.albedo * adjW.x + s1.albedo * adjW.y + s2.albedo * adjW.z;
    OutNormal = normalize(s0.normal * adjW.x + s1.normal * adjW.y + s2.normal * adjW.z);
    OutAO = s0.ao * adjW.x + s1.ao * adjW.y + s2.ao * adjW.z;
    OutMetallic = s0.metallic * adjW.x + s1.metallic * adjW.y + s2.metallic * adjW.z;
    OutSmoothness = s0.smoothness * adjW.x + s1.smoothness * adjW.y + s2.smoothness * adjW.z;
    float triEmissiveMask = s0.emissiveMask * adjW.x + s1.emissiveMask * adjW.y + s2.emissiveMask * adjW.z;
    float3 emTint = s0.emissiveTint * adjW.x + s1.emissiveTint * adjW.y + s2.emissiveTint * adjW.z;
    float tintBrightness = max(emTint.r, max(emTint.g, emTint.b));
    OutVertexAlpha = triEmissiveMask * tintBrightness * vertFactor * (SurfaceEmissiveStrength * 10.0);
    DPT_ApplyDynamicSurfaceWetnessAndPulse(
    InPackedData,
    VertexColor,
    featureID,
    WorldPos,
    InWorldNormal,
    Time,
    OutAlbedo,
    OutNormal,
    OutSmoothness,
    OutVertexAlpha);
}
void DPT_SampleGrounds_float(
    float3 InPackedData,
    float EnableDynamicBiomes,
    float4 DynamicBiomeSlot1, float4 DynamicBiomeSlot1_Params, float4 DynamicBiomeSlot1_Flow, float4 DynamicBiomeSlot1_Dusting, float4 DynamicBiomeSlot1_Scatter,
    float4 DynamicBiomeSlot2, float4 DynamicBiomeSlot2_Params, float4 DynamicBiomeSlot2_Flow, float4 DynamicBiomeSlot2_Dusting, float4 DynamicBiomeSlot2_Scatter,
    float4 DynamicBiomeSlot3, float4 DynamicBiomeSlot3_Params, float4 DynamicBiomeSlot3_Flow, float4 DynamicBiomeSlot3_Dusting, float4 DynamicBiomeSlot3_Scatter,
    float4 DynamicBiomeSlot4, float4 DynamicBiomeSlot4_Params, float4 DynamicBiomeSlot4_Flow, float4 DynamicBiomeSlot4_Dusting, float4 DynamicBiomeSlot4_Scatter,
    float Time,
    float3 WorldPos,
    float3 InWorldNormal,
    float AntiTilingRotationPatchScale,
    float AntiTilingColorPatchScale,
    float AntiTilingColorRampShift,
    float AntiTilingBrightnessContrast,
    float SurfaceNormalStrength,
    float SurfaceMetallicStrength,
    float SurfaceSmoothnessStrength,
    float SurfaceAOStrength,
    float SurfaceEmissiveStrength,
    float SurfaceHeightContrast,
    float ParallaxScale,
    float4 SurfaceFadeDistances,
    float3 InTangentViewDir,
    float4 VertexColor,
    float2 UV0,
    float4 InUV2,
    UnityTexture2D MicroAtlas,
    UnitySamplerState Sampler_MicroAtlas,
    UnityTexture2DArray DetailArray,
    UnitySamplerState Sampler_DetailArray,
    float TotalGroundsCount,
    float DetailTilingScale,
    float3 InBaseColor,
    float3 InNormal,
    float InAO,
    float InMetallic,
    float InVertexAlpha,
    float InSmoothness,
    out float3 OutAlbedo,
    out float3 OutNormal,
    out float OutAO,
    out float OutMetallic,
    out float OutSmoothness,
    out float OutVertexAlpha)
{
    DPT_SampleGrounds_float(
        InPackedData,
        EnableDynamicBiomes,
        DynamicBiomeSlot1,
        DynamicBiomeSlot1_Params,
        DynamicBiomeSlot1_Flow,
        DynamicBiomeSlot1_Dusting,
        DynamicBiomeSlot1_Scatter,
        DynamicBiomeSlot2,
        DynamicBiomeSlot2_Params,
        DynamicBiomeSlot2_Flow,
        DynamicBiomeSlot2_Dusting,
        DynamicBiomeSlot2_Scatter,
        DynamicBiomeSlot3,
        DynamicBiomeSlot3_Params,
        DynamicBiomeSlot3_Flow,
        DynamicBiomeSlot3_Dusting,
        DynamicBiomeSlot3_Scatter,
        DynamicBiomeSlot4,
        DynamicBiomeSlot4_Params,
        DynamicBiomeSlot4_Flow,
        DynamicBiomeSlot4_Dusting,
        DynamicBiomeSlot4_Scatter,
        Time,
        WorldPos,
        InWorldNormal,
        AntiTilingRotationPatchScale,
        AntiTilingColorPatchScale,
        AntiTilingColorRampShift,
        AntiTilingBrightnessContrast,
        SurfaceNormalStrength,
        SurfaceMetallicStrength,
        SurfaceSmoothnessStrength,
        SurfaceAOStrength,
        SurfaceEmissiveStrength,
        SurfaceHeightContrast,
        ParallaxScale,
        SurfaceFadeDistances,
        InTangentViewDir,
        VertexColor,
        UV0,
        InUV2,
        MicroAtlas,
        Sampler_MicroAtlas,
        DetailArray,
        Sampler_DetailArray,
        TotalGroundsCount,
        DetailTilingScale,
        InBaseColor,
        InNormal,
        InAO,
        InMetallic,
        InVertexAlpha,
        InSmoothness,
        float3(0, 0, 0),
        float3(0, 0, 0),
        OutAlbedo,
        OutNormal,
        OutAO,
        OutMetallic,
        OutSmoothness,
        OutVertexAlpha);
}
#endif
