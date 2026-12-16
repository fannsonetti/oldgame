// The world map with its fog of war (MapPanel): explored ground shows the painted map, the rest is blank, darkened hide.
// _Fog is the explored mask (Alpha8, bilinear) so the edge of the known world is soft; the hide's own grain roughens it.
Shader "Primal/UI Map Fog"
{
    Properties
    {
        [PerRendererData] _MainTex ("Painted map", 2D) = "white" {}
        _Blank ("Blank hide", 2D) = "white" {}
        _Fog ("Explored mask", 2D) = "black" {}
        _Ink ("Edge ink", Color) = (.19,.12,.07,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Blank, _Fog; float4 _MainTex_ST; fixed4 _Ink;
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.color = v.color; o.uv = TRANSFORM_TEX(v.uv, _MainTex); return o; }
            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 map = tex2D(_MainTex, i.uv), blank = tex2D(_Blank, i.uv);
                float grain = dot(blank.rgb, float3(.3, .59, .11)); // the hide's own mottling breaks the edge up
                float known = smoothstep(.32, .68, tex2D(_Fog, i.uv).a + (grain - .3) * .35);
                fixed4 c = lerp(blank, map, known);
                c.rgb = lerp(c.rgb, _Ink.rgb, known * (1 - known) * 1.1); // a faint charcoal rim where the drawing stops
                return c * i.color;
            }
            ENDCG
        }
    }
}
