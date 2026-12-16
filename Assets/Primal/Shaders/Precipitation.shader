Shader "Primal/Precipitation"
{
    // Rain streaks, snow flakes, splashes and lightning: unlit, alpha blended, faded by the world fog and banded like the rest.
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Colour", Color) = (1,1,1,1)
        _Unfogged ("Ignore fog (lightning)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "PS1Common.cginc"

            sampler2D _MainTex; float4 _MainTex_ST; float4 _Color; float _Unfogged;
            struct v2f { float4 position : SV_POSITION; float2 uv : TEXCOORD0; float4 tint : COLOR; float4 screen : TEXCOORD1; float fog : TEXCOORD2; };

            v2f vert(float4 vertex : POSITION, float2 uv : TEXCOORD0, float4 tint : COLOR)
            {
                v2f o;
                o.position = UnityObjectToClipPos(vertex);
                o.uv = TRANSFORM_TEX(uv, _MainTex);
                o.tint = tint * _Color;
                o.screen = ComputeScreenPos(o.position);
                o.fog = max(PS1Fog(length(UnityObjectToViewPos(vertex)), 1), _Unfogged);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float4 c = tex2D(_MainTex, i.uv) * i.tint;
                c.rgb = lerp(_PS1_FogColor.rgb, c.rgb, i.fog);
                c.a *= lerp(.35, 1, i.fog);
                return float4(PS1Quantize(c.rgb, i.screen.xy / i.screen.w * _ScreenParams.xy), c.a);
            }
            ENDCG
        }
    }
}
