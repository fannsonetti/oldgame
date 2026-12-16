"""PRIMAL white-tailed deer, stag (buck) and doe. exec() inside the live Blender (Blender MCP); defines shape data and
helpers only, each modeling step is called on its own (see Modeling/Deer/IMPLEMENTATION_NOTES.md).
Same construction language as the horse (horse_lib: 24-vert body / neck / head rings, 8-vert limbs lofted out of the
torso, flat shaded, point-filtered zones-and-tufts coat at 45 texels/m). Blender axes: front = -Y, left = +X, up = +Z, metres.
Real size: stag .98 m at the withers, doe .86 m.

Stag and doe share one ring layout, so one rig / cut / hide recipe fits both. Each base mesh carries the per-vertex int
'seg' (its deform bone), per-face int 'region' (RID) and mesh['rings'], like the sheep and the horse.
Antlers are never part of the body: the stag has two bony pedicles, and Antler_L / Antler_R sit on them, origin at the
burr (the cut face), main beam up +Z, so the same mesh works on the head and as a held / dropped crafting item.
"""
import bpy, bmesh, math, sys
from mathutils import Vector as V, Matrix
sys.path.insert(0, r'D:\Vibecoded\OldGame\Modeling\scripts')
import importlib, horse_lib as H; importlib.reload(H)
L = H.L; ss = L.ss

ROOT = r'D:\Vibecoded\OldGame\Modeling'
OUT = ROOT + r'\Deer'
N = 24
RID = {'body': 0, 'head': 1, 'leg': 2, 'hoof': 3, 'ear': 4, 'tail': 5, 'pedicle': 6, 'muzzle': 7, 'antler': 8}
SEG = [s for s in H.SEG if s != 'Tail3']
L.SEG = SEG; L.RID = RID

# ---------------------------------------------------------------- shape data: the stag (name, top (y, z), bottom (y, z), half width, seg)
BODY = [
    ('TR', (.600, .880), (.612, .760), .058, 'Pelvis'),
    ('T0', (.565, .938), (.588, .690), .112, 'Pelvis'),
    ('T1', (.475, .978), (.508, .615), .154, 'Pelvis'),
    ('T2', (.340, .990), (.350, .610), .166, 'Pelvis'),
    ('T3', (.200, .968), (.200, .608), .146, 'Spine'),
    ('T4', (.050, .952), (.050, .570), .160, 'Spine'),
    ('T5', (-.100, .952), (-.100, .532), .172, 'Chest'),
    ('T6', (-.240, .970), (-.250, .516), .168, 'Chest'),
    ('T7', (-.350, .985), (-.385, .540), .150, 'Chest'),
    ('T8', (-.430, .985), (-.505, .600), .130, 'Chest'),
    ('T9', (-.488, 1.000), (-.598, .680), .112, 'Chest'),
    ('N0', (-.540, 1.045), (-.668, .790), .094, 'Neck1'),
    ('N1', (-.595, 1.120), (-.715, .910), .080, 'Neck1'),
    ('N2', (-.645, 1.205), (-.745, 1.020), .069, 'Neck2'),
    ('N3', (-.695, 1.285), (-.755, 1.115), .060, 'Neck2'),
    ('H0', (-.755, 1.330), (-.785, 1.145), .058, 'Head'),
    ('H1', (-.820, 1.330), (-.832, 1.138), .066, 'Head'),
    ('H2', (-.882, 1.300), (-.880, 1.126), .059, 'Head'),
    ('H3', (-.942, 1.248), (-.935, 1.116), .043, 'Head'),
    ('H4', (-.998, 1.206), (-.985, 1.107), .034, 'Head'),
    ('H5', (-1.048, 1.174), (-1.030, 1.097), .032, 'Head'),
    ('H6', (-1.082, 1.146), (-1.066, 1.093), .025, 'Head'),
]
CAP_REAR, CAP_NOSE = (0, .628, .825), (0, -1.093, 1.118)
LOWX = {'T1': .10, 'T2': .13, 'T3': .04, 'T7': .06, 'T8': .10, 'T9': .05}
FORE_JS = HIND_JS = (8, 9, 10); FORE_BETWEEN, HIND_BETWEEN = ('T7', 'T8'), ('T1', 'T2')
FORE = [
    ('Fa', (.084, -.428, .545), (0, 0, -1), .046, .062, 'Forearm'),
    ('F1', (.083, -.430, .510), (0, 0, -1), .039, .053, 'Forearm', [((0, 1, 0), .012)]),   # elbow behind
    ('F2', (.081, -.429, .430), (0, 0, -1), .030, .040, 'Forearm'),
    ('F3', (.080, -.427, .350), (0, 0, -1), .021, .027, 'Forearm'),
    ('F4', (.080, -.430, .308), (0, 0, -1), .024, .030, 'Cannon', [((0, -1, 0), .005)]),    # knee
    ('F5', (.080, -.427, .266), (0, 0, -1), .0175, .024, 'Cannon'),
    ('F6', (.080, -.425, .172), (0, 0, -1), .0155, .021, 'Cannon'),
    ('F7', (.080, -.423, .106), (0, 0, -1), .020, .025, 'Pastern', [((0, 1, 0), .010)]),    # fetlock + dewclaws behind
    ('F8', (.080, -.436, .073), (0, -.5, -.86), .017, .019, 'Pastern'),
    ('F9', (.080, -.447, .048), (0, -.25, -.97), .021, .024, 'Hoof'),                        # coronet
    ('F10', (.080, -.459, .005), (0, 0, -1), .024, .036, 'Hoof'),
]
HIND = [
    ('Ga', (.088, .428, .565), (0, .3, -1), .050, .082, 'Shin'),
    ('G1', (.086, .441, .530), (0, .25, -1), .042, .069, 'Shin', [((0, -1, 0), .006)]),
    ('G2', (.083, .466, .450), (0, .15, -1), .030, .048, 'Shin'),
    ('G3', (.080, .492, .380), (0, 0, -1), .021, .035, 'HindCannon', [((0, 1, 0), .018)]),   # point of hock
    ('G4', (.080, .485, .326), (0, -.1, -1), .019, .029, 'HindCannon'),
    ('G5', (.080, .474, .210), (0, -.05, -1), .0165, .023, 'HindCannon'),
    ('G6', (.080, .469, .114), (0, 0, -1), .021, .027, 'HindPastern', [((0, 1, 0), .010)]),
    ('G7', (.080, .455, .076), (0, -.5, -.86), .017, .019, 'HindPastern'),
    ('G8', (.080, .443, .050), (0, -.25, -.97), .021, .024, 'HindHoof'),
    ('G9', (.080, .431, .005), (0, 0, -1), .024, .035, 'HindHoof'),
]
TAIL = [('TL0', (0, .572, .905), .034, .022, 'Tail1', 'tail'), ('TL1', (0, .632, .880), .046, .022, 'Tail1', 'tail'),
        ('TL2', (0, .668, .790), .044, .018, 'Tail2', 'tail')]      # the long, broad white-tail flag, carried down
TAIL_TIP = (0, .672, .660)
DOE_SCALE = .875
# narrow, tapered muzzle (horse_lib.refine_muzzle: ring (top a, h), (bottom a, h), half width in the head frame)
MUZZLE = dict(rings={'H5': ((.227, .040), (.243, -.041), .030), 'H5b': ((.250, .036), (.263, -.036), .0275),
                     'H6': ((.273, .030), (.281, -.030), .0245), 'H7': ((.290, .017), (.289, -.022), .0175)},
              tip=(.2955, -.001), boxy=.85, pit=.0045, flare=.002, groove=.0025, lip_back=.007, lip_in=.84, brow=.003)
SEXES = ('Stag', 'Doe')


def shape(sex):
    """(BODY, FORE, HIND, scale) for a sex. The doe is the same animal at .875, with a slimmer neck and finer head."""
    if sex == 'Stag': return BODY, FORE, HIND, 1.0
    k = DOE_SCALE; body = []
    thin = {'T7': .02, 'T8': .04, 'T9': .07, 'N0': .10, 'N1': .12, 'N2': .10, 'N3': .06}   # bottom pulled toward the top line
    wide = {'T6': .97, 'T7': .95, 'T8': .92, 'T9': .88, 'N0': .82, 'N1': .80, 'N2': .83, 'N3': .90, 'H0': .95, 'H1': .95, 'H2': .95}
    for name, t, b, w, seg in BODY:
        a = thin.get(name, 0); b = (b[0] + (t[0] - b[0]) * a, b[1] + (t[1] - b[1]) * a)
        body.append((name, (t[0] * k, t[1] * k), (b[0] * k, b[1] * k), w * k * wide.get(name, 1), seg))
    leg = lambda S: [(s[0], tuple(c * k for c in s[1]), s[2], s[3] * k * .94, s[4] * k * .94, s[5]) +
                     tuple([[(d, a * k) for d, a in bm] for bm in s[6:]]) for s in S]
    return body, leg(FORE), leg(HIND), k


# ---------------------------------------------------------------- modeling steps
def build_body(sex):
    """Step 1: torso, neck, head and the four legs, one closed skin. Rings stay named for the later steps."""
    body, fore, hind, k = shape(sex); name = sex + '_Base'
    B = L.Build(name, N=N, fresh=True); B.R = {}
    for nme, top, bot, w, seg in body:
        B.R[nme] = [B.vert(p, seg) for p in H.ring_tb(top, bot, w, lowx=LOWX.get(nme, 0))]
    names = [b[0] for b in body]; js = set(FORE_JS) | {N - j - 1 for j in FORE_JS}
    for a, b in zip(names, names[1:]):
        reg = 'muzzle' if b in ('H5', 'H6') else 'head' if b[0] == 'H' and b != 'H0' else 'body'
        B.bridge(a, b, reg, skip=js if (a, b) in (FORE_BETWEEN, HIND_BETWEEN) else ())
    B.cap('TR', V(CAP_REAR) * k, 'body', 'Pelvis'); B.cap('H6', V(CAP_NOSE) * k, 'muzzle', 'Head')
    for side in 'LR':
        for (ra, rb), jj, specs, root, hoof in ((FORE_BETWEEN, FORE_JS, fore, 'F0.', 'Hoof'), (HIND_BETWEEN, HIND_JS, hind, 'G0.', 'HindHoof')):
            base = B.quadloop(ra, rb, list(jj if side == 'L' else [N - j - 1 for j in reversed(jj)])); B.R[root + side] = base
            sp = []
            for s in specs:
                s = s if side == 'L' else H.mirror(s)
                sp.append((V(s[1]), s[2], s[3], s[4], 'hoof' if s[0] in ('F10', 'G9') else 'leg', s[5] + '.' + side, s[6] if len(s) > 6 else ()))
            rings = B.loft(base, sp, centre=V((0, sp[0][0].y, .69 * k)), names=[s[0] + '.' + side for s in specs])
            tip = V(specs[-1][1]); B.cap(rings[-1], (tip.x if side == 'L' else -tip.x, tip.y, 0), 'hoof', hoof + '.' + side)
    ob = B.done(); refine(sex); return ob


def refine(sex):
    """The sculpted muzzle and brow, in place (vertex order kept, two rings appended)."""
    H.refine_muzzle(bpy.data.objects[sex + '_Base'].data, MUZZLE, shape(sex)[3], 1 if sex == 'Stag' else .95)


def add_tail_ears(sex):
    """Step 2: broad hanging tail; very large leaf-shaped ears, cupped forward, held up and out beside the antlers."""
    k = shape(sex)[3]; B = L.Build(sex + '_Base')
    sc = lambda p: tuple(c * k for c in p)
    H.tube(B, [(n, sc(c), a * k, b * k, s, r) for n, c, a, b, s, r in TAIL], V(TAIL_TIP) * k, n=6)
    a, b = B.R['H0'], B.R['H1']
    for s, S in ((1, 'L'), (-1, 'R')):
        j = 4 if s > 0 else N - 4
        base = (a[j].co * .55 + b[j].co * .45); d = V((s * .80, .22, .62)).normalized()
        fwd = V((s * .25, -1, .05)); u = (fwd - d * fwd.dot(d)).normalized(); w = d.cross(u); rings = []
        for t, ru, rv in ((-.012, .018, .020), (.055, .022, .046), (.120, .018, .048), (.175, .009, .026)):
            c = base + d * t * k; ring = []
            for i in range(6):
                q = 2 * math.pi * i / 6; cu = math.cos(q)
                if i == 0 and t > 0: cu = -.45       # the open, cupped front
                ring.append(B.vert(c + u * ru * k * cu + w * rv * k * math.sin(q), 'Ear.' + S))
            if rings: B.bridge(rings[-1], ring, 'ear')
            rings.append(ring)
        B.cap(rings[-1], base + d * .212 * k, 'ear', 'Ear.' + S)
        cv = B.vert(base - d * .025 * k, 'Ear.' + S); r = rings[0]
        for i in range(6): B.face([r[(i + 1) % 6], r[i], cv], 'ear')
        B.R['E0.' + S] = rings[0]
    return B.done()


# ---------------------------------------------------------------- antlers (left; origin at the burr, beam up +Z, +X out, +Y back)
PEDICLE = ((.030, -.800, 1.298), (.038, -.792, 1.348), .017)      # base (in the skull), seat, radius
BEAM = [((0, 0, 0), .022), ((.004, .003, .014), .016), ((.036, .030, .046), .0155), ((.088, .048, .096), .0145), ((.150, .030, .132), .0135),
        ((.190, -.030, .160), .0125), ((.194, -.100, .184), .0105)]      # out and a little back, then sweeping forward
BEAM_TIP = (.168, -.172, .214)
TINES = [   # white-tail: single upright tines off one beam. First point inside the beam, then out along the tine; radii
    ('Brow', [(.018, .016, .030), (.022, .002, .072), (.020, -.010, .112)], (.012, .009)),
    ('G2', [(.112, .042, .112), (.126, .040, .172), (.128, .030, .222), (.122, .018, .270)], (.013, .011, .008)),
    ('G3', [(.184, -.012, .150), (.198, -.016, .200), (.197, -.026, .236), (.190, -.036, .268)], (.012, .010, .007)),
]


ANTLER_RES = 32


def build_antler(S):
    """Step 4: one antler as its own closed object. Antler_R is the mirror image (real mesh, no negative scale)."""
    s = 1 if S == 'L' else -1; name = 'Antler_' + S
    old = bpy.data.objects.get(name)
    if old: bpy.data.objects.remove(old)
    me = bpy.data.meshes.new(name); ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    bm = bmesh.new(); tl = bm.faces.layers.int.new('tine')     # 0 beam, 1.. the tines in TINES order
    uvl = bm.loops.layers.uv.new('UVMap'); px = L.DENS / ANTLER_RES

    def face(vs, uvs, tid):
        f = bm.faces.new(vs); f[tl] = tid
        for l, u in zip(f.loops, uvs): l[uvl].uv = u

    def tube(pts, rad, tip, n, tid, knob=0):
        """UVs: each tube is one straight strip (around = u, along = v) at the project density, so colour bands run clean round it."""
        rad = [r * 1.12 for r in rad]; P = [V(p) for p in pts]; prev = None; hint = V((0, 1, 0)); x0 = (5 + 7.5 * tid) / ANTLER_RES; y0 = 8 / ANTLER_RES
        for k, (p, r) in enumerate(zip(P, rad)):
            nxt = P[k + 1] if k + 1 < len(P) else V(tip)
            t = ((nxt - p).normalized() + ((p - P[k - 1]).normalized() if k else V())).normalized()
            if knob and k == 0: t = V((0, 0, 1))                # flat cut face on the pedicle
            u = (hint - t * hint.dot(t)).normalized(); hint = u; w = t.cross(u)
            if k: y0 += (p - P[k - 1]).length * px
            ring = [bm.verts.new(p + (u * math.cos(2 * math.pi * i / n) + w * math.sin(2 * math.pi * i / n)) *
                                 r * (1 + knob * (-1) ** (i + k))) for i in range(n)]
            ruv = [(x0 + (i / n - .5) * 2 * math.pi * r * px, y0) for i in range(n + 1)]
            if prev:
                for i in range(n): face([prev[i], prev[(i + 1) % n], ring[(i + 1) % n], ring[i]], [puv[i], puv[i + 1], ruv[i + 1], ruv[i]], tid)
            else:                                               # the cut face: its own little disc under the strip
                face(ring[::-1], [(x0 + r * px * math.cos(2 * math.pi * i / n), 3 / ANTLER_RES + r * px * math.sin(2 * math.pi * i / n)) for i in range(n)][::-1], tid)
            prev, puv = ring, ruv
        tv = bm.verts.new(V(tip)); y0 += (V(tip) - P[-1]).length * px
        for i in range(n): face([prev[i], prev[(i + 1) % n], tv], [puv[i], puv[i + 1], (x0, y0)], tid)
    tube([b[0] for b in BEAM], [b[1] for b in BEAM], BEAM_TIP, 8, 0, knob=.06)
    for i, (_, pts, rad) in enumerate(TINES): tube(pts[:-1], rad, pts[-1], 6, i + 1)
    if s < 0: bmesh.ops.scale(bm, vec=(-1, 1, 1), verts=bm.verts[:]); bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(me); bm.free()
    for p in me.polygons: p.use_smooth = False
    return ob


def antler_matrix(S):
    """Where an antler sits on the stag (Head space = world at rest): burr on the pedicle, leaning with it."""
    s = 1 if S == 'L' else -1; seat = V(PEDICLE[1]); seat.x *= s
    return Matrix.Translation(seat)


def add_pedicles():
    """Step 3 (stag): the two bone stumps the antlers sit on; what shows after the antlers are taken."""
    B = L.Build('Stag_Base'); a, b, r = PEDICLE
    for s, S in ((1, 'L'), (-1, 'R')):
        rings = []
        for p, rr in ((V(a), r * 1.15), (V(b) + V((0, 0, .002)), r)):
            rings.append([B.vert((s * (p.x + rr * math.cos(t)), p.y + rr * math.sin(t), p.z), 'Head') for t in (2 * math.pi * i / 8 for i in range(8))])
        B.bridge(rings[0], rings[1], 'pedicle'); B.face(rings[1], 'pedicle'); B.face(rings[0][::-1], 'pedicle')
        B.R['P1.' + S] = rings[1]
    return B.done()


# ---------------------------------------------------------------- paint: zones and tufts, as the wolf / rabbit (horse_lib.patch / tones / pick / house_light)
COATS = {
    'Stag': dict(body=(140, 102, 71), back=(108, 79, 57), leg=(145, 109, 78)),
    'Doe': dict(body=(152, 113, 80), back=(121, 90, 65), leg=(155, 119, 87)),
}
WHITE, NOSE, HOOF = (206, 194, 170), (76, 66, 61), (54, 46, 40)
EAR_IN, _, EYE_RING, BONE = (184, 158, 134), (28, 22, 20), (178, 152, 120), (186, 170, 138)
ANTLER, ANTLER_ROOT, ANTLER_TIP = (150, 122, 88), (112, 86, 60), (206, 190, 156)
DOMES = [(.42, .80, .17, .16, .17), (-.36, .78, .12, .18, .11), (-.08, .76, .20, .13, .08)]   # haunch, shoulder, barrel (y, z, ry, rz, gain)
FUR_MASS = [(.40, .84, .28, .24), (-.34, .84, .22, .24), (-.64, 1.06, .22, .26), (.03, .97, .52, .11)]   # horse_lib.fur_step: hindquarters, shoulder, neck, back
NECK_LINE = (-.50, (-.47, .88))
EYE_ART = ["..ddd.", ".kkkk.", "kjphjk", ".kppk.", "..ll.."]     # almond, dark: large pupil, a thin brown iris at the corners
GROOVES = [((-.25, .92), (-.32, .62), .030, .13), ((.17, .82), (.24, .63), .028, .12)]        # behind the shoulder, flank fold


def body_painter(sex, me):
    """Zones first (dark back, warm body, white underside, throat, rump fringe and face marks), then four close tones by the
    form. The fur patch only frays zone edges into tufts and lets the tones drift in broad clusters."""
    k = shape(sex)[3]; R = L.rings_of(me); co = lambda r, j: me.vertices[R[r][j]].co / k
    REG = [a.value for a in me.attributes['region'].data]
    E = co('H1', 5) * .5 + co('H2', 5) * .5; E.x = abs(E.x); FM = H.face_marks(me, k); nost = FM['F'].local(FM['nostril']); lip = FM['F'].local(FM['mouth'][2])[1]
    T = {n: H.tones(c) for n, c in COATS[sex].items()}
    T.update(white=H.tones(WHITE), nose=H.tones(NOSE), hoof=H.tones(HOOF), ear_in=H.tones(EAR_IN), ring=H.tones(EYE_RING), bone=H.tones(BONE))

    def zone(p, n, r, w):
        x, y, z = p; ax = abs(x); side = H.side_of(n, x)
        if r == RID['tail']: return 'back' if n[1] + n[2] > .35 and ax < .030 else 'white'       # brown above, white fringe and underside
        if r in (RID['head'], RID['muzzle']):
            a, h = FM['F'].local(p * k)
            if a > .262 - .25 * max(0, h - .012) and h > -.011: return 'nose'                         # the leather pad, down to the lip
            if a > .236 or (y < -.80 and z < 1.166 + (y + .832) * .20): return 'white'   # muzzle band, chin, jaw
            if ((y - E.y) / .038) ** 2 + ((z - E.z) / .030) ** 2 < 1 and ax > .035: return 'ring'   # pale eye ring
            return 'back' if n[2] > 0 and ax < .024 and y > -1.03 else 'body'                                 # darker crown and nose bridge
        if r == RID['leg']: return 'white' if side < -.45 and z > .33 + .10 * w else 'leg'
        if y > .50 and ax < .075 + .06 * w and z < .90: return 'white'                           # rump, behind the tail
        if y < -.60 and z > 1.02 + .06 * w and n[2] < -.10 + .3 * w: return 'white'              # throat patch
        if n[2] < -.38 + .25 * w and y > -.50: return 'white'
        if n[2] > .60 - .14 * ss(-.42, -.60, y) + .3 * w: return 'back'
        return 'body'

    def paint(p, n, poly):
        p = V(p) / k; x, y, z = p; ax = abs(x); r = REG[poly.index]; fn = poly.normal; side = H.side_of(n, x)
        if r == RID['hoof'] or (r == RID['leg'] and z < .036):
            return H.house_light((30, 25, 22) if abs(ax - .080) < .011 and fn[1] < -.3 else T['hoof'][3 if fn[1] < -.5 else 2], fn)   # the cleft
        if r == RID['pedicle']: return H.house_light(T['bone'][2] if n[2] > .8 else T['back'][1], fn)
        w = H.patch(p * k, H.LEG_FUR if r == RID['leg'] else H.BODY_FUR, seed=3) - .5
        if r == RID['ear']:
            if n[1] < -.25: return H.house_light(T['ear_in'][1 if (V((ax, y, z)) - E).length < .10 else 2], fn)
            return H.house_light(T['back' if ax > .205 else 'body'][2], fn)
        key = zone(p, n, r, w); v = .54 + .13 * n[2] + .04 * side
        if r == RID['body']:
            for cy, cz, ry, rz, g in DOMES:
                d = math.hypot((y - cy) / ry, (z - cz) / rz)
                if d < 1: v += g * (1 - d * d) * max(0, .3 + .7 * side)
            for a, b, wd, g in GROOVES: v -= g * ss(wd, 0, H._seg2(p, a, b)) * (ax > .04)
            v -= .18 * ss(-.1, -.6, n[2])
        if r == RID['leg']: v -= .12 * max(0, n[1]) * ss(.45, .30, z)                            # tendon backs in shade
        if key not in ('body', 'leg') or r in (RID['head'], RID['muzzle']): v = .55 + .35 * (v - .55)                                 # marks stay flat
        hd = r in (RID['head'], RID['muzzle'])
        col = H.pick(T[key], v + (0 if r in (RID['head'], RID['muzzle']) else .20) * w)
        a, h = FM['F'].local(p * k) if hd else (0, 0)
        if key not in ('white', 'ring', 'nose'):
            col = H.furred(col, H.fur_step(p, FUR_MASS, NECK_LINE, head=(a, h) if hd else None, fine=1.9 if hd else 1.1))
        if hd:      # nostrils, pad highlight, mouth (the eyes are stamped from EYE_ART)
            e = ((a - nost[0]) / .0058 + (h - nost[1]) / .014) ** 2 + ((h - nost[1]) / .0072) ** 2
            if ax > .008 and e < 1: return H.LIP_DARK
            if key == 'nose': col = T['nose'][3 if h > .012 or (ax > .008 and e < 4) else 1 if h < -.002 else 2]
            m = H.line_dist(V((ax, y, z)) * k, FM['mouth'])
            if m < (.0043 if key == 'nose' else .0060): return H.LIP_DARK
            if m < .014 and h < lip: col = T['white'][1]
        return H.house_light(col, fn)
    return paint


def paint_body(sex):
    ob = bpy.data.objects[sex + '_Base']; me = ob.data
    if not me.get('res'): me['res'], me['dens'] = L.unwrap(ob, lambda q: True, px_margin=2.5)
    if not me.get('head_uv'):                               # twice the canvas, same density and layout; the head gets its own islands beside it
        for l in me.uv_layers.active.data: l.uv = l.uv * (me['res'] / 256)
        me['res'] = 256; me['head_uv'] = H.head_uv(me, (132, 6), 256, shape(sex)[3])
    R = L.rings_of(me); co = lambda r: me.vertices[R[r][5]].co; E = (co('H1') + co('H2')) / 2; E.x = abs(E.x)
    img = H.raster_clean(ob, me['res'], body_painter(sex, me), eyes=(E, EYE_ART, H.eye_colours(COATS[sex]['body'])))
    im = L.save_png('deer_' + sex.lower(), img, OUT + '\\deer_%s.png' % sex.lower())
    me.materials.clear(); me.materials.append(L.tex_mat('Deer_' + sex, im)); return me['res'], me['dens']


def antler_paint(p, n, poly):
    """Three clean zones: dark burr and base, warm beam (one shade darker underneath), worn ivory tips."""
    ob = bpy.data.objects['Antler_L']; tid = ob.data.attributes['tine'].data[poly.index].value; fn = poly.normal
    if p[2] < .002 and n[2] < -.5: return H.tones(BONE)[2]
    tip = V(TINES[tid - 1][1][-1] if tid else BEAM_TIP); d = (V(p) - tip).length
    if d < .045: return H.house_light(ANTLER_TIP, fn)
    T = H.tones(ANTLER_ROOT if p[2] < .040 else ANTLER)
    return H.house_light(T[3 if d < .075 else 1 if fn[2] < -.3 else 2], fn)


def paint_antlers():
    """One small texture shared by both: they are built with the same UVs."""
    l, r = bpy.data.objects['Antler_L'], bpy.data.objects['Antler_R']; me = l.data
    a2, a3 = L.uv_area(me, me.polygons); me['res'] = ANTLER_RES; me['dens'] = round(math.sqrt(a2 / a3) * ANTLER_RES, 2)
    im = L.save_png('deer_antler', H.raster_clean(l, me['res'], antler_paint, despeckle=0), OUT + r'\deer_antler.png')
    m = L.tex_mat('Deer_Antler', im)
    for o in (l, r): o.data.materials.clear(); o.data.materials.append(m)
    return me['res'], me['dens']


# ---------------------------------------------------------------- separation (animation, damage, butchery): one segment map, read from 'seg'
CUTS = {n: [b for b in bones if b in SEG or b == 'Root'] for n, bones in H.HORSE_PARTS.items()}   # 8 cuts, same names as the horse


def cut_of(seg):
    return next(c for c, b in CUTS.items() if seg in b)


UPPER = {'Foreleg': (((.13, -.30, .90), (.13, -.44, .70), .085), ((.13, -.44, .70), (.105, -.425, .57), .088)),   # scapula, humerus: lines just under the skin
         'HindLeg': (((.125, .44, .83), (.13, .34, .64), .125),)}                                            # femur
CUT = list(CUTS)


def tag_cuts(sex):
    """Per-face int 'cut' (index into CUT): which piece of the animal each face belongs to. Limbs take the shoulder and the
    haunch with them (skin within reach of the buried upper-limb bones), the trunk splits at the last rib (ring T5)."""
    ob = bpy.data.objects[sex + '_Base']; me = ob.data; k = shape(sex)[3]; names = L.seg_names(me); ids = []
    rib = sum(me.vertices[i].co.y for i in L.rings_of(me)['T5']) / N
    for p in me.polygons:
        segs = [cut_of(names[i]) for i in p.vertices]; c = max(sorted(set(segs)), key=segs.count)
        limb = [s for s in segs if 'leg' in s.lower()]
        if limb: c = limb[0]
        elif c in ('Ribs', 'Loin'):
            q = p.center / k; c = 'Ribs' if p.center.y < rib else 'Loin'
            if abs(q.x) > .058:
                S = 'L' if q.x > 0 else 'R'; q = V((abs(q.x), q.y, q.z))
                for part, bones in UPPER.items():
                    if any(H.seg_dist(q, V(a), V(b)) < r for a, b, r in bones): c = part + '_' + S
        ids.append(CUT.index(c))
    a = me.attributes.get('cut') or me.attributes.new('cut', 'INT', 'FACE')
    a.data.foreach_set('value', ids); return {n: ids.count(i) for i, n in enumerate(CUT)}


def damage_maps(sex):
    """Injury regions from the cuts (R = (part + 1) * 40, as the sheep and the horse): index texture + face-corner colour."""
    import numpy as np
    ob = bpy.data.objects[sex + '_Base']; me = ob.data
    part = lambda c: (L.PART.get(c.replace('_', ''), 0 if c == 'Head' else 1) + 1) * 40
    val = [part(CUT[a.value]) for a in me.attributes['cut'].data]
    img = L.raster(ob, lambda q: True, me['res'], lambda p, n, poly: (val[poly.index], 0, 0))
    img[..., 0] = np.clip(np.round(img[..., 0] / 40) * 40, 0, 240); img[..., 1:] = 0
    L.save_png('deer_%s_regions_index' % sex.lower(), img, OUT + '\\deer_%s_regions_index.png' % sex.lower())
    ca = me.color_attributes.get('injury_region') or me.color_attributes.new('injury_region', 'BYTE_COLOR', 'CORNER')
    for p in me.polygons:
        for li in p.loop_indices: ca.data[li].color_srgb = (val[p.index] / 255, 0, 0, 1)
    return sorted(set(val))


# ---------------------------------------------------------------- rig (Stage 2): the horse's builder, run on the deer's data
PIVOT = {   # stag metres, left side; every other joint is the centre of its ring. C7 sits low in the chest so the muzzle reaches the ground
    'C7': (0, -.555, .800), 'jaw': ((0, -.865, 1.185), (0, -1.065, 1.100)), 'scapula': (.090, -.280, .905), 'shoulder': (.115, -.480, .715),
    'elbow': (.100, -.410, .575), 'hip': (.105, .440, .830), 'stifle': (.108, .345, .610)}
JAW = {'H3': .35, 'H4': .8, 'H5': 1., 'H5b': 1., 'H6': 1., 'H7': 1.}      # share of the jaw bone below the mouth line


def joints(base):
    sex = base.name.split('_')[0]; k = shape(sex)[3]; me = base.data; R = L.rings_of(me); names = L.seg_names(me)
    co = lambda r: sum((me.vertices[i].co for i in R[r]), V()) / len(R[r]); P = lambda n, s=1: V((PIVOT[n][0] * s, *PIVOT[n][1:])) * k
    J = {'Root': (V(), V((0, -.17, 0)) * k), 'Pelvis': (co('T3'), co('T0')), 'Spine': (co('T3'), co('T5')), 'Chest': (co('T5'), co('T9')),
         'Neck1': (P('C7'), co('N2')), 'Neck2': (co('N2'), co('H0')), 'Head': (co('H0'), V(CAP_NOSE) * k), 'Jaw': tuple(V(p) * k for p in PIVOT['jaw']),
         'Tail1': (co('TL0'), co('TL2')), 'Tail2': (co('TL2'), V(TAIL_TIP) * k)}
    for s, S in ((1, 'L'), (-1, 'R')):
        f = lambda n: co('F%d.%s' % (n, S)); g = lambda n: co('G%d.%s' % (n, S)); e = co('E0.' + S)
        J['Ear.' + S] = (e, max((v.co for v in me.vertices if names[v.index] == 'Ear.' + S), key=lambda p: (p - e).length).copy())
        J['Shoulder.' + S] = (P('scapula', s), P('shoulder', s)); J['UpperArm.' + S] = (P('shoulder', s), P('elbow', s))
        J['Forearm.' + S] = (P('elbow', s), f(4)); J['Cannon.' + S] = (f(4), f(7)); J['Pastern.' + S] = (f(7), f(9))
        J['Hoof.' + S] = (f(9), V((f(10).x, f(10).y - .036 * k, 0)))
        J['Thigh.' + S] = (P('hip', s), P('stifle', s)); J['Shin.' + S] = (P('stifle', s), g(3)); J['HindCannon.' + S] = (g(3), g(6))
        J['HindPastern.' + S] = (g(6), g(8)); J['HindHoof.' + S] = (g(8), V((g(9).x, g(9).y - .035 * k, 0)))
        if sex == 'Stag': J['Antler.' + S] = (V((s * PEDICLE[1][0], *PEDICLE[1][1:])), V((s * PEDICLE[1][0], PEDICLE[1][1], PEDICLE[1][2] + .08)))
    return J


def engine(sex):
    """A private copy of horse_lib that works on this deer: its object names and shape data swapped for the deer's."""
    import types
    E = types.ModuleType('deer_engine'); E.__file__ = H.__file__; src = open(H.__file__, encoding='utf-8').read()
    for a, b in (("'Horse'", "'%s'" % sex), ("'Horse_Rig'", "'%s_Rig'" % sex), (".42 if ring2 == 'F2' else .48", ".25 if ring2 == 'F2' else .28")):   # leg flaps of the hide
        assert a in src, a; src = src.replace(a, b)
    exec(compile(src, H.__file__, 'exec'), E.__dict__)
    L.SEG = SEG; L.RID = RID; k = shape(sex)[3]
    E.SEG = SEG; E.TAIL = TAIL; E.ORDER = [b[0] for b in BODY]; E.LEG_CHAINS = [['F0'] + [f[0] for f in FORE], ['G0'] + [h[0] for h in HIND]]
    E.PARENT = {b: p for b, p in E.PARENT.items() if b != 'Tail3'}; E.CONNECT = E.CONNECT - {'Tail3'}; E.JOINTS = [j for j in E.JOINTS if j[1] != 'Tail3']
    E.SLIDE = {b: (m, near * .7 * k, far * .7 * k) for b, (m, near, far) in E.SLIDE.items()}; E.joints = joints
    E.SOCKETS = {'Antler.' + S: ('Head', 0, 0) for S in 'LR'} if sex == 'Stag' else {}; E.HORSE_PARTS = CUTS
    return E


def build_rig(sex):
    """<Sex>_Base (hidden reference) -> <Sex>, skinned to <Sex>_Rig: the horse's bone names without Tail3, plus Antler.L/R sockets."""
    E = engine(sex)
    base = bpy.data.objects[sex + '_Base']; old = bpy.data.objects.get(sex)
    if old: bpy.data.objects.remove(old)
    me = base.data.copy(); me.name = sex; ob = bpy.data.objects.new(sex, me); bpy.context.scene.collection.objects.link(ob)
    base.hide_render = True; base.hide_set(True); rig, J = E.build_rig([ob], sex); R = L.rings_of(me)
    for r, share in JAW.items():                             # the lower jaw: everything under the mouth line
        for j in range(H.MOUTH_J + 1, N - H.MOUTH_J):
            m = min(j, N - j); w = share * (.6 if m == H.MOUTH_J + 1 else 1)
            ob.vertex_groups['Jaw'].add([R[r][j]], w, 'REPLACE'); ob.vertex_groups['Head'].add([R[r][j]], 1 - w, 'REPLACE')
    for S in 'LR' if sex == 'Stag' else '':
        a = bpy.data.objects['Antler_' + S]; a.parent = rig; a.parent_type = 'BONE'; a.parent_bone = 'Antler.' + S; a.matrix_parent_inverse.identity()
        bpy.context.view_layer.update(); a.matrix_world = antler_matrix(S)
    return ob, rig


# ---------------------------------------------------------------- butchery (Stage 2): the horse's pose, splitter and hide, on the deer
def islands(me):
    bm = bmesh.new(); bm.from_mesh(me); todo = set(bm.verts); n = 0
    while todo:
        n += 1; stack = [todo.pop()]
        while stack:
            for e in stack.pop().link_edges:
                for o in e.verts:
                    if o in todo: todo.remove(o); stack.append(o)
    open_ = sum(not e.is_manifold for e in bm.edges); bm.free(); return n, open_


def butcher(sex):
    """Whole carcass (the stag's antlers are child objects, so they can be taken), 8 capped cuts + the Hang marker, hide."""
    E = engine(sex); C = E.load_butchery(); rig = bpy.data.objects[sex + '_Rig']; rig.location = (0, 0, 0)
    for n in [o.name for o in bpy.data.objects if o.name.startswith((sex + 'Whole', sex + 'Skinned', sex + 'Pelt', sex + 'Carcass'))]: bpy.data.objects.remove(bpy.data.objects[n])
    for t in rig.animation_data.nla_tracks if rig.animation_data else (): t.mute = True
    E.pose(rig, {b: a for b, a in E.CARCASS_POSE.items() if b in rig.pose.bones})
    whole = E.bake_pose(sex + 'WholeCarcass_PS1', drop=False); cut = E.bake_pose(sex + '_cutsrc', drop=False)
    down = Matrix.Translation((0, 0, -min(v.co.z for v in whole.data.vertices))); whole.data.transform(down); cut.data.transform(down)
    for S in 'LR' if sex == 'Stag' else '':
        a = bpy.data.objects['Antler_' + S]; c = bpy.data.objects.new('StagCarcass_Antler_' + S, a.data); whole.users_collection[0].objects.link(c)
        c.parent = whole; c.matrix_basis = down @ a.matrix_world
    bm = bmesh.new(); bm.from_mesh(cut.data); rl = bm.faces.layers.int['region']      # shells of their own: ears and tail go with the hide, the pedicles with the antlers
    bmesh.ops.delete(bm, geom=list({v for f in bm.faces if f[rl] in (RID['ear'], RID['tail'], RID['pedicle']) for v in f.verts}), context='VERTS')
    bm.to_mesh(cut.data); bm.free(); cut.data.materials.clear()
    rib = sum(whole.data.vertices[i].co.y for i in L.rings_of(bpy.data.objects[sex + '_Base'].data)['T5']) / N
    root, parts = C['split'](sex, cut, cut_y=rib); bpy.data.objects.remove(cut); E.pose(rig, {})
    pts = []                                                # hocks: where the carcass is tied
    for v in whole.data.vertices:
        g = {whole.vertex_groups[x.group].name.split('.')[0]: x.weight for x in v.groups}
        if min(g.get('Shin', 0), g.get('HindCannon', 0)) > .3: pts.append(v.co)
    hang = bpy.data.objects.new(sex + 'Skinned_Hang', None); root.users_collection[0].objects.link(hang); hang.parent = root
    hang.location = (0, sum(p.y for p in pts) / len(pts), sum(p.z for p in pts) / len(pts)); hide = E.pelt(sex + 'Pelt_PS1')
    for o in [whole, hide] + [c for c in root.children if c.type == 'MESH']:
        print('PART', o.name, 'tris', sum(len(p.vertices) - 2 for p in o.data.polygons), 'size', [round(x, 2) for x in o.dimensions], 'islands, open edges', islands(o.data))
    print('HANG', tuple(round(x, 3) for x in hang.location), len(pts)); return E, whole, root, hide


def export_butchery(sex, made):
    """Call with everything at the origin (as butcher() leaves it)."""
    E, whole, root, hide = made
    E._export([whole] + list(whole.children), OUT + r'\%sWholeCarcass_PS1.fbx' % sex)
    E._export([root] + list(root.children), OUT + r'\%sSkinned_PS1.fbx' % sex); E._export([hide], OUT + r'\%sPelt_PS1.fbx' % sex)
    for S in 'LR' if sex == 'Stag' else '':
        a = bpy.data.objects['Antler_' + S]; c = bpy.data.objects.new('Antler_%s_PS1' % S, a.data); bpy.context.scene.collection.objects.link(c)
        E._export([c], OUT + r'\Antler_%s_PS1.fbx' % S); bpy.data.objects.remove(c)


def check(ob):
    """Topology, separation and density. Every segment must be one connected patch of skin that has a damage region and a cut."""
    me = ob.data; bm = bmesh.new(); bm.from_mesh(me); out = {}
    out['tris'] = sum(len(p.vertices) - 2 for p in me.polygons); out['nonmanifold'] = sum(not e.is_manifold for e in bm.edges)
    out['volume'] = round(bm.calc_volume(signed=True), 4); bm.free()
    out['size'] = tuple(round(v, 3) for v in ob.dimensions); out['dens'] = me.get('dens'); out['res'] = me.get('res')
    if 'seg' in me.attributes:
        names = L.seg_names(me); used = set(names)
        assert set(SEG) - used == {'Jaw'} | {b + '.' + s for s in 'LR' for b in ('Shoulder', 'UpperArm', 'Thigh')}   # taken from head / trunk skin when rigging, as on the horse
        for s in used: cut_of(s); H.part_of(s)
        ids = [a.value for a in me.attributes['cut'].data]; c = {n: ids.count(i) for i, n in enumerate(CUT)}; assert all(c.values()) and c['HindLeg_L'] == c['HindLeg_R'] and c['Foreleg_L'] == c['Foreleg_R'], c
        out['cuts'] = c
    return out
