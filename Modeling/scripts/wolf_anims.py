"""Injury and behaviour clips for the wolf (24 fps, in place), as key-pose data baked onto the rig's own controls.

  blender -b Wolf_PS1.blend --python scripts/wolf_anims.py -- [--save] [--export] [--sheets DIR] [Clip ...]

Re-running replaces only the clips named in CLIPS; the nine original clips are never touched.
Spec space is the armature's: front -Y, up +Z, +X the wolf's left.  Rotations are (pitch, yaw, roll) in degrees about
X, Z, Y relative to the parent: pitch + drops the nose / raises the tail, yaw + turns the nose left, roll + tips the back left.
References: lateral-sequence walk and rotary gallop footfalls as in the healthy Walk / Run; dog sternal recumbency
("sphinx", hips rolled onto one haunch) for lying poses.
"""
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix, Euler

FPS = 24
rig, mesh = bpy.data.objects["Wolf_Rig"], bpy.data.objects["Wolf"]
FK = ["Spine", "Chest", "Neck", "Head", "Jaw", "Ear.L", "Ear.R", "Tail1", "Tail2", "Tail3",
      "UpperArm.L", "UpperArm.R", "Thigh.L", "Thigh.R", "Toe.L", "Toe.R",
      "Forearm.L", "Forearm.R", "Paw.L", "Paw.R", "Shin.L", "Shin.R", "Foot.L", "Foot.R"]
LEGS = {"FL": "PawCtl.L", "FR": "PawCtl.R", "HL": "FootCtl.L", "HR": "FootCtl.R"}
REST = {k: tuple(rig.data.bones[v].head_local) for k, v in LEGS.items()}

# ---------------------------------------------------------------- poses
# A pose is a flat dict: "Bone" -> (pitch, yaw, roll); "root"/"pel" -> offsets; "FL".."HR" -> (x, y, z, pitch) of the
# wrist / hock control.
STAND = {b: (0, 0, 0) for b in FK + ["Pelvis"]}
STAND.update({"Jaw": (3, 0, 0), "pel": (0, 0, -.004), "root": (0, 0, 0)})
STAND.update({k: (*REST[k], 0) for k in LEGS})

def pose(base=STAND, **kw):
    p = dict(base)
    for k, v in kw.items():
        p[k.replace("_", ".")] = v if isinstance(v, tuple) else (v, 0, 0)
    return p

def add(p, **kw):
    """p with offsets added."""
    q = dict(p)
    for k, v in kw.items():
        k = k.replace("_", ".")
        v = v if isinstance(v, tuple) else (v, 0, 0)
        q[k] = tuple(a + b for a, b in zip(q[k], tuple(v) + (0,) * (len(q[k]) - len(v))))
    return q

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

# ---------------------------------------------------------------- gaits
smooth = lambda u: u * u * (3 - 2 * u)
wave = lambda u, at=0.0, k=1: math.cos(2 * math.pi * k * (u - at))

def step(u, touch, duty, speed, T, centre, x, z0, lift, fold):
    """One paw at normalised time u: planted from `touch` for `duty`, travelling back at exactly the ground speed."""
    travel = speed * T * duty
    p = (u - touch) % 1.0
    if p <= duty:
        return (x, centre - travel / 2 + travel * p / duty, z0, 0)
    s = (p - duty) / (1 - duty)
    # cubic swing that leaves and meets the ground at ground speed, so nothing snaps at contact
    m = speed * T * (1 - duty)
    y0, y1 = centre + travel / 2, centre - travel / 2
    y = (2*s**3 - 3*s*s + 1) * y0 + (s**3 - 2*s*s + s) * m + (-2*s**3 + 3*s*s) * y1 + (s**3 - s*s) * m
    up = math.sin(math.pi * s) ** 1.0
    return (x, y, z0 + lift * up, fold * math.sin(math.pi * min(1, s * 1.25)))

# touchdown phase, duty, paw lift, swing fold
WALK_INJ = dict(n=24, speed=.5, legs={"HL": (0.00, .68, .06, 22), "FL": (0.30, .74, .08, 35),
                                      "HR": (0.50, .66, .045, 15), "FR": (0.80, .46, .13, 55)})  # right fore favoured
RUN_INJ = dict(n=14, speed=2.0, legs={"HL": (0 / 12, .30, .09, 30), "HR": (1 / 12, .28, .07, 22),
                                      "FR": (5 / 12, .17, .20, 60), "FL": (6 / 12, .38, .12, 45)})
GAIT_X = {"FL": .154, "FR": -.154, "HL": .165, "HR": -.165}

def feet(u, g, centre):
    T = g["n"] / FPS
    return {k: step(u, t, d, g["speed"], T, centre[k], GAIT_X[k], REST[k][2], h, f)
            for k, (t, d, h, f) in g["legs"].items()}

def walk_injured(f):
    g = WALK_INJ; u = f / g["n"]
    p = pose(**feet(u, g, {"FL": -.34, "FR": -.36, "HL": .44, "HR": .44}))
    sound, hurt = wave(u, .47), wave(u, 1.00)      # mid-stance of the sound (left) and hurt (right) forelegs
    dip = .5 + .5 * sound                           # weight crashes onto the sound leg and is snatched off the hurt one
    hind = wave(u, .09, 2)
    return add(p, pel=(.012 * wave(u, .34), 0, -.062 - .012 * hind), Pelvis=(-1 + 2 * hind, 2.5 * wave(u, .1), 3 * wave(u, .34)),
               Spine=(2, -2 * wave(u, .1), -2 * wave(u, .34)), Chest=(2 + 4 * dip, -1.5 * wave(u, .1), -3 * sound),
               Neck=(15 + 11 * dip, 0, 0), Head=(-3 - 8 * dip, 3 * sound, -3 * sound), Jaw=(4 + 3 * dip, 0, 0),
               Ear_L=-18, Ear_R=-18, Tail1=(-12 + 2 * hind, 3 * wave(u, .6), 0), Tail2=(-6, 4 * wave(u, .7), 0),
               Tail3=(-3, 5 * wave(u, .8), 0), UpperArm_R=(4 * max(0, -hurt), 0, 0))

def run_injured(f):
    g = RUN_INJ; u = f / g["n"]
    p = pose(**feet(u, g, {"FL": -.35, "FR": -.40, "HL": .40, "HR": .42}))
    bob = wave(u, 2 / 12)                           # high after the hind push, low over the sound foreleg
    load = max(0, wave(u, .68)) ** 2
    return add(p, pel=(.01 * wave(u, .2), 0, -.075 + .028 * bob - .01 * load), Pelvis=(7 * wave(u, .02), 0, 3 * wave(u, .15)),
               Spine=(-5 * wave(u, .05), 0, 0), Chest=(-4 * wave(u, .05) + 5 * load, 0, -4 * load),
               Neck=(14 + 8 * load + 3 * wave(u, .3), 0, 0), Head=(-9 - 7 * load, 4 * load, 0), Jaw=(14 + 4 * wave(u, .1, 1), 0, 0),
               Ear_L=-20, Ear_R=-20, Tail1=(-4 + 8 * wave(u, .35), 2 * wave(u, .5), 0), Tail2=(-2 + 6 * wave(u, .45), 0, 0),
               Tail3=(6 * wave(u, .55), 0, 0))

# ---------------------------------------------------------------- lying poses
SEEDS = dict(UpperArm_L=(52, 0, -24), UpperArm_R=(52, 0, 24), Thigh_L=(-50, 0, -22), Thigh_R=(-50, 0, 12))

# relaxed sphinx: chest square, hips rolled onto the right haunch, both hind feet forward, tail laid round
REST_POSE = pose(pel=(0, 0, -.40), Pelvis=(-2, 0, -22), Spine=(0, 0, 11), Chest=(0, 0, 11),
                 Neck=(-6, 0, 0), Head=(8, 0, 0), Jaw=3, Ear_L=-4, Ear_R=-4,
                 FL=(.19, -.49, .105, -28), FR=(-.19, -.47, .105, -28),
                 HL=(.31, .36, .085, -88), HR=(-.25, .37, .075, -88), Toe_L=62, Toe_R=62,
                 Tail1=(24, -22, 0), Tail2=(30, -30, 0), Tail3=(22, -28, 0), **SEEDS)

# downed: slumped half on its side, hips flat, legs spilled, chin on the ground
DOWN_POSE = pose(REST_POSE, pel=(-.03, 0, -.425), Pelvis=(0, 6, -50), Spine=(0, -4, 19), Chest=(0, -6, 21),
                 Neck=(25, 8, 4), Head=(-13, 6, 6), Jaw=13, Ear_L=-22, Ear_R=-22,
                 FL=(.23, -.57, .105, -24), FR=(-.27, -.58, .105, -28),
                 HL=(.44, .50, .12, -75), HR=(-.01, .76, .125, 80), Toe_L=48, Toe_R=60,
                 Thigh_L=(-40, 0, -48), Thigh_R=(20, 0, -20), UpperArm_R=(30, 0, 10), Tail1=(14, -4, 0), Tail2=(26, -8, 0), Tail3=(24, -10, 0))

def breathe(p, a):
    """a in -1..1: ribs rise and the belly follows."""
    return add(p, Spine=(-1.1 * a, 0, 0), Chest=(.9 * a, 0, 0), pel=(0, 0, .006 * a), Neck=(.5 * a, 0, 0))

def rest(f):                     # 4 s, two slow breaths, one lazy look
    u = f / 96
    look = math.sin(2 * math.pi * u)
    return add(breathe(REST_POSE, math.sin(4 * math.pi * u)), Neck=(1.5 * math.sin(2*math.pi*u), 7 * look, 0),
               Head=(0, 5 * look, 0), Ear_L=7 * max(0, math.sin(6 * math.pi * u)) ** 6, Tail3=(0, 4 * look, 0))

def downed_idle(f):              # 4 s: six shallow pants, the head heaves up once and falls back
    u = f / 96
    pant = math.sin(12 * math.pi * u)
    lift = smooth(max(0, min(1, (u - .38) / .16))) - smooth(max(0, min(1, (u - .68) / .20)))
    p = breathe(DOWN_POSE, 1.8 * pant)
    return add(p, Neck=(-34 * lift, -8 * lift, -4 * lift), Head=(4 * lift + 2 * math.sin(4*math.pi*u) * lift, -6 * lift, -6 * lift),
               Jaw=(5 * pant + 3 * lift, 0, 0), Ear_L=14 * lift, Ear_R=10 * lift, Tail3=(0, 2 * pant, 0),
               Chest=(-4 * lift, 0, 0))

# ---------------------------------------------------------------- crawl
def crawl(f):                    # 1.5 s: forelegs reach and haul in turn, hindquarters drag on the ground
    n, v = 36, .2; T = n / FPS; u = f / n
    front = {"FL": step(u, .30, .66, v, T, -.55, .19, .065, .09, 0), "FR": step(u, .80, .66, v, T, -.55, -.19, .065, .09, 0)}
    front = {k: (x, y, z + .04, -28 + 40 * (z - .065) / .09) for k, (x, y, z, _) in front.items()}
    haul = wave(u, .55, 2)
    side = wave(u, .55)          # + while the left foreleg pulls
    drag = wave(u, .70, 2)
    return pose(pel=(.02 * side, .012 * drag, -.43 + .008 * haul), Pelvis=(-5, 5 * side, -40 + 4 * side),
                Spine=(-4, -3 * side, 17), Chest=(-5 + 3 * haul, -5 * side, 18 - 5 * side),
                Neck=(10 + 6 * haul, 4 * side, 2), Head=(4 - 5 * haul, 4 * side, 3), Jaw=(11 + 3 * haul, 0, 0),
                Ear_L=-24, Ear_R=-24, **front,
                HL=(.34, .70 + .02 * drag, .11, 85), HR=(-.18, .74 + .02 * wave(u, .8, 2), .18, 60), Toe_L=62, Toe_R=62,
                Tail1=(16, 4 * side, 0), Tail2=(26, 6 * wave(u, .7), 0), Tail3=(20, 8 * wave(u, .8), 0),
                UpperArm_L=(52, 0, -24), UpperArm_R=(52, 0, 24), Thigh_L=(10, 0, -45), Thigh_R=(-5, 0, -30))

# ---------------------------------------------------------------- standing behaviour
def head_down(depth_neck, **kw):
    return pose(pel=(0, .02, -.05), Pelvis=2, Spine=5, Chest=11, Neck=depth_neck, Head=(-4, 0, 0),
                FL=(.18, -.37, .095, 0), FR=(-.18, -.30, .095, 0), Tail1=-5, **kw)

EAT_LOW = head_down(58, Ear_L=-8, Ear_R=-8)
def eat_keys():
    bite = add(EAT_LOW, Neck=4, Head=6, Jaw=17)
    grip = add(EAT_LOW, Neck=5, Head=7, Jaw=2)
    tug = add(EAT_LOW, Neck=(-13, 9, 0), Head=(-9, 8, 14), Jaw=1, pel=(0, .035, 0))
    tug2 = add(EAT_LOW, Neck=(-10, -8, 0), Head=(-6, -9, -14), Jaw=2, pel=(0, .025, 0))
    chew = lambda j, y: add(EAT_LOW, Neck=(-14, y, 0), Head=(-4, y, y), Jaw=j)
    return [(0, STAND), (8, add(head_down(26), Ear_L=4, Ear_R=4)), (18, bite), (22, grip), (28, tug), (33, grip), (38, tug2),
            (44, chew(15, 3)), (48, chew(1, -2)), (52, chew(14, -4)), (56, chew(1, 2)), (62, bite), (66, grip), (73, tug),
            (80, EAT_LOW), (96, STAND)]

def drink(f):                    # 4 s: head to the water, a run of laps, back up
    down = pose(head_down(58), Head=(4, 0, 0), Ear_L=(-10, 0, 0), Ear_R=(-10, 0, 0))
    base = hermite([(0, STAND), (20, down), (76, down), (96, STAND)], f, 96, False)
    on = smooth(max(0, min(1, (f - 20) / 5))) * smooth(max(0, min(1, (76 - f) / 5)))
    lap = .5 - .5 * math.cos(2 * math.pi * (f - 20) / 7)
    return add(base, Jaw=(13 * lap * on, 0, 0), Head=(4 * lap * on, 0, 0), Neck=(1.5 * lap * on, 0, 0),
               Tail3=(0, 3 * math.sin(2 * math.pi * f / 96), 0))

ALERT = pose(pel=(0, -.015, .006), Chest=-3, Neck=-20, Head=17, Jaw=1, Ear_L=13, Ear_R=13, Tail1=14, Tail2=8, Tail3=4,
             FL=(.165, -.33, .095, 0), FR=(-.165, -.31, .095, 0))
def alert(f):                    # frozen: only breath and the ears
    u = f / 48
    return add(breathe(ALERT, .35 * math.sin(2 * math.pi * u)), Ear_L=3 * max(0, math.sin(2 * math.pi * u)) ** 8)

# ---------------------------------------------------------------- transitions
def lifted(p, leg, dz, dp=0):
    return add(p, **{leg: (0, 0, dz, dp)})

def mix(a, b, t):
    return {k: tuple(x + (y - x) * t for x, y in zip(a[k], b[k])) for k in a}

def collapse_keys():             # hind legs give way, the rump hits and rolls, forelegs buckle, chin lands last
    flinch = pose(pel=(0, .02, -.05), Pelvis=-4, Neck=-6, Head=10, Jaw=16, Ear_L=-20, Ear_R=-20,
                  HR=(-.19, .50, .255, 0), HL=(.17, .505, .255, 0))
    sag = pose(flinch, pel=(-.03, .06, -.22), Pelvis=(-17, 0, -10), Spine=(3, 0, 3), Chest=(5, 0, 3), Neck=-2, Head=6,
               HL=(.28, .46, .20, -45), HR=(-.22, .50, .18, -50), Toe_L=25, Toe_R=28, Tail1=18, Thigh_L=(-30, 0, -20), Thigh_R=(-30, 0, 8))
    rump = pose(DOWN_POSE, pel=(-.04, .06, -.38), Pelvis=(-17, 4, -38), Spine=(-2, -2, 12), Chest=(4, -3, 12),
                Neck=2, Head=4, Jaw=14, FL=(.18, -.43, .10, -8), FR=(-.22, -.38, .10, -12),
                HL=(.40, .46, .13, -65), HR=(-.26, .72, .19, 55), Toe_L=40, Toe_R=85,
                UpperArm_L=(35, 0, -10), UpperArm_R=(28, 0, 10), Tail1=24, Tail2=(20, 0, 0))
    chest = pose(DOWN_POSE, pel=(-.03, .01, -.42), Neck=(6, 4, 0), Head=2, Jaw=16)
    thud = add(DOWN_POSE, Neck=7, Head=5, Jaw=4)
    return [(0, STAND), (4, flinch), (10, sag), (14, lifted(mix(sag, rump, .5), "HR", .09, -25)), (17, rump), (25, chest), (32, thud), (36, add(DOWN_POSE, Neck=-3)),
            (42, downed_idle(0))]

def lie_down_keys():             # look down, rock back, elbows to the ground, hindquarters fold and settle
    look = pose(pel=(0, .015, -.03), Neck=22, Head=4, Pelvis=2)
    bow = pose(pel=(0, .0, -.17), Pelvis=8, Spine=5, Chest=9, Neck=6, Head=-2,
               FL=(.17, -.50, .075, -18), FR=(-.17, -.42, .095, 0), UpperArm_L=(35, 0, -5), UpperArm_R=(25, 0, 5))
    elbows = pose(REST_POSE, pel=(0, .02, -.29), Pelvis=(7, 0, -5), Spine=(2, 0, 3), Chest=(1, 0, 3), Neck=-6, Head=4,
                  HL=(.21, .50, .22, -12), HR=(-.21, .50, .22, -12), Toe_L=8, Toe_R=8, Thigh_L=(-25, 0, -12), Thigh_R=(-25, 0, 8),
                  Tail1=(6, 0, 0), Tail2=(10, 0, 0), Tail3=(8, 0, 0))
    fold = pose(REST_POSE, pel=(0, .01, -.385), Pelvis=(1, 0, -17), Spine=(0, 0, 8), Chest=(0, 0, 9), Neck=2, Head=5,
                HL=(.30, .42, .13, -70), HR=(-.25, .43, .12, -70), Toe_L=48, Toe_R=48)
    return [(0, STAND), (7, look), (10, lifted(mix(look, bow, .45), "FL", .05, 20)), (17, bow), (21, lifted(mix(bow, elbows, .5), "FR", .04, 10)),
            (27, elbows), (36, fold), (46, rest(0))]

def stand_up_keys():             # head up, forelegs push the chest up, hindquarters drive, settle
    ready = add(REST_POSE, Neck=-9, Head=5, Ear_L=8, Ear_R=8, pel=(0, -.015, .01))
    prop = pose(pel=(0, .05, -.31), Pelvis=(-15, 0, -9), Spine=(-4, 0, 5), Chest=(-5, 0, 4), Neck=0, Head=2,
                FL=(.17, -.47, .09, -5), FR=(-.17, -.51, .075, -16),
                HL=(.26, .46, .145, -62), HR=(-.23, .47, .14, -62), Toe_L=40, Toe_R=40,
                UpperArm_L=(25, 0, -5), UpperArm_R=(30, 0, 5), Thigh_L=(-45, 0, -18), Thigh_R=(-45, 0, 10), Tail1=24, Tail2=14)
    drive = pose(pel=(0, .0, -.15), Pelvis=-3, Spine=1, Chest=2, Neck=8, Head=-2,
                 FL=(.16, -.36, .095, 0), FR=(-.16, -.38, .095, 0), HL=(.18, .50, .265, -12), HR=(-.18, .50, .265, -12),
                 Toe_L=6, Toe_R=6, Tail1=8)
    rise = pose(pel=(0, 0, -.03), Neck=4, Head=0)
    return [(0, rest(0)), (6, ready), (14, prop), (21, drive), (27, rise), (32, STAND)]

# ---------------------------------------------------------------- leg bite
def leg_bite_keys():
    """Low lunge to a person's shin: jaws gape, the head rolled so they straddle an upright leg, clamp, worry it, let go.
    Jaws close on frame 13 and hold to frame 25 with the mouth about 0.92 m ahead and 0.31 m up
    (AnimalField.LegMouth). Reference: dogs' grip-and-shake bite, forequarters crouched, hind feet planted."""
    planted = dict(FL=(.19, -.50, .095, 0), FR=(-.19, -.42, .095, 0))
    coil = pose(pel=(0, .05, -.09), Pelvis=-3, Spine=3, Chest=5, Neck=14, Head=-4, Jaw=12, Ear_L=-18, Ear_R=-18, Tail1=8)
    gape = pose(pel=(0, -.05, -.12), Pelvis=-2, Spine=5, Chest=10, Neck=27, Head=(-15, 0, 65), Jaw=25,
                Ear_L=-22, Ear_R=-22, Tail1=14, Tail2=6, **planted)
    clamp = add(gape, Neck=3, Head=2, Jaw=-20)
    shake = lambda s: add(clamp, Neck=(-1, 4 * s, 0), Head=(-1, 5 * s, 7 * s), Spine=(0, -2 * s, 0), pel=(.008 * s, .012, 0),
                          Tail1=(0, -6 * s, 0))
    release = add(gape, Neck=-6, Jaw=-3, pel=(0, .03, .02))
    return [(0, STAND), (5, coil), (8, lifted(lifted(mix(coil, gape, .6), "FL", .07, 25), "FR", .03, 10)), (10, gape),
            (13, clamp), (16, shake(1)), (19, shake(-1)), (22, shake(.8)), (25, clamp), (28, release),
            (32, lifted(mix(release, STAND, .6), "FL", .05, 18)), (36, STAND)]

# name -> (last frame, loop, sampler or key list)
CLIPS = {
    "LegBite": (36, False, leg_bite_keys),
    "WalkInjured": (24, True, walk_injured), "RunInjured": (14, True, run_injured), "Crawl": (36, True, crawl),
    "Collapse": (42, False, collapse_keys), "DownedIdle": (96, True, downed_idle),
    "Eat": (96, True, eat_keys), "Drink": (96, True, drink), "LieDown": (46, False, lie_down_keys),
    "Rest": (96, True, rest), "StandUp": (32, False, stand_up_keys), "Alert": (48, True, alert),
}
GAITS = {"WalkInjured": WALK_INJ, "RunInjured": RUN_INJ,
         "Crawl": dict(n=36, speed=.2, legs={"FL": (.30, .66), "FR": (.80, .66)})}
GROUNDED = {"Crawl", "DownedIdle", "Rest", "Collapse", "LieDown", "StandUp"}   # body meets the ground

# ---------------------------------------------------------------- apply and bake
def local(bone, pyr):
    """Rotation given about armature axes (rest orientation) as the bone's own basis quaternion."""
    rest = rig.data.bones[bone].matrix_local.to_quaternion()
    q = Euler([math.radians(v) for v in (pyr[0], pyr[2], pyr[1])], 'XYZ').to_quaternion()
    return rest.inverted() @ q @ rest

def rest_vec(bone, v):
    return rig.data.bones[bone].matrix_local.to_3x3().inverted() @ Vector(v)

prev = {}
def apply(p, frame):
    pb = rig.pose.bones
    def rot(b, q):
        e = q.to_euler('XYZ', prev[b]) if b in prev else q.to_euler('XYZ')
        prev[b] = e; pb[b].rotation_euler = e; pb[b].keyframe_insert("rotation_euler", frame=frame, group=b)
    def loc(b, v):
        pb[b].location = v; pb[b].keyframe_insert("location", frame=frame, group=b)
    rot("Root", local("Root", p["root"])); loc("Root", (0, 0, 0))
    rot("Pelvis", local("Pelvis", p["Pelvis"])); loc("Pelvis", rest_vec("Pelvis", p["pel"]))
    for b in FK: rot(b, local(b, p[b]))
    for k, b in LEGS.items():
        x, y, z, pitch = p[k]
        loc(b, rest_vec(b, Vector((x, y, z)) - Vector(REST[k]))); rot(b, local(b, (pitch, 0, 0)))

def bake(name):
    n, loop, src = CLIPS[name]
    ad = rig.animation_data
    old = bpy.data.actions.get("Wolf_" + name)
    for t in list(ad.nla_tracks):
        if t.name == name: ad.nla_tracks.remove(t)
    if old: bpy.data.actions.remove(old)
    act = bpy.data.actions.new("Wolf_" + name); act.use_fake_user = True
    ad.action = act; prev.clear()
    keys = src() if src.__name__.endswith("_keys") else None
    for f in range(n + 1):
        g = f % n if loop else f
        apply(hermite(keys, g, n, loop) if keys else src(g), f)
    ad.action = None
    track = ad.nla_tracks.new(); track.name = name
    strip = track.strips.new(name, 0, act); strip.name = name
    if hasattr(strip, "action_slot") and not strip.action_slot: strip.action_slot = act.slots[0]
    track.mute = True

def play(name):
    ad = rig.animation_data; a = bpy.data.actions["Wolf_" + name]
    ad.action = a; ad.action_slot = a.slots[0]

def reset():
    for p in rig.pose.bones: p.location = (0, 0, 0); p.rotation_euler = (0, 0, 0)

# ---------------------------------------------------------------- checks
CHAINS = [("UpperArm", "Forearm", "PawCtl"), ("Thigh", "Shin", "FootCtl")]

def check(name):
    n = CLIPS[name][0] if name in CLIPS else int(bpy.data.actions["Wolf_" + name].frame_range[1])
    play(name)
    sc = bpy.context.scene; pb = rig.pose.bones
    zmin, reach, flex, slide, jump = 9, (0, ""), {}, 0, (0, "")
    before = {}; tracks = {k: [] for k in LEGS}
    for f in range(n + 1):
        sc.frame_set(f); dg = bpy.context.evaluated_depsgraph_get()
        me = mesh.evaluated_get(dg).to_mesh()
        low = min(v.co.z for v in me.vertices); zmin = min(zmin, low)
        if os.environ.get("WOLF_DEBUG") == name and f % 3 == 0:
            v = min(me.vertices, key=lambda v: v.co.z)
            print("  f%d low %.3f at %s" % (f, low, mesh.vertex_groups[max(v.groups, key=lambda g: g.weight).group].name))
        for upper, lower, ctl in CHAINS:
            for s in ".L", ".R":
                a, b, c = pb[upper + s].head, pb[lower + s].head, pb[lower + s].tail
                err = (c - pb[ctl + s].head).length
                if err > reach[0]: reach = (err, "%s%s f%d" % (lower, s, f))
                ang = math.degrees((b - a).angle(c - b)); flex[lower] = max(flex.get(lower, 0), ang)
        for k, b in LEGS.items(): tracks[k].append(pb[b.replace("Ctl", "").replace("Foot", "Foot")].head.copy() if False else pb[b].head.copy())
        for b in pb:
            if b.name.endswith(("Ctl.L", "Ctl.R")): continue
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
                a, b = (f / n - touch) % 1, (f / n - touch) % 1 + 1 / n
                if b <= duty:
                    d = tracks[k][f + 1] - tracks[k][f]
                    slide = max(slide, abs(d.y - g["speed"] / FPS), abs(d.z), abs(d.x))
    ad = rig.animation_data; ad.action = None
    print("CHECK %-12s frames %3d  minZ %+.3f  reachErr %.3f %-16s flex %s  slide %.4f  maxStep %.0f %s" % (
        name, n, zmin, reach[0], reach[1], {k: round(v) for k, v in flex.items()}, slide, jump[0], jump[1]))

def world(name, frame):
    play(name); bpy.context.scene.frame_set(frame)
    out = {b.name: b.matrix.copy() for b in rig.pose.bones if b.bone.use_deform}
    rig.animation_data.action = None
    return out

def seam(a, fa, b, fb):
    x, y = world(a, fa), world(b, fb)
    d = max((x[k].translation - y[k].translation).length for k in x)
    print("SEAM %s:%d -> %s:%d  %.4f m" % (a, fa, b, fb, d))

# ---------------------------------------------------------------- review sheets
def sheets(out, names):
    import numpy as np
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'TEXTURE'
    sc.render.resolution_x, sc.render.resolution_y = 360, 240
    sc.render.film_transparent = False
    sc.world = sc.world or bpy.data.worlds.new("w"); sc.display.shading.background_type = 'VIEWPORT'
    sc.display.shading.background_color = (.28, .3, .34)
    bpy.ops.mesh.primitive_plane_add(size=.01); floor = bpy.context.object
    floor.scale = (200, 350, 1); floor.color = (.2, .16, .1, 1)
    floor.location.z = -.004
    mat = bpy.data.materials.new("floor"); img = bpy.data.images.new("floorimg", 4, 4); img.pixels = [.22, .2, .16, 1] * 16
    mat.use_nodes = True; tex = mat.node_tree.nodes.new("ShaderNodeTexImage"); tex.image = img
    mat.node_tree.nodes.active = tex; floor.data.materials.append(mat)
    cam = bpy.data.cameras.new("rev"); cam.type = 'ORTHO'; cam.ortho_scale = 2.35
    co = bpy.data.objects.new("rev", cam); sc.collection.objects.link(co); sc.camera = co
    views = {"side": (1, 0, 0), "quarter": (.75, -.7, .45), "back": (-.65, .75, .5), "top": (0.001, 0, 1)}
    os.makedirs(out, exist_ok=True)
    for name in names:
        n = CLIPS[name][0]; play(name)
        frames = [round(i * n / 8) for i in range(8 if CLIPS[name][1] else 9)]
        rows = []
        for v, d in views.items():
            d = Vector(d).normalized(); co.location = Vector((0, 0, .45)) + d * 6
            co.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
            if v == "top": co.rotation_euler = (0, 0, math.pi / 2)
            row = []
            for f in frames:
                sc.frame_set(f); sc.render.filepath = os.path.join(out, "_t.png"); bpy.ops.render.render(write_still=True)
                im = bpy.data.images.load(sc.render.filepath, check_existing=False)
                a = np.array(im.pixels[:], dtype=np.float32).reshape(240, 360, 4); bpy.data.images.remove(im)
                a[:, :2] = (0, 0, 0, 1); a[:2] = (0, 0, 0, 1); row.append(a)
            rows.append(row)
        # four frames per line, one block of lines per view
        blocks = []
        for row in rows:
            while len(row) % 3: row.append(np.zeros_like(row[0]))
            for i in range(0, len(row), 3): blocks.append(np.concatenate(row[i:i + 3], axis=1))
        per = len(blocks) // len(views)
        for part, pair in (("a", ("side", "quarter")), ("b", ("back", "top"))):
            idx = [list(views).index(v) for v in pair]
            sel = [b for i in idx for b in blocks[i * per:(i + 1) * per]]
            sheet = np.concatenate(sel[::-1], axis=0)
            im = bpy.data.images.new("s", sheet.shape[1], sheet.shape[0], alpha=True)
            im.pixels = sheet.ravel(); im.filepath_raw = os.path.join(out, "%s_%s.png" % (name, part)); im.file_format = 'PNG'; im.save()
            bpy.data.images.remove(im)
        rig.animation_data.action = None
        print("SHEET", name, frames)

def export(path):
    ad = rig.animation_data; ad.action = None; reset()
    for t in ad.nla_tracks: t.mute = False
    bpy.ops.object.select_all(action='DESELECT')
    rig.select_set(True); mesh.select_set(True); bpy.context.view_layer.objects.active = rig
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'},
        apply_scale_options='FBX_SCALE_ALL', add_leaf_bones=False, use_armature_deform_only=True,
        bake_anim=True, bake_anim_use_nla_strips=True, bake_anim_use_all_actions=False,
        bake_anim_simplify_factor=0.0, path_mode='COPY', embed_textures=True)
    for t in ad.nla_tracks: t.mute = True

def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out = args[args.index("--sheets") + 1] if "--sheets" in args else None
    names = [a for a in args if a in CLIPS] or list(CLIPS)
    bpy.context.scene.render.fps = FPS
    ad = rig.animation_data; ad.action = None
    for t in ad.nla_tracks: t.mute = True
    for name in CLIPS: reset(); bake(name)
    reset()
    for name in names: check(name); reset()
    check("Idle"); check("Walk"); check("Death")
    for s in [("Collapse", 42, "DownedIdle", 0), ("LieDown", 46, "Rest", 0), ("StandUp", 0, "Rest", 0), ("StandUp", 32, "Idle", 0),
              ("LieDown", 0, "Idle", 0), ("Collapse", 0, "Idle", 0), ("Eat", 0, "Idle", 0), ("Drink", 96, "Idle", 0)]:
        seam(*s)
    reset()
    if "--save" in args:
        ad.action = None; reset(); bpy.ops.wm.save_mainfile(); print("SAVED")
    if "--export" in args:
        path = os.path.join(os.path.dirname(bpy.data.filepath), "Wolf_PS1.fbx"); export(path); print("EXPORTED", path)
    if out: sheets(out, names)   # last: it adds a floor and camera that must not be saved

main()
