"""PRIMAL wild horse (Tier III). exec() inside the live Blender (Blender MCP); see Modeling/Horse/IMPLEMENTATION_NOTES.md.
Same construction language as the sheep (scripts/sheep_lib.py: lofted rings, limbs lofted out of the torso, flat shaded,
painted point-filtered textures at 45 texels/m), at horse size: 24-vert body / neck / head rings, 8-vert limbs.
Blender axes: front = -Y, left = +X, up = +Z, metres, ground at z = 0. Real size: a wild (Przewalski / tarpan type)
horse, 1.40 m at the withers, 2.45 m nose to tail root, ~300 kg.

Horse_Base carries per-vertex int 'seg' (index into SEG: its deform bone) and per-face int 'region' (RID), and
mesh['rings'] (ring name -> vertex indices), like the sheep bases.
"""
import bpy, bmesh, math, sys
from mathutils import Vector as V
sys.path.insert(0, r'D:\Vibecoded\OldGame\Modeling\scripts')
import importlib, sheep_lib as L; importlib.reload(L)

ROOT = r'D:\Vibecoded\OldGame\Modeling'
OUT = ROOT + r'\Horse'
N = 24
RID = {'body': 0, 'head': 1, 'leg': 2, 'hoof': 3, 'ear': 4, 'tail': 5, 'hair': 6, 'muzzle': 7}
SEG = ['Pelvis', 'Spine', 'Chest', 'Neck1', 'Neck2', 'Head', 'Jaw', 'Ear.L', 'Ear.R', 'Tail1', 'Tail2', 'Tail3']
for S in 'LR':
    SEG += [b + '.' + S for b in ('Shoulder', 'UpperArm', 'Forearm', 'Cannon', 'Pastern', 'Hoof',
                                  'Thigh', 'Shin', 'HindCannon', 'HindPastern', 'HindHoof')]
L.SEG = SEG; L.RID = RID   # sheep_lib's Build reads its module globals

# ---------------------------------------------------------------- shape data (side profile: top point, bottom point, half width)
# (name, (top y, top z), (bottom y, bottom z), half width, seg). Rear -> front, then neck and head: one chain.
BODY = [
    ('TR', (.845, 1.25), (.87, 1.02), .10, 'Pelvis'),
    ('T0', (.79, 1.33), (.83, .93), .18, 'Pelvis'),
    ('T1', (.65, 1.37), (.70, .84), .245, 'Pelvis'),
    ('T2', (.46, 1.385), (.47, .81), .275, 'Pelvis'),
    ('T3', (.27, 1.36), (.27, .775), .285, 'Spine'),
    ('T4', (.07, 1.335), (.07, .72), .295, 'Spine'),
    ('T5', (-.13, 1.335), (-.13, .71), .30, 'Chest'),
    ('T6', (-.31, 1.365), (-.33, .72), .285, 'Chest'),
    ('T7', (-.46, 1.40), (-.52, .76), .255, 'Chest'),
    ('T8', (-.58, 1.425), (-.70, .82), .22, 'Chest'),
    ('T9', (-.67, 1.43), (-.84, .94), .185, 'Chest'),
    ('N0', (-.761, 1.479), (-.981, 1.069), .16, 'Neck1'),
    ('N1', (-.902, 1.578), (-1.102, 1.218), .13, 'Neck1'),
    ('N2', (-1.050, 1.700), (-1.160, 1.400), .105, 'Neck2'),
    ('N3', (-1.170, 1.820), (-1.100, 1.580), .085, 'Neck2'),
    ('H0', (-1.280, 1.840), (-1.170, 1.510), .095, 'Head'),
    ('H1', (-1.345, 1.775), (-1.243, 1.468), .104, 'Head'),
    ('H2', (-1.410, 1.691), (-1.336, 1.417), .088, 'Head'),
    ('H3', (-1.485, 1.598), (-1.429, 1.370), .069, 'Head'),
    ('H4', (-1.559, 1.510), (-1.508, 1.333), .060, 'Head'),
    ('H5', (-1.619, 1.449), (-1.573, 1.305), .065, 'Head'),
    ('H6', (-1.661, 1.398), (-1.610, 1.296), .052, 'Head'),
]
CAP_REAR = (0, .885, 1.14); CAP_NOSE = (0, -1.675, 1.347)
# extra width on the lower flank (stifle / thigh behind, point of shoulder and forearm top in front)
LOWX = {'T1': .10, 'T2': .14, 'T3': .06, 'T7': .06, 'T8': .10, 'T9': .06}
FORE_JS, HIND_JS = (8, 9, 10), (8, 9, 10)      # left leg patch: ring verts 8..11 (right: mirrored 13..16); 12 = belly line
FORE_BETWEEN, HIND_BETWEEN = ('T7', 'T8'), ('T1', 'T2')
# Legs (left side; right mirrored): ring name, centre, tangent (down the leg), half width (x), half depth (y), seg, bumps
FORE = [
    ('Fa', (.151, -.603, .748), (0, 0, -1), .088, .102, 'Forearm'),                       # elbow support ring
    ('F1', (.150, -.605, .70), (0, 0, -1), .078, .092, 'Forearm', [((0, 1, 0), .02)]),   # elbow behind
    ('F2', (.148, -.605, .59), (0, 0, -1), .064, .076, 'Forearm'),
    ('F3', (.146, -.603, .48), (0, 0, -1), .043, .054, 'Forearm'),
    ('F4', (.146, -.606, .425), (0, 0, -1), .047, .058, 'Cannon', [((0, -1, 0), .008)]),    # knee (carpus)
    ('F5', (.146, -.603, .37), (0, 0, -1), .036, .048, 'Cannon'),
    ('F6', (.146, -.600, .24), (0, 0, -1), .032, .044, 'Cannon'),
    ('F7', (.146, -.597, .16), (0, 0, -1), .040, .050, 'Pastern', [((0, 1, 0), .012)]),   # fetlock
    ('F8', (.146, -.622, .105), (0, -.5, -.86), .034, .038, 'Pastern'),
    ('F9', (.146, -.645, .065), (0, -.25, -.97), .043, .046, 'Hoof'),                      # coronet
    ('F10', (.146, -.660, .006), (0, 0, -1), .056, .062, 'Hoof'),
]
HIND = [
    ('Ga', (.143, .585, .80), (0, .3, -1), .085, .125, 'Shin'),                             # stifle support ring
    ('G1', (.142, .600, .76), (0, .25, -1), .074, .112, 'Shin', [((0, -1, 0), .01)]),     # gaskin
    ('G2', (.140, .628, .64), (0, .15, -1), .054, .084, 'Shin'),
    ('G3', (.138, .645, .545), (0, 0, -1), .040, .062, 'HindCannon', [((0, 1, 0), .022)]),  # point of hock
    ('G4', (.138, .636, .47), (0, -.1, -1), .036, .052, 'HindCannon'),
    ('G5', (.138, .620, .30), (0, -.05, -1), .033, .046, 'HindCannon'),
    ('G6', (.138, .612, .16), (0, 0, -1), .040, .052, 'HindPastern', [((0, 1, 0), .012)]),
    ('G7', (.138, .588, .105), (0, -.5, -.86), .033, .037, 'HindPastern'),
    ('G8', (.138, .566, .065), (0, -.25, -.97), .041, .044, 'HindHoof'),
    ('G9', (.138, .552, .006), (0, 0, -1), .052, .058, 'HindHoof'),
]
# Tail: (name, centre, half width, half depth, seg, region): dock then hair, hanging
TAIL = [('TL0', (0, .80, 1.285), .045, .045, 'Tail1', 'tail'), ('TL1', (0, .875, 1.26), .045, .042, 'Tail1', 'tail'),
        ('TL2', (0, .925, 1.17), .055, .050, 'Tail2', 'hair'), ('TL3', (0, .960, 1.00), .075, .060, 'Tail2', 'hair'),
        ('TL4', (0, .975, .80), .078, .058, 'Tail3', 'hair'), ('TL5', (0, .972, .62), .060, .045, 'Tail3', 'hair')]
TAIL_TIP = (0, .968, .50)
MANE = ['T7', 'T8', 'T9', 'N0', 'N1', 'N2', 'N3', 'H0']   # upright wild-horse mane along the crest
MANE_H = [.03, .06, .09, .11, .12, .12, .11, .07]


def ring_tb(top, bot, w, n=N, p=.9, lowx=0):
    """A ring in the plane through the side-profile points top and bottom (x = 0), half width w.
    lowx widens the lower flanks (peak 135 degrees from the top)."""
    top = V((0, *top)); bot = V((0, *bot)); c = (top + bot) / 2; up = (top - bot).normalized(); h = (top - bot).length / 2
    X = V((1, 0, 0)); out = []
    for j in range(n):
        a = 2 * math.pi * j / n; s, co = math.sin(a), math.cos(a)
        ww = w * (1 + lowx * 2 * max(0, -co) * abs(s))
        out.append(c + X * ww * math.copysign(abs(s) ** p, s) + up * h * math.copysign(abs(co) ** p, co))
    return out


def mirror(spec):
    name, c, t, ru, rv, seg = spec[:6]
    return (name, (-c[0], c[1], c[2]), t, ru, rv, seg) + tuple(spec[6:])


def build():
    B = L.Build('Horse_Base', N=N, fresh=True); B.R = {}
    for name, top, bot, w, seg in BODY:
        B.R[name] = [B.vert(p, seg) for p in ring_tb(top, bot, w, lowx=LOWX.get(name, 0))]
    names = [b[0] for b in BODY]
    skip = {(FORE_BETWEEN): set(FORE_JS) | {N - j - 1 for j in FORE_JS}, (HIND_BETWEEN): set(HIND_JS) | {N - j - 1 for j in HIND_JS}}
    for a, b in zip(names, names[1:]):
        reg = 'head' if b.startswith('H') and b not in ('H0',) else 'body'
        if b in ('H5', 'H6'): reg = 'muzzle'
        B.bridge(a, b, reg, skip=skip.get((a, b), ()))
    B.cap('TR', CAP_REAR, 'body', 'Pelvis'); B.cap('H6', CAP_NOSE, 'muzzle', 'Head')
    # legs out of the body patches
    for side in 'LR':
        for (ra, rb), js, specs, hoof_seg in ((FORE_BETWEEN, FORE_JS, FORE, 'Hoof'), (HIND_BETWEEN, HIND_JS, HIND, 'HindHoof')):
            js2 = js if side == 'L' else [N - j - 1 for j in reversed(js)]
            base = B.quadloop(ra, rb, list(js2))
            B.R[('F0.' if specs is FORE else 'G0.') + side] = base
            sp = []
            for s in specs:
                s = s if side == 'L' else mirror(s)
                name, c, t, ru, rv, seg = s[:6]; bumps = s[6] if len(s) > 6 else ()
                reg = 'hoof' if name in ('F10', 'G9') else 'leg'   # coronet -> ground: the hoof wall
                sp.append((V(c), t, ru, rv, reg, seg + '.' + side, bumps))
            rings = B.loft(base, sp, centre=V((0, sp[0][0].y, 1.0)), names=[s[0] + '.' + side for s in specs])
            tip = specs[-1][1]; tip = V((tip[0] if side == 'L' else -tip[0], tip[1], 0))
            B.cap(rings[-1], tip, 'hoof', hoof_seg + '.' + side)
    tail(B); mane(B); ears(B); forelock(B)
    ob = B.done(flat=True); refine_muzzle(ob.data, MUZZLE); return ob


def tube(B, specs, tip, axis_hint=V((1, 0, 0)), n=8, start_cap=None):
    """Closed tube along specs (name, centre, half width, half depth, seg, region): tangent from neighbours."""
    rings = []; P = [V(s[1]) for s in specs]
    for k, s in enumerate(specs):
        name, c, ru, rv, seg, reg = s
        t = (P[min(k + 1, len(P) - 1)] - P[max(k - 1, 0)]).normalized()
        u = (axis_hint - t * axis_hint.dot(t)).normalized(); v = t.cross(u)
        r = [B.vert(V(c) + u * ru * math.cos(2 * math.pi * i / n) + v * rv * math.sin(2 * math.pi * i / n), seg) for i in range(n)]
        if rings: B.bridge(rings[-1], r, reg)
        B.R[name] = r; rings.append(r)
    B.cap(rings[-1], tip, specs[-1][5], specs[-1][4])
    sc = start_cap or (P[0] - (P[1] - P[0]).normalized() * .02)
    cv = B.vert(sc, specs[0][4]); r = rings[0]
    for i in range(n): B.face([r[(i + 1) % n], r[i], cv], specs[0][5])
    return rings


def tail(B):
    tube(B, TAIL, TAIL_TIP)


def mane(B):
    """An upright mane: a closed wedge on the crest (two base verts sunk into the skin, a ridge), wavy top."""
    prev = None
    for k, (rn, h) in enumerate(zip(MANE, MANE_H)):
        r = B.R[rn]; top = r[0].co.copy(); seg = SEG[r[0][B.sl]]
        up = (top - (r[N // 2].co)).normalized()
        side = V((1, 0, 0))
        tri = [B.vert(top - up * .012 + side * .03, seg), B.vert(top + up * (h + (.012 if k % 2 else 0)), seg),
               B.vert(top - up * .012 - side * .03, seg)]
        if prev:
            for i in range(3):
                B.face([prev[i], prev[(i + 1) % 3], tri[(i + 1) % 3], tri[i]], 'hair')
        else:
            B.face(tri[::-1], 'hair')
        prev = tri
    B.face(prev, 'hair')


def ears(B):
    h0 = B.R['H0']; top = h0[0].co
    for s, S in ((1, 'L'), (-1, 'R')):
        base = top + V((s * .055, .025, -.012)); d = V((s * .32, .30, .90)).normalized()
        fwd = V((0, -1, .2)).normalized()
        u = (fwd - d * fwd.dot(d)).normalized(); w = d.cross(u)
        rings = []
        for t, ru, rv in ((0, .032, .022), (.07, .030, .024), (.135, .010, .010)):
            c = base + d * t
            rings.append([B.vert(c + u * ru * math.cos(2 * math.pi * i / 6) + w * rv * math.sin(2 * math.pi * i / 6), 'Ear.' + S) for i in range(6)])
        B.bridge(rings[0], rings[1], 'ear'); B.bridge(rings[1], rings[2], 'ear')
        B.cap(rings[2], base + d * .16 + u * .004, 'ear', 'Ear.' + S)
        cv = B.vert(base - d * .02, 'Ear.' + S); r = rings[0]
        for i in range(6): B.face([r[(i + 1) % 6], r[i], cv], 'ear')
        B.R['E0.' + S] = rings[0]


def forelock(B):
    """A short tuft between the ears falling onto the forehead (wild horses: sparse)."""
    a = B.R['H0'][0].co; b = B.R['H1'][0].co
    root = a + (b - a) * .2; fwd = (b - a).normalized()
    up = V((0, -.6, .8)).normalized()
    pts = [root + V((.03, 0, 0)), root + V((-.03, 0, 0)), root + up * .03 + fwd * .01, root + fwd * .13 + V((0, -.012, .012))]
    v = [B.vert(p, 'Head') for p in pts]
    for f in ((0, 2, 3), (2, 1, 3), (1, 0, 3), (0, 1, 2)): B.face([v[i] for i in f], 'hair')


# ---------------------------------------------------------------- rig (Tier III: every leg articulated to the hoof)
PARENT = {'Pelvis': 'Root', 'Spine': 'Pelvis', 'Chest': 'Spine', 'Neck1': 'Chest', 'Neck2': 'Neck1', 'Head': 'Neck2',
          'Jaw': 'Head', 'Ear.L': 'Head', 'Ear.R': 'Head', 'Tail1': 'Pelvis', 'Tail2': 'Tail1', 'Tail3': 'Tail2'}
for S in 'LR':
    PARENT.update({'Shoulder.' + S: 'Chest', 'UpperArm.' + S: 'Shoulder.' + S, 'Forearm.' + S: 'UpperArm.' + S,
                   'Cannon.' + S: 'Forearm.' + S, 'Pastern.' + S: 'Cannon.' + S, 'Hoof.' + S: 'Pastern.' + S,
                   'Thigh.' + S: 'Pelvis', 'Shin.' + S: 'Thigh.' + S, 'HindCannon.' + S: 'Shin.' + S,
                   'HindPastern.' + S: 'HindCannon.' + S, 'HindHoof.' + S: 'HindPastern.' + S})
CONNECT = {'Neck2', 'Head', 'Tail2', 'Tail3'} | {b + '.' + S for S in 'LR' for b in (
    'UpperArm', 'Forearm', 'Cannon', 'Pastern', 'Hoof', 'Shin', 'HindCannon', 'HindPastern', 'HindHoof')}
# joint rings: (parent bone, child bone, ring); 50/50 on the ring, 82/18 on the rings either side
JOINTS = [('Pelvis', 'Spine', 'T3'), ('Spine', 'Chest', 'T5'), ('Chest', 'Neck1', 'N0'), ('Neck1', 'Neck2', 'N2'),
          ('Neck2', 'Head', 'H0'), ('Tail1', 'Tail2', 'TL2'), ('Tail2', 'Tail3', 'TL4')]
for S in 'LR':
    JOINTS += [('UpperArm.' + S, 'Forearm.' + S, 'Fa.' + S), ('Forearm.' + S, 'Cannon.' + S, 'F4.' + S),
               ('Cannon.' + S, 'Pastern.' + S, 'F7.' + S), ('Pastern.' + S, 'Hoof.' + S, 'F9.' + S),
               ('Thigh.' + S, 'Shin.' + S, 'Ga.' + S), ('Shin.' + S, 'HindCannon.' + S, 'G3.' + S),
               ('HindCannon.' + S, 'HindPastern.' + S, 'G6.' + S), ('HindPastern.' + S, 'HindHoof.' + S, 'G8.' + S)]
ORDER = [b[0] for b in BODY]
LEG_CHAINS = [['F0'] + [f[0] for f in FORE], ['G0'] + [h[0] for h in HIND]]
# body skin that rides the upper limb bones: bone -> (max share, full within, none beyond) metres from the bone
SLIDE = {'Thigh': (.85, .10, .25), 'UpperArm': (.80, .08, .20), 'Shoulder': (.55, .07, .17)}
SOCKETS = {'Saddle': ('Chest', (0, -.24, 1.385), (0, -.04, 1.385)),   # rider seat, behind the withers (future riding)
           'Bit': ('Head', (0, -1.57, 1.36), (0, -1.63, 1.36))}     # mouth corner: reins / lead rope


def neighbours_of(key):
    """Rings either side of a joint ring along its chain."""
    if key in ORDER:
        i = ORDER.index(key); return [ORDER[i - 1]] if i else [], [ORDER[i + 1]] if i + 1 < len(ORDER) else []
    stem, _, side = key.partition('.'); sd = '.' + side if side else ''
    for chain in LEG_CHAINS + [[t[0] for t in TAIL]]:
        if stem in chain:
            i = chain.index(stem); return [chain[i - 1] + sd] if i else [], [chain[i + 1] + sd] if i + 1 < len(chain) else []
    raise KeyError(key)


def joints(base):
    me = base.data; R = L.rings_of(me)
    co = lambda k: sum((me.vertices[i].co for i in R[k]), V()) / len(R[k])
    J = {'Root': (V((0, 0, 0)), V((0, -.25, 0)))}
    J['Pelvis'] = (co('T3'), co('T0')); J['Spine'] = (co('T3'), co('T5')); J['Chest'] = (co('T5'), co('T9'))
    J['Neck1'] = (V((0, -.74, 1.13)), co('N2'))   # C7: low in the chest, so the neck reaches the ground
    J['Neck2'] = (co('N2'), co('H0')); J['Head'] = (co('H0'), V(CAP_NOSE))
    J['Jaw'] = (V((0, -1.24, 1.55)), V((0, -1.61, 1.32)))
    J['Tail1'] = (co('TL0'), co('TL2')); J['Tail2'] = (co('TL2'), co('TL4')); J['Tail3'] = (co('TL4'), V(TAIL_TIP))
    for s, S in ((1, 'L'), (-1, 'R')):
        e = R['E0.' + S]; tip = max((me.vertices[i].co for i in range(len(me.vertices))
                                      if SEG[me.attributes['seg'].data[i].value] == 'Ear.' + S), key=lambda p: p.z)
        J['Ear.' + S] = (co('E0.' + S), tip)
        f = lambda k: co('F%d.%s' % (k, S)); g = lambda k: co('G%d.%s' % (k, S))
        elbow = V((s * .15, -.595, .775)); stifle = V((s * .19, .30, .85))
        J['Shoulder.' + S] = (V((s * .12, -.42, 1.30)), V((s * .16, -.78, 1.04)))
        J['UpperArm.' + S] = (J['Shoulder.' + S][1], elbow)
        J['Forearm.' + S] = (elbow, f(4)); J['Cannon.' + S] = (f(4), f(7)); J['Pastern.' + S] = (f(7), f(9))
        J['Hoof.' + S] = (f(9), V((f(10).x, f(10).y - .06, 0)))
        J['Thigh.' + S] = (V((s * .17, .50, 1.12)), stifle)
        J['Shin.' + S] = (stifle, g(3)); J['HindCannon.' + S] = (g(3), g(6)); J['HindPastern.' + S] = (g(6), g(8))
        J['HindHoof.' + S] = (g(8), V((g(9).x, g(9).y - .055, 0)))
    for n, (par, h, t) in SOCKETS.items(): J[n] = (V(h), V(t))
    return J


def seg_dist(p, a, b):
    d = b - a; t = max(0, min(1, (p - a).dot(d) / d.length_squared)); return (p - (a + d * t)).length


def weights(base, J):
    me = base.data; R = L.rings_of(me); names = L.seg_names(me)
    W = [{n: 1.0} for n in names]; ring = set()
    for p, c, k in JOINTS:
        for i in R[k]: W[i] = {p: .5, c: .5}; ring.add(i)
    for p, c, k in JOINTS:
        before, after = neighbours_of(k)
        for keys, own, other in ((before, p, c), (after, c, p)):
            for kk in keys:
                for i in R.get(kk, ()):
                    if i in ring: continue
                    if W[i] == {own: 1.0}: W[i] = {own: .82, other: .18}
                    else: W[i][other] = W[i].get(other, 0) + .18
    # flank / shoulder skin slides with the upper limb bones (the horse's thigh and shoulder are on the body surface)
    for i, v in enumerate(me.vertices):
        if names[i] not in ('Pelvis', 'Spine', 'Chest', 'Neck1') and i not in set(R['F0.L'] + R['F0.R'] + R['G0.L'] + R['G0.R']):
            continue
        for s, S in ((1, 'L'), (-1, 'R')):
            if v.co.x * s < .015: continue
            for b, (mx, near, far) in SLIDE.items():
                d = seg_dist(v.co, *J[b + '.' + S])
                share = mx * L.ss(far, near, d)
                if share <= W[i].get(b + '.' + S, 0): continue
                rest = 1 - share; W[i] = {k: x * rest for k, x in W[i].items() if k != b + '.' + S}
                W[i][b + '.' + S] = share
    out = []
    for w in W:
        top = sorted(w.items(), key=lambda kv: -kv[1])[:3]; t = sum(x for _, x in top)
        out.append({k: x / t for k, x in top})
    return out


def build_rig(meshes, name='Horse'):
    base = bpy.data.objects[name + '_Base']; J = joints(base); W = weights(base, J)
    old = bpy.data.objects.get(name + '_Rig')
    if old: bpy.data.objects.remove(old)
    arm = bpy.data.armatures.new(name + '_Rig'); rig = bpy.data.objects.new(name + '_Rig', arm)
    bpy.context.scene.collection.objects.link(rig)
    for o in bpy.context.scene.objects: o.select_set(False)
    bpy.context.view_layer.objects.active = rig; rig.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT'); eb = arm.edit_bones; X = V((1, 0, 0))
    for n, (h, t) in J.items():
        b = eb.new(n); b.head = h; b.tail = t
    for n, p in PARENT.items(): eb[n].parent = eb[p]; eb[n].use_connect = n in CONNECT
    for n, (par, h, t) in SOCKETS.items(): eb[n].parent = eb[par]; eb[n].use_deform = False
    for b in eb: b.align_roll(X.cross(b.tail - b.head) if abs((b.tail - b.head).normalized().x) < .9 else V((0, 0, 1)))
    eb['Root'].use_deform = False
    for S in 'LR':
        for ctl, src in (('ForeCtl.', 'Cannon.'), ('HindCtl.', 'HindCannon.')):
            c = eb.new(ctl + S); s = eb[src + S]
            c.head = s.head.copy(); c.tail = s.tail.copy(); c.roll = s.roll; c.parent = eb['Root']; c.use_deform = False
    bpy.ops.object.mode_set(mode='OBJECT')
    arm.display_type = 'STICK'; rig.show_in_front = True
    for S in 'LR':
        for upper, lower, foot, ctl in (('UpperArm.', 'Forearm.', 'Cannon.', 'ForeCtl.'), ('Thigh.', 'Shin.', 'HindCannon.', 'HindCtl.')):
            ik = rig.pose.bones[lower + S].constraints.new('IK')
            ik.target = rig; ik.subtarget = ctl + S; ik.use_tail = True; ik.chain_count = 2; ik.use_stretch = False
            ik.mute = True   # authoring helper: on only while posing with the controls
            cr = rig.pose.bones[foot + S].constraints.new('COPY_ROTATION'); cr.target = rig; cr.subtarget = ctl + S; cr.mute = True
    for pb in rig.pose.bones: pb.rotation_mode = 'XYZ'
    deform = [b.name for b in arm.bones if b.use_deform]
    for ob in meshes:
        ob.parent = rig; ob.matrix_parent_inverse.identity(); ob.location = (0, 0, 0)
        for mo in list(ob.modifiers):
            if mo.type == 'ARMATURE': ob.modifiers.remove(mo)
        ob.vertex_groups.clear(); groups = {n: ob.vertex_groups.new(name=n) for n in deform}
        for i, w in enumerate(W):
            for n, x in w.items(): groups[n].add([i], x, 'REPLACE')
        ob.modifiers.new('Armature', 'ARMATURE').object = rig
    return rig, J


def pose(rig, angles):
    """angles: bone -> (x, y, z) degrees, local (sagittal bending = local X). Everything else at rest."""
    for pb in rig.pose.bones:
        pb.rotation_mode = 'XYZ'; pb.rotation_euler = [math.radians(a) for a in angles.get(pb.name, (0, 0, 0))]
        pb.location = (0, 0, 0)
    bpy.context.view_layer.update()


def rebuild():
    """Horse_Base (hidden, unrigged reference) -> Horse (the live skinned mesh) + Horse_Rig."""
    base = build()
    old = bpy.data.objects.get('Horse')
    mats = list(old.data.materials) if old else []
    if old: bpy.data.objects.remove(old)
    me = base.data.copy(); me.name = 'Horse'
    for m in mats: me.materials.append(m)
    ob = bpy.data.objects.new('Horse', me); bpy.context.scene.collection.objects.link(ob)
    base.hide_set(True); base.hide_render = True
    rig, J = build_rig([ob])
    return ob, rig


# ---------------------------------------------------------------- coats: one UV layout, one texture per coat (45 texels/m)
# Painted as the wolf and the rabbit are (wolf_build.py / rabbit_paint.py): a few big colour zones placed on the anatomy
# (dark back, body, pale underside, points), each in four close tones laid down as broad patches that follow the fur.
# Nothing is chosen per texel: `patch` is smooth over about 4 x 10 texels, so tones and zone edges form clusters and tufts.
# The painted top light uses the face normal, so every facet is one clean plane, as on the wolf.
from mathutils import noise as mnoise
ss, mix, nz = L.ss, L.mix, L.nz
REG = []; LM = {}   # face regions; landmarks measured on Horse_Base
BODY_FUR, LEG_FUR, MANE_FUR, TAIL_FUR = (11, 4.5, 11), (14, 14, 5), (4, 17, 4), (16, 16, 2.5)   # patch frequency per axis (1/m): low = along the fur


def patch(p, f=BODY_FUR, seed=0):
    """0..1, smooth: the fur patch this point lies in, stretched along the fur."""
    return max(0, min(1, .5 + .75 * mnoise.noise(V((p[0] * f[0] + seed * 17.3, p[1] * f[1] + seed * 5.1, p[2] * f[2])))))


def tones(c):
    """Four close tones, darkest first, almost no hue shift."""
    f = lambda k, o=(0, 0, 0): tuple(max(0, min(255, c[i] * k + o[i])) for i in range(3))
    return [f(.74, (-2, -2, 0)), f(.88), tuple(c), f(1.10, (4, 3, 0))]


def pick(T, v):
    """Tone for a value around .5: mostly the base, shade and light only where the form or a patch calls for them."""
    return T[0] if v < .24 else T[1] if v < .43 else T[2] if v < .68 else T[3]


def house_light(c, n):
    """sheep_lib.light (the painted top light every animal carries)."""
    k = .88 + .16 * max(-.4, min(1, n[2] * .6 + .4))
    return tuple(v * k for v in c)


# Muted, earthy keys in the range of the existing animals. back = along the topline, belly = underside
COATS = {
    'Bay': dict(body=(128, 88, 64), back=(98, 69, 53), belly=(146, 108, 80), points=(58, 48, 43), hair=(50, 42, 38),
                muzzle=(72, 60, 54), hoof=(54, 46, 40), ears='points', fore=.50, hind=.58, marks=('star',)),
    'Dun': dict(body=(170, 146, 110), back=(146, 123, 92), belly=(204, 188, 156), pale=(204, 188, 156), points=(86, 71, 58),
                stripe=(96, 78, 60), hair=(70, 58, 48), muzzle=(196, 180, 150), hoof=(56, 48, 42), ears='points',
                fore=.44, hind=.50, marks=()),
    'Chestnut': dict(body=(146, 100, 72), back=(120, 80, 58), belly=(164, 122, 90), hair=(170, 130, 96), hair_root=(124, 82, 58),
                     muzzle=(112, 88, 76), hoof=(76, 66, 56), ears=None, fore=0, hind=0, marks=('blaze', 'sock_hl', 'coronet_fr')),
    'Grey': dict(body=(158, 156, 150), back=(130, 128, 124), belly=(184, 181, 172), points=(100, 97, 94), hair=(116, 112, 108),
                 muzzle=(74, 68, 66), hoof=(56, 52, 50), head=(166, 163, 156), ears=None, fore=.40, hind=.46, marks=('dapples',)),
}
WHITE = (204, 200, 190); HORN = (150, 128, 98); EYE = (36, 28, 24); INNER_EAR = (96, 76, 68)
# muscle masses in the side view (y, z, ry, rz, gain, region): highlighted on the outer, upper side
DOMES = [(.50, 1.13, .30, .25, .17, 'body'), (-.60, 1.12, .14, .27, .15, 'body'), (-.08, 1.04, .38, .22, .10, 'body'),
         (-.92, 1.40, .20, .16, .11, 'body'), (.40, .93, .14, .12, .10, 'body'),
         (-.60, .61, .08, .13, .12, 'leg'), (.59, .70, .10, .11, .10, 'leg')]
GROOVES = [((-.40, 1.32), (-.53, .84), .035, .11),   # behind the shoulder blade
           ((.24, 1.10), (.33, .83), .03, .10),     # flank, in front of the stifle
           ((-.93, 1.13), (-1.07, 1.60), .025, .07),  # jugular groove
           ((.64, 1.30), (.70, .92), .03, .07)]     # back of the haunch (hamstring line)


def landmarks(me):
    R = L.rings_of(me); co = lambda k, j: me.vertices[R[k][j]].co
    eye = (co('H1', 5) + co('H2', 5)) / 2 * .55 + (co('H1', 4) + co('H2', 4)) / 2 * .45
    return {'eye': V((abs(eye.x), eye.y, eye.z)), 'nose': V(CAP_NOSE),
            'chin': (co('H6', 12) + co('H5', 12)) / 2, 'jowl': co('H1', 12),
            'face': [co(k, 0) for k in ('H0', 'H1', 'H2', 'H3', 'H4', 'H5', 'H6')]}


def _seg2(p, a, b):
    """Distance in the side view (y, z) from p to segment ab."""
    a = V(a); b = V(b); q = V((p[1], p[2])); d = b - a; t = max(0, min(1, (q - a).dot(d) / d.length_squared))
    return (q - (a + d * t)).length


def form_value(p, n, r):
    """0..1 value of the surface: anatomy first, light second, a whisper of noise last."""
    x, y, z = p; ax = abs(x); side = n[0] * math.copysign(1, x) if ax > 1e-4 else 0
    v = .52 + .13 * n[2] + .04 * -n[1] + .04 * side
    reg = 'leg' if r == RID['leg'] else 'body' if r in (RID['body'], RID['tail']) else None
    for cy, cz, ry, rz, gain, where in DOMES:
        if where != reg: continue
        d = math.hypot((y - cy) / ry, (z - cz) / rz)
        if d < 1: v += gain * (1 - d * d) * max(0, .3 + .7 * side)
        if where == 'body' and gain > .14 and (z < cz or y > cy):            # the mass's lower / rear edge turns away
            v -= gain * .7 * ss(.82, 1, d) * ss(1.22, 1, d)
    if r == RID['body']:
        for a, b, w, depth in GROOVES:
            v -= depth * ss(w, 0, _seg2(p, a, b)) * (ax > .06)
        v -= .13 * ss(.08, 0, (V((y, z)) - V((-.53, .83))).length)          # elbow pit
        v -= .07 * ss(1.20, 1.34, z) * (r == RID['body'])                    # deeper colour along the back (bay / dun / chestnut)
    if r == RID['leg']:
        v += .07 * max(0, -n[1]) * ss(.5, .3, z)                             # cannon fronts catch light
        v -= .08 * max(0, n[1]) * ss(.5, .3, z)                              # tendon backs in shade
        v -= .08 * max(0, -side)                                             # inner side of the leg
    if r in (RID['head'], RID['muzzle']):
        face = n[1] * -.78 + n[2] * .62                                      # the flat front of the face
        v += .10 * ss(.6, .9, face)
        J = LM['jowl']; d = math.hypot((y - (J.y - .03)) / .085, (z - (J.z + .08)) / .085)
        if d < 1: v += .14 * (1 - d * d) * max(0, side)                      # round cheek
        v -= .10 * ss(.85, 1, d) * ss(1.25, 1, d) * (z < J.z + .08)          # shadow under the cheek
        E = LM['eye']; de = (V((ax, y, z)) - E).length
        v -= .08 * ss(.05, .025, de); v += .07 * ss(.02, 0, abs(z - E.z - .03)) * ss(.05, .02, abs(y - E.y)) * (ax > .05)   # socket, brow
    v -= .22 * ss(-.15, -.75, n[2])                                          # belly, under the jaw, under the neck
    return v


# ---------------------------------------------------------------- heads: sculpted muzzle + a 90 texels/m head (the wolf's head density)
# Works in place on any mesh with the horse's head rings (horse, stag, doe): existing vertices only move, the two new rings
# are appended, so vertex order, weights, seg, rig and clips stay valid.
# Head frame (side view): a = metres from the centre of ring H1 along the face towards the nose, h = metres above that axis.
HEAD_DENS = 90.0
MUZZLE = dict(   # ring: (top a, h), (bottom a, h), half width. H5b and H7 are new; H7 rolls the front of the lips
    rings={'H5': ((.362, .070), (.410, -.084), .064), 'H5b': ((.402, .069), (.434, -.074), .069),
           'H6': ((.438, .058), (.456, -.062), .066), 'H7': ((.466, .036), (.468, -.046), .050)},
    tip=(.480, -.004), boxy=.72, pit=.017, flare=.006, groove=.006, lip_back=.010, lip_in=.86, brow=.006)
NOSTRIL_J, MOUTH_J = 4, 8


class Head:
    """The head frame of a mesh (k: the doe's scale)."""
    def __init__(self, me, k=1.0):
        R = L.rings_of(me); c = lambda n: sum((me.vertices[i].co for i in R[n]), V()) / len(R[n])
        self.k = k; self.o = V(me['head_o']) if 'head_o' in me else c('H1')
        self.d = V(me['head_d']) if 'head_d' in me else (c('H6') - c('H1')).normalized()
        self.n = V((0, self.d.z, -self.d.y)); self.n *= 1 if self.n.z > 0 else -1

    def point(self, x, a, h): return self.o + (self.d * a + self.n * h) * self.k + V((x * self.k, 0, 0))

    def local(self, p):
        q = (V(p) - self.o) / self.k; return q.dot(self.d), q.dot(self.n)


def refine_muzzle(me, spec, k=1.0, wide=1.0):
    """Rounded muzzle with flared nostrils, a lip groove, a set-back lower lip and a light brow over the eye."""
    assert 'H7' not in me['rings'], 'already refined'
    F = Head(me, k); me['head_o'] = list(F.o); me['head_d'] = list(F.d)
    bm = bmesh.new(); bm.from_mesh(me); bm.verts.ensure_lookup_table(); R = {n: [bm.verts[i] for i in v] for n, v in L.rings_of(me).items()}
    h6 = set(R['H6']); tip = next(v for f in R['H6'][0].link_faces for v in f.verts if len(set(e.other_vert(v) for e in v.link_edges) & h6) == N)
    seen = {}
    for f in bm.faces:
        if len(f.verts) == 4 and len(h6 & set(f.verts)) == 2 and len(set(R['H5']) & set(f.verts)) == 2: seen['q'] = f
        if tip in f.verts: seen['t'] = f
    ex = {'H5b': R['H5'], 'H7': R['H6']}
    for name, src in ex.items(): R[name] = [bm.verts.new(v.co, v) for v in src]      # copies the weights and seg
    faces = []
    for a, b, e in (('H5', 'H5b', 'q'), ('H5b', 'H6', 'q'), ('H6', 'H7', 't')):
        for j in range(N): faces.append(bm.faces.new([R[a][j], R[a][(j + 1) % N], R[b][(j + 1) % N], R[b][j]], seen[e]))
    for j in range(N): faces.append(bm.faces.new([R['H7'][j], R['H7'][(j + 1) % N], tip], seen['t']))
    old = [f for f in bm.faces if f not in faces and (tip in f.verts or (len(h6 & set(f.verts)) == 2 and len(set(R['H5']) & set(f.verts)) == 2))]
    bmesh.ops.delete(bm, geom=old, context='FACES_ONLY')
    for e in [e for e in bm.edges if e.is_wire]: bm.edges.remove(e)       # the old spans the new rings replace
    for name, (top, bot, w) in spec['rings'].items():
        for j in range(N):
            t = 2 * math.pi * j / N; s, co = math.sin(t), math.cos(t); m = min(j, N - j)
            u = .5 - .5 * math.copysign(abs(co) ** .9, co)                     # 0 top .. 1 bottom
            x = w * wide * math.copysign(abs(s) ** spec['boxy'], s) if m % 12 else 0
            a, h = top[0] + (bot[0] - top[0]) * u, top[1] + (bot[1] - top[1]) * u; sg = 1 if x >= 0 else -1
            if m > MOUTH_J: x *= spec['lip_in']; a -= spec['lip_back'] * (name in ('H6', 'H7'))      # lower lip behind the upper
            if m == MOUTH_J and name != 'H5': x -= sg * spec['groove']
            if m == MOUTH_J - 1: x += sg * spec['groove'] * .4
            if name == 'H6' and m == NOSTRIL_J: x -= sg * spec['pit']; a -= spec['pit'] * .3         # the nostril's pit ...
            if (name == 'H6' and m in (3, 5)) or (name in ('H5b', 'H7') and m == NOSTRIL_J): x += sg * spec['flare']   # ... and its wing
            R[name][j].co = F.point(x, a, h)
    tip.co = F.point(0, *spec['tip'])
    for rn in ('H1', 'H2'):
        for j in (4, N - 4): R[rn][j].co.x += math.copysign(spec['brow'] * k, R[rn][j].co.x)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:]); bm.verts.index_update()
    rings = {n: [v.index for v in vs] for n, vs in R.items()}
    bm.to_mesh(me); bm.free(); me['rings'] = rings
    for p in me.polygons: p.use_smooth = False


HEAD_RINGS = ['H0', 'H1', 'H2', 'H3', 'H4', 'H5', 'H5b', 'H6', 'H7']


def head_uv(me, at, res, k=1.0):
    """Gives the head its own pair of islands at HEAD_DENS in free atlas space (texel `at`); every other UV stays put.
    Each half is one island: u runs along the face from the nose to the poll, v round the ring, so texels line up with the
    eye, lips and jaw. The right half is the left one mirrored on a whole texel. Returns (width, height) used."""
    reg = [a.value for a in me.attributes['region'].data]; R = L.rings_of(me); F = Head(me, k); co = lambda i: me.vertices[i].co
    heads = [i for i, r in enumerate(reg) if r in (RID['head'], RID['muzzle'])]; T = {}
    for a, rn in enumerate(HEAD_RINGS):
        r = R[rn]; arc = [0]
        for q in range(12): arc.append(arc[-1] + (co(r[q + 1]) - co(r[q])).length)
        if rn == 'H5': even = [x / arc[-1] for x in arc]
        if rn in ('H5b', 'H6', 'H7'):                       # the nostril pit must not shear the grid: spread these rings as H5
            total = sum((co(r[q + 2]) - co(r[q])).length for q in range(0, 12, 2)); arc = [x * total for x in even]
        for q in range(13):
            u = -F.local(co(r[q]))[0] * k if rn != 'H7' else T[R['H6'][q]].x - (co(r[q]) - co(R['H6'][q])).length
            T[r[q]] = V((u, arc[6] - arc[q]))
    rim = set(R['H7']); tip = next(i for p in me.polygons if len(p.vertices) == 3 and len(rim & set(p.vertices)) == 2 for i in p.vertices if i not in rim)
    m = T[R['H7'][6]]; T[tip] = V((m.x - (co(tip) - co(R['H7'][6])).length, 0))
    x0, y0 = min(u.x for u in T.values()), min(u.y for u in T.values()); D = HEAD_DENS
    W, Hh = (math.ceil(D * (max(u[c] for u in T.values()) - m)) for c, m in ((0, x0), (1, y0)))
    T = {i: V(((u.x - x0) * D + at[0], (u.y - y0) * D + at[1])) for i, u in T.items()}
    twin = {r[N - q]: r[q] for r in (R[rn] for rn in HEAD_RINGS) for q in range(1, 12)}; uv = me.uv_layers.active.data
    for f in heads:
        p = me.polygons[f]; left = p.center.x > 0
        for i in p.loop_indices:
            vi = me.loops[i].vertex_index; u = T[vi if left else twin.get(vi, vi)]
            uv[i].uv = V((u.x, u.y if left else 2 * (at[1] + Hh + 2) - u.y)) / res
    return W, 2 * Hh + 4


# Eyes, drawn texel by texel (90 texels/m). Columns run nose -> ear, rows top -> bottom. k lash line and corners, p the wide
# horizontal pupil of a grazing animal, i / j iris (lit / shaded), h highlight, d upper-lid fold, l lower lid
EYE_ART = ["..dddd.",
           ".dkkkkd",
           ".kjihik",
           "kjpppik",
           ".lkjjk.",
           "..lll.."]
EYE_COL = {'k': (30, 24, 21), 'p': (22, 17, 16), 'i': (98, 66, 42), 'j': (68, 46, 33), 'h': (146, 132, 116)}


def line_dist(p, pts):
    best = 9
    for a, b in zip(pts, pts[1:]): best = min(best, seg_dist(V(p), a, b))
    return best


def face_marks(me, k=1.0):
    """Landmarks of the sculpted head: nostril pit, mouth line (front of the lips -> corner), frame. |x| space."""
    R = L.rings_of(me); co = lambda r, j: me.vertices[R[r][j]].co.copy()
    a, b = co('H4', MOUTH_J), co('H5', MOUTH_J)
    return {'F': Head(me, k), 'nostril': co('H6', NOSTRIL_J), 'mouth': [V((0, *((co('H7', MOUTH_J) + co('H7', N - MOUTH_J)) / 2)[1:])), co('H7', MOUTH_J), co('H6', MOUTH_J), co('H5b', MOUTH_J), b, a + (b - a) * .7]}


# Fur over the coat: clumps drawn out along the lie of the hair, one small step darker or paler than the zone they lie in. Dense
# on the back, shoulders, neck and hindquarters (FUR_MASS), sparse elsewhere. Smooth field -> clumps, never single texels.
FUR_MASS = [(.55, 1.15, .42, .36), (-.48, 1.14, .30, .34), (-.92, 1.42, .36, .34), (.05, 1.36, .75, .16)]   # y, z, ry, rz (horse)
NECK_LINE = (-.60, (-.74, .67))      # in front of this y the hair lies along the neck (direction y, z)


def fur_step(p, masses=FUR_MASS, neck=NECK_LINE, head=None, fine=1.0):
    """-1 (darker clump), 0 or 1 (paler clump)."""
    x, y, z = p
    if head: s, t = head; m = .72
    else:
        m = .60 + .40 * max(max(0, 1 - ((y - a) / b) ** 2 - ((z - c) / d) ** 2) ** .5 for a, c, b, d in masses)
        s, t = (y * neck[1][0] + z * neck[1][1], y * neck[1][1] - z * neck[1][0]) if y < neck[0] else (y, z + .12 * y)
    f = fine; q = V((x * 23 * f, s * 4.6 * f, t * 23 * f)); v = .72 * mnoise.noise(q) + .28 * mnoise.noise(q * 2.1 + V((7, 3, 1)))
    return -1 if v > .19 / m else 1 if v < -.23 / m else 0


def furred(c, step): return tuple(v * (1 + (.07 if step > 0 else .09) * step) for v in c)


DAPPLES = [(.62, 1.15), (.50, 1.03), (.45, 1.20), (.35, 1.09), (.58, .94), (.40, .93), (.22, 1.17), (.20, 1.01), (.08, 1.11),
           (.05, .95), (-.06, 1.18), (-.10, 1.03), (-.22, 1.13), (-.22, .95), (-.36, 1.06), (-.50, 1.18), (-.55, 1.02)]   # (y, z), placed by hand


def coat_painter(c):
    """A texel's zone comes from the anatomy (zone edges wander with the fur patch, so they end in tufts); its tone from
    form_value plus a little of the same patch, so shade gathers in the grooves and light on the muscles."""
    E = LM['eye']; NOSE = LM['nose']; CHIN = LM['chin']; FM = LM['marks']
    T = {k: tones(v) for k, v in c.items() if k in ('body', 'back', 'belly', 'hair', 'muzzle', 'hoof', 'pale', 'points', 'stripe', 'hair_root', 'head')}
    T['white'] = tones(WHITE); TH = tones(HORN); TE = tones(INNER_EAR); marks = c['marks']

    def white(p, n, r, w):
        x, y, z = p; ax = abs(x)
        if 'star' in marks and r == RID['head']:
            f = LM['face'][1]
            return ((y - (f.y - .03)) / .035) ** 2 + (x / .024) ** 2 + ((z - (f.z - .03)) / .05) ** 2 < 1 and n[1] < -.3
        if 'blaze' in marks and r in (RID['head'], RID['muzzle']):
            t = max(0, min(1, (LM['face'][0].z - z) / (LM['face'][0].z - NOSE.z)))
            return ax < .030 - .012 * ss(.25, .6, t) + .006 * ss(.8, 1, t) and t > .08 and (n[1] * -.78 + n[2] * .62) > .35
        if r in (RID['leg'], RID['hoof']):
            if 'sock_hl' in marks and x > 0 and y > 0 and z < .23 + .10 * w: return True
            if 'coronet_fr' in marks and x < 0 and y < 0 and z < .09 + .05 * w: return True
        return False

    def zone(p, n, r, w):
        """w: -.5 .. .5, the fur patch: how far this point's tuft reaches over a zone edge."""
        x, y, z = p; ax = abs(x)
        if white(p, n, r, w): return 'white'
        if r == RID['tail']: return 'pale' if 'pale' in T else 'hair'
        if r in (RID['head'], RID['muzzle']):
            if (V(p) - NOSE).length < .10 + .02 * (z < NOSE.z) + .03 * w or (V(p) - CHIN).length < .06: return 'muzzle'
            if 'pale' in T and (V((ax, y, z)) - E).length < .045 and ax > .04: return 'pale'   # dun: mealy eye ring
            return 'head' if 'head' in T else 'body'
        if r == RID['leg']:
            if 'points' in T and z < (c['hind'] if y > 0 else c['fore']) + .12 * w: return 'points'
            return 'belly' if side_of(n, x) < -.72 else 'body'
        if 'stripe' in T and ax < .028 and n[2] > .3 and y > -.62: return 'stripe'             # dorsal stripe
        if 'stripe' in T and abs(y + .50) < .022 and z > 1.27: return 'stripe'                 # shoulder cross
        if n[2] < -.45 + .25 * w: return 'belly'
        if n[2] > .62 + .3 * w: return 'back'
        return 'body'

    def paint(p, n, poly, seg):
        x, y, z = p; ax = abs(x); r = REG[poly.index]; fn = poly.normal
        if r == RID['hair']:                       # locks drawn along the hair
            t = patch(p, MANE_FUR if y < -.5 else TAIL_FUR)
            return house_light(pick(T['hair_root'] if ('hair_root' in T and y > .5 and z > 1.0 - .2 * (t - .5)) else T['hair'], .55 + .9 * (t - .5)), fn)
        if r == RID['hoof']:                       # horn: pale toe, dark coronet
            return house_light((TH if white(p, n, RID['leg'], 0) else T['hoof'])[0 if z > .052 else 3 if fn[1] < -.6 else 2], fn)
        w = patch(p, LEG_FUR if r == RID['leg'] else BODY_FUR) - .5
        if r == RID['ear']:
            if n[1] < -.25: return house_light(TE[1 if z > 1.90 else 2], fn)
            return house_light((T['points'] if c.get('ears') and z > 1.91 else T['body'])[2], fn)
        key = zone(p, n, r, w); v = form_value(p, n, r) - .02
        if key in ('back', 'belly', 'pale', 'white', 'stripe', 'muzzle'): v = .55 + .4 * (v - .55)      # marks and undersides stay flat
        if 'dapples' in marks and key == 'body' and r == RID['body']:
            d = min(math.hypot(y - a, z - b) for a, b in DAPPLES); v = .72 if d < .046 else min(v, .6)
        else: v += (.16 if r in (RID['head'], RID['muzzle']) else .24) * w
        col = pick(T[key], v); hd = r in (RID['head'], RID['muzzle'])
        if key not in ('white', 'stripe', 'points') and not (key == 'body' and 'dapples' in marks and v == .72):
            a, h = FM['F'].local(p) if hd else (0, 0)
            col = furred(col, fur_step(p, head=(a, h) if hd else None, fine=1.5 if hd else 1.25 if r == RID['leg'] else 1))
        if hd:      # nostrils, lips, mouth (the eyes are stamped from EYE_ART)
            q = V((ax, y, z)); a, h = FM['F'].local(p); na, nh = FM['F'].local(FM['nostril']); Tm = T[key]
            e = ((a - na) / .0105 + (h - nh) / .020) ** 2 + ((h - nh) / .0155) ** 2              # a comma, leaning back at the top
            if ax > .02 and e < 1: return LIP_DARK
            if ax > .02 and e < 4.6: col = mix(Tm[3], WHITE, .16) if a < na or h > nh else Tm[3]    # the paler wing round it
            m = line_dist(q, FM['mouth'])
            if m < .0050: return LIP_DARK
            if m < .018: col = Tm[1] if h < FM['F'].local(FM['mouth'][2])[1] - .004 else Tm[3]   # upper lip catches light, lower lip in its shade
        return house_light(col, fn)
    return paint


def side_of(n, x):
    return n[0] * math.copysign(1, x) if abs(x) > 1e-4 else 0


LIP_DARK = (38, 30, 27)
PROTECT = {EYE, LIP_DARK}   # tiny features the despeckle must not eat


def raster_clean(ob, res, paint, despeckle=2, eyes=None):
    """Like sheep_lib.raster, for painted pixel art: the normal handed to paint is interpolated from the vertex normals
    (tones follow the anatomy, not the quad grid), there is no ordered dither, and lone pixels are merged into the
    cluster around them (2 passes) before the gutters are bled and the brightness snapped to 32 levels."""
    import numpy as np
    me = ob.data; uvl = me.uv_layers.active.data
    img = np.zeros((res, res, 3)); filled = np.zeros((res, res), bool); keep = np.zeros((res, res), bool); pos = np.full((res, res, 3), 99.)
    co = [v.co.copy() for v in me.vertices]; vn = [v.normal.copy() for v in me.vertices]
    for poly in me.polygons:
        li = list(poly.loop_indices); vi = list(poly.vertices)
        for t in range(1, len(li) - 1):
            ids = (0, t, t + 1)
            uv = [uvl[li[i]].uv * res for i in ids]; P = [co[vi[i]] for i in ids]; Nn = [vn[vi[i]] for i in ids]
            (x0, y0), (x1, y1), (x2, y2) = uv
            den = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2)
            if abs(den) < 1e-9: continue
            e = -0.6 / max(1, abs(den) ** 0.5)
            for py in range(max(0, int(min(y0, y1, y2)) - 1), min(res, int(max(y0, y1, y2)) + 2)):
                for px in range(max(0, int(min(x0, x1, x2)) - 1), min(res, int(max(x0, x1, x2)) + 2)):
                    cx, cy = px + .5, py + .5
                    a = ((y1 - y2) * (cx - x2) + (x2 - x1) * (cy - y2)) / den
                    b = ((y2 - y0) * (cx - x2) + (x0 - x2) * (cy - y2)) / den
                    c = 1 - a - b
                    if a < e or b < e or c < e: continue
                    a, b, c = [min(1, max(0, q)) for q in (a, b, c)]; s = a + b + c
                    n = (Nn[0] * a + Nn[1] * b + Nn[2] * c).normalized()
                    col = paint((P[0] * a + P[1] * b + P[2] * c) / s, tuple(n), poly)
                    pos[py, px] = (P[0] * a + P[1] * b + P[2] * c) / s; img[py, px] = col; filled[py, px] = True; keep[py, px] = tuple(col) in PROTECT
    key = (img[..., 0].astype(np.int64) << 16) | (img[..., 1].astype(np.int64) << 8) | img[..., 2].astype(np.int64)
    for _ in range(despeckle):   # despeckle: a pixel with at most one like neighbour joins its neighbours' commonest colour
        out = key.copy()
        for y in range(1, res - 1):
            for x in range(1, res - 1):
                if not filled[y, x] or keep[y, x]: continue
                nb = [key[y + dy, x + dx] for dy in (-1, 0, 1) for dx in (-1, 0, 1) if (dy or dx) and filled[y + dy, x + dx]]
                if len(nb) < 6 or nb.count(key[y, x]) > 1: continue
                best = max(set(nb), key=nb.count)
                if nb.count(best) >= 3: out[y, x] = best
        key = out
    img = np.stack([(key >> 16) & 255, (key >> 8) & 255, key & 255], -1).astype(float)
    if eyes:   # (point on the left side, art, colours): stamped on the texel nearest the point, mirrored for the right side
        for sg in (1, -1):
            q = np.array([eyes[0].x * sg, eyes[0].y, eyes[0].z]); cy, cx = np.unravel_index(np.argmin(((pos - q) ** 2).sum(-1)), (res, res))
            for a, row in enumerate(eyes[1]):
                for b, ch in enumerate(row):
                    if ch != '.': img[cy + sg * (len(eyes[1]) // 2 - a), cx + b - len(row) // 2] = eyes[2][ch]
    for _ in range(4):
        nf = filled.copy(); ni = img.copy()
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            sh = np.roll(filled, (dy, dx), (0, 1)); si = np.roll(img, (dy, dx), (0, 1))
            m = sh & ~nf; ni[m] = si[m]; nf |= m
        img, filled = ni, nf
    img[~filled] = img[filled].mean(0) if filled.any() else 0
    g = np.maximum(img[..., 1:2], 1)                        # snap brightness (green) to 5 bits and keep the hue: snapping each
    return np.clip(img * (np.floor(g / 8) * 8 + 4) / g, 0, 255)   # channel alone turns neighbouring facets red and green


def eye_colours(coat):
    t = tones(coat); return dict(EYE_COL, d=t[0], l=t[3])


def paint_coats(ob, names=None):
    """UVs (once) and the four coat textures + materials Horse_<Coat>; slot 0 of ob shows the first."""
    global REG, LM
    me = ob.data
    if 'UVMap' not in me.uv_layers or not me.get('res'):
        me['res'], me['dens'] = L.unwrap(ob, lambda q: True)
    if not me.get('head_uv'): me['head_uv'] = head_uv(me, (4, 170), me['res'])
    res = me['res']; REG = [a.value for a in me.attributes['region'].data]; LM = landmarks(me); LM['marks'] = face_marks(me)
    names_ = L.seg_names(me); out = []
    for coat in (names or COATS):
        pf = coat_painter(COATS[coat])
        img = raster_clean(ob, res, lambda p, n, poly, pf=pf: tuple(int(v) for v in pf(p, n, poly, names_[poly.vertices[0]])),
                           eyes=(LM['eye'], EYE_ART, eye_colours(COATS[coat].get('head') or COATS[coat]['body'])))
        im = L.save_png('horse_' + coat.lower(), img, OUT + '\\horse_%s.png' % coat.lower())
        out.append(L.tex_mat('Horse_' + coat, im))
    if not me.materials: me.materials.append(out[0])
    return res, me['dens']


# ---------------------------------------------------------------- butchery (Camp/carcass_lib.py conventions)
CARCASS_POSE = {   # rig pose: spine straight, forelegs forward, hind legs back, neck and head in line, tail straight
    'Neck1': (58, 0, 0), 'Neck2': (-6, 0, 0), 'Head': (-48, 0, 0), 'Tail1': (-62, 0, 0), 'Tail2': (40, 0, 0), 'Tail3': (10, 0, 0),
    'Ear.L': (30, 0, 0), 'Ear.R': (30, 0, 0)}
for S in 'LR':
    CARCASS_POSE.update({'Shoulder.' + S: (-25, 0, 0), 'UpperArm.' + S: (-35, 0, 0), 'Forearm.' + S: (-25, 0, 0),
                         'Cannon.' + S: (-5, 0, 0), 'Thigh.' + S: (40, 0, 0), 'Shin.' + S: (35, 0, 0), 'HindCannon.' + S: (-5, 0, 0)})
HORSE_PARTS = {
    'HindLeg_L': ['Thigh.L', 'Shin.L', 'HindCannon.L', 'HindPastern.L', 'HindHoof.L'],
    'HindLeg_R': ['Thigh.R', 'Shin.R', 'HindCannon.R', 'HindPastern.R', 'HindHoof.R'],
    'Foreleg_L': ['Shoulder.L', 'UpperArm.L', 'Forearm.L', 'Cannon.L', 'Pastern.L', 'Hoof.L'],
    'Foreleg_R': ['Shoulder.R', 'UpperArm.R', 'Forearm.R', 'Cannon.R', 'Pastern.R', 'Hoof.R'],
    'Neck': ['Neck1', 'Neck2'],
    'Head': ['Head', 'Jaw', 'Ear.L', 'Ear.R'],
    'Loin': ['Root', 'Pelvis', 'Spine', 'Tail1', 'Tail2', 'Tail3'], 'Ribs': ['Chest'],
}
HORSE_MEMBRANE = {'Ear.L', 'Ear.R', 'Tail1', 'Tail2', 'Tail3'} | {b + '.' + S for S in 'LR' for b in ('Cannon', 'Pastern', 'Hoof', 'HindCannon', 'HindPastern', 'HindHoof')}
RIBS_Y = -.13   # loin | ribs cross-section (ring T5)


def bake_pose(name, coll='Carcasses', drop=True):
    """A static copy of Horse in the rig's current pose: same vertices, UVs, attributes, material and vertex groups."""
    src = bpy.data.objects['Horse']; dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(src.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    me.transform(src.matrix_world); me.name = name
    old = bpy.data.objects.get(name)
    if old: bpy.data.objects.remove(old)
    o = bpy.data.objects.new(name, me)
    c = bpy.data.collections.get(coll) or bpy.data.collections.new(coll)
    if c.name not in bpy.context.scene.collection.children: bpy.context.scene.collection.children.link(c)
    c.objects.link(o)
    for gr in src.vertex_groups: o.vertex_groups.new(name=gr.name)
    for v in src.data.vertices:
        for ge in v.groups: o.vertex_groups[ge.group].add([v.index], ge.weight, 'REPLACE')
    if drop:
        z = min(v.co.z for v in me.vertices); me.transform(__import__('mathutils').Matrix.Translation((0, 0, -z)))
    return o


def strip_hair(o):
    """Skinned: mane, forelock and tail hair come off with the hide."""
    bm = bmesh.new(); bm.from_mesh(o.data); rl = bm.faces.layers.int['region']
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f[rl] == RID['hair']], context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bm.to_mesh(o.data); bm.free()


PELT_RINGS = ['N2', 'N1', 'N0', 'T9', 'T8', 'T7', 'T6', 'T5', 'T4', 'T3', 'T2', 'T1', 'T0', 'TR']


def pelt(name='HorsePelt_PS1', shrink=.92, thick=.008):
    """The horse's own skin, opened along the belly and laid flat, fur up along +X (neck -> rump): every fur face keeps
    the live mesh's UVs, so each coat texture fits it. Leg openings are closed, four leg flaps hang off the edges.
    Flesh side and rim: items_mat HIDE tile (material slot 1)."""
    src = bpy.data.objects['Horse']; me = src.data; R = L.rings_of(me); uvl = me.uv_layers.active.data
    corner = {}
    for p in me.polygons:
        for vi, li in zip(p.vertices, p.loop_indices): corner[(frozenset(p.vertices), vi)] = uvl[li].uv.copy()
    def uv_of(vs, vi): return corner.get((frozenset(vs), vi))
    order = [(12 + k) % N for k in range(N + 1)]   # belly -> left side -> back -> right side -> belly
    pos = {}; x = 0; prev_top = None
    for rn in PELT_RINGS:
        P = [me.vertices[i].co for i in R[rn]]
        if prev_top is not None: x += (P[0] - prev_top).length
        prev_top = P[0]; arc = [0]
        for a, b in zip(order, order[1:]): arc.append(arc[-1] + (P[b] - P[a]).length)
        half = arc[-1] / 2
        for k, j in enumerate(order): pos[(rn, k)] = V((x * shrink, -(arc[k] - half) * shrink, thick / 2))
    o = bpy.data.objects.get(name)
    if o: bpy.data.objects.remove(o)
    pm = bpy.data.meshes.new(name); o = bpy.data.objects.new(name, pm)
    (bpy.data.collections.get('Carcasses') or bpy.context.scene.collection).objects.link(o)
    bm = bmesh.new(); uv = bm.loops.layers.uv.new('UVMap'); verts = {}
    def vert(key):
        if key not in verts: verts[key] = bm.verts.new(pos[key])
        return verts[key]
    holes = {FORE_BETWEEN: set(FORE_JS) | {N - j - 1 for j in FORE_JS}, HIND_BETWEEN: set(HIND_JS) | {N - j - 1 for j in HIND_JS}}
    fur = []
    for a, b in zip(PELT_RINGS, PELT_RINGS[1:]):
        hole = holes.get((b, a), holes.get((a, b), set()))
        for k in range(N):
            j0, j1 = order[k], order[k + 1]
            seg_i = j0 if (j0 + 1) % N == j1 else j1   # bridge face index between j and j+1
            ids = [R[a][j0], R[a][j1], R[b][j1], R[b][j0]]
            src_uv = [uv_of(ids, i) for i in ids]
            if seg_i in hole or any(u is None for u in src_uv):   # a leg opening: closed with the nearest fur face's colour
                for kk in range(k - 1, -N, -1):
                    nb = [R[a][order[kk]], R[a][order[kk + 1]], R[b][order[kk + 1]], R[b][order[kk]]]
                    if uv_of(nb, nb[0]) is not None: break
                c0 = sum((uv_of(nb, i) for i in nb), V((0, 0))) / 4; src_uv = [c0] * 4
            f = bm.faces.new([vert((a, k)), vert((a, k + 1)), vert((b, k + 1)), vert((b, k))])
            for l, u in zip(f.loops, src_uv): l[uv].uv = u
            fur.append(f)
    # leg flaps: a strip off the sheet edge at each leg opening, UV'd from that leg's upper outer face
    for (ra, rb), js, ring2 in ((FORE_BETWEEN, FORE_JS, 'F2'), (HIND_BETWEEN, HIND_JS, 'G2')):
        for side, S in ((1, 'L'), (-1, 'R')):
            ks = [k for k in range(N + 1) if order[k] in (js if side == 1 else [N - j - 1 for j in js])]
            ka, kb = min(ks), max(ks) + 1
            a = (verts[(ra, ka)].co + verts[(rb, ka)].co) / 2; b = (verts[(ra, kb)].co + verts[(rb, kb)].co) / 2
            edge = V((0, 1 if a.y > 0 else -1, 0)); length = .42 if ring2 == 'F2' else .48
            tip_a = a + edge * length + V(((a - b).x * .2, 0, 0)); tip_b = b + edge * length * .9
            r1 = R['%s.%s' % (ring2.replace('2', '1'), S)]; r2 = R['%s.%s' % (ring2, S)]
            ids = [r1[0], r1[1], r2[1], r2[0]]; src_uv = [uv_of(ids, i) for i in ids]
            f = bm.faces.new([bm.verts.new(p) for p in (a, b, tip_b, tip_a)])
            for l, u in zip(f.loops, src_uv): l[uv].uv = u
            fur.append(f)
    for f in fur: f.material_index = 0
    bm.normal_update()
    for f in fur:
        if f.normal.z < 0: f.normal_flip()
    # flesh side + rim
    ret = bmesh.ops.solidify(bm, geom=fur, thickness=thick)
    for f in bm.faces:
        if f not in fur: f.material_index = 1
    bm.to_mesh(pm); bm.free()
    pm.materials.append(src.data.materials[0]); pm.materials.append(bpy.data.materials['items_mat'])
    rnd = __import__('random').Random(3); uvd = pm.uv_layers.active.data
    for p in pm.polygons:
        if p.material_index == 1:
            pts = [pm.vertices[i].co for i in p.vertices]
            for li, q in zip(p.loop_indices, CL['planar'](CL['HIDE'], pts, p.normal if p.normal.length else V((0, 0, -1)), rnd)): uvd[li].uv = q
    for p in pm.polygons: p.use_smooth = False
    return o


CL = {}   # camp_lib + items_lib + carcass_lib namespace (load_butchery)


def load_butchery():
    """exec the camp / items / carcass helpers into CL, with the items atlas at the animals' 45 texels/m."""
    if CL: return CL
    for f in ('camp_lib.py', 'items_lib.py', 'carcass_lib.py'):
        exec(open(ROOT + r'\Camp\\' + f).read(), CL)
    CL['D'] = 45.0
    if 'items_tex' not in bpy.data.images:
        bpy.data.images.load(ROOT + r'\Camp\items_tex.png').name = 'items_tex'
    CL['mat'](); CL['PARTS']['Horse'] = HORSE_PARTS; CL['MEMBRANE'] |= HORSE_MEMBRANE
    return CL


def butcher():
    C = load_butchery(); rig = bpy.data.objects['Horse_Rig']
    pose(rig, CARCASS_POSE)
    whole = bake_pose('HorseWholeCarcass_PS1')
    skinned_src = bake_pose('Horse_cutsrc'); strip_hair(skinned_src)
    skinned_src.data.materials.clear()
    root, parts = C['split']('Horse', skinned_src, cut_y=RIBS_Y)
    bpy.data.objects.remove(skinned_src)
    pose(rig, {})
    hide = pelt()
    return whole, root, parts, hide


# ---------------------------------------------------------------- injury regions (human / sheep convention: R = (part + 1) * 40)
def part_of(seg):
    b, _, sd = seg.partition('.')
    if b in ('Head', 'Jaw', 'Ear'): return 'Head'
    if b in ('Shoulder', 'UpperArm', 'Forearm', 'Cannon', 'Pastern', 'Hoof'): return 'Foreleg' + sd
    if b in ('Thigh', 'Shin', 'HindCannon', 'HindPastern', 'HindHoof'): return 'HindLeg' + sd
    return 'Torso'   # Pelvis, Spine, Chest, Neck1/2, Tail: the map has six parts; the Neck hitbox is its own region in game


def injury_maps(ob):
    L.part_of = part_of
    res = ob.data['res']; path = OUT + r'\horse_regions_index.png'
    L.regions(ob, 0, res, path); L.injury_colors(ob)
    return path


# ---------------------------------------------------------------- export (modeling only: Modeling/Horse, Unity untouched)
def _export(objs, path, armature=False):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.hide_set(False); o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    kw = dict(filepath=path, use_selection=True, apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE',
              use_mesh_modifiers=not armature, path_mode='STRIP', bake_anim=False)
    if armature:
        kw.update(object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False, use_armature_deform_only=True,
                  armature_nodetype='NULL', colors_type='NONE')   # PS1 Lit multiplies by vertex colour: none on the rig
    else:
        kw.update(object_types={'MESH', 'EMPTY'})
    bpy.ops.export_scene.fbx(**kw); print('EXPORTED', path)


def export_all():
    rig = bpy.data.objects['Horse_Rig']; pose(rig, {}); rig.location = (0, 0, 0)
    for n in SOCKETS: rig.data.bones[n].use_deform = True   # unweighted, but kept by the deform-only export
    try:
        _export([rig, bpy.data.objects['Horse']], OUT + r'\Horse_Rigged.fbx', armature=True)
    finally:
        for n in SOCKETS: rig.data.bones[n].use_deform = False
    w = bpy.data.objects['HorseWholeCarcass_PS1']; loc = w.location.copy(); w.location = (0, 0, 0)
    _export([w], OUT + r'\HorseWholeCarcass_PS1.fbx'); w.location = loc
    root = bpy.data.objects['HorseSkinned']; locs = [(c, c.location.copy()) for c in root.children] + [(root, root.location.copy())]
    for o, _ in locs: o.location = (0, 0, 0)
    _export([root] + list(root.children), OUT + r'\HorseSkinned_PS1.fbx')
    for o, l in locs: o.location = l
    p = bpy.data.objects['HorsePelt_PS1']; loc = p.location.copy(); p.location = (0, 0, 0)
    _export([p], OUT + r'\HorsePelt_PS1.fbx'); p.location = loc
