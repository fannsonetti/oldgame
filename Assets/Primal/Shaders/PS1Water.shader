// PS1 water: snapped vertices, per-vertex fog, world-space texels, dithered 15-bit output, stepped alpha.
// Surfaces: vertex colour r = depth (only used off the terrain), g = 1 - foam, b = flow speed; uv2 = flow direction (zero = still).
// Over the terrain, depth comes per pixel from the terrain heightmap: _DepthRange is then the metres over which the water darkens.
// White vertex colour therefore reads as deep, foamless, calm water (the older river and lake ribbons).
// Falling sheets (_Falls = 1): uv = metres across and down the sheet, r = sheet thickness.
Shader "Primal/PS1 Water"
{
    Properties
    {
        _Color ("Deep colour", Color) = (.16, .33, .38, 1)
        _Shallow ("Shallow colour", Color) = (.40, .55, .47, 1)
        _FoamColor ("Foam colour", Color) = (.86, .92, .94, 1)
        _Clarity ("Opacity shallow (x), deep (y)", Vector) = (.28, .9, 0, 0)
        _DepthRange ("Depth scale (metres over terrain)", Float) = 1
        _ShoreFade ("Shore fade, metres of depth", Float) = .3
        _Texels ("Texels per metre", Float) = 6
        _Flow ("Flow, texels per second", Float) = 1.2
        _Falls ("Falling sheet", Float) = 0
        _FogScale ("Fog Distance Scale", Float) = 1
        _Mask ("Flat mask (the map's water picture)", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [Enum(Off, 0, On, 1)] _ZWrite ("Depth write", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite [_ZWrite]
            Cull [_Cull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "PS1Common.cginc"

            float4 _Color, _Shallow, _FoamColor, _Clarity, _LightColor0;
            float _DepthRange, _ShoreFade, _Texels, _Flow, _Falls, _FogScale, _Mask;
            sampler2D _PrimalGround; float4 _PrimalGroundRect, _PrimalGroundScale; // terrain heightmap, bound by WaterMap.BindGround

            // On a planet (Primal.Planet.PlanetSea; all zero elsewhere): the heights round the player, which wrap round, and the sea's waves.
            sampler2D _PlanetGround; float4 _PlanetGroundPlace, _PlanetGroundScale; // place: origin xz, player xz; scale: range, lowest, texels, reach (zero = no planet)
            float4 _PlanetWaves[4], _PlanetWaveHeights, _PrimalPlane, _PlanetTide[3]; float _Waves; // tide: Tides.Upload, w = height of the mean sea

            // on a planet uv = metres of water at mean sea, ice (1), share of the tide, how far fresh water sinks with the ebb; solid = a point of the globe and the waves' strength there
            struct appdata { float4 vertex : POSITION; float4 uv : TEXCOORD0; float2 flow : TEXCOORD1; float4 solid : TEXCOORD2; float4 color : COLOR; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 data : TEXCOORD0;   // depth, foam, speed, metres of wave
                float2 flow : TEXCOORD1;
                float4 light : TEXCOORD2;  // rgb light, a fog
                float4 screen : TEXCOORD3;
                float3 world : TEXCOORD4;
                float2 uv : TEXCOORD5;
                float2 sunFog : TEXCOORD6; // y: metres the tide stands over this river
            };

            float Hash(float2 p) { p = frac(p * float2(.1031, .1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
            float Value(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            v2f vert(appdata v)
            {
                v2f o;
                float3 wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                float wave = 0, tide = 0, over = -1;
                if (_PlanetGroundScale.w > 0)
                {
                    float3 at = v.solid.xyz; tide = v.uv.z * dot(at, float3(dot(_PlanetTide[0].xyz, at), dot(_PlanetTide[1].xyz, at), dot(_PlanetTide[2].xyz, at)));
                    if (_Waves < .5) { over = tide - (wpos.y - _PlanetTide[0].w); wpos.y += clamp(tide, -.35, 0) * v.uv.w; tide = 0; } // as Tides.Fresh
                    wpos.y += tide;
                }
                if (_Waves > .5 && _PlanetGroundScale.w > 0)
                {
                    for (int k = 0; k < 4; k++) wave += _PlanetWaveHeights[k] * sin(dot(_PlanetWaves[k].xyz, v.solid.xyz) - _PlanetWaves[k].w);
                    wave *= v.solid.w; wpos.y += wave;
                }
                float4 clip = PS1Snap(mul(UNITY_MATRIX_VP, float4(wpos, 1)));
                o.pos = clip; o.world = wpos; o.uv = float2(v.uv.x + tide, v.uv.y); o.flow = v.flow;
                o.data = float4(v.color.r, 1 - v.color.g, v.color.b, wave);
                float3 sky = UNITY_LIGHTMODEL_AMBIENT.rgb;
                float3 lit = lerp(sky, lerp(_PS1_AmbientGround.rgb, sky, .75), _PS1_AmbientGround.a);
                float facing = _Falls > .5 ? .3 : saturate(_WorldSpaceLightPos0.y); // a sheet is half in its own shade
                o.light.rgb = lit + _LightColor0.rgb * facing * PrimalCloudShadow(wpos);
                o.light.a = PS1Fog(distance(wpos, _WorldSpaceCameraPos), _FogScale);
                float toSun = saturate(dot(normalize(wpos.xz - _WorldSpaceCameraPos.xz + 1e-4), normalize(_WorldSpaceLightPos0.xz + 1e-4)));
                o.sunFog = float2(toSun * toSun * toSun * _PS1_SunFog.a, over);
                o.screen = ComputeScreenPos(clip);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                if (_Mask > .5) return fixed4(_Color.rgb, 1); // the vertex colours carry data, not tint
                clip(-i.sunFog.y); // a river's mouth lies under the flood: the sea is drawn there
                float t = floor(_Time.y * 12) / 12; // the pattern steps like a low frame-rate texture animation
                float depth = saturate(i.data.x * _DepthRange), foam = i.data.y, speed = i.data.z, shore = 1;
                float3 col; float alpha;
                if (_Falls > .5)
                {
                    // a sheet of falling water: streaks pour down the sheet, breaking into foam toward the pool
                    float2 p = (floor(i.uv * _Texels) + .5) / _Texels;
                    float streak = Value(float2(p.x * 2.6, p.y * .45 - t * _Flow * 2.4)) * .65 + Value(float2(p.x * 5.3 + 7, p.y * .9 - t * _Flow * 3.1)) * .35;
                    float white = saturate(smoothstep(.52, .86, streak) + foam * .8); // white only in the streaks and the broken foot
                    col = lerp(_Color.rgb, _FoamColor.rgb * .85, white);
                    col *= .9 + .2 * step(.8, streak);
                    alpha = depth * lerp(.42, .92, white);
                }
                else
                {
                    float2 place = _PrimalPlane.z == 0 ? i.world.xz : i.world.xz * _PrimalPlane.z + _PrimalPlane.xy;
                    float2 p = floor(place * _Texels) + .5; // texel centres, in texels
                    float moving = saturate(length(i.flow) * 4) * saturate(speed * 3);
                    float2 dir = length(i.flow) > .001 ? normalize(i.flow) : float2(0, 1);
                    if (_PrimalPlane.z < 0) dir = -dir; // the pattern lies on the plane, which is turned here
                    // the pattern is carried along the flow (two staggered phases, crossfaded), never rotated: rotating world texel
                    // coordinates by a direction that changes across a bend smears and stretches it the further it is from the origin
                    float cycle = t * .25, ph0 = frac(cycle), ph1 = frac(cycle + .5);
                    float w0 = 1 - abs(1 - 2 * ph0), w1 = 1 - w0;
                    float2 drift = dir * _Flow * 4 * lerp(.6, 2.6, saturate(speed * 1.4 - .2)) * moving; // texels per phase
                    float2 q0 = p - drift * ph0, q1 = p - drift * ph1 + 17.3;
                    float running = .5 + ((Value(q0 * .2) * w0 + Value(q1 * .2) * w1) - .5) / sqrt(w0 * w0 + w1 * w1);
                    float calm = (Value(p * .44 + t * float2(.35, .21)) + Value(p * .61 - t * float2(.17, .38) + 41)) * .5;
                    float n = lerp(calm, running, moving);
                    float glint = step(.74, n), shade = step(n, .24);
                    // depth from the ground under this very pixel (the terrain's own heightmap), so colour and clarity follow the bed
                    // rather than the mesh's vertices: clear at the shore, darker and less see-through as the bed falls away
                    float2 gu = (i.world.xz - _PrimalGroundRect.xy) * _PrimalGroundRect.zw; float ice = 0;
                    if (_PlanetGroundScale.w > 0)
                    {
                        float bed = tex2Dlod(_PlanetGround, float4((i.world.xz - _PlanetGroundPlace.xy + .5) / _PlanetGroundScale.z, 0, 0)).r * _PlanetGroundScale.x + _PlanetGroundScale.y;
                        float away = smoothstep(_PlanetGroundScale.w - 40, _PlanetGroundScale.w, distance(i.world.xz, _PlanetGroundPlace.zw));
                        float metres = max(lerp(i.world.y - bed, i.uv.x + i.data.w, away), 0);
                        depth = 1 - exp(-metres / max(_DepthRange, .01));
                        shore = smoothstep(0, max(_ShoreFade, .01), metres);
                        ice = step(.5, i.uv.y) * step(.5, away); // nearer, ice is a sheet of its own
                    }
                    else if (_PrimalGroundRect.z > 0 && all(gu > 0) && all(gu < 1))
                    {
                        float res = _PrimalGroundScale.z; gu = gu * (res - 1) / res + .5 / res;
                        float bed = tex2Dlod(_PrimalGround, float4(gu, 0, 0)).r * _PrimalGroundScale.x + _PrimalGroundScale.y;
                        float metres = max(i.world.y - bed, 0);
                        depth = 1 - exp(-metres / max(_DepthRange, .01));
                        shore = smoothstep(0, max(_ShoreFade, .01), metres);
                    }
                    col = lerp(_Shallow.rgb, _Color.rgb, depth);
                    col *= 1 + .3 * i.data.w; // crests catch the light, troughs lose it
                    float near = 1 - smoothstep(25, 90, distance(i.world, _WorldSpaceCameraPos)); // far texels alias into stripes: let them settle
                    col *= 1 + (.3 * glint - .16 * shade) * near; // a share of the water's own colour: added light turns dark water tan
                    alpha = lerp(_Clarity.x, _Clarity.y, depth) * shore;
                    // foam: where it was laid (falls, stones, riffles), plus a thin wash along the edges of running water
                    foam = saturate(foam + moving * saturate(speed * 2 - 1) * .18 * (1 - smoothstep(.04, .2, depth))); // only quick water frets its edges
                    float froth = (Value(q0 * .45 + 5) * w0 + Value(q1 * .45 + 5) * w1) * .6 + Value(p * .9 + t * 2) * .4;
                    float isFoam = step(1 - foam * .56, froth) * step(.02, foam); // flecks in the riffles, a churn only where it was laid thick
                    col = lerp(col, _FoamColor.rgb, isFoam * (.5 + .35 * foam));
                    alpha = max(alpha, isFoam * .8);
                    if (ice > .5) { col = float3(.57, .71, .79); alpha = 1; }
                }
                col *= i.light.rgb;
                col = lerp(lerp(_PS1_FogColor.rgb, _PS1_SunFog.rgb, i.sunFog.x), col, i.light.a);
                float2 pixel = i.screen.xy / i.screen.w * _ScreenParams.xy;
                // still eight steps of see-through, but dithered across the screen: a shore fades instead of drawing rings
                uint2 cellOf = uint2(pixel) % 4;
                alpha = floor(saturate(alpha) * 8 + ps1Bayer[cellOf.y * 4 + cellOf.x] / 16.0) / 8;
                return fixed4(PS1Quantize(col, pixel), alpha);
            }
            ENDCG
        }
    }
    Fallback Off
}
