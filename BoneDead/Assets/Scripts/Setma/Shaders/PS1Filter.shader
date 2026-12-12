Shader "BoneDead/Setma/PS1 Filter"
{
    Properties
    {
        _Strength ("Shakal Strength (0 = off)", Range(0, 1)) = 1
        _PixelHeight ("Virtual Height (lower = bigger pixels)", Range(80, 720)) = 240
        _ColorSteps ("Color Steps Per Channel", Range(4, 64)) = 32
        _DitherAmount ("Ordered Dithering", Range(0, 1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "PS1Filter"
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Strength;
                float _PixelHeight;
                float _ColorSteps;
                float _DitherAmount;
            CBUFFER_END

            float Bayer4(uint2 pixel)
            {
                static const float bayerValues[16] = {
                    0, 8, 2, 10,
                    12, 4, 14, 6,
                    3, 11, 1, 9,
                    15, 7, 13, 5
                };
                return (bayerValues[(pixel.y & 3u) * 4u + (pixel.x & 3u)] + 0.5) / 16.0 - 0.5;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 original = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                if (_Strength <= 0.0001) return original;

                float height = min(max(80.0, round(_PixelHeight)), _BlitTexture_TexelSize.w);
                float aspect = _BlitTexture_TexelSize.z / max(1.0, _BlitTexture_TexelSize.w);
                float2 grid = float2(max(1.0, round(height * aspect)), height);
                float2 cell = floor(uv * grid);
                float2 snappedUV = (cell + 0.5) / grid;
                float3 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, snappedUV).rgb;

                // Quantize display-space colors so dark dungeon details remain readable.
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    color = LinearToSRGB(max(color, 0.0));
                #endif
                float steps = max(3.0, round(_ColorSteps) - 1.0);
                float offset = Bayer4((uint2)cell) * _DitherAmount / steps;
                color = round(saturate(color + offset) * steps) / steps;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    color = SRGBToLinear(color);
                #endif
                return half4(lerp(original.rgb, color, saturate(_Strength)), original.a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
