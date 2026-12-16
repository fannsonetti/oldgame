// Unlit PS1 pass for the sky dome (vertex-colour gradient) and additive fire/ember/smoke particles.
Shader "Primal/PS1 Unlit"
{
    Properties
    {
        _EmissionMask ("Emission Mask", 2D) = "black" {}
        _MaskedEmission ("Masked Emission", Float) = 0
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _FogScale ("Fog Distance Scale", Float) = 0
        _AlphaToColor ("Multiply RGB by Alpha (additive)", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src Blend", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst Blend", Float) = 0
        [Enum(Off,0,On,1)] _ZWrite ("ZWrite", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]
            Cull [_Cull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "PS1Common.cginc"

            sampler2D _MainTex, _EmissionMask; float _MaskedEmission; float4 _MainTex_ST; float4 _Color; float _FogScale, _AlphaToColor, _Cutoff;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; float4 screen : TEXCOORD1; float fog : TEXCOORD2; };

            v2f vert (appdata v)
            {
                v2f o;
                float3 wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = PS1Snap(UnityWorldToClipPos(wpos));
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color * _Color;
                o.screen = ComputeScreenPos(o.pos);
                o.fog = _FogScale > 0 ? PS1Fog(distance(wpos, _WorldSpaceCameraPos), _FogScale) : 1;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 tex = tex2D(_MainTex, i.uv);
                fixed4 c = tex * i.color;
                if (_MaskedEmission > 0) c.rgb += tex.rgb * tex2D(_EmissionMask, i.uv).r * _MaskedEmission;
                clip(c.a - _Cutoff);
                c.rgb *= lerp(1, c.a, _AlphaToColor); // additive particles fade by alpha
                c.rgb *= i.fog; // additive particles fade out into fog
                float2 pixel = i.screen.xy / i.screen.w * _ScreenParams.xy;
                c.rgb = PS1Quantize(c.rgb, pixel);
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
