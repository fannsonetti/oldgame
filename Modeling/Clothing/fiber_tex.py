"""Woven fiber & thatch set atlas: 128x128, four 64 px tiles, PS1 flat colour steps, point filtered.
Run in Blender: import fiber_tex; fiber_tex.paint()  -> writes //fiber_tex.png
Tiles (col,row from top-left): 0 weave (rough over-under grass plait, sun-dried straw/olive),
1 bast (coarser darker bark-fibre weave), 2 braid (three-strand cord), 3 thatch (loose dry grass blades)."""
import bpy
import numpy as np
from hide_tex import _noise, T

ORDER = ['weave', 'bast', 'braid', 'thatch']


def _weave(rng, w, tones, gap, wob=1.5):
    """Over-under plain weave of uneven flat strands `w` px wide; dark gaps where strands part."""
    y, x = np.mgrid[0:T, 0:T].astype(float)
    xw = x + (_noise(rng, 4) - .5) * wob * 4; yw = y + (_noise(rng, 4) - .5) * wob * 4
    cx, cy = np.floor(xw / w).astype(int), np.floor(yw / w).astype(int)
    fx, fy = xw / w - cx, yw / w - cy
    over = (cx + cy) % 2 == 0                           # warp on top here, weft on top in the other squares
    strand = np.where(over, cx * 7 + 3, cy * 11 + 5)    # which strand shows: its own tone
    tone = np.array(tones)[strand % len(tones)]
    along = np.where(over, fy, fx); across = np.where(over, fx, fy)
    shade = .82 + .22 * np.sin(np.pi * across) - .1 * np.abs(along - .5)   # round strand, dips under at its ends
    t = tone * shade[..., None]
    t *= (.94 + (rng.random((T, T)) - .5) * .08 + np.floor(_noise(rng, 6) * 3) * .04)[..., None]
    t[(across < .1) | (across > .92)] = t[(across < .1) | (across > .92)] * .5 + gap * .5   # strands part a little
    t[(along < .08) | (along > .94)] *= .72                                                  # dips under the crossing strand
    t[(rng.random((T, T)) > .99)] *= .7                   # broken fibres, grit
    return t


def tiles():
    rng = np.random.default_rng(41)
    C = np.array
    out = {}
    out['weave'] = _weave(rng, 5.0, [C((.64, .57, .38)), C((.58, .54, .35)), C((.67, .60, .41)), C((.56, .50, .32)),
                                     C((.61, .56, .34))], C((.25, .21, .14)))
    out['bast'] = _weave(rng, 6.0, [C((.48, .38, .24)), C((.42, .33, .21)), C((.53, .43, .28)), C((.45, .38, .24))],
                         C((.16, .12, .08)), wob=2.5)
    # three-strand braid along V: chevrons offset per strand
    y, x = np.mgrid[0:T, 0:T].astype(float)
    ph = (y + np.abs((x % 16) - 8) * .9 + (_noise(rng, 4) * 2)) % 6
    t = C((.66, .58, .36))[None, None, :] * (.86 + _noise(rng, 8)[..., None] * .2)
    t *= np.choose(ph.astype(int), [.55, .85, 1.05, 1.12, 1.0, .78])[..., None]
    t[rng.random((T, T)) > .975] *= .65
    out['braid'] = t
    # thatch: long blades running along V, uneven widths, pale tips, a few greener and darker stems
    t = np.zeros((T, T, 3)); xi = 0
    while xi < T:
        w = int(rng.integers(1, 3)); c = C([(.78, .70, .44), (.70, .62, .36), (.64, .62, .34), (.56, .46, .28),
                                            (.82, .74, .50)][rng.integers(0, 5)])
        g = np.linspace(.8, 1.1, T)[:, None] * (.92 + rng.random((T, 1)) * .1)     # darker at the bound end (top of tile)
        t[:, xi:xi + w] = (c * g)[:, None, :]
        if xi + w < T: t[:, xi + w] = c * .45                                        # shadow between blades
        xi += w + 1
    t[(_noise(rng, 10) > .8)] *= .85
    out['thatch'] = t
    return out


def paint(name='fiber_tex'):
    ts = tiles(); img = np.ones((128, 128, 4))
    for i, k in enumerate(ORDER):
        c, r = i % 2, i // 2
        img[r * T:(r + 1) * T, c * T:(c + 1) * T, :3] = np.clip(ts[k], 0, 1)
    im = bpy.data.images.get(name) or bpy.data.images.new(name, 128, 128)
    im.colorspace_settings.name = 'sRGB'
    im.pixels = np.flipud(img).ravel().tolist()
    im.filepath_raw = bpy.path.abspath('//' + name + '.png'); im.file_format = 'PNG'; im.save()
    return im
