Shader "Vestige/Distant Stars"
{
    SubShader
    {
        Tags { "Queue"="Background-10" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            float _SolarPerspective, _Offset;
            struct V { float4 pos:SV_POSITION; float3 ray:TEXCOORD0; };
            V vert(appdata_base v)
            {
                V o;
                float2 xy=v.vertex.xy*2;
                o.pos=float4(xy,0,1);
                xy.x-=_Offset;
                xy*=float2(_ScreenParams.x/_ScreenParams.y,_ProjectionParams.x);
                // The solar camera is orthographic. Give the sky a fixed angular
                // field and rotate it with the view, ignoring local dolly and zoom.
                o.ray=mul(float3(xy*(_SolarPerspective<.5 ? .52 : rcp(UNITY_MATRIX_P._m11*_ProjectionParams.x)),-1),(float3x3)UNITY_MATRIX_V);
                return o;
            }
            float3 hash(float3 p)
            {
                float3 q=frac(p*float3(.1031,.1030,.0973));
                q+=dot(q,q.yzx+33.33);
                return frac((q.xxy+q.yzz)*q.zyx);
            }
            float cloud(float3 p)
            {
                float3 a=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                float3 x=float3(1,0,0), y=x.zxy, z=x.yzx;
                float4 low=float4(hash(a).x,hash(a+x).x,hash(a+y).x,hash(a+x+y).x);
                float4 high=float4(hash(a+z).x,hash(a+x+z).x,hash(a+y+z).x,hash(a+1).x);
                float4 v=lerp(low,high,f.z);
                float2 r=lerp(v.xz,v.yw,f.x);
                return lerp(r.x,r.y,f.y);
            }
            float3 stars(float2 p,float seed,float density,float size)
            {
                float3 rnd=hash(float3(floor(p),seed));
                float2 delta=abs(frac(p)-.13-.74*rnd.xy);
                float rare=pow(rnd.z,16);
                float width=size*(.019+.022*rare);
                // Integrate subpixel square cores as the view turns.
                float2 aa=max(fwidth(p)*.5,.001);
                float2 coverage=saturate((width+aa-delta)/(2*aa))*min(1,width/aa);
                float3 tint=lerp(float3(.61,.76,1),float3(1,.84,.69),rnd.x);
                float chance=frac(dot(rnd,float3(13.7,7.9,23.1)));
                float flux=(.065+.12*rnd.z+.74*rare)*smoothstep(0,.12,density-chance);
                return tint*coverage.x*coverage.y*flux;
            }
            float3 layer(float3 d,float3 w,float scale,float density,float size)
            {
                float3 p=d*scale;
                return stars(p.yz,17+sign(d.x),density,size)*w.x
                      +stars(p.zx,29+sign(d.y),density,size)*w.y
                      +stars(p.xy,41+sign(d.z),density,size)*w.z;
            }
            float4 frag(V i):SV_Target
            {
                float3 d=normalize(i.ray);
                float3 w=d*d;
                w*=w; w*=w;
                w/=dot(w,float3(1,1,1));
                // One tilted galactic plane in world space, broken by dust lanes.
                float broad=cloud(d*6.7);
                float knots=cloud(d*21);
                float grain=cloud(d*73);
                float latitude=dot(d,normalize(float3(.46,.84,.29)))+.12*(broad-.5);
                float band=exp(-latitude*latitude*46);
                float lane=latitude+.072*(knots-.5);
                float dust=band*(1-.78*exp(-lane*lane*790));
                float clusters=smoothstep(.45,.82,.57*broad+.43*knots);
                float density=.18+.39*clusters+.44*dust;
                float3 sky=layer(d,w,39,density,1);
                sky+=layer(d,w,97,density*.73,1.12)*(.34+.52*dust);
                float haze=dust*(.16+.84*clusters)*(.38+.62*grain);
                sky+=float3(.009,.012,.018)*haze+float3(.00018,.00023,.00045);
                return float4(sky,1-_SolarPerspective);
            }
            ENDCG
        }
    }
}
