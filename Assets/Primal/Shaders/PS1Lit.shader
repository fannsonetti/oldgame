// Vertex-lit PS1 surface: snapped vertices, affine UVs, per-vertex fog, dithered 15-bit output.
// Vertex colour rgb tints, vertex colour alpha = wind sway weight.
Shader "Primal/PS1 Lit"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0
        _Wind ("Wind Sway", Float) = 0
        _FogScale ("Fog Distance Scale", Float) = 1
        _Emission ("Emission", Color) = (0,0,0,0)
        _EmissionMask ("Emission Mask", 2D) = "black" {}
        _MaskedEmission ("Masked Emission Strength", Float) = 0
        _CameraVisibility ("Close camera visibility", Range(0,1)) = 1
        [HideInInspector] _MirageSilhouette ("Mirage Silhouette", Float) = 0
        [HideInInspector] _MushroomVisibility ("Reaction visibility", Float) = 1
        [HideInInspector] _MushroomSkin ("Reaction skin", Vector) = (0,0,0,0)
        [HideInInspector] _MushroomStone ("Petrification and cracks", Vector) = (0,0,0,0)
        _ActorDetail ("Unwarped textures (characters)", Range(0,1)) = 0
        _IndexedAppearance ("Character palette enabled", Float) = 0
        _AppearancePalette ("Character skin / hair palette", 2D) = "white" {}
        _PaletteChoice ("Skin and hair selection", Float) = 0
        _Cloth ("Clothing mesh", Float) = 0
        _ClothTex ("Clothing texture", 2D) = "white" {}
        _BruiseTex ("Bruise overlay", 2D) = "black" {}
        _BloodTex ("Blood overlay", 2D) = "black" {}
        _RegionTex ("Body region index", 2D) = "black" {}
        _HideHead ("Head and hair not drawn (first person); still casts its shadow", Float) = 0
        _HideFeet ("Feet not drawn (inside closed boots)", Float) = 0
        _Bruise1 ("Bruise: head, torso, arms", Vector) = (0,0,0,0)
        _Bruise2 ("Bruise: legs", Vector) = (0,0,0,0)
        _Blood1 ("Blood: head, torso, arms", Vector) = (0,0,0,0)
        _Blood2 ("Blood: legs", Vector) = (0,0,0,0)
        _BandageOn ("Bandages drawn", Float) = 0
        _BandageUnit ("Bandage: mesh units per metre", Float) = 1
        _CameraOccluder ("Fade foliage in camera sightline", Float) = 0
        _RevealPlane ("World reveal plane (zero disables)", Vector) = (0,0,0,0)
        _Desaturate ("Greyed out (absent survivor)", Range(0,1)) = 0
        _Cooking ("Meat: vertex alpha picks the cooking column", Float) = 0
        _Shine ("Ore: glints in the light of a torch or fire", Float) = 0
        _ShineOre ("Ore: colour of the metal, which shines", Color) = (1,1,1,1)
        _ShineStone ("Ore: colour of the rock round it, which does not", Color) = (0,0,0,1)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        [HideInInspector] _NotchTex ("Notch: end picture on its cut faces", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Cull [_Cull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap
            #pragma multi_compile_instancing
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma shader_feature_local _ PRIMAL_NOTCH
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            #include "PS1Common.cginc"

            sampler2D _MainTex; float4 _MainTex_ST, _MainTex_TexelSize;
            sampler2D _EmissionMask; float _MaskedEmission;
            sampler2D _AppearancePalette; float4 _AppearancePalette_TexelSize;
            float _IndexedAppearance, _PaletteChoice, _MushroomVisibility;
            float4 _MushroomSkin, _MushroomStone;

            float3 Palette(float2 entry, float choice)
            {
                float4 size = _AppearancePalette_TexelSize;
                float rows = size.w / 20;
                return tex2D(_AppearancePalette, float2((entry.x + .5) * size.x,
                    1 - (entry.y + choice * rows + .5) * size.y)).rgb;
            }
            sampler2D _ClothTex; float _Cloth;
            float4 _Color, _Emission, _LightColor0;
            float _Cutoff, _Wind, _FogScale, _CameraVisibility, _ActorDetail, _CameraOccluder, _Desaturate, _Cooking, _MirageSilhouette;
            float4 _RevealPlane;
            float4 _PrimalCameraFocus;
            // cracks painted round the blows on a struck boulder (StoneDamage): object-space centre + reach, normal + severity
            sampler2D _CrackTex; float _CrackCount;
            float4 _CrackAt[4], _CrackN[4];
            float _Shine; float4 _ShineOre, _ShineStone;
            sampler2D _BruiseTex, _BloodTex, _RegionTex;
            float _HideHead, _HideFeet;
            float4 _Bruise1, _Bruise2, _Blood1, _Blood2;
            // a bandage per body part, in the body mesh's rest space (set from CharacterPresentation.PlaceBandages)
            float _BandageOn, _BandageUnit;
            float4 _BandageA[6], _BandageB[6], _BandageC[6]; // wound centre + reach to the part's far end, axis, soaked blood + dirt
            float BandageNoise(float3 cell) { return frac(sin(dot(cell, float3(12.9898, 78.233, 37.719))) * 43758.5453); }
            float BandageHash(float s, float seed) { return BandageNoise(float3(s, seed, 5.3)); }
            float BandageWave(float s, float seed) { float i = floor(s), f = frac(s); f = f * f * (3 - 2 * f); return lerp(BandageHash(i, seed), BandageHash(i + 1, seed), f); }
            // Linen strips wound by hand round the whole treated part: a spiral of turns, each a little crooked and of uneven
            // width, every turn lying over the one before. Raw lower edges, shadows under them, creases, the odd gap of skin.
            // Blood soaks outward from the wound and dirt greys it.
            float3 Bandage(float3 base, float3 p, int part)
            {
                if (part < 0 || part > 5 || _BandageA[part].w <= 0) return base;
                float3 axis = _BandageB[part].xyz, d = p - _BandageA[part].xyz;
                float along = dot(d, axis), reach = _BandageA[part].w, cm = _BandageUnit * .01;
                float n = BandageNoise(floor(p / (cm * 1.5))), grime = BandageNoise(floor(p / (cm * 4)) + 11);
                float3 r = d - axis * along;
                float3 u = normalize(cross(axis, abs(axis.y) < .9 ? float3(0, 1, 0) : float3(1, 0, 0))), w = cross(axis, u);
                // s counts turns along the spiral, so a strip's wobble and width run on unbroken across the seam at the back
                float turn = atan2(dot(r, w), dot(r, u)) / 6.2832, a = along / cm, seed = part * 17;
                const float pitch = 3.2; // cm the wrap climbs per turn; strips are 3..5 cm wide, so they overlap
                float k0 = floor(a / pitch - turn), hit = -1000, rel = 0, low = 0, s = 0, gap = 1000;
                [unroll] for (int j = 2; j >= -1; j--) // newest turn first: it lies on top
                {
                    float k = k0 + j, sk = k + turn;
                    float centre = sk * pitch + (BandageWave(sk * 1.7, seed) - .5) * 3.2; // crooked, angled turns
                    float half = 1.4 + BandageWave(sk * 2.3, seed + 3) * 1.0 + (BandageHash(floor(sk * 14), seed + 5) - .5) * .5; // frayed
                    float x = a - centre;
                    if (hit > -999) continue;
                    if (abs(x) < half) { hit = k; rel = x / half; low = x + half; s = sk; }
                    else if (x < 0) gap = min(gap, -x - half); // under the lower edge of a newer turn
                }
                if (hit < -999) return base; // a gap between turns
                float3 col = float3(.78, .73, .60) * (.92 + .08 * n) * (.9 + .1 * grime) * (.86 + .2 * BandageHash(hit, seed + 9));
                col *= 1 - .12 * rel * rel; // each strip bows a little over the one beneath
                col *= low < .3 ? .7 : low < .65 ? 1.07 : 1; // the raw lower edge and its lit lip
                float crease = frac(s * 4.5 + rel * .4 + BandageHash(hit, seed + 11));
                col *= crease < .06 ? .78 : crease < .12 ? 1.05 : 1;
                col *= gap < .35 ? .58 : gap < .8 ? .76 : 1; // shadow cast by the turn above
                float spread = length(d) / (reach + cm * 3);
                float soak = saturate((_BandageC[part].x * 1.25 - spread * (.8 + .4 * BandageNoise(floor(p / (cm * 2.2)) + 7))) * 6);
                col = lerp(col, float3(.42, .04, .03), soak);
                float dirt = _BandageC[part].y * (.5 + .5 * BandageNoise(floor(p / (cm * 1.1)) + 3));
                return lerp(col, col * float3(.55, .48, .38), dirt);
            }

            // marks appear at their strongest pixels first and grow with severity
            float3 Decal(float3 base, sampler2D layer, float2 uv, float severity)
            {
                fixed4 mark = tex2D(layer, uv);
                return lerp(base, mark.rgb, saturate((mark.a - (1 - severity)) * 3));
            }

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float4 rest : TEXCOORD2; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 uvAffine : TEXCOORD1;
                float4 light : TEXCOORD2;   // rgb = ambient and fire * vertex colour, a = fog
                float4 screen : TEXCOORD3;
                float3 world : TEXCOORD4;
                float4 sun : TEXCOORD5;     // rgb = directional light * vertex colour (shadowed per pixel), a = fog toward sun
                SHADOW_COORDS(6)
                float2 cook : TEXCOORD7;    // x = meat atlas column, 0 raw .. 3 burnt; y = 1 with vertex lights (VERTEXLIGHT_ON is the vertex stage's alone)
                float4 rest : TEXCOORD8;    // rest-space position and flesh part, for bandages
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o); // unity_LODFade is per instance: the fragment needs the ID
                float3 wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                if (_Wind > 0)
                {
                    float sway = v.color.a * _Wind;
                    float ph = _PS1_WindTime + dot(wpos.xz, float2(0.11, 0.07));
                    wpos.xz += float2(sin(ph * 1.3), cos(ph * 0.9)) * sway * (0.6 + 0.4 * sin(ph * 0.31));
                }
                float4 clip = PS1Snap(mul(UNITY_MATRIX_VP,float4(wpos,1)));
                o.pos = clip;
                o.cook = float2(v.color.a * 3, 0);
                #ifdef VERTEXLIGHT_ON
                o.cook.y = 1;
                #endif
                o.rest = _CrackCount > .5 ? float4(v.vertex.xyz, 0) : v.rest; // rocks have no rest channel: carry the position
                o.world=wpos;

                float2 uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.uv = uv;
                o.uvAffine = float3(uv * clip.w, clip.w);

                float3 n = UnityObjectToWorldNormal(v.normal);
                float3 sky = UNITY_LIGHTMODEL_AMBIENT.rgb;
                float3 lit = lerp(sky, lerp(_PS1_AmbientGround.rgb, sky, n.y * .5 + .5), _PS1_AmbientGround.a);
                #ifdef VERTEXLIGHT_ON
                // Like Shade4PointLights, but the falloff reaches zero at the light's range
                // (Unity's curve never does, so the fire would tint the whole forest).
                for (int k = 0; k < 4; k++)
                {
                    float3 toL = float3(unity_4LightPosX0[k], unity_4LightPosY0[k], unity_4LightPosZ0[k]) - wpos;
                    float d2 = max(dot(toL, toL), 1e-4);
                    float r2 = 25.0 / max(unity_4LightAtten0[k], 1e-4);
                    float fade = saturate(1 - d2 / r2);
                    float atten = fade * fade / (1 + d2 * 3.0 / r2);
                    lit += unity_LightColor[k].rgb * atten * saturate(dot(n, toL * rsqrt(d2)) * 0.8 + 0.2);
                }
                #endif
                o.light.rgb = lit * v.color.rgb * _Color.rgb + _Emission.rgb;
                o.light.a = PS1Fog(distance(wpos, _WorldSpaceCameraPos), _FogScale);
                o.sun.rgb = _LightColor0.rgb * saturate(dot(n, _WorldSpaceLightPos0.xyz)) * v.color.rgb * _Color.rgb * PrimalCloudShadow(wpos);
                float toSun = saturate(dot(normalize(wpos.xz - _WorldSpaceCameraPos.xz + 1e-4), normalize(_WorldSpaceLightPos0.xz + 1e-4)));
                o.sun.a = toSun * toSun * toSun * _PS1_SunFog.a;
                o.screen = ComputeScreenPos(clip);
                TRANSFER_SHADOW(o);
                return o;
            }

            #ifdef PRIMAL_NOTCH
            // A felling notch cut out of a standing tree's trunk and root flare without touching its mesh (ResourceField.Notch).
            // The shape is TrunkShape.Deform's: within the band each point keeps 1 - depth * facing * (1 - |dy| / width) of its
            // radius, measured here against the trunk's narrowest radius per direction (_NotchIn); the roots are cut out of the band
            // as far as they reach (_NotchOut). Front faces inside the cut are dropped; the back faces seen through the hole draw the
            // cut face the eye ray meets first, on the top's end picture, at its own depth.
            sampler2D _NotchTex;
            float4 _NotchO; // axis point at the notch height, w = half width of the band (m)
            float4 _NotchU; // up the trunk, w = depth (share of the radius)
            float4 _NotchX; // trunk across x, w = 1 / the end picture's width (m)
            float4 _NotchZ; // trunk across z, w = 1 for a stone axe's cut
            float4 _NotchT; // toward the struck side, w = farthest reach of the roots (m)
            float _NotchIn[16], _NotchOut[16]; // per direction round the axis: the trunk's narrowest radius, the roots' reach (m)
            float4 _NotchCap; // y = 1 on a stump's root flare: everything more than x (m) up the axis from _NotchO is gone (Timber.CapRoots)

            float NotchTable(float th, bool outer)
            {
                float b = th * 2.5464791; // 16 / 2 pi
                float k = floor(b), f = b - k; int a = (int)k % 16, c = (a + 1) % 16;
                return outer ? lerp(_NotchOut[a], _NotchOut[c], f) : lerp(_NotchIn[a], _NotchIn[c], f);
            }
            // f > 0 outside the kept wood; reach < 0 within the roots' outline; dy up the trunk from the notch
            void NotchAt(float3 p, out float f, out float reach, out float dy, out float3 n)
            {
                float3 d = p - _NotchO.xyz; dy = dot(d, _NotchU.xyz);
                float3 h = d - _NotchU.xyz * dy; float rho = length(h); float3 dir = h / max(rho, 1e-5);
                float th = atan2(dot(dir, _NotchZ.xyz), dot(dir, _NotchX.xyz)); th += th < 0 ? 6.2831853 : 0;
                float t = dot(dir, _NotchT.xyz), w = _NotchO.w;
                float facing = saturate(_NotchZ.w > .5 ? t * .9 + .35 : t * .7 + .45); // a wedge on the struck side, a shallow kerf round the back
                float inner = NotchTable(th, false), bite = _NotchU.w * facing;
                f = rho - (1 - bite * saturate(1 - abs(dy) / w)) * inner;
                reach = rho - NotchTable(th, true);
                n = normalize(dir - _NotchU.xyz * (sign(dy) * inner * bite / w)); // the cut face's outward normal
            }
            bool NotchRemoved(float3 p)
            {
                if (_NotchCap.y > .5) return dot(p - _NotchO.xyz, _NotchU.xyz) > _NotchCap.x;
                float f, reach, dy; float3 n; NotchAt(p, f, reach, dy, n);
                return abs(dy) < _NotchO.w && f > 0 && reach < 0;
            }
            // the first cut face along the eye ray before the back face at p; false where the ray sees straight through
            bool NotchCap(float3 p, out float3 hit, out float3 n)
            {
                hit = p; n = float3(0, 1, 0);
                float3 eye = _WorldSpaceCameraPos, ray = p - eye; float far = length(ray); ray /= far;
                float3 o = eye - _NotchO.xyz, u = _NotchU.xyz; float w = _NotchO.w;
                float a0 = dot(o, u), a1 = dot(ray, u), ta = -1e6, tb = 1e6;
                if (abs(a1) > 1e-5) { float t1 = (-w - a0) / a1, t2 = (w - a0) / a1; ta = min(t1, t2); tb = max(t1, t2); }
                else if (abs(a0) >= w) return false;
                float3 h0 = o - u * a0, hd = ray - u * a1; float A = dot(hd, hd), B = 2 * dot(h0, hd), C = dot(h0, h0) - _NotchT.w * _NotchT.w;
                float disc = B * B - 4 * A * C; if (disc <= 0 || A < 1e-8) return false;
                float sq = sqrt(disc), tc1 = (-B - sq) / (2 * A), tc2 = (-B + sq) / (2 * A);
                float lo = max(max(ta, tc1), 0), hi = min(min(tb, tc2), far + 1e-3); if (lo >= hi) return false;
                float f, reach, dy, prev = lo;
                for (int k = 0; k <= 20; k++)
                {
                    float t = lerp(lo, hi, k / 20.0); NotchAt(eye + ray * t, f, reach, dy, n);
                    if (abs(dy) < w && f <= 0) // into the kept wood: close in on its face
                    {
                        float a = prev, b = t;
                        for (int j = 0; j < 6; j++) { float m = (a + b) * .5; NotchAt(eye + ray * m, f, reach, dy, n); if (f <= 0) b = m; else a = m; }
                        hit = eye + ray * b; NotchAt(hit, f, reach, dy, n); return true;
                    }
                    prev = t;
                }
                // out of the band through its top or bottom, still within the roots: the root's cut face
                if (tb <= hi + 1e-4 && tb < far)
                {
                    NotchAt(eye + ray * tb, f, reach, dy, n);
                    if (reach < 0) { hit = eye + ray * tb; n = u * -sign(a1); return true; }
                }
                return false;
            }
            fixed4 NotchFace(v2f i, float3 p, float3 n)
            {
                float3 d = p - _NotchO.xyz;
                float2 uv = float2(dot(d, _NotchX.xyz), dot(d, _NotchZ.xyz)) * _NotchX.w; // TrunkShape.EndUv: straight down the trunk
                // a root reaching past the picture: its outermost rings again, back and forth, rather than its edge pixels drawn out
                float L = length(uv), edge = .46, band = .1, over = L - edge;
                if (over > 0) uv *= (edge - (band - abs(fmod(over, 2 * band) - band))) / L;
                uv += .5;
                float3 tex = tex2D(_NotchTex, uv).rgb;
                float3 sky = UNITY_LIGHTMODEL_AMBIENT.rgb;
                float3 lit = lerp(sky, lerp(_PS1_AmbientGround.rgb, sky, n.y * .5 + .5), _PS1_AmbientGround.a);
                for (int k = 0; k < 4 * i.cook.y; k++) // the fire and lamps, as the vertices take them (vert)
                {
                    float3 toL = float3(unity_4LightPosX0[k], unity_4LightPosY0[k], unity_4LightPosZ0[k]) - p;
                    float d2 = max(dot(toL, toL), 1e-4), r2 = 25.0 / max(unity_4LightAtten0[k], 1e-4), fade = saturate(1 - d2 / r2);
                    lit += unity_LightColor[k].rgb * fade * fade / (1 + d2 * 3.0 / r2) * saturate(dot(n, toL * rsqrt(d2)) * 0.8 + 0.2);
                }
                float3 sun = _LightColor0.rgb * saturate(dot(n, _WorldSpaceLightPos0.xyz)) * PrimalCloudShadow(p) * SHADOW_ATTENUATION(i);
                float3 col = tex * (lit + sun) * _Color.rgb;
                col = lerp(col, dot(col, float3(.299, .587, .114)).xxx, _Desaturate);
                col = lerp(lerp(_PS1_FogColor.rgb, _PS1_SunFog.rgb, i.sun.a), col, i.light.a);
                float2 pixel = i.screen.xy / i.screen.w * _ScreenParams.xy;
                return fixed4(PS1Quantize(col, pixel), 1);
            }
            #define PS1_FRAG_ARGS v2f i, float face : VFACE, out float depthOut : SV_Depth
            #else
            #define PS1_FRAG_ARGS v2f i
            #endif

            // 1 on the metal of a deposit's picture, 0 on the rock: whichever of the two colours is nearer
            float OreShare(float3 tex)
            {
                float3 ore = sqrt(_ShineOre.rgb), stone = sqrt(_ShineStone.rgb), way = ore - stone;
                return smoothstep(-.12, .18, dot(sqrt(tex) - (ore + stone) * .5, way) / max(dot(way, way), 1e-4));
            }
            // Fire and lamps on bare metal: a sheen on the facets turned to the light, and texels that flash as the light or the eye moves
            float3 OreShine(float3 tex, float2 uv, float3 p)
            {
                float3 toEye = normalize(_WorldSpaceCameraPos - p), n = normalize(cross(ddy(p), ddx(p)));
                n *= dot(n, toEye) < 0 ? -1 : 1;
                float2 cell = floor(uv * _MainTex_TexelSize.zw * .5);
                float3 grain = float3(BandageNoise(float3(cell, 5)), BandageNoise(float3(cell, 11)), BandageNoise(float3(cell, 17))) - .5;
                float3 speck = normalize(n + grain * 1.3), sum = 0;
                for (int k = 0; k < 4; k++)
                {
                    float3 toL = float3(unity_4LightPosX0[k], unity_4LightPosY0[k], unity_4LightPosZ0[k]) - p;
                    float d2 = max(dot(toL, toL), 1e-4), r2 = 25.0 / max(unity_4LightAtten0[k], 1e-4), fade = saturate(1 - d2 / r2);
                    toL *= rsqrt(d2);
                    float3 mid = normalize(toL + toEye);
                    float sheen = pow(saturate(dot(n, mid)), 12), flash = pow(saturate(dot(speck, mid)), 160);
                    sum += unity_LightColor[k].rgb * (fade * fade / (1 + d2 * 3.0 / r2) * saturate(dot(n, toL) * 3 + .3)) * (tex * (.25 + 1.2 * sheen) + .015 * sheen + lerp(tex, 1, .45) * flash * 5);
                }
                return sum * _Shine;
            }

            fixed4 frag (PS1_FRAG_ARGS) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                #ifdef PRIMAL_NOTCH
                depthOut = i.pos.z;
                if (face > 0) { if (NotchRemoved(i.world)) discard; }
                else if (_NotchCap.y > .5)
                {
                    // a stump's roots cut off flat: their inside, seen where the wood above is gone, shows the cut face where the
                    // eye ray crosses it. It keeps the back face's depth, so a root in front still hides it.
                    float3 u = _NotchU.xyz, eye = _WorldSpaceCameraPos, ray = i.world - eye;
                    float top = dot(_NotchO.xyz, u) + _NotchCap.x, below = dot(i.world, u) - top; if (below > 0) discard;
                    float a1 = dot(ray, u), t = abs(a1) > 1e-5 ? (top - dot(eye, u)) / a1 : 1;
                    return NotchFace(i, t > 0 && t < 1 ? eye + ray * t : i.world, u);
                }
                else
                {
                    float3 hit, n; if (!NotchCap(i.world, hit, n)) discard;
                    float4 at = mul(UNITY_MATRIX_VP, float4(hit, 1)); depthOut = at.z / at.w;
                    return NotchFace(i, hit, n);
                }
                #endif
                clip(dot(float4(i.world, 1), _RevealPlane));
                float2 uv = lerp(i.uv, i.uvAffine.xy / i.uvAffine.z, _PS1_Affine*(1-_ActorDetail));
                if (_Cloth < .5 && _HideHead + _HideFeet > 0)
                {
                    float3 where = tex2D(_RegionTex, uv).rgb; // r: body part x 40, b: foot
                    clip(_HideHead > .5 && floor(where.r * 255 / 40 + .5) == 1 || _HideFeet > .5 && where.b > .5 ? -1 : 1);
                }
                fixed4 tex = tex2D(_MainTex, uv);
                if (_Cooking > .5)
                {
                    // raw, partly cooked, cooked and burnt sit side by side, a quarter of the atlas apart
                    float from = floor(i.cook.x);
                    tex = lerp(tex2D(_MainTex, uv + float2(from * .25, 0)), tex2D(_MainTex, uv + float2(min(from + 1, 3) * .25, 0)), i.cook.x - from);
                }
                if (_IndexedAppearance > .5)
                {
                    float2 entry = floor(tex.rg * 255 + .5);
                    float choice = floor(_PaletteChoice + .5);
                    tex.rgb = Palette(entry, choice);
                    if (_Cloth < .5 && _MushroomSkin.y + _MushroomSkin.z + _MushroomSkin.w > 0)
                    {
                        float skinChoice = fmod(choice, 5);
                        float3 tone = Palette(entry, choice + _MushroomSkin.x);
                        tex.rgb = lerp(tex.rgb, tone, _MushroomSkin.y);
                        // Palette entries that change with hair colour identify the baked scalp and beard.
                        float3 hairA = Palette(entry, skinChoice);
                        float3 hairB = Palette(entry, skinChoice + 15);
                        float hair = step(.015, length(hairA - hairB));
                        float skinEntry = step(.018, length(Palette(entry, choice - skinChoice) - Palette(entry, choice - skinChoice + 4)));
                        float hairLoss = saturate((_MushroomSkin.w - BandageNoise(float3(floor(i.uv * 80), 1)) * .74) * 4);
                        float3 complexion = lerp(float3(.87,.68,.55), float3(.32,.21,.15),
                            (skinChoice + _MushroomSkin.x * _MushroomSkin.y) / 4);
                        tex.rgb = lerp(tex.rgb, complexion * lerp(.70, .97, saturate(dot(tex.rgb, float3(.3333,.3333,.3333)) * 1.8)), hair * hairLoss);
                        tex.rgb = lerp(tex.rgb, float3(.10,.83,.24) * (.45 + dot(tex.rgb, float3(.3333,.3333,.3333))),
                            (skinEntry * (1 - hair) + hair * hairLoss) * saturate(_MushroomSkin.z * .9));
                    }
                }
                if (_Cloth > .5) tex = fixed4(tex2D(_ClothTex, uv).rgb, 1); // clothes share the body's material but not its skin
                // Region-masked injury decals blend here, before lighting, independently of appearance.
                if (_Cloth < .5 && any(_Bruise1 + _Bruise2 + _Blood1 + _Blood2))
                {
                    float region = floor(tex2D(_RegionTex, uv).r * 255 / 40 + .5);
                    float4 upper = float4(region == 1, region == 2, region == 3, region == 4);
                    float2 legs = float2(region == 5, region == 6);
                    tex.rgb = Decal(tex.rgb, _BruiseTex, uv, dot(_Bruise1, upper) + dot(_Bruise2.xy, legs));
                    tex.rgb = Decal(tex.rgb, _BloodTex, uv, dot(_Blood1, upper) + dot(_Blood2.xy, legs));
                }
                // bandages lie over skin and wounds alike: the skin finds its part in the region map, flesh carries it in uv2.w
                // rest.w is 2 on skin, 3 + part on flesh; meshes without the channel (the loincloth) read 0 or 1 and are skipped
                if (_BandageOn > .5 && _Cloth < .5 && i.rest.w > 1.5)
                {
                    int part = i.rest.w > 2.5 ? (int)(i.rest.w + .5) - 3 : (int)floor(tex2D(_RegionTex, uv).r * 255 / 40 + .5) - 1;
                    tex.rgb = Bandage(tex.rgb, i.rest.xyz, part);
                }
                float ore = _Shine > 0 && i.cook.y > 0 ? OreShare(tex.rgb) : 0;
                float cracked = 0; // a flag, not a sum: where two cracks meet it stays one shade
                for (int k = 0; k < (int)_CrackCount; k++)
                {
                    float3 n = _CrackN[k].xyz, d = i.rest.xyz - _CrackAt[k].xyz;
                    float reach = _CrackAt[k].w;
                    if (dot(d, d) > reach * reach * 2) continue;
                    float3 u = normalize(cross(n, abs(n.y) < .9 ? float3(0, 1, 0) : float3(1, 0, 0))), w = cross(n, u);
                    float s, c; sincos(k * 2.4, s, c);
                    float2 q = float2(dot(d, u), dot(d, w));
                    q = float2(q.x * c - q.y * s, q.x * s + q.y * c) / reach * .5 + .5;
                    if (any(abs(q - .5) > .5)) continue;
                    float4 mark = tex2Dlod(_CrackTex, float4(q, 0, 0));
                    if (mark.a > .5 && mark.r <= _CrackN[k].w) cracked = 1;
                }
                tex.rgb *= 1 - .6 * cracked;
                clip(tex.a - _Cutoff);
                float3 col = tex.rgb * (i.light.rgb + i.sun.rgb * SHADOW_ATTENUATION(i));
                if (ore > 0) col += OreShine(tex.rgb, uv, i.world) * ore;
                if (_Cloth < .5 && _MushroomSkin.z > 0)
                    col += tex.rgb * float3(.09, .58, .12) * (_MushroomSkin.z * _MushroomSkin.z * 1.8);
                if (_MushroomStone.x > 0 && _Cloth < .5)
                {
                    float region = floor(tex2D(_RegionTex, uv).r * 255 / 40 + .5);
                    float starts = region == 2 ? .34 : region == 1 ? .58 : region >= 5 ? .02 : .20;
                    float rough = BandageNoise(float3(floor(i.uv * 96), 3));
                    float stone = smoothstep(starts, starts + .36, _MushroomStone.x - rough * .07);
                    float3 rock = float3(.51,.48,.44) * (.77 + .28 * rough) * (i.light.rgb + i.sun.rgb * SHADOW_ATTENUATION(i));
                    if (_MushroomStone.y > 0)
                    {
                        float2 crackUV = frac(i.uv * 2.2 + float2(region * .39, region * .21));
                        float4 crack = tex2D(_CrackTex, crackUV);
                        float spread = saturate((_MushroomStone.y - starts * .65) * 1.55);
                        rock *= 1 - .83 * crack.a * smoothstep(crack.r, crack.r + .08, spread);
                    }
                    col = lerp(col, rock, stone);
                }
                if (_MaskedEmission > 0) col += tex.rgb * tex2D(_EmissionMask, uv).r * _MaskedEmission;
                col = lerp(col, dot(col, float3(.299, .587, .114)).xxx, _Desaturate);
                col = lerp(lerp(_PS1_FogColor.rgb, _PS1_SunFog.rgb, i.sun.a), col, i.light.a);
                float2 pixel = i.screen.xy / i.screen.w * _ScreenParams.xy;
                uint2 cell=uint2(pixel)%4;clip(_CameraVisibility * _MushroomVisibility-(ps1Bayer[cell.y*4+cell.x]+.5)/16);
                #ifdef LOD_FADE_CROSSFADE
                // a screen-door dissolve between LODs: the two levels take complementary pixels
                clip(unity_LODFade.x-(ps1Bayer[cell.y*4+cell.x]+.5)/16*(unity_LODFade.x>0?1:-1));
                #endif
                if(_CameraOccluder>.5&&_PrimalCameraFocus.w>.5)
                {
                    float3 segment=_PrimalCameraFocus.xyz-_WorldSpaceCameraPos;
                    float along=saturate(dot(i.world-_WorldSpaceCameraPos,segment)/max(.01,dot(segment,segment)));
                    float radial=distance(i.world,_WorldSpaceCameraPos+segment*along);
                    clip(smoothstep(.22,.55,radial)-(ps1Bayer[cell.y*4+cell.x]+.5)/16);
                }
                return fixed4(_MirageSilhouette > .5 ? float3(0, 0, 0) : PS1Quantize(col, pixel), 1);
            }
            ENDCG
        }
    }
    Fallback "Hidden/Primal/Depth Caster"
}
