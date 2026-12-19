Shader "Primal/Soul Lobby Globe"
{
    Properties
    {
        _MainTex ("Terrain colours", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Centre ("Globe centre", Vector) = (0, 0, 0, 0)
        _SunDirection ("Sun direction", Vector) = (0, 1, -1, 0)
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _Color, _Centre, _SunDirection;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float4 tangent : TANGENT;
                float4 place : TEXCOORD0;
                float2 colourUV : TEXCOORD1;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 surface : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float ocean : TEXCOORD3;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.surface = v.vertex.xyz + normalize(v.vertex.xyz) * max(0, v.place.z) * .08;
                o.pos = UnityWorldToClipPos(float4(_Centre.xyz + o.surface, 1));
                o.normal = v.normal;
                o.uv = v.colourUV;
                o.ocean = v.tangent.w;
                return o;
            }

            float hashCell(float3 p)
            {
                p = frac(p * .1031);
                p += dot(p, p.yxz + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float terrainNoise(float3 p)
            {
                float3 cell = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                float a = lerp(hashCell(cell), hashCell(cell + float3(1, 0, 0)), f.x);
                float b = lerp(hashCell(cell + float3(0, 1, 0)), hashCell(cell + float3(1, 1, 0)), f.x);
                float c = lerp(hashCell(cell + float3(0, 0, 1)), hashCell(cell + float3(1, 0, 1)), f.x);
                float d = lerp(hashCell(cell + float3(0, 1, 1)), hashCell(cell + 1), f.x);
                return lerp(lerp(a, b, f.y), lerp(c, d, f.y), f.z);
            }

            float4 frag(v2f i) : SV_Target
            {
                float3 up = normalize(i.surface);
                float3 view = normalize(_WorldSpaceCameraPos - _Centre.xyz - i.surface);
                float3 sun = _SunDirection.xyz;
                float solar = dot(up, sun);
                float day = smoothstep(-.24, .12, solar);
                float grazing = 1 - saturate(dot(up, view));

                float3 paint = tex2D(_MainTex, i.uv).rgb * _Color.rgb;
                float footprint = max(length(ddx(i.surface)), length(ddy(i.surface)));
                float broad = terrainNoise(i.surface / 74);
                float fine = (terrainNoise(i.surface / 17) - .5) * (1 - smoothstep(4, 13, footprint));
                float3 landNormal = normalize(up + (normalize(i.normal) - up) * 1.24);
                float shade = saturate(dot(landNormal, sun));
                float3 land = paint * (.83 + .35 * broad + .19 * fine);
                land *= .13 + day * (.2 + .95 * shade);

                // The generated colour still carries the seabed's depth tint near shore.
                float3 oceanPaint = lerp(float3(.015, .053, .131), paint * float3(.37, .66, .86), .54);
                float3 ripple = float3(.61, .26, .74) * sin(dot(i.surface, float3(.061, .024, .074)));
                ripple += float3(-.76, .55, .35) * sin(dot(i.surface, float3(-.098, .071, .046)));
                ripple -= up * dot(up, ripple);
                float3 waterNormal = normalize(up + ripple * .04 * (1 - smoothstep(9, 24, footprint)));
                float alignment = saturate(dot(waterNormal, normalize(sun + view)));
                float glint = (pow(alignment, 72) * .36 + pow(alignment, 18) * .07) * day;
                float3 sea = oceanPaint * (.14 + day * (.58 + .62 * saturate(solar)));
                sea += float3(.072, .19, .29) * grazing * grazing * day;
                sea += glint * float3(1, .87, .65);

                float ocean = smoothstep(.48, .85, i.ocean);
                float3 colour = lerp(land, sea, ocean);
                float haze = (.025 + .43 * pow(grazing, 3)) * smoothstep(-.34, .67, solar);
                colour = lerp(colour, float3(.22, .47, .81), haze);
                return float4(colour, 1);
            }
            ENDCG
        }
    }
}
