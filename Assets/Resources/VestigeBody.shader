Shader "Primal/VestigeBody" {
Properties {
    _MainTex("Survivor",2D)="white"{}
    _Color("Tint",Color)=(1,1,1,1)
    _Party("Party",Color)=(1,1,1,1)
    _Cloud("Noise",3D)=""{}
    _Grid("Offsets",2D)="gray"{}
    _Wave("Reconstruction",2D)="black"{}
    _Dormant("Unbound survivor",Range(0,1))=0
    _Instability("Instability intensity",Range(0,1))=.72
    _InstabilitySpeed("Instability speed",Range(0,2))=1
    _Form("Progress",Range(0,1))=0
}
SubShader {
    Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
    CGINCLUDE
    #include "UnityCG.cginc"
    float4x4 _ToSoul;
    float4 _Restore; // animated chest in soul space, normalized travel in w
    #include "../Primal/VestigeFields.cginc"
    sampler2D _Wave;
    float _Dormant, _Form, _Clock, _Growth, _Side, _Travel, _Motion;
    float front(float3 p) {
        float n=tex3D(_Cloud,p*.38+float3(0,-.03*_Clock,0)).r;
        float radius=saturate(length(p)/max(.01,_Growth)*.93);
        float spread=.29+.52*radius+.19*(n-.5)+.032*sin(p.y*17+p.x*13+_Clock*2);
        return spread;
    }
    // Complementary texture coverage on geometrically corresponding surfaces.
    float boundary(float3 p) {
        float n=tex3D(_Cloud,p*.4).r;
        return _Travel-clamp(.5+.32*p.y+.32*(n-.5)+.07*sin(10*p.x+6*p.z),.04,.96);
    }
    void coverage(float3 p) {
        if (_Side!=0) clip(boundary(p)*_Side);

    }
    // Only the unoccupied body uses the translucent passes below. Both layers
    // sample the same drifting field in the survivor's frame, across UV seams.
    float _Instability, _InstabilitySpeed;
    struct EmptyVertex {
        float4 pos:SV_POSITION;
        float3 p:TEXCOORD0;
        float3 normal:TEXCOORD1;
        float3 eye:TEXCOORD2;
        float2 uv:TEXCOORD3;
        float lift:TEXCOORD4;
    };
    float driftTime() { return _Clock*_InstabilitySpeed*.68; }
    float hollow(float3 p,float t) {
        float3 q=p*float3(2.45,3.8,2.25)+float3(.28*t,-.61*t,.17*t);
        float roll=cloud(q*.68+float3(2.4,6,1.8),t*.31);
        q.y+=2.15*(roll-.5);
        q.x+=.66*(roll-.5);
        return .70*cloud(q,t*.47)+.22*cloud(q*1.92+.47,t*.36)+.08*cloud(q*4.2,t*.52);
    }
    // Follow the torso down to the hips before branching into the legs.
    // Broad shoulders, head and outstretched arms use the faster upper-body front.
    float vacancyAt(float3 p) {
        if (_Restore.w<=0) return _Dormant;
        float3 d=p-_Restore.xyz;
        float upper=length(d*float3(1.15,1.48,1));
        float lower=length(_Restore.xyz)+length(p);
        float path=lerp(upper,lower,smoothstep(-.12,.04,-p.y));
        float ripple=.13*(cloud(p*3.7,.23)-.5)+.038*sin(21*p.x+12*p.y+8*p.z);
        float reach=clamp((path+ripple)*.60,.025,.90);
        return _Dormant*smoothstep(-.094,.094,reach+.06-_Restore.w*1.08);
    }
    EmptyVertex driftVertex(appdata_base v,float shell) {
        EmptyVertex o;
        o.pos=float4(2,2,2,1);
        o.p=float3(0,0,0);
        o.normal=float3(0,0,1);
        o.eye=float3(0,0,1);
        o.uv=float2(0,0);
        o.lift=0;
        if (_Dormant<=0) return o;
        float3 w=mul(unity_ObjectToWorld,v.vertex).xyz;
        o.p=mul(_ToSoul,float4(w,1)).xyz;
        o.normal=UnityObjectToWorldNormal(v.normal);
        o.eye=_WorldSpaceCameraPos-w;
        o.uv=v.texcoord.xy;
        float t=driftTime();
        float opening=smoothstep(.50,.69,hollow(o.p,t));
        float drift=cloud(o.p*3.4+float3(-.34*t,.48*t,.2*t),.63*t);
        float release=opening*smoothstep(.33,.68,drift)*_Instability*vacancyAt(o.p);
        o.lift=release;
        // Coincident vertices share the same drift even across split normals.
        float side=cloud(o.p*2.7+float3(.42*t,.23*t,3),.38*t)-.5;
        float3 current=float3(side*2.65+.16,1,.08);
        w+=release*current*(.027+shell*.078);
        o.pos=UnityWorldToClipPos(w);
        return o;
    }
    EmptyVertex skinVertex(appdata_base v) { return driftVertex(v,0); }
    EmptyVertex vapourVertex(appdata_base v) { return driftVertex(v,1); }

    float3 resonance(float3 p,float t,float seam) {
        float warp;
        float3 flow=p*float3(1.2,1.5,1)+float3(.12*t,-.3*t,.08*t);
        float2 light=vestigeLight(flow,p,3,t*.42,warp);
        float curl=cloud(p*float3(6,3,4)+float3(.26*t,-.95*t,.38*t),t*.65);
        float current=p.x*4+p.y*.83+warp*1.9+curl*1.45-t*.18;
        float strand=band(frac(current)-.5,.115);
        float embers=band(curl-.49,.115);
        float white=saturate(seam*.56+light.y*.66+strand*.32);
        return _Party.rgb*(.045+light.x*1.6+strand*.82+seam*.92+embers*.28)+white.xxx;
    }
    ENDCG
    // Keep only the nearest suspended surface so that the back of a limb
    // never doubles the opacity or shows through a dissolving hand.
    Pass {
        Name "VACANT_DEPTH"
        ColorMask 0
        ZWrite On
        CGPROGRAM
        #pragma target 3.5
        #pragma vertex skinVertex
        #pragma fragment vacantDepth
        float4 vacantDepth(EmptyVertex i):SV_Target { return 0; }
        ENDCG
    }
    Pass {
        Name "VACANT_BODY"
        ZTest Equal
        ZWrite Off
        Blend One OneMinusSrcAlpha
        ColorMask RGB
        CGPROGRAM
        #pragma target 3.5
        #pragma vertex skinVertex
        #pragma fragment vacantBody
        sampler2D _MainTex;
        float4 _Color;
        float4 vacantBody(EmptyVertex i):SV_Target {
            float t=driftTime();
            float3 n=normalize(i.normal);
            float rim=pow(1-saturate(dot(n,normalize(i.eye))),2);
            float3 tex=tex2D(_MainTex,i.uv).rgb*_Color.rgb;
            float light=.48+.90*saturate(dot(n,normalize(float3(-.48,.71,-.62))))+.22*rim;
            float grey=dot(tex,float3(.2126,.7152,.0722))*light;
            float vacant=vacancyAt(i.p);
            float strength=_Instability*vacant;
            float face=1-smoothstep(.37,.63,i.p.y);
            float field=hollow(i.p,t);
            float edge=field-.562+rim*.056-(1-face)*.066+(_Instability-.72)*.12;
            float gap=smoothstep(-.045,.058,edge)*saturate(strength*1.55);
            float seam=band(edge-.009,.028)*strength;
            float opacity=lerp(1,.77,vacant)*(1-.94*gap);
            float3 surface=lerp(tex*light,grey.xxx,vacant);
            float3 plasma=resonance(i.p,t,seam)*(gap*.84+seam*.85);
            plasma+=(_Party.rgb+.32)*vacant*(1-vacant)*.84;
            plasma*=1-.79*smoothstep(.06,.16,edge);
            return float4(surface*opacity+plasma,opacity);
        }
        ENDCG
    }
    Pass {
        Name "VACANT_PLASMA"
        Cull Front
        Blend One One
        ZWrite Off
        ColorMask RGB
        CGPROGRAM
        #pragma target 3.5
        #pragma vertex vapourVertex
        #pragma fragment vapour
        float4 vapour(EmptyVertex i):SV_Target {
            float t=driftTime();
            float curl=cloud(i.p*8+float3(t*.23,-t*.85,0),.73*t);
            float veil=i.lift*(.085+1.85*band(curl-.53,.105));
            return float4(resonance(i.p,t,.2)*veil,0);
        }
        ENDCG
    }
    CGPROGRAM
    #pragma target 3.5
    #pragma surface surf Standard fullforwardshadows
    sampler2D _MainTex;
    fixed4 _Color;
    struct Input { float2 uv_MainTex; float3 worldPos; };
    void surf(Input i, inout SurfaceOutputStandard o) {
        float3 p=mul(_ToSoul,float4(i.worldPos,1)).xyz;
        if (_Dormant>0) {
            // Hand each recovered patch back to normal material lighting behind the front.
            float vacant=vacancyAt(p);
            clip(.27-vacant);
            o.Albedo=tex2D(_MainTex,i.uv_MainTex).rgb*_Color.rgb;
            o.Emission=(_Party.rgb+.32)*vacant*.65;
            return;
        }
        float edge=_Form-front(p);
        coverage(p);
        clip(edge);
        if (_Side!=0) {
            // Open small gaps only inside the moving reconstruction band.
            float bandWidth=.08*sin(UNITY_PI*_Travel);
            float pores=tex3D(_Cloud,p*2.6+_Clock*.014).r;
            clip(abs(boundary(p))-bandWidth*saturate((pores-.48)*6));
        }
        o.Albedo=tex2D(_MainTex,i.uv_MainTex).rgb*_Color.rgb;
        o.Emission=(_Party.rgb+.7)*pow(saturate(1-edge*10),3)*(1-smoothstep(.9,1,_Form));
    }
    ENDCG
    Pass {
        Blend One One
        ZWrite Off
        ColorMask RGB
        CGPROGRAM
        #pragma vertex vert
        #pragma fragment frag
        #pragma target 3.5
        struct V { float4 pos:SV_POSITION; float3 p:TEXCOORD0; float2 uv:TEXCOORD1; float2 energy:TEXCOORD2; };
        V vert(float4 v:POSITION,float2 uv:TEXCOORD0,float4 color:COLOR) {
            V o;
            o.p=mul(_ToSoul,mul(unity_ObjectToWorld,v)).xyz;
            o.pos=UnityObjectToClipPos(v);
            o.uv=uv; o.energy=color.rg;
            return o;
        }
        float4 frag(V i):SV_Target {
            if (_Dormant>0) discard;
            coverage(i.p);
            float edge=_Form-front(i.p);
            float gain=smoothstep(-.14,-.035,edge)*(1-smoothstep(.0,.22,edge))*(1-smoothstep(.83,1,_Form));
            float local=tex2D(_Wave,i.uv).r+.4*_Motion*i.energy.x;
            if (_Side!=0) local+=sin(UNITY_PI*_Travel)*saturate(1-abs(boundary(i.p))*5)*(.45+i.energy.y);
            gain+=local*smoothstep(-.04,.04,edge);
            float warp;
            float3 flow=float3(i.uv*2-1,i.p.z*.32);
            float2 light=vestigeLight(flow,i.p,length(mul(_ToSoul,float4(_WorldSpaceCameraPos,1)).xyz-i.p),_Clock*_Speed*UNITY_PI/12,warp);
            float3 radiance=_Party.rgb*(.11+light.x*2.6)+_Primary.rgb*light.y;
            return float4(gain*radiance*_Emission,0);
        }
        ENDCG
    }
}
}
