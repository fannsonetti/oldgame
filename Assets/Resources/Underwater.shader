// Full-screen underwater filter (PS1Renderer): a slow swell, a blue-green cast, and murk that closes in with distance.
Shader "Hidden/Primal/Underwater"
{
    Properties { _MainTex ("Source", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; sampler2D_float _CameraDepthTexture;
            float4 _Submerged; // metres under, daylight 0..1, seconds
            fixed4 frag(v2f_img i) : SV_Target
            {
                float2 uv = i.uv + float2(sin(i.uv.y * 23 + _Submerged.z * 1.7), cos(i.uv.x * 19 + _Submerged.z * 1.3)) * .003;
                float3 col = tex2D(_MainTex, uv).rgb * float3(.55, .86, .84);
                float distance = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uv));
                float murk = 1 - exp(-distance * (.13 + .03 * saturate(_Submerged.x / 2)));
                float3 water = float3(.07, .22, .23) * _Submerged.y * lerp(1, .6, saturate(_Submerged.x / 4));
                col = lerp(col, water, saturate(murk));
                float2 edge = i.uv - .5;
                col *= 1 - dot(edge, edge) * .5;
                float dither = frac(52.9829189 * frac(dot(floor(i.pos.xy), float2(.06711056, .00583715))));
                return fixed4(floor(col * 48 + dither) / 48, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
