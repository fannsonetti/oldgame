# PRIMAL Age I farming: helpers for crops, produce, seeds, tools and soil. Load in the live Blender (MCP):
#   exec(open(r'D:\Vibecoded\OldGame\Modeling\Farming\farming_lib.py').read())
# The models themselves are built call by call and live in Farming_PS1.blend; see FARMING_ASSETS.md.
# Reuses mushroom_lib (Model, tube, export, save_png) and herb_lib (card, leafplane, topquad).
# Plants ~1 cm per texel like the herbs; produce ~4 mm like the mushrooms; tools 48 texels/m on weapons_tex.
import bpy, bmesh, math, random, os
import numpy as np
from mathutils import Vector as V, Matrix as M

_VEG = r'D:\Vibecoded\OldGame\Modeling\Vegetation'
_had = {s.name for s in bpy.data.scenes}
exec(open(_VEG + r'\mushroom_lib.py').read())
exec(open(_VEG + r'\herb_lib.py').read())
for _n in ('Mushrooms', 'MedicinalHerbs'):           # the two libs create their own scenes
    if _n not in _had and _n in bpy.data.scenes: bpy.data.scenes.remove(bpy.data.scenes[_n])

FROOT = r'D:\Vibecoded\OldGame\Modeling\Farming'
FTEX = os.path.join(FROOT, 'crops_tex.png')
PRIMAL = r'D:\Vibecoded\OldGame\Assets\Primal\Resources'
SCN = bpy.context.scene
H = 256                                              # herb_lib's ruv() reads H and R
R = {   # atlas rects (x, y, w, h) in pixels, y up from the bottom
    'wheat_a': (0, 0, 32, 96), 'wheat_b': (32, 0, 32, 96), 'wheat_wild': (64, 0, 32, 96), 'wheat_mid': (96, 0, 32, 64),
    'wheat_young': (96, 64, 32, 32), 'wheat_dead': (128, 0, 32, 80), 'wheat_seedling': (128, 80, 32, 16),
    'potato_shoot': (160, 0, 32, 48), 'potato_shoot_dead': (160, 48, 32, 48),
    'scape': (192, 0, 8, 96), 'scape_dead': (200, 0, 8, 96), 'umbel_stem': (208, 0, 8, 96), 'umbel_stem_dead': (216, 0, 8, 96),
    'wheat_sheaf': (224, 0, 32, 64), 'twine': (224, 64, 16, 8), 'cut': (240, 64, 8, 8),
    'umbel_white': (224, 72, 24, 24),
    'frond': (0, 96, 24, 40), 'frond_young': (24, 96, 16, 24), 'frond_dead': (40, 96, 24, 40), 'carrot_seedling': (24, 120, 16, 16),
    'onion_leaf': (64, 96, 8, 48), 'onion_leaf_dead': (72, 96, 8, 48),
    'potato_leaf': (80, 96, 24, 32), 'potato_leaf_dead': (104, 96, 24, 32), 'potato_leaf_wild': (128, 96, 24, 32),
    'potato_leaf_young': (152, 96, 16, 24), 'potato_flower': (168, 96, 8, 8), 'potato_flower_wild': (176, 96, 8, 8),
    'umbel_under': (192, 96, 24, 24), 'nest': (216, 96, 24, 24), 'onion_bloom': (192, 120, 16, 16), 'onion_seedhead': (208, 120, 16, 16),
    'onion_bloom_wild': (224, 120, 16, 16),
    'carrot_skin': (0, 144, 32, 48), 'carrot_wild_skin': (32, 144, 32, 48), 'potato_skin': (64, 144, 48, 32), 'potato_bad': (112, 144, 48, 32),
    'onion_skin': (160, 144, 32, 32), 'onion_wild_skin': (192, 144, 32, 32), 'potato_wild_skin': (224, 144, 32, 32),
    'seed_wheat': (0, 192, 32, 32), 'seed_carrot': (32, 192, 32, 32), 'seed_onion': (64, 192, 32, 32), 'hide': (96, 192, 32, 32),
    'grain_wheat': (128, 192, 12, 8), 'grain_carrot': (144, 192, 12, 8), 'grain_onion': (160, 192, 12, 8),
}
P = dict(stem=(.36, .48, .22), dark=(.22, .32, .13), leaf=(.40, .55, .24), light=(.54, .67, .31), shoot=(.50, .66, .30),
         gold=(.74, .59, .27), gold_l=(.88, .75, .42), gold_d=(.52, .39, .17), straw=(.70, .60, .33), straw_d=(.50, .42, .22),
         dead=(.45, .36, .21), dead_l=(.58, .48, .29), dead_d=(.28, .21, .12),
         oleaf=(.33, .50, .31), oleaf_l=(.47, .63, .40), oleaf_d=(.20, .34, .21), pale=(.80, .82, .64),
         white=(.94, .93, .86), cream=(.84, .82, .64), lilac=(.72, .56, .80), purple=(.46, .30, .52), yellow=(.86, .72, .26))


def crop_paint():
    """Paints crops_tex.png. Everything is seeded: the same call always gives the same atlas."""
    a = np.zeros((H, H, 4)); a[..., :3] = P['dark']
    rs = np.random.RandomState(7)
    col = lambda c: np.array(P[c] if isinstance(c, str) else c, float)

    def put(r, x, y, c, j=.06):
        x, y = math.floor(x + .5), math.floor(y + .5)            # not round(): it sends .5 to the even pixel and leaves holes
        if 0 <= x < r[2] and 0 <= y < r[3]:
            a[r[1] + y, r[0] + x, :3] = np.clip(col(c) * rs.uniform(1 - j, 1 + j), 0, 1); a[r[1] + y, r[0] + x, 3] = 1

    def line(r, p0, p1, c, w=1):
        n = int(max(abs(p1[0] - p0[0]), abs(p1[1] - p0[1]))) + 1
        for i in range(n + 1):
            t = i / n
            for k in range(w): put(r, p0[0] + (p1[0] - p0[0]) * t + k, p0[1] + (p1[1] - p0[1]) * t, c)

    def blade(r, x, y, dx, top, c, hi, w=2, droop=.0):
        """A grass leaf: rises from (x, y) and arches over to dx; droop > 0 lets the tip hang."""
        n = int(abs(dx) + top) + 2
        for i in range(n + 1):
            t = i / n; px = x + dx * t ** 1.5; py = y + top * (t - droop * t * t) / max(1 - droop, .35)
            for k in range(w if t < .7 else 1): put(r, px + k, py, hi if k == 0 and w > 1 else c)

    # ---------------------------------------------------------------- wheat
    def wheat(name, stalks, hgt, stem, stem_d, ear, awn, seed, ear_len=12, nod=2.5, leaves=2, leaf='straw', leaf_d='straw_d', awn_len=7, broken=0, width=1):
        r = R[name]; rnd = random.Random(seed); w = r[2]
        for s in range(stalks):
            x0 = w / 2 + (s - (stalks - 1) / 2) * 2.6 + rnd.uniform(-.8, .8)
            x1 = w / 2 + (s - (stalks - 1) / 2) * (w - 9) / max(stalks - 1, 1) * .95 + rnd.uniform(-1.3, 1.3)
            top = rnd.uniform(*hgt); side = 1 if x1 > w / 2 else -1
            snap = broken and rnd.random() < broken
            cx = lambda t: x0 + (x1 - x0) * t ** 1.4
            n = int(top)
            for y in range(n + 1): put(r, cx(y / top), y, stem if y % 14 else stem_d)
            for k in range(leaves):
                t = rnd.uniform(.12, .62); d = rnd.choice((-1, 1)) * rnd.uniform(4, 8)
                blade(r, cx(t), t * top, d, rnd.uniform(5, 11), leaf_d, leaf, 1 if rnd.random() < .5 else 2, droop=rnd.uniform(.5, .95))
            if not ear: continue
            x, y = cx(1), top; d = 0.0
            for i in range(ear_len):                              # the ear: paired grains, stepping up, a little nod
                t = i / ear_len; d = side * nod * t * t
                up = -1 if snap else 1
                ex, ey = x + d + (side * min(i, 3) if snap else 0), y + up * i
                hw = (0 if i in (0, ear_len - 1) else width)
                for k in range(-hw, hw + 1):
                    c = ear[(i + (k > 0)) % 2] if k else ear[2]
                    put(r, ex + k, ey, c, .05)
                if awn and i > 1 and i % 2 == 0:
                    for s2 in (-1, 1): line(r, (ex + s2 * (hw + .6), ey + 1), (ex + s2 * (hw + 2.2), ey + up * awn_len * .7), awn)
            if awn and not snap: line(r, (x + d, y + ear_len), (x + d + side, y + ear_len + awn_len * .6), awn)

    G = ('gold', 'gold_l', 'gold_d')
    wheat('wheat_a', 5, (62, 75), 'straw', 'straw_d', G, 'gold_l', 1)
    wheat('wheat_b', 4, (58, 76), 'gold', 'gold_d', ('gold_l', 'gold', 'gold_d'), 'straw', 8, nod=4)
    wheat('wheat_wild', 4, (48, 72), (.56, .55, .29), (.44, .31, .25), ((.60, .47, .28), (.70, .60, .36), (.45, .30, .24)), (.64, .54, .33), 23, ear_len=10, nod=5,
          leaves=3, leaf=(.50, .56, .28), leaf_d=(.34, .42, .19), awn_len=10, width=1)
    wheat('wheat_dead', 5, (36, 60), 'dead', 'dead_d', ('dead', 'dead_l', 'dead_d'), None, 5, ear_len=9, leaves=3, leaf='dead_l', leaf_d='dead', broken=.6)
    wheat('wheat_mid', 5, (34, 45), 'leaf', 'stem', (), None, 12, leaves=4, leaf='light', leaf_d='leaf')
    r = R['wheat_mid']; rnd = random.Random(3)
    for x, y in ((7, 41), (13, 46), (19, 44), (25, 40)):         # ears still green, half out of the boot
        for i in range(10):
            for k in (-1, 0, 1):
                if 0 < i < 9 or k == 0: put(r, x + k, y + i, ('light', (.62, .70, .40), 'leaf')[(i + k) % 3])
    for name, n, hh, sp in (('wheat_young', 11, (16, 30), 12), ('wheat_seedling', 4, (8, 14), 5)):
        r = R[name]; rnd = random.Random(len(name))
        for s in range(n):
            k = (s / (n - 1) - .5) * 2
            blade(r, 16 + k * sp * .33, 0, k * sp + rnd.uniform(-1, 1), rnd.uniform(*hh) * (1 - .25 * abs(k)), 'leaf' if s % 2 else 'stem', 'light' if s % 3 else 'shoot', 2, droop=.35 * abs(k))
    r = R['wheat_sheaf']; rnd = random.Random(4)                 # cut straw gathered at y 22, ears fanned above
    for s in range(15):
        k = (s - 7) / 7; x0, xm, x1 = 16 + k * 8 + rnd.uniform(-1, 1), 16 + k * 4.2, 16 + k * 11.5 + rnd.uniform(-.8, .8)
        top = 45 - 7 * abs(k) + rnd.uniform(-7, 3); c = ('straw', 'gold', 'straw_d')[s % 3]
        line(r, (x0, rnd.randint(0, 3)), (xm, 22), c); line(r, (xm, 22), (x1, top), c)
        for i in range(11):
            for q in (-1, 0, 1):
                if 0 < i < 10 or q == 0: put(r, x1 + q + k * i * .25, top + i, G[(i + (q > 0)) % 2] if q else G[2])
            if i % 3 == 1: line(r, (x1 + k * i * .25 + 2, top + i), (x1 + k * i * .25 + 3, top + i + 5), 'gold_l'); line(r, (x1 + k * i * .25 - 2, top + i), (x1 + k * i * .25 - 3, top + i + 5), 'gold_l')

    # ---------------------------------------------------------------- carrot foliage
    def frond(name, stipe, c, hi, edge, seed, gap=0.0):
        r = R[name]; w, h = r[2], r[3]; rnd = random.Random(seed); mid = w / 2 - .5
        line(r, (mid, 0), (mid, h - 2), c if stipe else c); line(r, (mid + 1, 0), (mid + 1, h * stipe), edge)
        y, n = h * stipe, 0; step = 5 if h > 30 else 4
        while y < h - 3:                                          # alternate side leaves, longest low down, each with its own short teeth
            t = (y - h * stipe) / (h * (1 - stipe)); L = (w / 2 - .5) * (1 - t) ** .7 * (.72 if n == 0 else 1)
            for s in (-1, 1):
                if rnd.random() < gap: continue
                y0 = y + (1.5 if s > 0 else 0)
                for i in range(1, int(round(L)) + 1):
                    put(r, mid + s * i, y0 + i * .5, c)
                    if i % 3 == 2:
                        q = 2 if i < L * .7 else 1
                        for j in range(1, q + 1): put(r, mid + s * (i + j * .5), y0 + i * .5 + j, hi)
                        put(r, mid + s * (i + 1), y0 + i * .5 - 1, edge)
            y += step; n += 1
        put(r, mid, h - 1, hi)
    frond('frond', .32, (.35, .51, .20), 'light', (.24, .37, .13), 1)
    frond('frond_young', .28, (.42, .58, .25), (.58, .72, .34), 'stem', 2)
    frond('frond_dead', .32, 'dead', 'dead_l', 'dead_d', 3, gap=.25)
    r = R['carrot_seedling']
    line(r, (8, 0), (8, 5), 'stem'); line(r, (8, 5), (2, 10), 'light', 2); line(r, (8, 5), (13, 11), 'leaf', 2); line(r, (8, 5), (8, 14), 'leaf')
    for y in (8, 11): put(r, 7, y + 1, 'light'); put(r, 9, y + 1, 'light'); put(r, 6, y + 2, 'leaf'); put(r, 10, y + 2, 'leaf')

    # ---------------------------------------------------------------- umbels (carrot) and globes (onion): radial tiles
    def disc(name, fn):
        r = R[name]; n = r[2]
        for y in range(n):
            for x in range(n):
                dx, dy = x - n / 2 + .5, y - n / 2 + .5; d = math.hypot(dx, dy) / (n / 2); c = fn(d, math.atan2(dy, dx), x, y)
                if c is not None: put(r, x, y, c, .05)
    florets = lambda d, an, x, y: None if d > .97 else (('white' if rs.rand() < .75 else 'cream') if (x // 2 + y // 2) % 2 or rs.rand() < .45 else (.56, .64, .40))
    disc('umbel_white', florets)
    disc('umbel_under', lambda d, an, x, y: None if d > .97 else ('white' if d > .84 else ('light' if (an * 12 / math.tau) % 1 < .5 else 'stem')))
    disc('nest', lambda d, an, x, y: None if d > .97 else ('dead_d' if d < .3 else (('dead_l', 'dead')[(x + y) % 2] if (an * 14 / math.tau) % 1 < .55 else (.36, .26, .15))))
    ball = lambda ca, cb, cc: (lambda d, an, x, y: None if d > .99 or (d > .78 and (x * 3 + y * 5) % 4 < 1) else (ca, ca, ca, cb, cc)[rs.randint(5)])
    disc('onion_bloom', ball('white', (.72, .78, .56), (.58, .66, .40)))
    disc('onion_bloom_wild', ball((.80, .58, .74), (.66, .42, .62), (.90, .76, .84)))
    disc('onion_seedhead', lambda d, an, x, y: None if d > .99 or (d > .8 and (x * 3 + y * 5) % 4 < 1) else ((.10, .09, .10), 'dead_l', (.72, .64, .46), 'dead_l', 'dead')[rs.randint(5)])

    # ---------------------------------------------------------------- opaque stem strips (wrapped round 3-sided tubes)
    def strip(name, base, hi, dk, foot=None, foot_h=0, nodes=0, mottled=0):
        r = R[name]
        for y in range(r[3]):
            for x in range(r[2]):
                c = col((dk, base, hi, base, base, dk, base, hi)[x % 8]).copy()
                if mottled and rs.rand() < mottled: c = col(dk)
                if foot and y < foot_h: k = 1 - y / foot_h; c = c * (1 - k) + col(foot) * k
                if nodes and y % nodes == 0: c *= .75
                put(r, x, y, c, .04)
    strip('onion_leaf', 'oleaf', 'oleaf_l', 'oleaf_d', 'pale', 9)
    strip('onion_leaf_dead', 'dead_l', (.70, .60, .40), 'dead', None, 0, mottled=.2)
    strip('scape', 'oleaf', 'oleaf_l', (.25, .40, .24), 'pale', 8); strip('scape_dead', 'straw', (.76, .67, .42), 'straw_d')
    strip('umbel_stem', 'stem', 'leaf', (.28, .38, .17), nodes=22); strip('umbel_stem_dead', 'dead_l', 'straw', 'dead', nodes=22)

    # ---------------------------------------------------------------- potato foliage
    def leaflet(r, cx, cy, ang, L, W, c, rib, edge):
        ca, sa = math.cos(ang), math.sin(ang)
        for y in range(r[3]):
            for x in range(r[2]):
                u = (x - cx) * ca + (y - cy) * sa; v = -(x - cx) * sa + (y - cy) * ca
                if not 0 <= u <= L: continue
                hw = W * math.sin(math.pi * min(1, (u / L) ** .7 * .96 + .04)) ** .7
                if abs(v) <= hw: put(r, x, y, rib if abs(v) < .5 and u < L * .8 else (edge if abs(v) > hw - .9 and v < 0 else c), .05)

    def compound(name, c, hi, dk, stalk, pairs=3, W=3.4, L=8.5):
        r = R[name]; mid = r[2] / 2 - .5; h = r[3]; line(r, (mid, 0), (mid, h * .7), stalk)
        for i in range(pairs):
            y = h * (.14 + .2 * i); k = (.75, 1, .95)[i % 3]
            for s in (-1, 1): leaflet(r, mid, y + (s > 0), math.pi / 2 - s * (1.12 - .12 * i), L * k + 1.5, W * k, c, hi, dk)
        leaflet(r, mid, h * .62, math.pi / 2, h * .37, W * 1.3, c, hi, dk)
    lf = (.33, .49, .22)
    compound('potato_leaf', lf, 'light', 'dark', 'stem'); compound('potato_leaf_dead', 'dead', 'dead_l', 'dead_d', 'dead_d', W=2.4)
    compound('potato_leaf_wild', (.31, .43, .22), (.49, .58, .31), (.22, .28, .16), (.42, .27, .30), W=2.3, L=8.5)
    compound('potato_leaf_young', (.42, .58, .26), (.58, .72, .34), 'stem', 'stem', pairs=2, W=3.2, L=6)
    for name, c, hi, dk, st, seed in (('potato_shoot', lf, 'light', 'dark', (.42, .50, .25), 2), ('potato_shoot_dead', 'dead', 'dead_l', 'dead_d', 'dead_l', 6)):
        r = R[name]; rnd = random.Random(seed); dead = seed == 6
        for s, (x1, top) in enumerate(((8, 34), (16, 40), (24, 32))):
            line(r, (14 + s * 2, 0), (x1, top), st, 2)
            for i in range(3 if dead else 5):
                t = .25 + i * (.25 if dead else .17); x = 14 + s * 2 + (x1 - 14 - s * 2) * t; d = -1 if i % 2 else 1
                an = math.pi / 2 - d * (rnd.uniform(2.2, 2.8) if dead else rnd.uniform(.7, 1.2))
                leaflet(r, x, top * t, an, rnd.uniform(7, 10), 2.2 if dead else 3.2, c, hi, dk)
            if not dead: leaflet(r, x1, top - 1, math.pi / 2, 8, 3.2, c, hi, dk)
    for name, c, e in (('potato_flower', 'white', 'lilac'), ('potato_flower_wild', 'lilac', 'purple')):
        disc(name, lambda d, an, x, y: None if d > .72 + .3 * math.cos(5 * an) ** 2 else ('yellow' if d < .36 else (c if d < .8 else e)))

    # ---------------------------------------------------------------- produce skins (opaque)
    def grid(name): r = R[name]; return r, np.mgrid[0:r[3], 0:r[2]]
    def block(h, w, c): return np.kron(rs.rand(h // c + 1, w // c + 1), np.ones((c, c)))[:h, :w]
    def fill(r, rgb): a[r[1]:r[1] + r[3], r[0]:r[0] + r[2], :3] = np.clip(rgb, 0, 1); a[r[1]:r[1] + r[3], r[0]:r[0] + r[2], 3] = 1

    def carrot(name, base, top, dk):                              # v 0 = tip, 1 = crown; growth rings as short broken dashes
        r, (yy, xx) = grid(name); h, w = yy.shape; k = 1 + .10 * (block(h, w, 3) - .5) + .05 * (rs.rand(h, w) - .5)
        img = col(base) * k[..., None]; t = (yy / h)[..., None]; img = img * (.86 + .2 * t)
        for _ in range(30):
            y, x, n = rs.randint(2, h - 3), rs.randint(0, w), rs.randint(3, 9)
            for i in range(n): img[y, (x + i) % w] = col(dk); img[y + 1, (x + i) % w] *= 1.1
        s = np.clip((yy - h + 5) / 4, 0, 1)[..., None] * .75; fill(r, img * (1 - s) + col(top) * s)
    carrot('carrot_skin', (.86, .44, .13), (.48, .42, .17), (.64, .28, .08)); carrot('carrot_wild_skin', (.80, .71, .52), (.46, .36, .30), (.58, .45, .32))

    def potato(name, base, dk, hi, green=False, eyes=9):
        r, (yy, xx) = grid(name); h, w = yy.shape
        k = 1 + .16 * (block(h, w, 4) - .5) + .10 * (block(h, w, 2) - .5) + .05 * (rs.rand(h, w) - .5); img = col(base) * k[..., None]
        if green:                                                 # solanine: soft-edged green patches, the skin still shows through
            for cx, cy, rx, ry in ((11, 20, 8, 6), (30, 10, 7, 5), (42, 24, 6, 6), (22, 27, 4, 3)):
                dx = np.abs(xx - cx); dx = np.minimum(dx, w - dx); d = np.hypot(dx / rx, (yy - cy) / ry) + .3 * (block(h, w, 2) - .5)
                m = np.where(d < .62, .92, np.where(d < 1, .55, 0))[..., None]; img = img * (1 - m) + col((.42, .50, .20)) * k[..., None] * m
        for _ in range(26): img[rs.randint(0, h), rs.randint(0, w)] *= .78
        for _ in range(eyes):
            y, x = rs.randint(4, h - 4), rs.randint(3, w - 4); img[y, x:x + 3] = col(dk); img[y + 1, x:x + 3] = col(hi)
        fill(r, img)
    st = rs.get_state(); potato('potato_skin', (.70, .54, .34), (.40, .28, .16), (.82, .68, .46))
    rs.set_state(st); potato('potato_bad', (.70, .54, .34), (.40, .28, .16), (.82, .68, .46), green=True)   # the same skin under the patches
    potato('potato_wild_skin', (.46, .31, .34), (.26, .17, .20), (.62, .46, .44), eyes=7)

    def onion(name, base, line_c, top, foot):                     # v 0 = root plate, 1 = neck; papery meridians
        r, (yy, xx) = grid(name); h, w = yy.shape; k = 1 + .10 * (block(h, w, 4) - .5) + .05 * (rs.rand(h, w) - .5); t = (yy / h)[..., None]
        img = col(base) * k[..., None]; img = np.where(((xx + (yy // 11)) % 5 == 0)[..., None], col(line_c) * k[..., None], img)
        img = np.where((xx % 10 == 3)[..., None], img * 1.12, img)
        s, f = np.clip((t - .78) / .2, 0, 1), np.clip((.16 - t) / .12, 0, 1); img = img * (1 - s) + col(top) * s; fill(r, img * (1 - f) + col(foot) * f)
    onion('onion_skin', (.66, .45, .23), (.50, .32, .15), (.72, .61, .40), (.60, .50, .34)); onion('onion_wild_skin', (.88, .84, .74), (.74, .62, .62), (.66, .70, .44), (.58, .46, .34))

    def seeds(name, bg, cols, L, W, n, groove=None):
        r = R[name]; fill(r, np.ones((32, 32, 3)) * col(bg))
        for _ in range(n):
            cx, cy, an = rs.uniform(0, 32), rs.uniform(0, 32), rs.uniform(0, math.pi); ca, sa = math.cos(an), math.sin(an); c = col(cols[rs.randint(len(cols))])
            for y in range(int(cy - L), int(cy + L) + 2):
                for x in range(int(cx - L), int(cx + L) + 2):
                    u, v = (x - cx) * ca + (y - cy) * sa, -(x - cx) * sa + (y - cy) * ca; q = (u / L) ** 2 + (v / W) ** 2
                    if q <= 1: put(r, x % 32, y % 32, col(groove) if groove and abs(v) < .45 and abs(u) < L * .6 else c * (1.14 if y > cy + W * .3 else (.78 if y < cy - W * .4 else 1)), .03)
    seeds('seed_wheat', (.40, .28, .12), ((.80, .62, .32), (.72, .52, .25), (.86, .70, .42)), 3.4, 1.7, 95, (.54, .37, .16))
    seeds('seed_carrot', (.22, .16, .09), ((.52, .40, .24), (.44, .33, .19), (.62, .50, .32)), 2.4, 1.2, 150, (.32, .23, .13))
    seeds('seed_onion', (.05, .05, .06), ((.15, .14, .16), (.20, .19, .22), (.11, .10, .12)), 1.9, 1.5, 150)
    r, (yy, xx) = grid('hide'); k = 1 + .22 * (block(32, 32, 4) - .5) + .12 * (block(32, 32, 2) - .5); fill(r, col((.60, .43, .28)) * k[..., None])
    for name, c, hi, dk, groove in (('grain_wheat', (.80, .62, .32), (.93, .79, .50), (.58, .41, .19), (4,)), ('grain_carrot', (.50, .38, .23), (.68, .56, .37), (.33, .24, .14), (1, 4, 6)), ('grain_onion', (.15, .14, .17), (.34, .33, .39), (.07, .07, .08), ())):
        r = R[name]                                                # one grain from above, u along it
        for y in range(8):
            for x in range(12): put(r, x, y, dk if y in groove and 1 < x < 10 or x in (0, 11) else (hi if y >= 5 and 2 < x < 9 else c), .04)
    r = R['twine']
    for y in range(8):
        for x in range(16): put(r, x, y, (.72, .63, .40) if (x + y) % 4 < 2 else (.50, .43, .27))
    disc('cut', lambda d, an, x, y: (.80, .72, .48) if d < .7 else 'straw_d')
    a[..., :3] = np.round(np.clip(a[..., :3], 0, 1) * 31) / 31                                              # PS1 15-bit colour
    save_png(FTEX, a[..., :3], a[..., 3])
    im = bpy.data.images['crops_tex.png'] if 'crops_tex.png' in bpy.data.images else None
    if im: im.reload()


def tex_mat(name, path, cutout=True):
    m = bpy.data.materials.get(name)
    if m: return m
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED'); t = nt.nodes.new('ShaderNodeTexImage'); t.interpolation = 'Closest'
    t.image = bpy.data.images.load(path, check_existing=True); nt.links.new(t.outputs[0], bsdf.inputs['Base Color'])
    if cutout:
        gt = nt.nodes.new('ShaderNodeMath'); gt.operation = 'GREATER_THAN'; gt.inputs[1].default_value = .5
        nt.links.new(t.outputs[1], gt.inputs[0]); nt.links.new(gt.outputs[0], bsdf.inputs['Alpha'])
    bsdf.inputs['Roughness'].default_value = 1
    if 'Specular IOR Level' in bsdf.inputs: bsdf.inputs['Specular IOR Level'].default_value = 0
    # PS1 Lit never flips normals on back faces; EEVEE does, so undo it here or the preview shows half the cards dark
    g = nt.nodes.new('ShaderNodeNewGeometry'); k = nt.nodes.new('ShaderNodeMath'); k.operation = 'MULTIPLY_ADD'; k.inputs[1].default_value = -2; k.inputs[2].default_value = 1
    vm = nt.nodes.new('ShaderNodeVectorMath'); vm.operation = 'SCALE'; nt.links.new(g.outputs['Backfacing'], k.inputs[0])
    nt.links.new(g.outputs['Normal'], vm.inputs[0]); nt.links.new(k.outputs[0], vm.inputs['Scale']); nt.links.new(vm.outputs[0], bsdf.inputs['Normal'])
    return m


class Crop(Model):
    """Model with foliage normals: faces added while self.soft is True lean up, so cards light evenly like the other plants.
    Vertex colour is white; its alpha is the PS1 Lit wind weight (0 at and under the soil, 1 at the top)."""
    def __init__(self, name, at=(0, 0, 0), coll='Crops'): super().__init__(name, at, coll, tex_mat('crops_mat', FTEX)); self.soft = True
    def __enter__(self): super().__enter__(); self.lay = self.bm.faces.layers.int.new('soft'); return self
    def face(self, pts, uvs):
        if self.soft is True: pts = [V((p[0], p[1], max(p[2], -.01 if abs(p[2]) < .02 else .008))) for p in pts]   # hanging leaves rest on the soil
        n = len(self.bm.faces); super().face(pts, uvs); self.bm.faces.ensure_lookup_table()
        if len(self.bm.faces) > n: self.bm.faces[-1][self.lay] = int(self.soft)
    def __exit__(self, kind, *a):
        super().__exit__(kind, *a)
        if kind: return
        me = self.obj.data; soft = [d.value for d in me.attributes['soft'].data]; vn = [v.normal.copy() for v in me.vertices]; out = [None] * len(me.loops)
        any_soft = 1 in soft; top = max(max(v.co.z for v in me.vertices), .01)
        c = me.color_attributes.new('Color', 'BYTE_COLOR', 'CORNER')
        for p in me.polygons:
            n = p.normal if p.normal.z >= 0 else -p.normal; s = (n * .45 + V((0, 0, .55))).normalized()
            for li in p.loop_indices:
                vi = me.loops[li].vertex_index; out[li] = p.normal if soft[p.index] == 2 else s if soft[p.index] else vn[vi]     # 2 = faceted
                c.data[li].color = (1, 1, 1, min(1, max(0, me.vertices[vi].co.z / top)) if any_soft else 1)
        me.attributes.remove(me.attributes['soft']); me.normals_split_custom_set(out)


def rtube(m, pts, radii, name, sides=3, v=(0, 1), squash=1.0):
    """A tube textured from an opaque atlas rect: u round it, v along it. Radius 0 ends in a point."""
    pts = [V(p) for p in pts]; n = len(pts); L = [0.0]
    for p, q in zip(pts, pts[1:]): L.append(L[-1] + (q - p).length)
    rings = []; x = None
    for i, p in enumerate(pts):
        d = (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized(); x = (d.orthogonal() if x is None else x - d * x.dot(d)).normalized(); y = d.cross(x)
        rings.append([p + (x * math.cos(math.tau * k / sides) + y * math.sin(math.tau * k / sides) * squash) * radii[i] for k in range(sides)])
    vv = [v[0] + (v[1] - v[0]) * l / L[-1] for l in L]
    for i in range(n - 1):
        for k in range(sides):
            j = (k + 1) % sides; u0, u1 = k / sides, (k + 1) / sides
            if radii[i + 1] == 0: m.face([rings[i][k], rings[i][j], rings[i + 1][0]], [ruv(name, u0, vv[i]), ruv(name, u1, vv[i]), ruv(name, (u0 + u1) / 2, vv[i + 1])])
            elif radii[i] == 0: m.face([rings[i][0], rings[i + 1][j], rings[i + 1][k]], [ruv(name, (u0 + u1) / 2, vv[i]), ruv(name, u1, vv[i + 1]), ruv(name, u0, vv[i + 1])])
            else: m.face([rings[i][k], rings[i][j], rings[i + 1][j], rings[i + 1][k]], [ruv(name, u0, vv[i]), ruv(name, u1, vv[i]), ruv(name, u1, vv[i + 1]), ruv(name, u0, vv[i + 1])])


def solid(m, fn):
    """Run fn with true (not foliage) normals."""
    keep, m.soft = m.soft, False; fn(); m.soft = keep


def carrot_root(m, top=.015, length=.17, r=.024, skin='carrot_skin', sides=7, at=(0, 0), bend=.008):
    prof = ((0, 0), (.12, .22), (.35, .52), (.62, .8), (.86, 1), (.965, .88), (1, .42))      # (height, radius) tip -> crown
    solid(m, lambda: rtube(m, [(at[0] + bend * math.sin(3 * t), at[1] + bend * .6 * math.cos(4 * t), top - length * (1 - t)) for t, k in prof] + [(at[0] + bend * math.sin(3), at[1] + bend * .6 * math.cos(4), top - .002)],
                           [r * k for t, k in prof] + [0], skin, sides))


def onion_bulb(m, z=0.0, r=.04, h=.075, skin='onion_skin', sides=8, at=(0, 0), neck=.25):
    """z = bulb centre height. Ends in an open neck that the leaves grow out of."""
    prof = ((-.5, 0), (-.47, .35), (-.28, .85), (0, 1), (.22, .86), (.4, .5), (.55, neck), (.72, neck * .8))
    if sides < 6: prof = (prof[0], prof[2], prof[3], prof[5], prof[7])      # small bulbs stay cheap
    solid(m, lambda: rtube(m, [(at[0], at[1], z + h * t) for t, k in prof], [r * k for t, k in prof], skin, sides))


def tuber(m, c, size, skin='potato_skin', seed=0, spin=0.0, rings=5, sides=8):
    """A lumpy potato along local Y. size = full (width, length, height)."""
    rnd = random.Random(seed); f = [rnd.uniform(0, 6) for _ in range(4)]; rot = M.Rotation(spin, 3, 'Z')
    def P_(i, k):
        t = math.pi * i / rings; a = math.tau * k / sides; s = math.sin(t) ** .8
        w = 1 + .09 * math.sin(2 * a + f[0] + 2 * t) + .07 * math.sin(3 * a + f[1]) * s
        p = V((size[0] / 2 * s * math.cos(a) * w + size[0] * .07 * math.sin(2 * t + f[2]), -size[1] / 2 * math.cos(t), size[2] / 2 * s * math.sin(a) * w))
        return V(c) + rot @ p
    def go():
        for i in range(rings):
            for k in range(sides):
                q = [(i, k), (i, k + 1), (i + 1, k + 1), (i + 1, k)]
                if i == 0: q = [(0, k + .5), (1, k + 1), (1, k)]
                elif i == rings - 1: q = [(i, k), (i, k + 1), (rings, k + .5)]
                m.face([P_(a, b if b % 1 else b % sides) for a, b in q], [ruv(skin, b / sides, a / rings) for a, b in q])
    solid(m, go)


def umbel(m, c, r, up=(0, 0, 1), top='umbel_white', under='umbel_under', sides=7, dome=.18, depth=.5, spin=0.0):
    """A carrot flower head: ribbed cone underneath, domed disc of florets on top. depth < 0 of dome makes a seed 'nest'."""
    F = frame(c, up, spin); P_ = lambda rr, a, z: F @ V((rr * math.cos(a), rr * math.sin(a), z)); U = lambda n, q, a: ruv(n, .5 + .5 * q * math.cos(a), .5 + .5 * q * math.sin(a))
    for k in range(sides):
        a, b, mid = math.tau * k / sides, math.tau * (k + 1) / sides, math.tau * (k + .5) / sides
        m.face([P_(0, 0, -r * depth), P_(r, b, 0), P_(r, a, 0)], [U(under, 0, mid), U(under, .96, b), U(under, .96, a)])
        m.face([P_(0, 0, r * dome), P_(r, a, 0), P_(r, b, 0)], [U(top, 0, mid), U(top, .96, a), U(top, .96, b)])


def globe(m, c, r, name):
    """An onion flower head: three crossed cut-out discs, plus two tilted, read as a ball from every side."""
    for t, s in (((0, 0, 1), 0), ((1, 0, .12), 0), ((0, 1, -.12), 0), ((.8, .8, .5), .4), ((-.8, .8, .5), .4)): topquad(m, c, r * 2, name, s, t)


def fronds(m, n, length, name, rnd, rise=(.7, 1.15), droop=(.25, .6), base_r=.008, z=.0, width=None, segs=3, jitter=.15, fold=.22, phase=0.0):
    """A carrot rosette: n feathery leaves, the inner ones steeper and longer."""
    w0 = R[name][2] / R[name][3]
    for i in range(n):
        az = phase + i * 2.4 + rnd.uniform(-.3, .3); k = i / max(n - 1, 1); L = length * rnd.uniform(1 - jitter, 1 + jitter) / math.hypot(1, rise[0] + (rise[1] - rise[0]) * k) * 1.15
        leafplane(m, (base_r * math.cos(az), base_r * math.sin(az), z), az, L, L * 1.25 * (width or w0), rise[0] + (rise[1] - rise[0]) * k, rnd.uniform(*droop), name, fold, segs)


def stalk(base, az, out, height, nod=0.0, segs=3):
    """Points of a stem leaving base towards az: `out` metres sideways at the top, `height` up; nod drops the tip."""
    return [V(base) + V((math.cos(az) * out * t ** 1.6, math.sin(az) * out * t ** 1.6, height * (t - nod * t ** 3))) for t in (i / segs for i in range(segs + 1))]


def wheat_cards(m, rnd, n, names, h, spread, lean=.06):
    for i in range(n):
        a = i * 2.4 + rnd.uniform(-.3, .3); r = spread * math.sqrt((i + .3) / n)
        card(m, (r * math.cos(a), r * math.sin(a), -.01), h * rnd.uniform(.9, 1.06), names[i % len(names)], turn=a + rnd.uniform(.6, 1.4), lean=(lean * math.cos(a), lean * math.sin(a)))


def bolting(m, rnd, stems, seed_every, h, rad, leaves, leaf_len, stem='umbel_stem'):
    """A carrot that has run to flower: a branching stem of umbels; side heads listed in seed_every have closed into seed nests."""
    fronds(m, leaves, leaf_len, 'frond', rnd, rise=(.5, 1.5), droop=(.3, .7), base_r=.012, z=.01)
    main = stalk((0, 0, 0), .4, .05, h, segs=4); solid(m, lambda: rtube(m, main, [.010, .008, .007, .006, .004], stem, 3))
    umbel(m, main[-1] + V((0, 0, rad * .5)), rad, up=(.12, .05, 1), spin=.3)
    for i in range(stems):
        t = (.35, .5, .62, .74)[i % 4]; k = t * 4; b = main[int(k)].lerp(main[int(k) + 1], k % 1); az = 1.2 + i * 2.3
        s = stalk(b, az, .15 + .02 * i, h * (.93 - .09 * i) - b.z); dead = i in seed_every; d = (s[-1] - s[-2]).normalized(); r = rad * (.6 if dead else .78)
        solid(m, lambda: rtube(m, s, [.006, .005, .005, .003], 'umbel_stem_dead' if dead else stem, 3))
        if dead: umbel(m, s[-1] + d * r * .9, r, up=d, top='nest', under='nest', dome=-.35, depth=1.1, spin=i)
        else: umbel(m, s[-1] + d * r * .5, r, up=d + V((0, 0, 1)), spin=i)
        leafplane(m, b, az + .5, .16, .096, .5, .5, 'frond_young', .2, 2)


def shot(path, names, d=(0, -1, .35), res=(1400, 600), margin=1.05, transparent=False):
    """Ortho EEVEE review render of the named objects only, framed to fit."""
    sc = SCN; objs = [bpy.data.objects[n] for n in names]; sc.view_layers[0].update(); d = V(d).normalized()
    pts = [o.matrix_world @ V(c) for o in objs for c in o.bound_box]; link = sc.collection.objects
    cam = bpy.data.objects.get('Cam') or bpy.data.objects.new('Cam', bpy.data.cameras.new('Cam')); sun = bpy.data.objects.get('Sun') or bpy.data.objects.new('Sun', bpy.data.lights.new('Sun', 'SUN'))
    for o in (cam, sun):
        if o.name not in link: link.link(o)
    sun.data.energy = 3; sun.rotation_euler = (math.radians(45), 0, math.radians(35))
    w = sc.world or bpy.data.worlds.new('W'); sc.world = w; w.use_nodes = True
    bg = next(n for n in w.node_tree.nodes if n.type == 'BACKGROUND'); bg.inputs[0].default_value = (.33, .34, .32, 1); bg.inputs[1].default_value = 1
    q = d.to_track_quat('Z', 'Y'); X, Y = q.to_matrix().col[0], q.to_matrix().col[1]; xs, ys = [p.dot(X) for p in pts], [p.dot(Y) for p in pts]
    cam.rotation_euler = q.to_euler(); cam.location = X * (min(xs) + max(xs)) / 2 + Y * (min(ys) + max(ys)) / 2 + d * (max(p.dot(d) for p in pts) + 5)
    cam.data.type = 'ORTHO'; asp = res[0] / res[1]; need_x, need_y = max(xs) - min(xs), max(ys) - min(ys)
    cam.data.ortho_scale = max(need_x, need_y * asp) * margin / (1 if asp >= 1 else asp)
    hid = {o: o.hide_render for o in sc.objects if o.type == 'MESH'}
    for o in hid: o.hide_render = o not in objs
    r = sc.render; r.engine = 'BLENDER_EEVEE'; r.resolution_x, r.resolution_y = res; r.resolution_percentage = 100; r.film_transparent = transparent; r.filter_size = .01
    sc.camera = cam; sc.view_settings.view_transform = 'Standard'; r.filepath = path; bpy.ops.render.render(write_still=True)
    for o, h in hid.items(): o.hide_render = h


def bush(m, rnd, stems, h, spread, leaf, L, per, stem='umbel_stem', flowers=None, r0=.007, dead=False, core=None):
    """Potato haulm: leaning stems carrying drooping compound leaves, a leaf at each tip; core = crossed shoot cards filling the middle."""
    w = R[leaf][2] / R[leaf][3]
    for s in range(stems):
        az = s * math.tau / stems + rnd.uniform(-.35, .35); hh = h * rnd.uniform(.82, 1.08)
        p = stalk((.012 * math.cos(az), .012 * math.sin(az), -.01), az, spread * rnd.uniform(.8, 1.1), hh, nod=.65 if dead else .12)
        solid(m, lambda: rtube(m, p, [r0, r0 * .85, r0 * .7, r0 * .4], stem, 3))
        for i in range(per):
            t = .25 + .7 * i / max(per - 1, 1); k = min(int(t * 3), 2); b = p[k].lerp(p[k + 1], t * 3 - k); a = az + i * 2.5 + rnd.uniform(-.4, .4); LL = L * rnd.uniform(.85, 1.1) * (1.05 - .2 * t)
            leafplane(m, b, a, LL * .85, LL * w, .1 if dead else .5 + .35 * t, .9 if dead else .65, leaf, .2, 2)
        leafplane(m, p[-1], az, L * .6, L * .75 * w, -.2 if dead else 1.1, .5, leaf, .2, 2)
        if flowers and s % 2 == 0:
            c = p[-1] + V((0, 0, .05)); solid(m, lambda: rtube(m, [p[-1], c], [.003, .002], stem, 3))
            for q in range(3): topquad(m, c + V((.028 * math.cos(q * 2.1), .028 * math.sin(q * 2.1), .006 * q)), .05, flowers, q, (.5 * math.cos(q * 2.1), .5 * math.sin(q * 2.1), .8))
    if core:
        for k in range(2): card(m, (0, 0, -.01), h * 1.12, core, turn=.5 + k * 1.57, segs=2)


def tubers(m, rnd, n, size, skin='potato_skin', reach=.1, depth=.09):
    for i in range(n):
        a = i * 2.4 + .5; k = rnd.uniform(.75, 1.1); r = reach * rnd.uniform(.5, 1)
        tuber(m, (r * math.cos(a), r * math.sin(a), -depth * rnd.uniform(.75, 1.3)), tuple(q * k for q in size), skin, seed=i, spin=a + .6, rings=4, sides=5)


def onion_leaves(m, rnd, n, h, r, spread, name='onion_leaf', at=(0, 0), z=.05, nod=.25, flop=0.0):
    """Hollow tapering leaves; flop > 0 lets every second one fold and lie outward."""
    for i in range(n):
        az = i * 2.4 + rnd.uniform(-.3, .3); k = i / max(n - 1, 1); hh = h * (1.05 - .35 * k) * rnd.uniform(.93, 1.07)
        b = (at[0] + r * .4 * math.cos(az), at[1] + r * .4 * math.sin(az), z); p = stalk(b, az, spread * (.25 + k), hh, nod=nod * (.5 + k))
        if flop and i % 3: d = V((math.cos(az + .5), math.sin(az + .5), 0)); p[2] = p[1] + d * hh * .30 + V((0, 0, -hh * flop * .12)); p[3] = p[2] + d * hh * .34 + V((0, 0, -hh * flop * .45)); p[3].z = max(p[3].z, .012)
        rtube(m, p, [r * .75, r, r * .8, 0], name, 3)


def scapes(m, specs, r, ball, head='onion_bloom', sides=5):
    """Onion flower stalks (azimuth, lean, height, gone to seed) with their globes; the stalk swells low down like a real one."""
    for az, out, h, dead in specs:
        p = stalk((.01 * math.cos(az), .01 * math.sin(az), .03), az, out, h, segs=4)
        solid(m, lambda: rtube(m, p, [r * .8, r * 1.35, r * 1.1, r * .75, r * .55], 'scape_dead' if dead else 'scape', sides))
        globe(m, p[-1] + V((0, 0, ball * .75)), ball * (.9 if dead else 1), 'onion_seedhead' if dead else head)


def soil_paint():
    """Dry and moist cultivated soil, 64 px over 1.5 m like the ground detail (2.3 cm texels). Four furrows per tile run along V
    (37.5 cm rows); both maps share every clod, so moisture can change without the ground jumping. Tiles in both directions."""
    n = 64; rs = np.random.RandomState(21); yy, xx = np.mgrid[0:n, 0:n]
    def noise(c):                                            # wrapping value noise, cells of c px
        g = rs.rand(n // c, n // c); i, j = yy / c, xx / c; a, b = i.astype(int), j.astype(int); u, v = i - a, j - b; q = n // c
        u, v = u * u * (3 - 2 * u), v * v * (3 - 2 * v); G = lambda p, r: g[p % q, r % q]
        return (G(a, b) * (1 - v) + G(a, b + 1) * v) * (1 - u) + (G(a + 1, b) * (1 - v) + G(a + 1, b + 1) * v) * u
    wob = (noise(16) - .5) * 5 + (noise(8) - .5) * 4 + (noise(4) - .5) * 4
    ridge = .5 + .5 * np.cos((xx + wob) * math.tau / 16)     # 1 on the ridge, 0 in the furrow
    side = -np.sin((xx + wob) * math.tau / 16)               # one flank catches the light
    hgt = .24 * (ridge - .5) + .08 * side + .14 * (noise(8) - .5) + .30 * (noise(4) - .5) + .30 * (noise(2) - .5) + .12 * (rs.rand(n, n) - .5)
    clod, pit = np.zeros((n, n)), np.zeros((n, n), bool)
    for _ in range(130):                                      # crumbled clods: lit top-left, a dark pixel under them
        x, y, r = rs.randint(n), rs.randint(n), rs.choice((1, 1, 2))
        for dy in range(-r, r + 1):
            for dx in range(-r, r + 1):
                if abs(dx) + abs(dy) <= r: clod[(y + dy) % n, (x + dx) % n] = .16 if dy - dx >= 0 else .04
        for dx in range(-r + 1, r + 1): pit[(y - r) % n, (x + dx) % n] = True
    straw = np.zeros((n, n), bool); stone = np.zeros((n, n), bool)
    for _ in range(9):
        x, y = rs.randint(n), rs.randint(n); s = rs.choice((-1, 1))
        for i in range(rs.randint(2, 5)): straw[(y + i // 2) % n, (x + s * i) % n] = True
    for _ in range(7): x, y = rs.randint(n), rs.randint(n); stone[y, x] = stone[y, (x + 1) % n] = True
    for name, base, contrast, st, sc in (('dry', (.47, .345, .225), 1.0, (.64, .53, .33), (.55, .49, .41)), ('moist', (.265, .18, .115), 1.15, (.39, .30, .18), (.36, .32, .28))):
        k = 1 + (hgt + clod) * contrast; k = np.where(pit, k - .24, k)
        rgb = np.array(base) * k[..., None]
        if name == 'dry': rgb = rgb * (1 + .05 * (ridge - .5))[..., None] + np.array((.02, .016, .008)) * (ridge > .8)[..., None]
        else: rgb = np.where(((ridge < .12) & (noise(8) > .55))[..., None], np.array((.20, .145, .10)), rgb)     # water standing in the furrow bottoms
        rgb = np.where(straw[..., None], np.array(st), rgb); rgb = np.where(stone[..., None], np.array(sc), rgb)
        save_png(os.path.join(FROOT, 'soil_cultivated_%s.png' % name), np.round(np.clip(rgb, 0, 1) * 31) / 31)
        im = bpy.data.images.get('soil_cultivated_%s.png' % name); im.reload()


def soil_plane(name, kind, at, size):
    me = bpy.data.meshes.new(name); x, y = size[0] / 2, size[1] / 2
    me.from_pydata([(-x, -y, 0), (x, -y, 0), (x, y, 0), (-x, y, 0)], [], [(0, 1, 2, 3)]); uv = me.uv_layers.new()
    for l in me.loops: c = me.vertices[l.vertex_index].co; uv.data[l.index].uv = (c.x / 1.5, c.y / 1.5)
    me.materials.append(tex_mat('soil_%s_mat' % kind, os.path.join(FROOT, 'soil_cultivated_%s.png' % kind), False)); o = bpy.data.objects.get(name)
    if o: o.data = me
    else: o = bpy.data.objects.new(name, me); (bpy.data.collections.get('Field preview') or collection('Field preview')).objects.link(o)
    o.location = at; return o


def weapon_kit():
    """loft/tube/wrap/cord/weapon exactly as the stone-age weapons use them, on the same weapons_tex.png (48 texels/m)."""
    from mathutils import Vector
    src = open(r'D:\Vibecoded\OldGame\Modeling\scripts\weapons_build.py').read()
    ns = dict(bpy=bpy, bmesh=bmesh, math=math, random=random, Vector=Vector, scene=SCN, mat=tex_mat('Weapons_MAT', r'D:\Vibecoded\OldGame\Modeling\Weapons\weapons_tex.png', False))
    exec('RES, D = 128' + src.split('RES, D = 128')[1].split('BASE = [')[0], ns)
    exec('def loft(' + src.split('def loft(')[1].split('W = []')[0], ns); random.seed(11); return ns


def settle(m, rot=None, lift=0.0):
    """Turn the unfinished model and rest it on z = 0 (items lie along +Y like the rest of Resources/Items)."""
    if rot is not None: bmesh.ops.transform(m.bm, matrix=rot, verts=m.bm.verts)
    z = min(v.co.z for v in m.bm.verts) - lift; bmesh.ops.translate(m.bm, vec=(0, 0, -z), verts=m.bm.verts)


def seed_pile(m, tile, grain, seed, loose=20):
    """A scrap of hide with a heap of seed on it and a few grains spilled round the edge. grain = (length, width, height)."""
    rnd = random.Random(seed); n = 10; m.soft = 2
    ring = lambda r, z, j, w: [V((r * (1 + w * math.sin(k * 2.1 + seed)) * math.cos(math.tau * k / n), r * (1 + w * math.cos(k * 1.7 + seed)) * math.sin(math.tau * k / n), z + j * math.sin(k * 2.6 + seed))) for k in range(n)]
    U = lambda t, p, s: ruv(t, .5 + p.x / s, .5 + p.y / s); lo, mid, rim = ring(.060, .002, 0, .05), ring(.085, .004, .002, .07), ring(.108, .009, .007, .13)
    c = V((0, 0, .001)); dn = lambda q: [p - V((0, 0, .003)) for p in q]; lo2, mid2, und = dn(lo), dn(mid), dn(rim)
    for k in range(n):
        j = (k + 1) % n
        m.face([c, lo[k], lo[j]], [U('hide', q, .2) for q in (c, lo[k], lo[j])])
        for a, b in ((lo, mid), (mid, rim)): m.face([a[k], b[k], b[j], a[j]], [U('hide', q, .2) for q in (a[k], b[k], b[j], a[j])])
        m.face([V((0, 0, -.002)), lo2[j], lo2[k]], [U('hide', q, .2) for q in (c, lo[j], lo[k])])
        for a, b in ((lo2, mid2), (mid2, und)): m.face([a[j], b[j], b[k], a[k]], [U('hide', q, .2) for q in (a[j], b[j], b[k], a[k])])
        m.face([rim[k], und[k], und[j], rim[j]], [U('hide', q, .2) for q in (rim[k], rim[k], rim[j], rim[j])])
    a, b, t = ring(.080, .003, .001, .07), ring(.050, .032, .003, .08), V((.004, -.003, .046)); m.soft = False
    for k in range(n):
        j = (k + 1) % n; m.face([a[k], a[j], b[j], b[k]], [U(tile, q, .14) for q in (a[k], a[j], b[j], b[k])]); m.face([b[k], b[j], t], [U(tile, q, .14) for q in (b[k], b[j], t)])
    L, W, Hh = (q / 2 for q in grain); m.soft = 2; top = lambda r: .046 - r * .30 if r < .05 else .031 - (r - .05) * .95
    for i in range(loose):                                    # whole grains: little six-sided lozenges
        if i < 15: az = i * 2.4; r = .075 * math.sqrt((i + .4) / 15); p = V((r * math.cos(az), r * math.sin(az), top(r) + Hh * .35))
        else: az = i * 1.9 + rnd.uniform(-.3, .3); r = rnd.uniform(.090, .100); p = V((r * math.cos(az), r * math.sin(az), .008 + Hh))
        Q = M.Rotation(rnd.uniform(0, 3.1), 3, 'Z'); o = [(-1, 0), (-.45, -.95), (.45, -.95), (1, 0), (.45, .95), (-.45, .95)]; g = tile.replace('seed', 'grain')
        up = V((math.cos(az), math.sin(az), 1.1)).normalized() if i < 15 and r > .02 else V((0, 0, 1)); Q = V((0, 0, 1)).rotation_difference(up).to_matrix() @ Q   # grains lie along the slope
        for k in range(6):
            (x0, y0), (x1, y1) = o[k], o[(k + 1) % 6]
            m.face([p + Q @ V((x0 * L, y0 * W, -Hh * .3)), p + Q @ V((x1 * L, y1 * W, -Hh * .3)), p + Q @ V((0, 0, Hh))], [ruv(g, .5 + x0 / 2, .5 + y0 / 2), ruv(g, .5 + x1 / 2, .5 + y1 / 2), ruv(g, .5, .5)])

