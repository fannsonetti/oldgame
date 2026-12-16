"""Helpers for Primal's woodland vegetation (ferns, mushrooms, wildflowers). exec() inside the live Blender (Blender MCP).
One 128px point-filtered atlas (vegetation_tex.png), sixteen 32px tiles, one material. Models stand on z = 0 with the
origin at the ground point; Blender is Z-up. Mushrooms keep two-sided caps; the 2026-12-09 plants use single faces with
up-bent normals (see "redesign pass" below).
"""
import bpy, bmesh, math, random
import numpy as np
from mathutils import Vector, Matrix, noise

ROOT = r'D:\Vibecoded\OldGame\Modeling\Vegetation'
OUT = r'D:\Vibecoded\OldGame\Assets\Primal\Resources\Vegetation'
# Column 0 holds all four greens: MSAA samples past the edge of a sub-pixel leaf, and must still land on green.
(LEAF, CAP_BROWN, GILL, PET_WHITE,
 FLEAF, CAP_PALE, PORE, PET_YELLOW,
 RACHIS, CAP_RED, STEM_CREAM, PET_PURPLE,
 FSTEM, CAP_HONEY, STEM_TAN, PET_BLUE) = range(16)
UP = Vector((0, 0, 1))


# ---------------------------------------------------------------- atlas

def paint_atlas():
    rs = np.random.RandomState(7)
    atlas = np.zeros((128, 128, 3))
    yy, xx = np.mgrid[0:32, 0:32] + .5
    rad = np.hypot(xx - 16, yy - 16) / 16          # 0 centre .. 1 rim, for caps (mapped top-down)
    ang = np.arctan2(yy - 16, xx - 16)

    def tile(t, base, var=.10, blot=.08):
        a = np.array(base, float) * (1 + rs.uniform(-var, var, (32, 32, 1)))
        a *= 1 + np.kron(rs.uniform(-blot, blot, (8, 8)), np.ones((4, 4)))[..., None]
        return a

    def put(t, a):
        r, c = t // 4, t % 4
        atlas[r * 32:r * 32 + 32, c * 32:c * 32 + 32] = np.clip(a, 0, 255)

    # leaves: u = along the blade, v = across; pale midrib on the centre line, side veins
    for t, col in ((LEAF, (76, 104, 46)), (FLEAF, (70, 98, 50))):
        a = tile(t, col)
        a[((xx.astype(int) + np.abs(yy - 16).astype(int)) % 6) == 0] *= .88
        a[15:17] *= 1.2
        put(t, a)
    for t, col in ((RACHIS, (101, 96, 48)), (FSTEM, (92, 112, 52))):
        a = tile(t, col, .08, .05); a[:, ::5] *= .85; put(t, a)
    # caps: darker crown, paler margin
    for t, mid, rim in ((CAP_BROWN, (88, 54, 30), (150, 104, 62)), (CAP_PALE, (196, 180, 146), (224, 214, 188)),
                        (CAP_RED, (132, 46, 32), (166, 74, 44)), (CAP_HONEY, (126, 82, 34), (188, 142, 66))):
        k = np.clip(rad, 0, 1)[..., None]
        a = tile(t, (1, 1, 1), .07, .07) * (np.array(mid) * (1 - k) + np.array(rim) * k)
        if t == CAP_RED:
            for _ in range(26):                     # pale veil flecks
                x, y = rs.randint(2, 29, 2); a[y:y + rs.randint(1, 3), x:x + rs.randint(1, 3)] = (206, 192, 158)
        if t == CAP_HONEY:
            a[(rad < .45) & (rs.rand(32, 32) < .3)] *= .65
        put(t, a)
    a = tile(GILL, (192, 170, 132), .05, .04); a[(np.floor(ang * 40 / (2 * math.pi)) % 2 == 0)] *= .76; put(GILL, a)
    a = tile(PORE, (184, 160, 96), .12, .05); a[rs.rand(32, 32) < .18] *= .75; put(PORE, a)
    for t, col in ((STEM_CREAM, (206, 195, 164)), (STEM_TAN, (164, 134, 94))):
        a = tile(t, col, .06, .05); a *= 1 + rs.uniform(-.12, .08, (1, 32, 1)); a[:6] *= .78; put(t, a)
    # petals: u = base..tip
    for t, base, tip in ((PET_WHITE, (190, 190, 160), (222, 219, 204)), (PET_YELLOW, (176, 126, 28), (214, 176, 56)),
                         (PET_PURPLE, (104, 62, 112), (146, 98, 152)), (PET_BLUE, (82, 92, 142), (122, 138, 184))):
        k = (xx / 32)[..., None]
        a = tile(t, (1, 1, 1), .06, .04) * (np.array(base) * (1 - k) + np.array(tip) * k)
        a[(yy.astype(int) % 7) == 3] *= .90
        put(t, a)

    img = bpy.data.images.get('vegetation_tex') or bpy.data.images.new('vegetation_tex', 128, 128, alpha=True)
    rgba = np.ones((128, 128, 4), np.float32); rgba[..., :3] = atlas / 255
    img.pixels.foreach_set(rgba.ravel())
    img.filepath_raw = ROOT + r'\vegetation_tex.png'; img.file_format = 'PNG'; img.save()
    return img


def mat():
    m = bpy.data.materials.get('vegetation_mat')
    if m: return m
    m = bpy.data.materials.new('vegetation_mat'); m.use_nodes = True
    nt = m.node_tree; bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    tex = nt.nodes.new('ShaderNodeTexImage'); tex.image = bpy.data.images['vegetation_tex']; tex.interpolation = 'Closest'
    nt.links.new(tex.outputs[0], bsdf.inputs['Base Color']); bsdf.inputs['Roughness'].default_value = 1
    return m


def tuv(t, u, v):
    """u, v in 0..1 inside tile t (half-texel inset)."""
    u = min(max(u, 0), 1); v = min(max(v, 0), 1)
    return ((t % 4 * 32 + .5 + u * 31) / 128, (t // 4 * 32 + .5 + v * 31) / 128)


# ---------------------------------------------------------------- geometry

class Model:
    """with Model(name, location) as m: build; the object is replaced on re-run so a part can be tuned and rebuilt."""
    def __init__(self, name, at=(0, 0, 0)): self.name, self.at = name, at
    def __enter__(self):
        self.bm = bmesh.new(); self.uv = self.bm.loops.layers.uv.verify(); return self
    def __exit__(self, kind, *a):
        if kind: self.bm.free(); return
        old = bpy.data.objects.get(self.name)
        if old: bpy.data.meshes.remove(old.data)
        me = bpy.data.meshes.new(self.name); self.bm.to_mesh(me); self.bm.free()
        me.materials.append(mat())
        o = bpy.data.objects.new(self.name, me); o.location = self.at; bpy.context.scene.collection.objects.link(o)
        me.calc_loop_triangles()
        zs = [v.co for v in me.vertices]
        print(self.name, 'tris', len(me.loop_triangles), 'size',
              [round(max(v[i] for v in zs) - min(v[i] for v in zs), 3) for i in range(3)], 'zmin', round(min(v.z for v in zs), 3))

    def face(self, pts, uvs):
        f = self.bm.faces.new([self.bm.verts.new(p) for p in pts])
        for l, t in zip(f.loops, uvs): l[self.uv].uv = t

    def sheet(self, pts, uvs, gap=.0006):
        """A thin two-sided polygon (leaf, petal)."""
        n = Vector()
        for i in range(1, len(pts) - 1): n += (pts[i] - pts[0]).cross(pts[i + 1] - pts[0])
        n.normalize()
        self.face(pts, uvs); self.face([p - n * gap for p in reversed(pts)], list(reversed(uvs)))

    def blade(self, base, direction, side, length, width, tile, widest=.4, lift=0.0, round_tip=False):
        """A pointed (or round-ended) leaf/petal from base along direction; `lift` raises the tip along the blade normal."""
        d = direction.normalized(); s = (side - d * side.dot(d)).normalized(); n = s.cross(d).normalized()
        if n.z < 0: s, n = -s, -n
        P = lambda a, b, h=0.0: base + d * (a * length) + s * (b * width / 2) + n * (h * length)
        U = lambda a, b: tuv(tile, a, .5 + b / 2)
        if round_tip:
            spec = [(0, 0, 0), (widest, -1, lift * .4), (.85, -.85, lift * .8), (1, 0, lift), (.85, .85, lift * .8), (widest, 1, lift * .4)]
        else:
            spec = [(0, 0, 0), (widest, -1, lift * .4), (1, 0, lift), (widest, 1, lift * .4)]
        self.sheet([P(*q) for q in spec], [U(q[0], q[1]) for q in spec])

    def tube(self, path, radii, sides, tile, cap_end=True):
        """A tapered tube through the path points (stems)."""
        rings, x = [], None
        for i, p in enumerate(path):
            d = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
            x = d.orthogonal().normalized() if x is None else (x - d * x.dot(d)).normalized()
            y = d.cross(x)
            rings.append([p + (x * math.cos(a) + y * math.sin(a)) * radii[i] for a in (math.tau * k / sides for k in range(sides))])
        for i in range(len(path) - 1):
            v0, v1 = i / (len(path) - 1), (i + 1) / (len(path) - 1)
            for k in range(sides):
                j = (k + 1) % sides
                self.face([rings[i][k], rings[i][j], rings[i + 1][j], rings[i + 1][k]],
                          [uvf(tile)(k / sides, v0), uvf(tile)((k + 1) / sides, v0), uvf(tile)((k + 1) / sides, v1), uvf(tile)(k / sides, v1)])
        if cap_end:
            self.face(rings[-1], [uvf(tile)(.5 + .3 * math.cos(math.tau * k / sides), .5 + .3 * math.sin(math.tau * k / sides)) for k in range(sides)])


def bend(base, azimuth, length, rise, droop, segs, curl=0.0):
    """Points along an arc: starts `rise` degrees above the ground and turns down by `droop` degrees over its length."""
    pts, p = [Vector(base)], Vector(base)
    for i in range(segs):
        t = (i + .5) / segs
        el = math.radians(rise - droop * t ** 1.4); az = math.radians(azimuth + curl * t)
        p = p + Vector((math.cos(el) * math.cos(az), math.cos(el) * math.sin(az), math.sin(el))) * (length / segs)
        pts.append(p)
    return pts


def along(path, t):
    """(point, tangent) at fraction t of a polyline."""
    f = min(max(t, 0), .9999) * (len(path) - 1); i = int(f)
    return path[i].lerp(path[i + 1], f - i), (path[i + 1] - path[i]).normalized()


# ---------------------------------------------------------------- ferns

def frond(m, azimuth, length, rise, droop, curl=0.0, pairs=13, leaf=.17, roll=0.0, base_r=.025, seed=0):
    """One frond: thin rachis, opposite leaflets shrinking toward the tip."""
    rnd = random.Random(seed)
    a = math.radians(azimuth)
    base = Vector((math.cos(a) * base_r, math.sin(a) * base_r, -.01))
    path = bend(base, azimuth, length, rise, droop, 9, curl)
    m.tube(path, [.0075 * length / .7 * (1 - .8 * i / 9) for i in range(10)], 3, RACHIS)
    for i in range(pairs):
        t = .17 + .79 * i / pairs
        p, d = along(path, t)
        side = d.cross(UP).normalized()
        side = Matrix.Rotation(math.radians(roll), 3, d) @ side
        nrm = side.cross(d).normalized()
        grow = min(1, .65 + i * .16)                                    # the lowest pairs are a little shorter
        size = length * leaf * grow * (1 - ((t - .17) / .83) ** 1.7 * .84)
        for sgn in (-1, 1):
            out = side * sgn + d * (.32 + .35 * t) + nrm * rnd.uniform(.02, .2)
            out.z -= rnd.uniform(.02, .16)
            m.blade(p, out, d, size * rnd.uniform(.9, 1.08), size * .34, LEAF, widest=.34, lift=-.07)
    p, d = along(path, .955)
    m.blade(p, d, d.cross(UP), length * .075, length * .028, LEAF, widest=.4)


# ---------------------------------------------------------------- mushrooms

CAPS = {  # (radius fraction, height fraction) from the rim up to the crown
    'round': [(1, 0), (.99, .26), (.84, .64), (.52, .9), (0, 1)],
    'flat': [(1, 0), (.93, .34), (.66, .66), (.3, .82), (0, .8)],
    'umbo': [(1, 0), (.82, .3), (.52, .52), (.22, .76), (0, 1)],
    'dome': [(1, 0), (.94, .4), (.74, .74), (.42, .94), (0, 1)],
}


def mushroom(m, base, height, stem_r, cap_r, cap_h, cap, under=GILL, stem=STEM_CREAM, shape='round',
             lean=(0, 0), tilt=8, bulb=1.25, sides=9, seed=0):
    """Stem plus an irregular cap with its underside. `lean` shifts the stem top (metres)."""
    rnd = random.Random(seed)
    base = Vector(base) - Vector((0, 0, .006))
    top = base + Vector((lean[0], lean[1], height + .006))
    mid = base.lerp(top, .5) - Vector((lean[0], lean[1], 0)) * .18
    low = base.lerp(top, .16) - Vector((lean[0], lean[1], 0)) * .05
    m.tube([base, low, mid, top], [stem_r * bulb * .95, stem_r * bulb, stem_r * .92, stem_r * .82], 7 if sides > 7 else 5, stem, cap_end=False)
    axis = Vector((lean[0] * 1.6 + math.radians(rnd.uniform(-tilt, tilt)) * height, lean[1] * 1.6 + math.radians(rnd.uniform(-tilt, tilt)) * height, height)).normalized()
    R = UP.rotation_difference(axis).to_matrix()
    p1, p2 = rnd.uniform(0, 6.3), rnd.uniform(0, 6.3)
    wob = [1 + .07 * math.sin(2 * a + p1) + .04 * math.sin(3 * a + p2) + rnd.uniform(-.025, .025) for a in (math.tau * k / sides for k in range(sides))]
    rim_z = [cap_h * (.09 * math.sin(2 * a + p2) + rnd.uniform(-.04, .04)) for a in (math.tau * k / sides for k in range(sides))]
    off = Vector((rnd.uniform(-.07, .07) * cap_r, rnd.uniform(-.07, .07) * cap_r, 0))     # crown slightly off centre
    rim_drop = cap_h * .42                                                                  # cap sits down over the stem top
    centre = top - axis * rim_drop

    def pt(k, r, z, slide=1):
        a = math.tau * k / sides
        v = Vector((math.cos(a) * r * cap_r * wob[k % sides], math.sin(a) * r * cap_r * wob[k % sides],
                    z * cap_h + rim_z[k % sides] * r * r)) + off * (1 - r) * slide
        return centre + R @ v

    def top_uv(k, r):
        a = math.tau * k / sides
        return tuv(cap, .5 + .5 * r * math.cos(a), .5 + .5 * r * math.sin(a))

    prof = CAPS[shape]
    for (r0, z0), (r1, z1) in zip(prof, prof[1:]):
        for k in range(sides):
            if r1 == 0:
                m.face([pt(k, r0, z0), pt(k + 1, r0, z0), pt(0, 0, z1)], [top_uv(k, r0), top_uv(k + 1, r0), top_uv(0, 0)])
            else:
                m.face([pt(k, r0, z0), pt(k + 1, r0, z0), pt(k + 1, r1, z1), pt(k, r1, z1)],
                       [top_uv(k, r0), top_uv(k + 1, r0), top_uv(k + 1, r1), top_uv(k, r1)])
    inner = min(.8, stem_r * .65 / cap_r)    # inside the stem, so no see-through gap
    for k in range(sides):                                                                 # underside, facing down
        def uv(j, r):
            a = math.tau * j / sides
            return tuv(under, .5 + .5 * r * math.cos(a), .5 + .5 * r * math.sin(a))
        m.face([pt(k + 1, 1, 0), pt(k, 1, 0), pt(k, inner, .3, 0), pt(k + 1, inner, .3, 0)], [uv(k + 1, 1), uv(k, 1), uv(k, inner), uv(k + 1, inner)])


# ---------------------------------------------------------------- wildflowers

def stem_path(base, height, lean, segs=4):
    """A gently curved flower stem from base, ending `lean` metres off to the side."""
    base = Vector(base) - Vector((0, 0, .008)); lx, ly = lean
    return [base + Vector((lx * t ** 1.8, ly * t ** 1.8, (height + .008) * t)) for t in (i / segs for i in range(segs + 1))]


def leaves(m, path, spots, length, width, rnd, lift=.1, rise=.5):
    for i, t in enumerate(spots):
        p, d = along(path, t)
        a = i * 2.4 + rnd.uniform(-.4, .4)
        out = Vector((math.cos(a), math.sin(a), rise + rnd.uniform(-.2, .2)))
        m.blade(p, out, out.cross(UP), length * rnd.uniform(.8, 1.15), width, FLEAF, widest=.45, lift=lift)


def rosette(m, base, count, length, width, rnd):
    """Low leaves at the foot of the stem."""
    for i in range(count):
        a = math.tau * i / count + rnd.uniform(-.4, .4)
        out = Vector((math.cos(a), math.sin(a), rnd.uniform(.25, .65)))
        m.blade(Vector(base) + Vector((0, 0, .003)), out, out.cross(UP), length * rnd.uniform(.75, 1.15), width, FLEAF, widest=.62, lift=-.12)


def corolla(m, centre, axis, petals, length, width, cup, tile, rnd, round_tip=True, inner=.15):
    """A ring of petals about `axis`; `cup` raises them toward the axis (0 flat, 1 steep)."""
    axis = axis.normalized(); x = axis.orthogonal().normalized(); y = axis.cross(x); spin = rnd.uniform(0, 6.3)
    for k in range(petals):
        a = spin + math.tau * k / petals + rnd.uniform(-.08, .08)
        out = x * math.cos(a) + y * math.sin(a)
        d = out + axis * (cup + rnd.uniform(-.08, .08))
        base = centre + out * (length * inner) + axis * (.0007 * (k % 2))          # alternate petals overlap
        side = axis.cross(out)
        s = side.normalized(); dn = d.normalized(); n = dn.cross(s).normalized()
        if n.dot(axis) < 0: n = -n
        L = length * rnd.uniform(.9, 1.08)
        P = lambda u, v, h: base + dn * (u * L) + s * (v * width / 2) + n * (h * L)
        spec = [(0, -.25, 0), (.55, -1, .02), (.9, -.78, .09), (1.0, 0, .08), (.9, .78, .09), (.55, 1, .02), (0, .25, 0)] if round_tip else \
               [(0, -.3, 0), (.5, -1, .03), (1, 0, .08), (.5, 1, .03), (0, .3, 0)]
        pts = [P(*q) for q in spec]
        if (pts[1] - pts[0]).cross(pts[2] - pts[0]).dot(n) < 0: pts.reverse(); spec = spec[::-1]
        m.sheet(pts, [tuv(tile, q[0], .5 + q[1] / 2) for q in spec])


def daisy(m, base=(0, 0, 0), height=.34, lean=(.02, .01), head=.026, seed=0):
    """White: many narrow rounded rays around a yellow button; spoon leaves."""
    rnd = random.Random(seed); path = stem_path(base, height, lean)
    m.tube(path, [.0034, .003, .0027, .0025, .0025], 3, FSTEM)
    rosette(m, base, 5, .065, .018, rnd)
    leaves(m, path, (.3, .55), .038, .009, rnd)
    p, d = along(path, 1)
    face = (d + Vector((rnd.uniform(-.35, .35), rnd.uniform(-.35, .35), .4))).normalized()
    top = path[-1] + face * .004
    corolla(m, top, face, 15, head * .95, head * .3, .08, PET_WHITE, rnd, inner=.22)
    mushroom_disc(m, top, face, head * .34, head * .2, PET_YELLOW)


def mushroom_disc(m, centre, axis, r, h, tile, sides=7):
    """A little domed button (flower centre)."""
    x = axis.orthogonal().normalized(); y = axis.cross(x)
    ring = [centre + (x * math.cos(a) + y * math.sin(a)) * r for a in (math.tau * k / sides for k in range(sides))]
    for k in range(sides):
        m.face([ring[k], ring[(k + 1) % sides], centre + axis * h], [tuv(tile, .1, .2), tuv(tile, .1, .8), tuv(tile, .45, .5)])


def buttercup(m, base=(0, 0, 0), height=.26, lean=(.015, -.01), head=.019, blooms=3, seed=0):
    """Yellow: branched wiry stem, cupped five-petal flowers, deeply lobed leaves."""
    rnd = random.Random(seed); path = stem_path(base, height, lean)
    m.tube(path, [.003, .0027, .0024, .0022, .002], 3, FSTEM)
    for i in range(4):                                                        # three-lobed basal leaves on short stalks
        a = math.tau * i / 4 + rnd.uniform(-.5, .5)
        tip = Vector(base) + Vector((math.cos(a) * .035, math.sin(a) * .035, rnd.uniform(.035, .065)))
        m.tube([Vector(base), tip], [.0016, .0012], 3, FSTEM, cap_end=False)
        for turn in (-.75, 0, .75):
            out = Vector((math.cos(a + turn), math.sin(a + turn), .12))
            m.blade(tip, out, out.cross(UP), .032, .017, FLEAF, widest=.65, lift=.05)
    leaves(m, path, (.45,), .035, .007, rnd)
    ends = [(path[-1], along(path, 1)[1])]
    for i in range(blooms - 1):
        p, d = along(path, .55 + .15 * i)
        a = rnd.uniform(0, 6.3) + i * math.pi
        end = p + Vector((math.cos(a) * .04, math.sin(a) * .04, height * rnd.uniform(.2, .3)))
        m.tube([p, p.lerp(end, .5) + Vector((math.cos(a) * .012, math.sin(a) * .012, 0)), end], [.002, .0017, .0015], 3, FSTEM)
        ends.append((end, UP.copy()))
    for end, d in ends:
        face = (d + Vector((rnd.uniform(-.4, .4), rnd.uniform(-.4, .4), .5))).normalized()
        corolla(m, end, face, 5, head, head * 1.05, .5, PET_YELLOW, rnd, inner=.05)
        mushroom_disc(m, end + face * .002, face, head * .22, head * .2, CAP_HONEY, 5)


def bell(m, top, axis, length, r, tile, rnd, sides=6, flare=1.15):
    """A hanging bell from `top` toward `axis`, both walls, with a lobed mouth."""
    axis = axis.normalized(); x = axis.orthogonal().normalized(); y = axis.cross(x); spin = rnd.uniform(0, 6.3)
    ring = lambda u, rr: [top + axis * (u * length) + (x * math.cos(spin + math.tau * k / sides) + y * math.sin(spin + math.tau * k / sides)) * rr for k in range(sides)]
    r0, r1, r2 = ring(.08, r * .35), ring(.4, r * .85), ring(.82, r)
    tips = [top + axis * length + (x * math.cos(spin + math.tau * (k + .5) / sides) + y * math.sin(spin + math.tau * (k + .5) / sides)) * r * flare for k in range(sides)]
    for k in range(sides):
        j = (k + 1) % sides
        for a, b, u0, u1 in ((r0, r1, .1, .45), (r1, r2, .45, .8)):
            pts = [a[k], a[j], b[j], b[k]]
            uvs = [tuv(tile, u0, k / sides), tuv(tile, u0, (k + 1) / sides), tuv(tile, u1, (k + 1) / sides), tuv(tile, u1, k / sides)]
            m.sheet(pts, uvs, .0004)
        m.sheet([r2[k], r2[j], tips[k]], [tuv(tile, .8, k / sides), tuv(tile, .8, (k + 1) / sides), tuv(tile, 1, (k + .5) / sides)], .0004)
    m.tube([top, top + axis * length * .1], [r * .3, r * .38], 4, FSTEM, cap_end=False)


def foxglove(m, base=(0, 0, 0), height=.55, lean=(.025, .01), bells=11, seed=0):
    """Purple: a tall spike of hanging bells, buds at the tip, broad soft leaves."""
    rnd = random.Random(seed); path = stem_path(base, height, lean, 6)
    m.tube(path, [.006, .0054, .0048, .004, .0033, .0026, .0015], 4, FSTEM)
    rosette(m, base, 6, .13, .048, rnd)
    leaves(m, path, (.2, .32), .075, .027, rnd, lift=-.12, rise=.35)
    face = rnd.uniform(0, 6.3)                                               # foxglove bells favour one side
    for i in range(bells):
        t = .48 + .45 * i / bells
        p, d = along(path, t)
        a = face + rnd.uniform(-1.5, 1.5)
        out = Vector((math.cos(a), math.sin(a), 0))
        size = 1 - .55 * i / bells
        top = p + out * .012 * size + Vector((0, 0, .004))
        m.tube([p, top], [.0014, .0011], 3, FSTEM, cap_end=False)
        bell(m, top, out * .75 - UP * (1 - .25 * i / bells), .038 * size, .012 * size, PET_PURPLE, rnd)
    for i in range(5):                                                       # closed buds
        p, d = along(path, .93 + .016 * i)
        a = i * 2.4
        m.blade(p, Vector((math.cos(a) * .5, math.sin(a) * .5, .8)), d.cross(Vector((math.cos(a), math.sin(a), 0))), .016, .008, PET_PURPLE if i < 3 else FLEAF)


def harebell(m, base=(0, 0, 0), height=.27, lean=(.045, 0), bells=3, seed=0):
    """Blue: a hair-thin arching stem, nodding bells, narrow leaves."""
    rnd = random.Random(seed); path = stem_path(base, height, lean, 5)
    m.tube(path, [.0026, .0023, .0021, .0019, .0017, .0015], 3, FSTEM)
    rosette(m, base, 5, .038, .016, rnd)
    leaves(m, path, (.2, .34, .48, .62), .05, .0055, rnd, lift=-.1, rise=.7)
    az = math.atan2(lean[1], lean[0])
    for i in range(bells):
        p, d = along(path, 1 if i == 0 else .72 + .13 * (i - 1))
        a = az + (0 if i == 0 else rnd.uniform(-2.2, 2.2))
        out = Vector((math.cos(a), math.sin(a), 0))
        knee = p + out * .018 + Vector((0, 0, .018))
        end = knee + out * .014 - Vector((0, 0, .005))
        m.tube([p, knee, end], [.0013, .0011, .001], 3, FSTEM, cap_end=False)
        bell(m, end, out * .3 - UP, .028 if i == 0 else .024, .012 if i == 0 else .01, PET_BLUE, rnd, sides=5, flare=1.35)


def cluster(m, fn, spots, seed=0, **kw):
    """A natural clump: spots = [(x, y, height)]; each plant leans away from the clump's middle."""
    rnd = random.Random(seed)
    for i, (x, y, h) in enumerate(spots):
        fn(m, base=(x, y, 0), height=h, lean=(x * .3 + rnd.uniform(-.025, .025), y * .3 + rnd.uniform(-.025, .025)), seed=seed * 31 + i, **kw)


def export(*names):
    """One FBX per object, at the origin, to the game's Resources folder (+ the shared atlas)."""
    import os, shutil
    os.makedirs(OUT, exist_ok=True)
    shutil.copyfile(ROOT + r'\vegetation_tex.png', OUT + r'\vegetation_tex.png')
    for name in names:
        o = bpy.data.objects[name]; keep = o.location.copy(); o.location = (0, 0, 0)
        bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o
        try:
            bpy.ops.export_scene.fbx(filepath=OUT + '\\' + name + '_PS1.fbx', use_selection=True, object_types={'MESH'},
                                     apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE', bake_space_transform=True, bake_anim=False)
        finally:
            o.location = keep


# ---------------------------------------------------------------- waterside plants (river environment pass, 2026-12-04)

def strap(m, path, width, tile, taper=1.0):
    n = len(path) - 1
    for i in range(n):
        p0, p1 = path[i], path[i + 1]; d = (p1 - p0).normalized()
        s = d.cross(UP); s = s.normalized() if s.length > 1e-4 else Vector((1, 0, 0))
        w0 = width * (1 - taper * (i / n) ** 1.6) / 2; w1 = width * (1 - taper * ((i + 1) / n) ** 1.6) / 2
        u0, u1 = i / n, (i + 1) / n
        if i == n - 1:
            m.sheet([p0 - s * w0, p1, p0 + s * w0], [tuv(tile, u0, 0), tuv(tile, 1, .5), tuv(tile, u0, 1)])
        else:
            m.sheet([p0 - s * w0, p1 - s * w1, p1 + s * w1, p0 + s * w0], [tuv(tile, u0, 0), tuv(tile, u1, 0), tuv(tile, u1, 1), tuv(tile, u0, 1)])

def cattail(m, base, heads, leaves_n, height, rnd):
    for i in range(leaves_n):
        az = rnd.uniform(0, 360); L = height * rnd.uniform(.6, 1.0)
        b = Vector(base) + Vector((rnd.uniform(-.06, .06), rnd.uniform(-.06, .06), -.01))
        strap(m, bend(b, az, L, rnd.uniform(74, 85), rnd.uniform(20, 60), 5), rnd.uniform(.03, .042), LEAF)
    for i in range(heads):
        b = Vector(base) + Vector((rnd.uniform(-.05, .05), rnd.uniform(-.05, .05), -.01))
        H = height * rnd.uniform(.85, 1.08); lean = Vector((rnd.uniform(-.06, .06), rnd.uniform(-.06, .06), 0))
        path = [b + lean * (t * t) + Vector((0, 0, H * t)) for t in (0, .35, .7, 1)]
        m.tube(path, [.006, .005, .0045, .004], 3, FSTEM, cap_end=False)
        top = path[-1]; ax = (path[-1] - path[-2]).normalized()
        sp = [top - ax * .22 + ax * .22 * t for t in (0, .1, .9, 1)]
        m.tube(sp, [.012, .019, .019, .013], 5, CAP_BROWN)
        m.tube([top, top + ax * .1], [.003, .0015], 3, STEM_TAN)

def sedge(m, base, blades, height, spread, rnd, heads=3):
    """A tussock of narrow arching blades from a tight base, a few with dry yellowed tips, and slim seed stems."""
    for i in range(blades):
        az = rnd.uniform(0, 360); r = rnd.uniform(0, spread)
        b = Vector(base) + Vector((math.cos(math.radians(az)) * r, math.sin(math.radians(az)) * r, -.01))
        L = height * rnd.uniform(.55, 1.05)
        strap(m, bend(b, az + rnd.uniform(-30, 30), L, rnd.uniform(62, 82), rnd.uniform(40, 95), 4), rnd.uniform(.014, .02), RACHIS if rnd.random() < .18 else FLEAF)
    for i in range(heads):
        b = Vector(base) + Vector((rnd.uniform(-.03, .03), rnd.uniform(-.03, .03), -.01)); H = height * rnd.uniform(1.0, 1.25)
        lean = Vector((rnd.uniform(-.12, .12), rnd.uniform(-.12, .12), 0))
        path = [b + lean * (t * t) + Vector((0, 0, H * t)) for t in (0, .5, 1)]
        m.tube(path, [.003, .0025, .002], 3, FSTEM, cap_end=False)
        top = path[-1]
        for k in range(3):
            d = (Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), 2.2))).normalized()
            m.tube([top, top + d * .045], [.006, .002], 4, STEM_TAN)

def pad(m, c, r, rnd):
    """A round floating leaf with its notch: a flat fan of triangles just above the water (both faces)."""
    notch = rnd.uniform(0, math.tau); n = 9; z = c.z + rnd.uniform(0, .004)
    rim = []
    for k in range(n + 1):
        a = notch + .32 + (math.tau - .64) * k / n
        rr = r * rnd.uniform(.93, 1.04)
        rim.append(Vector((c.x + math.cos(a) * rr, c.y + math.sin(a) * rr, z + .006)))
    mid = Vector((c.x, c.y, z + .01))
    for k in range(n):
        p0, p1 = rim[k], rim[k + 1]
        u = lambda p: tuv(LEAF, .5 + (p.x - c.x) / (2 * r), .5 + (p.y - c.y) / (2 * r))
        m.sheet([mid, p0, p1], [u(mid), u(p0), u(p1)], gap=.003)

def lily_flower(m, c, rnd, s=1.0):
    corolla(m, c + Vector((0, 0, .02)), UP, 8, .07 * s, .03 * s, .35, PET_WHITE, rnd, inner=.1)
    corolla(m, c + Vector((0, 0, .03)), UP, 6, .05 * s, .025 * s, .75, PET_WHITE, rnd, inner=.08)
    m.tube([c + Vector((0, 0, .025)), c + Vector((0, 0, .05))], [.012 * s, .01 * s], 5, PET_YELLOW)

def lilies(m, spots, flowers, rnd):
    for (x, y, r) in spots: pad(m, Vector((x, y, 0)), r, rnd)
    for (x, y) in flowers: lily_flower(m, Vector((x, y, .005)), rnd)


# ---------------------------------------------------------------- redesign pass (2026-12-09)
# The plant tiles were repainted, and several are now split into two 32x16 halves (half 0 = lower rows). The eight mushroom
# tiles (CAP_*, GILL, PORE, STEM_*) are untouched, pixel for pixel, so the mushroom FBXs need no re-export.
# Unity draws this atlas with culling off (WorldScatter.vegetationMaterial), so leaves are single faces whose normals
# are bent up (Model.leaf): both sides light like the top of the plant, at half the triangles.
FLOWER_LEAF, STRAP = (FLEAF, 0), (FLEAF, 1)
FERN_STALK, STRAW = (RACHIS, 0), (RACHIS, 1)
STEM, CATTAIL_HEAD = (FSTEM, 0), (FSTEM, 1)
DAISY_RAY, LILY_PETAL = (PET_WHITE, 0), (PET_WHITE, 1)
GOLD_PETAL, FLORET = (PET_YELLOW, 0), (PET_YELLOW, 1)
FOX_BELL, HARE_BELL = (PET_PURPLE, 0), (PET_PURPLE, 1)
LILY_PAD = PET_BLUE                                     # whole tile, mapped top-down
PINNA = LEAF                                            # whole tile


def huv(h, u, v):
    """u, v in 0..1 inside half-tile h = (tile, half)."""
    t, half = h; u = min(max(u, 0), 1); v = min(max(v, 0), 1)
    return ((t % 4 * 32 + .5 + u * 31) / 128, (t // 4 * 32 + half * 16 + .5 + v * 15) / 128)


def uvf(tile):
    """The UV function for a whole tile (int) or a half tile (tuple)."""
    return (lambda u, v: huv(tile, u, v)) if isinstance(tile, tuple) else (lambda u, v: tuv(tile, u, v))


def repaint_plants():
    img = bpy.data.images['vegetation_tex']
    px = np.array(img.pixels[:], np.float32).reshape(128, 128, 4)
    atlas = px[..., :3] * 255
    rs = np.random.RandomState(1209)
    yy, xx = np.mgrid[0:32, 0:32] + .5
    hy, hx = np.mgrid[0:16, 0:32] + .5

    def noise(shape, var, blot, cell=4):
        a = 1 + rs.uniform(-var, var, shape + (1,))
        bs = (shape[0] // cell, shape[1] // cell)
        return a * (1 + np.kron(rs.uniform(-blot, blot, bs), np.ones((cell, cell))))[..., None]

    def grad(c0, c1, k):
        return np.array(c0, float) * (1 - k[..., None]) + np.array(c1, float) * k[..., None]

    def put(t, a, half=None):
        r, c = t // 4, t % 4
        y0 = r * 32 + (0 if half is None else half * 16)
        atlas[y0:y0 + a.shape[0], c * 32:c * 32 + 32] = np.clip(a, 0, 255)

    # PINNA (u along the leaflet, v across): mid green, paler midrib, darker margin, slanting side veins, sunlit tip
    k = xx / 32
    a = grad((58, 88, 36), (92, 122, 50), k) * noise((32, 32), .06, .07)
    a[np.abs(yy - 16) > 12] *= .82
    a[(((xx * .5 + np.abs(yy - 16)).astype(int)) % 5 == 0) & (np.abs(yy - 16) > 2)] *= .86
    a[15:17] = a[15:17] * .7 + np.array((150, 160, 84)) * .3
    put(PINNA, a)
    # FLOWER_LEAF: softer green, midrib; STRAP: long blade, parallel veins along u, yellowing tip
    a = grad((66, 98, 44), (84, 116, 52), hx / 32) * noise((16, 32), .05, .06)
    a[7:9] = a[7:9] * .75 + np.array((140, 160, 90)) * .25
    a[((hx.astype(int) + np.abs(hy - 8).astype(int) * 2) % 6) == 0] *= .9
    put(FLOWER_LEAF[0], a, FLOWER_LEAF[1])
    k = np.clip((hx / 32 - .7) / .3, 0, 1)
    a = grad((62, 92, 46), (150, 140, 76), k) * noise((16, 32), .04, .05)
    a[hy.astype(int) % 3 == 0] *= .88
    put(STRAP[0], a, STRAP[1])
    # FERN_STALK: brown-green, darker scaly base; STRAW: dry pale sedge/reed blade
    a = grad((92, 74, 40), (106, 110, 52), hx / 32) * noise((16, 32), .06, .05)
    a[:, :6] *= .8
    put(FERN_STALK[0], a, FERN_STALK[1])
    a = grad((150, 132, 82), (190, 172, 116), hx / 32) * noise((16, 32), .05, .05)
    a[hy.astype(int) % 4 == 1] *= .9
    put(STRAW[0], a, STRAW[1])
    # STEM: green with faint lengthwise lines; CATTAIL_HEAD: velvety dark brown with fine flecks
    a = grad((78, 106, 46), (96, 124, 56), hx / 32) * noise((16, 32), .05, .04)
    a[hy.astype(int) % 5 == 2] *= .88
    put(STEM[0], a, STEM[1])
    a = np.ones((16, 32, 3)) * (92, 58, 32) * noise((16, 32), .12, .08, 2)
    a[rs.rand(16, 32) < .12] = (128, 90, 54)
    put(CATTAIL_HEAD[0], a, CATTAIL_HEAD[1])
    # petals (u base..tip): DAISY_RAY white with a cream base; LILY_PETAL white flushed pink at the tip
    a = grad((214, 208, 168), (248, 246, 238), np.clip(hx / 12, 0, 1)) * noise((16, 32), .03, .03)
    a[hy.astype(int) % 5 == 2] *= .94
    put(DAISY_RAY[0], a, DAISY_RAY[1])
    a = grad((214, 210, 186), (238, 222, 224), np.clip((hx / 32 - .5) * 2, 0, 1)) * noise((16, 32), .03, .03)
    a[hy.astype(int) % 4 == 1] *= .95
    put(LILY_PETAL[0], a, LILY_PETAL[1])
    # GOLD_PETAL: glossy buttercup yellow with a greener base; FLORET: a daisy/buttercup/lily centre of tiny florets
    a = grad((150, 128, 32), (226, 186, 46), np.clip(hx / 14, 0, 1)) * noise((16, 32), .05, .04)
    a[(hy > 6) & (hy < 10) & (hx > 12)] *= 1.08
    put(GOLD_PETAL[0], a, GOLD_PETAL[1])
    a = np.ones((16, 32, 3)) * (204, 158, 34) * noise((16, 32), .12, .05, 2)
    a[(hx.astype(int) + hy.astype(int)) % 3 == 0] *= .8
    put(FLORET[0], a, FLORET[1])
    # FOX_BELL: purple tube, paler spotted throat at the mouth end (u = 1); HARE_BELL: violet-blue, paler veins
    a = grad((108, 58, 118), (160, 104, 164), hx / 32) * noise((16, 32), .05, .04)
    throat = (hx > 20)
    a[throat & (rs.rand(16, 32) < .22)] = (70, 30, 66)
    a[throat & (np.abs(hy - 8) < 3)] = a[throat & (np.abs(hy - 8) < 3)] * .5 + np.array((224, 200, 220)) * .5
    put(FOX_BELL[0], a, FOX_BELL[1])
    a = grad((86, 92, 154), (128, 140, 196), hx / 32) * noise((16, 32), .05, .04)
    a[hy.astype(int) % 4 == 0] *= 1.1
    put(HARE_BELL[0], a, HARE_BELL[1])
    # LILY_PAD, top-down: glossy deep green, radial veins from the centre, a slightly paler margin
    rad = np.hypot(xx - 16, yy - 16) / 16; ang = np.arctan2(yy - 16, xx - 16)
    a = grad((50, 86, 38), (78, 114, 50), np.clip(rad, 0, 1)) * noise((32, 32), .04, .03)
    a[(np.abs(((ang / math.tau * 14) % 1) - .5) < .14 + .1 * (1 - rad)) & (rad > .1)] *= 1.18
    a[(rad > .9)] *= 1.08
    put(LILY_PAD, a)

    px[..., :3] = atlas / 255
    img.pixels.foreach_set(px.ravel())
    img.filepath_raw = ROOT + r'\vegetation_tex.png'; img.file_format = 'PNG'; img.save()


def _leaf(self, pts, uvs, up=.55):
    """One single-sided polygon whose normals lean up by `up` (see the note above)."""
    pts = [Vector(p) for p in pts]
    f = self.bm.faces.new([self.bm.verts.new(p) for p in pts])
    for l, t in zip(f.loops, uvs): l[self.uv].uv = t
    f.normal_update(); n = f.normal.copy()
    if n.z < 0: n = -n
    self.bent.append((n * (1 - up) + UP * up).normalized())
    f[self.bm.faces.layers.int['bent']] = len(self.bent)


Model.leaf = _leaf
_old_enter, _old_exit = Model.__enter__, Model.__exit__


def _enter(self):
    r = _old_enter(self); self.bent = []; self.bm.faces.layers.int.new('bent'); return r


def _exit(self, kind, *a):
    if kind: return _old_exit(self, kind, *a)
    lay = self.bm.faces.layers.int.get('bent')
    bent = [f[lay] if lay else 0 for f in self.bm.faces]
    _old_exit(self, kind, *a)
    me = bpy.data.objects[self.name].data
    normals = []
    for p in me.polygons:
        n = self.bent[bent[p.index] - 1] if bent[p.index] else p.normal
        normals += [n] * p.loop_total
    me.normals_split_custom_set(normals)
    if 'bent' in me.attributes: me.attributes.remove(me.attributes['bent'])


Model.__enter__, Model.__exit__ = _enter, _exit


def ribbon(m, path, widths, tile, side=None, up=.55, twist=0.0):
    """A single-sided strap along path (blades, fern stalks); widths per point, a point where the width is 0."""
    U = uvf(tile); n = len(path) - 1; edges = []
    for i, p in enumerate(path):
        d = (path[min(i + 1, n)] - path[max(i - 1, 0)]).normalized()
        s = (side or d.cross(UP)); s = (s - d * s.dot(d)); s = s.normalized() if s.length > 1e-5 else d.orthogonal().normalized()
        if twist: s = Matrix.Rotation(twist * i / n, 3, d) @ s
        edges.append((p - s * widths[i] / 2, p + s * widths[i] / 2))
    for i in range(n):
        u0, u1 = i / n, (i + 1) / n
        (a0, b0), (a1, b1) = edges[i], edges[i + 1]
        if widths[i + 1] < 1e-6:
            m.leaf([a0, path[i + 1], b0], [U(u0, 0), U(u1, .5), U(u0, 1)], up)
        else:
            m.leaf([a0, a1, b1, b0], [U(u0, 0), U(u1, 0), U(u1, 1), U(u0, 1)], up)


def frond2(m, base, azimuth, length, rise, droop, curl=0.0, pairs=11, leaf=.2, fold=.25, stipe=.22, segs=7,
           dry=0.0, rnd=None):
    """A fern frond: bare stalk, then alternate leaflets (one triangle each), longest a third of the way up and
    shrinking to a pointed tip. `fold` lifts the leaflets into a shallow V; `dry` browns that fraction from the tip."""
    rnd = rnd or random.Random(0)
    path = bend(base, azimuth, length, rise, droop, segs, curl)
    ribbon(m, path, [length * .022 * (1 - .85 * i / segs) for i in range(segs)] + [0], FERN_STALK, up=.3)
    P = uvf(PINNA); S = uvf(STRAW)
    dt = (1 - stipe) / pairs
    for i in range(pairs * 2):
        t = stipe + dt * (i / 2 + (.5 if i % 2 else 0)) * .97
        sgn = 1 if i % 2 else -1
        f = (t - stipe) / (1 - stipe)
        size = length * leaf * min(1, .55 + f * 1.8) * (1 - f ** 1.5 * .88) * rnd.uniform(.9, 1.08)
        p, d = along(path, t)
        side = d.cross(UP).normalized(); nrm = side.cross(d).normalized()
        if nrm.z < 0: nrm = -nrm
        out = side * sgn + d * (.45 + .4 * f) + nrm * (fold + rnd.uniform(-.06, .06))
        out.z -= .12 + .2 * f
        tip = p + out.normalized() * size
        lo, hi = along(path, t - dt * .3)[0], along(path, t + dt * .3)[0]
        uv = S if f > 1 - dry else P
        m.leaf([lo, tip, hi] if sgn > 0 else [hi, tip, lo], [uv(0, .15), uv(1, .5), uv(0, .85)] if sgn > 0 else [uv(0, .85), uv(1, .5), uv(0, .15)])
    return path


def fiddlehead(m, base, azimuth, height, rnd):
    """A young frond still coiled: a short stalk ending in a tight crozier."""
    a = math.radians(azimuth); h = Vector((math.cos(a), math.sin(a), 0))
    pts = [Vector(base) + Vector((0, 0, height * t)) + h * (height * .12 * t * t) for t in (0, .5, .85)]
    top = pts[-1]
    for k in range(1, 6):
        ang = k * 1.1; r = height * .13 * (1 - k / 7)
        pts.append(top + h * (height * .1 + math.sin(ang) * r) + Vector((0, 0, math.cos(ang) * r - r * .2)))
    m.tube(pts, [height * .045 * (1 - .5 * i / len(pts)) for i in range(len(pts))], 3, PINNA, cap_end=False)


def fern2(m, fronds, seed, crown=.03, fiddleheads=0):
    """fronds = [(azimuth, length, rise, droop, curl, dry)]; each frond rises from its own point on a short crown."""
    rnd = random.Random(seed)
    for i, (az, L, rise, droop, curl, dry) in enumerate(fronds):
        a = math.radians(az + rnd.uniform(-15, 15)); r = crown * rnd.uniform(.3, 1)
        frond2(m, Vector((math.cos(a) * r, math.sin(a) * r, -.01)), az, L, rise, droop, curl,
               pairs=max(6, round(L * 15)), dry=dry, rnd=rnd)
    for k in range(fiddleheads):
        fiddlehead(m, (rnd.uniform(-.015, .015), rnd.uniform(-.015, .015), -.005), rnd.uniform(0, 360), rnd.uniform(.12, .2), rnd)


# outlines for fan(): (u along, w across -1..1), from one side of the base round the tip to the other
LANCE = [(.12, -.35), (.4, -1), (.75, -.65), (1, 0), (.75, .65), (.4, 1), (.12, .35)]
STRAPLEAF = [(.1, -.6), (.55, -1), (1, 0), (.55, 1), (.1, .6)]
SPOON = [(.25, -.22), (.55, -.6), (.68, -1), (.82, -.75), (.93, -.85), (1, 0), (.93, .85), (.82, .75), (.68, 1), (.55, .6), (.25, .22)]
PALM = [(.25, -.35), (.7, -1.15), (.62, -.45), (1, -.38), (1.06, 0), (1, .38), (.62, .45), (.7, 1.15), (.25, .35)]
RAY = [(.25, -1), (.92, -.9), (1, 0), (.92, .9), (.25, 1)]
ROUND = [(.35, -.85), (.8, -1), (1, -.4), (1, .4), (.8, 1), (.35, .85)]
POINTED = [(.4, -1), (.8, -.6), (1, 0), (.8, .6), (.4, 1)]


def fan(m, base, direction, length, width, outline, tile, side=None, arch=0.0, cup=0.0, up=.55):
    """A flat leaf or petal fanned from its base point: `arch` drops the tip, `cup` lifts the margins."""
    d = Vector(direction).normalized(); s = Vector(side) if side is not None else d.cross(UP)
    s = s - d * s.dot(d); s = s.normalized() if s.length > 1e-5 else d.orthogonal().normalized()
    n = s.cross(d).normalized()
    if n.z < 0: s, n = -s, -n
    U = uvf(tile); base = Vector(base)
    P = lambda u, w: base + d * (u * length) + s * (w * width / 2) + n * (cup * w * w * width / 2) - UP * (arch * u * u * length)
    for (u0, w0), (u1, w1) in zip(outline, outline[1:]):
        m.leaf([base, P(u0, w0), P(u1, w1)], [U(0, .5), U(u0, .5 + w0 / 2), U(u1, .5 + w1 / 2)], up)


def ring(m, centre, axis, count, length, width, outline, tile, cup=0.0, droop=0.0, spin=None, rnd=None, up=.5):
    """Petals round `axis`: cup > 0 lifts them toward the axis (a bowl), droop bends the tips back."""
    rnd = rnd or random.Random(0); axis = Vector(axis).normalized()
    x = axis.orthogonal().normalized(); y = axis.cross(x); spin = rnd.uniform(0, 6.3) if spin is None else spin
    for k in range(count):
        a = spin + math.tau * k / count + rnd.uniform(-.1, .1)
        out = x * math.cos(a) + y * math.sin(a)
        fan(m, Vector(centre) + axis * (.0006 * (k % 2)), out + axis * (cup + rnd.uniform(-.06, .06)), length * rnd.uniform(.9, 1.08),
            width, outline, tile, side=axis.cross(out), arch=droop, up=up)


def dome(m, centre, axis, r, h, tile, sides=6):
    axis = Vector(axis).normalized(); x = axis.orthogonal().normalized(); y = axis.cross(x); U = uvf(tile)
    rim = [Vector(centre) + (x * math.cos(a) + y * math.sin(a)) * r for a in (math.tau * k / sides for k in range(sides))]
    top = Vector(centre) + axis * h
    for k in range(sides):
        a0, a1 = math.tau * k / sides, math.tau * (k + 1) / sides
        m.face([rim[k], rim[(k + 1) % sides], top], [U(.5 + .5 * math.cos(a0), .5 + .5 * math.sin(a0)), U(.5 + .5 * math.cos(a1), .5 + .5 * math.sin(a1)), U(.5, .5)])


def bell2(m, top, axis, length, r, tile, rnd, sides=5, flare=1.3, lobe=.22):
    """A hanging or nodding bell: closed shoulder at `top`, open mouth with pointed lobes (single faces)."""
    axis = Vector(axis).normalized(); x = axis.orthogonal().normalized(); y = axis.cross(x); spin = rnd.uniform(0, 6.3); U = uvf(tile)
    R = lambda u, rr, off=0: [Vector(top) + axis * (u * length) + (x * math.cos(spin + math.tau * (k + off) / sides) + y * math.sin(spin + math.tau * (k + off) / sides)) * rr for k in range(sides)]
    r0, r1 = R(0, r * .35), R(1 - lobe, r)
    tips = R(1, r * flare, .5)
    for k in range(sides):
        j = (k + 1) % sides
        m.leaf([r0[k], r0[j], r1[j], r1[k]], [U(0, k / sides), U(0, (k + 1) / sides), U(1 - lobe, (k + 1) / sides), U(1 - lobe, k / sides)], .25)
        m.leaf([r1[k], r1[j], tips[k]], [U(1 - lobe, k / sides), U(1 - lobe, (k + 1) / sides), U(1, (k + .5) / sides)], .25)


def stem2(m, path, r0, r1, sides=3):
    m.tube(path, [r0 + (r1 - r0) * i / (len(path) - 1) for i in range(len(path))], sides, STEM, cap_end=False)


def curve(base, height, lean, nod=0.0, segs=4, wobble=0.0, rnd=None):
    """A stem rising `height`, drifting `lean` (x, y) metres sideways, the top `nod` metres further over and down."""
    rnd = rnd or random.Random(0); base = Vector(base) - Vector((0, 0, .008)); L = Vector((lean[0], lean[1], 0))
    dirn = L.normalized() if L.length > 1e-6 else Vector((1, 0, 0))
    pts = []
    for i in range(segs + 1):
        t = i / segs
        p = base + L * (t ** 1.6) + Vector((0, 0, (height + .008) * t))
        p += dirn * (nod * t ** 4) - UP * (nod * .6 * t ** 5)
        if 0 < i < segs: p += Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), 0)) * wobble
        pts.append(p)
    return pts


def daisy2(m, base=(0, 0, 0), height=.36, lean=(.03, .01), head=.024, seed=0, bud=True):
    """Oxeye daisy: wiry stem with a slight S, a white ray head facing up and out, a bud, toothed spoon leaves."""
    rnd = random.Random(seed); path = curve(base, height, lean, .015, 4, .006, rnd)
    stem2(m, path, .0032, .0022)
    for i in range(5):                                                      # basal rosette
        a = math.tau * i / 5 + rnd.uniform(-.4, .4)
        fan(m, Vector(base) + Vector((0, 0, .004)), (math.cos(a), math.sin(a), rnd.uniform(.3, .6)), rnd.uniform(.05, .075), .026, SPOON, FLOWER_LEAF, arch=.5)
    for t in (.3, .52):                                                     # clasping stem leaves
        p, d = along(path, t); a = rnd.uniform(0, 6.3)
        fan(m, p, (math.cos(a), math.sin(a), .9), .04, .01, STRAPLEAF, FLOWER_LEAF, arch=.3)
    p, d = along(path, 1)
    face = (d + Vector((rnd.uniform(-.3, .3), rnd.uniform(-.3, .3), .5))).normalized()
    top = path[-1]
    ring(m, top, face, 13, head, head * .3, RAY, DAISY_RAY, cup=-.05, droop=.12, rnd=rnd)
    dome(m, top - face * .001, face, head * .3, head * .18, FLORET)
    if bud:
        p, d = along(path, .62); a = rnd.uniform(0, 6.3); out = Vector((math.cos(a), math.sin(a), 0))
        end = p + out * .035 + Vector((0, 0, height * .25))
        stem2(m, [p, p.lerp(end, .5) + out * .01, end], .0022, .0016)
        dome(m, end - UP * .004, UP, .0055, .009, FLOWER_LEAF, 5)


def buttercup2(m, base=(0, 0, 0), height=.3, lean=(.02, -.01), head=.017, blooms=3, seed=0):
    """Meadow buttercup: forked wiry stem, glossy cupped five-petal flowers on long stalks, a bud, palmate leaves."""
    rnd = random.Random(seed); path = curve(base, height, lean, .008, 4, .005, rnd)
    stem2(m, path, .0028, .002)
    for i in range(4):                                                      # palmate basal leaves on stalks
        a = math.tau * i / 4 + rnd.uniform(-.5, .5); o = Vector((math.cos(a), math.sin(a), 0))
        tip = Vector(base) + o * .04 + Vector((0, 0, rnd.uniform(.04, .07)))
        stem2(m, [Vector(base), tip], .0016, .0012)
        fan(m, tip, o + Vector((0, 0, .15)), rnd.uniform(.035, .045), .045, PALM, FLOWER_LEAF, arch=.25)
    ends = [(path[-1], along(path, 1)[1])]
    for i in range(blooms):                                                 # side branches, the last one a bud
        p, d = along(path, .5 + .14 * i)
        a = rnd.uniform(0, 6.3) + i * 2.4; o = Vector((math.cos(a), math.sin(a), 0))
        end = p + o * rnd.uniform(.04, .06) + Vector((0, 0, height * rnd.uniform(.2, .32)))
        stem2(m, [p, p.lerp(end, .5) + o * .012, end], .0019, .0014)
        fan(m, p, o + Vector((0, 0, .5)), .028, .02, PALM, FLOWER_LEAF, arch=.2)
        ends.append((end, (o * .3 + UP).normalized()))
    for i, (end, d) in enumerate(ends):
        face = (d + Vector((rnd.uniform(-.35, .35), rnd.uniform(-.35, .35), .4))).normalized()
        if i == len(ends) - 1:
            dome(m, end - face * .003, face, head * .3, head * .5, GOLD_PETAL, 5)
            continue
        ring(m, end, face, 5, head, head * 1.1, ROUND, GOLD_PETAL, cup=.55, rnd=rnd, up=.35)
        dome(m, end + face * .002, face, head * .22, head * .2, FLORET, 5)


def foxglove2(m, base=(0, 0, 0), height=.75, lean=(.03, .015), bells=12, seed=0):
    """Foxglove: a tall one-sided spike; the lowest bells open and largest, the upper ones smaller, green-purple buds
    at the curved tip; a rosette of broad soft leaves."""
    rnd = random.Random(seed); path = curve(base, height, lean, .03, 6, .006, rnd)
    stem2(m, path, .0065, .0018, 4)
    for i in range(7):
        a = math.tau * i / 7 + rnd.uniform(-.3, .3)
        fan(m, Vector(base) + Vector((0, 0, .005)), (math.cos(a), math.sin(a), rnd.uniform(.25, .55)), rnd.uniform(.14, .2), .07, LANCE, FLOWER_LEAF, arch=.35, cup=.2)
    for t in (.16, .27, .38):
        p, d = along(path, t); a = rnd.uniform(0, 6.3)
        fan(m, p, (math.cos(a), math.sin(a), .5), .08 * (1.3 - t), .03, LANCE, FLOWER_LEAF, arch=.3)
    face = rnd.uniform(0, 6.3)
    for i in range(bells):
        f = i / bells; t = .45 + .43 * f
        p, d = along(path, t)
        a = face + rnd.uniform(-1.1, 1.1); out = Vector((math.cos(a), math.sin(a), 0))
        s = 1 - .5 * f
        top = p + out * .01 * s
        stem2(m, [p, top], .0012, .001)
        bell2(m, top, out * .85 - UP * (.75 - .35 * f), .042 * s, .013 * s, FOX_BELL, rnd, sides=5, flare=1.25, lobe=.2)
    for i in range(5):
        p, d = along(path, .9 + .02 * i); a = face + i * 2.4
        dome(m, p + Vector((math.cos(a), math.sin(a), 0)) * .006, Vector((math.cos(a) * .6, math.sin(a) * .6, -.3)), .005, .014, FOX_BELL if i < 2 else FLOWER_LEAF, 4)


def harebell2(m, base=(0, 0, 0), height=.3, lean=(.05, 0), bells=2, seed=0):
    """Harebell: hair-thin arching stems, nodding blue bells on hooked stalks, thread-like leaves."""
    rnd = random.Random(seed); path = curve(base, height, lean, .02, 5, .004, rnd)
    stem2(m, path, .0022, .0013)
    for i in range(4):
        a = math.tau * i / 4 + rnd.uniform(-.5, .5)
        fan(m, Vector(base) + Vector((0, 0, .003)), (math.cos(a), math.sin(a), .4), .03, .02, ROUND, FLOWER_LEAF, arch=.3)
    for t in (.22, .38, .55):
        p, d = along(path, t); a = rnd.uniform(0, 6.3)
        fan(m, p, (math.cos(a), math.sin(a), 1.2), .05, .006, STRAPLEAF, FLOWER_LEAF, arch=.2)
    az = math.atan2(lean[1], lean[0])
    for i in range(bells):
        p, d = along(path, 1 if i == 0 else .7 + .1 * i)
        a = az + (0 if i == 0 else rnd.uniform(-2.4, 2.4)); out = Vector((math.cos(a), math.sin(a), 0))
        knee = p + out * .014 + Vector((0, 0, .014)); end = knee + out * .01 - Vector((0, 0, .008))
        stem2(m, [p, knee, end], .0011, .0009)
        bell2(m, end, out * .35 - UP, .026 if i == 0 else .021, .011 if i == 0 else .009, HARE_BELL, rnd, sides=5, flare=1.45, lobe=.25)


def clump(m, fn, plants, seed=0):
    """plants = [(x, y, height, extra kwargs)]; each leans away from the clump's middle."""
    rnd = random.Random(seed)
    for i, (x, y, h, kw) in enumerate(plants):
        fn(m, base=(x, y, 0), height=h, lean=(x * .35 + rnd.uniform(-.02, .02), y * .35 + rnd.uniform(-.02, .02)), seed=seed * 31 + i, **kw)


# ---------------------------------------------------------------- waterside, redesigned

def blade(m, base, azimuth, length, width, rise, droop, rnd, tile=STRAP, segs=4, kink=0.0, twist=None):
    """A grass-like strap leaf: rises, arches over by `droop` degrees; `kink` (0..1) snaps it over at that fraction."""
    path = bend(base, azimuth, length, rise, droop, segs, rnd.uniform(-25, 25))
    if kink:
        k = max(1, int(segs * kink)); d = path[k] - path[k - 1]
        hinge = Vector((d.x, d.y, 0)).normalized() if d.xy.length > 1e-4 else Vector((1, 0, 0))
        fold = Vector((hinge.x * .85, hinge.y * .85, -.5)).normalized() * (length / segs * .8)
        for i in range(k + 1, len(path)): path[i] = path[i - 1] + fold; path[i].z = max(path[i].z, .03 + .02 * i)
    ribbon(m, path, [width * (1 - .25 * i / segs) for i in range(segs)] + [0], tile, up=.45,
           twist=rnd.uniform(-1.2, 1.2) if twist is None else twist)


def cattail2(m, heads, leaves, height, seed, spread=.07):
    """Bulrush: a fan of broad twisting straps (some taller than the heads, one or two snapped over) and stiff stalks
    carrying a velvet-brown head with a bare spike above it, the heads at different heights."""
    rnd = random.Random(seed)
    for i in range(leaves):
        az = rnd.uniform(0, 360); r = rnd.uniform(0, spread)
        b = Vector((math.cos(math.radians(az)) * r, math.sin(math.radians(az)) * r, -.01))
        arch = rnd.random() < .2                                            # an older leaf bowed over
        blade(m, b, az + rnd.uniform(-40, 40), height * (rnd.uniform(.5, .62) if arch else rnd.uniform(.7, 1.12)), rnd.uniform(.018, .028),
              rnd.uniform(78, 88), rnd.uniform(95, 115) if arch else rnd.uniform(10, 45), rnd, segs=5)
    for i in range(heads):
        b = Vector((rnd.uniform(-.04, .04), rnd.uniform(-.04, .04), -.01)); H = height * (1 - .14 * i) * rnd.uniform(.94, 1.02)
        lean = Vector((rnd.uniform(-.08, .08), rnd.uniform(-.08, .08), 0))
        path = [b + lean * (t * t) + Vector((0, 0, H * t)) for t in (0, .5, .82, 1)]
        stem2(m, path, .0055, .0035)
        top = path[-1]; ax = (path[-1] - path[-2]).normalized()
        L = rnd.uniform(.18, .24); r = rnd.uniform(.015, .019)
        m.tube([top - ax * L + ax * L * t for t in (0, .08, .9, 1)], [r * .75, r, r * .95, r * .55], 5, CATTAIL_HEAD, cap_end=True)
        stem2(m, [top, top + ax * rnd.uniform(.07, .12)], .0022, .0008)


def sedge2(m, blades, height, spread, seed, stems=3, dry=.15):
    """A sedge tussock: a dense fountain of narrow keeled blades from a tight base, a share browned, and stiff
    three-sided stems topped with a few dark spikelets."""
    rnd = random.Random(seed)
    for i in range(blades):
        az = rnd.uniform(0, 360); r = spread * rnd.random() ** .5
        b = Vector((math.cos(math.radians(az)) * r, math.sin(math.radians(az)) * r, -.01))
        inner = 1 - r / spread
        blade(m, b, az + rnd.uniform(-35, 35), height * rnd.uniform(.55, 1.05) * (.8 + .3 * inner), rnd.uniform(.009, .013),
              rnd.uniform(68, 86), rnd.uniform(50, 120) * (1.2 - .5 * inner), rnd, tile=STRAW if rnd.random() < dry else STRAP, segs=4)
    for i in range(stems):
        b = Vector((rnd.uniform(-.02, .02), rnd.uniform(-.02, .02), -.01)); H = height * rnd.uniform(1.0, 1.3)
        lean = Vector((rnd.uniform(-.15, .15), rnd.uniform(-.15, .15), 0))
        path = [b + lean * (t * t) + Vector((0, 0, H * t)) for t in (0, .5, 1)]
        stem2(m, path, .0028, .0018)
        top = path[-1]
        for k in range(3):
            d = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), 2.5)).normalized()
            s = top - Vector((0, 0, .02 * k))
            m.tube([s, s + d * .022, s + d * .045], [.0035, .005, .002], 4, CATTAIL_HEAD, cap_end=False)


def reed(m, stems, height, seed, spread=.12):
    """Common reed: tall hollow canes, leaves held out flat and drooping along their length, a soft plume nodding
    from the top. Heights and lean vary cane to cane."""
    rnd = random.Random(seed)
    for i in range(stems):
        a = rnd.uniform(0, math.tau); r = spread * rnd.random() ** .5
        b = Vector((math.cos(a) * r, math.sin(a) * r, -.01))
        H = height * rnd.uniform(.62, 1.05); lean = Vector((math.cos(a), math.sin(a), 0)) * H * rnd.uniform(.03, .16)
        path = curve(b, H, (lean.x, lean.y), H * rnd.uniform(.02, .06), 4, .01, rnd)
        stem2(m, path, .005, .0025)
        for j in range(rnd.randint(3, 5)):                                      # alternate leaves up the cane
            t = .2 + .16 * j + rnd.uniform(-.03, .03)
            if t > .88: break
            p, d = along(path, t); az = math.degrees(a) + 180 * j + rnd.uniform(-50, 50)
            blade(m, p, az, H * rnd.uniform(.22, .34), rnd.uniform(.016, .022), rnd.uniform(25, 50), rnd.uniform(40, 80), rnd,
                  tile=STRAW if rnd.random() < .12 else STRAP, segs=3, twist=0)
        top = path[-1]; ax = (path[-1] - path[-2]).normalized()
        nod = (ax + Vector((math.cos(a), math.sin(a), 0)) * rnd.uniform(.5, 1.1) - UP * .3).normalized()
        L = H * rnd.uniform(.12, .17)
        plume = [top, top + nod * L * .35 + UP * L * .15, top + nod * L * .75 + UP * L * .05, top + nod * L - UP * L * .15]
        m.tube(plume, [.006, .016, .013, .003], 4, STRAW, cap_end=False)


def pad2(m, c, r, rnd, curl=0.0):
    """A floating lily leaf: round, a narrow slit to the centre, the margin a touch wavy; `curl` turns a young
    leaf's edge up. A fan of single faces mapped top-down on the radial-vein tile."""
    notch = rnd.uniform(0, math.tau); n = 12; slit = rnd.uniform(.1, .16)
    z = c.z + rnd.uniform(0, .003); U = uvf(LILY_PAD); mid = Vector((c.x, c.y, z + .004))
    rim = []
    for k in range(n + 1):
        a = notch + slit / 2 + (math.tau - slit) * k / n
        rr = r * (1 + .04 * math.sin(3 * a + notch) + rnd.uniform(-.02, .02))
        lift = curl * r * (.5 + .5 * math.cos(a - notch - math.pi)) + rnd.uniform(0, .004)
        rim.append(Vector((c.x + math.cos(a) * rr, c.y + math.sin(a) * rr, z + lift)))
    uv = lambda p: U(.5 + (p.x - c.x) / (2 * r * 1.06), .5 + (p.y - c.y) / (2 * r * 1.06))
    for k in range(n):
        m.leaf([mid, rim[k], rim[k + 1]], [uv(mid), uv(rim[k]), uv(rim[k + 1])], .85)


def lily_flower2(m, c, rnd, s=1.0, open_=1.0):
    """A white water lily: green sepals, two rings of pointed petals, the inner more upright, a golden centre."""
    c = Vector(c); spin = rnd.uniform(0, 6.3)
    ring(m, c + UP * .008 * s, UP, 4, .05 * s, .028 * s, POINTED, FLOWER_LEAF, cup=.05, spin=spin, rnd=rnd)
    ring(m, c + UP * .012 * s, UP, 8, .055 * s, .026 * s, POINTED, LILY_PETAL, cup=.45 + (1 - open_) * 2.5, spin=spin + .4, rnd=rnd, up=.6)
    ring(m, c + UP * .016 * s, UP, 7, .044 * s, .02 * s, POINTED, LILY_PETAL, cup=1.5 + (1 - open_) * 2.5, spin=spin + .1, rnd=rnd, up=.6)
    dome(m, c + UP * .016 * s, UP, .011 * s, .012 * s, FLORET, 6)


# ---------------------------------------------------------------- grassland props (models shared with Grassland Landmarks.blend)
# These keep that pipeline's contract, not the atlas: Unity dresses Seeding Meadow Grass with Meadow Grass.mat (env leaves
# texture, culling off, wind 0.055), so its look comes from vertex colour (dark green foot to straw tip), alpha = height for
# the sway, and UVs in metres (v = 2.1 per metre of height).

GRASS_FOOT, GRASS_TIP = Vector((.18, .32, .11)), Vector((.81, .78, .34))


def meadow_grass(seed, blades=44, heads=6, height=.98):
    """Seeding meadow grass: a loose fountain of thin arching blades from a tight foot, and slim seed stems carrying
    nodding feathery panicles. Built with Model, then grass_finish() swaps the atlas UVs for the meadow contract."""
    rnd = random.Random(seed)
    with Model('Seeding Meadow Grass new') as m:
        for i in range(blades):
            az = rnd.uniform(0, 360); r = .07 * rnd.random() ** .5
            b = Vector((math.cos(math.radians(az)) * r, math.sin(math.radians(az)) * r, -.05))
            inner = 1 - r / .07
            blade(m, b, az + rnd.uniform(-30, 30), height * rnd.uniform(.4, .78) * (.85 + .25 * inner), rnd.uniform(.012, .02),
                  rnd.uniform(76, 88), rnd.uniform(25, 85) * (1.15 - .45 * inner), rnd, segs=3)
        for i in range(heads):
            a = rnd.uniform(0, math.tau); b = Vector((math.cos(a) * .03, math.sin(a) * .03, -.05))
            H = height * rnd.uniform(.78, 1.0)
            path = curve(b, H, (math.cos(a) * H * rnd.uniform(.08, .2), math.sin(a) * H * rnd.uniform(.08, .2)), H * rnd.uniform(.04, .09), 4, .01, rnd)
            ribbon(m, path, [.006, .005, .004, .003, 0], STRAW, side=Vector((-math.sin(a), math.cos(a), 0)), up=.3)
            for j in range(5):                                                  # spikelet tufts down the drooping panicle
                p, d = along(path, .72 + .055 * j)
                for sgn in (-1, 1):
                    out = (d.cross(UP).normalized() * sgn + d * .9 - UP * .25).normalized()
                    fan(m, p, out, .05 * (1 - .12 * j), .018, [(.55, -1), (1, 0), (.55, 1)], STRAW, up=.4)
    return bpy.data.objects['Seeding Meadow Grass new']


def grass_finish(o):
    """Meadow UVs, vertex colour and sway alpha by height."""
    me = o.data; top = max(v.co.z for v in me.vertices)
    uv = me.uv_layers.active
    col = me.color_attributes.get('Color') or me.color_attributes.new('Color', 'BYTE_COLOR', 'CORNER')
    for p in me.polygons:
        off = (p.index * .37) % 1
        for li in p.loop_indices:
            z = me.vertices[me.loops[li].vertex_index].co.z; k = min(1, max(0, z / top))
            u0, v0 = uv.data[li].uv
            uv.data[li].uv = (off + ((v0 * 128) % 32) / 32 * .08, z * 2.1)
            c = GRASS_FOOT.lerp(GRASS_TIP, k ** .8)
            col.data[li].color = (c.x, c.y, c.z, k)


ROOTSTOCK_ROOTS = [  # (degrees round, height it leaves the trunk, reach, thickness, bow degrees) - uneven on purpose
    (12, .3, .72, .17, 28), (84, .2, .44, .11, -18), (148, .34, .86, .19, 12), (221, .16, .36, .1, 34), (292, .26, .6, .15, -24),
]


def rootstock(name, seed, roots=ROOTSTOCK_ROOTS, n=10):
    """An old snapped stump: a lumpy, slightly leaning trunk with a splintered top of pale split wood, and buttress
    roots of different reach that bow round and dive into the soil. Material slots as the Grassland Landmarks
    props: 1 = bark (UVs ~1.1 per metre), 2 = split wood. Vertex colour white, alpha 0 (no sway)."""
    rnd = random.Random(seed); bm = bmesh.new(); uv = bm.loops.layers.uv.verify()
    def quad(pts, uvs, mat):
        f = bm.faces.new([bm.verts.new(p) for p in pts]); f.material_index = mat
        for l, t in zip(f.loops, uvs): l[uv].uv = t
    zs = [-.35, -.05, .2, .42, .6]; radii = [.36, .35, .29, .265, .25]
    lean = Vector((rnd.uniform(-.06, .06), rnd.uniform(-.06, .06), 0))
    lump = [[1 + .13 * noise.noise(Vector((math.cos(math.tau * k / n) * 1.7 + seed, math.sin(math.tau * k / n) * 1.7, z * 2))) for k in range(n)] for z in zs]
    centre = lambda z: lean * max(0, z) / .8
    ring = lambda i: [centre(zs[i]) + Vector((math.cos(math.tau * k / n), math.sin(math.tau * k / n), 0)) * radii[i] * lump[i][k] + Vector((0, 0, zs[i])) for k in range(n)]
    rings = [ring(i) for i in range(len(zs))]
    tops = [.7 + .2 * rnd.random() ** 2 for k in range(n)]                          # snapped: a jagged, uneven rim
    tops[rnd.randrange(n)] += .18                                                      # one long splinter
    rings.append([centre(t) + Vector((math.cos(math.tau * k / n), math.sin(math.tau * k / n), 0)) * .23 * lump[-1][k] + Vector((0, 0, t)) for k, t in enumerate(tops)])
    circ = math.tau * .3 * 1.1
    for i in range(len(rings) - 1):
        for k in range(n):
            j = (k + 1) % n; a, b = rings[i], rings[i + 1]
            quad([a[k], a[j], b[j], b[k]], [(k / n * circ, a[k].z * 1.1), ((k + 1) / n * circ, a[j].z * 1.1), ((k + 1) / n * circ, b[j].z * 1.1), (k / n * circ, b[k].z * 1.1)], 1)
    mid = centre(.72) + Vector((rnd.uniform(-.05, .05), rnd.uniform(-.05, .05), .72)); rim = rings[-1]
    for k in range(n):
        j = (k + 1) % n
        quad([rim[k], rim[j], mid], [(.5 + (rim[k].x - mid.x) * .8, .5 + (rim[k].y - mid.y) * .8), (.5 + (rim[j].x - mid.x) * .8, .5 + (rim[j].y - mid.y) * .8), (.5, .5)], 2)
    for deg, z0, reach, th, bow in roots:
        a0 = math.radians(deg + rnd.uniform(-6, 6)); segs = 4; sides = 5; pts = []; rr = []
        for s in range(segs + 1):
            t = s / segs; a = a0 + math.radians(bow) * t ** 1.3
            d = .2 + reach * t
            z = z0 * (1 - t) ** 2.2 - .02 - .1 * t ** 2
            pts.append(Vector((math.cos(a) * d, math.sin(a) * d, z))); rr.append(th * (1 - .7 * t ** 1.2))
        x = None; rs = []
        for s, p in enumerate(pts):
            dd = (pts[min(s + 1, segs)] - pts[max(s - 1, 0)]).normalized()
            x = (UP - dd * UP.dot(dd)).normalized(); y = dd.cross(x)
            rs.append([p + (x * math.cos(math.tau * k / sides) * 1.3 + y * math.sin(math.tau * k / sides) * .9) * rr[s] for k in range(sides)])
        L = 0
        for s in range(segs):
            seg = (pts[s + 1] - pts[s]).length
            for k in range(sides):
                j = (k + 1) % sides; c = math.tau * th * 1.1
                quad([rs[s][k], rs[s][j], rs[s + 1][j], rs[s + 1][k]], [(k / sides * c, L * 1.1), ((k + 1) / sides * c, L * 1.1), ((k + 1) / sides * c, (L + seg) * 1.1), (k / sides * c, (L + seg) * 1.1)], 1)
            L += seg
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    col = me.color_attributes.new('Color', 'BYTE_COLOR', 'CORNER')
    for d in col.data: d.color = (1, 1, 1, 0)
    me.calc_loop_triangles(); print(name, 'tris', len(me.loop_triangles))
    return me


# ---------------------------------------------------------------- review helpers

def show(*names):
    """Hide every other object in the view layer (for `look`); show() with no names shows everything."""
    for o in list(bpy.context.scene.objects):
        o.hide_set(bool(names) and o.name not in names); o.hide_render = bool(names) and o.name not in names


# ---------------------------------------------------------------- consistency pass (2026-12-14)
# Measured against the in-game crossed-plane grass (~1.8 cm texels, olive greens of saturation ~.5). Unity now draws this
# atlas untinted and alpha-cut (WorldScatter.vegetationMaterial): before, it inherited the tree leaves' tint (1, 1.35, .62),
# which turned every plant lime. Ferns are no longer leaflet-by-leaflet: each frond is one V-folded plane along an arched
# spine, carrying a pixel frond painted in the LEAF tile (PINNA is unused now). Half 0: green frond; half 1: older frond,
# yellowing to a brown tip. Frond texels are square when the plane is half as wide as it is long (32 x 16 px).
FROND, FROND_OLD = (LEAF, 0), (LEAF, 1)
FROND_SPINE = 8 / 15            # v of the rachis row inside a half tile (huv maps rows .5 .. 15.5)


def frond_profile(x):
    """Pinna length in pixels at column x of a frond half tile (0 = base): a bare stipe, widest a third of the way up."""
    if x < 5: return 0
    f = (x - 5) / 26
    return 7.2 * min(1, .55 + 1.8 * f) * (1 - f ** 1.5 * .9)


def paint_consistency():
    """Paint the two frond halves (with alpha) and calm the other plant greens; writes vegetation_tex.png (RGBA)."""
    img = bpy.data.images['vegetation_tex']
    px = np.array(img.pixels[:], np.float32).reshape(128, 128, 4)
    rs = np.random.RandomState(1214)
    px[..., 3] = 1
    for old, (green, dry) in enumerate((((82, 106, 46), 0.0), ((92, 102, 46), .42))):
        a = np.zeros((16, 32, 4)); a[..., :3] = np.array(green) * .7 / 255          # transparent texels keep a dark green
        for x in range(31):                                                       # rachis, brown at the stipe
            c = (86, 82, 48) if x < 5 else (96, 112, 56)
            a[8, x, :3] = np.array(c) * rs.uniform(.95, 1.04) / 255; a[8, x, 3] = 1
        for x0 in range(5, 31):
            if (x0 - 5) % 3 == 2: continue                                       # pinnae alternate: left, right, gap
            side = -1 if (x0 - 5) % 3 == 0 else 1
            P = int(round(frond_profile(x0)))
            tone = rs.uniform(.93, 1.06)
            for k in range(1, P + 1):
                x = x0 + int(k * .6)                                              # pinnae sweep toward the tip
                if x > 31: break
                f = x / 31
                col = np.array(green, float) * tone * (.84 + .2 * k / max(P, 1))
                if dry and f > 1 - dry: col = col + (np.array((150, 128, 76)) - col) * min(1, (f - 1 + dry) / dry * 1.3)
                for xx in ((x, x + 1) if k <= P * .6 else (x,)):                  # 2 px wide, 1 px at the tip
                    if xx < 32: a[8 + side * k, xx, :3] = col / 255; a[8 + side * k, xx, 3] = 1
        px[old * 16:old * 16 + 16, 0:32] = a
    # flower leaves, sedge/reed straps and flower stems: 12% toward grey, nudged olive
    def calm(y0, y1, x0, x1):
        c = px[y0:y1, x0:x1, :3]; lum = (c * (.299, .587, .114)).sum(-1, keepdims=True)
        c = lum + (c - lum) * .88; c[..., 0] *= 1.04; c[..., 2] *= .96; px[y0:y1, x0:x1, :3] = np.clip(c, 0, 1)
    calm(32, 64, 0, 32)          # FLEAF: FLOWER_LEAF + STRAP
    calm(96, 112, 0, 32)         # FSTEM half 0: STEM
    px[48:64, 0:32, :3] *= 1.12  # STRAP: the cattail and sedge blades read near-black at a pixel or two wide
    px[0:16, 96:128, :3] *= .93  # PET_WHITE half 0, daisy rays: untinted pure white glared beside the grass
    img.pixels.foreach_set(px.ravel())
    np.save(ROOT + r'\_atlas.npy', px)


def frond_plane(m, base, azimuth, length, rise, droop, curl=0.0, tile=FROND, fold=.35, roll=0.0, segs=4):
    """One frond: a V-folded plane along an arched spine. widths follow the painted outline so little of it is cut away."""
    path = bend(base, azimuth, length, rise, droop, segs, curl)
    U = uvf(tile); env = [.12, .9, .9, .5, .12]
    half = length * .25                                      # full plane = half the frond length wide: square texels
    rows = []
    for i, p in enumerate(path):
        t = i / segs; e = env[round(t * 4)] if segs == 4 else np.interp(t, np.linspace(0, 1, 5), env)
        d = (path[min(i + 1, segs)] - path[max(i - 1, 0)]).normalized()
        s = d.cross(UP); s = s.normalized() if s.length > 1e-5 else d.orthogonal().normalized()
        if roll: s = Matrix.Rotation(math.radians(roll), 3, d) @ s
        n = s.cross(d).normalized()
        if n.z < 0: n = -n
        w = half * e
        rows.append((p - s * w + n * w * fold, p, p + s * w + n * w * fold,
                     U(t, FROND_SPINE - e * 8 / 15), U(t, FROND_SPINE), U(t, FROND_SPINE + e * 7 / 15)))
    for (l0, c0, r0, ul0, uc0, ur0), (l1, c1, r1, ul1, uc1, ur1) in zip(rows, rows[1:]):
        m.leaf([l0, l1, c1, c0], [ul0, ul1, uc1, uc0], .5)
        m.leaf([c0, c1, r1, r0], [uc0, uc1, ur1, ur0], .5)
    return path


def fern3(m, fronds, seed, crown=.035):
    """fronds = [(azimuth, length, rise, droop, curl, old)]; each frond leaves its own point on a short crown."""
    rnd = random.Random(seed)
    for az, L, rise, droop, curl, old in fronds:
        a = math.radians(az + rnd.uniform(-15, 15)); r = crown * rnd.uniform(.3, 1)
        frond_plane(m, Vector((math.cos(a) * r, math.sin(a) * r, -.01)), az, L, rise, droop, curl,
                    FROND_OLD if old else FROND, fold=rnd.uniform(.25, .45), roll=rnd.uniform(-12, 12))


def fern_specs():
    """The three game ferns, sized like the 2026-12-09 models they replace (same names and origins)."""
    def ring(n, L, rise, droop, seed, olds=(), jitter=(.9, 1.1)):
        r = random.Random(seed); off = r.uniform(0, 360)
        return [(off + i * 360 / n + r.uniform(-14, 14), L * r.uniform(*jitter), rise + r.uniform(-6, 6),
                 droop + r.uniform(-10, 10), r.uniform(-12, 12), i in olds) for i in range(n)]
    return {
        'Fern_Large': (ring(8, .6, 52, 96, 31, olds=(2,)) + ring(3, .4, 74, 60, 32), 31),
        'Fern_Upright': (ring(6, .56, 76, 58, 41, olds=(3,)) + ring(2, .36, 84, 40, 42), 41),
        'Fern_Small': (ring(6, .32, 62, 84, 51, olds=(4,)), 51),
    }


def build_ferns3():
    specs = fern_specs()
    for name, (fronds, seed) in specs.items():
        at = tuple(bpy.data.objects[name].location) if name in bpy.data.objects else (0, 0, 0)
        with Model(name, at) as m: fern3(m, fronds, seed)


def widen_blades(name, factor, tiles=((FLEAF, 1), (RACHIS, 1))):
    """Widen the ribbon blades (faces on the STRAP/STRAW halves) of a built model in place, about each blade's spine.
    ribbon() writes every quad as [a0, a1, b1, b0] and every tip as [a0, tip, b0], so each a/b pair is scaled about its
    midpoint; neighbouring faces share pairs and stay joined. Used when a model's build call is not on record."""
    me = bpy.data.objects[name].data; uv = me.uv_layers.active.data
    def tile_of(p):
        u = sum(uv[l].uv.x for l in p.loop_indices) / p.loop_total; v = sum(uv[l].uv.y for l in p.loop_indices) / p.loop_total
        return (int(v * 4) * 4 + int(u * 4), int(v * 8) % 2)
    moved = {}
    for p in me.polygons:
        if tile_of(p) not in tiles: continue
        vs = list(p.vertices)
        pairs = [(vs[0], vs[3]), (vs[1], vs[2])] if len(vs) == 4 else [(vs[0], vs[2])]
        for a, b in pairs:
            A, B = me.vertices[a].co.copy(), me.vertices[b].co.copy(); mid = (A + B) / 2
            moved[a] = mid + (A - mid) * factor; moved[b] = mid + (B - mid) * factor
    for i, co in moved.items(): me.vertices[i].co = co
    me.update()
    return len(moved)


# ---------------------------------------------------------------- second pass (2026-12-14): detail moves from geometry to pixels
# Reference: the crossed-plane grass, ~1.8 cm texels, 1-2 px blades, cut-out edges. Nothing here is thinner than about a texel.
# Atlas use after this pass (tile, half):
#   (0, 0/1) fern fronds (unchanged)              (4, 0) FLOWER_LEAF: lily sepals (unchanged)   (4, 1) REED_LEAF
#   (8, 0) BLADE_FAN cattail/reed leaves           (8, 1) SEDGE_FAN with straw blades and a spikelet stem
#   (12, 0) STEM, (12, 1) CATTAIL_HEAD (unchanged)  (3, 0) DAISY_CARD  (3, 1) LILY_PETAL (unchanged)
#   (7, 0) BUTTERCUP_CARD  (7, 1) HEADS: daisy top, buttercup top, lily centre, reed plume   (11, 0) FOXGLOVE_CARD
#   (11, 1) HAREBELL_CARD   (15) LILY_PAD at 2x2-pixel blocks with a stepped cut-out rim. Mushroom tiles untouched.
# Fans and leaves: u along the blade, v across. Flower cards: u up the stem (32 px), v across (16 px), so a card is half as
# wide as it is tall for square texels.
REED_LEAF, BLADE_FAN, SEDGE_FAN = (FLEAF, 1), (RACHIS, 0), (RACHIS, 1)
DAISY_CARD, BUTTERCUP_CARD, HEADS = (PET_WHITE, 0), (PET_YELLOW, 0), (PET_YELLOW, 1)
FOXGLOVE_CARD, HAREBELL_CARD = (PET_PURPLE, 0), (PET_PURPLE, 1)
# pixel rectangles inside HEADS (x0, y0, w, h in atlas pixels, Blender's bottom-up rows)
DAISY_TOP, BUTTER_TOP, LILY_CENTRE, PLUME = (96, 48, 6, 6), (104, 48, 5, 5), (96, 56, 8, 8), (112, 48, 16, 16)


def rect_uv(r):
    x0, y0, w, h = r
    return lambda u, v: ((x0 + .5 + min(max(u, 0), 1) * (w - 1)) / 128, (y0 + .5 + min(max(v, 0), 1) * (h - 1)) / 128)


def paint_pass2():
    img = bpy.data.images['vegetation_tex']
    px = np.array(img.pixels[:], np.float32).reshape(128, 128, 4)
    rs = np.random.RandomState(1215)
    J = lambda c, j=.05: np.array(c, float) * rs.uniform(1 - j, 1 + j)

    def half(t, h):
        r, c = t // 4, t % 4; return slice(r * 32 + h * 16, r * 32 + h * 16 + 16), slice(c * 32, c * 32 + 32)

    def put_half(th, a):
        ys, xs = half(*th); px[ys, xs] = a

    def blank(h, w, dark=(60, 80, 40)):
        a = np.zeros((h, w, 4)); a[..., :3] = np.array(dark) / 255; return a

    def dot(a, x, y, col):
        if 0 <= y < a.shape[0] and 0 <= x < a.shape[1]: a[y, x, :3] = np.clip(np.array(col) / 255, 0, 1); a[y, x, 3] = 1

    def line(a, p0, p1, col, w=1):
        (x0, y0), (x1, y1) = p0, p1; n = int(max(abs(x1 - x0), abs(y1 - y0))) + 1
        for i in range(n):
            t = i / max(n - 1, 1); x, y = round(x0 + (x1 - x0) * t), round(y0 + (y1 - y0) * t)
            for k in range(w): dot(a, x + k, y, col)

    # ---- blade fans (rows = v across 16, cols = u along 32): blades at near-constant v, so they fan out with the plane
    def fan(blades, spikelet=False):
        a = blank(16, 32)
        for v0, drift, length, col, tipcol in blades:
            for u in range(length):
                f = u / 31; v = round(v0 + drift * f * f)
                c = np.array(col) * (.82 + .25 * f) + (np.array(tipcol) - np.array(col)) * max(0, (u - length * .7) / (length * .3 + 1e-6))
                dot(a, u, v, c)
                if u < length * .62: dot(a, u, v + (1 if drift >= 0 else -1), c * .9)      # 2 px wide low down, 1 px at the tip
        if spikelet:
            for u in range(31): dot(a, u, 8, (104, 108, 64))
            for u0 in (24, 27, 30):
                for du in (0, 1):
                    for dv in (0, 1): dot(a, u0 + du - 1, 8 + dv - (u0 % 2), (88, 64, 40) if du + dv else (116, 86, 52))
        return a
    G, Gd, Y, S = (74, 98, 44), (66, 90, 42), (128, 124, 62), (156, 138, 84)
    put_half(BLADE_FAN, fan([(2, -1.5, 27, J(G), J(Y)), (4, -.8, 32, J(Gd), J(G)), (6, 0, 30, J(G), J(G)), (8, .4, 32, J(Gd), J(Y)),
                              (10, .8, 28, J(G), J(G)), (12, 1.2, 31, J(Gd), J(S)), (14, 1.5, 24, J(G), J(Y))]))
    put_half(SEDGE_FAN, fan([(1, -1, 26, J(G), J(Y)), (3, -.5, 30, J(S, .08), J(S)), (5, 0, 31, J(Gd), J(G)), (10, .3, 29, J(G), J(Y)),
                              (12, .8, 31, J(Gd), J(S)), (14, 1, 25, J(S, .08), J(S))], spikelet=True))
    # ---- reed leaf: one long leaf, slightly turned, a paler upper face strip
    a = blank(16, 32)
    for u in range(1, 32):
        f = u / 31; v = round(7 + 3 * f * f)
        dot(a, u, v, J((92, 108, 58), .03) * (.85 + .2 * f))
        if u < 23: dot(a, u, v + 1, J((112, 126, 70), .03) * (.85 + .2 * f))
        if u > 26: dot(a, u, v, (138, 130, 78))
    put_half(REED_LEAF, a)

    # ---- flower cards: drawn in card space (x 0..15 across, y 0..31 up), stored transposed (v = x, u = y)
    def card(draw):
        c = blank(32, 16); draw(c); return c.transpose(1, 0, 2)
    stem, leaf, leaf2 = (88, 112, 52), (78, 102, 46), (92, 116, 54)

    def daisy(c):
        for y in range(1, 29): dot(c, 8 + (1 if 9 < y < 20 else 0), y, J(stem, .03))
        for p0, p1 in (((8, 1), (4, 4)), ((8, 1), (12, 3)), ((8, 2), (5, 6)), ((8, 2), (11, 6)), ((9, 11), (11, 14)), ((9, 17), (7, 20))):
            line(c, p0, p1, J(leaf)); dot(c, p1[0], p1[1] + 1, J(leaf2))
        line(c, (9, 18), (12, 24), J(stem)); dot(c, 12, 25, (128, 136, 66)); dot(c, 12, 26, (150, 150, 80))      # a bud
        for x in range(6, 13): dot(c, x, 29, (228, 224, 208) if x != 9 else (214, 170, 40))                     # rays, side on
        for x in (7, 11): dot(c, x, 28, (196, 192, 176))
        for x in (8, 9, 10): dot(c, x, 30, (214, 170, 40) if x == 9 else (200, 156, 36))

    def buttercup(c):
        for y in range(0, 17): dot(c, 8, y, J(stem, .03))
        for p0, p1 in (((8, 16), (4, 27)), ((8, 16), (12, 29)), ((8, 11), (11, 22))): line(c, p0, p1, J(stem))
        for x, y in ((4, 28), (12, 30), (11, 23)):
            for dx in (-1, 0, 1): dot(c, x + dx, y, (204, 162, 36))
            dot(c, x - 1, y + 1, (234, 196, 56)); dot(c, x + 1, y + 1, (234, 196, 56))
        for cx, cy in ((4, 3), (12, 3), (8, 5)):                                                               # palmate leaves
            for dx, dy in ((-1, 0), (0, 0), (1, 0), (-1, 1), (1, 1), (0, -1)): dot(c, cx + dx, cy + dy, J(leaf))
            line(c, (8, 0), (cx, cy - 1), J(stem))
        line(c, (8, 16), (6, 17), J(leaf)); line(c, (8, 16), (10, 17), J(leaf))

    def foxglove(c):
        for y in range(0, 31): dot(c, 8 + (1 if y > 26 else 0), y, J(stem, .03))
        for p1 in ((1, 5), (15, 4), (3, 8), (13, 7), (5, 10)):                                                 # broad rosette
            line(c, (8, 1), p1, J(leaf), 2)
        for i, y in enumerate(range(11, 27, 2)):
            s = 1 if i % 3 else -1; big = y < 20
            x = 9 if s > 0 else 6
            purple = J((150, 86, 150), .05)
            for dx in (0, 1):
                for dy in ((0, -1, -2) if big else (0, -1)): dot(c, x + dx, y + dy, purple)
            dot(c, x + (1 if s > 0 else 0), y - (2 if big else 1), (200, 156, 200))                          # pale throat
        for y, x in ((27, 10), (28, 7), (29, 10), (30, 8)): dot(c, x, y, (118, 110, 90) if y < 29 else (112, 124, 68))

    def harebell(c):
        for p0, p1 in (((8, 0), (10, 14)), ((10, 14), (11, 27)), ((11, 27), (12, 26)), ((8, 0), (6, 12)), ((6, 12), (5, 21)), ((5, 21), (4, 20))):
            line(c, p0, p1, J(stem, .03))
        for x, y in ((12, 25), (4, 19)):
            for dy in (0, -1, -2):
                for dx in (0, 1): dot(c, x + dx - (1 if x < 8 else 0), y + dy, J((104, 116, 184), .04) if dy > -2 else (144, 154, 208))
        for p1 in ((5, 5), (11, 6), (6, 8)): line(c, (8, 0), p1, J(leaf))
    for th, fn in ((DAISY_CARD, daisy), (BUTTERCUP_CARD, buttercup), (FOXGLOVE_CARD, foxglove), (HAREBELL_CARD, harebell)):
        put_half(th, card(fn))

    # ---- HEADS strip
    ys, xs = half(*HEADS); a = blank(16, 32, (150, 130, 60))
    W, Wd, Yl, Yd = (230, 226, 210), (204, 200, 184), (218, 174, 42), (188, 140, 30)
    for y in range(6):                                                                                       # daisy, from above
        for x in range(6):
            if (x in (0, 5)) and (y in (0, 5)): continue
            dot(a, x, y, Yl if 2 <= x <= 3 and 2 <= y <= 3 else (W if (x + y) % 3 else Wd))
    for y in range(5):                                                                                       # buttercup, from above
        for x in range(5):
            if (x in (0, 4)) and (y in (0, 4)): continue
            dot(a, 8 + x, y, Yd if (x, y) == (2, 2) else ((236, 198, 58) if (x + y) % 2 else Yl))
    for y in range(8, 16):                                                                                   # lily centre (opaque)
        for x in range(8): dot(a, x, y, J((204, 158, 34), .1) * (.8 if (x + y) % 3 == 0 else 1))
    for u in range(16):                                                                                      # reed plume, u along
        f = u / 15; half_w = 1 + 5 * math.sin(min(1, f * 1.15) * math.pi * .9)
        for v in range(16):
            d = abs(v - 7.5)
            if d <= half_w and rs.rand() < (.95 if d < half_w * .5 else .6):
                dot(a, 16 + u, v, J((132, 108, 90) if d < half_w * .45 else (168, 148, 118), .07))
    px[ys, xs] = a

    # ---- lily pad: 16 x 16 cells drawn as 2 x 2 blocks; opaque to uv radius .88, inside the wavy rim (uv .89-1.0)
    a = np.zeros((32, 32, 4))
    for j in range(16):
        for i in range(16):
            dx, dy = (i - 7.5) / 8, (j - 7.5) / 8; rad = math.hypot(dx, dy); ang = math.atan2(dy, dx)
            if rad > .88: col, al = (52, 84, 40), 0
            else:
                col = np.array((54, 88, 40)) * (1 - rad) + np.array((76, 110, 48)) * rad
                if abs(((ang / math.tau * 12) % 1) - .5) < .12 and rad > .2: col = col * 1.12
                if rad > .8: col = col * 1.06
                col, al = J(col, .04), 1
            a[j * 2:j * 2 + 2, i * 2:i * 2 + 2, :3] = np.array(col) / 255; a[j * 2:j * 2 + 2, i * 2:i * 2 + 2, 3] = al
    px[96:128, 96:128] = a
    img.pixels.foreach_set(px.ravel())
    np.save(ROOT + r'\_atlas.npy', px)


# ---- geometry

def fan_plane(m, base, azimuth, length, width, rise, droop, tile, curl=0.0, segs=4, twist=0.0, flare=.18):
    """A curved fan of blades: narrow at the foot (`flare` of the width), full width at the tip, arched by bend()."""
    path = bend(base, azimuth, length, rise, droop, segs, curl)
    ribbon(m, path, [width * (flare + (1 - flare) * (i / segs) ** .8) for i in range(segs + 1)], tile, up=.45, twist=twist)
    return path


def card_on(m, path, width, tile, turn=0.0, up=.4):
    """A flower card that follows the stem path, `turn` degrees about the vertical from the default side."""
    s = Matrix.Rotation(math.radians(turn), 3, 'Z') @ Vector((1, 0, 0))
    ribbon(m, path, [width] * len(path), tile, side=s, up=up)


def quad_uv(m, centre, normal, size, uvfn, spin=0.0, up=.6):
    n = Vector(normal).normalized(); x = n.orthogonal().normalized(); x = Matrix.Rotation(spin, 3, n) @ x; y = n.cross(x)
    c = Vector(centre); h = size / 2
    m.leaf([c - x * h - y * h, c + x * h - y * h, c + x * h + y * h, c - x * h + y * h],
           [uvfn(0, 0), uvfn(1, 0), uvfn(1, 1), uvfn(0, 1)], up)


def daisy3(m, base=(0, 0, 0), height=.36, lean=(.03, .01), seed=0, **kw):
    rnd = random.Random(seed); path = curve(base, height, lean, .012, 3, .004, rnd); spin = rnd.uniform(0, 180)
    card_on(m, path, height / 2, DAISY_CARD, spin); card_on(m, path, height / 2, DAISY_CARD, spin + rnd.uniform(75, 105))
    face = (along(path, 1)[1] + Vector((rnd.uniform(-.3, .3), rnd.uniform(-.3, .3), .6))).normalized()
    quad_uv(m, path[-1] + face * .004 - UP * .004, face, .062, rect_uv(DAISY_TOP), rnd.uniform(0, 6.3))


def buttercup3(m, base=(0, 0, 0), height=.3, lean=(.02, -.01), seed=0, **kw):
    rnd = random.Random(seed); path = curve(base, height, lean, .006, 3, .004, rnd); spin = rnd.uniform(0, 180)
    card_on(m, path, height / 2, BUTTERCUP_CARD, spin); card_on(m, path, height / 2, BUTTERCUP_CARD, spin + rnd.uniform(75, 105))
    for t, side in ((.93, -1), (.98, 1)):                                    # two blooms seen from above, on the card's forks
        p, d = along(path, t); s = Matrix.Rotation(math.radians(spin), 3, 'Z') @ Vector((1, 0, 0))
        c = p + s * side * height * .13 + UP * .01
        quad_uv(m, c, (s * side * .4 + UP).normalized(), .034, rect_uv(BUTTER_TOP), rnd.uniform(0, 6.3))


def foxglove3(m, base=(0, 0, 0), height=.75, lean=(.03, .015), seed=0, **kw):
    """The tall spike reads from every side: three cards round the stem."""
    rnd = random.Random(seed); path = curve(base, height, lean, .025, 4, .005, rnd); spin = rnd.uniform(0, 120)
    for k in range(3): card_on(m, path, height * .4, FOXGLOVE_CARD, spin + k * 60 + rnd.uniform(-8, 8))


def harebell3(m, base=(0, 0, 0), height=.3, lean=(.05, 0), seed=0, **kw):
    rnd = random.Random(seed); path = curve(base, height, lean, .015, 3, .004, rnd); spin = rnd.uniform(0, 180)
    card_on(m, path, height / 2, HAREBELL_CARD, spin); card_on(m, path, height / 2, HAREBELL_CARD, spin + rnd.uniform(70, 110))


def cattail3(m, heads, fans, height, seed, keep=()):
    """Leaf fans arching out round the stalks; `keep` = the original head faces [(pts, uvs)], kept as modelled.
    Each head gets a fresh stalk (about a texel thick) down to the ground and a short spike above."""
    rnd = random.Random(seed)
    for i in range(fans):
        az = i * 360 / fans + rnd.uniform(-20, 20); bowed = rnd.random() < .25
        L = height * (rnd.uniform(.55, .65) if bowed else rnd.uniform(.75, 1.08))
        fan_plane(m, Vector((math.cos(math.radians(az)) * .02, math.sin(math.radians(az)) * .02, -.01)), az, L, L * .2,
                  rnd.uniform(80, 88), rnd.uniform(95, 115) if bowed else rnd.uniform(12, 40), BLADE_FAN, rnd.uniform(-20, 20), 5, rnd.uniform(-.6, .6))
    for pts, uvs in keep: m.face(pts, uvs)
    for bottom, top in heads:
        ax = (top - bottom).normalized(); foot = Vector((bottom.x * .5, bottom.y * .5, -.01))
        m.tube([foot, foot.lerp(bottom, .5) + (bottom - foot).cross(UP).normalized() * .004, bottom], [.009, .008, .007], 4, STEM, cap_end=False)
        m.tube([top, top + ax * .07], [.005, .002], 4, STEM, cap_end=False)


def sedge3(m, fans, height, spread, seed, dry=.3):
    rnd = random.Random(seed)
    for i in range(fans):
        az = i * 360 / fans + rnd.uniform(-25, 25); r = spread * rnd.uniform(.2, 1); inner = 1 - r / spread
        L = height * rnd.uniform(.7, 1.05) * (.85 + .25 * inner)
        fan_plane(m, Vector((math.cos(math.radians(az)) * r, math.sin(math.radians(az)) * r, -.01)), az + rnd.uniform(-20, 20), L, L * .24,
                  rnd.uniform(76, 87), rnd.uniform(35, 85) * (1.2 - .4 * inner), SEDGE_FAN if rnd.random() < .55 + dry else BLADE_FAN,
                  rnd.uniform(-25, 25), 4, rnd.uniform(-.5, .5), .22)


def reed3(m, stems, height, seed, spread=.12):
    """Canes about a texel thick; each leaf one drooping plane carrying a pixel leaf; the plume crossed planes nodding over."""
    rnd = random.Random(seed); P = rect_uv(PLUME)
    for i in range(stems):
        a = rnd.uniform(0, math.tau); r = spread * rnd.random() ** .5
        b = Vector((math.cos(a) * r, math.sin(a) * r, -.01))
        H = height * rnd.uniform(.62, 1.05); lean = Vector((math.cos(a), math.sin(a), 0)) * H * rnd.uniform(.03, .14)
        path = curve(b, H, (lean.x, lean.y), H * rnd.uniform(.02, .05), 3, .008, rnd)
        m.tube(path, [.008, .007, .006, .005], 4, STEM, cap_end=False)
        for j in range(rnd.randint(3, 4)):
            t = .22 + .17 * j + rnd.uniform(-.03, .03)
            if t > .85: break
            p, d = along(path, t); az = math.degrees(a) + 180 * j + rnd.uniform(-50, 50); L = H * rnd.uniform(.24, .32)
            leaf_path = bend(p, az, L, rnd.uniform(25, 45), rnd.uniform(50, 85), 3, rnd.uniform(-15, 15))
            ribbon(m, leaf_path, [L * .5] * 4, REED_LEAF, up=.45, twist=rnd.uniform(-.4, .4))
        top = path[-1]; ax = (path[-1] - path[-2]).normalized()
        nod = (ax + Vector((math.cos(a), math.sin(a), 0)) * rnd.uniform(.5, 1.0) - UP * .2).normalized(); L = H * rnd.uniform(.13, .17)
        side = nod.cross(UP).normalized()
        for k in range(2):                                                   # two planes crossed along the plume's axis
            s = Matrix.Rotation(math.pi / 2 * k, 3, nod) @ side
            pts = [top - s * L / 2, top + nod * L - s * L / 2, top + nod * L + s * L / 2, top + s * L / 2]
            m.leaf(pts, [P(0, 0), P(1, 0), P(1, 1), P(0, 1)], .5)


def head_faces(name, tile):
    """The faces of a model on one half tile, as [(pts, uvs)], plus each connected group's (bottom, top) along its axis."""
    o = bpy.data.objects[name]; me = o.data; uv = me.uv_layers.active.data
    faces = []
    for p in me.polygons:
        u = sum(uv[l].uv.x for l in p.loop_indices) / p.loop_total; v = sum(uv[l].uv.y for l in p.loop_indices) / p.loop_total
        if (int(v * 4) * 4 + int(u * 4), int(v * 8) % 2) == tile:
            faces.append(([me.vertices[i].co.copy() for i in p.vertices], [uv[l].uv.copy() for l in p.loop_indices]))
    groups = []
    for f in faces:                                                          # single-link clusters of face centres
        c = sum(f[0], Vector()) / len(f[0])
        hit = [g for g in groups if min((c - q).length for q in g['c']) < .03]
        g = {'c': [c], 'f': [f]}
        for h in hit: g['c'] += h['c']; g['f'] += h['f']; groups.remove(h)
        groups.append(g)
    ends = []
    for g in groups:
        pts = [p for f in g['f'] for p in f[0]]
        lo = min(pts, key=lambda p: p.z); hi = max(pts, key=lambda p: p.z)
        ends.append((Vector((sum(p.x for p in pts) / len(pts), sum(p.y for p in pts) / len(pts), lo.z)),
                     Vector((hi.x, hi.y, hi.z))))
    return faces, ends


def spread_pads(name, s=1.1):
    """Push each lily pad's rim out by `s` about its centre, uvs unchanged: the cut-out edge (uv .88) then lands at the
    old rim size, stepped in pixels, and the smooth polygon edge falls in the clear margin. Pad faces are fans
    [mid, rim, rim]; run once per model (guarded)."""
    o = bpy.data.objects[name]
    if o.get('pads_spread'): return 0
    me = o.data; uv = me.uv_layers.active.data; n = 0
    for p in me.polygons:
        u = sum(uv[l].uv.x for l in p.loop_indices) / p.loop_total; v = sum(uv[l].uv.y for l in p.loop_indices) / p.loop_total
        if int(v * 4) * 4 + int(u * 4) != LILY_PAD or p.loop_total != 3: continue
        li = list(p.loop_indices); vi = list(p.vertices); mid, muv = me.vertices[vi[0]].co.copy(), uv[li[0]].uv.copy()
        for k in (1, 2):
            co = me.vertices[vi[k]].co; co.x = mid.x + (co.x - mid.x) * s; co.y = mid.y + (co.y - mid.y) * s
        n += 1
    o['pads_spread'] = True; me.update(); return n


def remap_floret(name):
    """Lily centres used the whole old FLORET half; point them at the LILY_CENTRE rectangle in HEADS (guarded)."""
    o = bpy.data.objects[name]
    if o.get('floret_moved'): return 0
    me = o.data; uv = me.uv_layers.active.data; n = 0
    for p in me.polygons:
        u = sum(uv[l].uv.x for l in p.loop_indices) / p.loop_total; v = sum(uv[l].uv.y for l in p.loop_indices) / p.loop_total
        if (int(v * 4) * 4 + int(u * 4), int(v * 8) % 2) != HEADS: continue
        for l in p.loop_indices:
            x, y = uv[l].uv.x * 128, uv[l].uv.y * 128
            uv[l].uv = ((96.5 + (x - 96.5) * 7 / 31) / 128, (56.5 + (y - 48.5) * 7 / 15) / 128)
        n += 1
    o['floret_moved'] = True; return n


def pass2_specs():
    """Second-pass models, sized to the 2026-12-09 ones they replace (same names and origins)."""
    P = lambda pts: [(x, y, h, {}) for x, y, h in pts]
    return {
        'FlowerDaisy': (daisy3, dict(height=.34, lean=(.03, .01), seed=3)),
        'FlowerButtercup': (buttercup3, dict(height=.3, lean=(.02, -.01), seed=4)),
        'FlowerFoxglove': (foxglove3, dict(height=.72, lean=(.03, .015), seed=5)),
        'FlowerHarebell': (harebell3, dict(height=.3, lean=(.05, 0), seed=6)),
        'FlowerDaisyCluster': (daisy3, P([(0, 0, .38), (.08, .04, .33), (-.07, .05, .3), (.04, -.07, .35), (-.08, -.05, .27), (.11, -.03, .24)]), 11),
        'FlowerButtercupCluster': (buttercup3, P([(0, 0, .33), (.08, .05, .28), (-.07, .04, .3), (.03, -.08, .26), (-.08, -.06, .24)]), 12),
        'FlowerFoxgloveCluster': (foxglove3, P([(0, 0, .78), (.12, .06, .62), (-.1, .07, .55), (.05, -.1, .5)]), 13),
        'FlowerHarebellCluster': (harebell3, P([(0, 0, .32), (.07, .05, .28), (-.06, .06, .26), (.05, -.07, .3), (-.08, -.04, .24)]), 14),
    }


def build_pass2():
    import types
    for name, spec in pass2_specs().items():
        at = tuple(bpy.data.objects[name].location)
        with Model(name, at) as m:
            if len(spec) == 3: clump(m, spec[0], spec[1], spec[2])
            else: spec[0](m, **spec[1])
    for name, fans, seed in (('Cattail', 7, 21), ('CattailTall', 8, 22)):
        at = tuple(bpy.data.objects[name].location)
        keep, ends = head_faces(name, CATTAIL_HEAD)
        height = max(t.z for b, t in ends)
        with Model(name, at) as m: cattail3(m, ends, fans, height, seed, keep)
    for name, fans, h, spread, seed in (('Sedge', 7, .8, .05, 23), ('SedgeTussock', 11, 1.3, .09, 24)):
        with Model(name, tuple(bpy.data.objects[name].location)) as m: sedge3(m, fans, h, spread, seed)
    for name, stems, h, spread, seed in (('Reed', 5, 1.56, .12, 25), ('ReedTall', 8, 2.12, .18, 26)):
        with Model(name, tuple(bpy.data.objects[name].location)) as m: reed3(m, stems, h, seed, spread)
    for name in ('WaterLily', 'WaterLilyPads'): print(name, 'pads', spread_pads(name), 'centres', remap_floret(name))


# ---------------------------------------------------------------- third pass (2026-12-14): waterside plants as pixel strips
# The atlas doubles to 256 px with every old texel kept as a 2 x 2 block, so every other model (flowers, ferns, mushrooms,
# lilies) looks exactly as before with the same uvs. Only the four waterside half tiles are repainted, at the new density:
#   (8, 0) cattail leaves, (8, 1) sedge leaves + culm, (4, 1) reed leaves: four strips of 64 x 8 px each (u along, v across)
#   (12, 0) stems: eight strips of 64 x 4 px; a stem card spends two strips (lower, upper), 128 px up its length.
# One leaf = one curved plane carrying one tapered pixel leaf, plane width = length / 8 (square texels, ~1-2.5 cm).
CAT_LEAVES, SEDGE_LEAVES, REED_LEAVES, STEMS = (RACHIS, 0), (RACHIS, 1), (FLEAF, 1), (STEM_TAN - 2, 0)   # 8, 8, 4, 12
CAT_STEM, REED_STEM, REED_STEM_DRY = (0, 1), (2, 3), (4, 5)                                              # strip pairs in STEMS


def strip_uv(th, k, rows):
    """uv function (u along, v across) for strip k (rows px tall) of half tile th in the 256 px atlas, half-texel inset."""
    t, h = th; x0 = (t % 4) * 64; y0 = (t // 4) * 64 + h * 32 + k * rows
    return lambda u, v: ((x0 + .5 + min(max(u, 0), 1) * 63) / 256, (y0 + .5 + min(max(v, 0), 1) * (rows - 1)) / 256)


def paint_pass3():
    img = bpy.data.images['vegetation_tex']; w, h = img.size
    px = np.array(img.pixels[:], np.float32).reshape(h, w, 4)
    if w == 128: px = px.repeat(2, 0).repeat(2, 1)          # same picture, twice the texels
    rs = np.random.RandomState(1216)
    J = lambda c, j=.04: np.clip(np.array(c, float) * rs.uniform(1 - j, 1 + j), 0, 255)

    def region(th):
        t, hh = th; return slice((t // 4) * 64 + hh * 32, (t // 4) * 64 + hh * 32 + 32), slice((t % 4) * 64, (t % 4) * 64 + 64)

    def blank():
        a = np.zeros((32, 64, 4)); a[..., :3] = np.array((64, 84, 44)) / 255; return a

    def dot(a, u, v, col, lo, hi):
        if lo <= v < hi and 0 <= u < 64: a[v, u, :3] = np.array(col) / 255; a[v, u, 3] = 1

    def leaf(a, k, rows, length, v0, drift, prof, base, tip=None, tipf=.8, start=0):
        """One leaf in strip k: centre line v0 + drift * f^2, width prof(f) px (rounded, so the edge steps)."""
        lo, hi = k * rows, k * rows + rows
        for u in range(start, start + length):
            f = (u - start) / max(length - 1, 1); n = max(1, int(round(prof(f))))
            c = lo + v0 + drift * f * f; v_first = int(math.floor(c - n / 2 + .5))
            col = np.array(base, float) * (.9 + .16 * f)
            if tip is not None and f > tipf: col = col + (np.array(tip) - col) * min(1, (f - tipf) / (1 - tipf) * 1.3)
            for j in range(n):
                shade = 1.1 if (j == 0 and n > 1) else (.88 if (j == n - 1 and n > 2) else 1)    # lit upper edge
                dot(a, u, v_first + j, J(col * shade), lo, hi)

    # ---- cattail: long flat straps, 3 px sheath, 2 px blade, 1 px stepped tip; blue-green, one browning
    a = blank()
    cat = lambda f: 3 if f < .05 else (2 if f < .5 else 1)
    leaf(a, 0, 8, 64, 3.5, 1.5, cat, (74, 100, 50))
    leaf(a, 1, 8, 62, 4.5, -2.0, cat, (66, 92, 48), tip=(120, 118, 66), tipf=.85)
    leaf(a, 2, 8, 64, 3.0, 2.5, lambda f: 3 if f < .06 else (2 if f < .58 else 1), (70, 96, 50))
    leaf(a, 3, 8, 60, 4.0, -1.0, cat, (78, 100, 50), tip=(156, 140, 84), tipf=.68)
    px[region(CAT_LEAVES)] = a

    # ---- sedge: narrower, yellower, arching grass-like leaves; one straw; a culm with dark spikelets at the top
    a = blank()
    sed = lambda f: 2 if f < .45 else 1
    leaf(a, 0, 8, 64, 3.5, 2.0, sed, (92, 112, 48), tip=(132, 128, 64), tipf=.82)
    leaf(a, 1, 8, 58, 4.0, -2.5, sed, (84, 104, 44))
    leaf(a, 2, 8, 62, 3.5, 1.5, sed, (150, 134, 82), tip=(170, 152, 98), tipf=.6)
    leaf(a, 3, 8, 64, 3.5, .5, lambda f: 1, (104, 114, 58))                                   # culm
    lo = 24
    for u0, side in ((42, -1), (47, 1), (51, -1), (55, 1), (58, -1), (61, 0)):                 # spikelets
        for du in range(3 if side else 3):
            for dv in ((0, 1) if not side else (0,)):
                v = lo + 4 + (side if side else dv)
                dot(a, u0 + du, v, J((122, 96, 60) if du < 2 else (150, 124, 78)), lo, lo + 8)
                if side and du < 2: dot(a, u0 + du, v + side, J((108, 84, 52)), lo, lo + 8)
    px[region(SEDGE_LEAVES)] = a

    # ---- reed: broad lance leaves, narrow at the sheath, widest a third along, long stepped taper; grey-green
    a = blank()
    lance = lambda wmax: (lambda f: 1 if f < .06 else min(wmax, 1 + (wmax - 1) * f / .25) if f < .5 else max(1, wmax - (wmax - 1) * (f - .5) / .42))
    leaf(a, 0, 8, 64, 3.5, 1.5, lance(4), (100, 120, 72))
    leaf(a, 1, 8, 60, 4.0, -1.5, lance(4), (106, 124, 76), tip=(146, 138, 90), tipf=.8)
    leaf(a, 2, 8, 64, 3.5, 2.0, lance(3), (96, 116, 70))
    leaf(a, 3, 8, 58, 4.0, -1.0, lance(4), (140, 132, 86), tip=(166, 150, 102), tipf=.55)
    px[region(REED_LEAVES)] = a

    # ---- stems, 4 px strips: lower half 2 px, upper half 2 then 1 px
    a = blank()

    def stem(k, base, w_of, nodes=None, node_col=None, top=None, top_px=0):
        lo = k * 4
        for u in range(64):
            n = w_of(u / 63); col = base
            if nodes and u % nodes in (0, 1) and u > 2: col = node_col
            if top is not None and u >= 64 - top_px: col, n = top, 1
            for j in range(n): dot(a, u, lo + 1 + j, J(np.array(col) * (1.08 if j == 0 and n > 1 else 1)), lo, lo + 4)
    two, upper = (lambda f: 2), (lambda f: 2 if f < .45 else 1)
    cane_lo, cane_hi = (lambda f: 2 if f < .6 else 1), (lambda f: 1)                                        # reeds are slimmer
    stem(0, (84, 106, 54), two); stem(1, (90, 110, 56), upper, top=(118, 98, 58), top_px=8)                 # cattail (spike)
    stem(2, (112, 122, 70), cane_lo, 13, (98, 104, 62)); stem(3, (120, 126, 74), cane_hi, 11, (104, 108, 64))   # reed
    stem(4, (156, 144, 98), cane_lo, 13, (136, 122, 84)); stem(5, (164, 150, 104), cane_hi, 11, (142, 128, 88))  # dry reed
    px[region(STEMS)] = a
    np.save(ROOT + r'\_atlas.npy', px)


def strip(m, path, width, U, side=None, twist=0.0, up=.5, roll=0.0):
    """A single-sided card along path, u by arc length, constant width."""
    n = len(path) - 1; L = [0.0]
    for i in range(n): L.append(L[-1] + (path[i + 1] - path[i]).length)
    edges = []
    for i, p in enumerate(path):
        d = (path[min(i + 1, n)] - path[max(i - 1, 0)]).normalized()
        s = side if side is not None else d.cross(UP)
        s = s - d * s.dot(d); s = s.normalized() if s.length > 1e-4 else d.orthogonal().normalized()
        if twist or roll: s = Matrix.Rotation(roll + twist * L[i] / L[-1], 3, d) @ s
        edges.append((p - s * width / 2, p + s * width / 2))
    for i in range(n):
        u0, u1 = L[i] / L[-1], L[i + 1] / L[-1]; (a0, b0), (a1, b1) = edges[i], edges[i + 1]
        m.leaf([a0, a1, b1, b0], [U(u0, 0), U(u1, 0), U(u1, 1), U(u0, 1)], up)


def leaf_strip(m, base, az, L, rise, droop, th, k, curl=0.0, twist=0.0, segs=6, roll=0.0):
    strip(m, bend(base, az, L, rise, droop, segs, curl), L / 8, strip_uv(th, k, 8), twist=twist, up=.5, roll=roll)


def stem_cards(m, path, pair, angle):
    """Two crossed cards up a stem; the lower half of the path uses the first strip, the upper half the second."""
    total = sum((path[i + 1] - path[i]).length for i in range(len(path) - 1)); w = total / 128 * 4
    mid = len(path) // 2
    for k in range(2):
        s = Vector((math.cos(angle + k * math.pi / 2), math.sin(angle + k * math.pi / 2), 0))
        strip(m, path[:mid + 1], w, strip_uv(STEMS, pair[0], 4), side=s, up=.4)
        strip(m, path[mid:], w, strip_uv(STEMS, pair[1], 4), side=s, up=.4)


def even_path(p0, p1, bow, segs=8):
    """segs+1 evenly spaced points from p0 to p1, bowed sideways by `bow` (a vector) at the middle."""
    return [p0.lerp(p1, i / segs) + bow * math.sin(math.pi * i / segs) for i in range(segs + 1)]


def cattail4(m, ends, keep, n_leaves, height, seed, clumps=((0, 0, .04),)):
    rnd = random.Random(seed); lean = rnd.uniform(0, 360)
    for pts, uvs in keep: m.face(pts, uvs)
    for bottom, top in ends:                                     # stalk through the kept head, spike above it
        ax = (top - bottom).normalized(); foot = Vector((bottom.x * .4, bottom.y * .4, -.01))
        bow = (bottom - foot).cross(UP).normalized() * rnd.uniform(-.015, .015)
        stem_cards(m, even_path(foot, top + ax * .09, bow, 8), CAT_STEM, rnd.uniform(0, math.pi))
    for i in range(n_leaves):
        cx, cy, r = rnd.choice(clumps); a = rnd.uniform(0, math.tau); rr = r * rnd.random() ** .5
        base = Vector((cx + math.cos(a) * rr, cy + math.sin(a) * rr, -.01))
        az = rnd.uniform(0, 360); bowed = rnd.random() < .22
        L = height * (rnd.uniform(.45, .65) if bowed else rnd.uniform(.62, 1.0))
        rise = rnd.uniform(78, 88) - 6 * math.cos(math.radians(az - lean))
        droop = rnd.uniform(70, 110) if bowed else rnd.uniform(6, 38)
        leaf_strip(m, base, az, L, rise, droop, CAT_LEAVES, rnd.choice((0, 0, 1, 2, 2, 3)), rnd.uniform(-25, 25), rnd.uniform(-.9, .9))


def sedge4(m, n_leaves, culms, height, spread, seed):
    rnd = random.Random(seed)
    for i in range(n_leaves + culms):
        a = rnd.uniform(0, math.tau); r = spread * rnd.random() ** .5; inner = 1 - r / spread
        base = Vector((math.cos(a) * r, math.sin(a) * r, -.01)); az = math.degrees(a) + rnd.uniform(-35, 35)
        if i >= n_leaves:                                         # flowering culm, upright, above the leaves
            leaf_strip(m, base, az, height * rnd.uniform(.85, 1.0), rnd.uniform(80, 87), rnd.uniform(12, 30), SEDGE_LEAVES, 3,
                       rnd.uniform(-10, 10), rnd.uniform(-.5, .5), 5)
            continue
        L = height * rnd.uniform(.55, 1.0) * (.85 + .2 * inner)
        leaf_strip(m, base, az, L, rnd.uniform(62, 84), rnd.uniform(55, 125) * (1.15 - .35 * inner), SEDGE_LEAVES,
                   2 if rnd.random() < .2 else rnd.choice((0, 1)), rnd.uniform(-30, 30), rnd.uniform(-.8, .8))


def reed4(m, stems, height, seed, spread=.12):
    rnd = random.Random(seed); P = rect_uv(PLUME)
    for i in range(stems):
        a = rnd.uniform(0, math.tau); r = spread * rnd.random() ** .5; dry = rnd.random() < .2
        b = Vector((math.cos(a) * r, math.sin(a) * r, -.01)); out = Vector((math.cos(a), math.sin(a), 0))
        H = height * rnd.uniform(.66, 1.0); top = b + UP * H + out * H * rnd.uniform(.04, .13)
        path = even_path(b, top, out.cross(UP) * rnd.uniform(-.03, .03) + out * H * .02, 8)
        stem_cards(m, path, REED_STEM_DRY if dry else REED_STEM, rnd.uniform(0, math.pi))
        for j in range(rnd.randint(4, 6)):                       # leaves from the nodes, alternating sides
            t = .14 + .13 * j + rnd.uniform(-.03, .03)
            if t > .84: break
            p, d = along(path, t); az = math.degrees(a) + 180 * j + rnd.uniform(-55, 55); L = H * rnd.uniform(.2, .28)
            leaf_strip(m, p, az, L, rnd.uniform(22, 45), rnd.uniform(55, 95), REED_LEAVES,
                       3 if dry else rnd.choice((0, 1, 2)), rnd.uniform(-20, 20), rnd.uniform(-.6, .6), 5,
                       rnd.choice((-1, 1)) * math.radians(rnd.uniform(35, 65)))     # rolled: a flat leaf seen edge-on reads as a line
        ax = (path[-1] - path[-2]).normalized()                   # plume (unchanged look): two crossed planes nodding over
        nod = (ax + out * rnd.uniform(.5, 1.0) - UP * .2).normalized(); L = H * rnd.uniform(.13, .17); side = nod.cross(UP).normalized()
        for k in range(2):
            s = Matrix.Rotation(math.pi / 2 * k, 3, nod) @ side
            m.leaf([top - s * L / 2, top + nod * L - s * L / 2, top + nod * L + s * L / 2, top + s * L / 2], [P(0, 0), P(1, 0), P(1, 1), P(0, 1)], .5)


def build_pass3():
    at = lambda n: tuple(bpy.data.objects[n].location)
    for name, n, seed, clumps in (('Cattail', 18, 31, ((0, 0, .05),)),
                                  ('CattailTall', 32, 32, ((0, 0, .07), (.14, .05, .05), (-.08, .12, .045)))):
        keep, ends = head_faces(name, CATTAIL_HEAD); H = max(t.z for b, t in ends)
        with Model(name, at(name)) as m: cattail4(m, ends, keep, n, H, seed, clumps)
    for name, n, c, H, sp, seed in (('Sedge', 34, 4, .69, .05, 33), ('SedgeTussock', 60, 7, 1.07, .09, 34)):
        with Model(name, at(name)) as m: sedge4(m, n, c, H, sp, seed)
    for name, n, H, sp, seed in (('Reed', 5, 1.56, .12, 35), ('ReedTall', 8, 2.02, .18, 36)):
        with Model(name, at(name)) as m: reed4(m, n, H, seed, sp)
