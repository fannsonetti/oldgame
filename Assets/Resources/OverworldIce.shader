// Ice of overworld planets: PS1 Lit's light, fog and dither, with wind-packed snow, old blue ice and cracks drawn at places on the planet,
// in 6 cm pixels. Vertex alpha is the kind: 0 lake, .5 pack, 1 shelf. The mesh comes from Primal.Planet.PlanetGround.Ice.
Shader "Primal/Overworld Ice"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            #include "../Primal/Shaders/PS1Common.cginc"
            #include "../Primal/Shaders/TerrainSurface.cginc"
            float4 _LightColor0;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 light : TEXCOORD0;   // rgb = ambient and fire, a = fog
                float4 sun : TEXCOORD1;     // rgb = directional light, a = fog toward sun
                float4 screen : TEXCOORD2;
                float3 world : TEXCOORD3;
                float2 kind : TEXCOORD4;    // the kind of ice, and 1 on level ice to 0 on a wall
                SHADOW_COORDS(5)
            };

            v2f vert (appdata v)
            {
                v2f o;
                float3 wpos = mul(unity_ObjectToWorld, v.vertex).xyz, n = UnityObjectToWorldNormal(v.normal);
                float4 clip = PS1Snap(mul(UNITY_MATRIX_VP, float4(wpos, 1)));
                o.pos = clip; o.world = wpos; o.kind = float2(v.color.a, n.y);
                o.light.rgb = PrimalGroundAmbient(wpos, n);
                o.light.a = PS1Fog(distance(wpos, _WorldSpaceCameraPos), 1);
                o.sun.rgb = _LightColor0.rgb * saturate(dot(n, _WorldSpaceLightPos0.xyz)) * PrimalCloudShadow(wpos);
                float toSun = saturate(dot(normalize(wpos.xz - _WorldSpaceCameraPos.xz + 1e-4), normalize(_WorldSpaceLightPos0.xz + 1e-4)));
                o.sun.a = toSun * toSun * toSun * _PS1_SunFog.a;
                o.screen = ComputeScreenPos(clip);
                TRANSFER_SHADOW(o);
                return o;
            }

            // A crack runs where broad noise passes its middle: thin, winding, and never ending in a dot. Width in metres.
            float Crack(float2 p, float size, float width) { return 1 - smoothstep(width * .5, width, abs(PrimalValueNoise(p / size) - .5) * size * .6); }

            float3 Surface(float2 place, float kind, float away)
            {
                float lake = saturate(1 - kind * 2), shelf = saturate(kind * 2 - 1), near = saturate(1 - away / 70), mid = saturate(1 - away / 220);
                float2 p = (floor(place * 16) + .5) / 16;                        // pixels on the ground
                float2 wind = float2(p.x * .8 + p.y * .6, p.y * .8 - p.x * .6);  // the prevailing wind lays all drifts one way
                float grit = PrimalHash(p * 16, 5) - .5;
                // snow in long drifts, with old ice bare between them: most on shelves, least on lakes
                float drift = PrimalValueNoise(wind / float2(23, 8)) * .6 + PrimalValueNoise(wind / float2(6, 1.9) + 31) * .4 + PrimalValueNoise(p / 71 + 7) * .5 - .25;
                float snow = smoothstep(-.05, .05, drift - lerp(lerp(.45, .60, lake), .27, shelf) + grit * .09 * near);
                float old = PrimalValueNoise(p / 13 + 17);
                float3 ice = lerp(lerp(float3(.44, .62, .71), float3(.30, .50, .62), old), lerp(float3(.13, .27, .35), float3(.21, .37, .44), old), lake);
                ice *= 1 + grit * .12 * near;
                float ripple = PrimalValueNoise(wind / float2(2.6, .34) + 3) - .5; // the wind's small ridges
                float3 white = lerp(float3(.72, .79, .85), float3(.80, .84, .87), old) * (1 + (ripple * .16 + grit * .05) * near);
                float3 col = lerp(ice, white, snow);
                // the pack is cracked dark, a lake's clear ice white, and a shelf only by a few long rifts
                float2 bent = p + (PrimalValueNoise(p / 2.3) - .5) * 1.3;
                float broad = Crack(bent + 53, 27, .16) * mid, fine = Crack(bent, 7, .07) * near;
                col = lerp(col, float3(.12, .25, .33), broad * lerp(.8, .55, shelf) * (1 - lake));
                col = lerp(col, float3(.24, .40, .49), fine * .6 * (1 - lake) * (1 - shelf) * (1 - .6 * snow));
                return lerp(col, float3(.62, .74, .80), max(broad, fine) * .7 * lake * (1 - .7 * snow));
            }

            // Broken ice shows its age: blue, in uneven layers.
            float3 Wall(float3 world)
            {
                float2 p = floor(float2((world.x + world.z) * 6, world.y * 12)) / 12;
                float layer = PrimalValueNoise(float2(p.x * .15, p.y * 2.3)), grit = PrimalHash(p * 12, 9) - .5;
                return lerp(float3(.26, .47, .60), float3(.62, .75, .82), layer) * (1 + grit * .1);
            }

            // Snow throws back nearly all light, far more than the picture can hold: its brightest is kept under white, and half the sun's yellow is taken out.
            float3 Calm(float3 lit)
            {
                float l = dot(lit, float3(.299, .587, .114)); return lerp(lit, l * float3(.95, 1, 1.07), .55) / (1 + .5 * l);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 col = i.kind.y < .35 ? Wall(i.world) : Surface(PrimalPlace(i.world.xz), i.kind.x, distance(i.world, _WorldSpaceCameraPos));
                col *= Calm(i.light.rgb + i.sun.rgb * SHADOW_ATTENUATION(i));
                col = lerp(lerp(_PS1_FogColor.rgb, _PS1_SunFog.rgb, i.sun.a), col, i.light.a);
                float2 pixel = i.screen.xy / i.screen.w * _ScreenParams.xy;
                return fixed4(PS1Quantize(col, pixel), 1);
            }
            ENDCG
        }
    }
    Fallback "Hidden/Primal/Depth Caster"
}
