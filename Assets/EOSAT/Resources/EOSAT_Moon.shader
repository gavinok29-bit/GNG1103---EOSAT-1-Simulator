// EOSAT/Moon — the Moon with the same surface as the start screen's procedural Moon material
// (Parallel Cascades "Moon Lite": a double-warped fractal noise over the sphere picks a colour from
// the Moon Gradient texture, then the colour saturation is applied), but lit by the Sun's direction
// (_SunDir, set by MoonPlacer) rather than the scene's light. The simulator dims its light while the
// satellite is in Earth's shadow; the real Moon stays sunlit, with its true phase.
Shader "EOSAT/Moon"
{
    Properties
    {
        _Color_Gradient_Texture ("Colour gradient (as Moon Lite)", 2D) = "grey" {}
        _Color_Saturation ("Colour saturation", Float) = 0.4
        _Surface_Noise_Scale ("Surface noise scale", Float) = 1.825
        _Randomization_Offset ("Randomization offset", Vector) = (0, 0, 0, 0)
        _Filtering_Detail_Level ("Filtering detail level", Float) = 1
        _SunDir ("Direction to the Sun (world)", Vector) = (0, 0, 1, 0)
        _Earthshine ("Earthshine on the dark side", Range(0, 0.2)) = 0.025
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "Moon"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/ParallelCascades/ProceduralShaders/HLSL/DoubleWarp.hlsl"

            TEXTURE2D(_Color_Gradient_Texture);
            SAMPLER(sampler_Color_Gradient_Texture);

            CBUFFER_START(UnityPerMaterial)
                float4 _Color_Gradient_Texture_ST;
                float _Color_Saturation, _Surface_Noise_Scale, _Filtering_Detail_Level;
                float4 _Randomization_Offset;
                float4 _SunDir;
                half _Earthshine;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionOS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.positionOS = v.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // as the Moon Lite shader graph: object position, normalised -> DoubleWarp sub-graph
                // (6 layers, persistence 0.4, lacunarity 2) -> gradient texture -> saturation
                float n;
                doubleWarp_filtered_float(normalize(i.positionOS), _Randomization_Offset.xyz, 6, 0.4, 2.0,
                                          _Surface_Noise_Scale, _Filtering_Detail_Level, n);
                half3 albedo = SAMPLE_TEXTURE2D(_Color_Gradient_Texture, sampler_Color_Gradient_Texture, float2(n, n)).rgb;
                half luma = dot(albedo, half3(0.2126729, 0.7151522, 0.0721750));
                albedo = luma.xxx + _Color_Saturation * (albedo - luma.xxx);

                float lambert = saturate(dot(normalize(i.normalWS), normalize(_SunDir.xyz)));
                return half4(albedo * (lambert + _Earthshine), 1);
            }
            ENDHLSL
        }
    }
}
