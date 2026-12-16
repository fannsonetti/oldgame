# PRIMAL chicken (hen and rooster): mesh + weights. Same construction language as rabbit_build.py: rings lofted
# along the body, limbs lofted out of the body so the skin is one connected shell, flat shaded, triangulated.
# Blender axes: front = -Y, left = +X, up = +Z, metres, ground at z = 0. Bind pose = standing.
#
# One body for both sexes (one rig, one set of clips); the rooster differs in comb, wattles, hackles, spurs and tail.
# The SKIN is the plucked bird. Plumage sits on it two ways, so the carcass states come from this very mesh:
#   - 'fluff' (per-vertex offset, kept as an attribute): feathers lying on the skin. The living mesh carries it;
#     the plucked carcass is the same vertices without it.
#   - feather islands (region 'feather'): tail fan, sickles, wing flight feathers. Closed slabs resting on the skin;
#     plucking deletes them and leaves the skin whole.
# Comb and wattles are closed islands too (region comb/wattle), so the skinned carcass can drop them.
import bpy, bmesh, math, random, builtins
from mathutils import Vector as V

N = 16
RID = {'body': 0, 'head': 1, 'neck': 2, 'beak': 3, 'comb': 4, 'wattle': 5, 'wing': 6, 'feather': 7,
       'thigh': 8, 'shank': 9, 'toe': 10, 'tail': 11, 'eye': 12}
ROOSTER = dict(comb=1.0, wattle=1.0, hackle=1.0, sickle=True, spur=True)
HEN = dict(comb=.45, wattle=.4, hackle=.55, sickle=False, spur=False)
# Built at junglefowl size; the game bird is a standard domestic hen (~52 cm to the comb, ~51 cm beak to tail; rooster
# ~60 cm / ~72 cm with ChickenLook's 1.1). Applied at FBX export only (chicken_clips.export, chicken_carcass.export).
GAME_SCALE = 1.25


def build(name, opt, scene):
    random.seed(5)
    for o in list(scene.objects):
        if o.name == name: bpy.data.objects.remove(o)
    bm = bmesh.new(); rl = bm.faces.layers.int.new('region')
    W, F = {}, {}   # weights, fluff offset per vertex

    def nv(p, w, fl=V()):
        v = bm.verts.new(p); W[v] = dict(w); F[v] = V(fl); return v

    def face(vs, reg):
        f = bm.faces.new(vs); f[rl] = RID[reg]; return f

    def ring(c, w, hu, hd, wts, tangent, p=.9, fluff=None):
        """N-vert ring round c, across `tangent` (in the YZ plane). j=0 top, increasing toward +X.
        fluff(j, dir) -> metres of plumage over the skin at that vertex (along the outward direction)."""
        t = tangent.normalized(); X = V((1, 0, 0)); up = X.cross(t).normalized()
        if up.z < 0: up = -up
        out = []
        for j in range(N):
            a = math.radians(j * 360 / N); s, co = math.sin(a), math.cos(a)
            x = w * math.copysign(abs(s) ** p, s); h = (hu if co > 0 else hd) * math.copysign(abs(co) ** p, co)
            d = X * x + up * h; wt = wts(j) if callable(wts) else wts
            fl = d.normalized() * fluff(j, d.normalized()) if fluff else V()
            out.append(nv(c + d, wt, fl))
        return out

    def bridge(a, b, reg, skip=()):
        for i in range(len(a)):
            if i in skip: continue
            face([a[i], a[(i + 1) % len(a)], b[(i + 1) % len(a)], b[i]], reg)

    def cap(r, c, w, reg, fl=V()):
        cv = nv(c, w, fl)
        for i in range(len(r)): face([r[i], r[(i + 1) % len(r)], cv], reg)
        return cv

    def mir(j): return (N - j) % N
    def side(j): return 0 if j in (0, N // 2) else (1 if j < N // 2 else -1)

    def tw(base, thigh=0., wing=0., tail=0.):
        def f(j):
            w = dict(base); s = side(j); a = j if j <= N // 2 else N - j
            if thigh and s and a >= 5: w['Thigh.' + ('L' if s > 0 else 'R')] = thigh * (1 if a in (5, 6) else .6)
            if wing and s and a in (2, 3, 4): w['Wing.' + ('L' if s > 0 else 'R')] = wing
            if tail and a <= 2: w['Tail'] = tail
            return w
        return f

    hk = opt['hackle']

    def body_fluff(top, bottom, sides=None):
        def f(j, d):
            k = max(0., d.z); b = max(0., -d.z)
            return top * k + bottom * b + (sides if sides is not None else (top + bottom) * .5) * (1 - k - b) * .9
        return f

    # ------------------------------------------------------------------ trunk, tail end to breast
    T = lambda y, z: V((0, y, z))
    # tangents: the body's own line, tail stub (up and back) through the barrel to the neck (forward and up)
    R0 = ring(T(.168, .272), .020, .018, .020, tw({'Pelvis': .4, 'Tail': .6}), V((0, -1, -1.1)), fluff=body_fluff(.012, .010))
    R1 = ring(T(.142, .246), .046, .040, .046, tw({'Pelvis': 1}, tail=.35), V((0, -1, -.6)), fluff=body_fluff(.014, .016))
    R2 = ring(T(.100, .220), .064, .056, .068, tw({'Pelvis': 1}, thigh=.5), V((0, -1, -.25)), fluff=body_fluff(.014, .022, .014))
    R3 = ring(T(.048, .208), .074, .064, .080, tw({'Pelvis': .55, 'Spine': .45}, thigh=.35), V((0, -1, -.05)), fluff=body_fluff(.012, .020, .012))
    R4 = ring(T(-.008, .210), .074, .066, .084, tw({'Spine': 1}, wing=.3), V((0, -1, .1)), fluff=body_fluff(.011, .018, .011))
    R5 = ring(T(-.060, .224), .062, .060, .076, tw({'Spine': 1}, wing=.2), V((0, -1, .4)), fluff=body_fluff(.010, .016, .011))
    R6 = ring(T(-.094, .252), .040, .042, .048, {'Spine': .6, 'Neck1': .4}, V((0, -1, 1.0)), fluff=body_fluff(.009 + .006 * hk, .012))
    # neck: the hackles stand off the skin most at its base
    N0 = ring(T(-.110, .288), .026, .025, .027, {'Neck1': 1}, V((0, -.4, 1)), fluff=body_fluff(.008 + .008 * hk, .008, .008 + .006 * hk))
    N1 = ring(T(-.119, .322), .020, .020, .021, {'Neck1': .5, 'Neck2': .5}, V((0, -.25, 1)), fluff=body_fluff(.007 + .006 * hk, .006, .007 + .005 * hk))
    N2 = ring(T(-.125, .354), .017, .017, .017, {'Neck2': 1}, V((0, -.2, 1)), fluff=body_fluff(.005 + .004 * hk, .004))
    # head: small, the eyes on its sides, a short hooked beak
    H0 = ring(T(-.131, .379), .018, .018, .015, {'Neck2': .3, 'Head': .7}, V((0, -.5, 1)), fluff=body_fluff(.003, .003))
    H1 = ring(T(-.146, .392), .019, .019, .015, {'Head': 1}, V((0, -1, .2)), fluff=body_fluff(.002, .002))
    H2 = ring(T(-.162, .390), .013, .013, .011, {'Head': 1}, V((0, -1, -.2)))
    B0 = ring(T(-.172, .387), .007, .006, .006, {'Head': 1}, V((0, -1, -.3)), p=1)
    rump = cap(R0, T(.176, .286), {'Tail': 1}, 'tail')

    L_THIGH, R_THIGH = (5, 6), (mir(7), mir(6))          # quads between R2 and R3, low on the flank
    L_WING, R_WING = (2, 3), (mir(4), mir(3))            # quads between R4 and R5, high on the flank
    bridge(R0, R1, 'tail'); bridge(R1, R2, 'body')
    bridge(R2, R3, 'body', skip=L_THIGH + R_THIGH); bridge(R3, R4, 'body')
    bridge(R4, R5, 'body', skip=L_WING + R_WING); bridge(R5, R6, 'body')
    bridge(R6, N0, 'neck'); bridge(N0, N1, 'neck'); bridge(N1, N2, 'neck'); bridge(N2, H0, 'neck')
    bridge(H0, H1, 'head'); bridge(H1, H2, 'head'); bridge(H2, B0, 'beak')
    cap(B0, T(-.190, .380), {'Head': 1}, 'beak')

    # ------------------------------------------------------------------ limb loft (as the rabbit)
    def loft(base, specs, reg, hint=V((1, 0, 0)), out_from=V((0, 0, .21))):
        c0 = sum((b.co for b in base), V()) / len(base); nrm = V()
        for i in range(len(base)): nrm += (base[i].co - c0).cross(base[(i + 1) % len(base)].co - c0)
        t0 = nrm.normalized()
        if t0.dot(c0 - V((0, c0.y, out_from.z))) < 0: t0 = -t0
        u0 = (hint - t0 * hint.dot(t0)).normalized(); v0 = t0.cross(u0)
        angs = [math.atan2((b.co - c0).dot(v0), (b.co - c0).dot(u0)) for b in base]
        prev = base; rings = []
        for (c, t, ru, rv, wt, reg_i, uh, fl) in specs:
            t = t.normalized(); h = uh or hint; u = (h - t * h.dot(t)).normalized(); v = t.cross(u)
            r = []
            for a in angs:
                d = u * ru * math.cos(a) + v * rv * math.sin(a)
                r.append(nv(c + d, wt, d.normalized() * fl if fl else V()))
            bridge(prev, r, reg_i or reg); prev = r; rings.append(r)
        return rings

    def quadloop(ra, rb, js):
        j0, j1 = js[0], js[-1] + 1
        return [ra[j % N] for j in range(j0, j1 + 1)] + [rb[j % N] for j in range(j1, j0 - 1, -1)]

    TOES = []
    for s, S in ((1, 'L'), (-1, 'R')):
        m = lambda x, y, z: V((x * s, y, z))
        TH, SH, TA, TO = 'Thigh.' + S, 'Shin.' + S, 'Tarsus.' + S, 'Toe.' + S
        # ---- leg: feathered thigh and drumstick down to the hock, bare scaly shank, toes
        base = quadloop(R2, R3, L_THIGH if s > 0 else R_THIGH)
        for b in base: W[b] = {'Pelvis': .3, TH: .7}
        leg = loft(base, [
            (m(.053, .034, .136), V((s * .1, -.2, -1)), .022, .026, {TH: .6, SH: .4}, 'thigh', None, .010),   # knee, under the plumage
            (m(.050, .056, .104), V((0, .6, -1)), .017, .020, {SH: 1}, 'thigh', None, .008),                 # drumstick
            (m(.047, .070, .078), V((0, .3, -1)), .010, .011, {SH: .55, TA: .45}, 'shank', None, .002),      # hock
            (m(.046, .058, .044), V((0, -.3, -1)), .0075, .0075, {TA: 1}, 'shank', None, 0),                 # shank
            (m(.045, .048, .018), V((0, -.4, -1)), .0080, .0072, {TA: .6, TO: .4}, 'shank', None, 0),        # ankle
        ], 'thigh', out_from=V((0, 0, .26)))
        ank = leg[-1]
        w = {TO: 1}
        pad = cap(ank, m(.045, .046, .008), w, 'toe')
        # toes: three forward (splayed), one back; each a two-segment taper drawn from the pad
        for ang, length in ((-28, .046), (0, .054), (28, .044), (180, .026)):
            d = V((math.sin(math.radians(ang)) * s, -math.cos(math.radians(ang)), 0))
            sideways = V((d.y, -d.x, 0)) * s
            pts = []
            for k, (t, r, z) in enumerate(((0, .0055, .006), (.5, .0045, .005), (1, .0, .003))):
                pts.append((pad.co + d * length * t + V((0, 0, z - pad.co.z)), r))
            prev = None
            for k, (p, r) in enumerate(pts[:-1]):
                sq = [nv(p + sideways * r * a + V((0, 0, r * b)), {TO: 1}) for a, b in ((1, 1), (-1, 1), (-1, -1), (1, -1))]
                if prev:
                    for i in range(4): face([prev[i], prev[(i + 1) % 4], sq[(i + 1) % 4], sq[i]], 'toe')
                else:
                    face(sq[::-1], 'toe')
                prev = sq
            tip = nv(pts[-1][0], {TO: 1})
            for i in range(4): face([prev[i], prev[(i + 1) % 4], tip], 'toe')
            if opt['spur'] and ang == 180:
                pass
        if opt['spur']:   # a short horn spur on the back of the shank
            sp = m(.047, .062, .052); d = V((0, 1, .2)).normalized()
            q = [nv(sp + V((s * .003 * a, 0, .003 * b)), {TA: 1}) for a, b in ((1, 1), (-1, 1), (-1, -1), (1, -1))]
            face(q[::-1], 'shank'); t = nv(sp + d * .016, {TA: 1})
            for i in range(4): face([q[i], q[(i + 1) % 4], t], 'shank')

        # ---- wing: folded against the flank, shoulder forward, tip back over the hip
        WG, WT = 'Wing.' + S, 'WingTip.' + S
        base = quadloop(R4, R5, L_WING if s > 0 else R_WING)
        for b in base: W[b] = {'Spine': .45, WG: .55}
        up = V((0, 0, 1))
        wing = loft(base, [
            (m(.080, -.030, .232), V((s * .5, 1, -.1)), .026, .012, {WG: 1}, 'wing', up, .006),
            (m(.088, .018, .226), V((0, 1, -.08)), .034, .010, {WG: .55, WT: .45}, 'wing', up, .006),
            (m(.084, .068, .222), V((-s * .12, 1, -.05)), .030, .008, {WT: 1}, 'wing', up, .004),
            (m(.074, .104, .224), V((-s * .3, 1, 0)), .018, .006, {WT: 1}, 'wing', up, .002),
        ], 'wing', hint=up)
        cap(wing[-1], m(.066, .120, .226), {WT: 1}, 'wing')
        # flight feathers: three overlapping slabs fanned back from the wrist (an island: plucked away)
        for k, (dy, dz, ln) in enumerate(((.000, .010, .085), (.004, -.002, .090), (.008, -.014, .078))):
            a0 = m(.084 + .002 * k, .066 + dy, .222 + dz); a1 = m(.058 - .004 * k, .066 + dy + ln, .216 + dz - .006 * k)
            slab(nv, face, a0, a1, .016 - .002 * k, .0025, V((s, 0, 0)), {WT: 1}, "feather", taper=.35)

    # ------------------------------------------------------------------ tail feathers (islands on the rump)
    tail_root = T(.164, .272)
    if opt['sickle']:
        fan = [(-.030, 1.0, .19, 0), (.030, 1.0, .19, 0), (-.014, 1.1, .21, .2), (.014, 1.1, .21, .2), (0, 1.25, .23, .35)]
        for k, (x, rise, ln, arc) in enumerate(fan):   # main tail upright, then two long arching sickles
            a = tail_root + V((x, 0, .008 * k)); d = V((x * 3, .55, rise)).normalized()
            curved(nv, face, a, d, ln * .8, .045, .004, {'Tail': 1}, 'feather', bend=.9 + arc)
        for x in (-.010, .010):
            curved(nv, face, tail_root + V((x, .004, .020)), V((x * 2, .3, 1)).normalized(), .30, .022, .003, {'Tail': 1}, 'feather', bend=2.2)
    else:
        for k, x in enumerate((-.018, -.011, -.004, .004, .011, .018)):   # two overlapping sheets: an inverted V seen from behind
            a = tail_root + V((x, -.004 * (3 - abs(k - 2.5)), .004)); d = V((x * 1.6, .55 + abs(x) * 6, 1)).normalized()
            curved(nv, face, a, d, .105 - abs(x) * 1.2, .050, .004, {'Tail': 1}, 'feather', bend=.35)

    # ------------------------------------------------------------------ comb and wattles (islands on the head)
    cb = opt['comb']
    if cb > 0:   # single comb: a serrated blade along the crown; points rise and lean back
        pts = 5
        base_y0, base_y1 = -.174, -.124
        prof = []
        for i in range(pts * 2 + 1):
            t = i / (pts * 2); y = base_y0 + (base_y1 - base_y0) * t
            crown = .392 + .010 * math.sin(math.pi * min(1, t * 1.2)) - (.010 if t < .05 else 0)
            top = crown + (.030 * cb * (1 - .35 * abs(t - .45)) if i % 2 == 1 else .012 * cb)
            prof.append((y + (.004 * cb if i % 2 == 1 else 0), crown - .004, top))
        blade(nv, face, prof, .0035 * (.7 + .3 * cb), {'Head': 1}, 'comb')
    wt = opt['wattle']
    if wt > 0:
        for s in (1, -1):
            a = V((.005 * s, -.169, .379)); b = V((.007 * s, -.164, .379 - .030 * wt))
            slab(nv, face, a, b, .011 * (.6 + .4 * wt), .003, V((1, 0, 0)), {'Head': 1}, 'wattle', taper=.8, round_tip=True)
        # ear lobes (earlobes small, pale)
    # eyes: tiny raised discs, so the painter has its own faces to colour
    for s in (1, -1):
        c = V((.0185 * s, -.148, .398)); n = V((s, -.25, .15)).normalized()
        u = n.cross(V((0, 0, 1))).normalized(); w2 = n.cross(u)
        rr = [nv(c + (u * math.cos(a) + w2 * math.sin(a)) * .0042, {'Head': 1}) for a in [i * math.pi / 3 for i in range(6)]]
        mid = nv(c + n * .0015, {'Head': 1})
        for i in range(6): face([rr[i], rr[(i + 1) % 6], mid] if s > 0 else [rr[(i + 1) % 6], rr[i], mid], 'eye')

    # ------------------------------------------------------------------ finish
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method='BEAUTY', ngon_method='BEAUTY')
    bm.verts.index_update()
    weights = [(v.index, W[v], F[v]) for v in bm.verts]
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); scene.collection.objects.link(ob)
    fl = me.attributes.new('fluff', 'FLOAT_VECTOR', 'POINT')
    for i, w, f in weights:
        fl.data[i].vector = f
        for b, x in w.items():
            g = ob.vertex_groups.get(b) or ob.vertex_groups.new(name=b)
            g.add([i], x / sum(w.values()), 'REPLACE')
    for p in me.polygons: p.use_smooth = False
    return ob


def slab(nv, face, a, b, width, thick, up, w, reg, taper=.5, round_tip=False):
    """A flat feather/flap from a to b: a closed box, `width` across (perpendicular to up and a->b), tapering at b."""
    d = (b - a).normalized(); s = up.cross(d).normalized(); n = d.cross(s).normalized()
    mid = a.lerp(b, .55)
    rows = [(a, width * .7), (mid, width), (b, width * taper)]
    rings = []
    for p, wd in rows:
        rings.append([nv(p + s * wd * .5 * x + n * thick * .5 * y, w) for x, y in ((1, 1), (-1, 1), (-1, -1), (1, -1))])
    face(rings[0][::-1], reg)
    for r0, r1 in zip(rings, rings[1:]):
        for i in range(4): face([r0[i], r0[(i + 1) % 4], r1[(i + 1) % 4], r1[i]], reg)
    if round_tip:
        t = nv(b + d * width * .3, w)
        for i in range(4): face([rings[-1][i], rings[-1][(i + 1) % 4], t], reg)
    else:
        face(rings[-1], reg)


def curved(nv, face, a, d, length, width, thick, w, reg, bend=.5, segs=4):
    """A feather blade from a, starting along d and curling back/down by `bend` radians over its length."""
    pts = []; p = a.copy(); dirn = d.copy(); step = length / segs
    axis = dirn.cross(V((0, 1, 0))).normalized() if abs(dirn.y) < .99 else V((1, 0, 0))
    from mathutils import Matrix
    for k in range(segs + 1):
        pts.append(p.copy()); p += dirn * step
        dirn = Matrix.Rotation(bend / segs, 3, axis) @ dirn
    rings = []
    for k, p in enumerate(pts):
        t = k / segs; wd = width * (.5 + .7 * math.sin(math.pi * min(1, t * .9 + .1))) * (1 - .6 * t)
        tg = (pts[min(k + 1, segs)] - pts[max(k - 1, 0)]).normalized()
        n = axis; s = tg.cross(n).normalized()   # blade flat in the YZ plane, thin across x
        rings.append([nv(p + s * wd * .5 * x + n * thick * .5 * y, w) for x, y in ((1, 1), (-1, 1), (-1, -1), (1, -1))])
    face(rings[0][::-1], reg)
    for r0, r1 in zip(rings, rings[1:]):
        for i in range(4): face([r0[i], r0[(i + 1) % 4], r1[(i + 1) % 4], r1[i]], reg)
    face(rings[-1], reg)


def blade(nv, face, prof, thick, w, reg):
    """The comb: a profile of (y, bottom z, top z) columns extruded `thick` across x."""
    cols = []
    for y, z0, z1 in prof:
        cols.append([nv(V((x, y, z)), w) for x, z in ((thick, z0), (thick, z1), (-thick, z1), (-thick, z0))])
    face(cols[0], reg)
    for a, b in zip(cols, cols[1:]):
        for i in range(4): face([a[i], b[i], b[(i + 1) % 4], a[(i + 1) % 4]], reg)
    face(cols[-1][::-1], reg)


def apply_fluff(ob, sign=1):
    """Moves every vertex by its plumage offset (sign -1 takes it off again)."""
    me = ob.data; fl = me.attributes['fluff'].data
    for v, f in zip(me.vertices, fl): v.co += f.vector * sign
    me.update()
