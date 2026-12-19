// The air round a planet's globe, seen from above it (OrbitalView.cs): a glow along the edge, as thick as the air the eye looks through, lit on
// the sun's side. Drawn on the inside of a sphere a little larger than the globe, added over what is behind it.
Shader "Primal/Orbital Atmosphere"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Front ZWrite Off Blend One One ColorMask RGB
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Centre;  // xyz: the globe's middle
            float4 _Radii;   // x: the globe, y: the top of the air, z: how much air to draw (0 on the ground, 1 in space)
            float4 _Atmo;
            float4 _OrbitalSun;

            struct v2f { float4 pos : SV_POSITION; float3 world : TEXCOORD0; };
            v2f vert(float4 vertex : POSITION) { v2f o; o.world = mul(unity_ObjectToWorld, vertex).xyz; o.pos = UnityWorldToClipPos(float4(o.world, 1)); return o; }

            fixed4 frag(v2f i) : SV_Target
            {
                float3 ro = _WorldSpaceCameraPos - _Centre.xyz, rd = normalize(i.world - _WorldSpaceCameraPos);
                float tc = -dot(ro, rd), b2 = dot(ro, ro) - tc * tc, top = _Radii.y * _Radii.y, ground = _Radii.x * _Radii.x;
                if (b2 >= top) return 0;
                float halfChord = sqrt(top - b2), t0 = max(0, tc - halfChord), t1 = tc + halfChord;
                if (b2 < ground) { float tp = tc - sqrt(ground - b2); if (tp > 0) t1 = min(t1, tp); }
                float thick = saturate(max(0, t1 - t0) / (2 * sqrt(top - ground)));
                float3 mid = ro + rd * (.5 * (t0 + t1));
                float lit = smoothstep(-.06, .55, dot(normalize(mid), _OrbitalSun.xyz));
                return fixed4(_Atmo.rgb * thick * thick * lit * _Radii.z * .58, 1);
            }
            ENDCG
        }
    }
}
