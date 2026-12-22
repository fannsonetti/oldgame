// Pixelated, vertex-lit terrain with the original biome palette.
// Twenty flat biome colours (Primal.Biomes), weighted by the terrain's five splat control maps (paint them with the Terrain tools).
// Unity binds _Control (layers 1-4); PrimalWorldGenerator binds _Control1.._Control4 to the TerrainData's other maps.
Shader "Primal/PS1 Terrain"
{
    Properties
    {
        [HideInInspector] _Control ("Control 0 (layers 1-4)", 2D) = "red" {}
        [HideInInspector] _TerrainHolesTexture ("Terrain holes", 2D) = "white" {}
        [NoScaleOffset] _Control1 ("Control 1 (layers 5-8)", 2D) = "black" {}
        [NoScaleOffset] _Control2 ("Control 2 (layers 9-12)", 2D) = "black" {}
        [NoScaleOffset] _Control3 ("Control 3 (layers 13-16)", 2D) = "black" {}
        [NoScaleOffset] _Control4 ("Control 4 (layers 17-20)", 2D) = "black" {}
        _Color0 ("1 Sand / beach", Color) = (.80,.72,.50,1)
        _Color1 ("2 Grassland", Color) = (.33,.48,.20,1)
        _Color2 ("3 Savanna", Color) = (.71,.62,.30,1)
        _Color3 ("4 Temperate woodland", Color) = (.30,.47,.18,1)
        _Color4 ("5 Rainforest", Color) = (.12,.33,.16,1)
        _Color5 ("6 Swamp", Color) = (.32,.37,.21,1)
        _Color6 ("7 Tundra", Color) = (.50,.52,.40,1)
        _Color7 ("8 Mountain rock", Color) = (.47,.44,.41,1)
        _Color8 ("9 Snow", Color) = (.92,.94,.97,1)
        _Color9 ("10 Volcanic rock", Color) = (.17,.15,.15,1)
        _Color10 ("11 Riverbed / mud", Color) = (.38,.32,.24,1)
        _Color11 ("12 Cliff", Color) = (.32,.30,.29,1)
        _Color12 ("13 Taiga", Color) = (.24,.36,.24,1)
        _Color13 ("14 Badlands", Color) = (.62,.34,.21,1)
        _Color14 ("15 Desert sand", Color) = (.84,.63,.37,1)
        _Color15 ("16 Salt flat", Color) = (.90,.88,.82,1)
        _Color16 ("17 Ash", Color) = (.36,.34,.33,1)
        _Color17 ("18 Limestone", Color) = (.74,.72,.64,1)
        _Color18 ("19 Alpine meadow", Color) = (.43,.51,.31,1)
        _Color19 ("20 Dry soil", Color) = (.55,.42,.28,1)
        _GrassCover0 ("Grass cover 1-4", Vector) = (0,1,1,1)
        _GrassCover1 ("Grass cover 5-8", Vector) = (1,1,1,0)
        _GrassCover2 ("Grass cover 9-12", Vector) = (0,0,0,0)
        _GrassCover3 ("Grass cover 13-16", Vector) = (0,0,0,0)
        _GrassCover4 ("Grass cover 17-20", Vector) = (0,0,0,0)
        _Variation ("Ground cell variation", Range(0,.3)) = .07
        _CellSize ("Variation cell size (m)", Float) = .5
        [NoScaleOffset] _Detail ("Ground detail", 2D) = "grey" {}
        _DetailTile ("Detail tile size (m)", Float) = 1.5
        _DetailMean ("Detail average brightness (linear)", Float) = .2
        _DetailStrength ("Detail strength", Range(0,1)) = .6
        [HideInInspector] _CameraVisibility ("Shadow caster visibility", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Geometry-100" "RenderType"="Opaque" "TerrainCompatible"="True" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            #include "PS1Common.cginc"
            #include "TerrainSurface.cginc"

            sampler2D _Control, _Control1, _Control2, _Control3, _Control4, _TerrainHolesTexture; float4 _Control_TexelSize;
            float4 _LightColor0;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 texcoord : TEXCOORD0; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 tc : TEXCOORD0;
                float4 light : TEXCOORD1;   // rgb = ambient and fire, a = fog
                float4 sun : TEXCOORD2;     // rgb = directional light, a = fog toward sun
                float4 screen : TEXCOORD3;
                float3 world : TEXCOORD4;
                SHADOW_COORDS(5)
            };

            sampler2D _BedMud, _BedSand, _BedGravel, _BedPebbles, _BedRock;
            float BedHash(float2 p) { p = frac(p * float2(.1031, .1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
            float BedNoise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(BedHash(i), BedHash(i + float2(1, 0)), f.x), lerp(BedHash(i + float2(0, 1)), BedHash(i + 1), f.x), f.y);
            }
            // The riverbed replaces the ground under water: mud and sand in slack water, gravel and pebbles as it quickens,
            // bare rock in the rapids and narrows; silt gathers in the deeps, and a damp rim fades into the bank.
            float3 PrimalBed(float3 col, float3 world)
            {
                float speed; float depth = PrimalWaterDepth(world, speed);
                if (depth < -.45) return col;
                float2 place = PrimalPlace(world.xz), uv = place / _DetailTile;
                float patch = BedNoise(place * .23), fine = BedNoise(place * .9 + 17), grit = BedHash(floor(place * 12));
                float v = speed + (patch - .5) * .3 + (fine - .5) * .14 + (grit - .5) * .05 - saturate(depth - .8) * .08;
                float3 bed;
                if (v > .68) bed = BedNoise(place * .55 + 41) > .38 ? tex2D(_BedRock, uv).rgb : tex2D(_BedPebbles, uv).rgb;
                else if (v > .52) bed = tex2D(_BedPebbles, uv).rgb;
                else if (v > .38) bed = tex2D(_BedGravel, uv).rgb;
                else if (v > .2 || depth < .3 + (patch - .5) * .3) bed = tex2D(_BedSand, uv).rgb;
                else bed = tex2D(_BedMud, uv).rgb;
                bed *= lerp(1.05, .68, saturate(depth / 1.8)); // light fails with depth
                float rim = depth + (fine - .5) * .16 + (grit - .5) * .05;
                col *= lerp(1, .74, smoothstep(-.4, -.12, rim)); // damp bank
                // Where a river comes down to the sea its bed gives way to the sea's own floor; elsewhere they would meet in a straight line.
                float inland = _PrimalBeds > 0 ? smoothstep(.02, .4, depth + world.y + 36) : 1;
                return lerp(col, bed, smoothstep(-.14, .02, rim) * inland);
            }

            v2f vert (appdata v)
            {
                v2f o;
                float3 wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                float4 clip = PS1Snap(mul(UNITY_MATRIX_VP, float4(wpos, 1)));
                o.pos = clip;
                o.world = wpos;
                o.tc = v.texcoord;
                float3 n = UnityObjectToWorldNormal(v.normal);
                float3 lit=PrimalGroundAmbient(wpos,n);
                o.light.rgb = lit;
                o.light.a = PS1Fog(distance(wpos, _WorldSpaceCameraPos), 1);
                o.sun.rgb = _LightColor0.rgb * saturate(dot(n, _WorldSpaceLightPos0.xyz)) * PrimalCloudShadow(wpos);
                float toSun = saturate(dot(normalize(wpos.xz - _WorldSpaceCameraPos.xz + 1e-4), normalize(_WorldSpaceLightPos0.xz + 1e-4)));
                o.sun.a = toSun * toSun * toSun * _PS1_SunFog.a;
                o.screen = ComputeScreenPos(clip);
                TRANSFER_SHADOW(o);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                clip(tex2D(_TerrainHolesTexture, i.tc).r - .5);
                float2 uv = (i.tc * (_Control_TexelSize.zw - 1) + .5) * _Control_TexelSize.xy;
                float4 a = tex2D(_Control, uv), b = tex2D(_Control1, uv), c = tex2D(_Control2, uv), d = tex2D(_Control3, uv), e = tex2D(_Control4, uv);
                float3 col=PrimalBed(PrimalSoil(PrimalStrata(PrimalGroundAlbedo(a,b,c,d,e,i.world),b,c,d,e,i.world),i.world),i.world);
                col = PrimalSoftLight(col*(PrimalSnowShade(i.light.rgb,c.r)+i.sun.rgb*SHADOW_ATTENUATION(i)));
                col = lerp(lerp(_PS1_FogColor.rgb, _PS1_SunFog.rgb, i.sun.a), col, i.light.a);
                float2 pixel = i.screen.xy / i.screen.w * _ScreenParams.xy;
                return fixed4(PS1Quantize(col, pixel), 1);
            }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"
            sampler2D _TerrainHolesTexture;
            struct shadowInput { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct shadowOutput { V2F_SHADOW_CASTER; float2 uv : TEXCOORD1; };
            shadowOutput vert(shadowInput v)
            {
                shadowOutput o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                o.uv = v.uv;
                return o;
            }
            float4 frag(shadowOutput i) : SV_Target
            {
                clip(tex2D(_TerrainHolesTexture, i.uv).r - .5);
                SHADOW_CASTER_FRAGMENT(i)
            }
            ENDCG
        }
    }
}
