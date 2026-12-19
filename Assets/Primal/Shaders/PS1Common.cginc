#ifndef PS1_COMMON_INCLUDED
#define PS1_COMMON_INCLUDED

// Globals driven by PS1RenderSettings (Graphics settings page).
float4 _PS1_SnapRes;      // xy = snap grid in pixels (0 disables)
float  _PS1_Affine;       // 0 = perspective-correct, 1 = full affine warp
float  _PS1_Dither;       // 0/1
float  _PS1_ColorDepth;   // levels per channel, e.g. 32 (15-bit)
float  _PS1_FogDensity;
float  _PlanetFogLift;
float4 _PS1_FogColor;
float  _PS1_Brightness;
float  _PS1_WindTime;
// World grade, set per camera. All zero = unchanged (the main menu).
float  _PS1_FogStart;        // metres of clear air before fog begins
float  _PS1_FogFloor;        // share of surface colour that survives any distance
float4 _PS1_SunFog;          // rgb = fog colour toward the sun, a = strength
float4 _PS1_AmbientGround;   // rgb = ambient from below, a = strength
float4 _PS1_Grade;           // x = extra contrast, y = extra saturation
float4 _PS1_ShadowTint;      // rgb added to the darks
float  _PS1_Detail;          // draw-distance setting 0..2: scales decorative sky/atmosphere cost

float4 PS1Snap(float4 clip)
{
    if (_PS1_SnapRes.x <= 0) return clip;
    float2 ndc = clip.xy / clip.w;
    ndc = floor(ndc * _PS1_SnapRes.xy + 0.5) / _PS1_SnapRes.xy;
    clip.xy = ndc * clip.w;
    return clip;
}

// Exp2 fog evaluated per vertex, like the hardware did it.
float PS1Fog(float viewDist, float scale)
{
    float d = max(viewDist - _PS1_FogStart, 0) * _PS1_FogDensity * scale;
    // the floor gives out between 2000 and 3200 m so the sea melts into the sky before the far plane
    float transmittance = max(saturate(exp2(-d * d)), _PS1_FogFloor * saturate((3200 - viewDist) / 1200));
    return lerp(transmittance, 1, _PlanetFogLift);
}

static const float ps1Bayer[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

float3 PS1Quantize(float3 linearCol, float2 pixel)
{
    float3 c = LinearToGammaSpace(max(linearCol, 0)) * _PS1_Brightness;
    float luma = dot(c, float3(.299, .587, .114));
    c = lerp(luma.xxx, c, 1 + _PS1_Grade.y);
    c = (c - .4) * (1 + _PS1_Grade.x) + .4;
    float dark = saturate(1 - luma * 1.6);
    c += _PS1_ShadowTint.rgb * dark * dark;
    float levels = max(_PS1_ColorDepth, 2) - 1;
    if (_PS1_Dither > 0)
    {
        uint2 p = uint2(pixel) % 4;
        float b = ps1Bayer[p.y * 4 + p.x] / 16.0 - 0.5;
        c += b * _PS1_Dither / levels;
    }
    c = floor(saturate(c) * levels + 0.5) / levels;
    return GammaToLinearSpace(c);
}

#include "Clouds.cginc"

#endif
