Shader "Primal/Lunar Rock"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            float3 _LightDir;
            float _Illumination;
            struct varyings
            {
                float4 pos : SV_POSITION;
                float3 p : TEXCOORD0;
                float3 n : TEXCOORD1;
                float3 up : TEXCOORD2;
                float3 tint : COLOR;
                SHADOW_COORDS(3)
            };
            varyings vert(appdata_full v)
            {
                varyings o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.p=v.vertex.xyz;
                o.n=UnityObjectToWorldNormal(v.normal);
                o.up=UnityObjectToWorldDir(v.vertex.xyz);
                o.tint=v.color.rgb;
                TRANSFER_SHADOW(o);
                return o;
            }
            float grain(float3 cell)
            {
                cell=frac(cell*.1031);
                cell+=dot(cell,cell.yzx+33.33);
                return frac((cell.x+cell.y)*cell.z)-.5;
            }
            float4 frag(varyings i):SV_Target
            {
                float3 facet=normalize(cross(ddy(i.p),ddx(i.p)));
                facet*=sign(dot(facet,i.p));
                float3 n=normalize(lerp(i.n,UnityObjectToWorldDir(facet),.38));
                float light=saturate(dot(n,_LightDir))*smoothstep(0,.06,dot(normalize(i.up),_LightDir));
                float3 d=normalize(i.p);
                float footprint=length(fwidth(d));
                float chips=grain(floor(d*740))*.076*saturate(1-footprint*600)
                    +grain(floor(d*4200))*.11*saturate(1-footprint*3200);
                return float4((i.tint+chips)*(.055+1.38*light*SHADOW_ATTENUATION(i)*_Illumination),1);
            }
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}
