// Lays the feature-video captions over a frame (FeatureVideoDirector).
// _Black / _White are the caption layer rendered over black and over white; the difference gives
// each pixel's coverage, so no alpha channel is needed from the render pipeline.
Shader "Hidden/EOSAT/CaptionComposite"
{
    Properties
    {
        _MainTex ("Scene", 2D) = "black" {}
        _Black ("Captions over black", 2D) = "black" {}
        _White ("Captions over white", 2D) = "white" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Black, _White;
            fixed4 frag(v2f_img i) : SV_Target
            {
                float3 s = tex2D(_MainTex, i.uv).rgb;
                float3 b = tex2D(_Black, i.uv).rgb;
                float3 w = tex2D(_White, i.uv).rgb;
                float a = saturate(1.0 - dot(w - b, float3(0.3333, 0.3333, 0.3334)));
                return float4(b + s * (1.0 - a), 1.0);
            }
            ENDCG
        }
    }
}
