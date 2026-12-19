Shader "Vestige/Orbital Arrival"
{
    Properties
    {
        _MainTex ("Solar camera", 2D) = "black" {}
        _Stage ("Soul camera", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "../Primal/VestigeFields.cginc"
            sampler2D _MainTex, _Stage;
            float4 _Strike, _Resonance;
            struct V { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            V vert(appdata_base v)
            {
                V o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.texcoord.xy;
                return o;
            }
            float hash(float2 p)
            {
                float3 q=frac(p.xyx*.1031);
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float mist(float2 p)
            {
                float2 i=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),
                    lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
            }
            float4 scene(float2 uv)
            {
                return float4(tex2D(_Stage,uv).rgb,1);
            }
            float4 frag(V i):SV_Target
            {
                float t=_Strike.z;
                float3 result=scene(i.uv).rgb;
                const float flightSeconds=1.0/18.0;
                if(t<=-flightSeconds || t>=.46) return float4(result,1);
                float2 p=(i.uv-_Strike.xy)*float2(_Strike.w,1);
                float3 tint=_Resonance.rgb;

                // Invert SoulStage.FlyIn to age each section from the instant the soul passed.
                float h=max(0,p.y);
                float elapsed=t+flightSeconds*h/.68;
                float slope=.92;
                float x=(p.x+h*slope)*rsqrt(1+slope*slope);
                float wake=smoothstep(-.002,.008,elapsed)*(1-smoothstep(.035,.29,elapsed+.32*h));
                wake*=smoothstep(-.014,.015,p.y);
                if(wake>0 && abs(x)<.15)
                {
                    float width=.0018+.021*(1-exp(-h*11));
                    float u=x/width;
                    float v=h+1.65*t;
                    float warp;
                    float2 field=fields(float3(u*.46,v*3.2,.28),t*2.3,.5,0,warp);
                    float flux=saturate(field.x*1.45+field.y*.73);
                    float noise=mist(float2(u*1.7,v*8));
                    float drift=.24*sin(v*13)+.32*(noise-.5);
                    float threads=0;
                    [unroll] for(int j=0;j<6;j++)
                    {
                        float phase=j*2.4+v*(8+j*1.25)+.55*sin(15*v+j);
                        float strand=u-drift-(.43+.185*j)*sin(phase);
                        threads+=exp(-abs(strand)*(8+j))*(.46+.32*cos(phase));
                    }
                    float core=exp(-abs(u-drift)*3);
                    float veil=exp(-u*u*.78)*(.065+flux*.31+noise*.14);
                    result+=wake*(tint*(veil+.83*threads+.33*core)+.25*core*core+.31*threads);
                }

                // Local flash, broken plasma front and drifting cinders from the original strike.
                float r=length(p);
                if(t>=0 && r<.24)
                {
                    float2 dir=p/max(.0001,r);
                    float2 curl=p*58-dir*t*3;
                    float radius=.009+.094*(1-exp(-t*11));
                    float energy=mist(curl+float2(t*4,0));
                    float plasma=mist(p*43-dir*t*4+float2(0,-t*6));
                    float wave=r-radius+.045*(plasma-.5);
                    float arc=exp(-abs(wave)*125)*energy*energy;
                    float flash=exp(-t*29);
                    float shock=exp(-t*9);
                    float cinders=pow(mist(curl*1.65+dir*.82),6)*exp(-r*21);
                    float3 impact=flash*(exp(-r*37)*(tint*.92+.67)+exp(-abs(p.y)*220-abs(p.x)*26)*.47);
                    impact+=shock*(arc*(tint+.32)*.85+tint*pow(energy,5)*exp(-r*21)*.94);
                    impact+=tint*(cinders*1.05+exp(-abs(r-.62*radius)*37)*pow(plasma,4)*.95);
                    result+=impact*(1-smoothstep(.045,.45,t))*(1-smoothstep(.14,.24,r));
                }
                return float4(result,1);
            }
            ENDCG
        }
    }
}