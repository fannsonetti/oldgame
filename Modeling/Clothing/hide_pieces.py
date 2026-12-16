"""Primitive Age I hide set. One function per piece; each takes a body (bind pose) and returns its object.
Every number is relative to the body's own joints so both bodies (and later the other four) fit.
Layer offsets off the skin: leggings .012-.03 | torso wrap .02-.06 (over the leggings' top) |
footwraps .015-.035 | forearm wraps .014-.03 | cap .02."""
import math, random
import bpy, bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import hide_lib as H


def _key(body):
    """Body landmarks used by every piece."""
    k = {}
    k['cy'] = H.J(body, 'Chest').y
    k['arm'] = H.J(body, 'UpperArm.L').z - .16          # under the armpit
    k['waist'] = H.J(body, 'Hips', tail=True).z
    k['hip'] = H.J(body, 'Hips').z
    k['neck'] = H.J(body, 'Neck').z
    k['sx'] = H.J(body, 'UpperArm.L').x                 # shoulder joint
    k['h'] = H.J(body, 'Head', tail=True).z / 1.643     # body height scale (male Avg = 1)
    return k


def _torso_pt(body, k, a, z, off):
    """Point on the torso at angle a (0 front, +pi/2 left side) and height z, `off` out from the skin."""
    d = Vector((math.sin(a), -math.cos(a), 0)); c = Vector((0, k['cy'], z))
    hit = H.bvh(body).ray_cast(c, d, 1.0)[0]
    return c, d, ((hit - c).length if hit else .12) + off


def _torso_rows(body, k, angs, zs, offs, hang=.03, under=None, gap=.008):
    """Rows round the torso at angles `angs`, heights zs[row][col], offsets offs[row][col]. Hollows (cleavage,
    the small of the back) are bridged as a stiff hide would, and the hide may hang at most `hang` in from
    the row above (it falls from the chest, it is not shrink-wrapped)."""
    m = len(angs)
    rows = [[list(_torso_pt(body, k, a, zr[i], orow[i])) for i, a in enumerate(angs)] for zr, orow in zip(zs, offs)]
    # hull: each point clears the widest skin in its own patch (half a column either side, half a row up and
    # down), so bulges between the sample rays never poke through
    bv = [(math.atan2(v.co.x, -(v.co.y - k['cy'])), v.co.z, math.hypot(v.co.x, v.co.y - k['cy']))
          for v in body.data.vertices if abs(v.co.x) < .35]
    for j, row in enumerate(rows):
        for i, (c, d, r) in enumerate(row):
            a = angs[i]; wa = math.pi / m * 1.1
            z0 = c.z; wz = .5 * abs(zs[min(j + 1, len(zs) - 1)][i] - zs[max(j - 1, 0)][i]) / (2 if 0 < j < len(zs) - 1 else 1) + .01
            far = [rb * math.cos(da) for ab, zb, rb in bv                       # measured along this column's direction
                   if abs(da := (ab - a + math.pi) % (2 * math.pi) - math.pi) < wa and abs(zb - z0) < wz]
            if far: row[i][2] = max(r, min(r + .04, max(far) * .97 + offs[j][i]))   # capped: arms never drag it out
    for row in rows:
        for _ in range(2):
            for i in range(m):
                row[i][2] = max(row[i][2], (row[i - 1][2] + row[(i + 1) % m][2]) / 2 - .008)
    for j in range(1, len(rows)):
        for i in range(m):
            rows[j][i][2] = max(rows[j][i][2], rows[j - 1][i][2] - hang)
    if under is not None:            # lie over the garment underneath: at least `gap` outside it along the same ray
        for row in rows:
            for p in row:
                hit = under.ray_cast(p[0], p[1], 1.0)[0]
                if hit: p[2] = max(p[2], (hit - p[0]).length + gap)
    return [[c + d * r for c, d, r in row] for row in rows]


def torso_wrap(body, seed=3):
    """One hide hung from two mismatched straps that grow out of its own top edge, laced shut through punched
    holes down a narrow slit on the left side, belted with a knotted thong, torn hem with leg-skin tails."""
    rnd = random.Random(seed); k = _key(body); s = k['h']
    tau = 2 * math.pi; slit, gap = tau / 4, .05            # slit centre (left side) and half-gap in radians
    strap_deg = ((40, 64), (140, 116), (300, 324), (240, 216))   # left broad strap front/back, right narrow strap front/back
    extra = [math.radians(d) for pair in strap_deg for d in pair]
    angs = [tau * i / 16 for i in range(16) if i != 4 and all(abs((tau * i / 16 - e + math.pi) % tau - math.pi) > .14 for e in extra)]
    angs = sorted(angs + extra + [slit - gap, slit + gap]); A, B = angs.index(slit - gap), angs.index(slit + gap)
    m = len(angs)
    top_rise = lambda a: s * .14 * max(0, math.sin(a + .5)) ** 1.2 * abs(math.cos(a)) ** .6   # high on the left shoulder
    tilt = lambda a: -.04 * s * math.sin(a)                                                     # lower on the left hip
    hem = [k['hip'] - .01 * s + tilt(a) - rnd.uniform(0, .045) * s for a in angs]
    top = [k['arm'] - .10 * s * abs(math.sin(a)) ** 3 + top_rise(a) + rnd.uniform(-.018, .006) * s for a in angs]   # below the armpit at the sides
    fr = [0, .3, .55, .72, .86, 1.0]; belt = 3
    zs = [[top[i] + (hem[i] - top[i]) * f for i in range(m)] for f in fr]
    # snug over the chest; from the belt down it lies over the breeches' waistband (.009-.016 + their hull)
    offs = [[.008 + rnd.uniform(0, .003) for _ in angs] for _ in fr]
    for i in range(m):
        offs[2][i] = .014; offs[belt][i] = .022; offs[4][i] = .026; offs[5][i] = .03 + rnd.uniform(0, .006)
    under = bpy.data.objects.get(body.name + '_HideBreeches')
    if under:
        ub = bmesh.new(); ub.from_mesh(under.data); under = BVHTree.FromBMesh(ub); ub.free()
    rows = _torso_rows(body, k, angs, zs, offs, under=under)
    col = lambda a: min(range(m), key=lambda i: abs((angs[i] - a + math.pi) % tau - math.pi))
    straps = [([col(math.radians(d)) for d in strap_deg[0]], [col(math.radians(d)) for d in strap_deg[1]]),
              ([col(math.radians(d)) for d in strap_deg[2]], [col(math.radians(d)) for d in strap_deg[3]])]
    strap_cols = {c for f, b in straps for c in f + b}

    def strap_path(pf, pb):
        """Over the shoulder from a front top-edge point to a back one, on the skin."""
        pf, pb = Vector(pf), Vector(pb); path = [pf]
        c0 = Vector(((pf.x + pb.x) / 2, k['cy'], k['arm'] + .02))
        af = math.atan2(pf.y - c0.y, pf.z - c0.z); ab = math.atan2(pb.y - c0.y, pb.z - c0.z)
        for t in (.15, .3, .45, .6, .75, .88):
            a = af + (ab - af) * t; d = Vector((0, math.sin(a), math.cos(a)))
            c = Vector((pf.x + (pb.x - pf.x) * t, c0.y, c0.z))
            hit = H.bvh(body).ray_cast(c, d, .35)[0] or c + d * .1
            path.append(H.surf(body, hit + d * .012, .012 + rnd.uniform(0, .003))[0])   # off the nearest skin, never inside
        return path + [pb]

    def build(bm):
        vr = H.loft(bm, rows, skip=(A,))                      # the faces between A and B stay open: the slit
        for front, back in straps:                            # straps share the top-edge vertices: one piece of hide
            H.loft(bm, [strap_path(rows[0][f], rows[0][b]) for f, b in zip(front, back)], closed=False)
        for i, ln in ((col(math.radians(140)), .14), (col(math.radians(320)), .1)):   # leg-skin tails at two corners
            a, b = vr[-1][i], vr[-1][(i + 1) % m]
            mid = (a.co + b.co) / 2; out = (mid - Vector((0, k['cy'], mid.z))).normalized()
            tip = mid + Vector((0, 0, -ln * s)) + out * .028
            bm.faces.new((b, a, bm.verts.new(tip + (a.co - b.co) * .2), bm.verts.new(tip - (a.co - b.co) * .1)))
        for row, sign, chance, ln in ((-1, -1, .55, .045), (0, 1, .3, .02)):        # torn tatters and nicks
            for i in range(m):
                if i == A or rnd.random() > chance or (row == 0 and (i in strap_cols or (i + 1) % m in strap_cols)): continue
                a, b = vr[row][i], vr[row][(i + 1) % m]
                p = a.co.lerp(b.co, rnd.uniform(.3, .7)); out = (p - Vector((0, k['cy'], p.z))).normalized()
                bm.faces.new((b, a, bm.verts.new(p + out * (.004 if sign < 0 else 0) + Vector((0, 0, sign * rnd.uniform(.4, 1) * ln * s)))))
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        H.clear(bm, body)
        H.rim(bm, body, .004)
    wrap = H.make('tmp_wrap', body, build); H.uv(wrap, 'hide')

    def laces(bm):
        # punched holes 1.2 cm in from each edge of the slit, taken from the panels themselves; X-laced, and every
        # end goes in through its hole (the thong is pulled tight, so it lies on the hide between holes)
        def at(jf, c):
            j0 = min(int(jf), len(rows) - 2); t = jf - j0
            return Vector(rows[j0][c]).lerp(Vector(rows[j0 + 1][c]), t)
        def out(p): return (p - Vector((0, k['cy'], p.z))).normalized()
        def hole(jf, edge, inner):
            e, q = at(jf, edge), at(jf, inner)
            p = e.lerp(q, min(1, .012 / max((q - e).length, 1e-4))); o = out(p)
            return p - o * .006, p + o * .004
        holes = [(hole(jf, A, A - 1), hole(jf + .12, B, B + 1)) for jf in (.15, .7, 1.25, 1.8, 2.35, 2.9)]
        for (a0, b0), (a1, b1) in zip(holes, holes[1:]):
            for p, q in ((a0, b1), (b0, a1)):
                mid = (p[1] + q[1]) / 2; mid += out(mid) * .003
                H.cord(bm, [p[0], p[1], mid, q[1], q[0]], .0035)
        (a0, b0) = holes[0]                                    # knotted at the top, two short ends hanging on the hide
        kn = (a0[1] + b0[1]) / 2 + out(a0[1]) * .006
        H.cord(bm, [a0[1], kn, b0[1]], .0035)
        H.cord(bm, [kn, kn + out(kn) * .002 + Vector((0, .004, -.045)) * s], .003)
        H.cord(bm, [kn, kn + out(kn) * .002 + Vector((0, -.006, -.03)) * s], .003)
        # belt thong lying on the belt row, knotted at the front right with two hanging ends
        bpts = []
        for i in range(m):
            p = Vector(rows[belt][i]); bpts.append(p + (p - Vector((0, k['cy'], p.z))).normalized() * .007)
        H.cord(bm, bpts + [bpts[0]], .0065, 4)
        kn = bpts[col(math.radians(330))]
        H.cord(bm, [kn, kn + Vector((-.006, -.012, -.05)) * s, kn + Vector((-.002, -.016, -.11)) * s], .0045)
        H.cord(bm, [kn, kn + Vector((.01, -.012, -.04)) * s, kn + Vector((.016, -.012, -.08)) * s], .0045)
    lc = H.make('tmp_laces', body, laces); H.uv(lc, 'thong')
    ob = H.join(body.name + '_HideWrap', [wrap, lc])
    ob['set'] = 'Hide'; ob['piece'] = 'Wrap'
    return ob


def _foot_rows(body, side, fr, n, off, z=.045):
    """Rings round a heel-to-toe axis just above the sole: the hide is wrapped under the foot as well."""
    an = H.J(body, 'Foot' + side); tip = H.J(body, 'Toes' + side, tail=True)
    heel = Vector((an.x, an.y + .045, z)); toe = Vector((tip.x, tip.y + .01, z))
    rows = []
    for f, o in zip(fr, off):
        c = heel.lerp(toe, f)
        pts = []
        for i in range(n):
            a = 2 * math.pi * i / n
            d = Vector((math.sin(a), 0, math.cos(a)))           # i=0 up (instep), n/2 under the sole
            hit = H.bvh(body).ray_cast(c, d, .07)[0]
            o_ = o(i) if callable(o) else o
            pts.append(hit + d * o_ if hit else H.surf(body, c + d * .05, o_)[0])   # rays up the ankle: nearest skin
        rows.append(pts)
    return rows, heel, toe


def _limb_rows(body, a, b, ts, n, offs, front=(0, -1, 0), jag=0.0, rnd=None, spiral=0.0, phase=0.0, skin=None):
    """Rows of n points round the segment a->b at fractions ts, each `offs[row]` off the widest skin in its own
    patch (so the wrap is snug but nothing pokes through). End rows can be torn (`jag`) and cut on a slant
    (`spiral`), as a wound strip of hide would end."""
    a, b = Vector(a), Vector(b); ax = (b - a); u = ax.normalized()
    f = Vector(front); f = (f - u * f.dot(u)).normalized(); sd = u.cross(f)
    pts = skin if skin is not None else [v.co for v in body.data.vertices]
    step = ax.length * (min(abs(t1 - t0) for t0, t1 in zip(ts, ts[1:])) if len(ts) > 1 else .1)
    rows = []
    for r, t in enumerate(ts):
        c = a + ax * t; row = []
        for i in range(n):
            ang = 2 * math.pi * i / n; d = f * math.cos(ang) + sd * math.sin(ang)
            hit = H.bvh(body).ray_cast(c, d, .25)[0]
            r0 = (hit - c).length if hit else .05
            near = [(q - c).dot(d) for q in pts if abs((q - c).dot(u)) < step * .6
                    and (q - c).dot(d) > 0 and ((q - c) - d * (q - c).dot(d) - u * (q - c).dot(u)).length < r0 * math.pi / n * 1.2]
            rr = max([r0] + [x for x in near if x < r0 + .03])
            o = offs[r](i, ang) if callable(offs[r]) else offs[r]
            p = c + d * (rr + o)
            if jag and r in (0, len(ts) - 1):
                p += u * ((-1 if r == 0 else 1) * rnd.uniform(0, jag) + spiral * math.cos(ang + phase))
            row.append(p)
        rows.append(row)
    return rows


def _binding(bm, rows, centres, f0, f1, tilt, r=.004, lift=.004, close=True):
    """A thong wound round a wrap, lying on it: per column, a point between rows f0..f1 (row index, fractional),
    slanted by `tilt` rows round the limb, pushed `lift` out from the limb axis."""
    n = len(rows[0]); out = []
    for i in range(n):
        jf = f0 + (f1 - f0) * .5 + tilt * math.cos(2 * math.pi * i / n)
        j0 = max(0, min(int(jf), len(rows) - 2)); t = jf - j0
        p = Vector(rows[j0][i]).lerp(Vector(rows[j0 + 1][i]), t)
        c = Vector(centres[j0]).lerp(Vector(centres[j0 + 1]), t)
        out.append(p + (p - c).normalized() * lift)
    H.cord(bm, out + [out[0]] if close else out, r, 3)
    return out


def footwraps(body, seed=7):
    """A hide bag round each foot (under the sole too) and a slim strip wound up the shin to mid-calf; one thong
    binds the ankle, one crosses under the arch, one winds the top of the shin strip."""
    rnd = random.Random(seed); s = _key(body)['h']
    parts = []
    for side, sx in (('.L', 1), ('.R', -1)):
        n = 8; fr = [0, .22, .5, .75, .95]
        rows, heel, toe = _foot_rows(body, side, fr, n, [lambda i: .009 + rnd.uniform(0, .004)] * 4 + [.008])
        an = H.J(body, 'Foot' + side); k0 = H.J(body, 'LowerLeg' + side)

        def foot(bm, rows=rows, heel=heel, toe=toe):
            vr = H.loft(bm, rows)
            for ring, tip in ((vr[0], heel + Vector((0, .03, .004))), (vr[-1], toe + Vector((0, -.02, -.006)))):
                t = bm.verts.new(H.surf(body, tip, .009)[0])          # gathered end, just off the heel / toe                              # gathered heel and toe ends
                for i in range(n): bm.faces.new((ring[i], ring[(i + 1) % n], t))
            H.clear(bm, body)
        fo = H.make('tmp_foot' + side, body, foot); H.uv(fo, 'smoked'); parts.append(fo)

        # shin strip: ankle to mid-shin, snug, top cut on a slant and torn
        ts = [-.035 / (k0.z - an.z), .16, .32, .5]          # just below the ankle bone up to mid-shin
        srows = _limb_rows(body, an, k0, ts, 8, [.016, .01, .009, .01], jag=.02 * s, rnd=rnd, spiral=.025 * s, phase=sx)
        cen = [an + (k0 - an) * t for t in ts]

        def shin(bm, srows=srows):
            H.loft(bm, srows); H.clear(bm, body); H.rim(bm, body, .003)
        sh = H.make('tmp_shin' + side, body, shin); H.uv(sh, 'hide'); parts.append(sh)

        def ties(bm, srows=srows, cen=cen, rows=rows, sx=sx):
            _binding(bm, srows, cen, .5, .9, .35)                 # ankle, slanted over the instep
            _binding(bm, srows, cen, 2.2, 2.6, -.3)               # top of the strip
            arch = rows[2]; c = sum(arch, Vector()) / n             # under the arch, round the bag
            loop = [p + (p - c).normalized() * .004 for p in arch]
            H.cord(bm, loop + [loop[0]], .004, 3)
            end = loop[1 if sx > 0 else n - 1]; o = (end - c).normalized()
            H.cord(bm, [end, end + o * .008 + Vector((0, -.004, -.02)) * s, end + o * .012 + Vector((0, -.006, -.035)) * s], .003)
        tt = H.make('tmp_fties' + side, body, ties); H.uv(tt, 'thong'); parts.append(tt)
    ob = H.join(body.name + '_HideFootwraps', parts)
    ob['set'] = 'Hide'; ob['piece'] = 'Footwraps'
    return ob


def armwraps(body, seed=11):
    """Snug strips of hide wound round each forearm, wrist to below the elbow; the left one longer.
    Two thongs per arm wind round the wrap itself; one tail hangs from the wrist binding."""
    rnd = random.Random(seed); s = _key(body)['h']
    parts = []
    for side, sx, t0 in (('.L', 1, .22), ('.R', -1, .4)):
        a = H.J(body, 'LowerArm' + side); b = H.J(body, 'Hand' + side)
        ts = [t0, t0 + (.88 - t0) * .35, t0 + (.88 - t0) * .7, .88]
        rows = _limb_rows(body, a, b, ts, 8, [.009, .007, .007, .008], front=(0, 0, 1), jag=.015 * s, rnd=rnd,
                          spiral=.02 * s, phase=1 + sx)
        cen = [a + (b - a) * t for t in ts]

        def wrap(bm, rows=rows):
            H.loft(bm, rows); H.clear(bm, body); H.rim(bm, body, .003)
        w = H.make('tmp_arm' + side, body, wrap); H.uv(w, 'hide'); parts.append(w)

        def ties(bm, rows=rows, cen=cen):
            _binding(bm, rows, cen, .35, .65, .25, r=.0035, lift=.003)
            loop = _binding(bm, rows, cen, 2.3, 2.6, -.2, r=.0035, lift=.003)
            p = loop[5]; H.cord(bm, [p, p + Vector((0, .004, -.04)) * s], .003)
        tt = H.make('tmp_aties' + side, body, ties); H.uv(tt, 'thong'); parts.append(tt)
    ob = H.join(body.name + '_HideArmWraps', parts)
    ob['set'] = 'Hide'; ob['piece'] = 'ArmWraps'
    return ob


def cap(body, seed=13):
    """Fitted skullcap: two hide halves sewn along an off-centre seam from brow to nape, following the skull.
    Torn brim at the brow, ears left free, a short nape flap, tie thongs from the brim below the ears."""
    rnd = random.Random(seed); s = _key(body)['h']
    hy = H.J(body, 'Head').y; crown = max(v.co.z for v in body.data.vertices)
    c = Vector((0, hy, (H.J(body, 'Head').z + crown) / 2))
    head = [v.co for v in body.data.vertices if v.co.z > H.J(body, 'Head').z - .02]
    n = 16
    def brim(az):
        f = math.cos(az)
        return math.radians(24 * f + 14 * (1 - abs(f)) + 3 * math.sin(az) - (14 if f < -.8 else 0))   # above the ears at the sides
    def fit(az, el, off, w):
        """Hug the skull: clear the furthest head point within `w` radians of this direction."""
        d = Vector((math.sin(az) * math.cos(el), -math.cos(az) * math.cos(el), math.sin(el)))
        h = H.bvh(body).ray_cast(c, d, .4)[0]; r0 = (h - c).length if h else .11
        near = [(q - c).dot(d) for q in head if (q - c).length > 1e-4 and (q - c).normalized().dot(d) > math.cos(w)]
        r = max([r0] + [x for x in near if x < r0 + .03])
        return c + d * (r + off)
    fr = [0, .2, .4, .6, .8, 1.0]; top = math.radians(80)
    rows = []
    for f in fr:
        row = []
        for i in range(n):
            az = 2 * math.pi * i / n; e = top + (brim(az) - top) * f
            if f == 1.0: e += math.radians(rnd.uniform(-4, 4))
            row.append(fit(az, e, .009 + rnd.uniform(0, .003), math.pi / n * 1.2))
        rows.append(row)
    apex = fit(0, math.radians(90), .009, .2)

    def build(bm):
        vr = H.loft(bm, rows)
        t = bm.verts.new(apex)
        for i in range(n): bm.faces.new((vr[0][(i + 1) % n], vr[0][i], t))
        for i in range(n):                                     # torn notches in the brim
            if rnd.random() < .35:
                a, b = vr[-1][i], vr[-1][(i + 1) % n]
                m = a.co.lerp(b.co, rnd.uniform(.3, .7)) + Vector((0, 0, -rnd.uniform(.01, .025) * s))
                bm.faces.new((b, a, bm.verts.new(m)))
        H.clear(bm, body); H.rim(bm, body, .003)
    hd = H.make('tmp_cap', body, build); H.uv(hd, 'hide')

    def ties(bm):
        # the sewn seam lies on the cap: a raised thong from the brow over the crown to the nape, a little off centre
        seam = [Vector(rows[j][1]).lerp(Vector(rows[j][0]), .7) for j in range(len(rows) - 1, -1, -1)] + \
               [Vector(rows[j][n // 2 + 1]).lerp(Vector(rows[j][n // 2]), .7) for j in range(len(rows))]
        seam = [p + (p - c).normalized() * .003 for p in seam]
        H.cord(bm, seam, .0045, 3)
        for i, ln in ((n // 4, .1), (3 * n // 4, .07)):         # ties from the brim below each ear
            p = Vector(rows[-1][i]) + (Vector(rows[-1][i]) - c).normalized() * .003
            H.cord(bm, [p, p + Vector((0, -.004, -ln * .5)) * s + (p - c).normalized() * .004, p + Vector((0, -.006, -ln)) * s], .0035)
    tt = H.make('tmp_capties', body, ties); H.uv(tt, 'thong')
    ob = H.join(body.name + '_HideCap', [hd, tt])
    ob['set'] = 'Hide'; ob['piece'] = 'Cap'
    return ob


def breeches(body, seed=17, mat=None, col='Hide', tiles=('smoked', 'patch', 'thong'), name='_HideBreeches',
             patch=True, legs_ts=((.2, .42, .62), (.2, .42, .55))):
    """Crude hide breeches: a pelvis tube that splits at a sewn crotch into two legs ending raggedly above the
    knee. Covers crotch and seat on its own (no loincloth needed); thong drawstring through holes at the waist.
    mat/col/tiles/name/patch/legs_ts let another set reuse the cut (the wood set's woven breeches)."""
    rnd = random.Random(seed); k = _key(body); s = k['h']
    tau = 2 * math.pi; n = 24; hn = n // 2 + 1               # pelvis columns; each leg takes half + the crotch
    angs = [tau * i / n for i in range(n)]
    hy = H.J(body, 'Hips').y
    down = H.bvh(body).ray_cast(Vector((0, hy, k['hip'] - .02)), Vector((0, 0, -1)), .4)[0]
    zc = down.z                                         # crotch height
    C = down + Vector((0, 0, -.012))
    # front of the crotch: the hide drapes over whatever stands furthest forward between the legs
    bulge = [v.co for v in body.data.vertices if abs(v.co.x) < .05 and v.co.y < hy and abs(v.co.z - zc) < .12]
    tip = min(bulge, key=lambda c: c.y) if bulge else down + Vector((0, -.08, 0))
    low = min((c.z for c in bulge if c.y < tip.y + .04), default=tip.z)
    Pf = Vector((0, tip.y - .014, min(low - .012, zc - .015)))
    top = k['waist'] - .015 * s
    zs = [top, top + (zc - top) * .4, top + (zc - top) * .75, zc + .02]
    offs = [.009, .013, .016, .016]
    rows = []
    for z, o in zip(zs, offs):
        rows.append([z + rnd.uniform(-.004, .004) * s if z == top else z for _ in angs])
    pts = _torso_rows(body, k, angs, [[z] * n if not isinstance(z, list) else z for z in rows],
                      [[o + rnd.uniform(0, .003) for _ in angs] for o in offs], hang=.015)
    pts[0] = [p + Vector((0, 0, rnd.uniform(-.006, .004) * s)) for p in pts[0]]   # uneven top edge
    legs = {}
    for side, sx, ts in (('.L', 1, legs_ts[0]), ('.R', -1, legs_ts[1])):     # hide: right leg cut shorter
        u = H.J(body, 'UpperLeg' + side); kn = H.J(body, 'LowerLeg' + side); ax = (kn - u).normalized()
        f = Vector((0, -1, 0)); f = (f - ax * f.dot(ax)).normalized(); o = Vector((sx, 0, 0)); o = (o - ax * o.dot(ax)).normalized()
        psis = [math.radians(-40 + j * 260 / (hn - 1)) for j in range(hn)] + [math.radians(270), math.radians(300)]
        leg_skin = [v.co for v in body.data.vertices if sx * v.co.x > .01 and kn.z - .05 < v.co.z < u.z + .1]
        lrows = []
        for r, t in enumerate(ts):
            c = u + (kn - u) * t; row = []
            for psi in psis:
                d = f * math.cos(psi) + o * math.sin(psi)
                hit = H.bvh(body).ray_cast(c, d, .3)[0] or c + d * .07
                p = hit + d * (.015 + rnd.uniform(0, .004))
                # snug but covering: clear the furthest skin of this leg (and the bulge, in front) near this ray
                src = leg_skin + (bulge if r == 0 and math.cos(psi) > .5 else [])
                proj = [(q - c).dot(d) for q in src
                        if (q - c).dot(d) > 0 and ((q - c) - d * (q - c).dot(d)).length < .04]
                if proj: p = c + d * max((p - c).dot(d), min((p - c).dot(d) + .05, max(proj) + .013))
                if r == len(ts) - 1: p += ax * rnd.uniform(0, .03) * s       # ragged hem
                if sx * p.x < .002: p.x = sx * .002                         # thighs touch: stay on this leg's side
                row.append(p)
            lrows.append(row)
        half = list(range(0, hn)) if sx > 0 else [0] + list(range(n - 1, n // 2 - 1, -1))
        legs[side] = ([pts[-1][i] for i in half] + [C, Pf], lrows)

    def build(bm):
        H.loft(bm, pts)                                          # pelvis
        for side, (ring0, lrows) in legs.items():
            vr = H.loft(bm, [ring0] + lrows)                     # crotch ring -> leg
            m_ = len(vr[-1])
            for i in range(m_):                                   # torn hem scraps
                if rnd.random() < .35:
                    a, b = vr[-1][i], vr[-1][(i + 1) % m_]
                    m = a.co.lerp(b.co, rnd.uniform(.3, .7)) + Vector((0, 0, -rnd.uniform(.015, .04) * s))
                    bm.faces.new((b, a, bm.verts.new(m)))
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)
        H.clear(bm, body)
        H.rim(bm, body, .004)
    ob_b = H.make('tmp_breech', body, build, col, mat); H.uv(ob_b, tiles[0])

    def patch_(bm):
        # a mismatched scrap sewn over the right thigh, a few mm proud, with thong stitches round its edge
        u = H.J(body, 'UpperLeg.R'); kn = H.J(body, 'LowerLeg.R'); ax = (kn - u)
        quad = []
        for t, psi in ((.26, 10), (.27, 75), (.46, 80), (.44, 5)):
            c = u + ax * t; f = Vector((0, -1, 0)); o = Vector((-1, 0, 0))
            d = (f * math.cos(math.radians(psi)) + o * math.sin(math.radians(psi))).normalized()
            hit = H.bvh(body).ray_cast(c, d, .3)[0]
            quad.append(hit + d * .019)
        bm.faces.new([bm.verts.new(q) for q in quad])
    ob_p = H.make('tmp_patch', body, patch_, col, mat) if patch else None
    if ob_p: H.uv(ob_p, tiles[1])

    def ties(bm):
        # drawstring on the top band, through two holes at the front and knotted with hanging ends
        band = [Vector(p) + (Vector(p) - Vector((0, k['cy'], p.z))).normalized() * .005 - Vector((0, 0, .014 * s)) for p in pts[0]]
        H.cord(bm, band[1:] + [band[0] + Vector((0, -.004, 0))], .0045, 3)
        kn = band[0] + Vector((0, -.008, 0))
        H.cord(bm, [band[1], kn, band[-1]], .0045, 3)
        H.cord(bm, [kn, kn + Vector((.008, -.006, -.06)) * s], .0035)
        H.cord(bm, [kn, kn + Vector((-.01, -.006, -.045)) * s], .0035)
    ob_t = H.make('tmp_bties', body, ties, col, mat); H.uv(ob_t, tiles[2])
    ob = H.join(body.name + name, [o for o in (ob_b, ob_p, ob_t) if o])
    ob['set'] = 'Hide'; ob['piece'] = 'Breeches'
    return ob
