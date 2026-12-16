"""Age V heavy assault armour atlas: 128x128, four 64 px tiles, PS1 flat colour steps, point filtered.
Run in Blender: import heavy_tex; heavy_tex.paint()  -> writes //heavy_tex.png
Tiles (col,row from top-left): 0 steel (clean gunmetal plate, subtle stepped variation), 1 red (clean signal
red paint), 2 suit (matte black fabric with the quilted grid), 3 dark (near-black rubber: soles, visor recess)."""
import bpy
import numpy as np
from hide_tex import _noise, T

ORDER = ['steel', 'red', 'suit', 'dark']


def tiles():
    rng = np.random.default_rng(83)
    y, x = np.mgrid[0:T, 0:T].astype(float)
    steel = np.array((.36, .38, .41))[None, None, :] * (.92 + np.floor(_noise(rng, 4) * 3)[..., None] * .04)
    tint = np.floor(_noise(rng, 3) * 2)[..., None] * np.array((-.008, 0, .01))     # a faint warm/cool shift between patches
    steel = steel + tint
    steel[np.sin(x * .9 + _noise(rng, 3) * 9) > .985] *= 1.08                     # faint brushed streaks
    red = np.array((.62, .09, .07))[None, None, :] * (.95 + np.floor(_noise(rng, 6) * 2)[..., None] * .04)
    suit = np.array((.075, .075, .08))[None, None, :] * (.9 + _noise(rng, 8)[..., None] * .14)
    grid = (x % 6 < 1) | (y % 6 < 1)
    suit[grid] *= .55                                                              # the quilted grid, as before
    suit[grid & ((x + y) % 2 < 1)] = (.16, .16, .17)                               # stitches catch the light
    dark = np.array((.05, .05, .055))[None, None, :] * (.92 + _noise(rng, 5)[..., None] * .12)
    return {'steel': steel, 'red': red, 'suit': suit, 'dark': dark}


def paint(name='heavy_tex'):
    ts = tiles(); img = np.ones((128, 128, 4))
    for i, k in enumerate(ORDER):
        c, r = i % 2, i // 2
        img[r * T:(r + 1) * T, c * T:(c + 1) * T, :3] = np.clip(ts[k], 0, 1)
    im = bpy.data.images.get(name) or bpy.data.images.new(name, 128, 128)
    im.colorspace_settings.name = 'sRGB'
    im.pixels = np.flipud(img).ravel().tolist()
    im.filepath_raw = bpy.path.abspath('//' + name + '.png'); im.file_format = 'PNG'; im.save()
    return im
