Shader "Vestige/Upper Atmosphere"
{
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" }
        Cull Front ZWrite Off Blend One One ColorMask RGB
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float3 _SunDirection;
            float _Formation;
            struct V { float4 pos:SV_POSITION; float3 radial:TEXCOORD0; };
            V vert(appdata_base v)
            {
                V o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.radial=UnityObjectToWorldNormal(v.normal);
                return o;
            }
            float4 frag(V i):SV_Target
            {
                float3 eye=UNITY_MATRIX_V[2].xyz;
                float3 n=normalize(i.radial);
                float3 tangent=n-eye*dot(n,eye);
                // Back faces behind the opaque disk fail the depth test. Estimate
                // optical depth at the closest approach of each remaining ray.
                float height=max(0,length(tangent)*1.09-1);
                float day=smoothstep(-.38,.68,dot(tangent,_SunDirection));
                float3 air=float3(.039,.154,.36)*exp(-height*84);
                air+=float3(.008,.026,.079)*exp(-height*39);
                float3 rim=float3(.32,.54,.71)*exp(-height*310);
                float3 scatter=air*(.13+.87*day)+rim*(.07+.93*day*day);
                return float4(scatter*(1-smoothstep(.058,.089,height))*_Formation,0);
            }
            ENDCG
        }
    }
}
