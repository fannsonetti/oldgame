Shader "Hidden/Primal/Depth Pixelation"
{
    Properties { _MainTex ("Source", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize, _PixelSettings;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float _Falloff, _DepthTolerance, _InjuryBlur, _PixelationBlend;
            float eyeDepth(float2 uv) { return LinearEyeDepth(SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture,uv)); }
            float2 depthUV(float2 uv)
            {
                #if UNITY_UV_STARTS_AT_TOP
                if(_MainTex_TexelSize.y<0) uv.y=1-uv.y;
                #endif
                return uv;
            }
            float4 safeSample(float2 candidate,float2 original,float depth)
            {
                candidate=clamp(candidate,abs(_MainTex_TexelSize.xy)*.5,1-abs(_MainTex_TexelSize.xy)*.5);
                float error=abs(eyeDepth(depthUV(candidate))-depth);
                float valid=1-smoothstep(max(.03,depth*_DepthTolerance),max(.06,depth*_DepthTolerance*2),error);
                return tex2D(_MainTex,lerp(original,candidate,valid));
            }
            float4 grid(float2 uv,float size,float depth)
            {
                float2 dimensions=_MainTex_TexelSize.zw;
                float2 sampleUV=(floor(uv*dimensions/size)+.5)*size/dimensions;
                return safeSample(sampleUV,uv,depth);
            }
            fixed4 frag(v2f_img i) : SV_Target
            {
                float depth=eyeDepth(depthUV(i.uv));
                float t=pow(saturate((depth-_PixelSettings.z)/max(.01,_PixelSettings.w-_PixelSettings.z)),_Falloff);
                float size=lerp(1,lerp(_PixelSettings.y,_PixelSettings.x,t),_PixelationBlend);
                float lower=max(1,floor(size));
                float4 color=lerp(grid(i.uv,lower,depth),grid(i.uv,lower+1,depth),frac(size));
                if(_InjuryBlur<.001) return color;
                float2 blur=abs(_MainTex_TexelSize.xy)*_InjuryBlur;
                // two rings, deliberately ignoring depth: blurred vision has to soften silhouettes too
                float4 soft=0;
                for(int k=0;k<8;k++)
                {
                    float2 dir; sincos(k*.7853982,dir.y,dir.x);
                    soft+=tex2D(_MainTex,i.uv+dir*blur)+tex2D(_MainTex,i.uv+dir.yx*blur*.5);
                }
                return lerp(color,soft/16,saturate(_InjuryBlur));
            }
            ENDCG
        }
    }
}
