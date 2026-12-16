"""Helpers for Primal's carried items, butchery and cooking. exec() camp_lib.py, then this, inside the live Blender.
Items share one 128x256 atlas (items_tex.png): the top half is camp_tex.png unchanged (bark, poles, end grain,
straw, fibre, cord, stone, char, ash), so items speak the same language as the camp set; the bottom half adds
food and hide tiles. Same 40 texels/m on every face.

Cooking: the meat band is four 32x64 columns, one per stage (RAW, PART, COOKED, BURNT), with the same layout
inside each (meat, fat/membrane, bone). Every meat face is UV'd in the RAW column, so a stage is a U offset of
stage * 0.25 (Unity: material mainTextureOffset.x). Meat meshes carry four material slots side_0..3, one per
quarter around the body's long axis (+X): 0 back (+Z), 1 left (+Y), 2 belly (-Z), 3 right (-Y). Each quarter
cooks and shows its own stage.
"""
import numpy as np

H = 256
CAMP = [(x, y + 128, w, h) for x, y, w, h in RECT]           # camp tiles, now in the top half
# food band (bottom half). Meat column 0 = RAW; the other stages repeat it at x + 32 * stage.
MEAT, FAT, BONE = 9, 10, 11
RFUR, WFUR, HIDE, CLOTH, FLINT, BERRY, LEAF, BLOODWOOD, MARK = range(12, 21)
FOOD = [(0, 0, 32, 36), (0, 36, 32, 12), (0, 48, 32, 16),
        (0, 64, 32, 32), (32, 64, 32, 32), (64, 64, 32, 32), (96, 64, 32, 32),
        (0, 96, 32, 32), (32, 96, 32, 16), (32, 112, 32, 16), (64, 96, 32, 32), (96, 96, 32, 32)]
RECT[:] = CAMP + FOOD
SIDES = 4


def tile_uv(t, u, v):
    x0, y0, w, h = RECT[t]
    return ((x0 + min(max(u, 0), w)) / RES, (y0 + min(max(v, 0), h)) / H)


def mat():
    m = bpy.data.materials.get('items_mat')
    if m: return m
    m = bpy.data.materials.new('items_mat'); m.use_nodes = True
    nt = m.node_tree; bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    tex = nt.nodes.new('ShaderNodeTexImage'); tex.image = bpy.data.images['items_tex']; tex.interpolation = 'Closest'
    nt.links.new(tex.outputs[0], bsdf.inputs[0]); bsdf.inputs['Roughness'].default_value = 1
    return m


def side_mats():
    """side_0..3: the items atlas, each slot later shifted to its own cooking stage. Preview offsets via the mapping node."""
    out = []
    for s in range(SIDES):
        m = bpy.data.materials.get('side_%d' % s)
        if not m:
            m = bpy.data.materials.new('side_%d' % s); m.use_nodes = True
            nt = m.node_tree; bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
            tex = nt.nodes.new('ShaderNodeTexImage'); tex.image = bpy.data.images['items_tex']; tex.interpolation = 'Closest'
            uvn = nt.nodes.new('ShaderNodeTexCoord'); mp = nt.nodes.new('ShaderNodeMapping')
            nt.links.new(uvn.outputs['UV'], mp.inputs['Vector']); nt.links.new(mp.outputs[0], tex.inputs[0])
            nt.links.new(tex.outputs[0], bsdf.inputs[0]); bsdf.inputs['Roughness'].default_value = 1
        out.append(m)
    return out


def preview_stage(side, stage):
    m = bpy.data.materials['side_%d' % side]
    next(n for n in m.node_tree.nodes if n.type == 'MAPPING').inputs['Location'].default_value[0] = stage * .25


def obj(name, coll='Items', meat=False):
    """One item object. Meat objects get the four side slots; everything else the plain items material."""
    o = bpy.data.objects.get(name)
    if o: return o
    c = bpy.data.collections.get(coll) or bpy.data.collections.new(coll)
    if c.name not in bpy.context.scene.collection.children: bpy.context.scene.collection.children.link(c)
    o = bpy.data.objects.new(name, bpy.data.meshes.new(name)); c.objects.link(o)
    for m in (side_mats() if meat else [mat()]): o.data.materials.append(m)
    return o


def assign_sides(o, centre=(0, 0, 0)):
    """Material index per face = which quarter around +X the face's normal points into (a face cooks when it faces the fire).
    By normal, not position, so a leg off to one side still has all four sides. `centre` is unused (kept for old calls)."""
    for p in o.data.polygons:
        d = p.normal; a = math.atan2(d.y, d.z)   # 0 = up (+Z), +90 = left (+Y)
        p.material_index = int(((a + math.pi / 4) % (2 * math.pi)) // (math.pi / 2))
    o.data.update()


def lump(o, c, size, seed=0, tile=MEAT, subdiv=1, flat=None, rot=(0, 0, 0), jitter=(.88, 1.1)):
    """A jittered, scaled icosphere (muscle, stone, berry). flat = clip below this local z (fraction of half height)."""
    rnd = random.Random(seed); bm2 = bmesh.new(); bmesh.ops.create_icosphere(bm2, subdivisions=subdiv, radius=.5)
    R = (Matrix.Rotation(math.radians(rot[2]), 3, 'Z') @ Matrix.Rotation(math.radians(rot[1]), 3, 'Y') @ Matrix.Rotation(math.radians(rot[0]), 3, 'X'))
    for v in bm2.verts:
        v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2])) * rnd.uniform(*jitter)
        if flat is not None and v.co.z < -size[2] * flat: v.co.z = -size[2] * flat
    with Add(o) as (bm, uv):
        for f in bm2.faces:
            pts = [Vector(c) + R @ v.co for v in f.verts]
            n = (pts[1] - pts[0]).cross(pts[2] - pts[0]).normalized()
            face(bm, uv, pts, planar(tile if not callable(tile) else tile(n), pts, n, rnd))
    bm2.free()


def prism(o, a, b, section, tiles, caps=END, seed=0):
    """A straight piece from a to b with an arbitrary cross-section (list of (x, y) in metres, CCW).
    tiles[i] is the tile of the long face after section point i (bark outside, split grain inside)."""
    rnd = random.Random(seed); a, b = Vector(a), Vector(b); x, y, z = frame(a, b); L = (b - a).length
    ring = lambda c: [c + x * p[0] + y * p[1] for p in section]
    with Add(o) as (bm, uv):
        segs = max(cells(L, min(RECT[t][3] for t in tiles)), 1)
        for s in range(segs):
            r0, r1 = ring(a.lerp(b, s / segs)), ring(a.lerp(b, (s + 1) / segs)); sv = L * D / segs
            for k in range(len(section)):
                k2 = (k + 1) % len(section); t = tiles[k]; w = (r0[k2] - r0[k]).length * D
                u0, v0 = fit(w, RECT[t][2], rnd), fit(sv, RECT[t][3], rnd)
                face(bm, uv, [r0[k], r0[k2], r1[k2], r1[k]], [tile_uv(t, u0, v0), tile_uv(t, u0 + w, v0), tile_uv(t, u0 + w, v0 + sv), tile_uv(t, u0, v0 + sv)])
        if caps is not None:
            cw, ch = RECT[caps][2] / 2, RECT[caps][3] / 2
            for c, flip in ((a, True), (b, False)):
                pts = ring(c); pts = pts[::-1] if flip else pts
                face(bm, uv, pts, [tile_uv(caps, cw + (p - c).dot(x) * D, ch + (p - c).dot(y) * D) for p in pts])


def pelt(o, rows, flaps, fur, thick=.006, seed=0):
    """A flat skin lying fur up along +X. rows: [(x, half_width, z)], nose to tail end; flaps: [((x, y), (x, y), (x, y))]
    leg skins, each a quad from two body-edge points out to a tip (the third point repeated as the tip's far corner).
    Fur on top, raw hide underneath, hide on the cut rim."""
    rnd = random.Random(seed)
    top = [[Vector((x, s * w, z + thick / 2)) for s in (-1, 0, 1)] for x, w, z in rows]
    up, dn = Vector((0, 0, 1)), Vector((0, 0, -1))
    with Add(o) as (bm, uv):
        def quad(p, t, n):
            face(bm, uv, p, planar(t, p, n, rnd))
        for i in range(len(rows) - 1):
            for j in range(2):
                q = [top[i][j], top[i][j + 1], top[i + 1][j + 1], top[i + 1][j]]
                quad(q, fur, up); quad([v - up * thick for v in reversed(q)], HIDE, dn)
        rim = [r[0] for r in top] + [r[2] for r in reversed(top)]
        for k in range(len(rim)):
            a, b = rim[k], rim[(k + 1) % len(rim)]
            quad([b, a, a - up * thick, b - up * thick], HIDE, (b - a).cross(up).normalized())
        for a, b, tip in flaps:
            a, b, t = (Vector((p[0], p[1], 0)) for p in (a, b, tip))
            for p in (a, b, t): p.z = rows[0][2] + thick / 2
            t2 = t + (b - a) * .75
            q = [a, b, t2, t] if (b - a).cross(t - a).z > 0 else [b, a, t, t2]
            quad(q, fur, up); quad([v - up * thick for v in reversed(q)], HIDE, dn)


def leaf(o, base, direction, length, width, up=(0, 0, 1), fold=.25, droop=.15, segs=6, tile=LEAF, seed=0):
    """A simple leaf: a short stalk then a pointed oval blade, folded a little along the midrib and drooping toward the tip.
    Both faces modelled (a hair apart) so it reads from either side."""
    rnd = random.Random(seed); b0 = Vector(base); d = Vector(direction).normalized()
    side = d.cross(Vector(up)).normalized(); nrm = side.cross(d).normalized()
    stalk = .15
    def at(t, s):   # t along the midrib 0..1, s across -1..1
        tb = max(0, (t - stalk) / (1 - stalk))
        half = width / 2 * (math.sin(math.pi * tb ** .85) if t > stalk else .06)   # widest a little below the middle, pointed tip
        p = b0 + d * (length * t) - nrm * (droop * length * t * t)
        return p + side * (half * s) + nrm * (abs(s) * half * fold * -1 + half * fold)
    rows = [(t, [at(t, s) for s in (-1, 0, 1)]) for t in [i / segs for i in range(segs + 1)]]
    rows[0] = (0, [b0, b0, b0])
    with Add(o) as (bm, uv):
        for (t0, r0), (t1, r1) in zip(rows, rows[1:]):
            for j in range(2):
                q = [r0[j], r0[j + 1], r1[j + 1], r1[j]]
                for flip, off in ((False, 0), (True, -.0004)):
                    pts = [p + nrm * off for p in (reversed(q) if flip else q)]
                    if (pts[0] - pts[1]).length < 1e-6: pts = pts[1:]
                    if (pts[-1] - pts[0]).length < 1e-6: pts = pts[:-1]
                    if len(pts) < 3 or len(set(tuple(round(c, 7) for c in p) for p in pts)) < 3: continue
                    n = (pts[1] - pts[0]).cross(pts[2] - pts[0])
                    if n.length < 1e-12: continue
                    face(bm, uv, pts, planar(tile, pts, n.normalized(), rnd))


# ---------- painting: 32-px PS1 tiles, chunky noise, no smooth gradients ----------
def _noise(h, w, seed, cell=1):
    r = np.random.default_rng(seed).random((h // cell + 1, w // cell + 1))
    return np.kron(r, np.ones((cell, cell)))[:h, :w]


def _put(img, rect, rgb):
    x, y, w, h = rect; img[y:y + h, x:x + w, :3] = np.clip(rgb, 0, 255)


def _grain(h, w, base, seed, streak=(0, 0, 0), amount=.18, along='u'):
    """A base colour with blotch noise and streaks along u (horizontal) or v."""
    n = _noise(h, w, seed) * .5 + _noise(h, w, seed + 1, 2) * .5
    s = np.random.default_rng(seed + 2).random(h if along == 'u' else w)
    s = (s[:, None] if along == 'u' else s[None, :]) * np.ones((h, w))
    k = (1 + (n - .5) * amount * 2)[..., None]
    out = np.array(base, float) * k
    m = (s > .78)[..., None]
    return np.where(m, out * .6 + np.array(streak, float) * .4, out)


STAGES = [  # meat, fibre streak, fat, bone
    ((166, 64, 58), (214, 140, 130), (228, 212, 198), (222, 212, 188)),   # raw: red-pink, paler marbling
    ((158, 92, 78), (120, 40, 36), (214, 182, 140), (206, 190, 160)),     # part: greyed pink, red still in the grain
    ((132, 76, 38), (88, 46, 22), (196, 140, 66), (184, 152, 110)),        # cooked: brown crust, darker grain
    ((40, 28, 22), (90, 50, 30), (52, 36, 26), (70, 60, 54)),              # burnt: char with cracks
]


def paint_food(img):
    for s, (meat, streak, fat, bone) in enumerate(STAGES):
        ox = 32 * s
        m = _grain(36, 32, meat, 10 + s, streak, .16 if s < 3 else .35)
        if s == 3:  # cracks show dull ember-brown, flecks of grey ash
            c = _noise(36, 32, 77) > .86; m[c] = (96, 46, 26); m[_noise(36, 32, 78) > .93] = (110, 106, 100)
        if s == 2:  # browned edges of fibres catch the light
            m[_noise(36, 32, 79) > .9] = (176, 112, 58)
        _put(img, (ox, 0, 32, 36), m)
        f = _grain(12, 32, fat, 20 + s, np.array(fat) * .8, .12)
        _put(img, (ox, 36, 32, 12), f)
        b = _grain(16, 32, bone, 30 + s, np.array(bone) * .85, .1, along='v')
        if s == 0: b[:3] = (170, 60, 55)  # a red rim where the meat was cut from it
        _put(img, (ox, 48, 32, 16), b)
    # rabbit fur: brown-grey agouti, short dark tips
    r = _grain(32, 32, (128, 106, 84), 40, (70, 58, 46), .22, along='v'); r[_noise(32, 32, 41) > .85] = (186, 168, 140)
    _put(img, RECT[RFUR], r)
    w = _grain(32, 32, (118, 112, 104), 42, (54, 50, 48), .25, along='v'); w[_noise(32, 32, 43) > .86] = (176, 160, 132)
    _put(img, RECT[WFUR], w)
    h = _grain(32, 32, (204, 164, 140), 44, (160, 70, 62), .14); h[_noise(32, 32, 45, 2) > .9] = (150, 52, 46)
    _put(img, RECT[HIDE], h)
    cl = _grain(32, 32, (206, 190, 154), 46, (176, 160, 124), .1)
    cl[::2, ::2] *= .9; cl[1::2, 1::2] *= .9   # plain weave
    _put(img, RECT[CLOTH], cl)
    fl = _grain(32, 32, (58, 62, 74), 48, (96, 102, 118), .3)
    yy = np.arange(32)[:, None]; xx = np.arange(32)[None, :]
    ripple = (np.sin(np.hypot(xx - 6, yy - 4) * .9) > .7)[..., None]
    fl = np.where(ripple, fl * 1.35, fl); fl[24:] = _grain(8, 32, (196, 190, 172), 49, (150, 140, 120), .2)  # chalky cortex
    _put(img, RECT[FLINT], fl)
    be = np.zeros((16, 32, 3)) + (52, 18, 40)
    for cy in range(2, 16, 4):
        for cx in range(2 + (cy // 4) % 2 * 2, 32, 4):
            be[cy - 1:cy + 1, cx - 1:cx + 1] = (122, 28, 52); be[cy - 1, cx - 1] = (196, 96, 120)  # glossy berry, a lit pixel
    _put(img, RECT[BERRY], be)
    _put(img, RECT[LEAF], _grain(16, 32, (72, 104, 44), 50, (110, 140, 60), .2, along='v'))
    bw = _grain(32, 32, (176, 146, 104), 52, (140, 110, 72), .12)
    st = (_noise(32, 32, 53, 8) * .6 + _noise(32, 32, 57, 2) * .4) > .68; bw[st] = bw[st] * np.array((.84, .66, .6))   # old blood soaked in
    bw[_noise(32, 32, 54) > .95] = (96, 66, 44)                                     # knife scores
    _put(img, RECT[BLOODWOOD], bw)
    mk = _grain(32, 32, (196, 168, 118), 56, (160, 130, 86), .1)
    mk[::4] = (70, 44, 26); mk[::8, :] = (40, 24, 14)   # a burnt tick every 10 cm, a long one every 20 cm
    mk[::4, 8:24] = mk[::4, 8:24] * 1.0; mk[2::8, 12:20] = (90, 60, 34)
    _put(img, RECT[MARK], mk)


def build_atlas():
    """items_tex.png = camp_tex on top + the painted food band below. Rebuilt from both on every call."""
    camp = bpy.data.images['camp_tex']; cw, ch = camp.size
    top = np.array(camp.pixels[:], dtype=np.float32).reshape(ch, cw, 4)
    img = np.zeros((128, 128, 4)); img[..., 3] = 255; paint_food(img)
    full = np.concatenate([img / 255.0, top], axis=0).astype(np.float32)   # Blender rows run bottom-up: food first
    im = bpy.data.images.get('items_tex') or bpy.data.images.new('items_tex', 128, 256, alpha=False)
    if tuple(im.size) != (128, 256): im.scale(128, 256)
    im.pixels.foreach_set(full.ravel()); im.filepath_raw = str(ROOT / 'items_tex.png'); im.file_format = 'PNG'; im.save()
    return im
