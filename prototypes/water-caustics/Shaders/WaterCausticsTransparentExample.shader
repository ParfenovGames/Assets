// Example: a transparent material that receives caustics (jellyfish, glass, bubbles).
// The screen-space effect cannot see transparents, so the shader asks WaterCaustics.hlsl directly.
// The same works in Shader Graph with a Custom Function node (see README > Transparent materials).
Shader "ParfenovGames/Water Caustics/Transparent Example"
{
    Properties
    {
        _BaseColor("Colour", Color) = (0.55, 0.75, 1.0, 0.35)
        _RimColor("Rim Colour", Color) = (0.7, 0.9, 1.0, 1.0)
        _RimPower("Rim Power", Range(0.5, 8)) = 2.5
        _CausticsStrength("Caustics Strength", Range(0, 4)) = 1.5
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "WaterCaustics.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _RimColor;
                half _RimPower;
                half _CausticsStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float fogCoord    : TEXCOORD2;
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
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.fogCoord = ComputeFogFactor(positions.positionCS.z);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 normalWS = normalize(input.normalWS);
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

                Light mainLight = GetMainLight();
                half3 lighting = SampleSH(normalWS) + mainLight.color * (0.5 + 0.5 * dot(normalWS, mainLight.direction));

                // The one line that matters: caustics light from every Water Caustics Volume at this point.
                float3 caustics = WaterCausticsLight(input.positionWS, normalWS) * _CausticsStrength;

                half rim = pow(1.0 - saturate(dot(normalWS, viewDirWS)), _RimPower);
                half3 color = _BaseColor.rgb * (lighting + caustics) + _RimColor.rgb * rim;
                half alpha = saturate(_BaseColor.a + rim * _RimColor.a + dot(caustics, float3(0.1, 0.1, 0.1)));
                color = MixFog(color, input.fogCoord);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
