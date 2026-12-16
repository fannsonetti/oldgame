"""Helpers for Primal's surface deposits. exec() in the live Blender after Environment/environment_lib.py and cacti_rocks.py.

A deposit keeps the rocks' contract: one part 'Rock', one material, flat facets, box-projected at 64 texels a metre, vertex colour tint,
open underside .3 m below the ground. Instead of a repeating 64x64 tile each deposit has its own texture: every texel knows its place on
the stone in 3D and is painted from that, so beds, veins and stains run unbroken round every corner and look the same from all sides.
Face tags (Part.m) say what a face is while building: 0 = host rock, others index Deposit.tags. They are reset to slot 0 when baked.
"""
import bmesh
from mathutils.bvhtree import BVHTree


class Deposit(Model):
    def __init__(self, name, at, tex, **info):
        super().__init__(name, at, 'Deposits', kind='Deposit', protoHeight=1, **info)
        self.tex, self.tags = tex, [dict(kind='host', axis=UP)]
        if tex not in bpy.data.images: bpy.data.images.new(tex, 4, 4)
        self.p = self.part('Rock', tex)

    def rock(self, solids, tris=76, tops=1., low=-.3, kind='host'):
        """rock_mesh from cacti_rocks.py; kind other than 'host' gives the solids a tag of their own (a vein rib, a lens)."""
        n = len(self.p.m); rock_mesh(self, self.tex, solids, tris, low, tops)
        t = 0 if kind == 'host' else self.tag(kind)
        self.p.m[n:] = [t] * (len(self.p.m) - n)

    def tag(self, kind, axis=UP, **kw): self.tags.append(dict(kind=kind, axis=Vector(axis).normalized(), **kw)); return len(self.tags) - 1

    def seat(self, yaw, elev, aim=(0, 0, .25)):
        """The point and normal where a ray from that side meets the rock."""
        d = yaw_dir(yaw, elev); bvh = BVHTree.FromPolygons(self.p.v, self.p.f)
        hit, n, _, _ = bvh.ray_cast(Vector(aim) + d * 6, -d)
        return hit, (n if n.dot(d) > 0 else -n)

    def convex(self, pts, kind, axis=UP, drop=None, flatten=6, **kw):
        """The convex hull of pts as flat facets. Facets facing `drop` (into the rock) are never built, nor anything wholly under ground."""
        bm = bmesh.new()
        for q in pts: bm.verts.new(q)
        r = bmesh.ops.convex_hull(bm, input=bm.verts[:]); junk = [v for v in bm.verts if not v.link_faces]
        bmesh.ops.delete(bm, geom=junk, context='VERTS')
        bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(flatten), verts=bm.verts[:], edges=bm.edges[:])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:]); bm.normal_update()
        mid = sum((v.co for v in bm.verts), Vector()) / len(bm.verts); t = self.tag(kind, axis, mid=mid, **kw)
        for f in bm.faces:
            n = f.normal
            if drop is not None and n.dot(drop) > .85: continue
            q = [v.co.copy() for v in f.verts]
            if max(v.z for v in q) < -.02: continue
            if n.dot(f.calc_center_median() - mid) < 0: q.reverse()
            sh = self.U(.9, 1.0)
            self.p.face(q, [(0, 0)] * len(q), [grey(sh * (.74 + .26 * min(1, max(0, v.z + .02) / .2))) for v in q], t)
        bm.free()

    def crystal(self, at, d, r, length, kind='crystal', sides=6, tip=.3, flat=1., spin=0., top=0., sink=.08, skew=0., foot=1., **kw):
        """A prism growing out of `at` along d. tip: share of the length taken by the point. top: radius left at the end (0 = a point)."""
        d = Vector(d).normalized(); x = d.orthogonal().normalized(); x = Quaternion(d, math.radians(spin)) @ x; y = d.cross(x); at = Vector(at)
        ring = lambda h, k: [at + d * h + (x * math.cos(a) + y * math.sin(a) * flat) * r * k for a in (math.tau * (i + .5) / sides for i in range(sides))]
        end = at + d * length + x * skew * r
        pts = ring(-sink, foot) + (ring(length * (1 - tip), 1) if tip < 1 else []) + (ring(length, top) if top else [end])
        self.convex(pts, kind, d, drop=-d, **kw)

    def lump(self, at, n, size, kind, points=9, sink=.42, turn=0., **kw):
        """An irregular nugget or nodule seated on the rock. size: (across, across, out along n) half sizes."""
        n = Vector(n).normalized(); x = Quaternion(n, math.radians(turn)) @ n.orthogonal().normalized(); y = n.cross(x); pts = []
        for i in range(points):
            z = 1 - 1.75 * (i + .5) / points; r = math.sqrt(1 - z * z); a = i * 2.39996 + self.U(-.35, .35); k = self.U(.66, 1.2)
            pts.append(Vector(at) + (x * math.cos(a) * r * size[0] + y * math.sin(a) * r * size[1] + n * (z + 1 - 2 * sink) * size[2]) * k)
        self.convex(pts, kind, n, drop=-n, flatten=12, **kw)

    def scatter(self, spots, size, kind, **kw):
        """Lumps where rays from (yaw, elevation[, scale]) meet the rock."""
        seats = [(self.seat(s[0], s[1]), s[2] if len(s) > 2 else 1) for s in spots]
        for (h, n), k in seats: self.lump(h, n, [v * k for v in size], kind, turn=self.U(0, 360), **kw)

    def block(self, at, half, rot=(0, 0, 0), kind='crystal', drop=None, **kw):
        """A cuboid (halite, galena). rot in degrees."""
        from mathutils import Euler
        M = Euler([math.radians(a) for a in rot]).to_matrix()
        pts = [Vector(at) + M @ Vector((x * half[0], y * half[1], z * half[2])) for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)]
        self.convex(pts, kind, M @ UP, drop=M @ Vector(drop) if drop else None, **kw)


# ================================================================ painting

def _hash(i, seed):
    i = i.astype(np.int64); h = (i[..., 0] * 73856093) ^ (i[..., 1] * 19349663) ^ (i[..., 2] * 83492791) ^ (seed * 2654435761)
    h = (h ^ (h >> 13)) * 1274126177 & 0xffffffff; h = (h ^ (h >> 16)) * 2246822519 & 0xffffffff
    return ((h ^ (h >> 15)) & 0xffff) / 65535.


class Texels:
    """Every painted texel: P position, U / V the step to the next texel right / up, N normal, E texels to the facet's edge, tag, xy."""
    def __init__(self, seed): self.seed = seed

    def noise(self, s, seed=0, P=None, stretch=(1, 1, 1)):
        """Smooth noise -1..1, s cells a metre."""
        q = (self.P if P is None else P) * s * np.array(stretch); i = np.floor(q); f = q - i; f = f * f * (3 - 2 * f); out = 0
        for c in range(8):
            o = np.array([c & 1, c >> 1 & 1, c >> 2 & 1]); out = out + _hash(i + o, self.seed + seed) * np.prod(np.where(o, f, 1 - f), -1)
        return out * 2 - 1

    def grit(self, px, seed=0):
        q = np.concatenate([self.xy // px, np.full((len(self.xy), 1), 7)], 1); return _hash(q, self.seed + seed) * 2 - 1

    def cells(self, size, seed=0, stretch=(1, 1, 1)):
        """Broken planes like the stone tiles: the number 0..1 of the nearest joint block, and how far the next one is."""
        q = self.P / size * np.array(stretch); i = np.floor(q); best = np.full(len(q), 9.); nxt = best.copy(); who = np.zeros(len(q))
        for x in (-1, 0, 1):
            for y in (-1, 0, 1):
                for z in (-1, 0, 1):
                    c = i + [x, y, z]; p = c + np.stack([_hash(c, self.seed + seed + k) for k in (1, 2, 3)], -1); d = np.abs(p - q).sum(-1); near = d < best
                    nxt = np.where(near, best, np.minimum(nxt, d)); who = np.where(near, _hash(c, self.seed + seed + 4), who); best = np.where(near, d, best)
        return who, (nxt - best) * size

    def line(self, f):
        """A line one texel wide where the field f(P) changes sign."""
        a = f(self.P) > 0; return (a != (f(self.P + self.U) > 0)) | (a != (f(self.P + self.V) > 0))

    def kind(self, k): return np.isin(self.tag, [i for i, t in enumerate(self.tags) if t['kind'] == k])


def mul(c, where, k):
    """Multiply the colour where a mask (or weight 0..1) applies."""
    w = np.asarray(where, float)[:, None]; c *= 1 + w * (np.array(k, float) - 1)


def mix(c, where, col, vary=None):
    """Lay a colour over; vary: per-texel brightness."""
    w = np.asarray(where, float)[:, None]; col = np.array(col, float) * np.ones_like(c)
    if vary is not None: col = col * np.asarray(vary)[:, None]
    c += w * (col - c)


def stone3d(T, base, var=.10, grit=.05, cracks=.12, size=.3, stretch=(1, 1, 1), crack=.66):
    """The look of the rock tiles in environment_textures.py: broken planes of tone, grit, a few one-texel fissures with a lit lip."""
    c = np.ones((len(T.P), 3)) * np.array(base, float); who, _ = T.cells(size, 10, stretch)
    c *= (1 + (who * 2 - 1) * var + T.grit(2, 1) * grit + T.grit(1, 2) * grit * .8 + T.noise(8, 3) * grit)[:, None]
    f = lambda P: T.noise(2.1, 5, P, stretch) + .35 * T.noise(6, 6, P, stretch); live = T.noise(3.2, 7) > .8 - cracks * 3 if cracks else np.zeros(len(T.P), bool)
    hit = T.line(f) & live; mul(c, T.line(lambda P: f(P + np.array([0, 0, 1 / PX]))) & live, 1.1); mul(c, hit, crack)
    return c


def beds(T, c, axis=(0, 0, 1), thick=.11, tones=(.9, 1.1), wobble=.03, seam=.74, only=None, seed=0):
    """Bedding: uneven layers across `axis`, dark one-texel seams. Returns each texel's layer number 0..1."""
    ax = np.array(Vector(axis).normalized()); f = lambda P: (P @ ax + T.noise(1.6, 20 + seed, P) * wobble) / thick
    def layer(P): v = f(P); v = v + .55 * np.sin(v * 1.7 + seed); return np.floor(v)
    L = layer(T.P); h = _hash(np.stack([L, L * 0, L * 0], -1), T.seed + seed); on = np.ones(len(L), bool) if only is None else only
    mul(c, on, 1); c *= np.where(on, tones[0] + (tones[1] - tones[0]) * h, 1)[:, None]
    mul(c, ((L != layer(T.P + T.U)) | (L != layer(T.P + T.V))) & on & (T.grit(2, 8) > -.7), seam)
    return h


def vein(T, n, d, w, warp=.07, seed=0, ragged=.7):
    """A mineral vein: a warped sheet through the stone, so it crosses every face it should. Returns mask, distance from its middle (m)."""
    n = np.array(Vector(n).normalized()); q = np.abs(T.P @ n - d + T.noise(1.8, 60 + seed) * warp + T.noise(6, 61 + seed) * warp * .3)
    return q < w * (1 + ragged * T.noise(3.5, 62 + seed)), q


def facets(T, c, where, base, streak=.08, edge=1.12, vary=.06, cloud=.0, tone=.16):
    """Crystal faces: a tone per facet, streaks along the crystal's own axis, a lit arris."""
    ax = np.array([list(t['axis']) for t in T.tags])[T.tag]; side = T.P - ax * (T.P * ax).sum(-1)[:, None]
    k = 1 + (_hash(np.stack([T.face, T.face * 0, T.face * 0], -1), T.seed) * 2 - 1) * tone
    k = k + (_hash(np.floor(side * 34), T.seed + 31) * 2 - 1) * streak + T.grit(1, 32) * vary + T.noise(7, 33) * cloud
    mix(c, where, base, k); mul(c, where & (T.E < 1.0), edge)


def bake(m, paint, width=256):
    """Unwrap m's one part into charts at exactly 64 texels a metre, paint every texel from its 3D position, save the texture."""
    p = m.p; tags = np.array(p.m); nf = len(p.f); V = [Vector(v) for v in p.v]; ax, sg, fn = [], [], []
    for f in p.f:
        n = Vector()
        for i in range(len(f)): n += V[f[i - 1]].cross(V[f[i]])
        n.normalize(); a = max(range(3), key=lambda i: abs(n[i])); ax.append(a); sg.append(1 if n[a] >= 0 else -1); fn.append(n)
    par = list(range(nf))
    def find(i):
        while par[i] != i: par[i] = par[par[i]]; i = par[i]
        return i
    edge = {}
    for i, f in enumerate(p.f):
        for a, b in zip(f, f[1:] + f[:1]):
            for j in edge.setdefault((min(a, b), max(a, b)), []):
                if (ax[i], sg[i], tags[i]) == (ax[j], sg[j], tags[j]): par[find(i)] = find(j)
            edge[(min(a, b), max(a, b))].append(i)
    flat = lambda i, v: np.array([(sg[i] * v.y, v.z), (-sg[i] * v.x, v.z), (sg[i] * v.x, v.y)][ax[i]]) * PX
    charts = {}
    for i in range(nf): charts.setdefault(find(i), []).append(i)
    boxes = []
    for k, fs in charts.items():
        q = np.array([flat(i, V[v]) for i in fs for v in p.f[i]]); lo = np.floor(q.min(0)).astype(int) - 1; hi = np.ceil(q.max(0)).astype(int) + 1; boxes.append((hi - lo, lo, fs))
    boxes.sort(key=lambda b: (-b[0][1], -b[0][0])); W = width
    def pack(boxes, W):                                           # lowest place each chart fits, over a skyline
        sky = np.zeros(W, int); spots = []
        for (w, h), lo, fs in boxes:
            tops = np.lib.stride_tricks.sliding_window_view(sky, w).max(1) if w <= W else np.array([9999]); x = int(tops.argmin()); spots.append((x, int(tops[x]))); sky[x:x + w] = tops[x] + h
        return sky.max(), spots
    while True:
        H, spots = pack(boxes, W)
        if H <= W or W >= 512: break
        W *= 2
    if W == 512 and H > 256:                                      # a few rows over half a sheet: look for an order that fits
        shuf = random.Random(1); best = (H, boxes, spots)
        for _ in range(600):
            b = sorted(boxes, key=lambda q: -q[0][1] * shuf.uniform(.6, 1.4)); h2, s2 = pack(b, W)
            if h2 < best[0]: best = (h2, b, s2)
            if h2 <= 256: break
        H, boxes, spots = best
    H = int(2 ** math.ceil(math.log2(max(H, 16))))
    score = np.full((H, W), -9.); face = np.full((H, W), -1)
    P = np.zeros((H, W, 3)); dU, dV = P.copy(), P.copy(); uvs = []
    plan = {}
    for ((w, h), lo, fs), (x0, y0) in zip(boxes, spots):
        for i in fs: plan[i] = (x0 - lo[0], y0 - lo[1], (x0, y0, w, h))
    for i, f in enumerate(p.f):
        ox, oy, (x0, y0, w, h) = plan[i]; q = np.array([flat(i, V[v]) for v in f]) + (ox, oy); uvs += [(a / W, b / H) for a, b in q]
        area = sum(q[j - 1][0] * q[j][1] - q[j][0] * q[j - 1][1] for j in range(len(q)))
        if abs(area) < 1e-6: continue
        xs, ys = np.meshgrid(np.arange(x0, x0 + w), np.arange(y0, y0 + h)); cx, cy = xs + .5, ys + .5; d = np.full(xs.shape, 9e9)
        for j in range(len(q)):
            a, b = q[j - 1], q[j]; e = b - a; l = math.hypot(*e)
            if l > 1e-6: d = np.minimum(d, ((e[0] * (cy - a[1]) - e[1] * (cx - a[0])) / l) * (1 if area > 0 else -1))
        n = fn[i]; a = ax[i]; s = sg[i]; o = V[f[0]]                # plane: the dropped axis from the two kept ones
        A, B = (cx - ox) / PX, (cy - oy) / PX; st = 1 / PX
        if a == 0: y, z = s * A, B; pos = np.stack([o.x - (n.y * (y - o.y) + n.z * (z - o.z)) / n.x, y, z], -1); u = (-n.y * s * st / n.x, s * st, 0); v = (-n.z * st / n.x, 0, st)
        elif a == 1: x, z = -s * A, B; pos = np.stack([x, o.y - (n.x * (x - o.x) + n.z * (z - o.z)) / n.y, z], -1); u = (-s * st, n.x * s * st / n.y, 0); v = (0, -n.z * st / n.y, st)
        else: x, y = s * A, B; pos = np.stack([x, y, o.z - (n.x * (x - o.x) + n.y * (y - o.y)) / n.z], -1); u = (s * st, 0, -n.x * s * st / n.z); v = (0, st, -n.y * st / n.z)
        new = d > score[y0:y0 + h, x0:x0 + w]; ys, xs = ys[new], xs[new]
        score[ys, xs] = d[new]; face[ys, xs] = i; P[ys, xs] = pos[new]; dU[ys, xs] = u; dV[ys, xs] = v
    ok = (face >= 0) & (score > -3); T = Texels(sum(map(ord, getattr(m, "pattern", m.tex)))); ys, xs = np.nonzero(ok)
    T.P, T.U, T.V, T.face, T.E, T.xy = P[ok], dU[ok], dV[ok], face[ok], np.maximum(score[ok], 0), np.stack([xs, ys], -1)
    T.N = np.array([tuple(n) for n in fn])[T.face]; T.tag = tags[T.face]; T.tags = m.tags
    img = np.ones((H, W, 3)) * 60.; img[ok] = np.clip(paint(T), 0, 255); img[~ok] = img[ok].mean(0)
    save_image(m.tex, img); p.uv = uvs; p.m = [0] * nf
    inside = (face >= 0) & (score > 0)
    m.info.update(texture=[W, H], resource=m.tex.replace('deposit_', '')); print('  texture', W, 'x', H, 'used %.0f%%' % (100 * inside.mean()), 'charts', len(boxes), 'facets', nf)
