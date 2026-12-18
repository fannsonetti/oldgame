Shader "Vestige/Planetary Resonance"
{
    Properties
    {
        _MainTex ("Geography", 2D) = "white" {}
        _Kind ("Planet, sun, moon, orbit", Float) = 0
        _Turn ("Longitude", Float) = 0
        _Form ("Formation", Range(0,1)) = 1
        _Mapped ("Has terrain", Float) = 0
        _Focus ("Focus", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off ZWrite Off ZTest Always Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Kind, _Turn, _Form, _Mapped, _Focus;
            struct V { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            V vert(appdata_full v)
            {
                V o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.color = v.color;
                return o;
            }
            float grain(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031,.1030,.0973));
                q += dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float4 frag(V i):SV_Target
            {
                float2 p = 2*i.uv-1;
                float r = length(p);
                float aa = max(.0001, fwidth(r));
                float opacity = i.color.a;
                if (_Kind > 2.5)
                    return float4(.78,.82,.9, opacity * (.18+.46*_Focus) * saturate(1-abs(r-1+aa)/aa));
                if (_Kind == 1)
                {
                    float fire = 1-smoothstep(.23,.25,r);
                    return float4(1,.68+.29*fire,.35+.52*fire, opacity*saturate(fire+exp(-5*r)*(1-r)*2));
                }
                p *= 1.5;
                r *= 1.5;
                float3 normal = float3(p,sqrt(saturate(1-r*r)));
                float2 uv = float2(atan2(p.x,max(.0001,normal.z))/6.283185+_Turn,
                    .5+.20525*log((1+clamp(p.y,-.9848,.9848))/max(.0152,1-p.y)));
                float3 land = lerp(float3(.29,.38,.44),tex2D(_MainTex,uv).rgb,_Mapped);
                float light = saturate(dot(normal,float3(-.63,.46,.63)));
                float edge = saturate(.5+(1-r)/(1.5*aa));
                float rim = exp(-abs(r-1)*18);
                float3 air = float3(.45,.74,1);
                if (_Kind == 2) return float4((.28+.7*light).xxx,edge*opacity);

                // Broken standing waves condense into a solid core. A second front ignites the atmosphere.
                float angle = atan2(p.y,p.x+.00001);
                float dust = grain(floor(p*130));
                float wave = sin(47*r-22*_Form+3*sin(6*angle+9*_Form));
                float front = _Form*1.64-r-.23*dust-.08*wave;
                float solid = smoothstep(0,.16,front);
                float pulse = exp(-abs(front)*15)*(1-solid);
                float sparks = step(.87,dust)*smoothstep(0,.13,_Form)*(1-solid)*saturate(1-r*.68);
                float halo = rim*smoothstep(.62,1,_Form);
                float3 color = land*(.23+.94*light)+air*halo*(.36+.4*_Focus);
                color += float3(.83,.94,1)*(pulse+sparks);
                float selectionRing = _Focus*saturate(1-abs(r-1.24)/(aa*1.6));
                return float4(color+selectionRing,opacity*saturate(edge*solid+halo*.6+pulse+sparks+selectionRing));
            }
            ENDCG
        }
    }
}