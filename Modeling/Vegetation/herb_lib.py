# PRIMAL Age I medicinal herbs, built like the pass-2 wildflowers: crossed alpha-cut pixel cards for the side view, 3D leaf
# planes, a top-down quad for the flower head; ~1 cm texels (the flowers' density). Own 128 px atlas: herbs_tex.png.
# Load after mushroom_lib (Model, tuv helpers):  exec(open(r'...\mushroom_lib.py').read()); exec(open(r'...\herb_lib.py').read())
import bpy, bmesh, math, random, os
import numpy as np
from mathutils import Vector as V, Matrix as M

HROOT = r'D:\Vibecoded\OldGame\Modeling\Vegetation'
HTEX = os.path.join(HROOT, 'herbs_tex.png')
HOUT = r'D:\Vibecoded\OldGame\Assets\Primal\Resources\Vegetation\Herbs'
H = 128
SCN_NAME = 'MedicinalHerbs'
SCN = bpy.data.scenes.get(SCN_NAME) or bpy.data.scenes.new(SCN_NAME)

# atlas rects (x, y, w, h) in pixels, y up from the bottom
R = {
    'yarrow_card': (0, 0, 32, 48), 'plantain_leaf': (32, 0, 16, 32), 'plantain_spike': (48, 0, 16, 32),
    'comfrey_card': (64, 0, 32, 40), 'comfrey_leaf': (96, 0, 16, 32), 'twine': (112, 0, 16, 8), 'cut': (112, 8, 8, 8),
    'yarrow_top': (96, 112, 16, 16), 'comfrey_top': (112, 112, 16, 16), 'yarrow_leaf': (0, 48, 16, 32),
}
C = dict(stem=(.36, .48, .22), dark=(.22, .32, .13), leaf=(.40, .55, .24), light=(.54, .67, .31), white=(.94, .93, .86),
         cream=(.84, .82, .64), yellow=(.86, .76, .34), brown=(.42, .35, .2), tan=(.64, .57, .35), purple=(.52, .36, .64),
         lilac=(.72, .56, .80), pink=(.80, .56, .70), twine=(.72, .63, .40), twine_d=(.50, .43, .27), cut=(.74, .81, .54))


def herb_paint():
    a = np.zeros((H, H, 4)); a[..., :3] = C['dark']          # transparent texels keep a dark green (MSAA/mip fringe)
    rs = np.random.RandomState(4)
    J = lambda c, j=.06: np.clip(np.array(c) * rs.uniform(1 - j, 1 + j), 0, 1)

    def put(x, y, c, j=.06):
        x, y = int(round(x)), int(round(y))
        if 0 <= x < H and 0 <= y < H: a[y, x, :3] = J(c, j); a[y, x, 3] = 1

    def line(r, p0, p1, c, w=1):
        x0, y0 = p0; x1, y1 = p1; n = int(max(abs(x1 - x0), abs(y1 - y0))) + 1
        for i in range(n):
            t = i / max(n - 1, 1)
            for k in range(w): put(r[0] + x0 + (x1 - x0) * t + k, r[1] + y0 + (y1 - y0) * t, c)

    def leaf_shape(r, cx, length, width, tip=1.6, base=.25, col='leaf', rib='light', veins=0, edge='dark', hairs=False):
        """A leaf filling rect r from y=0 (stalk) to y=length, widest a little below the middle."""
        for y in range(length):
            t = y / (length - 1)
            hw = width * (math.sin(math.pi * min(1, t ** .8)) ** (1 / tip)) * (1 if t > base else t / base * .7 + .3)
            for x in range(int(cx - hw - .5), int(cx + hw + .5) + 1):
                d = abs(x - cx) / max(hw, .5)
                if d > 1.05: continue
                c = C[edge] if d > .82 else C[col]
                if veins and abs(((x - cx) * (1 if x > cx else -1) * .9 - y * .5) % veins) < .6 and d < .8: c = C[rib]
                put(r[0] + x, r[1] + y, c)
                if hairs and d > .82 and rs.rand() < .35: put(r[0] + x + (1 if x > cx else -1), r[1] + y, C['light'])
            if y < length - 2: put(r[0] + cx, r[1] + y, C[rib])

    # --- yarrow side card: stem, feathery leaves, a flat white umbel
    r = R['yarrow_card']
    line(r, (16, 0), (16, 39), C['stem']); line(r, (16, 28), (10, 40), C['stem']); line(r, (16, 30), (22, 40), C['stem'])
    for k, y in enumerate((4, 9, 14, 19, 24)):
        s = 1 if k % 2 else -1; L = 8 - k
        for i in range(1, L):
            put(r[0] + 16 + s * i, r[1] + y + i * .55, C['leaf'])
            if i % 2: put(r[0] + 16 + s * i, r[1] + y + i * .55 + 1, C['light']); put(r[0] + 16 + s * i, r[1] + y + i * .55 - 1, C['dark'])
    for x in range(9, 24):
        top = 44 - int(abs(x - 16) ** 1.6 / 6)
        for y in range(40, top + 1):
            if rs.rand() < .9: put(r[0] + x, r[1] + y, C['white'] if rs.rand() < .7 else C['cream'])
            else: put(r[0] + x, r[1] + y, C['dark'])
    # --- yarrow feathery leaf (for the bundle)
    r = R['yarrow_leaf']
    line(r, (8, 0), (8, 30), C['stem'])
    for y in range(3, 30, 2):
        L = int(6 * math.sin(math.pi * y / 31)) + 1
        for s in (-1, 1):
            for i in range(1, L + 1): put(r[0] + 8 + s * i, r[1] + y + i * .4, C['leaf'] if i % 2 else C['light'])
    # --- yarrow umbel from above
    r = R['yarrow_top']
    for y in range(16):
        for x in range(16):
            d = math.hypot(x - 7.5, y - 7.5)
            if d < 7.3: put(r[0] + x, r[1] + y, (C['white'] if rs.rand() < .65 else C['cream']) if (x + y * 3) % 4 else C['yellow'])
    # --- plantain: broad ribbed leaf, seed spike
    r = R['plantain_leaf']
    for y in range(32):
        t = y / 31
        hw = 6.8 * math.sin(math.pi * min(1, t ** .75)) ** .6 if t > .2 else 1.2
        for x in range(16):
            d = (x - 7.5) / max(hw, .5)
            if abs(d) > 1.02: continue
            rib = any(abs(d - q) < .09 for q in (-.62, -.3, 0, .3, .62)) and t > .18
            put(r[0] + x, r[1] + y, C['dark'] if abs(d) > .86 else (C['light'] if rib else C['leaf']))
    r = R['plantain_spike']
    line(r, (8, 0), (8, 21), C['stem'])
    for y in range(20, 32):
        for x in (7, 8, 9):
            put(r[0] + x, r[1] + y, C['tan'] if (x + y) % 2 else C['brown'])
        if y % 3 == 0: put(r[0] + (6 if y % 2 else 10), r[1] + y, C['white'])
    # --- comfrey: big hairy leaves, drooping clusters of lilac bells
    r = R['comfrey_card']
    line(r, (16, 0), (16, 34), C['stem'], 2)
    for k, (y, s, L) in enumerate(((3, -1, 14), (7, 1, 13), (13, -1, 11), (18, 1, 10), (24, -1, 7))):
        for i in range(L):
            w = int(2.6 * math.sin(math.pi * (i + 1) / (L + 1)) + .5)
            cx, cy = 16 + s * (i + 1), y + i * .65
            for j in range(-w, w + 1): put(r[0] + cx, r[1] + cy + j, C['dark'] if abs(j) == w else C['leaf'])
            put(r[0] + cx, r[1] + cy, C['light'])
    for cx, cy in ((11, 37), (17, 38), (22, 36), (14, 33), (20, 33)):
        for dy in range(4):
            put(r[0] + cx, r[1] + cy - dy, C['lilac'] if dy < 2 else C['purple']); put(r[0] + cx + 1, r[1] + cy - dy, C['purple'] if dy else C['pink'])
        put(r[0] + cx, r[1] + cy + 1, C['stem'])
    r = R['comfrey_leaf']
    leaf_shape(r, 7.5, 32, 6.3, tip=1.3, base=.12, veins=5, hairs=True)
    r = R['comfrey_top']
    for y in range(16):
        for x in range(16):
            d = math.hypot(x - 7.5, y - 7.5)
            if d < 7 and rs.rand() < .8: put(r[0] + x, r[1] + y, [C['lilac'], C['purple'], C['pink']][(x * 7 + y * 3) % 3] if d < 5 else C['leaf'])
    # --- twine (a twist of dried grass) and a cut stem end
    r = R['twine']
    for y in range(8):
        for x in range(16): put(r[0] + x, r[1] + y, C['twine'] if (x + y) % 4 < 2 else C['twine_d'])
    r = R['cut']
    for y in range(8):
        for x in range(8):
            d = math.hypot(x - 3.5, y - 3.5)
            put(r[0] + x, r[1] + y, C['cut'] if d < 2.6 else C['stem'])
    a[..., :3] = np.round(np.clip(a[..., :3], 0, 1) * 31) / 31
    save_png(HTEX, a[..., :3], a[..., 3])
    im = bpy.data.images.get('herbs_tex.png')
    if im: im.reload()


def herb_mat():
    m = bpy.data.materials.get('herbs_mat')
    if m: return m
    m = bpy.data.materials.new('herbs_mat'); m.use_nodes = True; nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    tex = nt.nodes.new('ShaderNodeTexImage'); tex.interpolation = 'Closest'
    tex.image = bpy.data.images.get('herbs_tex.png') or bpy.data.images.load(HTEX)
    nt.links.new(tex.outputs[0], bsdf.inputs['Base Color']); nt.links.new(tex.outputs[1], bsdf.inputs['Alpha'])
    bsdf.inputs['Roughness'].default_value = 1
    m.use_backface_culling = False
    try: m.surface_render_method = 'DITHERED'
    except Exception: pass
    return m


def ruv(name, u, v):
    x, y, w, h = R[name]
    return ((x + .5 + min(max(u, 0), 1) * (w - 1)) / H, (y + .5 + min(max(v, 0), 1) * (h - 1)) / H)


def quad(m, pts, name, uvs=((0, 0), (1, 0), (1, 1), (0, 1))):
    m.face(pts, [ruv(name, *q) for q in uvs])


def card(m, base, height, name, turn=0.0, lean=(0, 0), segs=3, width=None):
    """A vertical alpha card standing on base, texel-square unless width given; leans like a stem."""
    x, y, w, h = R[name]; width = width or height * w / h
    s = M.Rotation(turn, 3, 'Z') @ V((1, 0, 0))
    rows = []
    for i in range(segs + 1):
        t = i / segs; c = V(base) + V((lean[0] * t ** 1.5, lean[1] * t ** 1.5, height * t))
        rows.append((c - s * width / 2, c + s * width / 2, t))
    for (a0, b0, t0), (a1, b1, t1) in zip(rows, rows[1:]):
        quad(m, [a0, b0, b1, a1], name, ((0, t0), (1, t0), (1, t1), (0, t1)))


def leafplane(m, base, az, length, width, rise, droop, name, fold=.25, segs=3, flat=False):
    """A V-folded leaf along a bent spine (the fern/flower leaf idea): u across, v along."""
    d0 = V((math.cos(az), math.sin(az), 0)); side = V((-math.sin(az), math.cos(az), 0))
    pts = []
    for i in range(segs + 1):
        t = i / segs
        pts.append(V(base) + d0 * length * t + V((0, 0, length * (rise * t - droop * t * t))))
    for i in range(segs):
        p0, p1 = pts[i], pts[i + 1]; t0, t1 = i / segs, (i + 1) / segs
        w0, w1 = width, width
        up = V((0, 0, 1)) * (0 if flat else fold * width)
        L0, R0, L1, R1 = p0 - side * w0 / 2 - up / 2, p0 + side * w0 / 2 - up / 2, p1 - side * w1 / 2 - up / 2, p1 + side * w1 / 2 - up / 2
        quad(m, [L0, p0 + up / 2, p1 + up / 2, L1], name, ((0, t0), (.5, t0), (.5, t1), (0, t1)))
        quad(m, [p0 + up / 2, R0, R1, p1 + up / 2], name, ((.5, t0), (1, t0), (1, t1), (.5, t1)))


def topquad(m, c, size, name, spin=0.0, tilt=(0, 0, 1)):
    n = V(tilt).normalized(); x = n.orthogonal().normalized(); x = M.Rotation(spin, 3, n) @ x; y = n.cross(x); c = V(c); h = size / 2
    quad(m, [c - x * h - y * h, c + x * h - y * h, c + x * h + y * h, c - x * h + y * h], name)
