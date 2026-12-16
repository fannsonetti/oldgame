"""Wild horse clips (30 fps, in place), key poses as data, baked to FK keys on Horse_Rig. Headless:

  blender -b Modeling/Horse_PS1.blend --python Modeling/scripts/horse_anims.py -- [--save] [--export] [--sheet DIR f=.. v=..] [clips]

Axes: front -Y, up +Z, +X the horse's left. Body rotations are (pitch, yaw, roll) degrees in the parent's frame:
pitch + drops the nose / swings a hanging part back, yaw + turns the nose left, roll + tips the back to the left.

Legs are solved here, in the leg's own plane, then baked: no constraint and no runtime layer takes part.
  Planted: the TOE is the contact. From it up: hoof (heel lift about the toe), pastern (fetlock sinks under load), then the
  foreleg swings scapula + humerus over a forearm / cannon strut that is straight unless the knee is asked to flex; the hind
  leg opens and closes stifle and hock together (the horse's reciprocal apparatus) until it spans hip to fetlock.
  Swing: joint angles run from the toe-off pose to the touch-down pose, plus a flexion bump.

References (rules, section 0): Muybridge's horse plates (walk: lateral sequence LH LF RH RF; gallop: transverse, LH RH LF RF,
one suspension with the legs gathered); published equine gait figures (walk stride 1.6 m, duty ~0.6; 10 m/s gallop stride
~4.7 m, ~2.1 strides/s, duty ~0.21). Horses lie down forehand first and, unlike cattle and sheep, rise forehand first:
both forelegs out in front, then the hindquarters heave up.

Timing for the game: Hit 18 frames; Death 40, the ragdoll takes over at frame 12 (AnimalSpecies.body.ragdollAfter = .4).
"""
import bpy, math, os, sys
from mathutils import Vector as V, Matrix, Quaternion, Euler

FPS = 30
ROOT = r'D:\Vibecoded\OldGame\Modeling'
ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
BODY = ['Pelvis', 'Spine', 'Chest', 'Neck1', 'Neck2', 'Head', 'Jaw', 'Ear.L', 'Ear.R', 'Tail1', 'Tail2', 'Tail3']
FORE = ['Shoulder', 'UpperArm', 'Forearm', 'Cannon', 'Pastern', 'Hoof']
HIND = ['Thigh', 'Shin', 'HindCannon', 'HindPastern', 'HindHoof']
LEGS = {'FL': (FORE, '.L', 'Chest'), 'FR': (FORE, '.R', 'Chest'), 'HL': (HIND, '.L', 'Pelvis'), 'HR': (HIND, '.R', 'Pelvis')}

smooth = lambda u: u * u * (3 - 2 * u)
ramp = lambda u, a, b: smooth(max(0., min(1., (u - a) / (b - a))))
wave = lambda u, at=0., k=1: math.cos(2 * math.pi * k * (u - at))
blip = lambda u, at, w: max(0., 1 - ((u - at) / w) ** 2) ** 2        # one smooth bump, w either side
cyc = lambda u, at, w: blip((u - at + .5) % 1 - .5, 0, w)            # the same, round a cycle
RX = lambda d: Quaternion((1, 0, 0), math.radians(d))
RY = lambda d: Quaternion((0, 1, 0), math.radians(d))
def rot2(v, d):
    c, s = math.cos(math.radians(d)), math.sin(math.radians(d)); return V((v.x * c - v.y * s, v.x * s + v.y * c))
ang2 = lambda v: math.degrees(math.atan2(v.x, -v.y))                 # degrees a hanging limb is swung back

# ---------------------------------------------------------------- leg solver
class Leg:
    def __init__(self, key, bones):
        names, side, self.parent = LEGS[key]; self.fore = key[0] == 'F'
        self.bones = [n + side for n in names]
        p = [bones[b].head_local for b in self.bones] + [bones[self.bones[-1]].tail_local]
        self.toe = p[-1].copy(); self.dx = p[-1].x - p[0].x; self.err = 0; self.swing = False
        self.seg = [V((b.y - a.y, b.z - a.z)) for a, b in zip(p, p[1:])]

    def solve(self, S, toe, heel=0, pastern=0, bend=0, scap=0):
        """Toe planted at `toe`, limb hung from S: [tilt about Y, absolute angle of every leg bone]. bend: knee flexion."""
        d = toe - S; r = math.hypot(d.x, d.z); z = -math.sqrt(max(1e-6, r * r - self.dx ** 2)); s = self.seg
        phi = math.degrees(math.atan2(d.x, d.z) - math.atan2(self.dx, z)); phi = (phi + 180) % 360 - 180
        F = V((d.y, z)) - rot2(s[-1], heel) - rot2(s[-2], pastern)
        if self.fore:
            strut = s[2] + rot2(s[3], bend); a, b = s[1].length, strut.length; full = a + b
            # near full reach the scapula swings further (it slides on the ribs) so the elbow never snaps straight
            reach = lambda x: (F - rot2(s[0], x)).length
            D = reach(scap); soft, top = .955 * full, .985 * full
            if D > soft:
                want = soft + (top - soft) * (1 - math.exp(-(D - soft) / (top - soft))); way = -1 if reach(scap - 1) < D else 1
                for _ in range(52):
                    if reach(scap) <= want: break
                    scap += way * .5
                lo, hi = scap - way * .5, scap
                for _ in range(20):
                    m = (lo + hi) / 2
                    if reach(m) > want: lo = m
                    else: hi = m
                scap = hi
            d = F - rot2(s[0], scap); D = d.length
            self.err = max(0, D - (a + b) * .9995); D = min(D, (a + b) * .9995)
            hum = ang2(d) + math.degrees(math.acos(max(-1, min(1, (a * a + D * D - b * b) / (2 * a * D)))))   # elbow behind the line
            low = ang2(d.normalized() * D - rot2(V((0, -a)), hum)) - ang2(strut)
            return [phi, scap, hum - ang2(s[1]), low, low + bend, pastern, heel]
        span = lambda t: s[0] + rot2(s[1], t) + s[2]                  # thigh and cannon stay parallel as the leg folds
        D = F.length; lo, hi = -60., 110.; self.err = max(0, D - span(lo).length)
        for _ in range(40):
            m = (lo + hi) / 2
            if span(m).length > D: lo = m
            else: hi = m
        a = ang2(F) - ang2(span(lo))
        return [phi, a, a + lo, a, pastern, heel]

# ---------------------------------------------------------------- poses
# body: bone -> (pitch, yaw, roll), 'pel': offset (m). legs: (plant, dx, dy, dz, heel, pastern, bend, scapula) + FK angles in the
# body's frame: (splay, then every leg bone). plant 1: toe at rest + d, solved; 0: the FK angles.
NFK = {'FL': 7, 'FR': 7, 'HL': 6, 'HR': 6}
STAND = {b: (0., 0., 0.) for b in BODY}; STAND['pel'] = (0., 0., 0.)
STAND.update({k: (1.,) + (0.,) * (7 + NFK[k]) for k in LEGS})

def pose(base=STAND, **kw):
    p = dict(base)
    for k, v in kw.items():
        k = k.replace('_', '.'); p[k] = v if isinstance(v, tuple) else (v, 0., 0.)
        assert len(p[k]) == len(base[k]), k
    return p
def add(p, **kw):
    q = dict(p)
    for k, v in kw.items():
        k = k.replace('_', '.'); v = v if isinstance(v, tuple) else (v, 0, 0)
        q[k] = tuple(a + b for a, b in zip(q[k], tuple(v) + (0,) * (len(q[k]) - len(v))))
    return q
def mix(a, b, t): return {k: tuple(x + (y - x) * t for x, y in zip(a[k], b[k])) for k in a}
def foot(leg, dx=0, dy=0, dz=0, heel=0, pastern=0, bend=0, scap=0):
    return (1., dx, dy, dz, heel, pastern, bend, scap) + (0.,) * NFK[leg]
def fold(leg, *a):
    assert len(a) == NFK[leg]; return (0.,) * 8 + tuple(float(x) for x in a)

def hermite(keys, f, n, loop):
    """Clamped cubic per channel through (frame, pose): no overshoot; periodic when loop."""
    ks = [(keys[-2][0] - n, keys[-2][1])] + list(keys) + [(keys[1][0] + n, keys[1][1])] if loop else keys
    i = max(j for j in range(len(ks) - 1) if ks[j][0] <= f)
    (f0, a), (f1, b) = ks[i], ks[i + 1]; h = f1 - f0; t = (f - f0) / h
    def slope(j, k, c):
        if j <= 0 or j >= len(ks) - 1: return 0.
        d0 = (ks[j][1][k][c] - ks[j - 1][1][k][c]) / (ks[j][0] - ks[j - 1][0])
        d1 = (ks[j + 1][1][k][c] - ks[j][1][k][c]) / (ks[j + 1][0] - ks[j][0])
        return 0. if d0 * d1 <= 0 else 2 * d0 * d1 / (d0 + d1)
    return {k: tuple((2*t**3 - 3*t*t + 1) * a[k][c] + (t**3 - 2*t*t + t) * h * slope(i, k, c) + (-2*t**3 + 3*t*t) * b[k][c]
                     + (t**3 - t*t) * h * slope(i + 1, k, c) for c in range(len(a[k]))) for k in a}

# ---------------------------------------------------------------- gaits
# legs: touchdown phase, duty, centre of the stance (m, - is ahead of the resting toe), swing flexion (knee, or stifle + hock).
# heel: lift at toe-off. sink: pastern flattening at mid stance. scap: scapula swing either way. lift: fetlock curl in the swing.
WALK = dict(n=32, speed=1.5, heel=42, sink=10, scap=8, lift=16, legs={
    'HL': (0., .5625, -.10, 24), 'FL': (.25, .5625, -.11, 66), 'HR': (.5, .5625, -.10, 24), 'FR': (.75, .5625, -.11, 66)})
RUN = dict(n=14, speed=10., heel=56, sink=24, scap=12, lift=34, legs={
    'HL': (0., 3/14, -.13, 26), 'HR': (2/14, 3/14, -.13, 26), 'FL': (5/14, 3/14, -.10, 96), 'FR': (8/14, 3/14, -.10, 96)})
WALK_INJ = dict(n=32, speed=.9, heel=30, sink=8, scap=6, lift=14, legs={           # right fore favoured: short, light stance
    'HL': (0., .66, -.07, 28), 'FL': (.25, .70, -.09, 62), 'HR': (.5, .66, -.07, 28), 'FR': (.80, .44, -.11, 66)})
RUN_INJ = dict(n=18, speed=4., heel=40, sink=14, scap=9, lift=24, legs={           # a short canter, head bobbing
    'HL': (0., 6/18, -.10, 24), 'HR': (4/18, 6/18, -.10, 24), 'FL': (5/18, 6/18, -.10, 84), 'FR': (10/18, 4/18, -.10, 88)})

def walk_body(u):
    # "a hind leg lands and the croup rolls up over it, the withers rise over the fore a quarter later; the neck, carried
    #  low and easy, nods down as each fore lands; hips and shoulders yaw against each other"
    hind, fore = wave(u, .30, 2), wave(u, .55, 2); side, fs = wave(u, .30), wave(u, .55)
    return pose(pel=(.014 * side, 0, -.040 + .009 * hind), Pelvis=(.9 * hind - .9 * fore, -2.5 * wave(u, 0), -2.2 * side),
                Spine=(0, 1.5 * wave(u, 0), 1.4 * side), Chest=(0, 1.2 * wave(u, .02), .8 * side - 1.2 * fs),
                Neck1=(15 + 2.6 * wave(u, .31, 2), 1.2 * wave(u, .5), 0), Neck2=(4 + 1.2 * wave(u, .34, 2), 0, 0),
                Head=(-9 - 2.2 * wave(u, .33, 2), -.8 * wave(u, .5), 0), Ear_L=3 * wave(u, .35, 2), Ear_R=-3 * wave(u, .35, 2),
                Tail1=(4 + 1.5 * wave(u, .4, 2), 0, 4 * wave(u, .45)), Tail2=(2, 0, 5 * wave(u, .55)), Tail3=(0, 0, 5 * wave(u, .65)))

def run_body(u):
    # "hinds reach under a rounded back and land one after the other with the forehand up, drive and open the back; the fores
    #  take the weight in turn, the croup rises and the neck swings down; the last fore vaults it into a gathered float"
    g = wave(u, 0); load = wave(u, .60); hang = wave(u, .86)
    return pose(pel=(0, .02 * wave(u, .35), -.105 + .030 * hang), Pelvis=(-4.5 * wave(u, .12) - 4 * g, 0, 1.5 * wave(u, .1)),
                Spine=(5 * g, 0, 0), Chest=(1.5 * g + load, 0, -1.5 * wave(u, .5)), Neck1=(22 + 6 * load, 0, 0), Neck2=(6 + 2 * load, 0, 0),
                Head=(-17 - 5 * load, 0, 0), Ear_L=-14, Ear_R=-14,
                Tail1=(34 - 6 * hang, 0, 2 * wave(u, .2)), Tail2=(16 - 6 * wave(u, .05), 0, 3 * wave(u, .35)), Tail3=(8 - 7 * wave(u, .2), 0, 3 * wave(u, .5)))

def walk_inj_body(u):
    # "the head is thrown up as the sore right fore takes weight and drops onto the sound left; short, careful steps"
    sore, sound = cyc(u, .95, .30), cyc(u, .45, .34); hind = wave(u, .33, 2); side = wave(u, .33)
    return pose(pel=(.014 * side + .006, 0, -.034 + .007 * hind - .012 * sound + .008 * sore), Pelvis=(.6 * hind, -1.8 * wave(u, 0), -1.8 * side),
                Spine=(0, wave(u, 0), side), Chest=(1.6 * sound - 1.6 * sore, .8 * wave(u, 0), 1.5 * sound - .8 * sore),
                Neck1=(20 + 9 * sound - 9 * sore, 0, 0), Neck2=(5 + 2 * sound - 2 * sore, 0, 0), Head=(-9 - 5 * sound + 4 * sore, 0, 0), Ear_L=-12, Ear_R=-12,
                Tail1=(2, 0, 3 * wave(u, .45)), Tail2=(0, 0, 4 * wave(u, .55)), Tail3=(0, 0, 4 * wave(u, .65)))

def run_inj_body(u):
    # "the same favour at a canter: head up over the short right fore, down over the left"
    sore, sound = cyc(u, .67, .28), cyc(u, .44, .30); g = wave(u, .02)
    return pose(pel=(.006, 0, -.066 + .018 * wave(u, .88)), Pelvis=(-3.2 * wave(u, .15) - 2 * g, 0, 1.5 * wave(u, .15)), Spine=(3 * g, 0, 0),
                Chest=(1.2 * sound, 0, 1.2 * sound - sore), Neck1=(18 + 8 * sound - 8 * sore, 0, 0), Neck2=5, Head=(-12 - 5 * sound + 5 * sore, 0, 0),
                Ear_L=-16, Ear_R=-16, Tail1=18 - 3 * wave(u, .9), Tail2=8 - 4 * wave(u, .05), Tail3=4 - 4 * wave(u, .2))

def gait(g, body):
    T = g['n'] / FPS
    def stance(rig, k, p):
        """Leg k at p (0 touchdown .. 1 toe-off) of its stance: the toe travels back at exactly the ground speed."""
        touch, duty, centre, _ = g['legs'][k]; leg = rig.legs[k]; travel = g['speed'] * T * duty
        rig.body(body((touch + p * duty) % 1)); over = ramp(p, .55, 1.)
        past = g['heel'] * .6 * over - (g['sink'] * math.sin(math.pi * max(0, p) / .85) if p < .85 else 0)
        return leg.solve(rig.head(leg.bones[0]), leg.toe + V((0, centre - travel / 2 + travel * p, 0)), g['heel'] * over, past, 16 * over, g['scap'] * (2 * p - 1))
    def sample(rig, f):
        u = f / g['n']; out = {}; err = 0
        for k, (touch, duty, _, flex) in g['legs'].items():
            p = ((u - touch + 1e-9) % 1.) / duty; rig.legs[k].swing = p > 1 + 1e-6
            if p <= 1 + 1e-6: out[k] = stance(rig, k, p); err = max(err, rig.legs[k].err); continue
            s = (p * duty - duty) / (1 - duty); e = .02; w = (1 - duty) / duty * .45 / e
            a0, b0, a1, b1 = (stance(rig, k, x) for x in (1 - e, 1, 0, e))
            h = []
            for c in range(len(b0)):                         # the ends keep the stance's speed, as far as that does not overshoot
                d = a1[c] - b0[c]; lo, hi = min(-14, 2.5 * d), max(14, 2.5 * d); m0, m1 = (max(lo, min(hi, x * w)) for x in (b0[c] - a0[c], b1[c] - a1[c]))
                h.append((2*s**3 - 3*s*s + 1) * b0[c] + (s**3 - 2*s*s + s) * m0 + (-2*s**3 + 3*s*s) * a1[c] + (s**3 - s*s) * m1)
            early, late = flex * math.sin(math.pi * s ** (1. if k[0] == 'F' else .8)) ** 1.5, math.sin(math.pi * s ** .62) ** 1.5; cur = g['lift'] * late
            # fore: the elbow lifts the forearm, the knee folds the cannon back, the fetlock curls. hind: stifle and hock fold together
            for c, x in (((2, -.10 * early), (3, -.42 * early), (4, .58 * early), (5, .58 * early + cur), (6, .58 * early + 1.6 * cur)) if k[0] == 'F' else
                         ((1, -.5 * early), (2, .5 * early), (3, -.4 * early), (4, .4 * flex * late + cur), (5, .4 * flex * late + 1.5 * cur))): h[c] += x
            out[k] = h
        return body(u), out, err
    return sample

# ---------------------------------------------------------------- standing
def breathe(p, a): return add(p, Spine=(-.5 * a, 0, 0), Chest=(.5 * a, 0, 0), pel=(0, 0, .003 * a))

def idle(f):        # 5 s. "square on all four, two slow breaths, the neck eases left and back, one ear turns, a fly-swish of the tail"
    u = f / 150; look = math.sin(2 * math.pi * u); sw = blip(u, .62, .13); swish = lambda at: math.sin(6 * math.pi * (u - at)) * sw
    return add(breathe(STAND, math.sin(4 * math.pi * u)), pel=(.008 * look, 0, -.004 + .004 * wave(u)), Pelvis=(0, 0, -.8 * look), Chest=(0, 0, .5 * look),
               Neck1=(5 + 2 * wave(u, .35), 4 * look, 0), Neck2=(2, 3 * look, 0), Head=(-3 - 1.5 * wave(u, .4), 3 * look, 1.5 * look),
               Ear_L=(0, 14 * blip(u, .3, .08), 0), Ear_R=(0, -16 * blip(u, .78, .07), 0),
               Tail1=(2, 0, 9 * swish(.49)), Tail2=(0, 0, 14 * swish(.51)), Tail3=(0, 0, 16 * swish(.53)))

# "left fore a step ahead, forehand low, neck hanging from the withers, muzzle in the grass"
GRAZE = pose(pel=(0, -.015, -.035), Pelvis=1.5, Spine=1.5, Chest=5, Neck1=69, Neck2=8, Head=-24, Ear_L=-4, Ear_R=-4, Tail1=3, FL=foot('FL', dy=-.26, scap=-9))
def graze_keys():   # bites are short tugs back and sideways, chewing with the jaw, muzzle kept low; head up once to look; step back square
    bite = lambda s=0: add(GRAZE, Neck1=(1.5, 2 * s, 0), Head=(5, 2 * s, 0), Jaw=10)
    tug = lambda s: add(GRAZE, Neck1=(-2, 4 * s, 0), Head=(-5, 5 * s, 5 * s), Jaw=1)
    chew = lambda s, j: add(GRAZE, Neck1=(-5, 5 * s, 0), Head=(1, 2 * s, 0), Jaw=j)
    s = idle(0); step = pose(GRAZE, Neck1=46, Neck2=7, Head=-12, Chest=4)
    lean = pose(s, pel=(-.018, -.005, -.018), Neck1=24, Neck2=5, Head=-8, Chest=2, FL=foot('FL', dy=-.13, dz=.07, heel=22, pastern=26, bend=30, scap=-4))
    back = pose(lean, Neck1=22, Neck2=4, Head=-7, FL=foot('FL', dy=-.13, dz=.06, heel=14, pastern=18, bend=26, scap=-4))
    up = add(GRAZE, Neck1=-40, Neck2=-3, Head=8, Chest=-3, Ear_L=(0, 10, 0), Ear_R=(0, -10, 0))
    return [(0, s), (13, lean), (24, step), (38, bite()), (44, tug(1)), (51, bite(.6)), (57, tug(-1)), (64, chew(1, 8)), (70, chew(1, 1)), (76, chew(1, 8)), (82, chew(.6, 1)),
            (90, bite(-.5)), (96, tug(1)), (104, bite(-1)), (110, tug(-1)), (118, chew(-1, 8)), (124, chew(-1, 1)), (130, chew(-.8, 8)), (136, chew(-.5, 1)),
            (154, up), (160, add(up, Jaw=7)), (166, add(up, Jaw=1)), (172, add(up, Jaw=7)), (180, up), (196, bite()), (202, tug(1)), (210, chew(.5, 6)), (222, step), (234, back), (246, s)]

# "stock still, weight forward on braced forelegs, neck high and arched, ears pricked at the danger, tail a little up"
ALERT = pose(pel=(0, -.012, .002), Pelvis=-.8, Chest=-2, Neck1=-13, Neck2=-3, Head=15, Ear_L=9, Ear_R=9, Tail1=9, Tail2=4)
def alert(f):
    u = f / 90; s = math.sin(2 * math.pi * u)
    return add(breathe(ALERT, .7 * math.sin(4 * math.pi * u)), Neck1=(0, 1.5 * s, 0), Head=(.8 * wave(u, .2), 2 * s, 0), Ear_L=(0, 12 * blip(u, .55, .1), 0), Tail2=1.5 * s)

def hit_keys():     # "the back hunches, weight rocks onto the hinds, head jerks up and away, right fore snatched up; it stamps down and steadies"
    s = idle(0)
    flinch = pose(pel=(.02, .045, -.05), Pelvis=(-5, 0, -3), Spine=5, Chest=(-2, 3, 0), Neck1=(-12, 7, 0), Neck2=(-4, 4, 0), Head=(14, 5, 5), Ear_L=-22, Ear_R=-22,
                  Tail1=-9, Tail2=-5, FR=foot('FR', dy=-.04, dz=.10, heel=30, pastern=34, bend=52, scap=-3))
    return [(0, s), (4, flinch), (10, pose(mix(flinch, s, .6), pel=(.004, .012, -.035), Neck1=8, Neck2=3, Head=-2, FR=foot('FR'))), (18, s)]

# ---------------------------------------------------------------- down
# sternal rest: chest and belly on the ground, rolled a little onto the right haunch; forelegs folded, cannons back under the
# forearms; hind legs flexed, hocks out; neck up
REST = pose(pel=(0, 0, -.655), Pelvis=(-1, 0, -9), Spine=(0, 0, 3), Chest=(0, 0, 4), Neck1=8, Neck2=2, Head=-4, Tail1=38, Tail2=26, Tail3=14,
            FL=fold('FL', 5, -14, -32, -74, 78, 92, 105), FR=fold('FR', 5, -14, -32, -74, 78, 92, 105),
            HL=fold('HL', 6, -35, 14, -70, -42, -28), HR=fold('HR', -6, -35, 14, -70, -42, -28))
def rest(f):        # 5 s: two breaths, a slow look, ears
    u = f / 150; look = math.sin(2 * math.pi * u)
    return add(breathe(REST, math.sin(4 * math.pi * u)), Neck1=(2 * wave(u, .35), 5 * look, 0), Neck2=(0, 3 * look, 0), Head=(-1.5 * wave(u, .4), 3 * look, 0),
               Ear_L=(0, 14 * blip(u, .3, .08), 0), Ear_R=(0, -14 * blip(u, .75, .08), 0))

def lie_down_keys():
    # "head down to the ground, feet gathered under it, knees give and the forehand sinks onto them, the haunches follow and
    #  settle over to the right, the neck comes up"
    s = idle(0)
    gather = pose(pel=(0, 0, -.06), Pelvis=2, Chest=5, Neck1=48, Neck2=6, Head=-10, FL=foot('FL', dy=.07, scap=4), FR=foot('FR', dy=.05, scap=3),
                  HL=foot('HL', dy=-.16), HR=foot('HR', dy=-.12))
    buckle = pose(gather, pel=(0, -.02, -.17), Pelvis=6, Chest=6, Neck1=34, FL=foot('FL', dy=.10, heel=46, pastern=44, bend=52, scap=4), FR=foot('FR', dy=.08, heel=46, pastern=44, bend=52, scap=3))
    kneel = pose(gather, pel=(0, -.06, -.27), Pelvis=9, Chest=3, Neck1=24, Neck2=3, Head=-6, FL=fold('FL', 0, -4, -18, -50, 76, 95, 108), FR=fold('FR', 0, -4, -18, -50, 76, 95, 108))
    low = pose(kneel, pel=(0, -.05, -.45), Pelvis=6, Chest=2, Neck1=16, FL=fold('FL', 3, -9, -26, -80, 70, 88, 100), FR=fold('FR', 3, -9, -26, -80, 70, 88, 100))
    sink = pose(REST, pel=(0, -.02, -.60), Pelvis=(4, 0, -5), Chest=(1, 0, 2), Neck1=12)
    return [(0, s), (16, gather), (28, buckle), (40, kneel), (49, low), (59, sink), (70, add(REST, pel=(0, 0, .006))), (78, rest(0))]

def stand_up_keys():
    # "the neck swings up, both forelegs are thrown out in front and prop the forehand, it sits like a dog for a moment, then the
    #  neck dives and the haunches heave up; a step together"
    ready = add(REST, Neck1=-12, Head=6, Chest=-2); L, R, HL, HR = (foot('FL', dy=-.40, scap=-10), foot('FR', dy=-.34, scap=-9), foot('HL', dy=-.26), foot('HR', dy=-.22))
    prop = pose(REST, pel=(0, .04, -.62), Pelvis=(-10, 0, -6), Spine=(-3, 0, 2), Chest=(-5, 0, 3), Neck1=-10, Neck2=-2, Head=8,
                FL=foot('FL', dy=-.40, scap=-14), FR=fold('FR', 0, -14, -34, -100, -8, 24, 34))
    sit = pose(REST, pel=(0, .05, -.50), Pelvis=(-18, 0, -3), Spine=(-3, 0, 1), Chest=(-4, 0, 2), Neck1=-2, Neck2=0, Head=4, FL=L, FR=R, HL=HL, HR=HR)
    heave = pose(pel=(0, -.03, -.20), Pelvis=-3, Chest=2, Neck1=26, Neck2=5, Head=-6, FL=L, FR=R, HL=HL, HR=HR)
    up = pose(pel=(0, -.07, -.06), Pelvis=1, Chest=1, Neck1=16, Neck2=3, Head=-5, FL=L, FR=R, HL=HL, HR=HR); s = idle(0)
    at = lambda t, *legs: dict(mix(up, s, t), **dict(zip(LEGS, legs)))
    sq = {k: foot(k) for k in LEGS}; mid = lambda k, dy: foot(k, dy=dy, dz=.055, heel=18, pastern=20, bend=28 if k[0] == 'F' else 0, scap=-4 if k[0] == 'F' else 0)
    throw = pose(prop, pel=(0, .03, -.625), Pelvis=(-9, 0, -7), FL=fold('FL', 0, -14, -38, -114, 24, 50, 64), FR=fold('FR', 3, -14, -36, -88, 62, 80, 90))
    return [(0, rest(0)), (7, ready), (14, throw), (22, prop), (32, sit), (44, heave), (54, up), (60, at(.15, mid('FL', -.20), R, HL, HR)), (66, at(.3, sq['FL'], R, HL, HR)),
            (72, at(.45, sq['FL'], mid('FR', -.17), HL, HR)), (78, at(.6, sq['FL'], sq['FR'], HL, HR)), (84, at(.7, sq['FL'], sq['FR'], mid('HL', -.13), HR)),
            (90, at(.8, sq['FL'], sq['FR'], sq['HL'], HR)), (96, at(.9, sq['FL'], sq['FR'], sq['HL'], mid('HR', -.11))), (102, s)]

# on its side: the right side down, legs out, neck along the ground
SIDE = pose(pel=(-.10, .02, -.775), Pelvis=(0, 0, -78), Spine=(0, 0, -3), Chest=(0, 0, -3), Neck1=(22, 0, -2), Neck2=(6, 0, -2), Head=(-10, 0, -3), Ear_L=-18, Ear_R=-18,
            Tail1=6, Tail2=(8, 6, 0), Tail3=(6, 6, 0),
            FL=fold('FL', 6, -4, -14, -26, 14, 26, 34), FR=fold('FR', -2, -10, -26, -44, 10, 24, 30),
            HL=fold('HL', 6, -12, 6, -14, 6, 12), HR=fold('HR', -2, -24, 10, -26, 0, 8))
def death_keys():
    # "struck down: the head flings up, hocks and knees give together, the body drops and rolls off its right feet, the shoulder
    #  lands, then the barrel and haunch, the neck and head slap down last". The ragdoll takes over at frame 12.
    s = idle(0)
    give = pose(pel=(-.02, .02, -.13), Pelvis=(-4, 0, -6), Chest=(3, 0, -3), Neck1=-6, Neck2=-2, Head=10, Ear_L=-20, Ear_R=-20,
                FL=foot('FL', heel=26, pastern=30, bend=40), FR=foot('FR', heel=34, pastern=38, bend=52))
    fall = pose(SIDE, pel=(-.14, .02, -.38), Pelvis=(2, 0, -34), Spine=(0, 0, -5), Chest=(5, 0, -8), Neck1=6, Neck2=2, Head=-2,
                FL=fold('FL', 4, -4, -20, -46, 44, 62, 80), FR=fold('FR', 0, -6, -24, -52, 60, 80, 96), HL=fold('HL', 4, -30, 24, -36, 4, 14), HR=fold('HR', 0, -34, 26, -40, 0, 10))
    land = add(SIDE, pel=(0, 0, .03), Pelvis=(0, 0, 6), Neck1=(-12, 0, 10), Head=(4, 0, 4))
    return [(0, s), (6, give), (14, fall), (24, land), (31, add(SIDE, Neck1=1)), (40, SIDE)]

def downed_idle(f): # 5 s: on its side, hard breathing, the head lifts and drops once
    u = f / 150; lift = ramp(u, .36, .50) - ramp(u, .60, .78); b = .9 * math.sin(10 * math.pi * u)
    return add(SIDE, Spine=-b, Chest=b, Neck1=(-6 * lift, 0, 20 * lift), Neck2=(-2 * lift, 0, 5 * lift), Head=(2 * lift, 0, 4 * lift),
               FL=(0,) * 8 + (0, 0, -4 * lift, -8 * lift, 6 * lift), Ear_L=10 * lift, Tail2=(0, 5 * math.sin(2 * math.pi * u), 0))
def collapse_keys():    # "the legs fail: it sinks to its knees and haunches, then lies over onto its side"
    s = idle(0); d = lie_down_keys(); back = dict(Ear_L=-16, Ear_R=-16)
    tremble = pose(pel=(0, .02, -.08), Pelvis=-3, Neck1=20, Neck2=4, Head=-4, FL=foot('FL', heel=12, pastern=14, bend=22), FR=foot('FR', heel=20, pastern=24, bend=34), **back)
    over = pose(mix(REST, SIDE, .45), Pelvis=(0, 0, -38), pel=(-.07, 0, -.64), Neck1=10)
    return [(0, s), (10, tremble), (17, pose(d[2][1], **back)), (25, pose(d[3][1], **back)), (32, pose(d[4][1], **back)), (40, pose(d[5][1], **back)), (52, over), (66, add(SIDE, Neck1=(-5, 0, 6))), (76, downed_idle(0))]

# name -> (last frame, loop, sampler). *_keys return key poses.
CLIPS = {'Idle': (150, True, idle), 'Walk': (32, True, gait(WALK, walk_body)), 'Run': (14, True, gait(RUN, run_body)),
         'Graze': (246, True, graze_keys), 'Alert': (90, True, alert), 'Hit': (18, False, hit_keys), 'Death': (40, False, death_keys),
         'LieDown': (78, False, lie_down_keys), 'Rest': (150, True, rest), 'StandUp': (102, False, stand_up_keys),
         'WalkInjured': (32, True, gait(WALK_INJ, walk_inj_body)), 'RunInjured': (18, True, gait(RUN_INJ, run_inj_body)),
         'Collapse': (76, False, collapse_keys), 'DownedIdle': (150, True, downed_idle)}
GAITS = {'Walk': WALK, 'Run': RUN, 'WalkInjured': WALK_INJ, 'RunInjured': RUN_INJ}

# ---------------------------------------------------------------- apply, bake
ZOOM = [float(x) for x in next((a[2:].split(',') for a in ARGS if a.startswith('z=')), (0, -.35, .85, 3.1))]   # sheet: centre, width
class Rig:
    def __init__(self):
        self.ob = bpy.data.objects['Horse_Rig']; self.mesh = bpy.data.objects['Horse']; self.bones = self.ob.data.bones
        self.rest = {b.name: b.matrix_local.copy() for b in self.bones}
        self.legs = {k: Leg(k, self.bones) for k in LEGS}; self.M = {'Root': self.rest['Root'].copy()}; self.D = {'Root': Quaternion()}
        for pb in self.ob.pose.bones: pb.rotation_mode = 'QUATERNION'

    def head(self, b):
        p = self.bones[b].parent.name; return self.M[p] @ self.rest[p].inverted() @ self.rest[b].translation
    def set(self, b, d, offset=V((0, 0, 0))):
        """Turn d from rest (armature axes) for bone b, its head where the parent carries it."""
        h = self.head(b) + offset; self.D[b] = d
        self.M[b] = Matrix.Translation(h) @ (d.to_matrix() @ self.rest[b].to_3x3()).to_4x4()
    def body(self, p):
        for b in BODY:
            pitch, yaw, roll = p[b]; q = Euler([math.radians(x) for x in (pitch, roll, yaw)], 'XYZ').to_quaternion()
            self.set(b, self.D[self.bones[b].parent.name] @ q, V(p['pel']) if b == 'Pelvis' else V((0, 0, 0)))

    FLOOR = (.055, .045, .035, .0)     # least height of knee / hock, fetlock, coronet, toe
    def clear(self, leg, turns):
        """A swinging or folding leg meets the ground instead of passing through it: a joint flexes a little further, the
        way it bends (the forearm forward, the knee shut; the gaskin back, the hock shut). In a swing it is the joint that lifts the
        lowest point faster; a folding leg shuts its knee or hock unless that is what touches or the hoof is out in front."""
        i0 = len(leg.bones) - 4; up, down = (-1, 1) if leg.fore else (1, -1)
        for _ in range(140):
            p = [self.head(leg.bones[0])]
            for b, t in zip(leg.bones, turns): p.append(p[-1] + t @ (self.bones[b].tail_local - self.bones[b].head_local))
            miss, low = max((h - q.z, i) for i, (h, q) in enumerate(zip(self.FLOOR, p[i0 + 1:])))
            if miss <= .0005: return
            deep = low; low = p[i0 + 1 + low]; rate = [(sign * (low.y - p[at].y), at, sign) for at, sign in ((i0, up), (i0 + 1, down)) if at == i0 or low is not p[i0 + 1]]
            best, at, sign = max(rate) if leg.swing or leg.fore and low.y < p[i0 + 1].y else (1, i0, up) if deep == 0 else (1, i0 + 1, down)
            if best < .02: return
            turns[at:] = [Quaternion(turns[at] @ V((1, 0, 0)), math.radians(sign * .5)) @ t for t in turns[at:]]

    def apply(self, sampled, f, prev):
        p, angles, err = sampled if isinstance(sampled, tuple) else (sampled, {}, 0)
        self.body(p)
        for k, leg in self.legs.items():
            leg.swing = leg.swing and k in angles
            if k in angles: tilt, *a = angles[k]; turns = [RY(tilt) @ RX(x) for x in a]; leg.swing and self.clear(leg, turns)
            else:
                w, dx, dy, dz, heel, past, bend, scap, splay, *fk = p[k]
                turns = [self.D[leg.parent] @ RY(splay) @ RX(x) for x in fk]
                if w > .001:
                    tilt, *a = leg.solve(self.head(leg.bones[0]), leg.toe + V((dx, dy, dz)), heel, past, bend, scap)
                    turns = [q.slerp(RY(tilt) @ RX(x), min(1, w)) for q, x in zip(turns, a)]
                    if w > .99: err = max(err, leg.err)
                if w < .999: self.clear(leg, turns)
            for b, d in zip(leg.bones, turns): self.set(b, d)
        for b in BODY + [b for l in self.legs.values() for b in l.bones]:
            par = self.bones[b].parent.name; pb = self.ob.pose.bones[b]
            loc = (self.M[par] @ self.rest[par].inverted() @ self.rest[b]).inverted() @ self.M[b]; q = loc.to_quaternion()
            if b in prev and prev[b].dot(q) < 0: q.negate()
            prev[b] = q.copy(); pb.rotation_quaternion = q; pb.keyframe_insert('rotation_quaternion', frame=f, group=b)
            if b == 'Pelvis': pb.location = loc.translation; pb.keyframe_insert('location', frame=f, group=b)
        return err

    def sample(self, name, f):
        n, loop, src = CLIPS[name]; g = f % n if loop else f
        if src.__name__.endswith('_keys'): return hermite(src(), g, n, loop)
        return src(self, g) if name in GAITS else src(g)

    def reset(self):
        for pb in self.ob.pose.bones: pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0)

    def bake(self, name):
        ad = self.ob.animation_data or self.ob.animation_data_create(); ad.action = None
        for t in list(ad.nla_tracks):
            if t.name == name: ad.nla_tracks.remove(t)
        old = bpy.data.actions.get('Horse_Rig|' + name)
        if old: bpy.data.actions.remove(old)
        act = bpy.data.actions.new('Horse_Rig|' + name); act.use_fake_user = True; ad.action = act; prev = {}; self.reach = (0, 0); Q = []
        for f in range(CLIPS[name][0] + 1): self.reach = max(self.reach, (self.apply(self.sample(name, f), f, prev), f)); Q.append(dict(prev))
        if not CLIPS[name][1]: self.ease(Q)
        ad.action = None; track = ad.nla_tracks.new(); track.name = name
        strip = track.strips.new(name, 0, act); strip.name = name
        if hasattr(strip, 'action_slot') and not strip.action_slot: strip.action_slot = act.slots[0]
        track.mute = True

    def ease(self, Q, top=math.radians(28)):
        """Falls only: where the ground made a leg joint jump, spread the turn over the frames around it."""
        step = lambda a, b: a.rotation_difference(b).angle
        for b in [b for l in self.legs.values() for b in l.bones]:
            moved = set()
            for _ in range(40):
                hot = [f for f in range(1, len(Q) - 1) if max(step(Q[f - 1][b], Q[f][b]), step(Q[f][b], Q[f + 1][b])) > top]
                if not hot: break
                for f in hot: Q[f][b] = Q[f][b].slerp(Q[f - 1][b].slerp(Q[f + 1][b], .5), .6); moved.add(f)
            for f in moved: pb = self.ob.pose.bones[b]; pb.rotation_quaternion = Q[f][b]; pb.keyframe_insert('rotation_quaternion', frame=f, group=b)

    def play(self, name):
        ad = self.ob.animation_data; a = bpy.data.actions['Horse_Rig|' + name]; ad.action = a
        if hasattr(ad, 'action_slot'): ad.action_slot = a.slots[0]

    # ------------------------------------------------------------ checks
    def check(self, name):
        n = CLIPS[name][0]; self.play(name); sc = bpy.context.scene; pb = self.ob.pose.bones
        low, jump, flex, before, toes, nose, slide, under = (9, 0), (0, ''), {}, {}, {k: [] for k in LEGS}, 9, 0, []
        for f in range(n + 1):
            sc.frame_set(f); e = self.mesh.evaluated_get(bpy.context.evaluated_depsgraph_get()); me = e.to_mesh(); z, i = min((v.co.z, v.index) for v in me.vertices)
            low = min(low, (z, f)); e.to_mesh_clear(); nose = min(nose, pb['Head'].tail.z)
            if z < -.03: gs = self.mesh.data.vertices[i].groups; under.append('%d:%s%.2f' % (f, self.mesh.vertex_groups[max(gs, key=lambda g: g.weight).group].name, z))
            turn = lambda b: pb[b].matrix.to_quaternion() @ self.rest[b].to_quaternion().inverted()
            for k, leg in self.legs.items():
                toes[k].append(pb[leg.bones[-1]].tail.copy())
                for a, b in zip(leg.bones, leg.bones[1:]):
                    d = turn(a).inverted() @ turn(b); x = (math.degrees(2 * math.atan2(d.x, d.w)) + 180) % 360 - 180
                    lo, hi = flex.get(b[:-2], (0, 0)); flex[b[:-2]] = (min(lo, x), max(hi, x))
            for b in pb:
                q = b.matrix.to_quaternion()
                if b.name in before:
                    d = math.degrees(before[b.name].rotation_difference(q).angle); jump = max(jump, (min(d, 360 - d), '%s f%d' % (b.name, f)))
                before[b.name] = q
        for k in LEGS:
            for f in range(n):
                d = toes[k][f + 1] - toes[k][f]
                if name in GAITS:
                    g = GAITS[name]; touch, duty = g['legs'][k][:2]
                    if (f / n - touch + 1e-6) % 1 + 1 / n <= duty + 2e-6: slide = max(slide, (d - V((0, g['speed'] / FPS, 0))).length)
                else:
                    p, q = self.sample(name, f)[k], self.sample(name, f + 1)[k]
                    if min(p[0], q[0]) > .999 and max(p[3], q[3]) < .002: slide = max(slide, d.length)
        self.ob.animation_data.action = None
        print('CHECK %-11s f%3d low %+.3f@%d nose %.2f reachErr %.3f@%d slide %.4f maxStep %.0f %s toes z %s\n      joints %s' % (
            name, n, *low, nose, *self.reach, slide, *jump, {k: (round(min(t.z for t in toes[k]), 2), round(max(t.z for t in toes[k]), 2)) for k in LEGS},
            {k: (round(a), round(b)) for k, (a, b) in flex.items()}))
        if under: print('      joints under', ' '.join(under[::3]))

    def seam(self, a, fa, b, fb):
        def world(c, f): self.play(c); bpy.context.scene.frame_set(f); return {p.name: p.matrix.copy() for p in self.ob.pose.bones}
        x, y = world(a, fa), world(b, fb); self.ob.animation_data.action = None
        d = max((x[k].translation - y[k].translation).length for k in x)
        print('SEAM %s:%d %s:%d %.4f %s' % (a, fa, b, fb, d, 'ok' if d < .002 else 'FAIL'))

    def export(self, path):
        """Mesh, deform bones, the Saddle / Bit sockets and one take per clip."""
        ad = self.ob.animation_data; ad.action = None; self.reset(); bpy.context.scene.frame_set(0)
        for t in ad.nla_tracks: t.mute = False
        for s in ('Saddle', 'Bit'): self.bones[s].use_deform = True       # unweighted, but the deform-only export then keeps them
        bpy.ops.object.select_all(action='DESELECT')
        for o in (self.ob, self.mesh): o.hide_set(False); o.select_set(True)
        bpy.context.view_layer.objects.active = self.ob
        try:
            bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_scale_options='FBX_SCALE_ALL',
                add_leaf_bones=False, use_armature_deform_only=True, armature_nodetype='NULL', bake_anim=True, bake_anim_use_nla_strips=True,
                bake_anim_use_all_actions=False, bake_anim_simplify_factor=0., path_mode='STRIP', mesh_smooth_type='FACE', use_mesh_modifiers=False, colors_type='NONE')
        finally:
            for s in ('Saddle', 'Bit'): self.bones[s].use_deform = False
            for t in ad.nla_tracks: t.mute = True
        print('EXPORTED', path)

    def sheet(self, name, out, frames=None, views=((1, 0, .06),), cols=6, size=(330, 270), centre=ZOOM[:3], scale=ZOOM[3]):
        """Contact sheet: textured workbench renders of views x frames over a ground slab (never saved)."""
        import numpy as np
        sc = bpy.context.scene; n = CLIPS[name][0]; frames = frames or [round(i * n / 12) for i in range(12)]; tiles = []
        g, c = bpy.data.objects.get('_ground'), bpy.data.objects.get('_cam')
        if not g:
            me = bpy.data.meshes.new('_ground'); me.from_pydata([(-2, -3, 0), (2, -3, 0), (2, 3, 0), (-2, 3, 0)], [], [(0, 1, 2, 3)])
            g = bpy.data.objects.new('_ground', me); c = bpy.data.objects.new('_cam', bpy.data.cameras.new('_cam')); c.data.type = 'ORTHO'
            for o in (g, c): sc.collection.objects.link(o)
        for o in sc.objects: o.hide_render = o not in (self.mesh, g)
        sc.camera = c; c.data.ortho_scale = scale; sc.render.engine = 'BLENDER_WORKBENCH'; sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'TEXTURE'
        sc.render.resolution_x, sc.render.resolution_y = size; sc.render.resolution_percentage = 100; self.play(name)
        tmp = os.path.join(out, '_t.png')
        for v in views:
            d = V(v).normalized(); c.location = V(centre) + d * 6; c.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
            for f in frames:
                sc.frame_set(f); sc.render.filepath = tmp; bpy.ops.render.render(write_still=True)
                im = bpy.data.images.load(tmp); a = np.array(im.pixels[:]).reshape(size[1], size[0], 4); bpy.data.images.remove(im)
                a[:2] = 0; a[:, :2] = 0; tiles.append(a)
        while len(tiles) % cols: tiles.append(np.ones_like(tiles[0]))
        s = np.concatenate([np.concatenate(tiles[i:i + cols], 1) for i in range(0, len(tiles), cols)][::-1], 0)
        im = bpy.data.images.new('s', s.shape[1], s.shape[0]); im.pixels = s.ravel(); im.filepath_raw = os.path.join(out, name + '.png'); im.file_format = 'PNG'; im.save()
        bpy.data.images.remove(im); os.remove(tmp); self.ob.animation_data.action = None


SEAMS = [('LieDown', 0, 'Idle', 0), ('LieDown', 78, 'Rest', 0), ('StandUp', 0, 'Rest', 0), ('StandUp', 102, 'Idle', 0), ('Hit', 0, 'Idle', 0), ('Hit', 18, 'Idle', 0),
         ('Death', 0, 'Idle', 0), ('Graze', 0, 'Idle', 0), ('Collapse', 0, 'Idle', 0), ('Collapse', 76, 'DownedIdle', 0)]
VIEWS = {'side': (1, 0, .06), 'off': (-1, 0, .06), 'front': (0, -1, .1), 'q': (.75, -.7, .35), 'back': (.6, .75, .35), 'top': (0, -.01, 1)}

def soften_flank(ob, cap=.40):
    """The flank ring in front of the stifle followed the thigh at 85% beside a ring that does not follow at all, so every
    hind stride folded it into a pocket. Cap its share; the rest goes to the trunk. Weights only, safe to repeat."""
    for v in ob.data.vertices:
        if not .2 < v.co.y < .35 or v.co.z < .76: continue
        w = {ob.vertex_groups[g.group].name: g.weight for g in v.groups}; th = next((n for n in w if n.startswith('Thigh')), None)
        if not th or w[th] <= cap or 'Pelvis' not in w: continue
        k = (1 - cap) / (1 - w[th])
        for n in w: ob.vertex_groups[n].add([v.index], cap if n == th else w[n] * k, 'REPLACE')

def main():
    names = [a for a in ARGS if a in CLIPS] or list(CLIPS); sc = bpy.context.scene; sc.render.fps = FPS; sc.render.fps_base = 1
    rig = Rig(); soften_flank(rig.mesh); opt = lambda k: next((a[2:].split(',') for a in ARGS if a.startswith(k + '=')), None)
    for name in names: rig.reset(); rig.bake(name); rig.reset(); rig.check(name)
    if names == list(CLIPS):
        for s in SEAMS + [(n, 0, n, c[0]) for n, c in CLIPS.items() if c[1]]: rig.seam(*s)
    rig.reset(); sc.frame_start, sc.frame_end = 0, CLIPS[names[0]][0]; sc.frame_set(0)
    if '--save' in ARGS: bpy.ops.wm.save_mainfile(); print('SAVED')
    if '--export' in ARGS: rig.export(ROOT + r'\Horse\Horse_Rigged.fbx')
    if '--sheet' in ARGS:
        for name in names: rig.sheet(name, ARGS[ARGS.index('--sheet') + 1], opt('f') and [int(x) for x in opt('f')], [VIEWS[x] for x in opt('v') or ['side']])

main()
