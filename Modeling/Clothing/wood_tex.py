"""Wooden plate protection atlas: 128x128, four 64 px tiles, PS1 flat colour steps, point filtered.
Run in Blender: import wood_tex; wood_tex.paint()  -> writes //wood_tex.png
Tiles (col,row from top-left): 0 wood (dark adzed plate, straight grain), 1 wood2 (darker, wavy grain, knots,
fire-hardened scorch), 2 cord (pale three-strand fibre cord, contrasts the wood), 3 weave (woven fibre backing)."""
import bpy
import numpy as np
from hide_tex import _noise, T
import fiber_tex

ORDER = ['wood', 'wood2', 'cord', 'weave']


def _grain(rng, base, streak=.12, knots=2, wave=1.2):
    """Split-wood grain running along V: uneven lengthwise streaks, a couple of small knots, worn dark edges."""
    y, x = np.mgrid[0:T, 0:T].astype(float)
    xw = x + (_noise(rng, 3) - .5) * 6 + np.sin(y / 9 + rng.random() * 6) * wave
    lines = np.floor(xw / 2).astype(int)
    tone = 1 + (np.random.default_rng(int(rng.integers(1e6))).random(64)[lines % 64] - .5) * streak * 2
    t = np.array(base)[None, None, :] * tone[..., None]
    t *= (.9 + _noise(rng, 5)[..., None] * .16)
    t[(xw % 4) < .7] *= .82                                   # dark late-wood lines
    for _ in range(knots):
        kx, ky = rng.random(2) * T; r = np.hypot((x - kx) * 1.4, y - ky)
        t[r < 3.2] *= .62; t[r < 1.6] *= .7
    t[rng.random((T, T)) > .985] *= .72                       # splinters, grit
    return t


def tiles():
    rng = np.random.default_rng(57)
    out = {'wood': _grain(rng, (.42, .30, .19), streak=.14, knots=2)}
    y, x = np.mgrid[0:T, 0:T].astype(float)
    out['wood'][(y % 21) < 1] *= .85                          # faint adze marks across the grain
    h = _grain(rng, (.33, .23, .14), streak=.18, knots=4, wave=3.5)
    burn = _noise(rng, 7); h[burn > .66] *= .8                 # fire-hardened scorch
    out['wood2'] = h
    out['cord'] = np.clip(fiber_tex.tiles()['braid'] * 1.12, 0, 1)
    out['weave'] = fiber_tex.tiles()['weave'] * .72
    return out


def paint(name='wood_tex'):
    ts = tiles(); img = np.ones((128, 128, 4))
    for i, k in enumerate(ORDER):
        c, r = i % 2, i // 2
        img[r * T:(r + 1) * T, c * T:(c + 1) * T, :3] = np.clip(ts[k], 0, 1)
    im = bpy.data.images.get(name) or bpy.data.images.new(name, 128, 128)
    im.colorspace_settings.name = 'sRGB'
    im.pixels = np.flipud(img).ravel().tolist()
    im.filepath_raw = bpy.path.abspath('//' + name + '.png'); im.file_format = 'PNG'; im.save()
    return im
