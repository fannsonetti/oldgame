#ifndef PRIMAL_CLOUD_TRACE_INCLUDED
#define PRIMAL_CLOUD_TRACE_INCLUDED
#include "Clouds.cginc"
#include "TerrainSurface.cginc"

// The clouds as seen along one ray, shared by the sky dome (WorldSky.shader) and the deck drawn over the world when flying
// above it (CloudDeck.shader). Traced from the real camera, so they keep their place in the world, show parallax, and can be
// flown under, through and over.
//
// The weather simulates clouds as 32 m columns (the cloud map, mirrored on the CPU by CloudField). What is drawn is finer:
// a grid of cloud "pixels" (4 m near, coarser with distance so each stays about two screen pixels) whose opacity, height and
// tone come from the map, filtered, plus procedural detail anchored in cloud space. Light is absorbed through the volume
// (Beer-Lambert), not stacked box by box, so a connected cloud reads as one body: thin edges and wisps let light through,
// deep cores turn solid. Shading is per cloud pixel and banded, which gives the textured, pixelated look of the old
// projected clouds. The far sky and the high layer use the same cells and shading, so every layer shares one style.

float3 _SunDirection;
float _Daylight, _Twilight, _Cover;
float4 _CloudLook; // x = cells traced, y = traced range (m), z = sun rays (negative: no rain veil), w = lightning flash

#define PRIMAL_CLOUD_EXTINCTION (1.0 / 22) // per metre at full opacity: 22 m of thick cloud hides most of what is behind it

struct PrimalCloudLight { float3 lit, shade, light, flash; };

PrimalCloudLight PrimalCloudLighting()
{
    PrimalCloudLight o;
    o.lit = lerp(float3(.07,.09,.14), lerp(float3(.90,.90,.89), float3(1,.56,.30), saturate(_Twilight * 1.3)), _Daylight);
    o.shade = lerp(float3(.025,.035,.06), lerp(float3(.50,.56,.66), float3(.34,.29,.47), saturate(_Twilight * 1.3)), _Daylight);
    o.lit = lerp(o.lit, lerp(o.shade, o.lit, .6), _Cover * .6); // flatter grey light under a full sky
    o.shade *= lerp(1, .42, _Cover);
    o.flash = float3(.75,.8,1) * _CloudLook.w;
    o.light = _SunDirection.y >= -.05 ? _SunDirection : -_SunDirection;
    return o;
}

// Size of a cloud pixel at distance t: a power of two from 4 m, about two screen pixels across (never finer than 1/320 of
// the view's height, so full-resolution screens stay affordable); coarser along grazing rays, which cross many more.
float PrimalCloudCellSize(float t, float graze)
{
    float m11 = unity_CameraProjection._m11;
    float angle = max(4 / (_ScreenParams.y * m11), 2 / (320 * m11));
    return 4 * exp2(clamp(floor(log2(max(t * angle * graze, 4) / 4)), 0, 6));
}

// Cloud pixels of size s line up with the map's texel centres (so they never straddle an empty-space square) and, when
// coarser than a column, with cloud space, so distant pixels do not crawl as the map recentres.
float2 PrimalCloudGrid(float s)
{
    return _PrimalCloudFrame.z * .5 - frac(_PrimalCloudAnchor.xy * _PrimalCloudFrame.z / s) * s;
}

struct PrimalCloudCell { float opacity, bottom, top, rain, thick, vary; };

// The cloud base is not one flat sheet: where a formation is dense its belly hangs below the deck, in broad dips and pockets
// (two octaves at about 640 m and 220 m, so it stays coherent from the ground), while thin and edge parts ride above it.
// Even a thin overcast sheet undulates (the .08 floor); towering formations hang deepest.
// q = cloud space in columns. Returns metres above (+) or below (-) the deck; never deeper than PrimalCloudHangMax.
// Mirrored by CloudField.Underside for the camera's in-cloud test.
float PrimalCloudHangMax(float thick) { return (.08 + .5 * thick) * _PrimalCloudLayer.y; }
float PrimalCloudUnderside(float2 q, float opacity, float thick)
{
    float shape = PrimalValueNoise(q / 20 + 51.3) * .65 + PrimalValueNoise(q / 7 + 23.9) * .35;
    float core = saturate((opacity - .25) / .5);
    float hang = core * smoothstep(.2, .8, shape) * PrimalCloudHangMax(thick);
    float lift = (1 - core) * (1 - shape) * .3 * thick * _PrimalCloudLayer.y;
    return lift - hang;
}

// One cloud pixel, centred at c (metres from the map's corner).
PrimalCloudCell PrimalCloudAt(float2 c, float s)
{
    PrimalCloudCell o = (PrimalCloudCell)0;
    float colSize = _PrimalCloudFrame.z;
    float4 m = tex2Dlod(_PrimalCloudMap, float4(c / (colSize * _PrimalCloudFrame.w), 0, max(0, log2(s / colSize))));
    if (m.r < .015) return o;
    float2 f = _PrimalCloudAnchor.xy * (colSize / 4) + c / 4; // cloud space, 4 m units
    float fine = saturate(1.6 - s / 16), broad = saturate(2 - s / 64); // detail the pixel is big enough to show
    float n = lerp(.5, PrimalValueNoise(f / 8 + 3.1) * .6 + lerp(.5, PrimalValueNoise(f / 3 + 19.7), fine) * .4, broad);
    o.vary = PrimalHash(floor(_PrimalCloudAnchor.xy * (colSize / s) + (c - colSize * .5) / s), 7);
    float cut = m.r - .12 + (n - .5) * .5 * saturate(m.r * 6);
    float edge = saturate(cut * 4);
    if (cut <= 0)
    {
        // now and then a lone pixel just off a formation's edge
        if (cut < -.08 || o.vary < .986) return o;
        edge = 0;
    }
    o.opacity = saturate(m.r * 1.25) * lerp(.4, 1, edge) * (.85 + .3 * o.vary);
    float h = min(m.g * _PrimalCloudLayer.y * (.7 + .6 * n) * lerp(.35, 1, edge), _PrimalCloudLayer.y);
    float base = _PrimalCloudLayer.x + (edge < .5 && o.vary > .6 ? s : 0); // ragged edges sit a pixel higher
    o.top = base + max(1, round(h / s)) * s; // tops as before
    float under = PrimalCloudUnderside(_PrimalCloudAnchor.xy + c / colSize, m.r, m.g);
    o.bottom = min(base + round(under / s) * s, o.top - s); // whole pixels, never above the top
    o.rain = m.b; o.thick = m.g;
    return o;
}

// The colour of a cloud pixel seen at height y: sunlight left after the cloud above it and the neighbour toward the sun,
// darker bellies, light-filled thin parts, a silver glow through thin edges near the sun; banded into five tones.
float3 PrimalCloudShade(PrimalCloudCell c, float2 centre, float s, float y, float3 ray, float t, float3 haze0, PrimalCloudLight L)
{
    float3 light = L.light;
    y = c.bottom + (min(floor((y - c.bottom) / s), (c.top - c.bottom) / s - 1) + .5) * s; // whole pixels vertically too
    float rise = saturate((y - c.bottom) / max(c.top - c.bottom, s));
    float sigma = c.opacity * PRIMAL_CLOUD_EXTINCTION;
    float2 toward = round(normalize(light.xz + 1e-5) * 1.2);
    PrimalCloudCell nb = PrimalCloudAt(centre + toward * s, s);
    float side = y > nb.bottom ? nb.opacity * saturate((nb.top - y - s) / (3 * s)) : 0; // in the shadow of the pixel toward the sun
    float sun = exp(-(sigma * (c.top - y) / max(light.y, .25) * .08 + side * 1.2));
    float lit = lerp(.3, 1, sun) * lerp(.55, 1, saturate(rise * 2)); // bellies darkest
    lit += (1 - c.opacity) * .25 * (1 - _Cover * .7); // thin cloud stays light
    lit += (c.vary - .5) * .2;                        // pixel-to-pixel texture
    lit -= clamp((_PrimalCloudLayer.x - c.bottom) / 220, -.4, 1) * .2 * (1 - saturate(rise * 3)); // deep bellies darker, raised bases lighter
    lit = floor(saturate(lit) * 5 + .5) / 5;
    float3 col = lerp(L.shade * (1 - .55 * c.thick), L.lit, lit);
    float behind = pow(saturate(dot(ray, light)), 10) * (1 - c.opacity * .55) * (1 - c.thick); // light through thin edges
    col += lerp(float3(1,.88,.66), float3(1,.55,.25), _Twilight) * behind * .6 * saturate(light.y * 4 + .3) * _Daylight;
    col *= 1 - .5 * c.rain; // rain clouds are dark
    col += L.flash * (lit + .3);
    return lerp(col, haze0, saturate(1 - exp(-t / 16000)) * .85); // aerial distance
}

// Premultiplied: returns colour * coverage in rgb and coverage in a.
float4 PrimalTraceClouds(float3 ro, float3 ray, float3 haze0, PrimalCloudLight L)
{
    if (_PrimalCloudLayer.y <= 0) return 0;
    float colSize = _PrimalCloudFrame.z, columns = _PrimalCloudFrame.w, span = colSize * columns;
    float tallest = _PrimalCloudLayer.y, deck = _PrimalCloudLayer.x;
    float3 cloud = 0; float T = 1;
    float ry = abs(ray.y) < 1e-5 ? 1e-5 : ray.y, graze = clamp(.4 / abs(ry), 1, 4);
    float2 P0 = ro.xz - _PrimalCloudCamera.xz - _PrimalCloudFrame.xy;
    float2 D = ray.xz + float2(ray.x == 0 ? 1e-6 : 0, ray.z == 0 ? 1e-6 : 0), dir = sign(D);
    float2 mapOut = (max(dir, 0) * span - P0) / D;
    float ta = (deck - PrimalCloudHangMax(1) - 8 - ro.y) / ry, tb = (deck + tallest + 8 - ro.y) / ry;
    float t = max(0, min(ta, tb)), tExit = min(min(max(ta, tb), _CloudLook.y), min(mapOut.x, mapOut.y));
    float s = 0, tSquare = -1; float2 cc = 0, tMax = 0, tDelta = 0, grid = 0;
    int steps = (int)_CloudLook.x;
    [loop] for (int k = 0; k < 192 && k < steps && t < tExit && T > .03; k++)
    {
        float want = PrimalCloudCellSize(t, graze);
        // empty-space skip: the square between four map texel centres bounds every pixel inside it, so one with no cloud,
        // or none reaching the ray's height, is crossed in one step
        if (want < colSize && t >= tSquare)
        {
            float2 K = floor((P0 + D * (t + .01)) / colSize - .5), uv = (K + .5) / columns, du = float2(1 / columns, 0);
            float4 a = tex2Dlod(_PrimalCloudMap, float4(uv, 0, 0)), b = tex2Dlod(_PrimalCloudMap, float4(uv + du.xy, 0, 0));
            float4 c = tex2Dlod(_PrimalCloudMap, float4(uv + du.yx, 0, 0)), d = tex2Dlod(_PrimalCloudMap, float4(uv + du.xx, 0, 0));
            float2 hi = max(max(a.rg, b.rg), max(c.rg, d.rg));
            float2 bound = ((K + .5 + max(dir, 0)) * colSize - P0) / D;
            tSquare = min(bound.x, bound.y);
            float tOut = min(tSquare, tExit), y0 = ro.y + ray.y * t, y1 = ro.y + ray.y * tOut;
            float roof = deck + max(1.3 * hi.y * tallest, want) + 2 * want;
            float floorY = deck - PrimalCloudHangMax(hi.y) - want; // the lowest a hanging belly here can reach
            if (hi.x < .015 || min(y0, y1) > roof || max(y0, y1) < floorY) { t = max(tOut, t + .01); s = 0; continue; }
        }
        if (want != s)
        {
            s = want; grid = PrimalCloudGrid(s);
            float2 p = P0 + D * t - grid;
            cc = floor(p / s); tDelta = abs(s / D); tMax = t + ((cc + max(dir, 0)) * s - p) / D;
        }
        float tNext = min(min(tMax.x, tMax.y), tExit);
        float2 centre = (cc + .5) * s + grid;
        PrimalCloudCell cell = PrimalCloudAt(centre, s);
        if (cell.opacity > 0)
        {
            float u = (cell.bottom - ro.y) / ry, v = (cell.top - ro.y) / ry;
            float t0 = max(t, min(u, v)), t1 = min(tNext, max(u, v));
            if (t1 > t0)
            {
                float tm = t0 + min(t1 - t0, 1 / (cell.opacity * PRIMAL_CLOUD_EXTINCTION)) * .5; // shade the depth that is seen
                float a = 1 - exp(-cell.opacity * PRIMAL_CLOUD_EXTINCTION * (t1 - t0));
                cloud += PrimalCloudShade(cell, centre, s, ro.y + ray.y * tm, ray, tm, haze0, L) * a * T;
                T *= 1 - a;
            }
        }
        if (tMax.x < tMax.y) { t = tMax.x; tMax.x += tDelta.x; cc.x += dir.x; }
        else { t = tMax.y; tMax.y += tDelta.y; cc.y += dir.y; }
    }
    // beyond the traced range: the same cloud pixels, read once at mid deck
    float tFar = (deck + .2 * tallest - ro.y) / ry;
    if (T > .03 && tFar > 0 && tFar > t)
    {
        float sF = PrimalCloudCellSize(tFar, graze);
        float2 gF = PrimalCloudGrid(sF), centre = (floor((P0 + D * tFar - gF) / sF) + .5) * sF + gF;
        if (all(centre > 0) && all(centre < span))
        {
            PrimalCloudCell cell = PrimalCloudAt(centre, sF);
            if (cell.opacity > 0)
            {
                float a = 1 - exp(-cell.opacity * PRIMAL_CLOUD_EXTINCTION * min((cell.top - cell.bottom) / max(abs(ray.y), .06), 3 * sF));
                cloud += PrimalCloudShade(cell, centre, sF, lerp(cell.bottom, cell.top, .45), ray, tFar, haze0, L) * a * T;
                T *= 1 - a;
            }
        }
        else
        {
            // past the map's edge the sky carries on with the map's average cover, so it never just ends
            float4 m = tex2Dlod(_PrimalCloudMap, float4(.5, .5, 0, 9));
            float3 col = lerp(L.shade * (1 - .3 * m.g), L.lit, .6) * (1 - .45 * m.b) + L.flash * .6;
            col = lerp(col, haze0, saturate(1 - exp(-tFar / 16000)) * .85);
            float a = saturate(m.r * 1.6 * 1.15);
            cloud += col * a * T; T *= 1 - a;
        }
    }
    // the high layer: thin pale streaks far above the deck, in the same pixels
    float tHigh = (_PrimalCloudLayer.z - ro.y) / ry;
    if (T > .03 && tHigh > 0 && tHigh < 40000)
    {
        float sH = max(8, PrimalCloudCellSize(tHigh, 1));
        float2 gH = PrimalCloudGrid(sH), centre = (floor((P0 + D * tHigh - gH) / sH) + .5) * sH + gH;
        if (all(centre > 0) && all(centre < span))
        {
            float h = tex2Dlod(_PrimalCloudMap, float4(centre / span, 0, max(0, log2(sH / colSize)))).a;
            float2 X = _PrimalCloudAnchor.xy * colSize + centre;
            float vary = PrimalHash(floor(_PrimalCloudAnchor.xy * (colSize / sH) + (centre - colSize * .5) / sH), 9);
            float n = PrimalValueNoise(float2(X.x / 70, X.y / 24) + 77.7) * saturate(2 - sH / 64) + .5 * (1 - saturate(2 - sH / 64));
            h = saturate(h * 1.3 - .1 + (n - .5) * .45 * saturate(h * 6)) * (.8 + .4 * vary) * .5 * smoothstep(.02, .15, abs(ray.y));
            float lit = floor((.82 + (vary - .5) * .16) * 5 + .5) / 5;
            float3 col = lerp(L.shade, L.lit, lit) + L.flash * .4;
            col = lerp(col, haze0, saturate(1 - exp(-tHigh / 16000)) * .85);
            cloud += col * h * T; T *= 1 - h;
        }
    }
    return float4(cloud, 1 - T);
}

#endif
