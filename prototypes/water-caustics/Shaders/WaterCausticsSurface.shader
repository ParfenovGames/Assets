// Water Caustics Surface: light-weight water surface for demos and simple pools (not a water system).
// Ripple normals come from the same procedural waves as the Water Caustics Generator, so the waves on the
// surface and the caustics they cast move together. Transparent, depth-based colour, URP lights and reflections.
// Water Caustics Surface (component) sets _SurfaceParams from a volume; without it the material value is used.
Shader "ParfenovGames/Water Caustics Surface"
{
    Properties
    {
        [Header(Colour)]
        _ShallowColor("Shallow Colour", Color) = (0.10, 0.35, 0.40, 1)
        _DeepColor("Deep Colour", Color) = (0.01, 0.04, 0.06, 1)
        _Density("Density", Range(0, 10)) = 1.0

        [Header(Surface)]
        _Smoothness("Smoothness", Range(0, 1)) = 0.95
        _NormalStrength("Ripple Strength", Range(0, 0.5)) = 0.08

        [Header(Pattern)]
        _SurfaceParams("Pattern Origin XZ, Tile Size", Vector) = (0, 0, 3, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha // premultiplied: reflections add, body covers by depth
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _FORWARD_PLUS _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fog

            #define _SURFACE_TYPE_TRANSPARENT 1

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            #define WC_MAX_WAVES 64

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor;
                half4 _DeepColor;
                half _Density;
                half _Smoothness;
                half _NormalStrength;
                float4 _SurfaceParams;
            CBUFFER_END

            // Published by WaterCausticsGenerator every frame.
            float4 _WaterCausticsWaves[WC_MAX_WAVES]; // xy: wave vector per tile, z: amplitude, w: phase now
            float _WaterCausticsWaveCount;

            float2 WaveGradient(float2 x)
            {
                float2 g = 0;
                int count = (int)_WaterCausticsWaveCount;
                for (int i = 0; i < WC_MAX_WAVES; i++)
                {
                    if (i >= count)
                        break;
                    float4 w = _WaterCausticsWaves[i];
                    g += w.z * w.xy * cos(TWO_PI * dot(w.xy, x) + w.w);
                }
                return g;
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float fogCoord    : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = positions.positionCS;
                o.positionWS = positions.positionWS;
                o.fogCoord = ComputeFogFactor(positions.positionCS.z);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 positionWS = input.positionWS;
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);

                // Ripples: same tile coordinates as the caustics pattern at the water surface.
                float2 tileUV = (positionWS.xz - _SurfaceParams.xy) / max(_SurfaceParams.z, 0.01);
                float2 slope = WaveGradient(tileUV) * _NormalStrength;
                float3 normalWS = normalize(float3(-slope.x, 1.0, -slope.y));
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(positionWS);

                // Reflections and specular highlights of every URP light (diffuse albedo = 0).
                InputData inputData = (InputData)0;
                inputData.positionWS = positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = viewDirWS;
                inputData.shadowCoord = TransformWorldToShadowCoord(positionWS);
                inputData.fogCoord = input.fogCoord;
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = screenUV;
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = 0;
                surfaceData.metallic = 0;
                surfaceData.specular = 0;
                surfaceData.smoothness = _Smoothness;
                surfaceData.occlusion = 1;
                surfaceData.alpha = 1;
                half3 reflection = UniversalFragmentPBR(inputData, surfaceData).rgb;

                // Body: how much water lies between the surface and what is behind it.
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float surfaceDepth = LinearEyeDepth(positionWS, UNITY_MATRIX_V);
                float thickness = max(sceneDepth - surfaceDepth, 0.0);
                half bodyAlpha = 1.0 - exp(-thickness * _Density);

                Light mainLight = GetMainLight();
                half3 bodyLight = SampleSH(half3(0, 1, 0)) + mainLight.color * saturate(mainLight.direction.y);
                half3 bodyColor = lerp(_ShallowColor.rgb, _DeepColor.rgb, bodyAlpha) * bodyLight;

                // Fresnel: grazing angles show the reflection, not the bottom.
                half fresnel = 0.02 + 0.98 * Pow4(1.0 - saturate(dot(normalWS, viewDirWS))) * (1.0 - saturate(dot(normalWS, viewDirWS)));
                half alpha = 1.0 - (1.0 - bodyAlpha) * (1.0 - fresnel);

                half3 color = reflection + bodyColor * bodyAlpha;
                color = MixFog(color, inputData.fogCoord);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
