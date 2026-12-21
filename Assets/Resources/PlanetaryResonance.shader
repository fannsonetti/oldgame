Shader "Vestige/Planetary Resonance"
{
    Properties
    {
        _MainTex ("Height, temperature, moisture, ice", 2D) = "gray" {}
        _Blend ("Terrain interpolation", Float) = 1
        _Changes ("Coast and relief masks", Vector) = (0,0,0,0)
        _Previous ("Previous geography", 2D) = "gray" {}
        _PreviousSurvey ("Previous survey", 2D) = "gray" {}
        _SurveyReshaping ("Reshape survey", Float) = 0
        _Survey ("Survey colours", 2D) = "gray" {}
        _Reshaping ("Reshape geography", Float) = 0
        _Surveying ("Show survey colours", Float) = 0
        _Fine ("High resolution surface", 2D) = "gray" {}
        _Kind ("Planet, star, satellite", Float) = 0
        _Form ("Resonance", Range(0,1)) = 1
        _FineBlend ("Terrain detail", Range(0,1)) = 0
        _Mapped ("Terrain blend", Float) = 0
        _Seed ("Variation", Float) = 0
        _Coverage ("Projected diameter / view height", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex, _Fine, _Previous, _Survey, _PreviousSurvey;
        sampler3D _Cloud;
        float _Inspect, _Blend, _Energy, _Travel;
        float3 _Feedback, _StartFeedback;
        float4 _Changes;
        float _Reshaping, _Surveying, _SurveyReshaping;
        float _FineBlend, _Coverage, _Disc;
        // Perspective impostors use the same object-space normal and photosphere
        // as the sphere. A zero radius retains the menu's original vertex path.
        float3 centreOfBody() { return unity_ObjectToWorld._m03_m13_m23; }
        float _Kind, _Form, _Mapped, _Seed;
        float4 _Sun, _Occluder;
        struct V { float4 pos:SV_POSITION; float3 local:TEXCOORD0; float3 world:TEXCOORD1; float3 n:TEXCOORD2; };
        float2 coordinates(float3 p)
        {
            return float2(atan2(p.z,p.x+1e-7)/6.283185+.5,asin(clamp(p.y,-1,1))/3.141593+.5);
        }
        float reliefHeight(float h,float rough)
        {
            return max(0,h)*(1+rough*.006);
        }
        V vert(appdata_base v)
        {
            V o;
            if (_Inspect>0)
            {
                float4 uv=float4(coordinates(normalize(v.vertex.xyz)),0,0);
                float h=tex2Dlod(_MainTex,uv).r-.5;
                float old=tex2Dlod(_Previous,uv).r-.5;
                float rise=lerp(reliefHeight(old,_StartFeedback.y),max(0,h),_Blend);
                v.vertex.xyz*=1+.19*rise*(1+_Feedback.y*.006);
            }
            o.pos=UnityObjectToClipPos(v.vertex);
            o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
            o.local=v.vertex.xyz;
            o.n=UnityObjectToWorldNormal(v.normal);
            if (_Disc>0)
            {
                float3 axis=normalize(centreOfBody()-_WorldSpaceCameraPos);
                float3 right=normalize(cross(UNITY_MATRIX_V[1].xyz,axis));
                float3 up=cross(axis,right);
                o.world=centreOfBody()+2.1*_Disc*(right*v.vertex.x+up*v.vertex.y);
                o.pos=UnityWorldToClipPos(o.world);
            }
            return o;
        }
        void intersectDisc(inout V i,float scale)
        {
            float3 delta=centreOfBody()-_WorldSpaceCameraPos;
            float3 ray=normalize(i.world-_WorldSpaceCameraPos);
            float3 offset=(ray*dot(ray,delta)-delta)/(_Disc*scale);
            float h=1-dot(offset,offset);
            clip(h);
            i.n=offset-ray*sqrt(max(0,h));
            i.local=mul((float3x3)unity_WorldToObject,i.n);
            i.world=centreOfBody()+i.n*(_Disc*scale);
        }
        float3 viewer(float3 pointWS)
        {
            return unity_OrthoParams.w>0 ? UNITY_MATRIX_V[2].xyz : normalize(_WorldSpaceCameraPos-pointWS);
        }
        float hash(float3 p)
        {
            p=frac(p*.1031);
            p+=dot(p,p.yzx+33.33);
            return frac((p.x+p.y)*p.z);
        }
        float noise(float3 p)
        {
            float3 a=floor(p), f=frac(p);
            f=f*f*(3-2*f);
            float4 k=float4(0,1,0,0);
            return lerp(lerp(lerp(hash(a),hash(a+k.yxx),f.x),lerp(hash(a+k.xyx),hash(a+k.yyx),f.x),f.y),
                lerp(lerp(hash(a+k.xxy),hash(a+k.yxy),f.x),lerp(hash(a+k.xyy),hash(a+1),f.x),f.y),f.z);
        }
        float field(float3 p) { return .55*noise(p)+.3*noise(p*2.1)+.15*noise(p*5.2); }
        float3 solarColor(float3 rgb)
        {
            #if defined(UNITY_COLORSPACE_GAMMA)
                return rgb;
            #else
                return GammaToLinearSpace(rgb);
            #endif
        }
        // Drifting convection cells in a sheared, pixel-stepped flow.
        float3 photosphere(float3 p,float facing,float t)
        {
            p=floor(p*52+.5)/52;
            float3 u=p*3.25+float3(.065*t,-.027*t,0);
            float current=field(u+field(u*.93+t*.045));
            float3 flow=u+float3(.26,-.62,.18)*current;
            float granules=noise(flow*4.3+t*.055);
            float lanes=abs(sin(6*flow.y+3.1*flow.x+9*current+t*.36));
            float heat=.46*current+.22*granules+.11*lanes+.17*facing;
            float plasma=noise(flow*8+float3(0,-t*.53,t*.18));
            heat+=.09*(plasma-.5)+.07*smoothstep(.61,.86,plasma)*(1-facing);
            heat=floor(14*smoothstep(.18,.82,heat))/14;
            // Keep the original convection and stepped plasma, with warm light even
            // in the cooler lanes instead of the neutral grey of a rocky surface.
            float3 rgb=lerp(float3(.78,.49,.22),float3(1,.90,.66),saturate(heat*1.55));
            rgb=lerp(rgb,float3(1,.99,.94),smoothstep(.48,.96,heat));
            return solarColor(rgb);
        }
        float prominence(float2 dir,float h,float t,float seed,float turbulence)
        {
            float cycle=t*(.067+.019*seed)+seed;
            float age=frac(cycle);
            float angle=seed*19+floor(cycle)*2.4+t*.024;
            float2 root=float2(cos(angle),sin(angle));
            float rise=smoothstep(0,.48,age)*(1-.74*smoothstep(.56,1,age));
            float height=.012+rise*(.074+.052*seed);
            float y=h/height;
            float x=dot(dir,float2(-root.y,root.x));
            // The base stays anchored while the upper plume folds back into the flow.
            x+=.024*(turbulence-.5)-h*(.45+seed)+.086*smoothstep(.54,1.14,y)*rise;
            float width=.018+.034*rise*(1-smoothstep(.54,1.15,y));
            float density=exp(-x*x/(width*width))*(.2+1.2*turbulence);
            density*=1-smoothstep(.55,1.15,y+.28*(.5-turbulence));
            return density*step(.9,dot(dir,root))*smoothstep(0,.21,age)*(1-smoothstep(.62,1,age));
        }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            float4 frag(V i):SV_Target
            {
                if (_Disc>0) intersectDisc(i,1);
                float3 p=normalize(i.local), n=normalize(i.n);
                float3 eye=viewer(i.world);
                float facing=saturate(dot(n,eye));
                float t=_Time.y;
                if (_Kind==1)
                {
                    return float4(photosphere(p,facing,t)*1.45,1);
                }
                // Nested object-space grids avoid a crawling screen-space mask.
                float level=clamp(log2(max(.1,_Coverage)*10),0,4);
                float cells=24*exp2(floor(level));
                float3 coarse=floor(p*cells+.5)/cells;
                float3 fine=floor(p*cells*2+.5)/(cells*2);
                float detail=smoothstep(.35,1.35,_Coverage);
                float3 sampleDir=normalize(lerp(lerp(coarse,fine,smoothstep(0,1,frac(level))),p,detail));
                float3 q=sampleDir*5+_Seed;
                float3 sun=normalize(_Sun.xyz-i.world);
                float3 blocker=_Occluder.xyz-i.world;
                float along=dot(blocker,sun);
                float penumbra=.025+max(0,along)*.075;
                float shadow=along<=0 ? 1 : smoothstep(_Occluder.w-penumbra,_Occluder.w+penumbra,length(blocker-along*sun));
                float2 uv=coordinates(sampleDir);
                float mip=_Inspect>0 ? 0 : max(0,2-level);
                float4 data=lerp(tex2Dlod(_MainTex,float4(uv,0,mip)),tex2Dlod(_Fine,float4(uv,0,max(0,3.5-level))),_FineBlend*detail);
                float front=(_Inspect>0 ? 2.13*_Form-.4 : 1.7*_Form)-.42*(p.y+1)-.67*field(q*2)-.08*sin(41*p.y+9*_Form);
                float energy=0;
                if (_Reshaping>0)
                {
                    float4 old=tex2Dlod(_Previous,float4(uv,0,mip));
                    float from=old.r-.5, to=data.r-.5;
                    // A shoreline reaches each sample when its interpolated elevation crosses zero.
                    float crossing=abs(from)/max(.0001,abs(from)+abs(to));
                    float coast=step(from*to,0)*_Changes.x;
                    float movement=abs(max(from,0)-max(to,0));
                    energy=coast*saturate(1-abs(_Blend-crossing)*9)
                        +_Changes.y*smoothstep(.003,.035,movement)*sin(UNITY_PI*_Blend);
                    old.g+=_StartFeedback.z*.008;
                    data=lerp(old,data,_Blend);
                }
                if (_Inspect>0)
                {
                    data.g+=_Feedback.z*.008;
                    float elevation=data.r-.5;
                    energy+=saturate(abs(_Feedback.x))*exp(-abs(elevation)*185)
                        +saturate(abs(_Feedback.y)*.04)*smoothstep(.02,.24,elevation);
                    // VestigeBody boundary and displacement energy on corresponding radial vertices.
                    float cloud=tex3D(_Cloud,p*.4).r;
                    float boundary=_Travel-clamp(.5+.32*p.y+.32*(cloud-.5)+.07*sin(10*p.x+6*p.z),.04,.96);
                    energy+=sin(UNITY_PI*_Travel)*saturate(1-abs(boundary)*5)*(.45+_Energy);
                }
                float grain=field(q*8);
                float h=lerp(field(q)-.51,data.r-.5,_Mapped);
                float temp=lerp(1-abs(p.y),data.g,_Mapped);
                float wet=lerp(.52,data.b,_Mapped);
                float sea=1-smoothstep(-.003,.003,h);
                float3 stone=lerp(float3(.29,.21,.13),float3(.56,.50,.39),grain);
                float3 vegetation=lerp(float3(.58,.39,.20),float3(.065,.21,.115),smoothstep(.1,.66,wet));
                float3 land=lerp(vegetation,stone,smoothstep(.08,.28,h+grain*.06));
                float3 ocean=lerp(float3(.008,.045,.105),float3(.027,.26,.32),exp(min(0,h)*38));
                float3 base=lerp(land,ocean,sea);
                float snow=max(data.a*_Mapped,1-smoothstep(.08,.26,temp-.42*max(h,0)+.08*grain));
                base=lerp(base,float3(.82,.87,.9),snow);
                base*=.8+.4*grain;
                if (_Surveying>0)
                {
                    base=tex2Dlod(_Survey,float4(uv,0,mip)).rgb;
                    if (_SurveyReshaping>0)
                        base=lerp(tex2Dlod(_PreviousSurvey,float4(uv,0,mip)).rgb,base,_Blend);
                }
                float relief=max(0,h)*.038+grain*.0015;
                if (_Kind==2)
                {
                    base=stone*(.55+.46*grain)+.055;
                    relief=field(q*2)*.023;
                }
                // Differentiate before adding the menu's large world-space offset.
                float3 dx=mul((float3x3)unity_ObjectToWorld,ddx(i.local));
                float3 dy=mul((float3x3)unity_ObjectToWorld,ddy(i.local));
                float3 a=cross(dy,n), b=cross(n,dx);
                float det=dot(dx,a);
                float scale=length(mul((float3x3)unity_ObjectToWorld,float3(1,0,0)));
                float3 normal=normalize(n-detail*sign(det)*scale*(ddx(relief)*a+ddy(relief)*b)/max(abs(det),1e-9));
                float diffuse=saturate(dot(normal,sun))*smoothstep(0,.025,dot(n,sun))*shadow;
                float3 lit=base*(float3(.045,.061,.092)+float3(1.32,1.22,1.1)*diffuse);
                if (_Kind==2) return float4(lit,1);
                lit+=sea*pow(saturate(dot(normal,normalize(sun+eye))),85)*diffuse*.72;
                float clouds=smoothstep(.62,.79,field(q+float3(t*.009,0,0))+.14*grain);
                lit=lerp(lit,(.04+diffuse).xxx,clouds*.57*(1-_Surveying));
                float daylight=.16+.84*smoothstep(-.32,.62,dot(n,sun))*shadow;
                float path=1/sqrt(.014+facing*facing)-.99;
                float3 scatter=1-exp(-float3(.026,.071,.155)*path);
                lit=lit*(1-scatter)+float3(.64,.85,1)*scatter*daylight;
                float dust=hash(floor(p*240));
                if (_Form<1) clip(front+.32*step(.955,dust));
                lit+=float3(.55,.84,1)*energy;
                lit+=float3(.55,.84,1)*exp(-abs(front)*12)*(1-smoothstep(.8,1,_Form));
                return float4(lit,1);
            }
            ENDCG
        }
        Pass
        {
            Cull Front ZWrite Off Blend One One
            CGPROGRAM
            #pragma vertex shell
            #pragma fragment glow
            #pragma target 3.0
            V shell(appdata_base v)
            {
                v.vertex.xyz *= _Kind==1 ? 1.145 : 1.075;
                if (_Disc>0) v.vertex.x=-v.vertex.x;
                return vert(v);
            }
            float4 glow(V i):SV_Target
            {
                if (_Disc>0)
                {
                    if (_Kind!=1) discard;
                    intersectDisc(i,1.145);
                }
                float3 n=normalize(i.n);
                float d=dot(n,viewer(i.world));
                float r=sqrt(saturate(1-d*d));
                if (_Kind==1)
                {
                    if (_Disc>0) clip(r*1.145-1);
                    float h=max(0,r*1.145-1);
                    float2 projected=mul((float3x3)UNITY_MATRIX_V,n).xy*1.145;
                    float2 pixel=floor(projected*86+.5)/86;
                    float2 dir=normalize(pixel);
                    float t=_Time.y;
                    float altitude=max(0,length(pixel)-1);
                    float turbulence=field(float3(dir*31,altitude*26-t*.93));
                    float plume=prominence(dir,altitude,t,.07,turbulence)
                               +prominence(dir,altitude,t,.36,turbulence)
                               +prominence(dir,altitude,t,.72,turbulence)
                               +prominence(dir,altitude,t,.94,turbulence);
                    float fringe=exp(-h*66)*.45+exp(-altitude*46)*turbulence*.83;
                    float3 emission=solarColor(float3(1,.94,.76))*fringe
                                   +solarColor(float3(1,.78,.46))*plume;
                    return float4(emission*(1-smoothstep(.11,.144,h)),0);
                }
                float altitude=max(0,r*1.075-1);
                float3 tangent=normalize(n-d*UNITY_MATRIX_V[2].xyz);
                float sun=.16+.84*smoothstep(-.32,.62,dot(tangent,normalize(_Sun.xyz-i.world)));
                float density=exp(-altitude*72)*(1-smoothstep(.045,.074,altitude));
                return float4(float3(.11,.34,.68)*sun*density*(_Kind==0 ? 1 : 0)*smoothstep(.5,1,_Form),0);
            }
            ENDCG
        }
    }
}
