import bpy, bmesh, math, random
from mathutils import Vector as V, Matrix
random.seed(11)
for o in list(bpy.data.objects):
    if o.name.startswith('Cavewoman'):
        bpy.data.objects.remove(o)
bm = bmesh.new()
rl = bm.faces.layers.int.new('region')
RID = {'body': 0, 'head': 1, 'leg': 2, 'sole': 3, 'arm': 4, 'hand': 5, 'cloth': 6, 'toe': 7, 'hair': 8}
W = {}    # vert -> {bone: w}
REG = {}  # face -> region


def nv(p, w):
    v = bm.verts.new(p); W[v] = dict(w); return v


def face(vs, reg):
    f = bm.faces.new(vs); f[rl] = RID[reg]; return f


def ring12(z, cy, w, df, db, offs=None, wts=None, p=0.8, jit=None):
    out = []
    for j in range(12):
        t = math.radians(j * 30); s = math.sin(t); c = math.cos(t)
        x = w * math.copysign(abs(s) ** p, s)
        y = cy - (df if c > 0 else db) * math.copysign(abs(c) ** p, c)
        o = V((0, 0, 0))
        if offs:
            k = j if j <= 6 else 12 - j
            if k in offs:
                o = V(offs[k])
                if j > 6: o.x = -o.x
        if jit and jit(j):
            o += V((random.uniform(-1, 1) * 0.008, random.uniform(-1, 1) * 0.008, random.uniform(-.004, .008)))
            o += V((x, y - cy, 0)).normalized() * random.uniform(0, 0.012)
        wt = wts(j) if callable(wts) else wts
        out.append(nv(V((x, y, z)) + o, wt))
    return out


def bridge(a, b, reg, skip=()):
    n = len(a)
    for i in range(n):
        if i in skip: continue
        face([a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]], reg)


def cap(r, c, w, reg):
    cv = nv(c, w); n = len(r)
    for i in range(n): face([r[i], r[(i + 1) % n], cv], reg)
    return cv


HD = {'Head': 1}
# ---------------- torso
T0 = ring12(0.84, 0.015, 0.2, 0.11, 0.14, offs={4: (0, 0.012, 0), 5: (0, 0.03, 0), 6: (0, 0.025, 0)}, wts={'Hips': 1})
T1 = ring12(0.96, 0.015, 0.205, 0.115, 0.14, offs={4: (0, 0.01, 0), 5: (0, 0.025, 0), 6: (0, 0.02, 0)}, wts={'Hips': 1})
T2 = ring12(1.10, 0.02, 0.163, 0.115, 0.11, offs={0: (0, 0.008, 0)}, wts={'Hips': .3, 'Spine': .7})
T3 = ring12(1.22, 0.03, 0.185, 0.12, 0.115, offs={1: (0, -0.02, -0.01), 2: (0, -0.008, 0)}, wts={'Spine': .5, 'Chest': .5})
T4 = ring12(1.31, 0.035, 0.215, 0.125, 0.125, offs={0: (0, -0.018, 0), 1: (0, -0.055, 0.0), 2: (0, -0.022, 0)}, wts={'Chest': 1})


def w5(j):
    if j in (2, 3, 4): return {'Chest': .35, 'Shoulder.L': .3, 'UpperArm.L': .35}
    if j in (8, 9, 10): return {'Chest': .35, 'Shoulder.R': .3, 'UpperArm.R': .35}
    return {'Chest': 1}


T5 = ring12(1.40, 0.045, 0.235, 0.115, 0.14, offs={5: (0, 0.01, 0.01), 6: (0, 0.012, 0.01)}, wts=w5)


def w6(j):
    if j in (0, 6): return {'Chest': .7, 'Neck': .3}
    s = 'L' if j < 6 else 'R'
    if j in (2, 3, 4, 8, 9, 10): return {'Chest': .3, 'Shoulder.' + s: .4, 'UpperArm.' + s: .3}
    return {'Chest': .6, 'Shoulder.' + s: .4}


T6 = ring12(1.50, 0.04, 0.2, 0.075, 0.115, offs={5: (0, 0.01, 0.0), 6: (0, 0.012, 0.0), 0: (0, 0.01, 0.0)}, wts=w6)
bridge(T0, T1, 'body'); bridge(T1, T2, 'body'); bridge(T2, T3, 'body'); bridge(T3, T4, 'body'); bridge(T4, T5, 'body')
bridge(T5, T6, 'body', skip=(2, 3, 8, 9))
# ---------------- neck / head
N = ring12(1.555, -0.01, 0.075, 0.062, 0.066, wts={'Neck': .8, 'Chest': .2})
H0 = ring12(1.598, -0.03, 0.074, 0.084, 0.066, offs={0: (0, -0.004, -0.012), 1: (0, -0.003, -0.008), 2: (-0.004, 0, -0.004)}, wts={'Neck': .4, 'Head': .6})
HMid = ring12(1.66, -0.035, 0.1, 0.098, 0.092, offs={0: (0, -0.016, 0)}, wts=HD)
HBrow = ring12(1.728, -0.035, 0.104, 0.098, 0.104, offs={0: (0, -0.004, 0), 1: (0, -0.004, 0)}, wts=HD, jit=lambda j: 4 <= j <= 8)
HTop = ring12(1.795, -0.022, 0.08, 0.062, 0.088, wts=HD, jit=lambda j: True)
bridge(T6, N, 'body'); bridge(N, H0, 'head'); bridge(H0, HMid, 'head'); bridge(HMid, HBrow, 'head'); bridge(HBrow, HTop, 'head')
cap(HTop, V((0, -0.018, 1.822)), HD, 'head')
_hv = {v for f in bm.faces if f[rl] == 1 for v in f.verts} - set(N)
for v in _hv:
    v.co = V((0, -0.04, 1.58)) + (v.co - V((0, -0.04, 1.58))) * 1.12 + V((0, -0.015, 0))

# ---------------- hair: three large angular panels (left, back, right), shoulder length
hcen = V((0, -0.06, 0))
def rad(p, k):
    d = V((p.x, p.y - hcen.y, 0)).normalized(); return d * k
def yback(x, ring):
    pts = sorted(((ring[j].co.x, ring[j].co.y) for j in range(3, 10)))
    for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
        if x0 <= x <= x1: return y0 + (y1 - y0) * (x - x0) / max(1e-6, x1 - x0)
    return pts[0][1] if x < pts[0][0] else pts[-1][1]
hairf = []
def panel(js, mid_out, rows_fn, hem_fn):
    rows = [[HBrow[j] for j in js]]
    rows.append([nv(H0[j].co + rad(H0[j].co, mid_out) + V((0, 0, -0.006)), {'Head': .75, 'Neck': .25}) for j in js])
    for fn in rows_fn:
        rows.append([fn(v.co) for v in rows[-1]])
    last = rows[-1]; n = len(js)
    hem = []
    for k in range(2 * n - 1):
        a = last[k // 2].co; b = last[(k + 1) // 2].co
        hem.append(hem_fn((a + b) * 0.5, k, 2 * n - 2))
    for r0, r1 in zip(rows, rows[1:]):
        for i in range(n - 1):
            hairf.append(face([r0[i], r0[i + 1], r1[i + 1], r1[i]], 'hair'))
    for i in range(n - 1):
        hairf.append(face([last[i], last[i + 1], hem[2 * i + 2], hem[2 * i + 1], hem[2 * i]], 'hair'))
def side_hem(p, k, kmax):
    q = p + rad(p, 0.045) + V((0, 0.012, 0))
    q.z = 1.515 - (0.035 if k % 2 else 0) + random.uniform(-0.008, 0.008) - 0.01 * (k / kmax)
    return nv(q, {'Head': .35, 'Neck': .65})
def back_row(p):
    x = p.x * 1.15
    return nv(V((x, yback(x, T6) + 0.028, 1.5)), {'Neck': .5, 'Head': .2, 'Chest': .3})
def back_hem(p, k, kmax):
    x = p.x * 1.08
    yb = max(yback(x, T5), yback(x, T6))
    z = 1.36 - (0.05 if k % 2 else 0) + random.uniform(-0.015, 0.015) + 0.06 * abs(k - kmax / 2) / (kmax / 2)
    return nv(V((x, yb + 0.028, z)), {'Neck': .3, 'Chest': .7})
panel([3, 4, 5, 6, 7, 8, 9], 0.03, [back_row], back_hem)


# ---------------- generic loft
def loft(base, c0, u, v, specs, reg):
    angs = []
    for b in base:
        d = b.co - c0; angs.append(math.atan2(d.dot(v), d.dot(u)))
    prev = base; rings = []
    for (c, ru, rvf, rvb, wt, shape) in specs:
        r = []
        for a in angs:
            ca, sa = math.cos(a), math.sin(a)
            p = shape(c, ca, sa) if shape else c + u * ru * ca + v * (rvf if sa > 0 else rvb) * sa
            r.append(nv(p, wt))
        bridge(prev, r, reg); prev = r; rings.append(r)
    return rings


C = nv(V((0, 0.01, 0.80)), {'Hips': 1})
toe_faces = []
for s, S in ((1, 'L'), (-1, 'R')):
    UL, LL, FT, TO = 'UpperLeg.' + S, 'LowerLeg.' + S, 'Foot.' + S, 'Toes.' + S
    u = V((s, 0, 0)); v = V((0, -1, 0))
    base = [T0[j] for j in range(0, 7)] if s > 0 else [T0[j % 12] for j in range(12, 5, -1)]
    base = base + [C]
    for j in range(1, 6):
        W[base[j]] = {'Hips': .6, UL: .4}

    def foot(z, sc, u=u, v=v):
        def f(c, ca, sa):
            return V((c.x, c.y, z)) + u * ca * 0.056 * sc + v * sa * (0.135 if sa > 0 else 0.072) * sc
        return f
    specs = [(V((s * 0.115, 0.005, 0.70)), 0.125, 0.125, 0.135, {UL: .9, 'Hips': .1}, None),
             (V((s * 0.125, -0.012, 0.47)), 0.075, 0.08, 0.075, {UL: .5, LL: .5}, None),
             (V((s * 0.13, 0.008, 0.32)), 0.082, 0.07, 0.1, {LL: 1}, None),
             (V((s * 0.135, 0.03, 0.11)), 0.048, 0.048, 0.048, {LL: .4, FT: .6}, None),
             (V((s * 0.14, 0.03, 0.0)), 0, 0, 0, {FT: 1}, foot(0.05, 0.95)),
             (V((s * 0.14, 0.03, 0.0)), 0, 0, 0, {FT: 1}, foot(0.0, 1.05))]
    rings = loft(base, V((s * 0.105, 0.01, 0.84)), u, v, specs, 'leg')
    sole, top = rings[-1], rings[-2]
    for r in (sole, top):
        for x in r:
            if x.co.y < -0.055: W[x] = {FT: .3, TO: .7}
    face(list(sole), 'sole')
    n = len(sole)
    for i in range(n):
        f = bm.faces.get([top[i], top[(i + 1) % n], sole[(i + 1) % n], sole[i]])
        cen = f.calc_center_median()
        if cen.y < -0.08: toe_faces.append((f, S))

thumb_faces = []
for s, S in ((1, 'L'), (-1, 'R')):
    UA, LA, HA = 'UpperArm.' + S, 'LowerArm.' + S, 'Hand.' + S
    d = V((s * 0.74, 0, -0.67)).normalized(); v = V((0, -1, 0))
    u = (V((0, 0, 1)) - d * d.z).normalized()
    js = (2, 3, 4) if s > 0 else (10, 9, 8)
    base = [T5[js[0]], T5[js[1]], T5[js[2]], T6[js[2]], T6[js[1]], T6[js[0]]]
    Sp = V((s * 0.245, 0.04, 1.44))
    P = lambda t, du=0: Sp + d * t + u * du
    specs = [(P(0.07), 0.076, 0.072, 0.072, {UA: .8, 'Shoulder.' + S: .2}, None),
             (P(0.28), 0.05, 0.053, 0.053, {UA: .5, LA: .5}, None),
             (P(0.36), 0.064, 0.064, 0.064, {LA: 1}, None),
             (P(0.5), 0.04, 0.045, 0.045, {LA: .4, HA: .6}, None),
             (P(0.63, -0.01), 0.034, 0.072, 0.064, {HA: 1}, None),
             (P(0.7, -0.024), 0.03, 0.064, 0.058, {HA: 1}, None)]
    rings = loft(base, P(0), u, v, specs, 'arm')
    cap(rings[-1], P(0.725, -0.032), {HA: 1}, 'hand')
    a, b = rings[3], rings[4]
    best = None
    want = (v - u * 0.7).normalized()
    for i in range(6):
        f = bm.faces.get([a[i], a[(i + 1) % 6], b[(i + 1) % 6], b[i]])
        sc = (f.calc_center_median() - P(0.565)).normalized().dot(want)
        if best is None or sc > best[0]: best = (sc, f)
    thumb_faces.append((best[1], S, d, u, v, P(0.565)))

# ---------------- cloth (hangs from belt ring T1)
hem = []
for k in range(24):
    j = k // 2
    a = T1[j].co; b = T1[(j + 1) % 12].co
    p = a if k % 2 == 0 else (a + b) * 0.5
    ang = math.radians(k * 15)
    sideness = abs(math.sin(ang))
    z = 0.64 + 0.05 * sideness - 0.09 * (p.x / 0.2) - (0.05 if k % 2 else 0) + random.uniform(-0.02, 0.02)
    cen = V((0, 0.01, 0))
    rad = V((p.x, p.y - 0.01, 0))
    sc = 1.2 + 0.08 * sideness + (0.04 if k % 2 else 0)
    pos = cen + rad * sc
    pos.z = z
    wt = {'Hips': .5}
    if pos.x > 0.03: wt['UpperLeg.L'] = .5
    elif pos.x < -0.03: wt['UpperLeg.R'] = .5
    else: wt = {'Hips': .5, 'UpperLeg.L': .25, 'UpperLeg.R': .25}
    hem.append(nv(pos, wt))
cloth = []
for j in range(12):
    cloth.append(face([T1[j], T1[(j + 1) % 12], hem[(2 * j + 2) % 24], hem[2 * j + 1], hem[2 * j]], 'cloth'))

# ---------------- extrusions: thumbs & toes
for f, S, d, u, v, hc0 in thumb_faces:
    HA = 'Hand.' + S
    for step, (mv, scl) in enumerate(((0.034, 0.75), (0.034, 0.6))):
        r = bmesh.ops.extrude_discrete_faces(bm, faces=[f])
        nf = r['faces'][0]
        c = nf.calc_center_median()
        dirv = ((c - hc0).normalized() * 0.9 + d * (0.25 + 0.4 * step)).normalized()
        for x in nf.verts:
            o = x.co - c; oa = d * o.dot(d)
            x.co = c + (o - oa) * scl + oa * (0.45 if step == 0 else 0.7) + dirv * mv + d * (0.015 if step == 0 else 0.0)
            W[x] = {HA: 1}
        for ff in set(lf for x in nf.verts for lf in x.link_faces): ff[rl] = RID['hand']
        f = nf
for f, S in toe_faces:
    r = bmesh.ops.extrude_discrete_faces(bm, faces=[f])
    nf = r['faces'][0]
    c = nf.calc_center_median()
    for x in nf.verts:
        o = x.co - c
        x.co = V((c.x + o.x * 0.8, c.y - 0.03, x.co.z * 0.85 if x.co.z > 0.01 else 0.0))
        W[x] = {'Toes.' + S: 1}
    for ff in set(lf for x in nf.verts for lf in x.link_faces): ff[rl] = RID['toe']

# ---------------- normals
body = [f for f in bm.faces if f[rl] not in (6, 8)]
bmesh.ops.recalc_face_normals(bm, faces=body)
for f in cloth:
    c = f.calc_center_median()
    if f.normal.dot(V((c.x, c.y - 0.01, 0))) < 0: f.normal_flip()
for f in hairf:
    c = f.calc_center_median()
    if f.normal.dot(V((c.x, c.y - hcen.y, 0))) < 0: f.normal_flip()

import builtins
builtins._marks = {'Az': HMid[0].co.z, 'chinz': H0[0].co.z, 'Bz': HBrow[1].co.z, 'H0z': H0[3].co.z, 'eyez': HMid[1].co.z * 0.42 + HBrow[1].co.z * 0.58,
    'mouthz': HMid[0].co.z * 0.55 + H0[3].co.z * 0.45, 'hw': HBrow[3].co.x, 'nip': T4[1].co.copy(), 'toey': -0.13, 'headc': V((0, -0.07, 1.68))}
# region attribute, then triangulate
bones = sorted({b for w in W.values() for b in w})
bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method='BEAUTY', ngon_method='BEAUTY')
bm.verts.index_update()
WL = [(vv.index, w) for vv, w in W.items() if vv.is_valid]
me = bpy.data.meshes.new('Cavewoman')
bm.to_mesh(me); bm.free()
ob = bpy.data.objects.new('Cavewoman', me)
bpy.context.collection.objects.link(ob)
for b in bones: ob.vertex_groups.new(name=b)
for i, w in WL:
    tot = sum(w.values())
    for b, x in w.items(): ob.vertex_groups[b].add([i], x / tot, 'REPLACE')
for p in me.polygons: p.use_smooth = False
print('tris', len(me.polygons), 'verts', len(me.vertices))
