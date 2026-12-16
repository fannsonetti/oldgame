"""Primitive hide set atlas: 128x128, four 64 px tiles, PS1 flat colour steps, point filtered.
Run in Blender: import hide_tex; hide_tex.paint()  -> writes //hide_tex.png
Tiles (col,row from top-left): 0 hide (pale scraped hide panels), 1 smoked (darker panels),
2 patch (small mismatched scraps), 3 thong (twisted rawhide lace)."""
import bpy
import numpy as np

T = 64
ORDER = ['hide', 'smoked', 'patch', 'thong']


def _noise(rng, cells):
    g = rng.random((cells, cells))
    y, x = np.mgrid[0:T, 0:T] * cells / T
    x0, y0 = x.astype(int) % cells, y.astype(int) % cells
    x1, y1 = (x0 + 1) % cells, (y0 + 1) % cells
    tx, ty = x - np.floor(x), y - np.floor(y)
    a = g[y0, x0] * (1 - tx) + g[y0, x1] * tx
    b = g[y1, x0] * (1 - tx) + g[y1, x1] * tx
    return a * (1 - ty) + b * ty


def _panels(rng, n, tones, stitch, jitter=3.0):
    """Irregular hide panels (Voronoi on a wobbled grid) joined by dark seams with uneven stitches."""
    y, x = np.mgrid[0:T, 0:T].astype(float)
    wx = x + (_noise(rng, 4) - .5) * jitter * 4; wy = y + (_noise(rng, 4) - .5) * jitter * 4
    pts = rng.random((n, 2)) * T
    d = np.stack([np.minimum(abs(wx - px), T - abs(wx - px)) ** 2 + np.minimum(abs(wy - py), T - abs(wy - py)) ** 2
                  for px, py in pts])
    srt = np.sort(d, 0); cell = np.argmin(d, 0)
    edge = np.sqrt(srt[1]) - np.sqrt(srt[0])            # distance to the nearest seam
    tone = np.array(tones)[rng.integers(0, len(tones), n)][cell]
    stain = _noise(rng, 6) * .6 + _noise(rng, 12) * .4
    shade = .78 + np.floor(stain * 5) * .09 + (rng.random((T, T)) - .5) * .06
    t = tone * shade[..., None]
    t[edge < 4] *= .9                                   # raw, darker panel edges
    t[(_noise(rng, 10) > .72) & (edge > 5)] *= .82      # grease and smoke blotches
    seam = edge < .8
    t[seam] = t[seam] * .5
    # crude stitches: short pale thong marks straddling the seam at uneven spacing
    sy, sx = np.nonzero(seam); order = rng.permutation(len(sy)); placed = []
    for i in order:
        p = (sy[i], sx[i])
        if any(abs(p[0] - q[0]) + abs(p[1] - q[1]) < rng.integers(5, 9) for q in placed): continue
        placed.append(p)
        for dy, dx in ((0, 0), (1, 1), (-1, -1)) if rng.random() < .5 else ((0, 0), (1, -1), (-1, 1)):
            t[(p[0] + dy) % T, (p[1] + dx) % T] = stitch * (.9 + rng.random() * .2)
    # a few punched holes and scars
    for _ in range(rng.integers(2, 5)):
        hy, hx = rng.integers(0, T, 2)
        if edge[hy, hx] > 4: t[hy, hx] = t[hy, hx] * .3
    return t


def tiles():
    rng = np.random.default_rng(23)
    C = np.array
    out = {}
    out['hide'] = _panels(rng, 3, [C((.62, .45, .27)), C((.55, .39, .23)), C((.66, .50, .31)), C((.52, .40, .26))],
                          C((.70, .58, .40)))
    out['smoked'] = _panels(rng, 2, [C((.42, .30, .19)), C((.47, .34, .21)), C((.38, .28, .19)), C((.50, .38, .24))],
                            C((.64, .52, .36)))
    out['patch'] = _panels(rng, 6, [C((.66, .52, .34)), C((.45, .33, .21)), C((.58, .49, .36)), C((.72, .60, .43)),
                                     C((.40, .31, .22))], C((.72, .60, .42)), jitter=2.0)
    # twisted rawhide thong: diagonal twists of uneven width, knots of darker grime
    y, x = np.mgrid[0:T, 0:T]
    t = C((.52, .38, .24))[None, None, :] * (.85 + _noise(rng, 8)[..., None] * .25)
    tw = ((x + y + (_noise(rng, 4) * 3).astype(int)) % 6)
    t *= np.choose(tw, [.6, .9, 1.08, 1.12, 1.0, .82])[..., None]
    t[rng.random((T, T)) > .97] *= .6
    out['thong'] = t
    return out


def paint(name='hide_tex'):
    ts = tiles(); img = np.ones((128, 128, 4))
    for i, k in enumerate(ORDER):
        c, r = i % 2, i // 2
        img[r * T:(r + 1) * T, c * T:(c + 1) * T, :3] = np.clip(ts[k], 0, 1)
    im = bpy.data.images.get(name) or bpy.data.images.new(name, 128, 128)
    im.colorspace_settings.name = 'sRGB'
    im.pixels = np.flipud(img).ravel().tolist()
    im.filepath_raw = bpy.path.abspath('//' + name + '.png'); im.file_format = 'PNG'; im.save()
    return im
