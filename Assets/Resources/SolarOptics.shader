Shader "Hidden/Primal/Solar Optics"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _Bloom ("Bloom", 2D) = "black" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex, _Bloom;
        float4 _MainTex_TexelSize, _BlurDirection, _Sun;
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                float3 c = tex2D(_MainTex, i.uv).rgb;
                float brightness = max(c.r, max(c.g, c.b));
                return float4(c * saturate((brightness - 1) / max(brightness, .001)), 1);
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                float3 c = tex2D(_MainTex, i.uv).rgb * .4;
                c += (tex2D(_MainTex, i.uv + _BlurDirection * 1.5).rgb + tex2D(_MainTex, i.uv - _BlurDirection * 1.5).rgb) * .24;
                c += (tex2D(_MainTex, i.uv + _BlurDirection * 3.5).rgb + tex2D(_MainTex, i.uv - _BlurDirection * 3.5).rgb) * .06;
                return float4(c, 1);
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                float3 base = tex2D(_MainTex, i.uv).rgb;
                float3 bloom = tex2D(_Bloom, i.uv).rgb * .45;
                float inside = step(0,_Sun.x)*step(_Sun.x,1)*step(0,_Sun.y)*step(_Sun.y,1);
                // The resolved image carries terrain, celestial and cloud occlusion.
                float3 sample = tex2D(_MainTex, saturate(_Sun.xy)).rgb;
                float visible = saturate((min(sample.r, min(sample.g,sample.b)) - 1) * 5) * inside * _Sun.z;
                float2 aspect = float2(_ScreenParams.x / _ScreenParams.y, 1);
                float r = length((i.uv - _Sun.xy) * aspect);
                float2 ghost = .5 + (.5 - _Sun.xy) * .48;
                float g = length((i.uv - ghost) * aspect);
                float glare = (exp(-r * 19) * .16 + exp(-r * 55) * .24 + exp(-g * 85) * .025) * visible * _Sun.w;
                float3 result = base + bloom + float3(1,.88,.67) * glare;
                // Compress only values above display white; dark detail stays untouched.
                result = min(result, 1);
                return float4(result, 1);
            }
            ENDCG
        }
    }
}
