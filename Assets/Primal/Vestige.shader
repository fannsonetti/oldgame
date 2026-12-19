Shader "Primal/Vestige" {
Properties {
 _Length("Flare length",Range(0,2))=1
 _Instability("Instability",Range(0,2))=1
 _Grid("Sample offsets",2D)="gray"{}
 _Cloud("Noise",3D)=""{}
 _Party("Party",Color)=(1,1,1,1)
 _Primary("Resonance (linear)",Vector)=(.86,.93,1,1)
 _Density("Smoke density",Range(0,3))=1
 _Transparency("Smoke transparency",Range(0,1))=.32
 _Drift("Smoke speed",Float)=1
 _Frequency("Wave frequency",Float)=1
 _Amplitude("Wave amplitude",Float)=1
 _Distortion("Distortion",Float)=1
 _Emission("Emission",Float)=1.22
 _Speed("Speed",Float)=1
 _Samples("Samples across",Range(8,96))=32
 _Blend("Sample contribution",Range(0,1))=.92
 _ReshapeDuration("Gender change seconds", Range(.1,3))=.8
 _ColourDuration("Swatch seconds", Range(.01,1))=.25
 _Duration("Transformation seconds",Range(.1,6))=2
 _Seconds("Time offset",Float)=0
}
SubShader {
 Tags {"Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True"}
 Pass {
 Blend One One
 ColorMask RGB
 ZWrite Off
 Cull Off
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma target 4.5
 #include "UnityCG.cginc"
 #include "VestigeFields.cginc"
 float _Form, _Length, _Instability;
 float4 _Slices[160]; // left, right, height, depth in fold space
 struct V {
    float4 pos:SV_POSITION;
    float3 p:TEXCOORD0;
    float2 uv:TEXCOORD1;
    float4 attr:TEXCOORD2;
    float layer:TEXCOORD3;
    float3 fold:TEXCOORD4;
 };
 float seconds(){return (_Time.y+_Seconds)*_Speed;}

 // Each of the eight surfaces has five soft layers. UV0 stores length,
 // circumference, surface index and layer offset from the Blender study.
 V vert(float4 v:POSITION,float4 coord:TEXCOORD0){
    float layer=coord.w;
    float k=coord.z,u=coord.x,b=coord.y*6.283185;
    float flare=step(2.5,k);
    float t=seconds();
    float wave=6.8*u-2.35*t+k*2.01+.8*sin(t*.747+k);
    float pulse=sin(wave+.8*sin(2*b+wave*.47));
    float surge=.5+.5*sin(1.41*t-2.9*k+1.6*sin(.64*t+k)-u*2);
    float open=smoothstep(.04,.96,surge);
    float3 p=v.xyz;
    float edge=flare*u;
    float3 drift=float3(sin(wave),cos(wave*.89+k),sin(wave*.71+2*k));
    p+=edge*(.083*drift+.033*float3(cos(b),sin(b),cos(2*b))*pulse)*_Instability;
    p*=lerp(1,.4+open*.68*_Length,flare);
    p*=1+.105*pulse;
    float3 q=p;
    float stream=8*q.x-1.94*t+3.4*q.z+.8*sin(1.2*t);
    p.x*=1+.31*sin(1.19*t)+.14*cos(.63*t);
    p.y*=.96+.32*cos(1.36*t+.9);
    p.y+=.085*sin(stream)+q.x*.4*sin(.83*t)+.033*cos(13*q.z+t);
    p.x+=.067*cos(8*q.y+1.23*t+sin(stream)*.52);
    p.z+=.064*sin(7*q.y+1.6*t+q.x*5);
    float halo=layer*(layer*.45+.55);
    p+=halo*(.012+.019*u)*float3(cos(b+wave),sin(b-wave*.64),sin(b+.76*wave));
    p+=halo*.037*p;

    V o;
    o.layer=layer;
    o.uv=float2(.5+.23*cos(b+k+.27*pulse),u*.72+.12-.043*t)+float2(.13,.09)*k;
    o.attr=float4(lerp(.32,.41*open,flare),u,b,edge);
    // The last plume belongs to the head. Restore the original fold ordering
    // (four torso folds, then left/right arms and left/right legs).
    int fold=k<3 ? (int)k : k>6 ? 3 : k==5 ? 7 : k==6 ? 6 : (int)k+1;
    float3 flow=float3(cos(b),2*u-1,fold*3.17);
    o.fold=flow;
    t*=UNITY_PI/12;
    if (_Form>0) {
       int start=max(0,fold-3)*32;
       float row=saturate(flow.y*.5+.5)*31;
       int lo=min(30,(int)row);
       float4 span=lerp(_Slices[start+lo],_Slices[start+lo+1],row-lo);
       float angle=flow.x*1.65+flow.z*1.49+sin(flow.y*5+t)*.55;
       float width=max(.035,(span.y-span.x)*.5);
       float3 shell=float3((span.x+span.y)*.5+width*cos(angle),span.z,span.w+width*.6*sin(angle));
       float pull=smoothstep(0,.69,_Form);
       p=lerp(p,shell,pull)+p*(.32*pull*(1-smoothstep(.4,.94,_Form)));
    }
    o.pos=UnityObjectToClipPos(p);
    o.p=p;
    return o;
 }
 float4 frag(V i):SV_Target{
    float _Clock=seconds();
    float warp;
    float3 flow=float3(i.uv*2-1,i.p.z*.32);
    float2 fieldsLight=vestigeLight(flow,i.p,1.6,_Clock*UNITY_PI/12,warp);
    float3 light=_Party.rgb*(.11+fieldsLight.x*2.6)+fieldsLight.y;
    float u=i.attr.y,b=i.attr.z,e=i.attr.w;
    float3 n=normalize(cross(ddx(i.p),ddy(i.p)));
    float noise=tex3D(_Cloud,i.p*2+float3(.04*_Clock,-.12*_Clock,.07*_Clock)).r;
    float strand=pow(saturate(.5+.5*cos(9*b+u*10+warp*11+noise*7-_Clock*2)),5);
    float breakup=smoothstep(.24,.58,noise+.17*strand-.21*e);
    float soft=lerp(.03,1,smoothstep(.05,.84,abs(n.z)));
    float gain=i.attr.x*smoothstep(0,.21,u)*(1-smoothstep(.41,.99,u));
    gain*=lerp(.18,1,smoothstep(.2,.57,warp))*soft;
    gain*=lerp(1,breakup*(.29+2.3*strand),smoothstep(.06,.68,e));
    float hot=exp(-dot(i.p,i.p)*107);
    light+=(.39*hot+.08*strand);
    gain*=lerp(1,.56+.65*smoothstep(.35,.64,noise),1-smoothstep(.0,.33,_Form));
    gain*=(i.layer==0?.39:.1525);
    float3 radiance=light*gain;
    // Keep the original transformation envelope and per-member residual fade.
    if (_Form>0) {
       float3 view=ObjSpaceViewDir(float4(i.p,1));
       float2 energy=vestigeLight(i.fold,i.p,length(mul((float3x3)unity_ObjectToWorld,view)),_Clock*UNITY_PI/12,warp);
       float2 uv=i.fold.xy*i.fold.xy;
       float fade=pow(1-uv.x,2)*pow(max(0,1-uv.y*uv.y)*warp*1.87,3)*pow(abs(dot(n,normalize(view))),.45);
       float3 forming=(_Party.rgb*energy.x+_Primary.rgb*energy.y)*fade*.2;
       radiance=lerp(radiance,forming,smoothstep(0,.35,_Form));
    }
    return float4(radiance*_Emission*_Party.a,0);
 }
 ENDCG
 }
}
}
