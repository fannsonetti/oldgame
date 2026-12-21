// The planet's globe (PlanetGlobe.cs, OrbitalView.cs). Every vertex knows its place on the unit sphere, its height, and its canonical place on
// the flat plan. Near the player it is drawn where the flat game draws that place (the copy nearest the player), far away where it lies on the
// sphere, with a smooth band between: the planet as a whole stays a sphere and only its middle is flat. Where two copies of a place are about
// equally near (around a fold point), the ground goes to the sphere, which has only one, so nothing can tear.
Shader "Primal/Orbital Surface"
{
    Properties
    {
        _MainTex ("Colours", 2D) = "white" {}
        _SurfaceDetail ("Planet normals and humidity", 2D) = "gray" {}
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
            #include "PS1Common.cginc"

            sampler2D _MainTex, _SurfaceDetail; float4 _Color;
            float4 _AxisE, _AxisU, _AxisN; // the planet's axes in local space: rows of the turn from the planet to local axes at the player
            float4 _Centre;                // xyz: the sphere's middle in local space
            float4 _Radius;                // x: sphere radius now, y: the plan's period, z: the frame's sign (-1 where its ground lies half-turned), w: metres flat land sinks under the tiles
            float4 _Anchor;                // xy: the player's place on the unfolded plane, zw: the player's local x and z
            float4 _Flat;                  // x: flat out to here, y: sphere from here, z: width of the band where two copies come close, w: the sea's local height
            float4 _Look;                  // x: how far towards space (atmosphere rim), y: land is cut away inside this many metres (0: never), for the tiles
            float4 _Atmo;                  // the air's colour
            float4 _OrbitalSun;            // true sun direction, including when WorldSky uses moonlight on flat ground
            float4 _CloudSeed;             // w: how much finer clouds get towards the poles, where only the coarse axes of the bands lie along the ground
            float4 _Tide[3];               // the tide as a form of the direction (Tides.Upload)

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 tangent : TANGENT; float4 place : TEXCOORD0; float2 uv : TEXCOORD1; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 world : TEXCOORD2;
                float2 offset : TEXCOORD3;
                float3 planet : TEXCOORD4;
                float curve : TEXCOORD5;
            };

            float3 PlanetToLocal(float3 p)
            {
                return float3(dot(_AxisE.xyz, p), dot(_AxisU.xyz, p), dot(_AxisN.xyz, p));
            }

            v2f vert(appdata v)
            {
                float3 d = normalize(v.vertex.xyz); float h = v.place.z, sea = v.tangent.w;
                h += sea * dot(d, float3(dot(_Tide[0].xyz, d), dot(_Tide[1].xyz, d), dot(_Tide[2].xyz, d))); // the same sea as on the ground
                float3 q = PlanetToLocal(d);
                float3 sphere = _Centre.xyz + q * (_Radius.x + h);
                float3 ns = PlanetToLocal(v.normal);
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
                o.pos = UnityWorldToClipPos(float4(o.world, 1));
                o.uv = v.uv; o.offset = off; o.curve = w; o.planet = d;
                return o;
            }

            float CloudHash(float3 cell)
            {
                cell = frac(cell * .1031);
                cell += dot(cell, cell.yxz + 33.33);
                return frac((cell.x + cell.y) * cell.z);
            }

            float CloudNoise(float3 p)
            {
                float3 k = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                float a = lerp(CloudHash(k), CloudHash(k + float3(1, 0, 0)), f.x);
                float b = lerp(CloudHash(k + float3(0, 1, 0)), CloudHash(k + float3(1, 1, 0)), f.x);
                float c = lerp(CloudHash(k + float3(0, 0, 1)), CloudHash(k + float3(1, 0, 1)), f.x);
                float d = lerp(CloudHash(k + float3(0, 1, 1)), CloudHash(k + 1), f.x);
                return lerp(lerp(a, b, f.y), lerp(c, d, f.y), f.z);
            }

            float CloudDensity(float3 direction, float humidity)
            {
                // Bands and broken fronts in the planet's own axes. Z is latitude.
                float3 p = floor(direction * 220 + .5) / 220;
                float angle = p.z * 2.3 + .075 * sin(_Time.y * .016);
                float s, c;
                sincos(angle, s, c);
                p.xy = float2(c * p.x - s * p.y, s * p.x + c * p.y);
                p *= float3((6 + _CloudSeed.w * p.z * p.z).xx, 11);
                p += _CloudSeed.xyz;
                float front = CloudNoise(p * .46);
                float cover = CloudNoise(p + front * 2.4) * .60
                            + CloudNoise(p * 2.6) * .26 + CloudNoise(p * 6.2) * .14;
                float threshold = lerp(.69, .51, humidity) + (front - .5) * .18;
                return smoothstep(threshold, threshold + .16, cover);
            }

            float4 frag(v2f i) : SV_Target
            {
                float4 texel = tex2D(_MainTex, i.uv);
                float water = texel.a;
                if (_Look.y > 0 && water < .5 && length(i.offset) < _Look.y && i.curve < .02) discard;
                float4 detail = tex2D(_SurfaceDetail, i.uv);
                float3 planet = normalize(i.planet), up = normalize(PlanetToLocal(planet));
                float3 flatUp = normalize(lerp(float3(0, 1, 0), up, i.curve));
                float3 terrain = normalize(PlanetToLocal(detail.rgb * 2 - 1));
                terrain = normalize(up + (terrain - up) * 1.23);
                float3 normal = normalize(lerp(i.normal, terrain, i.curve));
                float3 view = normalize(_WorldSpaceCameraPos - i.world);
                float3 sceneLight = normalize(_WorldSpaceLightPos0.xyz);
                float3 sun = normalize(_OrbitalSun.xyz);
                float solar = dot(up, sun);
                float day = smoothstep(0, .04, solar);
                float3 warm = lerp(float3(1, .57, .34), float3(1, .95, .86), smoothstep(0, .38, solar));
                float3 albedo = texel.rgb * _Color.rgb;

                float3 groundNormal = normalize(lerp(i.normal, flatUp, water));
                float3 local = albedo * (ShadeSH9(float4(groundNormal, 1)) + _LightColor0.rgb * saturate(dot(groundNormal, sceneLight)));
                float localGlint = pow(saturate(dot(flatUp, normalize(sceneLight + view))), 68);
                local += _LightColor0.rgb * (localGlint * .23 * water);
                float slopeLight = saturate(dot(normal, sun));
                float seaLight = saturate(solar);
                float3 night = float3(.062, .083, .12);
                float3 orbital = albedo * (night + day * (.16 + warm * 1.12 * lerp(slopeLight, seaLight, water)));

                // Use the analytical sea normal and a texel mask. Neither depends on the direction of a mesh diagonal.
                float glint = pow(saturate(dot(up, normalize(sun + view))), 42);
                float grazing = 1 - saturate(dot(up, view));
                orbital += water * day * (glint * .30 * warm + grazing * grazing * float3(.045, .10, .16));

                float orbitalWeight = i.curve * smoothstep(0, .55, _Look.x);
                if (orbitalWeight > .01)
                {
                    float clouds = CloudDensity(planet, detail.a);
                    float3 cloudLight = night * .8 + day * (float3(.29, .36, .47) + warm * seaLight * .59);
                    orbital = lerp(orbital, cloudLight, clouds * .86);
                }
                float twilight = smoothstep(-.09, .45, solar);
                float rim = pow(grazing, 7) * twilight * .42;
                orbital = lerp(orbital, _Atmo.rgb, rim);
                float3 colour = lerp(local, orbital, orbitalWeight);
                float toward = saturate(dot(normalize(-view.xz+.00001),normalize(sun.xz+.00001)));
                float3 fog = lerp(_PS1_FogColor.rgb,_PS1_SunFog.rgb,toward*toward*toward*_PS1_SunFog.a);
                float visibility = PS1Fog(distance(i.world,_WorldSpaceCameraPos),1);
                return float4(lerp(fog,colour,visibility),1);
            }
            ENDCG
        }
    }
}
