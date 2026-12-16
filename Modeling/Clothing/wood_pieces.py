"""Age I wooden plate protection (v2): after the fiber set, before hide and fur. Wide plates carved to the body's
curve, lashed with pale plant-fibre cord onto fitted woven-fibre backing. Elbows, knees, armpits and the sides
of the waist stay plate-free (backing or bare) so the body still bends.
One function per piece, each relative to the body's own joints (bind pose) so both bodies (and the other four) fit.
Game slots (CharacterOutfit.Outfit, no armour layer exists yet): Chest + Shoulders -> HideVest,
Bracers -> HandWraps, LegGuards (woven breeches + thigh + shin plates) -> Leggings (worn instead of the
loincloth, so the breeches cover crotch and seat), Helmet -> Headband.
Run in Blender:  import wood_tex; wood_tex.paint(); import wood_pieces as W; W.build_all()"""
import math, random
import bpy, bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import hide_lib as H
import hide_test as HT
from hide_pieces import _key, _torso_rows, _limb_rows, _torso_pt, breeches as _breeches
import fiber_pieces as F

TILE = {'wood': (0, 0), 'wood2': (1, 0), 'cord': (0, 1), 'weave': (1, 1)}   # cord = fiber atlas 'braid' cell
COL = 'Wood'
SLOT = {'Chest': 'HideVest', 'Shoulders': 'HideVest', 'Bracers': 'HandWraps', 'LegGuards': 'Leggings',
        'Helmet': 'Headband'}
HT.ALLOW.update({'WChest': ('Spine', 'Chest'), 'WVest': ('Hips', 'Spine', 'Chest', 'Neck', 'Shoulder'),
                 'WShoulder': ('Shoulder', 'UpperArm'), 'WArm': ('LowerArm', 'LowerArmTwist'),
                 'WThigh': ('UpperLeg',), 'WHang': ('Hips', 'Spine', 'UpperLeg'), 'WShin': ('LowerLeg',), 'WHead': ('Head',)})
UP = Vector((0, 0, 1))


def _mat(): return H.material('Wood_MAT', 'wood_tex')


def _make(name, body, build): return H.make(name, body, build, COL, _mat())


def _suv(face, L, tile, uvs):
    col, row = TILE[tile]
    for lp, (u, v) in zip(face.loops, uvs):
        lp[L].uv = ((col * 64 + 1 + u) / 128, 1 - (row * 64 + 63 - v) / 128)


def cord(bm, pts, r=.0035, lumpy=.12): return F.braid(bm, pts, r, tile='braid', sides=3, lumpy=lumpy)


# ------------------------------------------------------------------------------------------------------------ plates
def prep(grid, body, t, cham=.2):
    """A plate from grid[r][c], its outer surface (rows top->bottom): corners cut, normals away from the body."""
    g = [[Vector(p) for p in row] for row in grid]; R, C = len(g), len(g[0])
    for (r, c), (rr, cc) in (((0, 0), (1, 1)), ((0, C - 1), (1, C - 2)), ((R - 1, 0), (R - 2, 1)), ((R - 1, C - 1), (R - 2, C - 2))):
        g[r][c] = g[r][c].lerp(g[rr][cc], cham)
    n = [[None] * C for _ in range(R)]
    for r in range(R):
        for c in range(C):
            v = (g[r][min(c + 1, C - 1)] - g[r][max(c - 1, 0)]).cross(g[min(r + 1, R - 1)][c] - g[max(r - 1, 0)][c]).normalized()
            if v.dot(g[r][c] - H.bvh(body).find_nearest(g[r][c])[0]) < 0: v = -v
            n[r][c] = v
    return {'g': g, 'n': n, 't': t}


def emit(bm, P, tile, rnd):
    """The plate as a solid `t` thick toward the body. UV: grain along the rows' direction (V), 64 px/m."""
    g, n, t = P['g'], P['n'], P['t']; R, C = len(g), len(g[0])
    O = [[bm.verts.new(p) for p in row] for row in g]
    I = [[bm.verts.new(g[r][c] - n[r][c] * t) for c in range(C)] for r in range(R)]
    L = F._uvl(bm)
    U = [0.]
    for c in range(C - 1): U.append(U[-1] + (g[R // 2][c + 1] - g[R // 2][c]).length)
    V = [0.]
    for r in range(R - 1): V.append(V[-1] + (g[r + 1][C // 2] - g[r][C // 2]).length)
    k = min(H.PX_PER_M, 60 / max(U[-1], V[-1]))
    u0 = rnd.uniform(0, max(0, 60 - U[-1] * k)); v0 = rnd.uniform(0, max(0, 60 - V[-1] * k))
    uv = lambda r, c: (u0 + U[c] * k, v0 + V[r] * k)
    for r in range(R - 1):
        for c in range(C - 1):
            q = [(r, c), (r, c + 1), (r + 1, c + 1), (r + 1, c)]
            _suv(bm.faces.new([O[a][b] for a, b in q]), L, tile, [uv(a, b) for a, b in q])
            _suv(bm.faces.new([I[a][b] for a, b in q[::-1]]), L, tile, [uv(a, b) for a, b in q[::-1]])
    per = [(0, c) for c in range(C)] + [(r, C - 1) for r in range(1, R)] + \
          [(R - 1, c) for c in range(C - 2, -1, -1)] + [(r, 0) for r in range(R - 2, 0, -1)]
    for p, q in zip(per, per[1:] + per[:1]):
        f = bm.faces.new((O[p[0]][p[1]], O[q[0]][q[1]], I[q[0]][q[1]], I[p[0]][p[1]]))
        a, b = uv(*p), uv(*q); _suv(f, L, tile, [a, b, (b[0], b[1] + 1), (a[0], a[1] + 1)])


def pt(P, rf, cf, lift=0.):
    """Point on a plate's outer face at fractional (row, col), lifted along its normal; and that normal."""
    g, n = P['g'], P['n']; R, C = len(g), len(g[0])
    rf = min(max(rf, 0), R - 1 - 1e-6); cf = min(max(cf, 0), C - 1 - 1e-6)
    r0, c0 = int(rf), int(cf); fr, fc = rf - r0, cf - c0
    bl = lambda A: (A[r0][c0] * (1 - fc) + A[r0][c0 + 1] * fc) * (1 - fr) + (A[r0 + 1][c0] * (1 - fc) + A[r0 + 1][c0 + 1] * fc) * fr
    nn = bl(n).normalized(); return bl(g) + nn * lift, nn


def stitch(bm, A, ra, ca, B, rb, cb, lift=.005, r=.003):
    """One lashing turn from plate A to plate B, bowed out over the gap (or over A's edge)."""
    a, na = pt(A, ra, ca, .002); b, nb = pt(B, rb, cb, .002)
    cord(bm, [a, (a + b) / 2 + (na + nb).normalized() * lift, b], r, lumpy=0)


def xstitch(bm, A, B, rf):
    """X lashing across the gap between A's last column and B's first, centred on row rf."""
    ca = len(A['g'][0]) - 1.4; d = .35
    stitch(bm, A, rf - d, ca, B, rf + d, .4); stitch(bm, A, rf + d, ca, B, rf - d, .4)


def edge_tie(bm, P, cf, top=True, back=.012):
    """A turn over the plate's top (or bottom) edge into the backing behind it."""
    R = len(P['g']); rr = .3 if top else R - 1.3; re = 0 if top else R - 1
    a, n = pt(P, rr, cf, .002); e, ne = pt(P, re, cf, .005); sg = 1 if top else -1
    e = e + UP * .004 * sg
    cord(bm, [a, e, e - ne * (P['t'] + back) - UP * .008 * sg], .003, lumpy=0)


def _grid_polys(datas, verts, polys):
    for d in datas:
        g = d['g']; R, C = len(g), len(g[0]); b = len(verts)
        verts += [p for row in g for p in row]
        polys += [(b + r * C + c, b + r * C + c + 1, b + (r + 1) * C + c + 1, b + (r + 1) * C + c) for r in range(R - 1) for c in range(C - 1)]


def _bvh(obs=(), datas=()):
    verts, polys = [], []
    for ob in obs:
        b = len(verts); verts += [v.co.copy() for v in ob.data.vertices]
        polys += [tuple(b + i for i in p.vertices) for p in ob.data.polygons]
    _grid_polys(datas, verts, polys)
    return BVHTree.FromPolygons(verts, polys)


def _tile(rnd): return 'wood' if rnd.random() < .6 else 'wood2'


# ----------------------------------------------------------------------------------------------------------- skinning
def skin_rigid(ob, body, key):
    """Nearest-skin weights (limited to `key`'s bones), then each loose part takes its own average: wood never bends."""
    HT.skin(ob, body, key)
    me = ob.data; par = list(range(len(me.vertices)))

    def root(x):
        while par[x] != x: par[x] = par[par[x]]; x = par[x]
        return x
    for e in me.edges: par[root(e.vertices[0])] = root(e.vertices[1])
    isl = {}
    for v in me.vertices: isl.setdefault(root(v.index), []).append(v)
    for vs in isl.values():
        acc = {}
        for v in vs:
            for g in v.groups: acc[g.group] = acc.get(g.group, 0) + g.weight
        top = sorted(acc.items(), key=lambda kv: -kv[1])[:3]; tot = sum(w for _, w in top) or 1
        idx = [v.index for v in vs]
        for g in ob.vertex_groups: g.remove(idx)
        for gi, w in top: ob.vertex_groups[gi].add(idx, w / tot, 'REPLACE')
    return ob


def _soft(ob, body, key, tile='weave'):
    H.uv(ob, TILE[tile]); HT.skin(ob, body, key); return ob


def _finish(ob, piece):
    ob['set'] = 'Wood'; ob['piece'] = piece; ob['slot'] = SLOT[piece]
    return ob


# -------------------------------------------------------------------------------------------------------------- chest
def _arc_angles(body, k, z, a0, a1, n):
    """n angles from a0 to a1 spaced evenly by distance round the torso at height z."""
    A = [a0 + (a1 - a0) * i / 80 for i in range(81)]
    P = [c + d * r for c, d, r in (_torso_pt(body, k, a, z, 0) for a in A)]
    acc = [0.]
    for p, q in zip(P, P[1:]): acc.append(acc[-1] + (q - p).length)
    out = []
    for j in range(n):
        t = acc[-1] * j / (n - 1); i = next(i for i in range(1, 81) if acc[i] >= t - 1e-9)
        f = (t - acc[i - 1]) / max(acc[i] - acc[i - 1], 1e-9); out.append(A[i - 1] + (A[i] - A[i - 1]) * f)
    return out


def chest(body, seed=41):
    """A sleeveless woven-fibre vest (collar to waist, wide woven straps over the shoulders) carries twelve carved
    plates: three over the chest lapped over three over the belly, three over the shoulder blades lapped over three
    over the lower back. Neighbouring plates are X-lashed across a finger-wide gap, upper rows stitched down over
    the lower, and every plate tied through to the vest at its free edge. Sides under the arms: vest only."""
    rnd = random.Random(seed); k = _key(body); s = k['h']; tau = 2 * math.pi
    sz = H.J(body, 'UpperArm.L').z
    pect = [v.co for v in body.data.vertices if abs(v.co.x) < .15 and k['arm'] - .1 < v.co.z < k['arm'] + .2]
    zmid = min(pect, key=lambda c: c.y).z - .055 * s          # under the bust / pectorals
    T = .011; GAP = T + .004

    # --- woven backing vest
    angs = [tau * i / 24 for i in range(24)]
    tops = [k['arm'] + .01 * s + (sz + .01 * s - k['arm']) * abs(math.cos(a)) ** 1.1 + rnd.uniform(-.004, .004) * s for a in angs]
    bots = [k['waist'] - .005 * s + rnd.uniform(-.006, .004) * s for a in angs]
    vrows = _torso_rows(body, k, angs, [[t + (b - t) * f for t, b in zip(tops, bots)] for f in (0, .33, .66, 1)],
                        [[.006] * 24] * 4, hang=.03)
    col = lambda a: min(range(24), key=lambda i: abs((angs[i] - a + math.pi) % tau - math.pi))

    def vest(bm):
        H.loft(bm, vrows); H.clear(bm, body); H.rim(bm, body, .004)
    vs = _make('tmp_vest', body, vest)

    def straps(bm):
        for sx in (1, -1):
            pf = vrows[0][col(sx * .6)]; pb = vrows[0][col(math.pi - sx * .6)]
            top = H.surf(body, Vector(((pf.x + pb.x) / 2, k['cy'], sz + .1)), .007)[0]
            pts = F._path(body, [pf, top, pb], 4, .012)
            H.strip(bm, pts, [H.surf(body, p)[1] for p in pts], .038 * s, .004)
        H.clear(bm, body, margin=.004)
    st = _make('tmp_straps', body, straps)
    under = _bvh([vs])

    def row(a0, a1, zat, ztop, zbot, under, rows=3):
        A = _arc_angles(body, k, zat, a0, a1, 13); out = []
        for i in range(3):
            sub = A[4 * i:4 * i + 5]; sub = [sub[0] + .045] + sub[1:-1] + [sub[-1] - .045]
            j0 = rnd.uniform(-.008, .006) * s; j1 = rnd.uniform(-.008, .006) * s
            zt = [ztop(a) + j0 for a in sub]; zb = [zbot(a) + j1 for a in sub]
            zs = [[zt[c] + (zb[c] - zt[c]) * j / (rows - 1) for c in range(5)] for j in range(rows)]
            out.append(prep(_torso_rows(body, k, sub, zs, [[GAP] * 5] * rows, hang=.04, under=under, gap=GAP), body, T))
        return out
    fl = row(-1.2, 1.2, zmid - .06 * s, lambda a: zmid + .02 * s,
             lambda a: k['waist'] + .025 * s + .012 * s * math.cos(2 * a), under)
    bl = row(math.pi - 1.1, math.pi + 1.1, k['arm'] - .08 * s, lambda a: k['arm'],
             lambda a: k['waist'] + .03 * s, under)
    under2 = _bvh([vs], fl + bl)
    fu = row(-1.3, 1.3, zmid + .04 * s, lambda a: sz - .005 * s - .07 * s * (abs(a) / 1.3) ** 2,
             lambda a: zmid - .01 * s, under2, rows=4)
    bu = row(math.pi - 1.15, math.pi + 1.15, sz - .08 * s, lambda a: sz - .03 * s - .05 * s * ((a - math.pi) / 1.15) ** 2,
             lambda a: k['arm'] - .03 * s, under2)
    plates = fl + bl + fu + bu

    def build(bm):
        for P in plates: emit(bm, P, _tile(rnd), rnd)
    pl = _make('tmp_plates', body, build)

    def ties(bm):
        for rowp in (fl, bl, fu, bu):
            R = len(rowp[0]['g'])
            for A, B in zip(rowp, rowp[1:]):
                for rf in ((R - 1) * .28, (R - 1) * .72): xstitch(bm, A, B, rf)
        for up, lo in ((fu, fl), (bu, bl)):                    # upper row stitched down over the lower
            for U in up:
                R = len(U['g'])
                for cf in (1., 3.):
                    a = pt(U, R - 1, cf)[0]
                    Lp, c = min(((L_, c_) for L_ in lo for c_ in range(5)), key=lambda lc: (lc[0]['g'][0][lc[1]] - a).length)
                    stitch(bm, U, R - 1.35, cf, Lp, 1.0, c, lift=.016)
        for U in fu + bu: edge_tie(bm, U, 2., top=True)
        for L_ in fl + bl: edge_tie(bm, L_, 2., top=False)
    tt = _make('tmp_lash', body, ties)
    parts = [skin_rigid(pl, body, 'WChest'), skin_rigid(tt, body, 'WChest'),
             _soft(vs, body, 'WVest'), _soft(st, body, 'WVest')]
    return _finish(H.join(body.name + '_WoodChest', parts), 'Chest')


# --------------------------------------------------------------------------------------------------------- shoulders
def shoulders(body, seed=43):
    """Three curved lames over each deltoid, the upper lapping the lower like shingles so the arm can lift,
    laced down two lines and hung from the vest strap by two cords."""
    rnd = random.Random(seed); s = _key(body)['h']; parts = []
    for side, sx in (('.L', 1), ('.R', -1)):
        a = H.J(body, 'UpperArm' + side); b = H.J(body, 'UpperArm' + side, tail=True)
        ax = (b - a).normalized(); o = Vector((sx, 0, 1.2)); outer = (o - ax * o.dot(ax)).normalized()
        n = 12; ref = _limb_rows(body, a, b, [.15], n, [0], front=(0, -1, 0))[0]; c15 = a + (b - a) * .15
        ic = max(range(n), key=lambda i: (ref[i] - c15).normalized().dot(outer))
        cols = [(ic + j) % n for j in range(-4, 5)]
        lames = []
        for (t0, t1), off in (((-.04, .2), .037), ((.15, .36), .026), ((.31, .52), .015)):
            rows = _limb_rows(body, a, b, [t0, (t0 + t1) / 2, t1], n, [off] * 3, front=(0, -1, 0))
            lames.append(prep([[r[i] for i in cols] for r in rows], body, .008))

        def build(bm, lames=lames):
            for P in lames: emit(bm, P, _tile(rnd), rnd)
        parts.append(skin_rigid(_make('tmp_lames' + side, body, build), body, 'WShoulder'))

        def ties(bm, lames=lames, a=a):
            for cf in (2.5, 5.5):
                pts = [pt(lames[0], .3, cf, .003)[0]]
                for i, P in enumerate(lames):
                    if i: pts.append(pt(P, 1.0, cf, .003)[0])
                    pts.append(pt(P, 1.7, cf, .003)[0])
                    if i < 2: pts.append(pt(P, 2, cf, .007)[0])        # over the lame's lower edge
                cord(bm, pts, .003, lumpy=0)
            hang = H.surf(body, Vector((a.x * .72, a.y, a.z + .075)), .014)[0]
            for cf in (2.5, 5.5): cord(bm, [pt(lames[0], .3, cf, .003)[0], pt(lames[0], 0, cf, .008)[0], hang], .0035)
            F.braid(bm, [hang + UP * .006, hang, hang - UP * .006], .008, tile='braid', sides=3, lumpy=.3)
        parts.append(skin_rigid(_make('tmp_lt' + side, body, ties), body, 'WShoulder'))
    return _finish(H.join(body.name + '_WoodShoulders', parts), 'Shoulders')


# ------------------------------------------------------------------------------------------------------- limb guards
def _lash(bm, body, a, b, t, n, covered, knot_at=None, only=None, over=None):
    """A cord round the limb at fraction t, over the plate where it covers, on the pad/skin elsewhere. `only`:
    the columns it runs through, in order (an open tie through the pad's edges where the limb meets its twin)."""
    ring = _limb_rows(body, a, b, [t], n, [covered], front=(0, -1, 0))[0]
    if over is not None:                   # lie on whatever is worn underneath (breeches, plate), never inside it
        ax = (b - a).normalized(); out = []
        for p in ring:
            c0 = a + ax * (p - a).dot(ax); d = (p - c0).normalized(); hit = over.ray_cast(c0, d, .3)[0]
            out.append(c0 + d * max((p - c0).length, (hit - c0).length + .0045) if hit else p)
        ring = out
    cord(bm, [ring[i] for i in only] if only else ring + [ring[0]], .0035)
    if knot_at is not None:
        p = ring[knot_at]; o = (p - (a + (b - a) * t)).normalized(); kn = p + o * .005
        cord(bm, [kn + UP * .005, kn, kn - UP * .005], .007, lumpy=.3)
        sd = o.cross(UP).normalized()
        for x in (.006, -.004): cord(bm, [kn, kn + o * .003 + sd * x - UP * .025, kn + o * .003 + sd * x * 2 - UP * .05], .003, lumpy=0)


def _guard(body, tag, a, b, cdir, n, half, ts, pad_ts, lash_ts, key, rnd, t=.009, skin=None, flare=0., open_tie=False,
           under=None):
    """`under`: a garment worn beneath (the woven breeches) that backs the plate instead of a pad."""
    """A plate carved round the `cdir` side of segment a->b over a woven pad a column wider, lashed round."""
    ax = (b - a).normalized(); cd = (cdir - ax * cdir.dot(ax)).normalized(); mid = (ts[0] + ts[-1]) / 2
    ref = _limb_rows(body, a, b, [mid], n, [0], front=(0, -1, 0), skin=skin)[0]; cm = a + (b - a) * mid
    ic = max(range(n), key=lambda i: (ref[i] - cm).normalized().dot(cd))
    cols = [(ic + j) % n for j in range(-half, half + 1)]; pcols = [(ic + j) % n for j in range(-half - 1, half + 2)]
    offp = .005 + .004 + t
    prow = _limb_rows(body, a, b, pad_ts, n, [.005] * len(pad_ts), front=(0, -1, 0), skin=skin)
    pad = [[r[i] for i in pcols] for r in prow]

    def bpad(bm): H.loft(bm, pad, closed=False); H.clear(bm, body); H.rim(bm, body, .003)
    po = _make('tmp_pad' + tag, body, bpad) if under is None else None
    pb = _bvh([po or under])
    rows = _limb_rows(body, a, b, ts, n, [offp + (flare if r == 0 else 0) for r in range(len(ts))], front=(0, -1, 0), skin=skin)
    grid = []
    for r in rows:                         # lie over the pad (H.clear may have pushed it out): >= t + 4 mm along the ray
        g = []
        for i in cols:
            p = r[i]; c0 = a + ax * (p - a).dot(ax); d = (p - c0).normalized()
            hit = pb.ray_cast(c0, d, .3)[0]
            g.append(c0 + d * max((p - c0).length, (hit - c0).length + t + .004) if hit else p)
        grid.append(g)
    P = prep(grid, body, t)

    def bp(bm): emit(bm, P, _tile(rnd), rnd)

    lift = {i: max((g[k_] - (a + ax * (g[k_] - a).dot(ax))).length for g in grid) for k_, i in enumerate(cols)}
    lift = {i: v - max((rows[j][i] - (a + ax * (rows[j][i] - a).dot(ax))).length for j in range(len(rows))) + offp
            for i, v in lift.items()}

    pl = _make('tmp_p' + tag, body, bp)
    over = _bvh([pl] + ([under] if under else []))

    def bc(bm):
        for j, tl in enumerate(lash_ts):
            _lash(bm, body, a, b, tl, n, lambda i, ang: lift.get(i, offp) + .004 if i in cols else .012,
                  knot_at=(ic + half + 1) % n if j == 0 else None, only=pcols if open_tie else None, over=over)
    return [skin_rigid(pl, body, key)] + ([_soft(po, body, key)] if po else []) +            [skin_rigid(_make('tmp_c' + tag, body, bc), body, key)], P, cols


def bracers(body, seed=47):
    """A long plate curved round the outer forearm from just below the elbow to the wrist bone, on a woven pad,
    lashed three times round. The inner forearm, elbow and wrist crease stay free."""
    rnd = random.Random(seed); parts = []
    for side, sx in (('.L', 1), ('.R', -1)):
        a = H.J(body, 'LowerArm' + side); b = H.J(body, 'Hand' + side)
        parts += _guard(body, 'arm' + side, a, b, Vector((sx, 0, .5)), 12, 3, [.06, .3, .55, .8, .93], [.04, .5, .96],
                        [.2, .55, .85], 'WArm', rnd)[0]
    return _finish(H.join(body.name + '_WoodBracers', parts), 'Bracers')


def _on_top(p, tree, body, gap):
    """p, moved out onto the garment `tree` (plus `gap`) if it lies beneath that garment's surface."""
    q, nrm, _, _ = tree.find_nearest(p); sk = H.bvh(body).find_nearest(p)[0]
    if (p - sk).length >= (q - sk).length + gap: return p
    return q + (nrm if nrm.dot(q - sk) >= 0 else -nrm) * gap


def legguards(body, seed=53):
    """Woven-fibre breeches (the hide breeches' cut: crotch and seat covered, knee-length legs, drawstring belt)
    carry the thigh plates: each plate is lashed round the breeches leg and hung from the belt by two cords
    that turn over its top edge, so it cannot slide down. Shin: a plate round the front of the shin on a woven
    pad, its top flared a little off the knee, lashed twice round the calf. Knee and ankle free."""
    rnd = random.Random(seed); k = _key(body); s = k['h']; parts = []
    br = _breeches(body, seed=seed, mat=_mat(), col=COL, tiles=(TILE['weave'], TILE['weave'], TILE['cord']),
                   name='_tmp_wbreech', patch=False, legs_ts=((.2, .42, .62), (.2, .42, .6)))
    HT.skin(br, body, 'Breeches'); parts.append(br)
    tree = _bvh([br]); belt_z = k['waist'] - .03 * s
    for side, sx in (('.L', 1), ('.R', -1)):
        a = H.J(body, 'UpperLeg' + side); b = H.J(body, 'LowerLeg' + side); c = H.J(body, 'Foot' + side)
        th, P, cols = _guard(body, 'th' + side, a, b, Vector((sx * 1.1, -1, 0)), 14, 3, [.24, .45, .66, .86], [],
                             [.4, .66], 'WThigh', rnd, t=.01, open_tie=True, under=br)
        parts += th

        def hang(bm, P=P):
            for cf in (1.6, 4.4):                                # two cords from the belt over the plate's top edge
                top, n = pt(P, 0, cf, .006); face = pt(P, .45, cf, .003)[0]
                ang = math.atan2(top.x, -(top.y - k['cy']))
                c0, d, r = _torso_pt(body, k, ang, belt_z, .012); bp = _on_top(c0 + d * r, tree, body, .006)
                path = [bp] + [_on_top(q, tree, body, .007) for q in F._path(body, [bp, top + n * .004], 4, .02)[1:-1]]
                cord(bm, path + [top + n * .004, face], .0035, lumpy=.1)
                cord(bm, [bp + UP * .006, bp, bp - UP * .006], .007, lumpy=.3)          # knot on the belt
        hg = _make('tmp_hang' + side, body, hang); HT.skin(hg, body, 'WHang'); parts.append(hg)   # stretches hip->thigh
        parts += _guard(body, 'sh' + side, b, c, Vector((sx * .25, -1, 0)), 12, 3, [.08, .3, .55, .8, .9], [.06, .5, .92],
                        [.34, .72], 'WShin', rnd, flare=.006)[0]
    return _finish(H.join(body.name + '_WoodLegGuards', parts), 'LegGuards')


# ------------------------------------------------------------------------------------------------------------ helmet
def helmet(body, seed=59):
    """Six carved gores round a woven cap, brow to near the crown, X-lashed to each other; a crown plate lapped
    over their tops and tied to each; a thick braided brow band and a chin cord. Face and ears open."""
    rnd = random.Random(seed); s = _key(body)['h']; tau = 2 * math.pi
    hz = H.J(body, 'Head').z; hy = H.J(body, 'Head').y; crown = max(v.co.z for v in body.data.vertices)
    c = Vector((0, hy, (hz + crown) / 2))
    head = [v.co for v in body.data.vertices if v.co.z > hz - .02]

    def fit(d, off, w=.15):
        d = Vector(d).normalized(); h = H.bvh(body).ray_cast(c, d, .4)[0]; r0 = (h - c).length if h else .11
        near = [(q - c).dot(d) for q in head if (q - c).length > 1e-4 and (q - c).normalized().dot(d) > math.cos(w)]
        return c + d * (max([r0] + [x for x in near if x < r0 + .03]) + off)
    dirn = lambda az, el: Vector((math.sin(az) * math.cos(el), -math.cos(az) * math.cos(el), math.sin(el)))
    eb = lambda az: math.radians(9 + 6 * math.sin(az) ** 2 - 12 * max(0, -math.cos(az)))   # brow, above ears, nape
    N = 16
    cap = [[fit(dirn(tau * i / N, e(tau * i / N)), .006) for i in range(N)]
           for e in (lambda az: eb(az) - .02, lambda az: eb(az) + .4, lambda az: .8, lambda az: 1.2)]

    def bcap(bm): H.loft(bm, cap); H.clear(bm, body); H.rim(bm, body, .003)
    gores = []
    for gi in range(6):
        azc = tau * gi / 6; azs = [azc - math.radians(27), azc, azc + math.radians(27)]
        gores.append(prep([[fit(dirn(az, eb(az) + (1.12 - eb(az)) * f), .021) for az in azs] for f in (0, .33, .66, 1)],
                          body, .008, cham=.25))
    cr = prep([[fit((u, v, 1), .034) for u in (-.55, 0, .55)] for v in (.55, 0, -.55)], body, .008, cham=.3)

    def build(bm):
        for P in gores + [cr]: emit(bm, P, _tile(rnd), rnd)

    def ties(bm):
        for A, B in zip(gores, gores[1:] + gores[:1]):
            for rf in (.9, 1.9): xstitch(bm, A, B, rf)
        for P in gores:
            a = pt(P, 2.7, 1)[0]
            r_, c_ = min(((r_, c_) for r_ in range(3) for c_ in range(3)), key=lambda q: (cr['g'][q[0]][q[1]] - a).length)
            stitch(bm, P, 2.6, 1, cr, r_ * .7 + .3, c_ * .7 + .3, lift=.016)
        band = [fit(dirn(tau * i / 24, eb(tau * i / 24) + .04), .031) for i in range(24)]
        F.braid(bm, band + [band[0]], .007, tile='braid', sides=3, lumpy=.3)
        fr = [v for v in head if v.y < hy - .05]
        chin = min(fr, key=lambda v: v.z) if fr else Vector((0, hy - .09, hz))
        for sx in (1, -1):
            p0 = band[6 if sx > 0 else 18]
            ctrl = [p0, Vector((sx * .07 * s, (p0.y + chin.y) / 2, (p0.z + chin.z) / 2)), chin + Vector((0, .02, -.012))]
            cord(bm, F._path(body, ctrl, 3, .008), .003, lumpy=0)
    parts = [skin_rigid(_make('tmp_gores', body, build), body, 'WHead'), _soft(_make('tmp_cap', body, bcap), body, 'WHead'),
             skin_rigid(_make('tmp_hl', body, ties), body, 'WHead')]
    return _finish(H.join(body.name + '_WoodHelmet', parts), 'Helmet')


def build_all(bodies=('Male_Body_Avg', 'Female_Body_Avg')):
    for o in [o for o in bpy.data.collections[COL].objects] if COL in bpy.data.collections else []:
        bpy.data.objects.remove(o)                      # v1 pieces (shin guards were renamed)
    out = []
    for name in bodies:
        body = bpy.data.objects[name]
        out += [fn(body) for fn in (chest, shoulders, bracers, legguards, helmet)]
    return out
