"""Age I woven fiber & thatch set: after the starting loincloth / covering, before wood and hide protection.
Plant-made: rough plain-weave grass panels edged with darker bast, braided cords, tied knots, sparse thatch.
One function per piece, each relative to the body's own joints (bind pose) so both bodies (and the other four) fit.
Game slots (CharacterOutfit.Outfit): Top -> HideVest, Skirt -> Leggings, Sandals -> HideBoots,
WristWraps -> HandWraps, Headband -> Headband. Build order: skirt before top (the top lies over its waistband).
Run in Blender:  import fiber_pieces as F; F.build_all()"""
import math, random
import bpy, bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import hide_lib as H
import hide_test as HT
from hide_pieces import _key, _torso_rows, _limb_rows

TILE = {'weave': (0, 0), 'bast': (1, 0), 'braid': (0, 1), 'thatch': (1, 1)}
COL = 'Fiber'
SLOT = {'Top': 'HideVest', 'Skirt': 'Leggings', 'Sandals': 'HideBoots', 'WristWraps': 'HandWraps', 'Headband': 'Headband'}
HT.ALLOW.update({'Top': HT.ALLOW['Wrap'], 'Sandals': ('LowerLeg', 'Foot', 'Toes'),
                 'WristWraps': HT.ALLOW['ArmWraps'], 'Headband': ('Head',)})


def _mat(): return H.material('Fiber_MAT', 'fiber_tex')


def _make(name, body, build): return H.make(name, body, build, COL, _mat())


def _uv(ob, tile, faces=None): H.uv(ob, TILE[tile], faces)


def _uvl(bm): return bm.loops.layers.uv.get('UVMap') or bm.loops.layers.uv.new('UVMap')


def _set_uv(bm, face, tile, uvs):
    col, row = TILE[tile]; L = _uvl(bm)
    for lp, (u, v) in zip(face.loops, uvs):
        lp[L].uv = ((col * 64 + 1 + u) / 128, 1 - (row * 64 + 63 - v) / 128)


def braid(bm, pts, r=.0045, tile='braid', sides=4, lumpy=.18):
    """A cord along pts, UV'd lengthwise into its tile at the shared density. `lumpy` alternates the radius
    sample to sample (and turns the section), so a three-strand braid reads in silhouette as well as texture."""
    pts = [Vector(p) for p in pts]; n = len(pts)
    arc = [0.0]
    for a, b in zip(pts, pts[1:]): arc.append(arc[-1] + (b - a).length)
    k = min(H.PX_PER_M, 62 / max(arc[-1], 1e-4)); U = min(62, max(4, 2 * math.pi * r * H.PX_PER_M))
    rings = []; a = None
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized()
        a = t.orthogonal().normalized() if a is None else (a - t * a.dot(t)).normalized()   # parallel transport
        b = t.cross(a); rr = r * (1 + (lumpy if i % 2 else -lumpy)); tw = (i % 2) * math.pi / sides
        rings.append([bm.verts.new(p + (a * math.cos(2 * math.pi * j / sides + tw) + b * math.sin(2 * math.pi * j / sides + tw)) * rr)
                      for j in range(sides)])
    for i in range(n - 1):
        for j in range(sides):
            jn = (j + 1) % sides
            f = bm.faces.new((rings[i][j], rings[i][jn], rings[i + 1][jn], rings[i + 1][j]))
            _set_uv(bm, f, tile, [(U * j / sides, arc[i] * k), (U * (j + 1) / sides, arc[i] * k),
                                  (U * (j + 1) / sides, arc[i + 1] * k), (U * j / sides, arc[i + 1] * k)])
    return rings


def blades(bm, root, d, out, ln, w=.022, cards=2, spin=0.0):
    """A thatch tuft: `cards` crossed blade cards from `root` along `d`, bound end at the top of the thatch tile."""
    d = Vector(d).normalized(); out = Vector(out)
    for c in range(cards):
        ang = spin + math.pi * c / cards
        s = (out - d * out.dot(d)).normalized(); s = (s.cross(d) * math.cos(ang) + s * math.sin(ang)).normalized()
        tip = Vector(root) + d * ln
        vs = [bm.verts.new(v) for v in (root - s * w / 2, root + s * w / 2, tip + s * w * .2, tip - s * w * .3)]
        f = bm.faces.new(vs); W = w * H.PX_PER_M; Lp = min(62, ln * H.PX_PER_M); u0 = 6 + 18 * c
        _set_uv(bm, f, 'thatch', [(u0, 62), (u0 + W, 62), (u0 + W * .7, 62 - Lp), (u0 + W * .2, 62 - Lp)])


def _path(body, ctrl, steps, off):
    """Points along the control polyline, each laid `off` out from the nearest skin (ends kept exact)."""
    ctrl = [Vector(p) for p in ctrl]; out = [ctrl[0]]
    for a, b in zip(ctrl, ctrl[1:]):
        for t in range(1, steps + 1):
            p = a.lerp(b, t / steps)
            out.append(p if (t == steps and b is ctrl[-1]) else H.surf(body, p, off)[0])
    return out


def _finish(ob, body, piece):
    ob['set'] = 'Fiber'; ob['piece'] = piece; ob['slot'] = SLOT[piece]
    return ob


def _rig_space(ob, rig, dense=False):
    """Vertex positions in rig space; `dense` also samples across every face (a low-poly panel's flat middle)."""
    m = rig.matrix_world.inverted() @ ob.matrix_world; vs = [m @ v.co for v in ob.data.vertices]
    if not dense: return vs
    out = list(vs)
    for p in ob.data.polygons:
        q = [vs[i] for i in p.vertices]
        for a in range(len(q) - 2):                       # fan triangles, 6x6 barycentric grid each
            A, B, C = q[0], q[a + 1], q[a + 2]
            for i in range(7):
                for j in range(7 - i):
                    out.append(A + (B - A) * (i / 6) + (C - A) * (j / 6))
    return out


# ---------------------------------------------------------------------------------------------------------------- skirt
def skirt(body, seed=19):
    """Wrap-skirt of rough plain weave from the waist to mid-thigh, overlapping at the front right in an open
    slit (the legs stride through it); bast-edged hem with sparse thatch tufts tied into it; braided belt
    knotted at the front left with two hanging ends."""
    rnd = random.Random(seed); k = _key(body); s = k['h']; tau = 2 * math.pi
    cy = H.J(body, 'Hips').y
    down = H.bvh(body).ray_cast(Vector((0, cy, k['hip'] - .02)), Vector((0, 0, -1)), .4)[0]
    zc = down.z
    top = k['waist'] - .015 * s; hem0 = zc - .13 * s
    loin = bpy.data.objects.get('Loincloth_' + body.name)
    if loin: hem0 = min(hem0, min(p.z for p in _rig_space(loin, body.parent)) - .02 * s)   # covers the loincloth flap
    slit, gap = -.55, .05
    angs = sorted([a for a in (tau * i / 24 - math.pi for i in range(24)) if abs(a - slit) > gap + .06] + [slit - gap, slit + gap])
    m = len(angs); A = angs.index(slit - gap)
    hem = [hem0 + .02 * s * math.cos(a) + rnd.uniform(-.012, .01) * s for a in angs]
    fr = [0, .22, .5, .78, 1.0]; offs = [.010, .013, .016, .02, .024]
    zs = [[top + (hem[i] - top) * f for i in range(m)] for f in fr]
    # what the weave must hang over: body (arms excluded) and the loincloth
    src = [v.co for v in body.data.vertices if abs(v.co.x) < .3] + (_rig_space(loin, body.parent, True) if loin else [])
    pol = [(math.atan2(p.x, -(p.y - cy)), p.z, math.hypot(p.x, p.y - cy)) for p in src]
    R = []
    for j, f in enumerate(fr):
        row = []
        for i, a in enumerate(angs):
            z = zs[j][i]; wz = .6 * abs(zs[min(j + 1, len(fr) - 1)][i] - zs[max(j - 1, 0)][i]) / (2 if 0 < j < len(fr) - 1 else 1) + .01
            far = [rb * math.cos(da) for ab, zb, rb in pol
                   if abs(da := (ab - a + math.pi) % tau - math.pi) < .2 and abs(zb - z) < wz]
            row.append((max(far) if far else .1) + offs[j] + rnd.uniform(0, .003))
        R.append(row)
    for row in R:                                            # bridge hollows (between the legs, small of the back)
        for _ in range(8):
            for i in range(m): row[i] = max(row[i], (row[i - 1] + row[(i + 1) % m]) / 2 - .002)
    for j in range(1, len(R)):                               # hangs from the hips, never tucks back in
        for i in range(m): R[j][i] = max(R[j][i], R[j - 1][i] - .004)
    for j in range(2, len(R)):                               # the overlapping edge lies a little proud
        R[j][(A + 1) % m] += .006
    rows = [[Vector((0, cy, zs[j][i])) + Vector((math.sin(a), -math.cos(a), 0)) * R[j][i] for i, a in enumerate(angs)]
            for j in range(len(fr))]
    seg = {}

    def build(bm):
        H.loft(bm, rows[:3]); H.loft(bm, rows[2:], skip=(A,))      # closed to the hip, open slit below
        seg['loft'] = len(bm.faces)
        seg['hem'] = (2 * m + (m - 1), seg['loft'])              # the last (hem) band: bast edging
        for i in range(m):                                       # frayed fibre ends at the hem
            if i == A or rnd.random() > .35: continue
            a_, b_ = rows[-1][i], rows[-1][(i + 1) % m]
            p = a_.lerp(b_, rnd.uniform(.3, .7)); o = Vector((p.x, p.y - cy, 0)).normalized()
            bm.faces.new((bm.verts.new(b_), bm.verts.new(a_), bm.verts.new(p + o * .003 + Vector((0, 0, -rnd.uniform(.012, .025) * s)))))
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        seg['frayed'] = len(bm.faces)
        H.clear(bm, body); H.rim(bm, body, .004)
    sk = _make('tmp_skirt', body, build)
    _uv(sk, 'bast', range(0, seg['hem'][0])); _uv(sk, 'weave', range(seg['hem'][0], seg['loft']))
    _uv(sk, 'weave', range(seg['loft'], seg['frayed'])); _uv(sk, 'weave', range(seg['frayed'], len(sk.data.polygons)))

    def ties(bm):
        # braided belt on the waistband, knotted front left with two hanging ends
        bp = [Vector(rows[0][i]).lerp(Vector(rows[1][i]), .35) for i in range(m)]
        bp = [p + Vector((p.x, p.y - cy, 0)).normalized() * .008 for p in bp]
        ki = min(range(m), key=lambda i: abs(angs[i] - .45))
        braid(bm, bp[ki:] + bp[:ki + 1], .006)
        kn = bp[ki] + Vector((bp[ki].x, bp[ki].y - cy, 0)).normalized() * .006
        braid(bm, [kn + Vector((0, 0, .006)), kn, kn - Vector((0, 0, .008))], .01, lumpy=.3)        # the knot
        braid(bm, [kn, kn + Vector((.004, -.008, -.06)) * s, kn + Vector((.002, -.01, -.13)) * s], .0045)
        braid(bm, [kn, kn + Vector((.012, -.006, -.05)) * s, kn + Vector((.02, -.004, -.09)) * s], .0045)
        # sparse thatch: a few tufts tied into the hem band, never round the whole hem (not a grass skirt)
        for i in range(m):
            if i in (A, A + 1) or rnd.random() > .3: continue
            p = rows[-2][i].lerp(rows[-1][i], .75); o = Vector((p.x, p.y - cy, 0)).normalized()
            root = p + o * .006
            blades(bm, root, Vector((0, 0, -1)) + o * .22, o, rnd.uniform(.08, .12) * s, spin=rnd.uniform(0, 1))
            braid(bm, [root - Vector((0, 0, .004)) - o.cross(Vector((0, 0, 1))) * .012,
                       root + o * .004, root - Vector((0, 0, .004)) + o.cross(Vector((0, 0, 1))) * .012], .0035, lumpy=0)
    tt = _make('tmp_skirt_ties', body, ties)
    ob = H.join(body.name + '_FiberSkirt', [sk, tt])
    ob['hip_z'] = sum(r.z for r in rows[1]) / m; ob['hem_z'] = sum(hem) / m
    return _finish(ob, body, 'Skirt')


def skin_skirt(ob, body):
    """A skirt follows the hips at the waist and blends to the thighs toward the hem, split left/right by x;
    nearest-skin weights would tear it between the legs."""
    for g in list(ob.vertex_groups): ob.vertex_groups.remove(g)
    gh, gl, gr = (ob.vertex_groups.new(name=n) for n in ('Hips', 'UpperLeg.L', 'UpperLeg.R'))
    zh, ze = ob['hip_z'], ob['hem_z']
    for v in ob.data.vertices:
        t = max(0., min(1., (zh - v.co.z) / (zh - ze))) * .95
        xs = max(0., min(1., .5 + v.co.x / .14))
        gh.add([v.index], 1 - t, 'REPLACE')
        if t * xs > 1e-3: gl.add([v.index], t * xs, 'REPLACE')
        if t * (1 - xs) > 1e-3: gr.add([v.index], t * (1 - xs), 'REPLACE')
    mod = ob.modifiers.get('Armature') or ob.modifiers.new('Armature', 'ARMATURE'); mod.object = body.parent


# ------------------------------------------------------------------------------------------------------------------ top
def top(body, seed=5):
    """Sleeveless woven wrap round the chest to the belly, held up by a braided cord over each shoulder, the
    overlap at the front left tied shut with three short knotted cords. Darker bast weave binds the top edge
    and the hem; the hem frays. Lies over the skirt's waistband."""
    rnd = random.Random(seed); k = _key(body); s = k['h']; tau = 2 * math.pi
    slit, gap = .5, .035
    angs = sorted([a for a in (tau * i / 18 for i in range(18)) if abs((a - slit + math.pi) % tau - math.pi) > gap + .1]
                  + [slit - gap, slit + gap])
    m = len(angs); A = angs.index(slit - gap)
    tops = [k['arm'] + .035 * s * max(0, math.cos(a)) + .02 * s * max(0, -math.cos(a)) - .07 * s * abs(math.sin(a)) ** 2
            + rnd.uniform(-.01, .004) * s for a in angs]
    # the front edge clears the most forward point of the chest (the bust on the female body) by a hand's width
    chest = [v.co for v in body.data.vertices if abs(v.co.x) < .15 and k['arm'] - .1 < v.co.z < k['arm'] + .2]
    bust = min(chest, key=lambda c: c.y).z
    tops = [max(t, bust + .05 * s - .14 * s * (1 - max(0, math.cos(a))) ** .7) for t, a in zip(tops, angs)]
    hem = [k['waist'] - .06 * s + rnd.uniform(-.015, .008) * s for a in angs]
    fr = [0, .3, .6, .85, 1.0]
    zs = [[tops[i] + (hem[i] - tops[i]) * f for i in range(m)] for f in fr]
    offs = [[.008 + rnd.uniform(0, .003) for _ in angs] for _ in fr]
    for i in range(m): offs[3][i] = .016; offs[4][i] = .022
    under = bpy.data.objects.get(body.name + '_FiberSkirt')
    if under:
        ub = bmesh.new(); ub.from_mesh(under.data); under = BVHTree.FromBMesh(ub); ub.free()
    rows = _torso_rows(body, k, angs, zs, offs, under=under)
    rows = [[p + (Vector((p.x, p.y - k['cy'], 0)).normalized() * .006 if i == (A + 1) % m else Vector()) for i, p in enumerate(r)]
            for r in rows]                                       # the overlapping edge lies over the other
    col = lambda a: min(range(m), key=lambda i: abs((angs[i] - a + math.pi) % tau - math.pi))
    seg = {}

    def build(bm):
        H.loft(bm, rows, skip=(A,)); seg['loft'] = len(bm.faces)
        for i in range(m):                                       # frayed hem
            if i == A or rnd.random() > .4: continue
            a_, b_ = rows[-1][i], rows[-1][(i + 1) % m]
            p = a_.lerp(b_, rnd.uniform(.3, .7)); o = Vector((p.x, p.y - k['cy'], 0)).normalized()
            bm.faces.new((bm.verts.new(b_), bm.verts.new(a_), bm.verts.new(p + o * .003 + Vector((0, 0, -rnd.uniform(.01, .022) * s)))))
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); seg['frayed'] = len(bm.faces)
        H.clear(bm, body); H.rim(bm, body, .004)
    w = _make('tmp_top', body, build); per = m - 1
    _uv(w, 'bast', range(0, per)); _uv(w, 'weave', range(per, 3 * per)); _uv(w, 'bast', range(3 * per, seg['loft']))
    _uv(w, 'weave', range(seg['loft'], seg['frayed'])); _uv(w, 'bast', range(seg['frayed'], len(w.data.polygons)))

    def strap(pf, pb):
        """Over the shoulder from a front top-edge point to a back one, on the skin."""
        path = [pf]; c0 = Vector(((pf.x + pb.x) / 2, k['cy'], k['arm'] + .02))
        af = math.atan2(pf.y - c0.y, pf.z - c0.z); ab = math.atan2(pb.y - c0.y, pb.z - c0.z)
        for t in (.12, .25, .38, .5, .62, .75, .88):
            a = af + (ab - af) * t; d = Vector((0, math.sin(a), math.cos(a)))
            c = Vector((pf.x + (pb.x - pf.x) * t, c0.y, c0.z))
            hit = H.bvh(body).ray_cast(c, d, .35)[0] or c + d * .1
            path.append(H.surf(body, hit + d * .01, .01)[0])
        return path + [pb]

    def ties(bm):
        out = lambda p: Vector((p.x, p.y - k['cy'], 0)).normalized()
        for fa, ba in ((35, 150), (-30, -145)):                 # braided cords, tied through the top edge
            pf, pb = rows[0][col(math.radians(fa))], rows[0][col(math.radians(ba))]
            ef = pf + out(pf) * .006 - Vector((0, 0, .02 * s)); eb = pb + out(pb) * .006 - Vector((0, 0, .02 * s))
            braid(bm, [ef] + strap(pf + out(pf) * .006, pb + out(pb) * .006) + [eb], .007)
        for jf in (.4, 1.4, 2.5):                                # three short ties across the overlap
            j0 = int(jf); t = jf - j0
            pa = rows[j0][A].lerp(rows[j0 + 1][A], t); pb = rows[j0][(A + 1) % m].lerp(rows[j0 + 1][(A + 1) % m], t)
            mid = (pa + pb) / 2 + out(pa) * .01
            braid(bm, [pa + out(pa) * .003, mid, pb + out(pb) * .004], .0035, lumpy=0)
            braid(bm, [mid - Vector((0, 0, .004)), mid + Vector((0, 0, .004))], .007, lumpy=0)          # knot
            braid(bm, [mid, mid + out(mid) * .004 + Vector((0, 0, -rnd.uniform(.03, .05) * s))], .003, lumpy=0)
    tt = _make('tmp_top_ties', body, ties)
    return _finish(H.join(body.name + '_FiberTop', [w, tt]), body, 'Top')


# -------------------------------------------------------------------------------------------------------------- sandals
def sandals(body, seed=23):
    """Coiled-cord soles (bast weave top and bottom, braided rim) held on by braided thongs: a toe post between
    the first two toes splitting over the instep to the sole's sides, a heel loop and an ankle tie."""
    rnd = random.Random(seed); s = _key(body)['h']; parts = []
    for side, sx in (('.L', 1), ('.R', -1)):
        an = H.J(body, 'Foot' + side); tip = H.J(body, 'Toes' + side, tail=True)
        foot = [v.co for v in body.data.vertices if v.co.z < .03 and abs(v.co.x - an.x) < .08
                and tip.y - .03 < v.co.y < an.y + .1]
        c = sum(foot, Vector()) / len(foot); c.z = 0
        n = 14; out_ = []
        for i in range(n):
            a = 2 * math.pi * i / n; d = Vector((math.sin(a), -math.cos(a), 0))
            r = max((q - c).to_2d().dot(d.to_2d()) for q in foot)
            out_.append(c + d * (r + .008 + rnd.uniform(0, .003)))
        z0, z1 = -.003, .011

        def sole(bm, out_=out_, c=c):
            lo = [bm.verts.new(p + Vector((0, 0, z0))) for p in out_]; hi = [bm.verts.new(p + Vector((0, 0, z1))) for p in out_]
            ct, cb = bm.verts.new(c + Vector((0, 0, z1))), bm.verts.new(c + Vector((0, 0, z0)))
            for i in range(n):
                j = (i + 1) % n
                bm.faces.new((hi[i], hi[j], ct)); bm.faces.new((lo[j], lo[i], cb)); bm.faces.new((lo[i], lo[j], hi[j], hi[i]))
        so = _make('tmp_sole' + side, body, sole)
        _uv(so, 'bast', [p.index for p in so.data.polygons if len(p.vertices) == 3])
        _uv(so, 'braid', [p.index for p in so.data.polygons if len(p.vertices) == 4])
        parts.append(so)

        def edge(y, med):
            """Sole rim point at height z1 on the medial (toward the other foot) or lateral side at this y."""
            cand = [p for p in out_ if (p.x - c.x) * sx * (-1 if med else 1) > 0]
            p = min(cand, key=lambda q: abs(q.y - y)); return p + Vector((0, 0, z1))

        def thongs(bm, an=an, tip=tip, sx=sx):
            P0 = Vector((tip.x - sx * .012 * s, tip.y + .045 * s, z1))                        # toe post, sole top
            T = H.surf(body, Vector((tip.x - sx * .012 * s, tip.y + .05 * s, .04)), .006)[0]  # over the toe web
            I = H.surf(body, Vector((an.x, an.y + (tip.y - an.y) * .5, .09)), .007)[0]         # instep
            yM = an.y + (tip.y - an.y) * .42
            braid(bm, [P0, T] + _path(body, [T, I], 3, .007)[1:], .0045)
            for med in (True, False):
                braid(bm, _path(body, [I, edge(yM, med)], 4, .007), .0045)
            # heel loop round the back of the heel, joined to an ankle tie by a cord up each side
            yH = an.y + .005
            heel = [edge(yH, True), H.surf(body, Vector((an.x - sx * .03, an.y + .055 * s, .04)), .007)[0],
                    H.surf(body, Vector((an.x, an.y + .065 * s, .045)), .007)[0],
                    H.surf(body, Vector((an.x + sx * .03, an.y + .055 * s, .04)), .007)[0], edge(yH, False)]
            braid(bm, _path(body, heel, 2, .007), .0045)
            ring = H.ring(body, Vector((an.x, an.y + .01, an.z + .015 * s)), (0, 0, 1), 9, .007)
            braid(bm, ring + [ring[0]], .0045)
            for med in (True, False):
                e = edge(an.y - .015, med); r_ = min(ring, key=lambda q: (q.to_2d() - e.to_2d()).length)
                braid(bm, _path(body, [e, r_], 3, .007), .004)
            kn = ring[0] + Vector((0, -.006, 0))                                              # knot at the front
            braid(bm, [kn + Vector((0, 0, .005)), kn - Vector((0, 0, .005))], .008, lumpy=.3)
            braid(bm, _path(body, [kn, kn + Vector((sx * .006, -.03, -.03)) * s], 2, .006), .003, lumpy=0)   # tails lie on the instep
            braid(bm, _path(body, [kn, kn + Vector((-sx * .004, -.025, -.022)) * s], 2, .006), .003, lumpy=0)
        parts.append(_make('tmp_thongs' + side, body, thongs))
    return _finish(H.join(body.name + '_FiberSandals', parts), body, 'Sandals')


# ----------------------------------------------------------------------------------------------------------- wrist wraps
def wristwraps(body, seed=29):
    """A short band of rough weave round each wrist with a braided cord wound over it and a tied tail;
    the left band wider than the right."""
    rnd = random.Random(seed); s = _key(body)['h']; parts = []
    for side, sx, t0, turns in (('.L', 1, .64, 3), ('.R', -1, .74, 2)):
        a = H.J(body, 'LowerArm' + side); b = H.J(body, 'Hand' + side)
        ts = [t0, (t0 + .94) / 2, .94]
        rows = _limb_rows(body, a, b, ts, 8, [.008, .007, .008], front=(0, 0, 1), jag=.008 * s, rnd=rnd,
                          spiral=.01 * s, phase=1 + sx)
        cen = [a + (b - a) * t for t in ts]

        def band(bm, rows=rows):
            H.loft(bm, rows); H.clear(bm, body); H.rim(bm, body, .003)
        bd = _make('tmp_band' + side, body, band); _uv(bd, 'weave'); parts.append(bd)

        def cordw(bm, rows=rows, cen=cen, turns=turns):
            pts = []; N = turns * 8 + 4                # ends under the wrist, so its tail hangs clear
            for q in range(N + 1):
                i = q % 8; jf = .15 + 1.7 * q / N; j0 = min(int(jf), 1); t = jf - j0
                p = Vector(rows[j0][i]).lerp(Vector(rows[j0 + 1][i]), t); cc = cen[j0].lerp(cen[j0 + 1], t)
                pts.append(p + (p - cc).normalized() * .004)
            braid(bm, pts, .0035)
            e = pts[-1]; o = (e - cen[-1]).normalized()
            braid(bm, [e, e + o * .01 + Vector((0, .004, -.025)) * s, e + o * .014 + Vector((0, .006, -.05)) * s], .003, lumpy=0)
        parts.append(_make('tmp_wcord' + side, body, cordw))
    return _finish(H.join(body.name + '_FiberWristWraps', parts), body, 'WristWraps')


# -------------------------------------------------------------------------------------------------------------- headband
def headband(body, seed=31):
    """A flat plaited fibre band round the brow, above the ears, knotted at the back left with two braided ends;
    a small tuft of dry grass tucked under it at the right temple."""
    rnd = random.Random(seed); s = _key(body)['h']
    hy = H.J(body, 'Head').y; crown = max(v.co.z for v in body.data.vertices)
    c = Vector((0, hy, (H.J(body, 'Head').z + crown) / 2))
    head = [v.co for v in body.data.vertices if v.co.z > H.J(body, 'Head').z - .02]
    n = 16

    def fit(az, el, off, w=math.pi / 16 * 1.2):
        d = Vector((math.sin(az) * math.cos(el), -math.cos(az) * math.cos(el), math.sin(el)))
        h = H.bvh(body).ray_cast(c, d, .4)[0]; r0 = (h - c).length if h else .11
        near = [(q - c).dot(d) for q in head if (q - c).length > 1e-4 and (q - c).normalized().dot(d) > math.cos(w)]
        return c + d * (max([r0] + [x for x in near if x < r0 + .03]) + off)
    el = lambda az: math.radians(14 + 10 * math.cos(az))
    hw = .09                                                      # half band height (radians, ~2 cm)
    rows = [[fit(2 * math.pi * i / n, el(2 * math.pi * i / n) + e, .008 + (.003 if i % 2 else 0)) for i in range(n)]
            for e in (hw, 0, -hw)]
    rows = [[p for p in r] for r in rows]
    for i in range(n): rows[1][i] = rows[1][i] + (rows[1][i] - c).normalized() * .003    # rounded plait

    def build(bm):
        H.loft(bm, rows); H.clear(bm, body); H.rim(bm, body, .003)
    bd = _make('tmp_hband', body, build); _uv(bd, 'braid')

    def ties(bm):
        out = lambda p: (p - c).normalized()
        kn = rows[1][int(n * 200 / 360)]; kn = kn + out(kn) * .008
        braid(bm, [kn + Vector((0, 0, .007)), kn, kn - Vector((0, 0, .007))], .011, lumpy=.3)          # knot
        braid(bm, [kn, kn + out(kn) * .006 + Vector((.006, .01, -.05)) * s, kn + out(kn) * .004 + Vector((.012, .016, -.09)) * s], .0045)
        braid(bm, [kn, kn + out(kn) * .006 + Vector((-.004, .012, -.04)) * s, kn + out(kn) * .004 + Vector((-.006, .02, -.07)) * s], .0045)
        i = int(n * (360 - 62) / 360); p = rows[1][i]; o = out(p)                                       # right temple
        root = p + o * .004
        for ln, tilt, sp in ((.11, .0, .2), (.09, .35, 1.1), (.075, -.3, 2.0)):
            d = Vector((0, .35 + tilt * .5, 1)) + o * (.45 + tilt)
            blades(bm, root, d, o, ln * s, w=.018, cards=1, spin=sp)
    tt = _make('tmp_hties', body, ties)
    return _finish(H.join(body.name + '_FiberHeadband', [bd, tt]), body, 'Headband')


# ---------------------------------------------------------------------------------------------------------------- build
def build_all(bodies=('Male_Body_Avg', 'Female_Body_Avg')):
    out = []
    for name in bodies:
        body = bpy.data.objects[name]
        sk = skirt(body); skin_skirt(sk, body); out.append(sk)
        for fn in (top, sandals, wristwraps, headband):
            ob = fn(body); HT.skin(ob, body, ob['piece']); out.append(ob)
    return out
