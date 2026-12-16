"""Part helpers for the Primal camp/building set. exec() this inside the live Blender (Blender MCP) before each modeling step.
It defines helpers only; every model is built part by part from separate calls.
One shared 128px point-filtered atlas (camp_tex.png) at D = 40 texels/m on every face of every piece, so the whole set
speaks one material language: bark logs, peeled poles, cut end grain, straw thatch, green fibre, cord lashings, stone, char.
Every face is UV'd at true size and placed inside a single tile (faces longer than a tile are cut first), so no face is
ever squashed, stretched or wrapped.
Blender is Z-up; the FBX export turns it into Unity's Y-up. Objects named <piece>_c<N> are the game's build components.
"""
import bpy, bmesh, math, random
from mathutils import Vector, Matrix
from pathlib import Path

ROOT = Path(r'D:\Vibecoded\OldGame\Modeling\Camp')
RES, D = 128, 40.0
BARK, POLE, STRAW, FIBER, END, CORD, STONE, CHAR, ASH = range(9)
RECT = [(0, 0, 32, 128), (32, 0, 32, 128), (64, 0, 32, 64), (96, 0, 32, 64),
        (64, 64, 32, 32), (96, 64, 32, 32), (64, 96, 32, 32), (96, 112, 32, 16), (96, 96, 32, 16)]


def tile_uv(t, u, v):
    """u, v in texels inside tile t, returned as 0..1 atlas UV."""
    x0, y0, w, h = RECT[t]
    return ((x0 + min(max(u, 0), w)) / RES, (y0 + min(max(v, 0), h)) / RES)


def fit(span, size, rnd):
    """A start offset (texels) so a face spanning `span` texels lies inside a tile `size` texels long."""
    return rnd.uniform(0, max(size - span, 0))


def cells(length, size):
    """How many pieces a run of `length` metres needs so each fits in 90% of a tile `size` texels long."""
    return max(1, math.ceil(length * D / (size * .9)))


def mat():
    m = bpy.data.materials.get('camp_mat')
    if m: return m
    m = bpy.data.materials.new('camp_mat'); m.use_nodes = True
    nt = m.node_tree; bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    tex = nt.nodes.new('ShaderNodeTexImage'); tex.image = bpy.data.images['camp_tex']; tex.interpolation = 'Closest'
    nt.links.new(tex.outputs[0], bsdf.inputs[0]); bsdf.inputs['Roughness'].default_value = 1
    return m


def obj(name, coll='Camp'):
    """The object for one component, created empty on first use."""
    o = bpy.data.objects.get(name)
    if o: return o
    c = bpy.data.collections.get(coll) or bpy.data.collections.new(coll)
    if c.name not in bpy.context.scene.collection.children: bpy.context.scene.collection.children.link(c)
    o = bpy.data.objects.new(name, bpy.data.meshes.new(name)); c.objects.link(o)
    o.data.materials.append(mat()); return o


class Add:
    """with Add(o) as (bm, uv): add faces; written back on exit, flat shaded."""
    def __init__(self, o): self.o = o
    def __enter__(self):
        self.bm = bmesh.new(); self.bm.from_mesh(self.o.data)
        self.uv = self.bm.loops.layers.uv.verify(); return self.bm, self.uv
    def __exit__(self, *a):
        for f in self.bm.faces: f.smooth = False
        self.bm.to_mesh(self.o.data); self.bm.free(); self.o.data.update()


def face(bm, uv, pts, uvs):
    f = bm.faces.new([bm.verts.new(p) for p in pts])
    for l, t in zip(f.loops, uvs): l[uv].uv = t
    return f


def finish(o):
    """Weld coincident vertices and point every face outward (Unity culls back faces)."""
    bm = bmesh.new(); bm.from_mesh(o.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(o.data); bm.free(); o.data.update()


def frame(a, b):
    """Orthonormal (x, y, z) with z along a->b."""
    z = (Vector(b) - Vector(a)).normalized()
    x = z.cross(Vector((0, 0, 1)) if abs(z.z) < .95 else Vector((1, 0, 0))).normalized()
    return x, z.cross(x), z


def log(o, a, b, r0, r1=None, sides=6, tile=BARK, caps=END, twist=0.0, wobble=0.0, seed=0, seg=.6):
    """A tapered n-sided log/pole from a to b; bark wraps around, end grain on the caps. seg: longest segment (metres);
    pass a large value for straight members that only need the cuts the texture tile forces."""
    rnd = random.Random(seed); r1 = r0 if r1 is None else r1
    a, b = Vector(a), Vector(b); x, y, z = frame(a, b); L = (b - a).length
    tw, th_ = RECT[tile][2], RECT[tile][3]
    segs = max(1, int(L / seg), cells(L, th_))
    rings = []
    for s in range(segs + 1):
        t = s / segs; c = a.lerp(b, t) + (x * rnd.uniform(-1, 1) + y * rnd.uniform(-1, 1)) * wobble * (0 < s < segs)
        r = r0 + (r1 - r0) * t
        rings.append([c + (x * math.cos(th) + y * math.sin(th)) * r * rnd.uniform(.93, 1.0)
                      for th in [twist + 2 * math.pi * k / sides for k in range(sides)]])
    with Add(o) as (bm, uv):
        for s in range(segs):
            sv = L * D / segs; v0 = fit(sv, th_, rnd)
            for k in range(sides):
                k2 = (k + 1) % sides
                p = [rings[s][k], rings[s][k2], rings[s + 1][k2], rings[s + 1][k]]
                ub, ut = (p[1] - p[0]).length * D, (p[2] - p[3]).length * D; u0 = fit(max(ub, ut), tw, rnd)
                face(bm, uv, p, [tile_uv(tile, u0, v0), tile_uv(tile, u0 + ub, v0), tile_uv(tile, u0 + ut, v0 + sv), tile_uv(tile, u0, v0 + sv)])
        if caps is not None:
            cw = RECT[caps][2] / 2
            for ring, flip in ((rings[0], True), (rings[-1], False)):
                pts = list(reversed(ring)) if flip else ring; mid = sum(ring, Vector()) / sides
                # rings centred in the tile at true size: a thin stake shows a little heartwood, a big log more rings
                face(bm, uv, pts, [tile_uv(caps, cw + (p - mid).dot(x) * D, cw + (p - mid).dot(y) * D) for p in pts])


def lash(o, at, axis, r, width=.06, turns=2, sides=6):
    """A cord binding around a member: a few raised bands of the cord tile."""
    at, ax = Vector(at), Vector(axis).normalized()
    for i in range(turns):
        c = at + ax * (i - (turns - 1) / 2) * width * .9
        log(o, c - ax * width * .4, c + ax * width * .4, r * 1.12, sides=sides, tile=CORD, caps=None, seed=i)


def planar(t, pts, n, rnd):
    """UVs for one flat face at D texels/m, at a random spot that keeps the whole face inside tile t."""
    u = n.cross(Vector((0, 0, 1)) if abs(n.z) < .9 else Vector((1, 0, 0))).normalized(); w = n.cross(u)
    us = [p.dot(u) * D for p in pts]; ws = [p.dot(w) * D for p in pts]
    ou = fit(max(us) - min(us), RECT[t][2], rnd) - min(us); ow = fit(max(ws) - min(ws), RECT[t][3], rnd) - min(ws)
    return [tile_uv(t, a + ou, b + ow) for a, b in zip(us, ws)]


def stone(o, c, size, seed=0, flat_bottom=True, subdiv=1, tile=STONE):
    """A rough lumpy stone (or a straw heap with tile=STRAW): a jittered, squashed icosphere."""
    rnd = random.Random(seed); bm2 = bmesh.new(); bmesh.ops.create_icosphere(bm2, subdivisions=subdiv, radius=.5)
    for v in bm2.verts:
        v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2])) * rnd.uniform(.85, 1.12)
        if flat_bottom and v.co.z < -size[2] * .3: v.co.z = -size[2] * .3
    rot = Matrix.Rotation(rnd.uniform(0, 6.28), 3, 'Z')
    with Add(o) as (bm, uv):
        for f in bm2.faces:
            pts = [Vector(c) + rot @ v.co for v in f.verts]
            n = (pts[1] - pts[0]).cross(pts[2] - pts[0]).normalized()
            face(bm, uv, pts, planar(tile, pts, n, rnd))
    bm2.free()


def slab(o, c, size, rot=(0, 0, 0), side=POLE, ends=END, grain='x'):
    """A box (split board, hewn slab). Grain runs along local `grain`; faces across the grain get the end tile.
    Each axis is cut into the same number of cells on every face (no T-junctions), each cell small enough for one tile."""
    R = (Matrix.Rotation(math.radians(rot[2]), 3, 'Z') @ Matrix.Rotation(math.radians(rot[1]), 3, 'Y') @ Matrix.Rotation(math.radians(rot[0]), 3, 'X'))
    c = Vector(c); gi = 'xyz'.index(grain); rnd = random.Random(int(c.x * 97 + c.y * 31 + c.z * 7))
    n = [cells(size[i], 32 if i != gi else min(RECT[side][3], 64)) for i in range(3)]
    P = lambda q: c + R @ Vector((q[0] * size[0], q[1] * size[1], q[2] * size[2]))
    with Add(o) as (bm, uv):
        for ni in range(3):
            for sgn in (-1, 1):
                a1, a2 = [i for i in range(3) if i != ni]
                t = ends if ni == gi else side
                va = gi if ni != gi else a2; ua = a1 if va == a2 else a2
                for i in range(n[a1]):
                    for j in range(n[a2]):
                        qs = []
                        # wound to face outward (Unity culls back faces): x cross z points along -y, the other pairs along +ni
                        for di, dj in ((0, 0), (1, 0), (1, 1), (0, 1))[::1 if (sgn > 0) != (ni == 1) else -1]:
                            q = [0, 0, 0]; q[ni] = sgn * .5; q[a1] = -.5 + (i + di) / n[a1]; q[a2] = -.5 + (j + dj) / n[a2]; qs.append(q)
                        su, sv = size[ua] / n[ua] * D, size[va] / n[va] * D
                        u0, v0 = fit(su, RECT[t][2], rnd), fit(sv, RECT[t][3], rnd)
                        lo = (min(q[ua] for q in qs), min(q[va] for q in qs))
                        face(bm, uv, [P(q) for q in qs], [tile_uv(t, u0 + (q[ua] - lo[0]) * size[ua] * D, v0 + (q[va] - lo[1]) * size[va] * D) for q in qs])


def tuft(o, base, tip, width, depth=.03, tile=STRAW, seed=0, flare=1.4, roll=None):
    """A flat straw/fibre tuft: a tapered blade from base to tip, two-sided by thickness (a thin wedge).
    roll turns the blade about its own length (radians); None = random, so loose tufts don't all face one way.
    Pass roll=0 for tufts that must lie flat on a surface (roof courses)."""
    rnd = random.Random(seed); base, tip = Vector(base), Vector(tip); x, y, z = frame(base, tip)
    a = rnd.uniform(0, math.pi) if roll is None else roll
    x, y = x * math.cos(a) + y * math.sin(a), y * math.cos(a) - x * math.sin(a)
    L = (tip - base).length; w0, w1 = width / 2, width / 2 * flare
    tipw = [tip + x * w1 * rnd.uniform(.3, .9), tip - x * w1 * rnd.uniform(.3, .9)]
    b0 = [base - x * w0 - y * depth / 2, base + x * w0 - y * depth / 2, base + x * w0 + y * depth / 2, base - x * w0 + y * depth / 2]
    t0 = [tipw[1] - y * depth / 4, tipw[0] - y * depth / 4, tipw[0] + y * depth / 4, tipw[1] + y * depth / 4]
    with Add(o) as (bm, uv):
        for i in range(4):
            j = (i + 1) % 4; p = [b0[i], b0[j], t0[j], t0[i]]
            ub, ut = (p[1] - p[0]).length * D, (p[2] - p[3]).length * D; vl = L * D
            u0, v0 = fit(max(ub, ut), RECT[tile][2], rnd), fit(vl, RECT[tile][3], rnd)
            face(bm, uv, p, [tile_uv(tile, u0, v0), tile_uv(tile, u0 + ub, v0), tile_uv(tile, u0 + ut, v0 + vl), tile_uv(tile, u0, v0 + vl)])
        rb = list(reversed(b0)); nb = (rb[1] - rb[0]).cross(rb[2] - rb[0]).normalized()
        face(bm, uv, rb, planar(tile, rb, nb, rnd))
