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
            float4 _Waterline; // metres under at the picture's middle, and the change from edge to edge across and up it
            float4 _Submerged; // metres under, daylight 0..1, seconds
            fixed4 frag(v2f_img i) : SV_Target
            {
                float below = _Waterline.x + _Waterline.y * (i.uv.x - .5) + _Waterline.z * (i.uv.y - .5) + sin(i.uv.x * 21 + _Submerged.z * 2.3) * .004;
                float wet = smoothstep(-.015, .035, below); // the surface wets the lens from below: no switch from air to water
                float3 dry = tex2D(_MainTex, i.uv).rgb;
                if (wet <= 0) return fixed4(dry, 1);
                float depth = max(_Submerged.x, 0);
                float2 uv = i.uv + wet * float2(sin(i.uv.y * 23 + _Submerged.z * 1.7), cos(i.uv.x * 19 + _Submerged.z * 1.3)) * .003;
                float3 col = tex2D(_MainTex, uv).rgb * float3(.55, .86, .84);
                float distance = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uv));
                float murk = 1 - exp(-distance * (.095 + .03 * saturate(depth / 2)));
                float3 water = float3(.07, .22, .23) * _Submerged.y * lerp(1, .6, saturate(depth / 4)) * lerp(1, .45, saturate((depth - 4) / 20)); // daylight fades on the way down
                col = lerp(col * lerp(1, .6, saturate(depth / 22)), water, saturate(murk));
                float2 edge = i.uv - .5;
                col *= 1 - dot(edge, edge) * .5;
                float dither = frac(52.9829189 * frac(dot(floor(i.pos.xy), float2(.06711056, .00583715))));
                col = floor(col * 48 + dither) / 48;
                float edgeLine = saturate(1 - abs(below - .01) / .012) * (1 - saturate(depth * 2.5)); // a pale line where the water meets the lens
                return fixed4(lerp(dry, col, wet) + edgeLine * .12 * _Submerged.y, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
