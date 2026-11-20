// EOSAT-1 tutorial screen: shows the "screenshot" render texture, keeps one area sharp
// (rectangle or ellipse) and blurs + darkens everything else, with a pulsing outline.
// Lives in a Resources folder so it is always included in builds (TutorialController finds it by name).
Shader "EOSAT/TutorialScreen"
{
    Properties
    {
        _MainTex ("Screenshot", 2D) = "black" {}
        _Center ("Highlight centre (uv)", Vector) = (0.5, 0.5, 0, 0)
        _HalfSize ("Highlight half size (uv)", Vector) = (0.5, 0.5, 0, 0)
        _Shape ("0 = rectangle, 1 = ellipse", Float) = 0
        _Focus ("0 = everything sharp, 1 = highlight", Float) = 0
        _ShowImage ("0 = plain background (text pages)", Float) = 1
        _BlurMip ("Blur strength (mip level)", Float) = 4
        _Dim ("Brightness outside", Float) = 0.4
        _Feather ("Soft edge (uv)", Float) = 0.006
        _Aspect ("Width / height", Float) = 1.7777
        _BorderColor ("Outline colour", Color) = (1, 0.82, 0.2, 1)
        _Background ("Page background", Color) = (0.03, 0.05, 0.09, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Cull Off
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float4 _Center, _HalfSize, _BorderColor, _Background;
            float _Shape, _Focus, _ShowImage, _BlurMip, _Dim, _Feather, _Aspect;

            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };   // stereo: both eyes in VR

            v2f vert (appdata_base v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                if (_ShowImage < 0.5) return _Background;

                float2 uv = i.uv;
                float4 sharp = tex2D(_MainTex, uv);
                if (_Focus < 0.5) return float4(sharp.rgb, 1);

                // soft blur: average of 4 samples from a small mip level of the screenshot
                float2 t = _MainTex_TexelSize.xy * exp2(_BlurMip) * 0.75;
                float4 blur = (tex2Dlod(_MainTex, float4(uv + float2( t.x,  t.y), 0, _BlurMip)) +
                               tex2Dlod(_MainTex, float4(uv + float2(-t.x,  t.y), 0, _BlurMip)) +
                               tex2Dlod(_MainTex, float4(uv + float2( t.x, -t.y), 0, _BlurMip)) +
                               tex2Dlod(_MainTex, float4(uv + float2(-t.x, -t.y), 0, _BlurMip))) * 0.25;

                // distance outside the highlight (in height units, aspect-corrected)
                float2 d = uv - _Center.xy;
                float outside;
                if (_Shape > 0.5)
                {
                    float e = length(d / max(_HalfSize.xy, 1e-4));
                    outside = max(0, e - 1) * min(_HalfSize.x * _Aspect, _HalfSize.y);
                }
                else
                {
                    float2 q = abs(d) - _HalfSize.xy;
                    outside = length(max(q, 0) * float2(_Aspect, 1));
                }

                float inside = 1 - smoothstep(0, _Feather, outside);
                float3 col = lerp(blur.rgb * _Dim, sharp.rgb, inside);

                // pulsing outline just outside the sharp area
                float pulse = 0.55 + 0.45 * sin(_Time.y * 4);
                float ring = smoothstep(0.0, 0.002, outside) * (1 - smoothstep(0.005, 0.009, outside));
                col = lerp(col, _BorderColor.rgb, ring * pulse);
                return float4(col, 1);
            }
            ENDCG
        }
    }
}
