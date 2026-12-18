// The planet's globe (PlanetGlobe.cs, OrbitalView.cs). Every vertex knows its place on the unit sphere, its height, and its canonical place on
// the flat plan. Near the player it is drawn where the flat game draws that place (the copy nearest the player), far away where it lies on the
// sphere, with a smooth band between: the planet as a whole stays a sphere and only its middle is flat. Where two copies of a place are about
// equally near (around a fold point), the ground goes to the sphere, which has only one, so nothing can tear. Lit like Legacy Diffuse, which the
// streamed ground and the far ground use, so the two never differ in light or colour.
Shader "Primal/Orbital Surface"
{
    Properties
    {
        _MainTex ("Colours", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "UnityLightingCommon.cginc"

            sampler2D _MainTex; float4 _Color;
            float4 _AxisE, _AxisU, _AxisN; // the planet's axes in local space: rows of the turn from the planet to local axes at the player
            float4 _Centre;                // xyz: the sphere's middle in local space
            float4 _Radius;                // x: sphere radius now, y: the plan's period, z: the frame's sign (-1 where its ground lies half-turned), w: metres flat land sinks under the tiles
            float4 _Anchor;                // xy: the player's place on the unfolded plane, zw: the player's local x and z
            float4 _Flat;                  // x: flat out to here, y: sphere from here, z: width of the band where two copies come close, w: the sea's local height
            float4 _Look;                  // x: how far towards space (atmosphere rim), y: land is cut away inside this many metres (0: never), for the tiles
            float4 _Atmo;                  // the air's colour

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 tangent : TANGENT; float4 place : TEXCOORD0; float2 uv : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 normal : TEXCOORD1; float3 world : TEXCOORD2; float3 flat : TEXCOORD3; };

            v2f vert(appdata v)
            {
                float3 d = normalize(v.vertex.xyz); float h = v.place.z, sea = v.tangent.w;
                float3 q = float3(dot(_AxisE.xyz, d), dot(_AxisU.xyz, d), dot(_AxisN.xyz, d));
                float3 sphere = _Centre.xyz + q * (_Radius.x + h);
                float3 ns = float3(dot(_AxisE.xyz, v.normal), dot(_AxisU.xyz, v.normal), dot(_AxisN.xyz, v.normal));
                // the nearest and second nearest copy of this place on the plane: slid by whole periods, or half-turned and slid
                float P = _Radius.y; float2 a = _Anchor.xy, best = 0; float b1 = 1e20, b2 = 1e20, turned = 0;
                [unroll] for (int s = 0; s < 2; s++)
                {
                    float2 base = s == 0 ? v.place.xy : -v.place.xy; float2 k = floor((a - base) / P + .5);
                    [unroll] for (int j = -1; j <= 1; j++)
                        [unroll] for (int i = -1; i <= 1; i++)
                        {
                            float2 c = base + P * (k + float2(i, j)); float2 o = c - a; float dd = dot(o, o);
                            if (dd < b1) { b2 = b1; b1 = dd; best = c; turned = s; } else if (dd < b2) b2 = dd;
                        }
                }
                float d1 = sqrt(b1), d2 = sqrt(b2);
                float w = smoothstep(_Flat.x, _Flat.y, d1); w = max(w, 1 - saturate((d2 - d1) / _Flat.z));
                float2 off = (best - a) * _Radius.z;
                float3 flat = float3(_Anchor.z + off.x, _Flat.w + h - _Radius.w * (1 - sea), _Anchor.w + off.y);
                float3 nf = v.tangent.xyz; nf.xz *= (turned > .5 ? -1 : 1) * _Radius.z;
                v2f o; o.world = lerp(flat, sphere, w); o.normal = normalize(lerp(nf, ns, w));
                o.pos = UnityWorldToClipPos(float4(o.world, 1)); o.uv = v.uv; o.flat = float3(d1, w, sea);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                if (_Look.y > 0 && i.flat.z < .5 && i.flat.x < _Look.y && i.flat.y < .02) discard; // the streamed tiles draw the land here
                float3 n = normalize(i.normal), L = normalize(_WorldSpaceLightPos0.xyz), V = normalize(_WorldSpaceCameraPos - i.world);
                float3 albedo = tex2D(_MainTex, i.uv).rgb * _Color.rgb;
                float3 c = albedo * (ShadeSH9(float4(n, 1)) + _LightColor0.rgb * saturate(dot(n, L)));
                c += _LightColor0.rgb * pow(saturate(dot(n, normalize(L + V))), 90) * .3 * saturate(i.flat.z); // the sun glints on the sea
                // seen from space, the air thickens toward the planet's edge, lit where the sun is
                float3 up = normalize(i.world - _Centre.xyz); float rim = 1 - saturate(dot(up, V));
                c = lerp(c, _Atmo.rgb * saturate(dot(up, L) * 1.4 + .35), rim * rim * rim * _Look.x * .7);
                return fixed4(c, 1);
            }
            ENDCG
        }
    }
}
