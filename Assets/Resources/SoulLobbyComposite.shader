Shader "Primal/Soul Lobby Composite"
{
    Properties
    {
        _MainTex ("Camera image", 2D) = "black" {}
        _Opacity ("Brightness", Range(0, 1)) = 1
        _DiskRadius ("Globe radius in UV", Float) = 0.42
        _SunDirection ("Sun direction", Vector) = (0, 1, -1, 0)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Opaque" }
        Cull Off
        Blend One OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma multi_compile_local __ SOUL_LOBBY_GLOBE
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Opacity, _DiskRadius;
            float4 _SunDirection;

            float4 frag(v2f_img i) : SV_Target
            {
                float4 image = tex2D(_MainTex, i.uv);
                #if defined(SOUL_LOBBY_GLOBE)
                    float2 fromCentre = (i.uv - .5) / _DiskRadius;
                    float radius = length(fromCentre);
                    float3 horizon = normalize(float3(fromCentre, -.25));
                    float daylight = smoothstep(-.16, .8, dot(horizon, _SunDirection.xyz));
                    float edge = max(0, radius - 1);
                    float glow = smoothstep(.985, 1, radius) * exp(-edge * 63) * (1 - smoothstep(.075, .12, edge));
                    image.rgb += float3(.11, .35, .69) * glow * (.05 + .55 * daylight) * (1 - image.a);
                    return float4(image.rgb * _Opacity, saturate(image.a + glow));
                #endif
                return float4(image.rgb * _Opacity, 1);
            }
            ENDCG
        }
    }
}
