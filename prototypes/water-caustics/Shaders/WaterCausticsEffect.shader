// Water Caustics Effect: draws one Water Caustics Volume (box mesh, back faces) on top of the opaque scene.
// For every pixel inside the box: world position from depth -> the point on the water surface the light came
// through (refraction, Underwater) or bounced off (Reflection) -> caustics texture at that point.
// The math lives in WaterCaustics.hlsl (shared with transparent shaders). Volume data are global arrays
// published by WaterCausticsRendererFeature.cs; per draw only the volume index and pattern texture are set.
// Supports XR single-pass instanced.
Shader "Hidden/ParfenovGames/WaterCausticsEffect"
{
    Properties
    {
        // Stencil bit used by the Receiver Layers mask. Set from the renderer feature.
        [HideInInspector] _WC_StencilBit("Stencil Bit", Float) = 128
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" }

        // Result = scene * (1 + caustics * Modulate) + caustics * Additive, as two blended passes:
        // no copy of the scene colour is needed, so the effect can run before the opaque texture copy
        // and refractive water / Shader Graph "Scene Color" see the caustics.
        HLSLINCLUDE
        #include "WaterCaustics.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

        float _WC_VolumeIndex;
        TEXTURE2D(_WC_CausticsTexture);
        SAMPLER(sampler_WC_CausticsTexture);

        struct Attributes
        {
            float4 positionOS : POSITION;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings Vert(Attributes input)
        {
            Varyings o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
            return o;
        }

        // Caustics light arriving at this pixel (rgb). Discards pixels without caustics.
        float3 CausticsLight(Varyings input)
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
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
            float3 N = SampleSceneNormals(uv);
            float3 light = WC_VolumeLight((int)_WC_VolumeIndex, P, N, TEXTURE2D_ARGS(_WC_CausticsTexture, sampler_WC_CausticsTexture));
            if (all(light <= 0.0))
                discard;

            // The scene behind is already fogged: fade the caustics the same way (underwater fog, haze).
        #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
            light *= ComputeFogIntensity(ComputeFogFactor(TransformWorldToHClip(P).z));
        #endif
            return light;
        }
        ENDHLSL

        // 0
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
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(CausticsLight(input) * _WC_Params3[(int)_WC_VolumeIndex].y, 0.0);
            }
            ENDHLSL
        }

        // 1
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
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(CausticsLight(input) * _WC_Params3[(int)_WC_VolumeIndex].x, 0.0);
            }
            ENDHLSL
        }

        // 2: Modulate, skipping pixels marked in the stencil (objects outside Receiver Layers).
        Pass
        {
            Name "Modulate Masked"
            Cull Front
            ZTest Always
            ZWrite Off
            Blend DstColor One
            Stencil
            {
                Ref [_WC_StencilBit]
                ReadMask [_WC_StencilBit]
                Comp NotEqual
            }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(CausticsLight(input) * _WC_Params3[(int)_WC_VolumeIndex].y, 0.0);
            }
            ENDHLSL
        }

        // 3: Additive, masked.
        Pass
        {
            Name "Additive Masked"
            Cull Front
            ZTest Always
            ZWrite Off
            Blend One One
            Stencil
            {
                Ref [_WC_StencilBit]
                ReadMask [_WC_StencilBit]
                Comp NotEqual
            }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(CausticsLight(input) * _WC_Params3[(int)_WC_VolumeIndex].x, 0.0);
            }
            ENDHLSL
        }

        // 4: override material for excluded renderers: set the stencil bit on their visible pixels.
        Pass
        {
            Name "Stencil Mark"
            Cull Off
            ZTest LEqual
            ZWrite Off
            ColorMask 0
            Stencil
            {
                Ref [_WC_StencilBit]
                WriteMask [_WC_StencilBit]
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragEmpty
            half4 FragEmpty(Varyings input) : SV_Target { return 0; }
            ENDHLSL
        }

        // 5: clear the stencil bit again.
        Pass
        {
            Name "Stencil Clear"
            Cull Off
            ZTest LEqual
            ZWrite Off
            ColorMask 0
            Stencil
            {
                Ref 0
                WriteMask [_WC_StencilBit]
                Comp Always
                Pass Zero
            }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragEmpty
            half4 FragEmpty(Varyings input) : SV_Target { return 0; }
            ENDHLSL
        }
    }
    Fallback Off
}
