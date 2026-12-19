Shader "Hidden/Primal/Depth Caster"
{
    Properties { _MainTex("Texture",2D)="white" {} _Cutoff("Cutoff",Float)=0 _Wind("Wind",Float)=0 _Cull("Cull",Float)=2 _CameraVisibility("Visibility",Float)=1 _MushroomVisibility("Reaction visibility",Float)=1 }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            Cull [_Cull]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "PS1Common.cginc"
            sampler2D _MainTex,_RegionTex;float4 _MainTex_ST;float _HideHead,_Cloth; // first person (PS1Lit): the unseen head casts its shadow but is not in the view's depth
            float _Cutoff,_Wind,_CameraVisibility,_MushroomVisibility;
            struct input { float4 vertex:POSITION;float3 normal:NORMAL;float2 uv:TEXCOORD0;float4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct output { V2F_SHADOW_CASTER;float2 uv:TEXCOORD1; };
            output vert(input v)
            {
                output o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 wpos=mul(unity_ObjectToWorld,v.vertex).xyz;
                float ph=_PS1_WindTime+dot(wpos.xz,float2(.11,.07));
                wpos.xz+=float2(sin(ph*1.3),cos(ph*.9))*v.color.a*_Wind*(.6+.4*sin(ph*.31));
                v.vertex=mul(unity_WorldToObject,float4(wpos,1));
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                o.pos=lerp(PS1Snap(o.pos),o.pos,step(1e-6,abs(unity_LightShadowBias.z)+abs(unity_LightShadowBias.x)));o.uv=TRANSFORM_TEX(v.uv,_MainTex);return o;
            }
            float4 frag(output i):SV_Target { if(_HideHead>.5&&_Cloth<.5&&abs(unity_LightShadowBias.z)+abs(unity_LightShadowBias.x)<1e-6)clip(floor(tex2D(_RegionTex,i.uv).r*255/40+.5)==1?-1:1);clip(tex2D(_MainTex,i.uv).a-_Cutoff);uint2 cell=uint2(i.pos.xy)%4;clip(_CameraVisibility * _MushroomVisibility-(ps1Bayer[cell.y*4+cell.x]+.5)/16);SHADOW_CASTER_FRAGMENT(i) }
            ENDCG
        }
    }
}
