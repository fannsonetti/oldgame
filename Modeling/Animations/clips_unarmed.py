"""Unarmed archetype: relaxed idle, guard (ready) idle, transitions, left jab, right cross. 30 fps, male Avg scale.
Reference: basic boxing/brawling mechanics. The jab is a fast lead-hand snap with a small shoulder turn; the cross is
driven from the rear foot (heel pivots), the hips and chest turn through, and the rear shoulder carries the fist. The
non-punching hand stays as a guard at the cheek. Fists end palm-down (about 80 deg pronation) at full extension.

fk = (upper arm dir, forearm dir, pronation, wrist flexion, ulnar dev); stance shared with Swing1H."""
import math
from clips_club import LEAD, REAR, CASUAL, MID, step

FIST = (115, 60, 25)
LOOSE = (30, 15, 5)
FISTED = dict(curl=FIST)

# guard: lead (left) fist forward at chin height, rear (right) fist by the right cheek, elbows down and in
GUARD_L = dict(FISTED, guard=True, fk=((0.2, -0.5, -0.84), (-0.3, -0.6, 0.74), 10, 0, 0), shrug=(3, 6))
GUARD_R = dict(FISTED, guard=True, fk=((-0.35, -0.5, -0.8), (0.3, -0.6, 0.74), 10, 0, 0), shrug=(3, 4))
HANG_L = dict(curl=LOOSE, fk=((0.2, -0.06, -1), (0.16, -0.35, -1), 0, 0, 0))
HANG_R = dict(curl=LOOSE, fk=((-0.2, -0.06, -1), (-0.16, -0.35, -1), 0, 0, 0))


READY_YAW = -21   # total pelvis+spine+chest yaw of the guard idle; guard arm directions are authored for it


def turned(arm, yaw):
    """The same guard arm carried round with the chest: rotate its fk directions by (chest yaw - READY_YAW)."""
    a = math.radians(yaw - READY_YAW); c, s = math.cos(a), math.sin(a)
    rz = lambda v: (v[0] * c - v[1] * s, v[0] * s + v[1] * c, v[2])
    u, f, *rest = arm['fk']
    return dict(arm, fk=(rz(u), rz(f), *rest))


def ready(b=0.0):
    return dict(hips=(0, 0.015, -0.055 - 0.006 * b), pelvis=(-16, 3, 0), spine=(-3, 4 + .8 * b, 0), chest=(-2, 3 + .8 * b, 0),
                look=(0, -4), feet={'L': LEAD, 'R': REAR},
                L=dict(GUARD_L, fk=((0.2, -0.5, -0.84), (-0.3, -0.6, 0.74 + .02 * b), 10, 0, 0)), R=dict(GUARD_R))


def relaxed(b=0.0):
    return dict(hips=(0, 0, -0.012 - 0.005 * b), pelvis=(-6, 0, 0), spine=(-1, 1 + .6 * b, 0), chest=(-1, 1 + .6 * b, 0),
                look=(0, -2), feet={'L': LEAD, 'R': CASUAL}, L=dict(HANG_L), R=dict(HANG_R))


def k(hips, pelvis, spine, chest, L, R, heel=0, pivot=0, look=(0, -4)):
    yaw = pelvis[0] + spine[0] + chest[0]
    L = turned(L, yaw) if L.get('guard') else L
    R = turned(R, yaw) if R.get('guard') else R
    return dict(hips=hips, pelvis=pelvis, spine=spine, chest=chest, look=look,
                feet={'L': LEAD, 'R': REAR + (heel, pivot)}, L=L, R=R)


CLIPS = {
    'Unarmed_Idle_Relaxed': dict(loop=True, keys=[(0, relaxed(0)), (45, relaxed(1)), (90, relaxed(0))]),
    'Unarmed_Idle_Ready': dict(loop=True, keys=[(0, ready(0)), (30, ready(1)), (60, ready(0))]),
    # relaxed -> guard (12 frames): weight onto the left foot, right foot steps back, fists come up
    'Unarmed_Relaxed_To_Ready': dict(loop=False, keys=[
        (0, relaxed(0)),
        (3, step((0.035, -0.01, -0.03), (-8, 1, 1), (-2, 2, 0), (-2, 2, 0),
                 dict(FISTED, fk=((-0.25, -0.25, -0.95), (-0.05, -0.75, -0.2), 0, 0, 0)),
                 dict(FISTED, fk=((0.25, -0.3, -0.92), (0.05, -0.8, -0.1), 0, 0, 0)), CASUAL)),
        (6, step((0.04, 0.0, -0.045), (-12, 2, 1), (-2, 3, 0), (-2, 3, 0), dict(GUARD_R), dict(GUARD_L), MID + (0, 0, 0.05))),
        (9, step((0.01, 0.015, -0.058), (-16, 3, 0), (-3, 4, 0), (-2, 3, 0), dict(GUARD_R), dict(GUARD_L), REAR)),
        (12, ready(0)),
    ]),
    # guard -> relaxed (18 frames): fists open and drop, right foot steps up beside the left
    'Unarmed_Ready_To_Relaxed': dict(loop=False, keys=[
        (0, ready(0)),
        (5, step((0.035, 0.0, -0.05), (-12, 2, 1), (-2, 3, 0), (-2, 3, 0),
                 dict(curl=(70, 40, 15), fk=((-0.25, -0.25, -0.95), (-0.05, -0.75, -0.25), 0, 0, 0)),
                 dict(curl=(70, 40, 15), fk=((0.25, -0.3, -0.92), (0.05, -0.8, -0.2), 0, 0, 0)), REAR)),
        (9, step((0.04, -0.005, -0.035), (-9, 1, 1), (-2, 2, 0), (-2, 2, 0),
                 dict(curl=LOOSE, fk=((-0.26, -0.14, -1), (-0.21, -0.5, -0.9), 0, 0, 0)),
                 dict(curl=LOOSE, fk=((0.26, -0.14, -1), (0.21, -0.5, -0.9), 0, 0, 0)), MID + (0, 0, 0.04))),
        (13, step((0.015, 0.0, -0.016), (-7, 0, 0), (-1, 1, 0), (-1, 1, 0), dict(HANG_R), dict(HANG_L), CASUAL)),
        (18, relaxed(0)),
    ]),
    # left jab (16 frames): small shoulder turn right, the lead fist snaps straight out and back; right fist guards
    'Unarmed_Attack_JabL': dict(loop=False, keys=[
        (0, ready(0)),
        # 2 the lead shoulder starts forward, fist begins to travel, weight shifts slightly forward
        (2, k((0.01, -0.005, -0.058), (-19, 4, 0), (-6, 4, 0), (-4, 3, 0),
              dict(FISTED, fk=((0.15, -0.75, -0.65), (-0.2, -0.85, 0.5), 40, 0, 0), shrug=(3, 9)), dict(GUARD_R))),
        # 5 contact: arm long (elbow ~10 deg), fist palm-down at head height straight ahead
        (5, k((0.02, -0.03, -0.06), (-24, 5, 0), (-10, 4, 0), (-8, 3, 0),
              dict(FISTED, fk=((-0.38, -0.92, 0.0), (-0.38, -0.9, 0.2), 80, 0, 0), shrug=(4, 13)), dict(GUARD_R))),
        # 8 retract along the same line, elbow drops back in
        (8, k((0.012, -0.01, -0.058), (-19, 4, 0), (-6, 4, 0), (-4, 3, 0),
              dict(FISTED, fk=((0.15, -0.72, -0.68), (-0.2, -0.75, 0.6), 30, 0, 0), shrug=(3, 8)), dict(GUARD_R))),
        (12, ready(0.3)),
        (16, ready(0)),
    ]),
    # right cross (22 frames): rear foot drives and pivots, hips then chest turn left, rear shoulder carries the fist
    'Unarmed_Attack_CrossR': dict(loop=False, keys=[
        (0, ready(0)),
        # 3 load: weight settles on the rear leg, hips coil a little right
        (3, k((-0.015, 0.03, -0.065), (-22, 3, 0), (-4, 4, 0), (-3, 3, 0), dict(GUARD_L), dict(GUARD_R))),
        # 5 drive: rear heel lifts and pivots, hips open first, fist starts out with the elbow behind it
        (5, k((0.0, 0.0, -0.065), (-2, 4, 0), (-2, 4, 0), (-2, 3, 0), dict(GUARD_L),
              dict(FISTED, fk=((-0.1, -0.7, -0.7), (0.25, -0.8, 0.45), 40, 0, 0), shrug=(3, 6)), heel=12, pivot=12)),
        # 7 contact: weight onto the front leg, chest square-left, rear arm long, fist palm-down straight ahead
        (7, k((0.03, -0.045, -0.07), (16, 5, 0), (8, 4, 0), (6, 3, 0), dict(GUARD_L),
              dict(FISTED, fk=((0.3, -0.95, 0.03), (0.25, -0.94, 0.22), 80, 0, 0), shrug=(4, 14)), heel=24, pivot=24)),
        # 11 retract: hips come back, fist returns along the line toward the cheek
        (11, k((0.015, -0.015, -0.065), (2, 4, 0), (0, 4, 0), (0, 3, 0), dict(GUARD_L),
               dict(FISTED, fk=((-0.1, -0.65, -0.75), (0.3, -0.7, 0.65), 30, 0, 0), shrug=(3, 6)), heel=12, pivot=12)),
        (16, k((0.0, 0.01, -0.058), (-13, 3, 0), (-3, 4, 0), (-2, 3, 0), dict(GUARD_L), dict(GUARD_R), heel=3, pivot=3)),
        (22, ready(0)),
    ]),
}
