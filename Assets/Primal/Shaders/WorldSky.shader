Shader "Primal/World Sky"
{
    Properties
    {
        _Zenith ("Day zenith", Color) = (.16,.31,.55,1)
        _Horizon ("Day horizon", Color) = (.44,.57,.66,1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "PS1Common.cginc"
            #include "CloudTrace.cginc"

            float4 _Zenith, _Horizon;
            float _Phase, _Afternoon, _Haze;
            float4 _CloudDeck; // y = deck surface altitude, z = its radius, w = 1 while it is drawn
            float _PrimalSpace; float4x4 _PrimalStarFrame; // set by a planet's orbital view: 0 on the ground, 1 in space; local axes to the planet's
            struct v2f
            {
                float4 position : SV_POSITION;
                float3 direction : TEXCOORD0;
                float3 tint : COLOR;
                float4 screen : TEXCOORD1;
            };
            v2f vert(float4 vertex : POSITION, float4 tint : COLOR)
            {
                v2f o;
                o.position = PS1Snap(UnityObjectToClipPos(vertex));
                o.direction = vertex.xyz;
                o.tint = tint.rgb;
                o.screen = ComputeScreenPos(o.position);
                return o;
            }
            float hash(float2 p)
            {
                float3 q = frac(float3(p.xyx) * .1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }
            float noise(float2 p)
            {
                float2 f = frac(p), cell = floor(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(cell), hash(cell + float2(1,0)), f.x),
                            lerp(hash(cell + float2(0,1)), hash(cell + 1), f.x), f.y);
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 ray = normalize(i.direction);
                float up = saturate(ray.y);
                float grad = pow(up, .55);
                float3 night = lerp(float3(.027,.042,.075), float3(.005,.009,.027), grad);
                float3 sky = lerp(night, lerp(_Horizon.rgb, _Zenith.rgb, grad), _Daylight);
                float aroundSun = saturate(dot(normalize(ray.xz + .00001), normalize(_SunDirection.xz + .00001)));
                float sunset = aroundSun * aroundSun * (1 - saturate(up * 3)) * _Twilight;
                sky = lerp(sky, float3(.78,.32,.15), sunset * .72);
                sky = lerp(sky, i.tint, _Afternoon);
                // a touch less saturated than a clear test-scene blue; overcast days wash it to a pale, slightly cool grey
                float skyGrey = dot(sky, float3(.299,.587,.114));
                sky = lerp(skyGrey.xxx, sky, .86);
                sky = lerp(sky, float3(skyGrey * .96, skyGrey, skyGrey * 1.05) * lerp(1, 1.05, _Daylight), _Cover * .75);

                float starAngle = _Phase * 6.2831853;
                float s, c; sincos(starAngle, s, c);
                float3 starRay = mul(float3x3(1,0,0, 0,c,-s, 0,s,c), ray);
                float2 position = float2(atan2(starRay.z, starRay.x) / 6.2831853 + .5, asin(clamp(starRay.y,-1,1)) / 3.14159265 + .5);
                float2 grid = position * float2(256,128);
                float2 cell = floor(grid);
                float seed = hash(cell);
                float2 centre = .22 + .56 * float2(hash(cell + 13), hash(cell + 31));
                float star = (1 - smoothstep(.06,.16, length(frac(grid) - centre))) * step(.957, seed);
                float3 stars = float3(.38,.48,.68) * star * lerp(.55,1,hash(cell+9)) * (1 - _Daylight) * smoothstep(.02,.19,up)
                    * smoothstep(.015,.14, length(starRay.xz));

                float sunDot = dot(ray, _SunDirection);
                float horizon = smoothstep(-.02,.035, ray.y);
                float sun = smoothstep(.99963,.99975, sunDot) * horizon;
                float moon = smoothstep(.99942,.99955, -sunDot) * horizon;
                float crater = noise(ray.xz * 830 + ray.y * 290);
                float sunUp = saturate(_SunDirection.y * 4 + .3);

                // Sun glow: a tight bright corona and a wide soft bloom, warm and larger near the horizon, white and tighter
                // at noon. Banded by the colour quantise like everything else; no post-processing.
                float near = saturate(sunDot);
                float corona = pow(near, lerp(900, 380, _Twilight)), bloom = pow(near, lerp(40, 14, _Twilight));
                float3 glowColor = lerp(float3(1,.88,.66), float3(1,.52,.20), _Twilight);
                float3 glow = glowColor * (corona * .55 + bloom * lerp(.10, .22, _Twilight)) * sunUp * smoothstep(-.12,.02, ray.y);
                glow += float3(.36,.46,.66) * pow(saturate(-sunDot), 260) * .14 * (1 - _Daylight) * horizon; // faint moon halo

                PrimalCloudLight L = PrimalCloudLighting();
                float3 cloudLit = L.lit, cloudShade = L.shade, light = L.light;
                float3 haze0 = lerp(_PS1_FogColor.rgb, _PS1_SunFog.rgb, pow(saturate(dot(normalize(ray.xz + .00001), normalize(light.xz + .00001))), 3) * _PS1_SunFog.a);
                float3 ro = _WorldSpaceCameraPos;
                float deck = _PrimalCloudLayer.x;
                // flying above the deck, the clouds below within the far plane are drawn by CloudDeck.shader over the world instead
                bool byDeck = _CloudDeck.w > 0 && ray.y < 0 && length(ray.xz * (_CloudDeck.y - ro.y) / ray.y) < _CloudDeck.z;
                float4 traced = byDeck ? 0 : PrimalTraceClouds(ro, ray, haze0, L);
                float3 cloud = traced.rgb; float body = traced.a;
                if (_PrimalCloudLayer.y > 0)
                {
                    // rain hanging below distant rain cells: a grey veil along the line of sight under the deck
                    float tBase = (deck - ro.y) / ray.y;
                    if (_CloudLook.z >= 0 && ray.y > 0 && tBase > 0)
                    {
                        float veil = 0;
                        [unroll] for (int j = 1; j <= 3; j++)
                        {
                            float2 uv = PrimalCloudUV(ro.xz + ray.xz * tBase * j / 3.5);
                            veil += all(uv > 0) && all(uv < 1) ? tex2Dlod(_PrimalCloudMap, float4(uv, 0, 2)).b : 0;
                        }
                        sky = lerp(sky, lerp(cloudShade, haze0, .4), saturate(veil / 3 * .9) * .6);
                    }
                    // sun rays: brighter streaks around a sun breaking through gaps, darker where clouds cut across it
                    if (_CloudLook.z > 0 && _SunDirection.y > 0)
                    {
                        float rays = 0;
                        [unroll] for (int j = 1; j <= 3; j++)
                        {
                            float3 toward = normalize(lerp(_SunDirection, ray, j / 4.0));
                            float tr = (deck - ro.y) / max(toward.y, .02);
                            float2 uv = PrimalCloudUV(ro.xz + toward.xz * tr);
                            rays += 1 - (all(uv > 0) && all(uv < 1) ? tex2Dlod(_PrimalCloudMap, float4(uv, 0, 1)).r : 0);
                        }
                        float shaft = pow(saturate(dot(ray, _SunDirection)), 6) * (rays / 3 - .55) * _CloudLook.z;
                        sky += lerp(float3(1,.9,.72), float3(1,.6,.32), _Twilight) * shaft * .35 * (1 - body);
                    }
                }
                cloud /= max(body, 1e-4);
                float decks = smoothstep(-.05, .02, ray.y + (ro.y > _PrimalCloudLayer.x ? 1 : 0)); // from above, clouds below the horizon show
                sky += glow * (1 - body * .85);
                sky = lerp(sky, cloud, body * decks);
                sky += stars * pow(1 - saturate(body * decks), 4); // even thin cloud hides the stars
                sky = lerp(sky, lerp(float3(1,.93,.74), float3(1,.60,.30), _Twilight), sun * (1 - body * .9));
                sky = lerp(sky, lerp(float3(.41,.51,.65), float3(.83,.87,.83), step(.38,crater)), moon * (1 - body * .8));

                // Horizon haze uses the very colour distant geometry fades to (PS1Lit/PS1Terrain: fog tinted toward the light),
                // so mountains melt into the sky behind them instead of standing out as cut-outs.
                float3 skyLight = _SunDirection.y >= 0 ? _SunDirection : -_SunDirection;
                float toSun = saturate(dot(normalize(ray.xz + .00001), normalize(skyLight.xz + .00001)));
                float3 haze = lerp(_PS1_FogColor.rgb, _PS1_SunFog.rgb, toSun * toSun * toSun * _PS1_SunFog.a);
                float band = 1 - smoothstep(-.01, .26 + .14 * _Haze, ray.y); // hazy days soften a deeper horizon
                float overDeck = _PrimalCloudLayer.y > 0 ? saturate((_WorldSpaceCameraPos.y - _PrimalCloudLayer.x) / 300) * body : 0;
                sky = lerp(sky, haze, (band * band * (3 - 2 * band) * .92 + (1 - horizon) * .08) * (1 - overDeck * .7));
                if (_PrimalSpace > 0)
                {
                    // a planet's orbital view (OrbitalView.cs): the air thins into black, with stars fixed to the planet's axes and a bare sun
                    float3 starWay = mul((float3x3)_PrimalStarFrame, ray);
                    float2 field = float2(atan2(starWay.z, starWay.x) / 6.2831853 + .5, asin(clamp(starWay.y, -1, 1)) / 3.14159265 + .5) * float2(512, 256);
                    float2 spot = floor(field);
                    float2 middle = .25 + .5 * float2(hash(spot + 5), hash(spot + 17));
                    float twinkle = (1 - smoothstep(.05, .2, length(frac(field) - middle))) * step(.93, hash(spot + 71)) * lerp(.3, 1, hash(spot + 3));
                    float3 outer = float3(.82, .88, 1) * twinkle + float3(1, .96, .88) * smoothstep(.99963, .99975, sunDot) + float3(1, .9, .72) * pow(saturate(sunDot), 300) * .35;
                    sky = lerp(sky, outer, _PrimalSpace);
                }
                return float4(PS1Quantize(sky, i.screen.xy / i.screen.w * _ScreenParams.xy), 1);
            }
            ENDCG
        }
    }
}
