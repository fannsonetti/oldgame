"""Age I fur set atlas: 128x128, four 64 px tiles (64 px/m like the other sets), PS1 flat colour steps, point filtered.
Run in Blender: import fur_tex; fur_tex.paint()  -> writes //fur_tex.png
Tiles (col,row from top-left): 0 fur (brown pelts sewn from irregular sections), 1 fur2 (pale grey winter pelt),
2 leather (dark smoked hide: soles, belt, earflap linings), 3 sinew (twisted sinew/rawhide thong).
Hair lies along -V (down the garment), so a stroke is darker at its root (top) and pale at its tip."""
import bpy
import numpy as np
from hide_tex import _noise, T

ORDER = ['fur', 'fur2', 'leather', 'sinew']


def _streaks(rng, cx, cy):
    """Tileable value noise stretched along V (cx cells across, cy down): the long streaks of lying hair."""
    g = rng.random((cy, cx)); y, x = np.mgrid[0:T, 0:T].astype(float)
    x, y = x * cx / T, y * cy / T
    x0, y0 = x.astype(int) % cx, y.astype(int) % cy; x1, y1 = (x0 + 1) % cx, (y0 + 1) % cy
    tx, ty = x - np.floor(x), y - np.floor(y); ty = ty * ty * (3 - 2 * ty)
    return (g[y0, x0] * (1 - tx) + g[y0, x1] * tx) * (1 - ty) + (g[y1, x0] * (1 - tx) + g[y1, x1] * tx) * ty


def _pelt(rng, n, base, hi, lo, tip, seam_tone, stitch, lock=(6, 9), wid=(3, 5)):
    """Animal fur, pixel-art style: a few pelt sections (wobbled Voronoi, tileable) only a shade apart, long
    vertical streaks, then overlapping locks of hair: each a tuft pointing down the garment (-V), widest at its
    root, lit down its middle, with a shadow under its edges and a `tip` colour at its point (agouti banding on the
    grey pelt, sun-bleached ends on the brown). Upper locks are painted last, so they lie over the ones below,
    as hair does. Seams between sections stay visible as a parting with pale whip stitches."""
    base, hi, lo, tip = (np.array(c, float) for c in (base, hi, lo, tip))
    y, x = np.mgrid[0:T, 0:T].astype(float)
    wx = x + (_noise(rng, 3) - .5) * 7; wy = y + (_noise(rng, 3) - .5) * 7
    pts = rng.random((n, 2)) * T
    d = np.stack([np.minimum(abs(wx - px), T - abs(wx - px)) ** 2 + np.minimum(abs(wy - py), T - abs(wy - py)) ** 2
                  for px, py in pts])
    srt = np.sort(d, 0); cell = np.argmin(d, 0); edge = np.sqrt(srt[1]) - np.sqrt(srt[0])
    shade_cell = (1 + (rng.random(n) - .5) * .12)[cell]                  # sections differ only slightly
    st = _streaks(rng, 16, 3) * .6 + _streaks(rng, 32, 5) * .4
    t = (lo + (base - lo) * (.35 + .5 * st)[..., None]) * shade_cell[..., None]     # undercoat, darker than the locks
    t = np.round(t * 24) / 24                                              # flat PS1 colour steps
    locks = []
    rowh = 4
    for r in range(T // rowh):
        off = rng.integers(0, 4)
        for c0 in range(-off, T, 4):
            locks.append((r * rowh + rng.integers(-1, 2), c0 + rng.integers(-2, 3), rng.integers(*lock), rng.integers(*wid)))
    for ty_, tx_, h, w in sorted(locks, key=lambda l: -l[0]):            # bottom rows first, the top lies over
        lean = rng.choice((-1, 0, 0, 1))
        k = (rng.random() - .5) * .16 + (st[ty_ % T, tx_ % T] - .5) * .25        # locks follow the streaks
        for i in range(h):
            half = (w - 1) / 2 * (1 - i / h) ** .75                        # a V: full at the root, pointed tip
            for dx in range(-int(np.ceil(half)) - 1, int(np.ceil(half)) + 2):
                yy, xx = (ty_ + i) % T, (tx_ + dx + lean * (i // 4)) % T
                if abs(dx) > half + .5:                                    # just outside the lock: its shadow
                    if i > h // 4: t[yy, xx] = t[yy, xx] * .55 + lo * .45
                    continue
                f = 1 - abs(dx) / (half + 1)
                col = base * (.88 + .12 * f) + (hi - base) * f * (1 - i / h) ** .6 + k * base
                if i == h - 1: col = col * .5 + tip * (1 + k) * .5
                if i > h // 2 and abs(dx) == 1 and w > 4: col = col * .8           # splits into strands
                t[yy, xx] = col
            t[(ty_ + h) % T, (tx_ + lean * (h // 4)) % T] = lo                                  # shadow under the point
    t = np.round(t * 24) / 24
    seam = (cell != np.roll(cell, 1, 0)) | (cell != np.roll(cell, 1, 1))           # a 1 px parting between pelts
    t[seam] = seam_tone
    sy, sx = np.nonzero(seam); placed = []
    for i in rng.permutation(len(sy)):
        p = (sy[i], sx[i])
        if any(abs(p[0] - q[0]) + abs(p[1] - q[1]) < rng.integers(9, 14) for q in placed): continue
        placed.append(p)
        for dy, dx in ((0, 0), (-1, -1), (1, 1)) if rng.random() < .5 else ((0, 0), (-1, 1), (1, -1)):
            t[(p[0] + dy) % T, (p[1] + dx) % T] = stitch * (.9 + rng.random() * .2)
    return t


def tiles():
    rng = np.random.default_rng(61)
    C = np.array
    out = {}
    out['fur'] = _pelt(rng, 2, (.33, .23, .14), (.47, .34, .21), (.17, .11, .07), (.40, .29, .18),
                       C((.13, .09, .06)), C((.50, .40, .27)), lock=(6, 10), wid=(4, 7))
    out['fur2'] = _pelt(rng, 2, (.47, .44, .39), (.60, .57, .50), (.27, .25, .22), (.36, .33, .29),
                        C((.29, .27, .24)), C((.42, .32, .22)), lock=(8, 13), wid=(5, 9))
    # leather: smoked hide panels from the hide atlas recipe, darker
    from hide_tex import _panels
    out['leather'] = _panels(rng, 3, [C((.30, .21, .14)), C((.26, .19, .12)), C((.34, .24, .15))], C((.58, .46, .32)))
    # sinew thong: pale twisted cord, diagonal twists
    y, x = np.mgrid[0:T, 0:T]
    t = C((.66, .56, .40))[None, None, :] * (.85 + _noise(rng, 8)[..., None] * .2)
    tw = (x + y + (_noise(rng, 4) * 3).astype(int)) % 5
    t *= np.choose(tw, [.62, .92, 1.1, 1.04, .8])[..., None]
    t[rng.random((T, T)) > .97] *= .6
    out['sinew'] = t
    return out


def paint(name='fur_tex'):
    ts = tiles(); img = np.ones((128, 128, 4))
    for i, k in enumerate(ORDER):
        c, r = i % 2, i // 2
        img[r * T:(r + 1) * T, c * T:(c + 1) * T, :3] = np.clip(ts[k], 0, 1)
    im = bpy.data.images.get(name) or bpy.data.images.new(name, 128, 128)
    im.colorspace_settings.name = 'sRGB'
    im.pixels = np.flipud(img).ravel().tolist()
    im.filepath_raw = bpy.path.abspath('//' + name + '.png'); im.file_format = 'PNG'; im.save()
    return im
