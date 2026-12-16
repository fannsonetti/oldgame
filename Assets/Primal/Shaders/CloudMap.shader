Shader "Hidden/Primal/Cloud Map"
{
    // Builds the cloud map (see Clouds.cginc): one texel per cloud column. The field is a function of the column's cloud-space
    // index, the world seed and the weather, so every client builds the same clouds. Mirrored exactly by CloudField.cs.
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "PS1Common.cginc"
            #include "TerrainSurface.cginc"

            float4 _CloudOrigin;  // xy = cloud-space index of the first column, zw = its centre relative to the camera (m)
            float4 _CloudShape;   // x = coverage, y = thickness, z = density, w = column size (m)
            float4 _CloudSeed;    // xy = seed offset, z = precipitation, w = share of it outside weather cells
            float4 _CloudHigh;    // x = high-layer coverage
            float4 _WeatherCells[4]; // xy = centre relative to the camera, z = radius, w = strength
            float4 _CloudLocal;      // a local test cell (setweather kind local): xy = centre relative to the camera, z = radius, w = strength
            float4 _CloudLocalShape; // how it differs from the weather at its centre: x = coverage, y = thickness, z = precipitation (absolute), w = density
            float _CloudColumns;

            float CloudFront(float2 rel)
            {
                float f = 0;
                for (int k = 0; k < 4; k++)
                    f = max(f, _WeatherCells[k].w * smoothstep(1, .25, length(rel - _WeatherCells[k].xy) / max(_WeatherCells[k].z, 1)));
                return f;
            }

            float4 frag(v2f_img i) : SV_Target
            {
                float2 texel = floor(i.uv * _CloudColumns);
                float2 c = _CloudOrigin.xy + texel;
                float front = CloudFront(_CloudOrigin.zw + texel * _CloudShape.w);
                float2 p = c + _CloudSeed.xy;
                float broad = PrimalValueNoise(p / 64);
                float coarse = PrimalValueNoise(p / 20) * .55 + PrimalValueNoise(p / 8 + 17.1) * .3;
                float d = (coarse + PrimalValueNoise(p / 3 + 41.7) * .15) * .7 + broad * .45 - .15;
                float dome = (coarse + .075) * .7 + broad * .45 - .15; // without the finest octave: heights rise in smooth domes
                float lf = _CloudLocal.w * smoothstep(1, .25, length(_CloudOrigin.zw + texel * _CloudShape.w - _CloudLocal.xy) / max(_CloudLocal.z, 1));
                float cover = saturate(_CloudShape.x + front * .35 + lf * _CloudLocalShape.x);
                float density = _CloudShape.z + lf * _CloudLocalShape.w, thickness = _CloudShape.y + lf * _CloudLocalShape.y;
                float threshold = lerp(.95, .08, cover);
                float edge = saturate((d - threshold) / .14);
                float opacity = 0, thick = 0;
                if (d > threshold)
                {
                    // ragged notches at the edges; thicker where towers rise from the deck
                    if (PrimalHash(c, 3) >= .08 * saturate(1 - edge * 5)) // notches only at the very edge
                    {
                        opacity = lerp(.3, 1, edge) * density;
                        float tower = PrimalValueNoise(p / 28 + 91.3);
                        float rise = saturate((dome - threshold) / .22);
                        thick = saturate(rise * (.2 + tower * tower * 1.6) * thickness + front * .45 * rise);
                    }
                }
                else if (d > threshold - .08 && PrimalHash(c, 5) > .992) opacity = .45 * density; // a stray lone column
                float rain = opacity > 0 ? saturate(lerp(_CloudSeed.z * (_CloudSeed.w + (1 - _CloudSeed.w) * front), _CloudLocalShape.z, lf)) * lerp(.4, 1, edge) : 0;
                float streak = PrimalValueNoise(float2(p.x / 90, p.y / 18) + 500.5) * .7 + PrimalValueNoise(p / 11 + 230.3) * .3;
                float high = smoothstep(1 - _CloudHigh.x * .6, 1.05 - _CloudHigh.x * .6, streak) * _CloudHigh.x;
                return float4(opacity, thick, rain, high);
            }
            ENDCG
        }
    }
}
