Shader "Hidden/Primal/Cloud Deck"
{
    // While the camera is above the clouds, a flat surface at the top of the cloud layer carries the clouds below it, depth
    // tested against the world, so the ground under the clouds is hidden by them (the sky dome is drawn behind everything).
    // Peaks taller than the clouds still poke through. Same trace as the sky (CloudTrace.cginc); WorldSky drives it.
    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "PS1Common.cginc"
            #include "CloudTrace.cginc"

            float4 _CloudDeck; // xyz = centre, z unused here, see WorldSky; .z = radius
            struct v2f { float4 position : SV_POSITION; float3 world : TEXCOORD0; float4 screen : TEXCOORD1; };

            v2f vert(float4 vertex : POSITION)
            {
                v2f o;
                o.world = mul(unity_ObjectToWorld, vertex).xyz;
                o.position = UnityWorldToClipPos(o.world);
                o.screen = ComputeScreenPos(o.position);
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float3 ro = _WorldSpaceCameraPos;
                if (length(i.world.xz - ro.xz) > _CloudDeck.z) discard; // beyond it, the sky dome draws the clouds
                float3 ray = normalize(i.world - ro);
                PrimalCloudLight L = PrimalCloudLighting();
                float3 haze0 = lerp(_PS1_FogColor.rgb, _PS1_SunFog.rgb, pow(saturate(dot(normalize(ray.xz + .00001), normalize(L.light.xz + .00001))), 3) * _PS1_SunFog.a);
                float4 c = PrimalTraceClouds(ro, ray, haze0, L);
                if (c.a <= .003) discard;
                float3 col = PS1Quantize(c.rgb / c.a, i.screen.xy / i.screen.w * _ScreenParams.xy);
                return float4(col * c.a, c.a);
            }
            ENDCG
        }
    }
}
