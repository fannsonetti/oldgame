 sampler2D _Grid;
 sampler3D _Cloud;
 float4 _Party,_Primary;
 float _Density,_Transparency,_Drift,_Frequency,_Amplitude,_Distortion,_Emission,_Speed,_Samples,_Blend,_Seconds;
 // Interpolate independent slices of a periodic gradient volume.
 float cloud(float3 p,float w){
    float3 a=(p+floor(w)*float3(7,11,5))/16;
    return lerp(tex3Dlod(_Cloud,float4(a,0)).r,tex3Dlod(_Cloud,float4(a+float3(7,11,5)/16,0)).r,smoothstep(0,1,frac(w)));
 }
 float fbm(float3 p,float w,int count){
    float total=0, weight=1, norm=0;
    for(int i=0;i<count;i++){
       total+=weight*cloud(p,w); norm+=weight;
       weight*=.54; p*=2; w*=2;
    }
    return total/norm;
 }
 float band(float a,float width){float x=saturate(1-abs(a)/width);return x*x;}
 float2 fields(float3 p,float t,float lens,float sampled,out float warp){
    float3 base=p*float3(.65,1.5,1)+float3(.14*(1-cos(2*t)),0,0);
    warp=fbm(base*1.4,.23*sin(2*t)*1.4,3);
    float offset=_Distortion*(1.75*(warp-.5)+1.24*(lens-.5));
    float q=p.x+offset,v=p.y;
    float a=sin((9*q+4*v+p.z)*_Frequency-4*t);
    float b=sin((12.7*q-9*v)*_Frequency+5*t);
    float c=sin((3.2*q+14*v)*_Frequency+2*t);
    float res=pow(saturate(.5+(a+b+c)/6),4);
    float f=1-.34*sampled;
    float lines=band(a*f,.128)+.59*band(b*f,.105)+.32*band(c*f,.095);
    float peak=band(a,.42)*(band(b,.39)+band(c,.38));
    float wave=.085*res+lines*(.147*(1-.64*sampled)+1.72*res*(1-.17*sampled))+.98*peak*(1+.24*sampled);
    float st=3*t*_Drift;
    float3 flow=p*float3(1,1.65,1)+float3(.18,-.28,.08)*sin(st)+float3(.71,.4,0)*offset;
    float mist=fbm(flow*2.25,.41*(1-cos(st))*2.25,6);
    float smoke=_Density*(1-_Transparency)*(2.05*pow(mist,6)+.17*band(mist-.49,.042));
    return float2(smoke+.165*res,wave*_Amplitude);
 }
 float2 vestigeLight(float3 flow,float3 local,float distanceToEye,float t,out float warp){
    float tmp;
    float lens=fbm(local.xzy*3.4,.42*sin(3*t)*3.4,3);
    float2 d=float2(.5,1.22)*_Samples;
    float2 offset=tex2D(_Grid,flow.xy*d/32).rg-.5;
    float2 light=fields(flow,t,lens,0,warp);
    float2 delta=float2(.14,-.18);
    float2 left=fields(flow+float3((offset+delta)/d,0),t,lens,1,tmp);
    float2 right=fields(flow+float3((offset-delta)/d,0),t,lens,1,tmp);
    light=lerp(light,(left+right)*.5,_Blend*pow(saturate(1.65/distanceToEye),.39));
    return light;
 }
