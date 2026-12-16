#ifndef PRIMAL_CLOUDS_INCLUDED
#define PRIMAL_CLOUDS_INCLUDED

// The world's cloud map, rendered each frame by WeatherSystem (Hidden/Primal/Cloud Map) around the local camera. One texel is
// one cloud column of _PrimalCloudFrame.z metres, anchored to the clouds (world minus wind drift), so formations stay put
// in the world while the map follows the player. rgba = opacity, thickness, rain, high-layer opacity.
// All zero (the main menu, or before the weather starts) means no clouds and no cloud shadows.
sampler2D _PrimalCloudMap;
float4 _PrimalCloudFrame;   // xy = map origin relative to _PrimalCloudCamera (m), z = column size (m), w = columns across
float4 _PrimalCloudLayer;   // x = low deck base altitude, y = tallest column (m), z = high layer altitude, w = shadow strength
float4 _PrimalCloudCamera;  // xyz = where the map was built from
float4 _PrimalCloudAnchor;  // xy = cloud-space index of the map's first column, so drawn detail stays with the clouds

float2 PrimalCloudUV(float2 worldXZ)
{
    return (worldXZ - _PrimalCloudCamera.xz - _PrimalCloudFrame.xy) / max(_PrimalCloudFrame.z * _PrimalCloudFrame.w, 1);
}

// Sunlight left after the clouds between this point and the sun, 0..1 (1 = clear). Sampled bilinearly, so the shadow edge is
// soft across one column; thin clouds let part of the light through. Per vertex in the world shaders.
float PrimalCloudShadow(float3 world)
{
    if (_PrimalCloudLayer.w <= 0) return 1;
    float3 toLight = _WorldSpaceLightPos0.xyz;
    float lift = max(_PrimalCloudLayer.x + 60 - world.y, 0) / max(toLight.y, .2);
    float2 uv = PrimalCloudUV(world.xz + toLight.xz * lift);
    if (any(uv < 0) || any(uv > 1)) return 1;
    float4 m = tex2Dlod(_PrimalCloudMap, float4(uv, 0, 1));
    return 1 - _PrimalCloudLayer.w * saturate(m.r * lerp(.55, 1, m.g));
}

#endif
