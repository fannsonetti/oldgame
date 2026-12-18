// The whole planet as one mesh whose vertices slide from flat ground to a sphere. Flat positions come from the mesh; the sphere position
// is made here from each vertex's unit direction, so that it can follow the camera every frame. See OrbitalView.cs.
Shader "Primal/Orbital Surface"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "UnityLightingCommon.cginc"

            float4 _AxisE, _AxisU, _AxisN; // the sphere's east, up and north at the focus, as seen from local axes (rows of the rotation)
            float4 _Focus;                 // xyz: the flat ground point under the camera, w: its height above the sea in metres
            float4 _Morph;                 // x: blend 0..1, y: sphere radius used now

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; fixed4 color : COLOR; float4 dir : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 color : COLOR; float3 normal : TEXCOORD0; };

            v2f vert(appdata v)
            {
                float3 d = v.dir.xyz; float h = v.dir.w;
                float3 q = float3(dot(_AxisE.xyz, d), dot(_AxisU.xyz, d), dot(_AxisN.xyz, d));
                float3 up = float3(0, 1, 0);
                // the point of the sphere under the focus stays where the flat ground is: the camera keeps its height above it
                float3 sphere = _Focus.xyz + _Morph.y * (q - up) + h * q - _Focus.w * up;
                float3 p = lerp(v.vertex.xyz, sphere, _Morph.x);
                v2f o; o.pos = UnityObjectToClipPos(float4(p, 1)); o.color = v.color; o.normal = normalize(lerp(v.normal, q, _Morph.x));
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float lit = saturate(dot(normalize(i.normal), _WorldSpaceLightPos0.xyz));
                return fixed4(i.color.rgb * (UNITY_LIGHTMODEL_AMBIENT.rgb + _LightColor0.rgb * lit), 1);
            }
            ENDCG
        }
    }
}
