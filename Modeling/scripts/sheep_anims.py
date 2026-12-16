"""Sheep clips (24 fps, in place, like the wolf's), as key-pose data baked onto Sheep_Ewe_Rig and Sheep_Ram_Rig.

  exec(open(r'D:\\Vibecoded\\OldGame\\Modeling\\scripts\\sheep_anims.py').read())        live Blender (scene 'Sheep')
  ARGS = ['--export', 'Walk']  before exec: export the FBXs / only check the named clips

Run sheep_rig.py first. Spec space is the armature's: front -Y, up +Z, +X the sheep's left. Rotations are
(pitch, yaw, roll) in degrees about X, Z, Y relative to the parent: pitch + drops the nose / swings a hanging limb back,
yaw + turns the nose left, roll + tips the back left. Leg entries "FL".."HR" are (dx, dy, dz, pitch) of the carpus / hock
control from its rest place (pitch + folds the cannon back). Offsets are written for the ewe and scaled for the ram.

References (rules, section 0): lateral-sequence walk (LH, LF, RH, RF) and transverse gallop of small ruminants from
footage of grazing and flushed flocks; sheep lie sternally with the forelegs folded under the chest at the carpus and
rise hind end first, kneeling on the carpi (cattle and sheep both). Grazing keeps the muzzle on the sward with short
tugging bites, one foreleg a little ahead.

Clip timing used by the game: Hit 12 frames; Death 12 (the ragdoll takes over at frame 10, AnimalSpecies.ragdollAfter).
"""
import bpy, math, os
from mathutils import Vector, Euler

FPS = 24
ARGS = globals().get('ARGS', [])
OUT = r'D:\Vibecoded\OldGame\Modeling\Sheep'
FK = ["Spine", "Chest", "Neck", "Head", "Ear.L", "Ear.R", "Tail1", "Tail2", "Hoof.L", "Hoof.R", "HindHoof.L", "HindHoof.R",
      "UpperArm.L", "UpperArm.R", "Thigh.L", "Thigh.R"]
LEGS = {"FL": "ForeCtl.L", "FR": "ForeCtl.R", "HL": "HindCtl.L", "HR": "HindCtl.R"}
SEX = {"Ewe": 1.0, "Ram": None}   # ram scale measured from its rig

# ---------------------------------------------------------------- poses
STAND = {b: (0, 0, 0) for b in FK + ["Pelvis"]}
STAND.update({"pel": (0, 0, 0), "root": (0, 0, 0)})
STAND.update({k: (0, 0, 0, 0) for k in LEGS})

def pose(base=STAND, **kw):
    p = dict(base)
    for k, v in kw.items():
        p[k.replace("_", ".")] = v if isinstance(v, tuple) else (v, 0, 0)
    return p

def add(p, **kw):
    q = dict(p)
    for k, v in kw.items():
        k = k.replace("_", ".")
        v = v if isinstance(v, tuple) else (v, 0, 0)
        q[k] = tuple(a + b for a, b in zip(q[k], tuple(v) + (0,) * (len(q[k]) - len(v))))
    return q

def mix(a, b, t):
    return {k: tuple(x + (y - x) * t for x, y in zip(a[k], b[k])) for k in a}

def lifted(p, leg, dz, dp=0, dy=0):
    return add(p, **{leg: (0, dy, dz, dp)})

def hermite(keys, f, n, loop):
    """keys: [(frame, pose)]. Clamped cubic per channel (no overshoot); periodic when loop."""
    ks = list(keys)
    if loop:
        ks = [(ks[-2][0] - n, ks[-2][1])] + ks + [(ks[1][0] + n, ks[1][1])]
    i = max(j for j in range(len(ks) - 1) if ks[j][0] <= f and (not loop or j >= 1))
    (f0, a), (f1, b) = ks[i], ks[i + 1]
    h = f1 - f0; t = (f - f0) / h
    def slope(j, k, c):
        if j <= 0 or j >= len(ks) - 1: return 0.0
        d0 = (ks[j][1][k][c] - ks[j - 1][1][k][c]) / (ks[j][0] - ks[j - 1][0])
        d1 = (ks[j + 1][1][k][c] - ks[j][1][k][c]) / (ks[j + 1][0] - ks[j][0])
        if d0 * d1 <= 0: return 0.0
        return 2 * d0 * d1 / (d0 + d1)
    out = {}
    for k in a:
        out[k] = tuple((2*t**3 - 3*t*t + 1) * a[k][c] + (t**3 - 2*t*t + t) * h * slope(i, k, c)
                       + (-2*t**3 + 3*t*t) * b[k][c] + (t**3 - t*t) * h * slope(i + 1, k, c) for c in range(len(a[k])))
    return out

smooth = lambda u: u * u * (3 - 2 * u)
ramp = lambda u, a, b: smooth(max(0, min(1, (u - a) / (b - a))))
wave = lambda u, at=0.0, k=1: math.cos(2 * math.pi * k * (u - at))

# ---------------------------------------------------------------- gaits
def step(u, touch, duty, speed, T, centre, lift, fold, carry=1.0):
    """One control at normalised time u: planted from `touch` for `duty`, travelling back at exactly the ground speed.
    Returns (dy, dz, pitch, fetlock): a cubic swing that leaves and meets the ground at `carry` x ground speed (1: no
    change of speed at contact; a fast gait's legs cannot follow through that far, so it eases them)."""
    travel = speed * T * duty
    p = (u - touch) % 1.0
    if p <= duty:
        return (centre - travel / 2 + travel * p / duty, 0, 0, 0)
    s = (p - duty) / (1 - duty)
    m = speed * T * (1 - duty) * carry
    y0, y1 = centre + travel / 2, centre - travel / 2
    y = (2*s**3 - 3*s*s + 1) * y0 + (s**3 - 2*s*s + s) * m + (-2*s**3 + 3*s*s) * y1 + (s**3 - s*s) * m
    up = math.sin(math.pi * s)
    bend = math.sin(math.pi * min(1, s * 1.2))
    return (y, lift * up, fold * bend, .55 * fold * bend)

HOOF = {"FL": "Hoof.L", "FR": "Hoof.R", "HL": "HindHoof.L", "HR": "HindHoof.R"}

def feet(u, g, centre=None, dx=None):
    T = g["n"] / FPS; out = {}
    for k, (t, d, h, f) in g["legs"].items():
        y, z, pitch, fet = step(u, t, d, g["speed"], T, (centre or {}).get(k, 0), h, f, g.get("carry", 1.0))
        out[k] = ((dx or {}).get(k, 0), y, z, pitch, 1.0)   # 1: fetlock target, the leg pivots (Rig.swing_leg)
        out[HOOF[k]] = (fet, 0, 0)
    return out

# touchdown phase, duty, lift, carpus/hock fold. Lateral sequence walk; transverse gallop with one suspension.
# Timing follows the wolf's: an unhurried 20-frame walk and a gallop authored at the speed the animal really flees,
# so the game never has to play it fast (AnimalSpecies.animation.walkClipSpeed / runClipSpeed = these speeds).
WALK = dict(n=20, speed=.6, carry=.5, legs={"HL": (0.00, .64, .05, 26), "FL": (0.25, .64, .065, 55),
                                  "HR": (0.50, .64, .05, 26), "FR": (0.75, .64, .065, 55)})
RUN = dict(n=10, speed=4.5, carry=.3, legs={"HL": (0.00, .16, .09, 45), "HR": (0.10, .16, .09, 45),
                                  "FL": (0.45, .16, .10, 80), "FR": (0.55, .16, .10, 80)})
WALK_INJ = dict(n=22, speed=.45, legs={"HL": (0.00, .70, .04, 18), "FL": (0.28, .74, .05, 50),
                                       "HR": (0.50, .70, .04, 18), "FR": (0.80, .42, .10, 75)})   # right fore favoured
RUN_INJ = dict(n=14, speed=2.0, carry=.4, legs={"HL": (0.00, .26, .07, 35), "HR": (0.07, .25, .07, 35),
                                      "FL": (0.40, .28, .09, 80), "FR": (0.55, .14, .14, 95)})

def walk(f):
    # "hind leg plants, hips rise and roll over it, the chest follows a quarter later, the head nods with each fore step"
    g = WALK; u = f / g["n"]
    hind = wave(u, .12, 2)                     # twice a cycle: weight over each hind leg
    fore = wave(u, .37, 2)                     # and over each fore leg
    return add(pose(**feet(u, g)), pel=(.008 * wave(u, .12), 0, -.038 - .01 * hind),
               Pelvis=(2 * hind, 3 * wave(u, .12), 3.5 * wave(u, .12)), Spine=(0, -2 * wave(u, .12), -2.5 * wave(u, .2)),
               Chest=(1 * fore, -2 * wave(u, .37), -3 * wave(u, .37)), Neck=(4 + 3.5 * fore, 2 * wave(u, .4), 0),
               Head=(-2 - 2.5 * fore, -1 * wave(u, .4), 0), Ear_L=(-6 + 3 * fore, 0, 0), Ear_R=(-6 + 3 * fore, 0, 0),
               Tail1=(4 * wave(u, .2, 2), 6 * wave(u, .3), 0), Tail2=(3 * wave(u, .3, 2), 6 * wave(u, .4), 0))

def run(f):
    # "hinds land under the belly with the back rounded, they drive and the back opens, the forelegs reach, take the
    #  weight and the head dips, the fores push off and the body floats with the legs gathered"
    g = RUN; u = f / g["n"]
    gather = wave(u, .05)                      # + back rounded as the hind feet land under the body
    load = max(0, wave(u, .55)) ** 1.5         # weight on the forelegs
    return add(pose(**feet(u, g, centre={"HL": -.05, "HR": -.05, "FL": .03, "FR": .03})),
               pel=(0, 0, -.055 + .035 * wave(u, .88)), Pelvis=(-5 * gather, 0, 2 * wave(u, .1)),
               Spine=(8 * gather, 0, 0), Chest=(-4 * gather + 3 * load, 0, -2 * wave(u, .5)),
               Neck=(-6 + 7 * load, 0, 0), Head=(4 - 5 * load, 0, 0),
               Ear_L=(-28, 0, 0), Ear_R=(-28, 0, 0), Tail1=(-12 + 8 * gather, 0, 0), Tail2=(-6 + 5 * gather, 0, 0))

def walk_injured(f):
    g = WALK_INJ; u = f / g["n"]
    sound = wave(u, .50)                       # weight thrown onto the sound fore as the hurt one is snatched up
    dip = .5 + .5 * sound; hind = wave(u, .1, 2)
    return add(pose(**feet(u, g)), pel=(.01 * wave(u, .3), 0, -.035 - .008 * hind), Pelvis=(-1 + hind, 2 * wave(u, .1), 3 * wave(u, .3)),
               Spine=(2, -2 * wave(u, .1), -2 * wave(u, .3)), Chest=(2 + 4 * dip, -1.5 * wave(u, .1), -3 * sound),
               Neck=(10 + 9 * dip, 0, 0), Head=(-2 - 6 * dip, 3 * sound, -2 * sound),
               Ear_L=(-22, 0, 0), Ear_R=(-22, 0, 0), Tail1=(10, 2 * wave(u, .6), 0), Tail2=(6, 0, 0))

def run_injured(f):
    g = RUN_INJ; u = f / g["n"]
    load = max(0, wave(u, .62)) ** 2; bob = wave(u, .2)
    return add(pose(**feet(u, g, centre={"HL": -.04, "HR": -.04, "FL": .03, "FR": .05})),
               pel=(.008 * wave(u, .2), 0, -.03 + .02 * bob - .01 * load), Pelvis=(5 * wave(u, .02), 0, 3 * wave(u, .15)),
               Spine=(-4 * wave(u, .05), 0, 0), Chest=(-3 * wave(u, .05) + 5 * load, 0, -4 * load),
               Neck=(8 + 7 * load, 0, 0), Head=(-4 - 5 * load, 3 * load, 0), Ear_L=(-25, 0, 0), Ear_R=(-25, 0, 0),
               Tail1=(-6, 0, 0), Tail2=(-4, 0, 0))

# ---------------------------------------------------------------- standing behaviour
def breathe(p, a):
    return add(p, Spine=(-.8 * a, 0, 0), Chest=(.7 * a, 0, 0), pel=(0, 0, .004 * a))

def idle(f):                    # 4 s: breath, a slow look round, a cud chew, an ear flick, a tail swish
    u = f / 96
    look = math.sin(2 * math.pi * u) * ramp(u, 0, .15) * (1 - ramp(u, .85, 1))
    chew = math.sin(2 * math.pi * 8 * u) * ramp(u, .4, .45) * (1 - ramp(u, .7, .75))
    return add(breathe(STAND, math.sin(4 * math.pi * u)), Neck=(1.5 * math.sin(2 * math.pi * u), 9 * look, 0),
               Head=(1.2 * chew, 6 * look, 3 * look), Ear_L=(10 * max(0, math.sin(6 * math.pi * u)) ** 8, 0, 0),
               Tail1=(0, 7 * max(0, math.sin(2 * math.pi * (u - .6))) ** 6, 0), Tail2=(0, 6 * max(0, math.sin(2 * math.pi * (u - .62))) ** 6, 0))

GRAZE = pose(pel=(0, .01, -.03), Pelvis=1, Spine=3, Chest=7, Neck=72, Head=-12, Ear_L=8, Ear_R=8,
             FL=(0, -.06, 0, 0), UpperArm_L=(-6, 0, 0), Tail1=4)
def eat_keys():                 # head down, bites with short sideways tugs, chews, head up and looks, back down
    bite = add(GRAZE, Neck=4, Head=3)
    tug = lambda s: add(GRAZE, Neck=(-6, 5 * s, 0), Head=(-6, 6 * s, 8 * s))
    chew = lambda s: add(GRAZE, Neck=(-14, 3 * s, 0), Head=(-4 + 2 * s, 0, 0))
    up = add(GRAZE, Neck=-55, Head=20, Ear_L=-10, Ear_R=-10)
    return [(0, STAND), (12, add(GRAZE, Neck=-20)), (20, bite), (24, tug(1)), (28, bite), (32, tug(-1)), (36, chew(1)),
            (40, chew(-1)), (44, bite), (48, tug(1)), (52, chew(-1)), (58, bite), (62, tug(-1)), (70, up), (80, up),
            (88, add(STAND, Neck=8)), (96, STAND)]

ALERT = pose(pel=(0, -.01, .004), Chest=-3, Neck=-16, Head=12, Ear_L=(14, 0, 0), Ear_R=(14, 0, 0), Tail1=-6,
             FL=(0, -.02, 0, 0), FR=(0, -.01, 0, 0))
def alert(f):                   # frozen, staring: breath, a nostril-flick of the ears
    u = f / 48
    return add(breathe(ALERT, .4 * math.sin(2 * math.pi * u)), Ear_L=(5 * max(0, math.sin(2 * math.pi * u)) ** 8, 0, 0),
               Head=(0, 1.5 * math.sin(2 * math.pi * u), 0))

def hit_keys():                 # flinch away from the blow: hunch, head jerks up, back on its feet
    flinch = pose(pel=(0, .02, -.03), Pelvis=-4, Spine=4, Chest=6, Neck=-14, Head=10, Ear_L=-25, Ear_R=-25, Tail1=-12,
                  HL=(0, .02, .03, 15), FR=(0, -.01, .02, 20))
    return [(0, STAND), (3, flinch), (7, mix(flinch, STAND, .55)), (12, STAND)]

def death_keys():               # forelegs buckle, it pitches onto its chest and rolls to its right; physics takes over
    buckle = pose(pel=(-.02, -.02, -.10), Pelvis=(-4, 0, -6), Chest=(10, 0, -8), Neck=10, Head=-6, Ear_L=-25, Ear_R=-25,
                  FL=(.01, -.02, .02, 70), FR=(-.01, -.04, .05, 85), HR=(0, .02, .02, 20))
    fall = pose(buckle, pel=(-.08, 0, -.22), Pelvis=(-8, 0, -30), Spine=(0, 0, -8), Chest=(14, 0, -18), Neck=20, Head=-4,
                FL=(.03, -.06, .03, 95), FR=(-.04, -.08, .06, 100), HL=(0, -.06, .05, 30), HR=(-.02, -.03, .07, 30))
    return [(0, STAND), (6, buckle), (12, mix(buckle, fall, .5))]

# ---------------------------------------------------------------- lying
# sternal: belly on the ground, forelegs folded under the chest (carpi on the ground, cannons back), hind legs folded
# under with the right hock out to the side, head up
REST_POSE = pose(pel=(0, 0, -.255), Pelvis=(-2, 0, -6), Spine=(0, 0, 3), Chest=(-1, 0, 3), Neck=-4, Head=6,
                 FL=(.0, -.08, -.215, 115), FR=(.0, -.09, -.215, 115), Hoof_L=(25, 0, 0), Hoof_R=(25, 0, 0),
                 HL=(.02, .03, -.205, -80), HR=(-.07, .01, -.205, -80), HindHoof_L=(-10, 0, 0), HindHoof_R=(-10, 0, 0),
                 UpperArm_L=(-35, 0, 0), UpperArm_R=(-35, 0, 0), Thigh_L=(30, 0, 0), Thigh_R=(30, 0, 0), Tail1=6)

def rest(f):                     # 4 s: two slow breaths, chewing cud, a look
    u = f / 96
    look = math.sin(2 * math.pi * u)
    chew = math.sin(2 * math.pi * 6 * u) * ramp(u, .2, .25) * (1 - ramp(u, .6, .65))
    return add(breathe(REST_POSE, math.sin(4 * math.pi * u)), Neck=(1.5 * math.sin(2 * math.pi * u), 8 * look, 0),
               Head=(1.5 * chew, 5 * look, 0), Ear_L=(8 * max(0, math.sin(6 * math.pi * u)) ** 6, 0, 0))

def lie_down_keys():             # look down, kneel on the carpi, hindquarters fold and settle
    look = pose(pel=(0, .01, -.02), Neck=20, Head=-4)
    kneel1 = pose(look, pel=(0, -.02, -.06), Chest=8, FL=(0, -.06, -.17, 100), Hoof_L=(25, 0, 0), UpperArm_L=(-25, 0, 0))
    kneel = pose(kneel1, pel=(0, -.03, -.12), Pelvis=6, Chest=14, Neck=8, FR=(0, -.07, -.18, 105), Hoof_R=(25, 0, 0),
                 UpperArm_R=(-25, 0, 0))
    drop = pose(REST_POSE, pel=(0, -.01, -.20), Pelvis=(-4, 0, -4), Chest=(4, 0, 2), Neck=0, Head=2,
                HL=(.02, .05, -.13, -55), HR=(-.05, .05, -.13, -55))
    return [(0, STAND), (6, look), (14, kneel1), (22, kneel), (32, drop), (40, add(REST_POSE, pel=(0, 0, .01))), (48, rest(0))]

def stand_up_keys():             # hind end first: rump up on the kneeling forelegs, then one foreleg at a time
    ready = add(REST_POSE, Neck=-8, Head=4)
    rump = pose(pel=(0, -.03, -.10), Pelvis=10, Spine=4, Chest=12, Neck=-6, Head=6,
                FL=(0, -.07, -.18, 105), FR=(0, -.08, -.18, 105), Hoof_L=(25, 0, 0), Hoof_R=(25, 0, 0),
                UpperArm_L=(-25, 0, 0), UpperArm_R=(-25, 0, 0))
    one = pose(rump, pel=(0, -.02, -.07), Pelvis=5, Chest=6, Neck=-10, FL=(0, -.06, -.03, 20), Hoof_L=(5, 0, 0), UpperArm_L=(-10, 0, 0))
    return [(0, rest(0)), (6, ready), (16, rump), (24, one), (30, mix(one, STAND, .7)), (36, STAND)]

# ---------------------------------------------------------------- downed
DOWN_POSE = pose(REST_POSE, pel=(-.03, 0, -.21), Pelvis=(0, 4, -18), Spine=(0, -3, -6), Chest=(0, -4, -8),
                 Neck=14, Head=(-2, 6, 6), Ear_L=-22, Ear_R=-22, FL=(.04, -.10, -.20, 95), FR=(-.06, -.04, -.18, 60),
                 HL=(.06, .0, -.17, -60), HR=(-.10, .10, -.16, 40), Tail1=10)

def downed_idle(f):              # 4 s: laboured breathing, one failed effort to lift the head
    u = f / 96
    pant = math.sin(10 * math.pi * u)
    lift = ramp(u, .38, .52) - ramp(u, .66, .86)
    return add(breathe(DOWN_POSE, 1.6 * pant), Neck=(-24 * lift, -5 * lift, 0), Head=(5 * lift, -4 * lift, -4 * lift),
               Ear_L=12 * lift, Ear_R=8 * lift)

def collapse_keys():             # hind legs give, rump drops, forelegs buckle at the carpi, it slumps onto its side
    flinch = pose(pel=(0, .02, -.04), Pelvis=-4, Neck=-8, Head=8, Ear_L=-20, Ear_R=-20, HL=(0, .02, .03, 20), HR=(0, .01, .04, 25))
    sag = pose(flinch, pel=(-.02, .03, -.13), Pelvis=(-12, 0, -8), Spine=(3, 0, 2), HL=(.02, .03, -.10, -40), HR=(-.04, .05, -.11, -45))
    kneel = pose(DOWN_POSE, pel=(-.02, .0, -.18), Pelvis=(-4, 0, -15), Chest=(8, 0, -4), Neck=4, Head=2,
                 FL=(0, -.06, -.18, 105), FR=(0, -.07, -.17, 100))
    return [(0, STAND), (4, flinch), (12, sag), (20, kneel), (30, add(DOWN_POSE, Neck=6)), (40, downed_idle(0))]

def crawl(f):                    # 1.5 s: knee-walking on the carpi, hind legs pushing weakly, belly low
    n, v = 36, .2; T = n / FPS; u = f / n
    front = {}
    for k, touch in (("FL", .30), ("FR", .80)):
        y, z, _, _ = step(u, touch, .66, v, T, -.06, .04, 0)
        front[k] = (0, y, -.17 + z, 105)
    hind = {}
    for k, touch in (("HL", .05), ("HR", .55)):
        y, z, pitch, fet = step(u, touch, .70, v, T, .02, .03, 15)
        hind[k] = (0, y, -.09 + z, -30 + pitch)
    side = wave(u, .55)
    return pose(pel=(.012 * side, 0, -.15 + .006 * wave(u, .55, 2)), Pelvis=(4, 3 * side, 3 * side), Spine=(3, -2 * side, -2 * side),
                Chest=(12, -3 * side, -3 * side), Neck=(6 + 3 * wave(u, .5, 2), 3 * side, 0), Head=(-2, 3 * side, 0),
                Ear_L=-25, Ear_R=-25, Hoof_L=(25, 0, 0), Hoof_R=(25, 0, 0), UpperArm_L=(-25, 0, 0), UpperArm_R=(-25, 0, 0),
                Tail1=10, **front, **hind)

# name -> (last frame, loop, sampler or key list)
CLIPS = {
    "Idle": (96, True, idle), "Walk": (20, True, walk), "Run": (10, True, run),
    "Eat": (96, True, eat_keys), "Alert": (48, True, alert), "Hit": (12, False, hit_keys), "Death": (12, False, death_keys),
    "LieDown": (48, False, lie_down_keys), "Rest": (96, True, rest), "StandUp": (36, False, stand_up_keys),
    "WalkInjured": (22, True, walk_injured), "RunInjured": (14, True, run_injured), "Crawl": (36, True, crawl),
    "Collapse": (40, False, collapse_keys), "DownedIdle": (96, True, downed_idle),
}
GAITS = {"Walk": WALK, "Run": RUN, "WalkInjured": WALK_INJ, "RunInjured": RUN_INJ}

# ---------------------------------------------------------------- apply and bake
class Rig:
    def __init__(self, sex):
        self.sex = sex; self.ob = bpy.data.objects["Sheep_%s_Rig" % sex]
        self.mesh = bpy.data.objects["Sheep_%s" % sex]
        bones = self.ob.data.bones
        self.rest = {k: bones[v].head_local.copy() for k, v in LEGS.items()}
        ewe = bpy.data.objects["Sheep_Ewe_Rig"].data.bones
        self.k = (bones["ForeCtl.L"].head_local.z + bones["Chest"].head_local.z) / (ewe["ForeCtl.L"].head_local.z + ewe["Chest"].head_local.z)
        self.prev = {}

    def local(self, bone, pyr):
        rest = self.ob.data.bones[bone].matrix_local.to_quaternion()
        q = Euler([math.radians(v) for v in (pyr[0], pyr[2], pyr[1])], 'XYZ').to_quaternion()
        return rest.inverted() @ q @ rest

    def rest_vec(self, bone, v):
        return self.ob.data.bones[bone].matrix_local.to_3x3().inverted() @ Vector(v)

    def apply(self, p, frame):
        pb = self.ob.pose.bones; k = self.k
        def rot(b, q):
            e = q.to_euler('XYZ', self.prev[b]) if b in self.prev else q.to_euler('XYZ')
            self.prev[b] = e; pb[b].rotation_euler = e; pb[b].keyframe_insert("rotation_euler", frame=frame, group=b)
        def loc(b, v):
            pb[b].location = v; pb[b].keyframe_insert("location", frame=frame, group=b)
        rot("Root", self.local("Root", p["root"])); loc("Root", (0, 0, 0))
        rot("Pelvis", self.local("Pelvis", p["Pelvis"])); loc("Pelvis", self.rest_vec("Pelvis", Vector(p["pel"]) * k))
        for b in FK: rot(b, self.local(b, p[b]))
        if any(len(p[leg]) > 4 and p[leg][4] > .5 for leg in LEGS):
            bpy.context.view_layer.update()      # the body is posed: shoulders and hips are where this frame puts them
        for leg, b in LEGS.items():
            if len(p[leg]) > 4 and p[leg][4] > .5:
                dx, dy, dz, fold = p[leg][:4]
                off, cannon_pitch, hoof_fix = self.swing_leg(leg, Vector((dy, dz)) * k, fold)
                loc(b, self.rest_vec(b, Vector((dx * k, off.x, off.y)))); rot(b, self.local(b, (cannon_pitch, 0, 0)))
                h = HOOF[leg]; rot(h, self.local(h, (p[h][0] + hoof_fix, p[h][1], p[h][2])))
                continue
            dx, dy, dz, pitch = p[leg][:4]
            loc(b, self.rest_vec(b, Vector((dx, dy, dz)) * k)); rot(b, self.local(b, (pitch, 0, 0)))

    def swing_leg(self, leg, d, fold):
        """Gait legs, as the wolf's: the fetlock is aimed at its rest spot + d (ground space, y/z) and the whole leg
        pivots about the shoulder / hip where the body now has it; `fold` (deg) then bends the cannon back about the
        carpus / hock, lifting the hoof (0 while planted). The hoof is counter-rotated by the pivot so it stays level.
        Returns the control's offset from rest (y, z), the cannon pitch and the hoof correction, in degrees."""
        bones = self.ob.data.bones; pb = self.ob.pose.bones
        top, cannon = ("UpperArm", "Cannon") if leg[0] == "F" else ("Thigh", "HindCannon")
        side = ".L" if leg[1] == "L" else ".R"
        yz = lambda v: Vector((v.y, v.z))
        S0, C0, F0 = yz(bones[top + side].head_local), yz(bones[cannon + side].head_local), yz(bones[cannon + side].tail_local)
        S = yz(pb[top + side].head)
        F = F0 + d
        ang = lambda v: math.atan2(v.x, -v.y)          # Rx angle that swings a hanging (0, -1) onto v
        a = ang(F - S) - ang(F0 - S0)
        cf = F0 - C0
        C = F - Vector((cf.x * math.cos(a) - cf.y * math.sin(a), cf.x * math.sin(a) + cf.y * math.cos(a)))
        return C - C0, math.degrees(a) + fold, -math.degrees(a)   # the fold turns the cannon about the carpus: the hoof rises

    def reset(self):
        for p in self.ob.pose.bones: p.location = (0, 0, 0); p.rotation_euler = (0, 0, 0)

    def bake(self, name):
        n, loop, src = CLIPS[name]
        ad = self.ob.animation_data or self.ob.animation_data_create()
        act_name = "Sheep%s_%s" % (self.sex, name)
        for t in list(ad.nla_tracks):
            if t.name == name: ad.nla_tracks.remove(t)
        old = bpy.data.actions.get(act_name)
        if old: bpy.data.actions.remove(old)
        act = bpy.data.actions.new(act_name); act.use_fake_user = True
        ad.action = act; self.prev.clear()
        keys = src() if src.__name__.endswith("_keys") else None
        for f in range(n + 1):
            g = f % n if loop else f
            self.apply(hermite(keys, g, n, loop) if keys else src(g), f)
        ad.action = None
        track = ad.nla_tracks.new(); track.name = name
        strip = track.strips.new(name, 0, act); strip.name = name
        if hasattr(strip, "action_slot") and not strip.action_slot: strip.action_slot = act.slots[0]
        track.mute = True

    def play(self, name):
        ad = self.ob.animation_data; a = bpy.data.actions["Sheep%s_%s" % (self.sex, name)]
        ad.action = a
        if hasattr(ad, "action_slot"): ad.action_slot = a.slots[0]

    # ------------------------------------------------------------ checks
    def check(self, name):
        n = CLIPS[name][0]; self.play(name)
        sc = bpy.context.scene; pb = self.ob.pose.bones
        zmin, reach, flex, slide, jump, nose = 9, (0, ""), {}, 0, (0, ""), 9
        before = {}; tracks = {k: [] for k in LEGS}
        for f in range(n + 1):
            sc.frame_set(f); dg = bpy.context.evaluated_depsgraph_get()
            me = self.mesh.evaluated_get(dg).to_mesh()
            zmin = min(zmin, min(v.co.z for v in me.vertices))
            self.mesh.evaluated_get(dg).to_mesh_clear()
            nose = min(nose, pb["Head"].tail.z)
            for upper, lower, foot in (("UpperArm", "Forearm", "Cannon"), ("Thigh", "Shin", "HindCannon")):
                for s in ".L", ".R":
                    a, b, c = pb[upper + s].head, pb[lower + s].head, pb[lower + s].tail
                    ctl = pb[("ForeCtl" if upper == "UpperArm" else "HindCtl") + s].head
                    err = (c - ctl).length
                    if err > reach[0]: reach = (err, "%s%s f%d" % (lower, s, f))
                    flex[lower] = max(flex.get(lower, 0), math.degrees((b - a).angle(c - b)))
                    d = pb[foot + s].tail - pb[foot + s].head; e = pb[lower + s].tail - pb[lower + s].head
                    flex[foot] = max(flex.get(foot, 0), math.degrees(e.angle(d)))
            for k, b in LEGS.items(): tracks[k].append(pb[HOOF[k]].tail.copy())
            for b in pb:
                if "Ctl" in b.name: continue
                q = b.matrix.to_quaternion()
                if b.name in before:
                    d = math.degrees(before[b.name].rotation_difference(q).angle); d = min(d, 360 - d)
                    if d > jump[0]: jump = (d, "%s f%d" % (b.name, f))
                before[b.name] = q
        if name in GAITS:
            g = GAITS[name]
            for k, leg in g["legs"].items():
                touch, duty = leg[0], leg[1]
                for f in range(n):
                    if (f / n - touch) % 1 + 1 / n <= duty:
                        d = tracks[k][f + 1] - tracks[k][f]
                        slide = max(slide, abs(d.y - g["speed"] * self.k / FPS), abs(d.z), abs(d.x))
        self.ob.animation_data.action = None
        print("CHECK %s %-12s f%3d minZ %+.3f nose %.3f reachErr %.3f %-14s flex %s slide %.4f maxStep %.0f %s" % (
            self.sex, name, n, zmin, nose, reach[0], reach[1], {k: round(v) for k, v in flex.items()}, slide, jump[0], jump[1]))

    def world(self, name, frame):
        self.play(name); bpy.context.scene.frame_set(frame)
        out = {b.name: b.matrix.copy() for b in self.ob.pose.bones if b.bone.use_deform}
        self.ob.animation_data.action = None
        return out

    def seam(self, a, fa, b, fb):
        x, y = self.world(a, fa), self.world(b, fb)
        d = max((x[k].translation - y[k].translation).length for k in x)
        if d > .002: print("SEAM %s %s:%d -> %s:%d  %.4f m" % (self.sex, a, fa, b, fb, d))

    def export(self, path):
        ad = self.ob.animation_data; ad.action = None; self.reset()
        for t in ad.nla_tracks: t.mute = False
        bpy.ops.object.select_all(action='DESELECT')
        hidden = []
        for ob in [self.ob] + [c for c in self.ob.children if c.type == 'MESH']:
            if ob.hide_get(): hidden.append(ob); ob.hide_set(False)
            ob.select_set(True)
        bpy.context.view_layer.objects.active = self.ob
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'},
            apply_scale_options='FBX_SCALE_ALL', add_leaf_bones=False, use_armature_deform_only=True,
            bake_anim=True, bake_anim_use_nla_strips=True, bake_anim_use_all_actions=False,
            bake_anim_simplify_factor=0.0, path_mode='STRIP', mesh_smooth_type='FACE',
            colors_type='NONE')   # the region-index colours would tint and sway in PS1 Lit (it multiplies by vertex colour)
        for t in ad.nla_tracks: t.mute = True
        for ob in hidden: ob.hide_set(True)


def main():
    names = [a for a in ARGS if a in CLIPS] or list(CLIPS)
    bpy.context.scene.render.fps = FPS
    for sex in SEX:
        r = Rig(sex)
        ad = r.ob.animation_data or r.ob.animation_data_create(); ad.action = None
        for t in ad.nla_tracks: t.mute = True
        for name in names: r.reset(); r.bake(name)
        r.reset()
        for name in names: r.check(name); r.reset()
        if names == list(CLIPS):
            for s in [("LieDown", 48, "Rest", 0), ("StandUp", 0, "Rest", 0), ("StandUp", 36, "Idle", 0), ("LieDown", 0, "Idle", 0),
                      ("Collapse", 0, "Idle", 0), ("Collapse", 40, "DownedIdle", 0), ("Eat", 0, "Idle", 0), ("Hit", 12, "Idle", 0),
                      ("Death", 0, "Idle", 0)]:
                r.seam(*s)
        r.reset()
        if "--export" in ARGS:
            path = os.path.join(OUT, "Sheep_%s_Rigged.fbx" % sex); r.export(path); print("EXPORTED", path)

main()


def show(sex, clip):
    """Leaves one clip on the rig for viewing (not saved)."""
    ob = bpy.data.objects["Sheep_%s_Rig" % sex]; a = bpy.data.actions["Sheep%s_%s" % (sex, clip)]
    ob.animation_data.action = a
    if hasattr(ob.animation_data, "action_slot"): ob.animation_data.action_slot = a.slots[0]
