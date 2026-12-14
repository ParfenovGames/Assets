// Water Caustics Generator.
// Renders a tileable caustics texture the physical way: a grid over the water tile is displaced by
// refraction through procedural waves, and each triangle adds light = (area before) / (area after).
// Folds of the refracted grid become the bright caustic lines. Average brightness of the result is ~1.
// Driven by WaterCausticsGenerator.cs.
Shader "Hidden/ParfenovGames/WaterCausticsGenerator"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off ZTest Always
        Blend One One

        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

        #define WC_MAX_WAVES 64

        float4 _WC_Waves[WC_MAX_WAVES]; // xy: integer wave vector (cycles per tile), z: amplitude, w: phase now
        float4 _WC_GridParams;          // x: cells per side, y: margin (tile units), z: cell size, w: wave count
        float4 _WC_DrawParams;          // x: focus (refraction offset), y: max intensity, z: texture size

        static const float2 k_Corners[6] =
        {
            float2(0, 0), float2(1, 0), float2(0, 1),
            float2(1, 0), float2(1, 1), float2(0, 1)
        };

        float2 WaveGradient(float2 x)
        {
            float2 g = 0;
            int count = (int)_WC_GridParams.w;
            for (int i = 0; i < WC_MAX_WAVES; i++)
            {
                if (i >= count)
                    break;
                float4 w = _WC_Waves[i];
                g += w.z * w.xy * cos(TWO_PI * dot(w.xy, x) + w.w);
            }
            return g;
        }

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 source     : TEXCOORD0; // position on the water tile before refraction
        };

        Varyings Vert(uint vertexID : SV_VertexID)
        {
            uint cells = (uint)_WC_GridParams.x;
            uint quad = vertexID / 6u;
            float2 cell = float2(quad % cells, quad / cells) + k_Corners[vertexID % 6u];

            // The grid covers the tile plus a margin, so light refracted across the tile border
            // comes in from the other side (the waves are periodic, the result tiles seamlessly).
            float2 source = -_WC_GridParams.y + cell * _WC_GridParams.z;
            float2 target = source + _WC_DrawParams.x * WaveGradient(source);

            Varyings o;
            o.positionCS = float4(target * 2.0 - 1.0, 0.5, 1.0);
            o.source = source;
            return o;
        }

        float4 Frag(Varyings i) : SV_Target
        {
            // Source area covered by one output pixel. Output pixel area is (1 / size)^2,
            // so the light concentration is sourceArea * size^2.
            float2 dx = ddx(i.source);
            float2 dy = ddy(i.source);
            float sourceArea = abs(dx.x * dy.y - dx.y * dy.x);
            float size = _WC_DrawParams.z;
            float intensity = min(sourceArea * size * size, _WC_DrawParams.y);
            return float4(intensity.xxx, 1.0);
        }
        ENDHLSL

        Pass
        {
            Name "RGB"
            ColorMask RGB
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }

        Pass
        {
            Name "R"
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }

        Pass
        {
            Name "G"
            ColorMask G
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }

        Pass
        {
            Name "B"
            ColorMask B
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }
    Fallback Off
}
