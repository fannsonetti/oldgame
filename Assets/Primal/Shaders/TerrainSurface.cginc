#ifndef PRIMAL_TERRAIN_SURFACE_INCLUDED
#define PRIMAL_TERRAIN_SURFACE_INCLUDED
// Shared unlit ground color; grass samples the same point-filtered pixels directly on the GPU.
sampler2D _Detail;
float _DetailTile, _DetailStrength, _DetailMean, _Variation, _CellSize;
float4 _Color0, _Color1, _Color2, _Color3, _Color4, _Color5, _Color6, _Color7, _Color8, _Color9, _Color10, _Color11,
       _Color12, _Color13, _Color14, _Color15, _Color16, _Color17, _Color18, _Color19;
// grass coverage per biome layer (Primal.Biomes.BindGrassCover), four layers to a vector
float4 _GrassCover0, _GrassCover1, _GrassCover2, _GrassCover3, _GrassCover4;
float PrimalGrassCover(float4 a,float4 b,float4 c,float4 d,float4 e)
{
    return saturate(dot(a,_GrassCover0)+dot(b,_GrassCover1)+dot(c,_GrassCover2)+dot(d,_GrassCover3)+dot(e,_GrassCover4));
}
float3 PrimalGroundDetail(float2 uv)
{
    #ifdef PRIMAL_GROUND_VERTEX
        return tex2Dlod(_Detail,float4(uv,0,0)).rgb;
    #else
        return tex2D(_Detail,uv).rgb;
    #endif
}
// Where ground patterns lie: at world positions, or on a planet's own plane (Primal.Planet.PlanetSea), so that they stay put when its
// origin moves. xy = plane position of the world's origin, z = 1, or -1 where the plane is turned; zero = world positions.
float4 _PrimalPlane;
float2 PrimalPlace(float2 xz) { return _PrimalPlane.z==0 ? xz : xz*_PrimalPlane.z+_PrimalPlane.xy; }
// Fresh water (Primal.WaterMap): surface height as two bytes in rg, flow speed in b, a = water here (or its margin).
sampler2D _PrimalWaterMap; float4 _PrimalWaterRect; // x0, z0, 1/width, 1/height (zero = no map)
// metres of water over a world point (negative: height above the nearby water; -100: no water near)
float PrimalWaterDepth(float3 world, out float speed)
{
    speed=0;
    float2 uv=(world.xz-_PrimalWaterRect.xy)*_PrimalWaterRect.zw;
    if(_PrimalWaterRect.z<=0 || any(uv<0) || any(uv>1)) return -100;
    float4 t=tex2Dlod(_PrimalWaterMap,float4(uv,0,0));
    if(t.a<.25) return -100;
    speed=t.b;
    return (round(t.r*255)*256+round(t.g*255))/65535*512-128-world.y;
}
// Cultivated ground (Primal.Gameplay.FarmView): one texel per soil square, r = cultivated, g = moisture. Read with Load, so
// the terrain shader spends no sampler on it.
Texture2D _PrimalFarm, _PrimalSoilDry, _PrimalSoilMoist; float4 _PrimalFarmRect; // x0, z0, squares per metre, squares across (zero = no fields)
float2 PrimalFarmCell(int2 cell)
{
    if(any(cell<0) || any(cell>=(int)_PrimalFarmRect.w)) return 0;
    return _PrimalFarm.Load(int3(cell,0)).rg;
}
// 1 where the ground is cultivated
float PrimalFarmed(float2 xz)
{
    if(_PrimalFarmRect.w<=0) return 0;
    return PrimalFarmCell((int2)floor((xz-_PrimalFarmRect.xy)*_PrimalFarmRect.z)).r;
}
// Grassland tone (2026-12-10): one field shared by the terrain and both grass shaders, so turf, tufts and ground always agree.
// Integer hash (pcg2d). The old frac(sin()) hash lost precision at large world coordinates and drew diagonal streaks.
// Mirrored exactly by Primal.MeadowField (C#) so scattered flowers and tufts follow the same patches.
uint2 PrimalPcg(uint2 v)
{
    v=v*1664525u+1013904223u; v.x+=v.y*1664525u; v.y+=v.x*1664525u; v^=v>>16u;
    v.x+=v.y*1664525u; v.y+=v.x*1664525u; v^=v>>16u; return v;
}
float PrimalHash(float2 cell,uint salt)
{
    uint2 h=PrimalPcg(asuint(int2(floor(cell)))+uint2(salt*2654435769u,salt*2246822507u));
    return (h.x^h.y)*(1.0/4294967296.0);
}
float PrimalValueNoise(float2 p)
{
    float2 i=floor(p),f=frac(p); f=f*f*(3-2*f);
    return lerp(lerp(PrimalHash(i,0),PrimalHash(i+float2(1,0),0),f.x),lerp(PrimalHash(i+float2(0,1),0),PrimalHash(i+1,0),f.x),f.y);
}
// wildflower drifts (0..1): broad irregular patches broken by smaller gaps; scattered collectible flowers follow the broad part
float PrimalBloom(float2 xz)
{
    return smoothstep(.6,.82,PrimalValueNoise(xz/41+float2(5.3,8.8)))*smoothstep(.3,.75,PrimalValueNoise(xz/8+float2(1.7,6.2)));
}
// a patch's dominant colour: buttercup, daisy, foxglove, harebell (the flower models' species), muted so drifts never glare
float PrimalPetalHue(float2 xz) { return PrimalValueNoise(xz/70+float2(2.2,9.4)); }
float3 PrimalPetal(float hue)
{
    return hue<.3 ? float3(.72,.58,.15) : hue<.55 ? float3(.66,.64,.56) : hue<.8 ? float3(.53,.31,.53) : float3(.33,.40,.68);
}
// grass clumps: where tall tufts gather (WorldScatter.Grass) the turf rises to meet them
float PrimalClump(float2 xz) { return PrimalValueNoise(xz/13+float2(31,17)); }
// 0 lush .. 1 dry: broad drifts (about 100 m) broken up by smaller ones, plus the Dry Soil and Savanna paint; wetter beside water
float PrimalDryness(float4 a,float4 e,float3 world,out float riparian)
{
    float f=PrimalValueNoise(PrimalPlace(world.xz)/97+float2(17.3,4.1))*.62+PrimalValueNoise(PrimalPlace(world.xz)/29+float2(3.7,41.9))*.38;
    float speed,depth=PrimalWaterDepth(world,speed);
    riparian=depth>-99 ? 1-smoothstep(.4,3,-depth) : 0;
    float paint=saturate(e.a*1.6+a.b*1.2);
    return saturate(smoothstep(.34,.66,f)*.85+paint-riparian*.9);
}
// Overworld planets (set by WorldScatter): savanna is dry straw and olive, and steep rock shows its beds. 0 everywhere else, which leaves both as they were.
float _PrimalBeds;
// Steep faces of the rock layers: beds of uneven thickness with a dark seam under each, and joints across them. Drawn on the face
// itself, by height, so nothing smears down a cliff. Granite has no beds, only blocks.
float3 PrimalStrata(float3 col,float4 b,float4 c,float4 d,float4 e,float3 world)
{
    float beds=c.g+c.a+d.g+e.g, rock=saturate(beds+b.a); if(_PrimalBeds<=0 || rock<.05) return col;
    float3 n=cross(ddy(world),ddx(world)); n=abs(n)/max(length(n),1e-6);
    float steep=smoothstep(.1,.26,1-n.y)*rock; if(steep<.01) return col;
    const float texel=.09; float2 place=PrimalPlace(world.xz); float along=(floor((n.x>n.z ? place.y : place.x)/texel)+.5)*texel, up=(floor(world.y/texel)+.5)*texel;
    float away=distance(world,_WorldSpaceCameraPos), fine=saturate(1-away/70), bedded=saturate(beds/rock);
    float y=up+1.6*PrimalValueNoise(place/31+float2(7.7,3.1))+.3*PrimalValueNoise(float2(along/2.3,up/3.1))+.14*PrimalValueNoise(float2(along/.45,up/.9)); // beds dip and swell, and their edges are broken
    float thick=PrimalHash(float2(floor(y/4.3),3),21)<.5 ? .85 : 1.45, bed=floor(y/thick), at=frac(y/thick);
    float tone=1+bedded*((PrimalHash(float2(bed,1),22)-.5)*.42+(PrimalHash(float2(floor(y/4.3),2),23)-.5)*.3);
    // Cracks run ragged through several beds and only here and there: even joints would read as masonry. Where a bed is whole its seam closes.
    float crack=along/3.7+.55*PrimalValueNoise(float2(along/1.9,up/1.3))+.2*PrimalValueNoise(float2(along/.4,up/.35)), column=floor(crack);
    float seam=at*thick<.05+.16*PrimalValueNoise(float2(along/1.7,bed*3.3)) && PrimalValueNoise(float2(along/2.9,bed*5.7))>.38 ? .62 : 1, joint=frac(crack)<.03 && PrimalValueNoise(float2(column*7.3,up/2.6))>.5 ? .62 : 1;
    float grain=dot(tex2Dlod(_Detail,float4(float2(along,up)/_DetailTile,0,0)).rgb,float3(.299,.587,.114))/max(_DetailMean,1e-3);
    tone*=lerp(1,seam*joint*lerp(1,clamp(grain,.6,1.4),.5)*(.9+.2*PrimalValueNoise(float2(along/.8,up/.5))),fine);
    return col*lerp(1,tone,steep);
}
// Overworld ground (set by PlanetRegion): snow is cool and even, without the soil's grain, and sunlit snow and sand keep their drawing
// where the light would burn them out. 0 leaves both as they were.
float _SnowCalm;
float3 PrimalGroundAlbedo(float4 a,float4 b,float4 c,float4 d,float4 e,float3 world)
{
    float3 col=a.r*_Color0.rgb+a.g*_Color1.rgb+a.b*(_PrimalBeds>0 ? float3(.225,.245,.09) : _Color2.rgb)+a.a*_Color3.rgb
              +b.r*_Color4.rgb+b.g*_Color5.rgb+b.b*_Color6.rgb+b.a*_Color7.rgb
              +c.r*_Color8.rgb+c.g*_Color9.rgb+c.b*_Color10.rgb+c.a*_Color11.rgb
              +d.r*_Color12.rgb+d.g*_Color13.rgb+d.b*_Color14.rgb+d.a*_Color15.rgb
              +e.r*_Color16.rgb+e.g*_Color17.rgb+e.b*_Color18.rgb+e.a*_Color19.rgb;
    col/=max(dot(a,1)+dot(b,1)+dot(c,1)+dot(d,1)+dot(e,1),1e-3);
    float snow=_SnowCalm*saturate(c.r); col*=lerp(1,float3(.88,.93,1),snow);
    if(snow>.01){ float2 q=PrimalPlace(world.xz); float r=.6*PrimalValueNoise(float2(dot(q,float2(.8,.6))/9,dot(q,float2(-.6,.8))/1.4))+.4*PrimalValueNoise(q/38); col*=lerp(1,lerp(float3(.82,.91,1),1,smoothstep(.25,.6,r)),snow*saturate(1-distance(world,_WorldSpaceCameraPos)/140)); } // wind ridges and blue hollows
    // meadow tone: lush deep green in damp drifts and along water, sun-bleached olive straw in dry drifts (never a hard edge)
    float meadow=saturate(a.g+a.a);
    if(meadow>.01)
    {
        float riparian,dry=PrimalDryness(a,e,world,riparian);
        // lush deep green .. olive yellow-green .. sun-bleached straw (relative to the painted colour), then muted a little
        float3 tone=dry<.5 ? lerp(float3(.78,.79,.70),float3(1.04,.94,.82),dry*2) : lerp(float3(1.04,.94,.82),float3(1.4,1.07,.95),dry*2-1);
        tone*=.9+.2*PrimalValueNoise(PrimalPlace(world.xz)/6.5+float2(9.1,2.3)); // small irregular patches of light and dark
        float3 toned=col*tone; toned=lerp(dot(toned,float3(.299,.587,.114)).xxx,toned,.74);
        // flower drifts tint the meadow; the tint grows with distance, where single petals would only read as speckle
        float bloom=PrimalBloom(PrimalPlace(world.xz))*saturate((a.g+.6*a.a)*1.5)*(1-.7*dry)*(1-riparian);
        float away=saturate((distance(world.xz,_WorldSpaceCameraPos.xz)-20)/70);
        toned=lerp(toned,PrimalPetal(PrimalPetalHue(PrimalPlace(world.xz)))*.62,bloom*lerp(.05,.2,away));
        col=lerp(col,toned,meadow);
    }
    float cell=PrimalHash(PrimalPlace(world.xz)/_CellSize,7);
    float near=saturate(1-distance(world,_WorldSpaceCameraPos)/60);
    col*=1+(cell-.5)*2*_Variation*near*(1-.88*snow);
    float3 luma=float3(.299,.587,.114);
    float grain=dot(PrimalGroundDetail(PrimalPlace(world.xz)/_DetailTile),luma)/max(_DetailMean,1e-3);
    col*=lerp(1,grain,_DetailStrength*near*(1-.88*snow));
    float grassy=PrimalGrassCover(a,b,c,d,e);
    float distant=dot(PrimalGroundDetail(PrimalPlace(world.xz)/(_DetailTile*5)),luma)/max(_DetailMean,1e-3);
    return col*lerp(1,clamp(distant,.65,1.35),grassy*.22*(1-near));
}
// Snow lights its own shade: far less blue and far less dark than earth in the same shadow.
float3 PrimalSnowShade(float3 ambient,float snow)
{
    return lerp(ambient,lerp(dot(ambient,float3(.299,.587,.114)).xxx,ambient,.45)*2.4,_SnowCalm*saturate(snow));
}
float3 PrimalSoftLight(float3 lit)
{
    float peak=max(lit.r,max(lit.g,lit.b)); if(_SnowCalm<=0 || peak<.3) return lit;
    return lit*(.3+.5*(1-exp((.3-peak)/.5)))/peak;
}
// furrowed soil over the ground: ragged where it meets the grass, darkening smoothly from square to square as it is wetted
float3 PrimalSoil(float3 col,float3 world)
{
    if(_PrimalFarmRect.w<=0) return col;
    const float texel=1.5/64;
    float2 grid=floor(world.xz/texel);
    float2 ragged=float2(PrimalHash(grid,11),PrimalHash(grid,12))-.5;
    if(PrimalFarmed((grid+.5)*texel+ragged*.11)<.5) return col;
    float2 at=(world.xz-_PrimalFarmRect.xy)*_PrimalFarmRect.z-.5; int2 cell=(int2)floor(at); float2 f=at-cell;
    float wet=0,total=1e-4;
    for(int k=0;k<4;k++)
    {
        int2 corner=int2(k&1,k>>1); float2 s=PrimalFarmCell(cell+corner);
        float weight=s.r*(corner.x ? f.x : 1-f.x)*(corner.y ? f.y : 1-f.y);
        wet+=s.g*weight; total+=weight;
    }
    int3 pick=int3((int2)(frac((grid+.5)/64)*64),0);
    float near=saturate((75-distance(world,_WorldSpaceCameraPos))/45); // unmipped texture: settle on its mean before it can shimmer
    float3 dry=lerp(float3(.2033,.1059,.0448),_PrimalSoilDry.Load(pick).rgb,near),moist=lerp(float3(.0596,.0284,.0133),_PrimalSoilMoist.Load(pick).rgb,near);
    return lerp(dry,moist,smoothstep(.04,.7,wet/total));
}
float3 PrimalGroundAmbient(float3 world,float3 n)
{
    float3 sky=UNITY_LIGHTMODEL_AMBIENT.rgb;
    float3 lit=lerp(sky,lerp(_PS1_AmbientGround.rgb,sky,n.y*.5+.5),_PS1_AmbientGround.a);
    #ifdef VERTEXLIGHT_ON
    for(int k=0;k<4;k++)
    {
        float3 toL=float3(unity_4LightPosX0[k],unity_4LightPosY0[k],unity_4LightPosZ0[k])-world;
        float d2=max(dot(toL,toL),1e-4);
        float r2=25.0/max(unity_4LightAtten0[k],1e-4);
        float fade=saturate(1-d2/r2);
        lit+=unity_LightColor[k].rgb*fade*fade/(1+d2*3.0/r2)*saturate(dot(n,toL*rsqrt(d2))*.8+.2);
    }
    #endif
    return lit;
}
#endif
