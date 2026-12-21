// Water Caustics: shared projection math.
// Used by the Water Caustics Effect (opaque geometry, screen space) and by your own transparent shaders.
//
// Every frame the Water Caustics Renderer Feature publishes all active Water Caustics Volumes (up to
// WC_MAX_VOLUMES) as global arrays, so any shader can ask "how much caustics light reaches this point".
//
// Transparent / custom shaders (HLSL):
//     #include "Assets/Water Caustics Effect/Shaders/WaterCaustics.hlsl"
//     float3 caustics = WaterCausticsLight(positionWS, normalWS);
//     color.rgb += albedo * caustics;
//
// Shader Graph: Custom Function node, Type = File, Source = this file, Name = WaterCaustics
//     inputs  PositionWS (Vector3, world space), NormalWS (Vector3, world space)
//     output  Caustics (Vector3)  ->  multiply by Base Color and add to Emission.
//
// Transparents always use the pattern of the active Water Caustics Generator (a custom Texture on a
// volume only affects the opaque effect). Shadows work when the shader has the URP shadow keywords
// (Lit Shader Graph and URP Lit-style shaders do).
#ifndef PARFENOVGAMES_WATER_CAUSTICS_INCLUDED
#define PARFENOVGAMES_WATER_CAUSTICS_INCLUDED

#if defined(SHADERGRAPH_PREVIEW)

// Shader Graph node previews have no URP lighting data: show nothing.
void WaterCaustics_float(float3 PositionWS, float3 NormalWS, out float3 Caustics) { Caustics = 0.0; }
void WaterCaustics_half(float3 PositionWS, float3 NormalWS, out half3 Caustics) { Caustics = 0.0; }

#else

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

#define WC_MAX_VOLUMES 16
#define WC_WATER_IOR 1.333
#define WC_GRADIENT_WIDTH 64.0

// Per volume, published by WaterCausticsRendererFeature (C# keeps the same layout).
float4x4 _WC_WorldToBox[WC_MAX_VOLUMES];
float4 _WC_Params0[WC_MAX_VOLUMES];        // water height, mode (0 underwater, 1 reflection), tile size, contrast
float4 _WC_Params1[WC_MAX_VOLUMES];        // focus distance, blur per metre, max blur, spread per metre
float4 _WC_Params2[WC_MAX_VOLUMES];        // fade distance, edge fade, normal influence, fresnel
float4 _WC_Params3[WC_MAX_VOLUMES];        // additive, modulate, shadow mode (0 off, 1 main, 2 additional), light type (0 dir, 1 point, 2 spot)
float4 _WC_Params4[WC_MAX_VOLUMES];        // additional light index (shadows), transparent intensity, -, -
float4 _WC_LightVector[WC_MAX_VOLUMES];    // xyz: travel direction (directional) or position; w: pattern origin x
float4 _WC_SpotDirection[WC_MAX_VOLUMES];  // xyz: spot direction; w: pattern origin z
float4 _WC_SpotParams[WC_MAX_VOLUMES];     // cos outer, 1 / (cos inner - cos outer), range, water area on
float4 _WC_WaterArea[WC_MAX_VOLUMES];      // world XZ rectangle of the water: min x, min z, max x, max z
float4 _WC_LightColor[WC_MAX_VOLUMES];     // rgb: light colour * intensity * tint; w: gradient mode (0 off, 1 centre, 2 brightness, 3 water)
float4 _WC_GradientParams[WC_MAX_VOLUMES]; // xyz: gradient centre, w: gradient range
float _WC_VolumeCount;

// One row per volume, WC_GRADIENT_WIDTH texels wide, WC_MAX_VOLUMES rows.
TEXTURE2D(_WC_GradientAtlas);
SAMPLER(sampler_WC_GradientAtlas);

// Published by the active Water Caustics Generator.
TEXTURE2D(_WaterCausticsTexture);
SAMPLER(sampler_WaterCausticsTexture);

float WC_DistanceAttenuation(int i, float distance)
{
    float range = _WC_SpotParams[i].z;
    float window = saturate(1.0 - Pow4(distance / range));
    return window * window / max(distance * distance, 1e-4);
}

float WC_SpotAttenuation(int i, float3 directionFromLight)
{
    if (_WC_Params3[i].w < 1.5)
        return 1.0;
    float cosAngle = dot(directionFromLight, _WC_SpotDirection[i].xyz);
    float a = saturate((cosAngle - _WC_SpotParams[i].x) * _WC_SpotParams[i].y);
    return a * a;
}

// Is the point on the water surface W lit? lightPosition is unused for directional lights.
float WC_Shadow(int i, float3 W, float3 lightPosition)
{
    float mode = _WC_Params3[i].z;
    if (mode < 0.5)
        return 1.0;
    if (mode < 1.5)
        return MainLightRealtimeShadow(TransformWorldToShadowCoord(W));
    // Point / spot: URP additional light shadow map. Direction points from the surface towards the light
    // (selects the cube face for point lights).
    half3 toLight = half3(normalize(lightPosition - W));
    return AdditionalLightRealtimeShadow((int)_WC_Params4[i].x, W, toLight);
}

// Caustics light (rgb) from volume i arriving at world position P on a surface with normal N.
// Returns 0 when P is outside the volume or receives no caustics.
float3 WC_VolumeLight(int i, float3 P, float3 N, TEXTURE2D_PARAM(causticsTexture, causticsSampler))
{
    // Inside the box?
    float3 local = mul(_WC_WorldToBox[i], float4(P, 1.0)).xyz;
    float3 edge = 0.5 - abs(local);
    float edgeDistance = min(edge.x, min(edge.y, edge.z));
    if (edgeDistance < 0.0)
        return 0.0;
    float edgeFade = saturate(edgeDistance / max(_WC_Params2[i].y * 0.5, 1e-4));

    float waterHeight = _WC_Params0[i].x;
    bool reflection = _WC_Params0[i].y > 0.5;
    float height = P.y - waterHeight; // > 0 above the water
    if (reflection ? height <= 0.0 : height >= 0.0)
        return 0.0;

    const float3 up = float3(0.0, 1.0, 0.0);
    float lightType = _WC_Params3[i].w;
    float3 L = _WC_LightVector[i].xyz;
    float3 travel;  // direction the light travels when it arrives at P
    float3 W;       // point on the water surface the light came through / bounced off
    float d;        // distance from W to P
    float attenuation = 1.0;

    if (lightType < 0.5)
    {
        float3 D = L;
        travel = reflection ? float3(D.x, -D.y, D.z) : refract(D, up, 1.0 / WC_WATER_IOR);
        // Light must come from above the water and leave it upwards (reflection) / downwards (underwater).
        if (D.y > -1e-3 || (reflection ? travel.y < 1e-3 : travel.y > -1e-3))
            return 0.0;
        d = height / travel.y;
        W = P - travel * d;
    }
    else
    {
        if (L.y <= waterHeight)
            return 0.0;

        if (reflection)
        {
            // Mirror the light below the water plane; the ray mirror -> P crosses the plane at W.
            float3 mirrored = float3(L.x, 2.0 * waterHeight - L.y, L.z);
            float t = (waterHeight - mirrored.y) / (P.y - mirrored.y);
            W = lerp(mirrored, P, t);
            travel = normalize(P - W);
            d = distance(P, W);
            attenuation = WC_DistanceAttenuation(i, distance(P, mirrored)) * WC_SpotAttenuation(i, normalize(W - L));
        }
        else
        {
            float3 D = normalize(float3(P.x, waterHeight, P.z) - L);
            travel = refract(D, up, 1.0 / WC_WATER_IOR);
            if (travel.y > -1e-3)
                return 0.0;
            d = height / travel.y;
            W = P - travel * d;
            attenuation = WC_DistanceAttenuation(i, distance(L, W) + d) * WC_SpotAttenuation(i, normalize(W - L));
        }
    }

    // Water area (pool): no water under W -> no caustics. Edge softens with distance like a real shadow edge.
    float areaFade = 1.0;
    if (_WC_SpotParams[i].w > 0.5)
    {
        float softness = 0.02 + 0.03 * d;
        float4 area = _WC_WaterArea[i];
        float2 inside = min(W.xz - area.xy, area.zw - W.xz);
        areaFade = saturate(min(inside.x, inside.y) / softness + 0.5);
        if (areaFade <= 0.0)
            return 0.0;
    }

    // Pattern: grows and blurs with distance from the water.
    float4 p0 = _WC_Params0[i];
    float4 p1 = _WC_Params1[i];
    float tileSize = p0.z * (1.0 + p1.w * d);
    float2 origin = float2(_WC_LightVector[i].w, _WC_SpotDirection[i].w);
    float2 causticsUV = (W.xz - origin) / tileSize;
    float mip = min(abs(d - p1.x) * p1.y, p1.z);
    float3 caustics = SAMPLE_TEXTURE2D_LOD(causticsTexture, causticsSampler, causticsUV, mip).rgb;
    caustics = PositivePow(max(caustics, 0.0), p0.w);

    // Colour gradient (start colour at 0, end colour at Gradient Range).
    float gradientMode = _WC_LightColor[i].w;
    if (gradientMode > 0.5)
    {
        float gradientValue;
        if (gradientMode < 1.5)
            gradientValue = distance(P, _WC_GradientParams[i].xyz);
        else if (gradientMode < 2.5)
            gradientValue = dot(caustics, float3(0.2126, 0.7152, 0.0722)); // luminance
        else
            gradientValue = d;
        float g = saturate(gradientValue / _WC_GradientParams[i].w);
        float2 gradientUV = float2((g * (WC_GRADIENT_WIDTH - 1.0) + 0.5) / WC_GRADIENT_WIDTH, (i + 0.5) / WC_MAX_VOLUMES);
        caustics *= SAMPLE_TEXTURE2D_LOD(_WC_GradientAtlas, sampler_WC_GradientAtlas, gradientUV, 0).rgb;
    }

    // Receiver orientation.
    float facing = saturate(dot(N, -travel));
    float orientation = lerp(1.0, facing, _WC_Params2[i].z);

    // Fresnel reflectance of water (Schlick, F0 = 0.02) at the bounce point.
    float fresnel = 1.0;
    if (reflection)
    {
        float f = 0.02 + 0.98 * Pow4(1.0 - saturate(travel.y)) * (1.0 - saturate(travel.y));
        fresnel = lerp(1.0, f, _WC_Params2[i].w);
    }

    // Shadow at the water surface: no light reaches the water -> no caustics.
    float shadow = WC_Shadow(i, W, L);

    float distanceFade = saturate(1.0 - d / _WC_Params2[i].x);
    distanceFade *= distanceFade;
    float surfaceFade = saturate(d * 20.0); // no hard seam at the waterline

    return caustics * _WC_LightColor[i].rgb
         * (attenuation * orientation * fresnel * shadow * distanceFade * edgeFade * surfaceFade * areaFade);
}

// Sum of caustics light from every published volume at a world position (for transparent / custom shaders).
// Scaled per volume by its Transparent Intensity.
float3 WaterCausticsLight(float3 positionWS, float3 normalWS)
{
    float3 light = 0.0;
    int count = min((int)_WC_VolumeCount, WC_MAX_VOLUMES);
    for (int i = 0; i < WC_MAX_VOLUMES; i++)
    {
        if (i >= count)
            break;
        float strength = _WC_Params4[i].y;
        if (strength <= 0.0)
            continue;
        light += strength * WC_VolumeLight(i, positionWS, normalWS, TEXTURE2D_ARGS(_WaterCausticsTexture, sampler_WaterCausticsTexture));
    }
    return light;
}

// Shader Graph Custom Function (Type: File, Name: WaterCaustics).
void WaterCaustics_float(float3 PositionWS, float3 NormalWS, out float3 Caustics)
{
    Caustics = WaterCausticsLight(PositionWS, normalize(NormalWS));
}

void WaterCaustics_half(float3 PositionWS, float3 NormalWS, out half3 Caustics)
{
    Caustics = half3(WaterCausticsLight(PositionWS, normalize(NormalWS)));
}

#endif // SHADERGRAPH_PREVIEW
#endif // PARFENOVGAMES_WATER_CAUSTICS_INCLUDED
