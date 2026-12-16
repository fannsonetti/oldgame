// Mid-range stand-ins for the scattered wildflower models (WorldScatter.Grass): a small crossed card per flower in its
// species' muted colour, shown only inside a distance window. Nearer, the models take over; further, the meadow tint does.
Shader "Primal/Flower Distant"
{
    Properties
    {
        _Window ("Fade in start, in end, out start, out end (m)", Vector) = (55,70,105,130)
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap
            #include "UnityCG.cginc"
            #include "PS1Common.cginc"
            #include "TerrainSurface.cginc"
            float4 _Window, _LightColor0;
            struct v2f { float4 pos:SV_POSITION; float3 col:COLOR; float3 world:TEXCOORD0; float2 fog:TEXCOORD1; float show:TEXCOORD2; };
            v2f vert(float4 vertex:POSITION, float4 color:COLOR)
            {
                v2f o;
                float3 p=mul(unity_ObjectToWorld,vertex).xyz;
                float d=distance(p,_WorldSpaceCameraPos);
                o.show=smoothstep(_Window.x,_Window.y,d)*(1-smoothstep(_Window.z,_Window.w,d));
                float3 n=float3(0,1,0);
                o.col=color.rgb*(PrimalGroundAmbient(p,n)+_LightColor0.rgb*saturate(dot(n,_WorldSpaceLightPos0.xyz)));
                float toSun=saturate(dot(normalize(p.xz-_WorldSpaceCameraPos.xz+1e-4),normalize(_WorldSpaceLightPos0.xz+1e-4)));
                o.fog=float2(PS1Fog(d,1),toSun*toSun*toSun*_PS1_SunFog.a);
                o.world=p; o.pos=PS1Snap(mul(UNITY_MATRIX_VP,float4(p,1)));
                return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                clip(i.show-PrimalHash(i.world.xz*6,11)-.001); // dithered, world-anchored fade: no popping, no crawling
                float3 col=lerp(lerp(_PS1_FogColor.rgb,_PS1_SunFog.rgb,i.fog.y),i.col,i.fog.x);
                return fixed4(PS1Quantize(col,i.pos.xy),1);
            }
            ENDCG
        }
    }
}
