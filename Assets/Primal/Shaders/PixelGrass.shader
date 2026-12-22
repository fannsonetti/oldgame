// Original pixel grass cards, biome tinted. Optional heightmap conformity for instanced short turf.
Shader "Primal/Pixel Grass"
{
    Properties
    {
        _MainTex ("Original grass cards",2D)="white" {}
        [HideInInspector] _Heightmap ("Heightmap",2D)="black" {}
        [HideInInspector] _TerrainOrigin ("Terrain origin",Vector)=(0,0,0,0)
        [HideInInspector] _TerrainSize ("Terrain size",Vector)=(1,1,1,0)
        [HideInInspector] _HeightResolution ("Heightmap resolution",Float)=2
        [HideInInspector] _SeaLevel ("Sea level",Float)=-36
        [HideInInspector] _Splat0 ("Biome layers 1-4",2D)="black" {}
        [HideInInspector] _Splat1 ("Biome layers 5-8",2D)="black" {}
        [HideInInspector] _Splat2 ("Biome layers 9-12",2D)="black" {}
        [HideInInspector] _Splat3 ("Biome layers 13-16",2D)="black" {}
        [HideInInspector] _Splat4 ("Biome layers 17-20",2D)="black" {}
        [HideInInspector] _Color0 ("Biome 0",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color1 ("Biome 1",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color2 ("Biome 2",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color3 ("Biome 3",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color4 ("Biome 4",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color5 ("Biome 5",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color6 ("Biome 6",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color7 ("Biome 7",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color8 ("Biome 8",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color9 ("Biome 9",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color10 ("Biome 10",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color11 ("Biome 11",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color12 ("Biome 12",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color13 ("Biome 13",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color14 ("Biome 14",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color15 ("Biome 15",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color16 ("Biome 16",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color17 ("Biome 17",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color18 ("Biome 18",Color)=(.4,.5,.2,1)
        [HideInInspector] _Color19 ("Biome 19",Color)=(.4,.5,.2,1)
        [HideInInspector] _GrassCover0 ("Grass cover 1-4",Vector)=(0,1,1,1)
        [HideInInspector] _GrassCover1 ("Grass cover 5-8",Vector)=(.62,.8,.65,0)
        [HideInInspector] _GrassCover2 ("Grass cover 9-12",Vector)=(0,0,0,0)
        [HideInInspector] _GrassCover3 ("Grass cover 13-16",Vector)=(0,0,0,0)
        [HideInInspector] _GrassCover4 ("Grass cover 17-20",Vector)=(0,0,0,0)
        [HideInInspector] _Detail ("Ground pixel detail",2D)="grey" {}
        [HideInInspector] _DetailTile ("Ground detail tile",Float)=1.5
        [HideInInspector] _DetailMean ("Ground detail mean",Float)=.2
        [HideInInspector] _DetailStrength ("Ground detail strength",Float)=.6
        [HideInInspector] _Variation ("Ground cell variation",Float)=.07
        [HideInInspector] _CellSize ("Ground variation cell size",Float)=.5
        _Color ("Tint",Color)=(1,1,1,1)
        _Cutoff ("Cutout",Range(0,1))=.5
        [HideInInspector] _PlanetCards ("Planet grass with baked biome tint",Float)=0
        _TerrainConform ("Instanced short layer",Float)=0
        [HideInInspector] _TerrainHolesTexture ("Terrain holes",2D)="white" {}
        _Seed ("World seed",Float)=0
        _CameraOccluder ("Camera occluder",Float)=0
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            #include "PS1Common.cginc"
            #define PRIMAL_GROUND_VERTEX
            #include "TerrainSurface.cginc"
            sampler2D _MainTex,_Heightmap,_Splat0,_Splat1,_Splat2,_Splat3,_Splat4,_TerrainHolesTexture;
            float4 _Heightmap_TexelSize,_Splat0_TexelSize;
            float4 _TerrainOrigin,_TerrainSize,_LightColor0,_Color;
            float4 _TurfTall0,_TurfTall1,_TurfTall2,_TurfTall3,_TurfTall4; // height per ground layer on planets (PlanetTurf); all zero elsewhere
            float _PlanetCards,_TerrainConform,_HeightResolution,_Cutoff,_Seed,_SeaLevel;
            struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; float4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f
            {
                float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 world:TEXCOORD1;
                float4 tint:TEXCOORD2; float4 fog:TEXCOORD3; float valid:TEXCOORD4;
                SHADOW_COORDS(5)
                float4 illumination:TEXCOORD6;
                float4 flower:TEXCOORD7; // rgb petal colour, a = this tuft flowers
            };
            // foundations clear the grass under them (BuildingWorld): oriented rectangles, centre xz + right axis xz, half sizes
            float4 _PrimalGrassCut[16], _PrimalGrassCutSize[16]; float _PrimalGrassCutCount;
            float GrassUncut(float2 at)
            {
                for (int i = 0; i < 16; i++)
                {
                    if (i >= _PrimalGrassCutCount) break;
                    float2 d = at - _PrimalGrassCut[i].xy, right = _PrimalGrassCut[i].zw;
                    float2 local = float2(dot(d, right), dot(d, float2(-right.y, right.x)));
                    if (all(abs(local) < _PrimalGrassCutSize[i].xy)) return 0;
                }
                return 1;
            }
            float Hash(float2 cell,uint salt) { return PrimalHash(cell,salt*31u+(uint)_Seed); }
            v2f vert(appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                v2f o;
                float3 p=mul(unity_ObjectToWorld,v.vertex).xyz;
                float3 root=p; float coverage=1,fade=1;
                if(_TerrainConform>.5) root=mul(unity_ObjectToWorld,float4(v.normal.x,0,v.normal.z,1)).xyz;
                // Streamed planet meshes carry the biome tint and have already passed water and slope tests.
                if (_PlanetCards > .5)
                {
                    fade=1-smoothstep(80,120,distance(root.xz,_WorldSpaceCameraPos.xz));
                    o.valid=fade*GrassUncut(root.xz)*(1-step(.5,PrimalFarmed(root.xz)));
                    p.y-=v.color.a*(1-fade)*1.5;
                    p.xz+=float2(sin(_PS1_WindTime*1.3+root.x*.11+root.z*.07),cos(_PS1_WindTime*.9+root.z*.07))*v.color.a*.09*fade;
                    o.world=p; o.pos=PS1Snap(mul(UNITY_MATRIX_VP,float4(p,1))); o.uv=v.uv;
                    o.tint=v.color; o.flower=0;
                    o.illumination=float4(PrimalGroundAmbient(root,float3(0,1,0)),saturate(_WorldSpaceLightPos0.y)*PrimalCloudShadow(root));
                    float sun=saturate(dot(normalize(p.xz-_WorldSpaceCameraPos.xz+1e-4),normalize(_WorldSpaceLightPos0.xz+1e-4)));
                    o.fog=float4(PS1Fog(distance(p,_WorldSpaceCameraPos),1),sun*sun*sun*_PS1_SunFog.a,0,0);
                    TRANSFER_SHADOW(o);
                    return o;
                }
                float2 tc=(root.xz-_TerrainOrigin.xz)/_TerrainSize.xz;
                float2 controlUV=(tc*(_Splat0_TexelSize.zw-1)+.5)*_Splat0_TexelSize.xy;
                float4 a=tex2Dlod(_Splat0,float4(controlUV,0,0)),b=tex2Dlod(_Splat1,float4(controlUV,0,0)),c=tex2Dlod(_Splat2,float4(controlUV,0,0)),d=tex2Dlod(_Splat3,float4(controlUV,0,0)),e=tex2Dlod(_Splat4,float4(controlUV,0,0));
                float grassy=PrimalGrassCover(a,b,c,d,e);
                float viewDistance=distance(root.xz,_WorldSpaceCameraPos.xz);
                float2 huv=(tc*(_HeightResolution-1)+.5)/_HeightResolution;
                float h=UnpackHeightmap(tex2Dlod(_Heightmap,float4(huv,0,0)))*_TerrainSize.y*2+_TerrainOrigin.y;
                float hx=UnpackHeightmap(tex2Dlod(_Heightmap,float4(huv+float2(_Heightmap_TexelSize.x,0),0,0)))*_TerrainSize.y*2;
                float hz=UnpackHeightmap(tex2Dlod(_Heightmap,float4(huv+float2(0,_Heightmap_TexelSize.y),0,0)))*_TerrainSize.y*2;
                float localHeight=h-_TerrainOrigin.y;
                float slope=length(float2(hx-localHeight,hz-localHeight))/(_TerrainSize.x/(_HeightResolution-1));
                float2 gradient=float2(hx-localHeight,hz-localHeight)/(_TerrainSize.x/(_HeightResolution-1));
                float3 groundNormal=normalize(float3(-gradient.x,1,-gradient.y));
                root.y=h;
                float riparian,dry=PrimalDryness(a,e,root,riparian);
                o.flower=0;
                if(_TerrainConform>.5)
                {
                    float2 place=PrimalPlace(root.xz); // patterns stay on the ground when a planet's origin moves
                    coverage=grassy*(1-smoothstep(.5,.85,slope))*smoothstep(_SeaLevel+1.2,_SeaLevel+2.2,h);
                    coverage*=step(0,tc.x)*step(tc.x,1)*step(0,tc.y)*step(tc.y,1);
                    // Broad continuous modulation changes density without discrete patch edges.
                    float patch=.74+.24*PrimalValueNoise(place/9+float2(13.1,2.7))+.1*PrimalValueNoise(place/2.3+float2(5.9,21.4)); // noise, not sine waves: those read as diagonal bands
                    coverage=smoothstep(.06,.6,coverage)*patch;
                    float random=Hash(place*8,1);
                    coverage=smoothstep(random-.12,random+.12,coverage)*step(.001,coverage); // bare ground stays bare
                    fade=v.normal.y>1.5 ? 1-smoothstep(18,35,viewDistance) : v.normal.y>.5 ? 1-smoothstep(55,80,viewDistance) : 1-smoothstep(125,180,viewDistance);
                    float2 offset=p.xz-root.xz;
                    // World-anchored rotation prevents the shared tile pattern reading as a repeated grid.
                    float angle=Hash(place,4)*6.283185;
                    p.xz=root.xz+float2(offset.x*cos(angle)-offset.y*sin(angle),offset.x*sin(angle)+offset.y*cos(angle));
                    float2 along=p.xz-root.xz;
                    // turf height drifts from cropped to knee-deep tufts; shorter where dry, longer beside water
                    float stand=PrimalValueNoise(place/6+float2(4.2,7.7))*.65+PrimalValueNoise(place/1.9+float2(3.1,.4))*.35;
                    // the turf rises where tall tufts clump, so short and tall grass grade into each other instead of cards on a lawn
                    float clump=smoothstep(.45,.85,PrimalClump(place));
                    float tallness=lerp(.5,3.4,smoothstep(.2,.85,stand))*lerp(1.15,.6,dry)*(1+.35*riparian)*lerp(.9,1.55,clump);
                    float rise=dot(a,_TurfTall0)+dot(b,_TurfTall1)+dot(c,_TurfTall2)+dot(d,_TurfTall3)+dot(e,_TurfTall4); if(rise>0) tallness*=rise;
                    p.y=h+dot(gradient,along)-.002+v.vertex.y*fade*tallness;
                    // wildflower meadows: irregular drifts of one colour with a few strays, thinning out at their edges.
                    // Petals show only up close; further out the same drifts tint the ground (PrimalGroundAlbedo), so no speckle.
                    float bloom=PrimalBloom(place)*saturate((a.g+.6*a.a)*1.5)*(1-.7*dry)*(1-riparian);
                    float hue=PrimalPetalHue(place);
                    if(Hash(place*8,2)<.15) hue=frac(hue+.45);
                    float petalsNear=1-smoothstep(18,34,viewDistance);
                    o.flower=float4(PrimalPetal(hue),step(Hash(place*8,3),bloom*.22)*step(Hash(place*8,6),petalsNear));
                    o.valid=coverage*fade*GrassUncut(root.xz);
                }
                else
                {
                    fade=1-smoothstep(80,120,viewDistance);
                    o.valid=grassy*fade*GrassUncut(root.xz);
                    p.y-=v.color.a*(1-fade)*1.5;
                }
                float flowSpeed; o.valid *= step(PrimalWaterDepth(float3(root.x,h,root.z),flowSpeed),-.04); // no land grass under water
                o.valid *= 1-step(.5,PrimalFarmed(root.xz)); // nor on cultivated soil
                o.valid *= step(.5, tex2Dlod(_TerrainHolesTexture, float4(tc,0,0)).r);
                float wind=_TerrainConform>.5 ? .008 : .09;
                p.xz+=float2(sin(_PS1_WindTime*1.3+root.x*.11+root.z*.07),cos(_PS1_WindTime*.9+root.z*.07))*v.color.a*wind*fade;
                o.world=p; o.pos=PS1Snap(mul(UNITY_MATRIX_VP,float4(p,1))); o.uv=v.uv;
                float3 ground=PrimalGroundAlbedo(a,b,c,d,e,root);
                float neighbour=.93+.14*Hash(root.xz*37,5);
                float area=.92+.16*PrimalValueNoise(root.xz/15+float2(7.7,3.1));
                o.tint=float4(ground*v.color.rgb*neighbour*area,v.color.a);
                o.illumination=float4(PrimalGroundAmbient(root,groundNormal),saturate(dot(groundNormal,_WorldSpaceLightPos0.xyz))*PrimalCloudShadow(root));
                float toSun=saturate(dot(normalize(p.xz-_WorldSpaceCameraPos.xz+1e-4),normalize(_WorldSpaceLightPos0.xz+1e-4)));
                o.fog=float4(PS1Fog(distance(p,_WorldSpaceCameraPos),1),toSun*toSun*toSun*_PS1_SunFog.a,0,0);
                TRANSFER_SHADOW(o);
                return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                clip(i.valid-.015);
                float grain;
                if (_PlanetCards > .5)
                {
                    // Stepped blades on streamed cards have no dependency on a bound terrain atlas.
                    float2 cell=floor(min(i.uv,.999)*24);
                    float bend=floor(cell.y*cell.y/112);
                    float x=cell.x-bend*sign(cell.x-11.5);
                    float height=5+floor(18*frac(x*.618+floor(x/3)*.41));
                    height*=saturate(min(x,23-x)*.25);
                    clip(height-cell.y-.5);
                    clip(frac(x*.37+.2)-.27);
                    grain=.87+.19*frac(x*.73);
                }
                else if(_TerrainConform>.5)
                {
                    // 7 by 5 stepped silhouette: ~1.8 cm pixels, matching the tall cards' world texel size.
                    // Short turf gets a few chunky stalks rather than a miniaturized 32 px tall tuft.
                    float2 cell=floor(min(i.uv,.999)*float2(7,5));
                    float height=cell.x<.5 ? 2 : cell.x<1.5 ? 4 : cell.x<2.5 ? 0 : cell.x<3.5 ? 3 : cell.x<4.5 ? 5 : cell.x<5.5 ? 0 : 3;
                    clip(height-cell.y-.5);
                    grain=lerp(.95,1.05,frac(cell.x*.6180339));
                    if(i.flower.a>.5 && height>=3 && cell.y>height-1.5)
                    {
                        float3 petal=i.flower.rgb*(i.illumination.rgb+_LightColor0.rgb*i.illumination.a*SHADOW_ATTENUATION(i));
                        petal=lerp(lerp(_PS1_FogColor.rgb,_PS1_SunFog.rgb,i.fog.y),petal,i.fog.x);
                        return fixed4(PS1Quantize(petal,i.pos.xy),1);
                    }
                }
                else
                {
                    fixed4 tex=tex2D(_MainTex,i.uv); clip(tex.a-_Cutoff);
                    grain=clamp(dot(tex.rgb,float3(.299,.587,.114))/.058,.84,1.08);
                }
                float rows=_TerrainConform>.5 ? 5 : 32;
                float bladeHeight=(floor(min(i.uv.y,.999)*rows)+.5)/rows;
                float3 col=i.tint.rgb*grain*lerp(.72,1.06,bladeHeight)*(i.illumination.rgb+_LightColor0.rgb*i.illumination.a*SHADOW_ATTENUATION(i));
                if (_PlanetCards > .5) col=min(col,i.tint.rgb*1.22);
                col=lerp(lerp(_PS1_FogColor.rgb,_PS1_SunFog.rgb,i.fog.y),col,i.fog.x);
                return fixed4(PS1Quantize(col,i.pos.xy),1);
            }
            ENDCG
        }
    }
}
