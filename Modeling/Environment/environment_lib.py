"""Helpers for Primal's environment models (trees, stumps, notable trees, cacti, rocks). exec() inside the live Blender.

Contracts with the game (see ENVIRONMENT_MODELS.md):
  * 64 texels per metre everywhere. Bark tiles (32x64): v = metres up the trunk, u = one tile per .11 m of radius (TrunkShape.BarkTileRadius).
  * A tree is an empty with the parts 'Tree Bark' (the TrunkShape trunk FIRST, branches after), 'Pine Foliage' / 'Leaves' / 'Foliage',
    and 'Stump Roots' (stays with the stump). The trunk is six-sided, tapers linearly and has a ring every .1 m where it can be notched.
  * Vertex colour = tint (stored linear), alpha = wind sway. Blender is Z-up, the ground is z = 0, the origin is the planting point.
"""
import bpy, math, random, json, os
import numpy as np
from mathutils import Vector, Matrix, Quaternion, noise

ROOT = r'D:\Vibecoded\OldGame\Modeling\Environment'
OUT = r'D:\Vibecoded\OldGame\Assets\Primal\Resources\Vegetation\Environment'
UP = Vector((0, 0, 1))
PX = 64.0
TILE_R = .11

# ================================================================ textures

def save_image(name, a):
    """a: h x w x 3|4 in 0..255, row 0 at the bottom. Colours land on the PS1's 15-bit steps."""
    h, w = a.shape[:2]
    rgba = np.ones((h, w, 4), np.float32)
    rgba[..., :3] = np.round(np.clip(a[..., :3], 0, 255) / 255 * 31) / 31
    if a.shape[2] == 4: rgba[..., 3] = a[..., 3] > .5
    img = bpy.data.images.get(name)
    if img: bpy.data.images.remove(img)
    img = bpy.data.images.new(name, w, h, alpha=True)
    img.pixels.foreach_set(rgba.ravel())
    os.makedirs(ROOT + r'\Textures', exist_ok=True)
    img.filepath_raw = ROOT + '\\Textures\\' + name + '.png'; img.file_format = 'PNG'; img.save()
    for m in bpy.data.materials:                       # repainting a texture keeps every material that used it
        if m.name == name and m.use_nodes:
            for n in m.node_tree.nodes:
                if n.type == 'TEX_IMAGE': n.image = img
    return img


def material(name, cutout=False):
    m = bpy.data.materials.get(name)
    if m: return m
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    tex = nt.nodes.new('ShaderNodeTexImage'); tex.image = bpy.data.images[name]; tex.interpolation = 'Closest'
    col = nt.nodes.new('ShaderNodeVertexColor'); col.layer_name = 'Col'
    mul = nt.nodes.new('ShaderNodeVectorMath'); mul.operation = 'MULTIPLY'
    nt.links.new(tex.outputs[0], mul.inputs[0]); nt.links.new(col.outputs[0], mul.inputs[1])
    nt.links.new(mul.outputs[0], bsdf.inputs['Base Color']); bsdf.inputs['Roughness'].default_value = 1
    spec = bsdf.inputs.get('Specular IOR Level')
    if spec: spec.default_value = 0
    if cutout: nt.links.new(tex.outputs[1], bsdf.inputs['Alpha'])
    m.use_backface_culling = not cutout
    return m


# ================================================================ mesh building

class Part:
    def __init__(self): self.v, self.ix, self.f, self.uv, self.c, self.n, self.m = [], {}, [], [], [], [], []

    def vert(self, p):
        k = (round(p[0], 4), round(p[1], 4), round(p[2], 4))
        if k not in self.ix: self.ix[k] = len(self.v); self.v.append(tuple(p))
        return self.ix[k]

    def face(self, pts, uvs, cols, mat=0, normals=None):
        """cols: one (r, g, b, sway) sRGB colour per corner. Faces with collapsed corners are dropped."""
        ids = [self.vert(p) for p in pts]
        if len(set(ids)) < len(ids):
            keep = [i for i in range(len(ids)) if ids[i] != ids[i - 1]]
            if len(keep) < 3 or len({ids[i] for i in keep}) < 3: return
            pts, uvs, cols = [[q[i] for i in keep] for q in (pts, uvs, cols)]
            if normals: normals = [normals[i] for i in keep]
            ids = [ids[i] for i in keep]
        self.f.append(ids); self.uv += [tuple(u) for u in uvs]; self.c += [tuple(c) for c in cols]
        self.n += [tuple(n) for n in normals] if normals else [None] * len(ids); self.m.append(mat)


def lin(x): return x / 12.92 if x <= .04045 else ((x + .055) / 1.055) ** 2.4


class Model:
    """with Model('Oak_A', at=(x, y, 0), group='Trees', kind='Broadleaf', mats={...}) as m: ...
    Rebuilding a model of the same name replaces it, so one part can be tuned at a time."""
    def __init__(self, name, at=(0, 0, 0), group='Trees', seed=0, **info):
        self.name, self.at, self.group, self.rng = name, Vector(at), group, random.Random(seed or name)
        self.parts, self.mats, self.info = {}, {}, dict(info)

    def part(self, name, *mats):
        """mats: material names (a leading '*' marks a cutout)."""
        if name not in self.parts: self.parts[name] = Part(); self.mats[name] = mats
        return self.parts[name]

    def U(self, a, b): return self.rng.uniform(a, b)

    def __enter__(self): return self

    def __exit__(self, kind, *a):
        if kind: return
        old = bpy.data.objects.get(self.name)
        if old:
            for o in list(old.children): bpy.data.meshes.remove(o.data)
            bpy.data.objects.remove(old)
        coll = bpy.data.collections.get(self.group)
        if not coll: coll = bpy.data.collections.new(self.group); bpy.context.scene.collection.children.link(coll)
        back = None
        if 'lean' in self.info:                                # a notable tree: the object leans, so its trunk is the mesh's own z axis
            t, a = math.radians(self.info['lean']), math.radians(self.info['toward'])
            tilt = UP.rotation_difference(Vector((math.cos(a) * math.sin(t), math.sin(a) * math.sin(t), math.cos(t)))); back = tilt.inverted()
            self.info['dir'] = [0, 0, 1]
        root = bpy.data.objects.new(self.name, None); root.empty_display_size = .3; root.location = self.at; coll.objects.link(root)
        if back: root.rotation_mode = 'QUATERNION'; root.rotation_quaternion = tilt
        total, lo, hi = 0, Vector((9e9,) * 3), Vector((-9e9,) * 3)
        for name, p in self.parts.items():
            if not p.f: continue
            if back: p.v = [tuple(back @ Vector(v)) for v in p.v]; p.n = [n and tuple(back @ Vector(n)) for n in p.n]
            me = bpy.data.meshes.new(self.name + ' ' + name)
            me.from_pydata(p.v, [], p.f)
            uv = me.uv_layers.new(name='UVMap'); uv.data.foreach_set('uv', [x for u in p.uv for x in u])
            col = me.color_attributes.new('Col', 'FLOAT_COLOR', 'CORNER')
            col.data.foreach_set('color', [x for c in p.c for x in (lin(min(c[0], 1)), lin(min(c[1], 1)), lin(min(c[2], 1)), c[3])])
            for mname in self.mats[name]: me.materials.append(material(mname.lstrip('*'), mname.startswith('*')))
            me.polygons.foreach_set('material_index', p.m)
            me.polygons.foreach_set('use_smooth', [False] * len(p.f))
            if any(n is not None for n in p.n):
                me.polygons.foreach_set('use_smooth', [True] * len(p.f))
                me.normals_split_custom_set([n or (0, 0, 1) for n in p.n])
            me.update(); me.calc_loop_triangles(); total += len(me.loop_triangles)
            for v in me.vertices:
                for i in range(3): lo[i] = min(lo[i], v.co[i]); hi[i] = max(hi[i], v.co[i])
            o = bpy.data.objects.new(self.name + ' ' + name, me); o.parent = root; o['part'] = name; coll.objects.link(o)
        self.info.update(group=self.group, tris=total, size=[round(hi[i] - lo[i], 2) for i in range(3)], zmin=round(lo.z, 2))
        root['info'] = json.dumps(self.info)
        print(self.name, 'tris', total, 'size', self.info['size'], 'zmin', self.info['zmin'])


def grey(k, sway=0, tint=(1, 1, 1)): return (k * tint[0], k * tint[1], k * tint[2], sway)


# ================================================================ wood

def ring_path(path, sides, x=None):
    """Frames along a path without twist: [(point, x, y)]."""
    out = []
    for i, p in enumerate(path):
        d = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
        x = d.orthogonal().normalized() if x is None else (x - d * x.dot(d)).normalized()
        out.append((p, x, d.cross(x)))
    return out


class Trunk:
    """The TrunkShape bole. at(h): the axis point h metres up the trunk's own frame; r(h): its radius there."""
    def __init__(self, m, r0, r1, height, lean=0, toward=0, base=.2, crown=None, rough=.05, wander=0., tint=(1, 1, 1), sway=.3, cap=False, mat='bark_oak',
                 top_tint=None, sides=6):
        self.r0, self.r1, self.h, self.base, self.mat, self.tint, self.sway = r0, r1, height, base, mat, tint, sway
        a, t = math.radians(toward), math.radians(lean)
        self.dir = Vector((math.cos(a) * math.sin(t), math.sin(a) * math.sin(t), math.cos(t)))
        self.foot = self.dir * -base if sides > 6 else Vector((0, 0, -base)); self.m = m      # a notable tree pivots about its planting point
        self.q = UP.rotation_difference(self.dir); self.wander = wander; self.seed = m.U(0, 100)
        self.top_tint = top_tint or tint
        p = m.part('Tree Bark', mat)
        rings = [0.] + [k * .1 for k in range(3, int(round(min(2.1, height - .2) * 10)) + 1)]
        while height - rings[-1] > 2.6: rings.append(rings[-1] + (2.0 if height - rings[-1] > 3.2 else (height - rings[-1]) / 2))
        rings.append(height); band = 2.1 if sides > 6 else 0
        if band: rings.insert(next(i for i, h in enumerate(rings) if h > 2.11), 2.9); rings = [h for h in rings if not 2.95 < h < 3.6]; rings.insert(rings.index(2.9) + 1, 3.8)
        tiles = max(1, round(r0 / TILE_R))
        def P(s, h):
            s %= sides; an = s * math.tau / sides; k = 1
            if h < band + .01:                                 # a notable tree where it can be cut: exactly the six-sided trunk the game leaves as its stump
                if s % 2: return (P(s - 1, h) + P(s + 1, h)) / 2
                return self.at(h) + self.q @ Vector((math.cos(an), math.sin(an), 0)) * self.r(h)
            if h > 0: k += rough * noise.noise(Vector((math.cos(an) * 1.7 + self.seed, math.sin(an) * 1.7, h * .9)))* 2
            if band and h < 3.8: f = (h - band) / 1.7; k = 1 + (k - 1) * f; k *= 1 if s % 2 == 0 else .866 + .134 * f       # rounding out above the cut
            r = self.r(h) * k
            return self.at(h) + self.q @ Vector((math.cos(an) * r, math.sin(an) * r, 0))
        def C(h): k = .80 + .17 * min(1, h / 2.2); t = h / height; return grey(k, sway * t, [tint[i] * (1 - t) + self.top_tint[i] * t for i in range(3)])
        for a0, a1 in zip(rings, rings[1:]):
            if a1 < band + .01:
                for s in range(0, sides, 2):
                    u0, u1, um = s / sides * tiles, (s + 2) / sides * tiles, (s + 1) / sides * tiles; top = [(s + 2, u1), (s + 1, um), (s, u0)] if a1 > band - .01 else [(s + 2, u1), (s, u0)]
                    p.face([P(s, a0), P(s + 2, a0)] + [P(i, a1) for i, _ in top], [(u0, a0), (u1, a0)] + [(u, a1) for _, u in top], [C(a0)] * 2 + [C(a1)] * len(top))
                continue
            for s in range(sides):
                u0, u1 = s / sides * tiles, (s + 1) / sides * tiles
                p.face([P(s, a0), P(s + 1, a0), P(s + 1, a1), P(s, a1)], [(u0, a0), (u1, a0), (u1, a1), (u0, a1)], [C(a0), C(a0), C(a1), C(a1)])
        m.info.update(r0=round(r0, 4), r1=round(r1, 4), height=round(height, 4), base=base, crownStart=round(crown if crown is not None else height * .8, 4), sway=sway,
                      dir=[round(x, 6) for x in self.dir], trunkTris=sum(len(f) - 2 for f in p.f), bark=mat)
        if cap:                                                # seen from above when nothing grows over it
            q = [P(s, height) for s in range(sides)]; top = self.at(height) + self.dir * r1 * .25
            for s in range(sides): tri = [q[s], q[(s + 1) % sides], top]; p.face(tri, [(v.x, v.y) for v in tri], [C(height)] * 3)

    def r(self, h): return self.r0 + (self.r1 - self.r0) * max(0, min(1, h / self.h))

    def at(self, h):
        p = self.foot + self.dir * h
        if self.wander and h > 2.1:                            # the felled log is straight, so the bole only strays a little above the notch band
            k = self.wander * min(1, (h - 2.1) / 2) * (1 if h < self.h else .9)
            p += Vector((noise.noise(Vector((h * .35, self.seed, 0))), noise.noise(Vector((self.seed, h * .35, 5))), 0)) * k * 2
        return p


def tube(m, part, mat, path, radii, sides=5, tint=(1, 1, 1), sway=(0, .5), v0=0., tip=True, slot=0, k=.95, start_shade=.75, rough=0., cap_slot=None):
    """A tapering limb along a path. A last radius of 0 closes to a point; otherwise `tip` caps it."""
    p = m.part(part, mat); fr = ring_path(path, sides); v = v0; n = len(path) - 1
    U = [max(r, .02) / TILE_R for r in radii]; u_span = max(U)
    if u_span > .8: u_span = round(u_span)
    def ring(i):
        c, x, y = fr[i]; out = []
        for s in range(sides):
            a = math.tau * s / sides; r = radii[i] * (1 + rough * m.U(-1, 1))
            out.append(c + (x * math.cos(a) + y * math.sin(a)) * r)
        return out
    R = [ring(i) for i in range(n + 1)]
    col = lambda i: grey(k * (start_shade + (1 - start_shade) * min(1, i / max(1, n * .5))), sway[0] + (sway[1] - sway[0]) * i / n, tint)
    for i in range(n):
        v1 = v + (path[i + 1] - path[i]).length
        for s in range(sides):
            j = (s + 1) % sides; u0, u1 = s / sides * u_span, (s + 1) / sides * u_span
            if radii[i + 1] <= .0001: p.face([R[i][s], R[i][j], path[i + 1]], [(u0, v), (u1, v), ((u0 + u1) / 2, v1)], [col(i), col(i), col(i + 1)], slot)
            else: p.face([R[i][s], R[i][j], R[i + 1][j], R[i + 1][s]], [(u0, v), (u1, v), (u1, v1), (u0, v1)], [col(i), col(i), col(i + 1), col(i + 1)], slot)
        v = v1
    if tip and radii[-1] > .0001:
        c, x, y = fr[-1]
        uv = [(.5 + (q - c).dot(x), .5 + (q - c).dot(y)) for q in R[-1]]
        p.face(R[-1], uv, [col(n)] * sides, slot if cap_slot is None else cap_slot)
    return R


def bend(m, start, direction, length, segs=3, lift=0., wild=.15):
    """A crooked path: each piece turns a little, and `lift` turns it up (+) or lets it droop (-)."""
    d = Vector(direction).normalized(); pts = [Vector(start)]
    for i in range(segs):
        pts.append(pts[-1] + d * (length / segs))
        d = (d + UP * lift / segs * 2 + Vector((m.U(-1, 1), m.U(-1, 1), m.U(-1, 1) * .5)) * wild).normalized()
    return pts


def yaw_dir(yaw, elev):
    a, e = math.radians(yaw), math.radians(elev)
    return Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e)))


def root(m, part, mat, yaw, r_trunk, top, reach, width, tint=(1, 1, 1), segs=4, sink=.12, bow=0., arch=0., inner=.8, crest=3, k=.86, fork=0., plank=False):
    """An exposed root: an open-bottomed ridge that peels off the trunk at `top`, sweeps down in a hollow curve, snakes away along
    the ground getting lower and thinner, and slips under it. Only what shows is built: no underside, nothing past the point where it
    goes in. `plank` keeps a straight, thin rainforest buttress. `fork` splits a side root off half way (0..1 of its size)."""
    p = m.part(part, mat); a0 = math.radians(yaw); P = []; w0 = width; n = crest + 1 if crest == 3 else 3
    start = r_trunk * inner; a = a0; c = Vector((math.cos(a), math.sin(a), 0)) * start; last = 0.
    for i in range(segs + 1):
        t = (i / segs) ** (1.25 if not plank else 1)                          # short steps near the trunk, where it curves most
        c = c + Vector((math.cos(a), math.sin(a), 0)) * (reach - start) * (t - last); last = t
        d = Vector((math.cos(a), math.sin(a), 0)); side = Vector((-d.y, d.x, 0)); a += bow / segs * (1 if i else .3) + (m.U(-.12, .12) if i else 0)
        w = w0 * ((1 - t) ** .6 * .78 + .22) * (1 + (.1 * m.U(-1, 1) if i else .25))
        swell = w * .62 * min(1, t * 4) * (1 - t ** 3)                         # the root's own roundness, once clear of the trunk
        z = (top * (1 - t) ** (1.15 if plank else 3.2) + swell * (0 if plank else 1) + arch * math.sin(math.pi * t) * (1 - t)) * (1 - t ** 6) - sink * t ** 5
        g = d * 0 + c
        if i == segs: row = [g - side * w * .5 - UP * sink, g - side * w * .2 - UP * sink * .8, g + side * w * .2 - UP * sink * .8, g + side * w * .5 - UP * sink][:n] if n == 4 else [g - side * w * .5 - UP * sink, g - UP * sink * .8, g + side * w * .5 - UP * sink]
        elif n == 4: row = [g - side * w - UP * sink, g - side * w * .48 + UP * (z - w * .12), g + side * w * .42 + UP * z, g + side * w - UP * sink]
        else: row = [g - side * w - UP * sink, g + side * w * m.U(-.15, .15) + UP * z, g + side * w - UP * sink]
        P.append(row)
        if fork and i == segs // 2: split = (math.degrees(a), c.copy(), w, reach * (1 - t))
    v = 0
    def shade(q, t): return grey(k * (.68 + .32 * min(1, max(0, (q.z + .02) / .3))), 0, tint)   # soil stains it where it goes in
    for i in range(segs):
        v1 = v + (P[i + 1][1] - P[i][1]).length; u = [0.]
        for j in range(n - 1): u.append(u[-1] + max((P[i][j + 1] - P[i][j]).length, .05) / (TILE_R * math.tau))
        for j in range(n - 1):
            q = [P[i][j + 1], P[i][j], P[i + 1][j], P[i + 1][j + 1]]
            p.face(q, [(u[j + 1], v), (u[j], v), (u[j], v1), (u[j + 1], v1)], [shade(x, 0) for x in q])
        v = v1
    if fork:
        yw, c, w, L = split; s = m.rng.choice([-1, 1]); Q = []; a = math.radians(yw + s * 38)
        for i in range(3):
            t = i / 2; d = Vector((math.cos(a), math.sin(a), 0)); side = Vector((-d.y, d.x, 0)); ww = w * fork * (1 - .7 * t); z = ww * .6 * (1 - t) + (P[segs // 2][1].z * .55 if i == 0 else 0) - sink * t ** 2
            g = c + d * L * .8 * t; Q.append([g - side * ww - UP * sink, g + UP * z, g + side * ww - UP * sink]); a -= s * .25
        for i in range(2):
            for j in range(2):
                q = [Q[i][j + 1], Q[i][j], Q[i + 1][j], Q[i + 1][j + 1]]; l = L * .4
                p.face(q, [(j * .3 + .3, i * l), (j * .3, i * l), (j * .3, i * l + l), (j * .3 + .3, i * l + l)], [shade(x, 0) for x in q])


def flare(m, t, count, top, reach, width, part='Stump Roots', start=None, spread=.3, **kw):
    """A root flare of `count` uneven roots round trunk t."""
    s = m.U(0, 360) if start is None else start
    for i in range(count):
        root(m, part, t.mat, s + i * 360 / count + m.U(-.3, .3) * 360 / count, t.r(.3), top * m.U(.7, 1.2), reach * m.U(1 - spread, 1 + spread), width * m.U(.8, 1.2),
             tint=t.tint, bow=m.U(-.45, .45), **kw)


# ================================================================ foliage

AW, AH = 1024, 512
CELLS = globals().get('CELLS', {})          # name -> (x, y, w, h) in pixels, filled by the texture step


def card(m, part, centre, right, up, w, h, cell, heart, tint=(1, 1, 1), shade=(.6, 1.), sway=.7, bump=0., flip=False, span=None, mat='*env_foliage', solid=True, rnd=True):
    """A cutout leaf card, w x h metres at 64 texels a metre (so at most its cell's size). `heart` is the crown's middle: normals point
    away from it, which lights the crown as one round mass. `bump` raises the card's middle into a low tent."""
    p = m.part(part, mat)
    if cell + '_96' in CELLS:                              # a round spray: the whole of the cell nearest the card's size, never a crop
        cell = min((c for c in (cell, cell + '_96', cell + '_64') if c in CELLS), key=lambda c: abs(math.log(CELLS[c][2] / (PX * math.sqrt(w * h)))))
        whole = True
    else: whole = False
    cx, cy, cw, ch = CELLS[cell]
    right, up = right.normalized(), up.normalized(); n = right.cross(up)
    pw, ph = (cw, ch) if whole else (min(cw, w * PX), min(ch, h * PX)); ox, oy = cx + (cw - pw) / 2, cy + (ch - ph if solid == 'top' else 0 if solid == 'low' else (ch - ph) / 2)
    def uv(a, b): a = 1 - a if flip else a; return ((ox + .02 + a * (pw - .04)) / AW, (oy + .02 + b * (ph - .04)) / AH)
    pos = lambda a, b, lift=0: centre + right * (a - .5) * w + up * (b - .5) * h + n * lift
    span = span or max(w, h)
    jitter = m.U(.92, 1.06) if rnd else 1
    def C(q):
        d = q - heart; k = max(0, min(1, .5 + d.z / span * .5)); s = (shade[0] + (shade[1] - shade[0]) * k) * jitter
        return grey(s, sway, tint)
    def N(q): return ((q - heart).normalized() + UP * .75 + n * .15 * (1 if n.dot(q - heart) > 0 else -1)).normalized()
    corners = [(0, 0), (1, 0), (1, 1), (0, 1)]
    q = [pos(*c) for c in corners]
    if bump:
        mid = pos(.5, .5, bump)
        for i in range(4):
            j = (i + 1) % 4; tri = [q[i], q[j], mid]
            p.face(tri, [uv(*corners[i]), uv(*corners[j]), uv(.5, .5)], [C(x) for x in tri], 0, [N(x) for x in tri])
    else: p.face(q, [uv(*c) for c in corners], [C(x) for x in q], 0, [N(x) for x in q])


def clump(m, part, c, radius, cell, heart, cards=7, flat=.75, tint=(1, 1, 1), shade=(.55, 1.), sway=.7, span=3, bump=.22, size=None):
    """A leafy mass: tented cards facing out all round an ellipsoid, the lowest ones omitted."""
    c = Vector(c); off = m.U(0, math.tau); size = size or min(2.0, radius * 1.75)
    for i in range(cards):
        z = 1 - (i + .5) / cards * 1.55; a = off + i * 2.39996; s = math.sqrt(max(0, 1 - z * z))
        d = Vector((math.cos(a) * s, math.sin(a) * s, z))
        at = c + Vector((d.x, d.y, d.z * flat)) * radius * .58
        n = (Vector((d.x, d.y, d.z * 1.1)) + Vector((m.U(-.3, .3), m.U(-.3, .3), m.U(-.2, .2)))).normalized()
        right = (UP.cross(n) if abs(n.z) < .95 else Vector((math.cos(off), math.sin(off), 0))).normalized(); up = n.cross(right)
        roll = m.U(-.5, .5); right, up = right * math.cos(roll) + up * math.sin(roll), up * math.cos(roll) - right * math.sin(roll)
        k = m.U(.88, 1.08)
        card(m, part, at, right, up, min(2, size * k), min(2, size * k * (max(.68, .45 + .5 * flat) if abs(n.z) < .7 else .95)), cell, heart, tint, shade, sway, bump * size, m.rng.random() < .5, span)


def bough(m, part, start, direction, length, width, cell, tint=(1, 1, 1), shade=(.55, .95), sway=(.2, .8), droop=.25, ridge=.16, heart=None, segs=2, squash=1.):
    """A conifer spray: a ridged, drooping strip of needles along a branch, textured from its root (u = 0) to its tip."""
    p = m.part(part, '*env_foliage'); cx, cy, cw, ch = CELLS[cell]
    d = Vector(direction).normalized(); side = d.cross(UP).normalized(); heart = heart or Vector((0, 0, start.z - length * .6))
    u_len, v_len = min(cw, length * PX), min(ch, width * PX / squash); v_mid = cy + ch / 2
    rows = []
    for i in range(segs + 1):
        t = i / segs; c = start + d * length * t - UP * droop * length * t * t
        rows.append((c - side * width / 2 - UP * ridge * width, c + UP * ridge * width * .6, c + side * width / 2 - UP * ridge * width, t))
    U = lambda t: (cx + cw - u_len + .02 + t * (u_len - .04)) / AW
    V = [(v_mid + s * (v_len / 2 - .02)) / AH for s in (-1, 0, 1)]
    col = lambda t, j: grey((shade[0] + (shade[1] - shade[0]) * t) * (1 if j == 1 else .9), sway[0] + (sway[1] - sway[0]) * t, tint)
    for a, b in zip(rows, rows[1:]):
        for j in range(2):
            pts = [a[j], a[j + 1], b[j + 1], b[j]]
            N = [((q - heart).normalized() * .7 + UP * .6).normalized() for q in pts]
            p.face(pts[::-1], [(U(a[3]), V[j]), (U(a[3]), V[j + 1]), (U(b[3]), V[j + 1]), (U(b[3]), V[j])][::-1],
                   [col(a[3], j), col(a[3], j + 1), col(b[3], j + 1), col(b[3], j)][::-1], 0, N[::-1])


# ================================================================ checks and export

def models(group=None):
    return [o for o in bpy.data.objects if o.type == 'EMPTY' and 'info' in o and (not group or json.loads(o['info'])['group'] == group)]


def unshared(me):
    """A copy with one vertex per face corner, in face order. Unity appends the copies it splits off shared vertices to the end of the mesh,
    and the game needs a trunk's vertices before its branches'."""
    f, n = [], 0
    for q in me.polygons: f.append(range(n, n + q.loop_total)); n += q.loop_total
    out = bpy.data.meshes.new('export'); out.from_pydata([me.vertices[l.vertex_index].co for l in me.loops], [], f)
    uv = out.uv_layers.new(name='UVMap'); col = out.color_attributes.new('Col', 'FLOAT_COLOR', 'CORNER')
    for i in range(n): uv.data[i].uv = me.uv_layers[0].data[i].uv; col.data[i].color = me.color_attributes[0].data[i].color
    for m in me.materials: out.materials.append(m)
    out.polygons.foreach_set('use_smooth', [False] * len(f)); out.update()
    return out


def export(*names):
    """One FBX per model (its parts as children), at the origin, plus the textures and a manifest of the numbers Unity needs."""
    import shutil
    os.makedirs(OUT + r'\Textures', exist_ok=True)
    for f in os.listdir(ROOT + r'\Textures'): shutil.copyfile(ROOT + '\\Textures\\' + f, OUT + '\\Textures\\' + f)
    for o in models():
        if names and o.name not in names: continue
        info = json.loads(o['info']); folder = OUT + '\\' + info['group']; os.makedirs(folder, exist_ok=True)
        kids = list(o.children); old = [c.name for c in kids]
        [x.select_set(False) for x in bpy.context.view_layer.objects]
        for c in kids: c.name = c['part'] + '~'; c.name = c['part']; c.parent = None; c.hide_set(False); c.select_set(True)
        bark = next((c for c in kids if c['part'] == 'Tree Bark'), None); shared = bark and bark.data
        if bark: bark.data = unshared(shared)
        bpy.context.view_layer.objects.active = kids[0]
        try:
            bpy.ops.export_scene.fbx(filepath=folder + '\\' + o.name + '_PS1.fbx', use_selection=True, object_types={'MESH'}, colors_type='LINEAR',
                                     apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='OFF', bake_space_transform=True, bake_anim=False)
        finally:
            if bark: tmp = bark.data; bark.data = shared; bpy.data.meshes.remove(tmp)
            for c, n in zip(kids, old): c.parent = o; c.name = n
    manifest()


def manifest():
    with open(ROOT + r'\environment_manifest.json', 'w') as f:
        json.dump({o.name: dict(json.loads(o['info']), parts={c['part']: [c.data.materials[i].name for i in sorted({f.material_index for f in c.data.polygons})] for c in o.children}) for o in models()}, f, indent=1)


def shot(path, names, view=(0, -1, .12), res=(1500, 620), pad=1.06, lens=70):
    """A framed preview of the named models."""
    s = bpy.context.scene; cam = bpy.data.objects.get('Preview Camera')
    if not cam: cam = bpy.data.objects.new('Preview Camera', bpy.data.cameras.new('Preview Camera')); s.collection.objects.link(cam)
    s.camera = cam; cam.data.lens = lens; cam.data.clip_end = 2000
    bpy.context.view_layer.update()
    pts = [c.matrix_world @ v.co for n in names for c in bpy.data.objects[n].children for v in c.data.vertices]
    for o in models(): 
        for c in o.children: c.hide_render = o.name not in names
    d = Vector(view).normalized(); q = d.to_track_quat('Z', 'Y'); inv = q.inverted()
    loc = [inv @ p for p in pts]; lo = [min(p[i] for p in loc) for i in range(3)]; hi = [max(p[i] for p in loc) for i in range(3)]
    tan = 18 / lens; asp = res[1] / res[0]; dist = max((hi[0] - lo[0]) / 2 / tan, (hi[1] - lo[1]) / 2 / (tan * asp)) * pad
    cam.rotation_mode = 'QUATERNION'; cam.rotation_quaternion = q
    cam.location = q @ Vector(((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, hi[2] * .6 + lo[2] * .4 + dist))
    s.render.resolution_x, s.render.resolution_y = res; s.render.resolution_percentage = 100; s.render.filepath = path
    s.eevee.taa_render_samples = 16
    bpy.ops.render.render(write_still=True)
