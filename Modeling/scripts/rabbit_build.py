# PRIMAL wild rabbit: mesh + weights. Same construction language as build.py (12-vert lofted rings,
# limbs lofted out of the body so the mesh is one connected shell, flat shaded, triangulated).
# Bind pose = neutral standing crouch; resting/sitting posture is authored as an animation pose.
# Blender axes: front = -Y, left = +X, up = +Z, metres, ground at z = 0.
import bpy, bmesh, math, random
from mathutils import Vector as V

random.seed(11)
K = 1.2  # global size: modelled in unit space, scaled uniformly at the end (skeleton + animation offsets use the same K)
SC = bpy.data.scenes['Rabbit']
for o in list(SC.objects):
    if o.name.startswith('Rabbit') and o.type == 'MESH':
        bpy.data.objects.remove(o)

bm = bmesh.new()
rl = bm.faces.layers.int.new('region')
RID = {'body': 0, 'head': 1, 'hind': 2, 'foot': 3, 'front': 4, 'ear': 5, 'tail': 6, 'paw': 7}
W = {}


def nv(p, w):
    v = bm.verts.new(p); W[v] = dict(w); return v


def face(vs, reg):
    f = bm.faces.new(vs); f[rl] = RID[reg]; return f


N = 12


def ring(c, w, hu, hd, wts, tangent=V((0, -1, 0)), p=0.9, offs=None, jit=0.0):
    """12-vert ring around centre c, perpendicular to tangent (in the YZ plane). j=0 top, j increases towards +X."""
    t = tangent.normalized(); X = V((1, 0, 0)); up = X.cross(t).normalized()
    if up.z < 0: up = -up
    out = []
    for j in range(N):
        a = math.radians(j * 360 / N); s, co = math.sin(a), math.cos(a)
        x = w * math.copysign(abs(s) ** p, s)
        h = (hu if co > 0 else hd) * math.copysign(abs(co) ** p, co)
        pos = c + X * x + up * h
        if offs:
            k = j if j <= N // 2 else N - j
            if k in offs:
                o = V(offs[k]);
                if j > N // 2: o.x = -o.x
                pos += o
        if jit:
            pos += V((random.uniform(-1, 1), random.uniform(-1, 1), random.uniform(-1, 1))) * jit
        wt = wts(j) if callable(wts) else wts
        out.append(nv(pos, wt))
    return out


def bridge(a, b, reg, skip=()):
    for i in range(len(a)):
        if i in skip: continue
        face([a[i], a[(i + 1) % len(a)], b[(i + 1) % len(a)], b[i]], reg)


def cap(r, c, w, reg):
    cv = nv(c, w)
    for i in range(len(r)): face([r[i], r[(i + 1) % len(r)], cv], reg)
    return cv


def mir(j): return (N - j) % N


# ---------------------------------------------------------------- torso
def side(j):  # +1 left, -1 right, 0 centre
    return 0 if j in (0, N // 2) else (1 if j < N // 2 else -1)


def tw(base, thigh=0.0, arm=0.0, tail=0.0):
    """ring weight fn: base dict; lower-side verts share with thigh/upper-arm; rear-top with tail"""
    def f(j):
        w = dict(base); s = side(j); a = j if j <= 6 else 12 - j
        if thigh and s and a >= 3: w['Thigh.' + ('L' if s > 0 else 'R')] = thigh * (1.0 if a in (3, 4) else 0.7)
        if arm and s and a in (4, 5): w['UpperArm.' + ('L' if s > 0 else 'R')] = arm
        if tail and a <= 1: w['Tail'] = tail
        return w
    return f


# (y, z, w, hu, hd, weights)
R0 = ring(V((0, 0.158, 0.126)), 0.054, 0.048, 0.048, tw({"Pelvis": 1}, tail=0.3), V((0, -1, 0.75)))
R1 = ring(V((0, 0.130, 0.147)), 0.086, 0.079, 0.072, tw({'Pelvis': 1}, thigh=0.55), V((0, -1, 0.1)), offs={4: (0.006, 0, 0), 3: (0.004, 0, 0)})
R2 = ring(V((0, 0.082, 0.155)), 0.088, 0.082, 0.077, tw({'Pelvis': .65, 'Spine': .35}, thigh=0.45), V((0, -1, 0.02)), offs={4: (0.006, 0, 0)})
R3 = ring(V((0, 0.028, 0.150)), 0.073, 0.069, 0.067, tw({'Spine': .85, 'Pelvis': .15}, thigh=0.1), V((0, -1, -0.02)))
R4 = ring(V((0, -0.020, 0.141)), 0.062, 0.062, 0.066, tw({'Spine': .35, 'Chest': .65}, arm=0.15), V((0, -1, 0.0)))
R5 = ring(V((0, -0.058, 0.143)), 0.052, 0.054, 0.060, tw({'Chest': 1}, arm=0.35), V((0, -1, 0.25)), offs={6: (0, 0.006, 0)})
R6 = ring(V((0, -0.084, 0.163)), 0.041, 0.042, 0.046, {'Chest': .45, 'Neck': .55}, V((0, -1, 0.7)))
HP = {'Head': 1}


def hj(j):  # lower jaw verts on muzzle
    a = j if j <= 6 else 12 - j
    if a >= 5: return {'Head': .3, 'Jaw': .7}
    return {'Head': .55, 'Nose': .45} if a <= 2 else HP


H0 = ring(V((0, -0.106, 0.190)), 0.039, 0.042, 0.037, {'Neck': .6, 'Head': .4}, V((0, -1, 0.5)))
H1 = ring(V((0, -0.134, 0.200)), 0.045, 0.042, 0.038, HP, V((0, -1, 0.05)), offs={1: (0, 0, 0.003)})
H2 = ring(V((0, -0.162, 0.191)), 0.039, 0.036, 0.034, HP, V((0, -1, -0.25)), offs={3: (0.003, 0, 0.002)})
H3 = ring(V((0, -0.184, 0.174)), 0.025, 0.024, 0.025, hj, V((0, -1, -0.45)), p=0.95)

L_HIND = (3, 4)            # quads j=3..5 between R1 and R2
R_HIND = (mir(5), mir(4))  # 7, 8
L_FRONT = (3, 4)           # between R4 and R5
R_FRONT = (7, 8)
L_EAR = (1,)               # quad j=1..2 between H1 and H2
R_EAR = (10,)
R00 = ring(V((0, 0.174, 0.124)), 0.034, 0.032, 0.033, tw({'Pelvis': 1}, tail=0.5), V((0, -1, 1.1)))
bridge(R00, R0, 'body'); bridge(R0, R1, 'body')
bridge(R1, R2, 'body', skip=L_HIND + R_HIND)
bridge(R2, R3, 'body'); bridge(R3, R4, 'body')
bridge(R4, R5, 'body', skip=L_FRONT + R_FRONT)
bridge(R5, R6, 'body'); bridge(R6, H0, 'head'); bridge(H0, H1, 'head')
bridge(H1, H2, 'head', skip=L_EAR + R_EAR)
bridge(H2, H3, 'head')
nose = cap(H3, V((0, -0.200, 0.166)), {'Nose': .75, 'Jaw': .25}, 'head')
rump = cap(R00, V((0, 0.181, 0.118)), {'Pelvis': .8, 'Tail': .2}, 'body')
NOSE_Y = nose.co.y


# ---------------------------------------------------------------- limb loft (parallel-transported frames)
def loft(base, specs, reg, hint=V((1, 0, 0))):
    c0 = sum((b.co for b in base), V()) / len(base)
    nrm = V()
    for i in range(len(base)):
        nrm += (base[i].co - c0).cross(base[(i + 1) % len(base)].co - c0)
    t0 = nrm.normalized()
    if t0.dot(c0 - V((0, c0.y, 0.15))) < 0: t0 = -t0
    u0 = (hint - t0 * hint.dot(t0)).normalized(); v0 = t0.cross(u0)
    angs = [math.atan2((b.co - c0).dot(v0), (b.co - c0).dot(u0)) for b in base]
    prev = base; rings = []
    for (c, t, ru, rv, wt, reg_i, uh) in specs:
        t = t.normalized(); h = uh or hint
        u = (h - t * h.dot(t)).normalized(); v = t.cross(u)
        r = [nv(c + u * ru * math.cos(a) + v * rv * math.sin(a), wt) for a in angs]
        bridge(prev, r, reg_i or reg); prev = r; rings.append(r)
    return rings


def quadloop(ra, rb, js):
    """boundary loop of the skipped quads js between rings ra, rb"""
    j0, j1 = js[0], js[-1] + 1
    return [ra[j % N] for j in range(j0, j1 + 1)] + [rb[j % N] for j in range(j1, j0 - 1, -1)]


import builtins
LEGS = {}
for s, S in ((1, 'L'), (-1, 'R')):
    m = lambda x, y, z: V((x * s, y, z))
    TH, SH, FT, TO = 'Thigh.' + S, 'Shin.' + S, 'Foot.' + S, 'Toe.' + S
    # ---- hind leg: from the haunch underside down to the hock, then the long foot forward along the ground
    js = L_HIND if s > 0 else R_HIND
    base = quadloop(R1, R2, js)
    for b in base: W[b] = {'Pelvis': .35, TH: .65}
    D = V((0, 0, -1))
    hind = loft(base, [
        (m(0.067, 0.112, 0.080), V((s * 0.15, 0.25, -1)), 0.039, 0.045, {TH: .45, SH: .55}, None, None),   # knee / lower haunch
        (m(0.060, 0.128, 0.038), V((0, 0.35, -1)), 0.016, 0.020, {SH: .7, FT: .3}, None, None),            # shin above hock
        (m(0.060, 0.120, 0.014), V((0, -1, -0.9)), 0.016, 0.014, {FT: 1}, 'foot', None),                    # heel
        (m(0.061, 0.068, 0.010), V((0, -1, 0)), 0.019, 0.010, {FT: .8, TO: .2}, 'foot', None),
        (m(0.062, 0.026, 0.008), V((0, -1, 0)), 0.016, 0.008, {TO: 1}, 'foot', None),
    ], 'hind')
    cap(hind[-1], m(0.062, 0.010, 0.006), {TO: 1}, 'foot')
    # ---- front leg: from the chest underside, elbow back, forearm down, small paw
    UA, FA, PW = 'UpperArm.' + S, 'Forearm.' + S, 'Paw.' + S
    js = L_FRONT if s > 0 else R_FRONT
    base = quadloop(R4, R5, js)
    for b in base: W[b] = {'Chest': .4, UA: .6}
    front = loft(base, [
        (m(0.037, -0.026, 0.072), V((0, 0.25, -1)), 0.017, 0.019, {UA: .5, FA: .5}, None, None),            # elbow
        (m(0.036, -0.038, 0.028), V((0, -0.15, -1)), 0.011, 0.012, {FA: .8, PW: .2}, None, None),          # wrist
        (m(0.036, -0.048, 0.008), V((0, -1, -0.5)), 0.013, 0.010, {PW: 1}, 'paw', None),
    ], 'front')
    cap(front[-1], m(0.036, -0.063, 0.004), {PW: 1}, 'paw')
    # ---- ear: long, flat, slightly cupped and tapered; two bones so it can bend
    EB, ET = 'Ear.' + S, 'EarTip.' + S
    base = quadloop(H1, H2, L_EAR if s > 0 else (mir(2),))
    for b in base: W[b] = {'Head': .5, EB: .5}
    ed = m(0.28, 0.32, 1.0).normalized()
    root = sum((b.co for b in base), V()) / 4
    ear = loft(base, [
        (root + ed * 0.012, ed, 0.016, 0.011, {EB: 1}, 'ear', V((1, -0.6 * s, 0)) * s),
        (root + ed * 0.040, ed, 0.019, 0.010, {EB: .4, ET: .6}, 'ear', V((1, -0.6 * s, 0)) * s),
        (root + ed * 0.064, ed, 0.015, 0.008, {ET: 1}, 'ear', V((1, -0.6 * s, 0)) * s),
    ], 'ear', hint=V((1, -0.6 * s, 0)) * s)
    cap(ear[-1], root + ed * 0.077, {ET: 1}, 'ear')
    LEGS[S] = dict(ear_root=root, ear_dir=ed)

# ---------------------------------------------------------------- tail: a short tuft extruded from the rump
tf = sorted(rump.link_faces, key=lambda f: -f.calc_center_median().z)[:4]
r = bmesh.ops.extrude_face_region(bm, geom=tf)
nvs = [e for e in r['geom'] if isinstance(e, bmesh.types.BMVert)]
cen = sum((v.co for v in nvs), V()) / len(nvs)
for v in nvs:
    v.co = cen + (v.co - cen) * 0.8 + V((0, 0.020, 0.018)); W[v] = {'Tail': 1}
for f in [e for e in r['geom'] if isinstance(e, bmesh.types.BMFace)]:
    f[rl] = RID['tail']
for f in tf: f[rl] = RID['tail']
for f in {f for v in nvs for f in v.link_faces}: f[rl] = RID['tail']

# ---------------------------------------------------------------- finish
bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method='BEAUTY', ngon_method='BEAUTY')
for v in bm.verts: v.co *= K
bm.verts.index_update()
WL = [(vv.index, w) for vv, w in W.items() if vv.is_valid]
bones = sorted({b for w in W.values() for b in w})
me = bpy.data.meshes.new('Rabbit')
bm.to_mesh(me); bm.free()
ob = bpy.data.objects.new('Rabbit', me)
SC.collection.objects.link(ob)
for b in bones: ob.vertex_groups.new(name=b)
for i, w in WL:
    tot = sum(w.values())
    for b, x in w.items(): ob.vertex_groups[b].add([i], x / tot, 'REPLACE')
for p in me.polygons: p.use_smooth = False
builtins._rabbit = dict(legs=LEGS, nose_y=NOSE_Y, K=K)
print('tris', len(me.polygons), 'verts', len(me.vertices), 'dims', tuple(round(x, 3) for x in ob.dimensions), 'groups', bones)
