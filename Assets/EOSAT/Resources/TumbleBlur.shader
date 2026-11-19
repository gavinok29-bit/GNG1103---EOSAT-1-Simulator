// Strong full-screen blur used while the satellite tumbles (TumbleBlurFeature / TumbleWarning).
// Only pixels farther than _TumbleBlurStart are blurred (fully from _TumbleBlurEnd), so the warning
// card and anything else close to your eyes stays sharp. Samples on near objects are left out of
// the average, so the sharp card doesn't smear into the blurred background.
Shader "Hidden/EOSAT/TumbleBlur"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off Blend Off

        Pass
        {
            Name "TumbleBlur"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            float _TumbleBlurRadius;   // fraction of the screen height
            float _TumbleBlurStart;    // metres
            float _TumbleBlurEnd;      // metres

            #define TAPS 48

            float Depth(float2 uv)
            {
                return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 centre = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);

                float k = saturate((Depth(uv) - _TumbleBlurStart) / max(0.001, _TumbleBlurEnd - _TumbleBlurStart));
                if (k <= 0.001 || _TumbleBlurRadius <= 0.0) return centre;

                float2 radius = float2(_TumbleBlurRadius * _ScreenParams.y / _ScreenParams.x, _TumbleBlurRadius) * k;
                half3 sum = centre.rgb;
                float weight = 1.0;
                [unroll]
                for (int i = 1; i < TAPS; i++)
                {
                    // golden-angle spiral: even coverage of a disc with few samples
                    float a = i * 2.39996323;
                    float r = sqrt(i / (float)TAPS);
                    float2 suv = clamp(uv + float2(cos(a), sin(a)) * r * radius, 0.0, 1.0);
                    float w = Depth(suv) > _TumbleBlurStart ? 1.0 : 0.0;
                    sum += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, suv).rgb * w;
                    weight += w;
                }
                return half4(sum / weight, centre.a);
            }
            ENDHLSL
        }
    }
}
