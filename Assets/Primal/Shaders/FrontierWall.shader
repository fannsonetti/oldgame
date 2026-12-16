// The Early Access frontier (EarlyAccessFrontier): a see-through cyan world border, dense diagonal stripes in hard pixels.
// The pixel grid itself slides, so the motion is smooth, not a pixel at a time.
// Invisible beyond _FadeFar metres from the camera, fully drawn at _FadeNear. uv.x = metres along the wall, uv.y = metres up.
Shader "Primal/Frontier Wall"
{
    Properties
    {
        _Color ("Line colour", Color) = (0,.95,1,.7)
        _Fill ("Sheet tint (alpha)", Range(0,.4)) = .16
        _Texels ("Pixels per metre", Float) = 12
        _Spacing ("Line spacing (m)", Float) = 1.1666667
        _Width ("Line width incl. fade (share of spacing)", Range(.02,.8)) = .6428571
        _Speed ("Scroll (lines per second)", Float) = .2571429
        _FadeNear ("Fully visible within (m)", Float) = 5
        _FadeFar ("Invisible beyond (m)", Float) = 26
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off Lighting Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color; float _Fill, _Texels, _Spacing, _Width, _Speed, _FadeNear, _FadeFar;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 world : TEXCOORD1; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.world = mul(unity_ObjectToWorld, v.vertex).xyz; return o; }
            fixed4 frag (v2f i) : SV_Target
            {
                float near = 1 - smoothstep(_FadeNear, _FadeFar, distance(i.world, _WorldSpaceCameraPos));
                clip(near - .001);
                // scrolled before it is cut into pixels, so the pixels glide
                float2 uv = i.uv + float2(0, frac(_Time.y * _Speed) * _Spacing);
                float2 cell = floor(uv * _Texels);
                float p = frac((cell.x + cell.y + .5) / (_Spacing * _Texels));
                // solid on the leading (lower) edge, fading pixel step by pixel step into the sheet behind it
                float a = lerp(_Fill, _Color.a, saturate((1 - p / _Width) * 1.5) * step(p, _Width));
                return fixed4(_Color.rgb, a * near * near);
            }
            ENDCG
        }
    }
}
