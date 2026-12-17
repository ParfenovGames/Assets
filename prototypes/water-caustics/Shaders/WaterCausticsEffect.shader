// Water Caustics Effect: draws one Water Caustics Volume (box mesh, back faces) on top of the opaque scene.
// For every pixel inside the box: world position from depth -> the point on the water surface the light came
// through (refraction, Underwater) or bounced off (Reflection) -> caustics texture at that point.
// Driven by WaterCausticsRendererFeature.cs; parameters per volume come from a MaterialPropertyBlock.
Shader "Hidden/ParfenovGames/WaterCausticsEffect"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" }

        // Result = scene * (1 + caustics * Modulate) + caustics * Additive, as two blended passes:
        // no copy of the scene colour is needed, so the effect can run before the opaque texture copy
        // and refractive water / Shader Graph "Scene Color" see the caustics.
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

        #define WC_WATER_IOR 1.333

        float4x4 _WC_WorldToBox;
        float4 _WC_Params0;      // water height, mode (0 underwater, 1 reflection), tile size, contrast
        float4 _WC_Params1;      // focus distance, blur per metre, max blur, spread per metre
        float4 _WC_Params2;      // fade distance, edge fade, normal influence, fresnel
        float4 _WC_Params3;      // additive, modulate, shadows on, light type (0 dir, 1 point, 2 spot)
        float4 _WC_LightVector;  // xyz: travel direction (directional) or position; w: volume centre x
        float4 _WC_SpotDirection;// xyz: spot direction; w: volume centre z
        float4 _WC_SpotParams;   // cos outer, 1 / (cos inner - cos outer), range, water area on
        float4 _WC_WaterArea;    // world XZ rectangle of the water: min x, min z, max x, max z
        float4 _WC_LightColor;   // rgb: light colour * intensity * tint; w: gradient mode (0 off, 1 centre, 2 brightness, 3 water)
        float4 _WC_GradientParams; // xyz: gradient centre, w: gradient range

        TEXTURE2D(_WC_CausticsTexture);
        SAMPLER(sampler_WC_CausticsTexture);
        TEXTURE2D(_WC_GradientTexture);
        SAMPLER(sampler_WC_GradientTexture);

        struct Attributes
        {
            float4 positionOS : POSITION;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
        };

        Varyings Vert(Attributes input)
        {
            Varyings o;
            o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
            return o;
        }

        float DistanceAttenuation(float distance)
        {
            float range = _WC_SpotParams.z;
            float window = saturate(1.0 - Pow4(distance / range));
            return window * window / max(distance * distance, 1e-4);
        }

        float SpotAttenuation(float3 directionFromLight)
        {
            if (_WC_Params3.w < 1.5)
                return 1.0;
            float cosAngle = dot(directionFromLight, _WC_SpotDirection.xyz);
            float a = saturate((cosAngle - _WC_SpotParams.x) * _WC_SpotParams.y);
            return a * a;
        }

        // Caustics light arriving at this pixel (rgb). Discards pixels outside the volume.
        float3 CausticsLight(Varyings input)
        {
            float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);

        #if UNITY_REVERSED_Z
            float depth = SampleSceneDepth(uv);
            if (depth <= 1e-7)
                discard; // sky
        #else
            float depth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, SampleSceneDepth(uv));
            if (depth >= 1.0 - 1e-7)
                discard;
        #endif

            float3 P = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);

            // Inside the box?
            float3 local = mul(_WC_WorldToBox, float4(P, 1.0)).xyz;
            float3 edge = 0.5 - abs(local);
            float edgeDistance = min(edge.x, min(edge.y, edge.z));
            if (edgeDistance < 0.0)
                discard;
            float edgeFade = saturate(edgeDistance / max(_WC_Params2.y * 0.5, 1e-4));

            float waterHeight = _WC_Params0.x;
            bool reflection = _WC_Params0.y > 0.5;
            float height = P.y - waterHeight; // > 0 above the water
            if (reflection ? height <= 0.0 : height >= 0.0)
                discard;

            const float3 up = float3(0.0, 1.0, 0.0);
            float lightType = _WC_Params3.w;
            float3 travel;      // direction the light travels when it arrives at P
            float3 W;           // point on the water surface the light came through / bounced off
            float d;        // distance from W to P
            float attenuation = 1.0;

            if (lightType < 0.5)
            {
                float3 D = _WC_LightVector.xyz;
                travel = reflection ? float3(D.x, -D.y, D.z) : refract(D, up, 1.0 / WC_WATER_IOR);
                // Light must come from above the water and leave it upwards (reflection) / downwards (underwater).
                if (D.y > -1e-3 || (reflection ? travel.y < 1e-3 : travel.y > -1e-3))
                discard;
                d = height / travel.y;
                W = P - travel * d;
            }
            else
            {
                float3 L = _WC_LightVector.xyz;
                if (L.y <= waterHeight)
                discard;

                if (reflection)
                {
                // Mirror the light below the water plane; the ray mirror -> P crosses the plane at W.
                float3 mirrored = float3(L.x, 2.0 * waterHeight - L.y, L.z);
                float t = (waterHeight - mirrored.y) / (P.y - mirrored.y);
                W = lerp(mirrored, P, t);
                travel = normalize(P - W);
                d = distance(P, W);
                attenuation = DistanceAttenuation(distance(P, mirrored)) * SpotAttenuation(normalize(W - L));
                }
                else
                {
                float3 D = normalize(float3(P.x, waterHeight, P.z) - L);
                travel = refract(D, up, 1.0 / WC_WATER_IOR);
                if (travel.y > -1e-3)
                    discard;
                d = height / travel.y;
                W = P - travel * d;
                attenuation = DistanceAttenuation(distance(L, W) + d) * SpotAttenuation(normalize(W - L));
                }
            }

            // Water area (pool): no water under W -> no caustics. Edge softens with distance like a real shadow edge.
            float areaFade = 1.0;
            if (_WC_SpotParams.w > 0.5)
            {
                float softness = 0.02 + 0.03 * d;
                float2 inside = min(W.xz - _WC_WaterArea.xy, _WC_WaterArea.zw - W.xz);
                areaFade = saturate(min(inside.x, inside.y) / softness + 0.5);
                if (areaFade <= 0.0)
                discard;
            }

            // Pattern: grows and blurs with distance from the water.
            float tileSize = _WC_Params0.z * (1.0 + _WC_Params1.w * d);
            float2 centre = float2(_WC_LightVector.w, _WC_SpotDirection.w);
            float2 causticsUV = (W.xz - centre) / tileSize;
            float mip = min(abs(d - _WC_Params1.x) * _WC_Params1.y, _WC_Params1.z);
            float3 caustics = SAMPLE_TEXTURE2D_LOD(_WC_CausticsTexture, sampler_WC_CausticsTexture, causticsUV, mip).rgb;
            caustics = PositivePow(max(caustics, 0.0), _WC_Params0.w);

            // Colour gradient (start colour at 0, end colour at Gradient Range).
            float gradientMode = _WC_LightColor.w;
            if (gradientMode > 0.5)
            {
                float gradientValue;
                if (gradientMode < 1.5)
                gradientValue = distance(P, _WC_GradientParams.xyz);
                else if (gradientMode < 2.5)
                gradientValue = dot(caustics, float3(0.2126, 0.7152, 0.0722)); // luminance
                else
                gradientValue = d;
                float g = saturate(gradientValue / _WC_GradientParams.w);
                caustics *= SAMPLE_TEXTURE2D_LOD(_WC_GradientTexture, sampler_WC_GradientTexture, float2(g, 0.5), 0).rgb;
            }

            // Receiver orientation.
            float3 N = SampleSceneNormals(uv);
            float facing = saturate(dot(N, -travel));
            float orientation = lerp(1.0, facing, _WC_Params2.z);

            // Fresnel reflectance of water (Schlick, F0 = 0.02) at the bounce point.
            float fresnel = 1.0;
            if (reflection)
            {
                float f = 0.02 + 0.98 * Pow4(1.0 - saturate(travel.y)) * (1.0 - saturate(travel.y));
                fresnel = lerp(1.0, f, _WC_Params2.w);
            }

            // Shadow at the water surface: no light reaches the water -> no caustics.
            float shadow = 1.0;
            if (_WC_Params3.z > 0.5)
                shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(W));

            float distanceFade = saturate(1.0 - d / _WC_Params2.x);
            distanceFade *= distanceFade;
            float surfaceFade = saturate(d * 20.0); // no hard seam at the waterline

            float3 light = caustics * _WC_LightColor.rgb
                     * (attenuation * orientation * fresnel * shadow * distanceFade * edgeFade * surfaceFade * areaFade);

            return light;
        }
        ENDHLSL

        Pass
        {
            Name "Modulate"
            Cull Front
            ZTest Always
            ZWrite Off
            Blend DstColor One // dst + dst * src

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(CausticsLight(input) * _WC_Params3.y, 0.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Additive"
            Cull Front
            ZTest Always
            ZWrite Off
            Blend One One

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(CausticsLight(input) * _WC_Params3.x, 0.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
