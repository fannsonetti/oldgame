"""Thrust2H archetype (Spear, Harpoon): relaxed staff carry, two-handed guard, transitions, thrust.
30 fps, male Avg scale. References: spear training photographs (see Weapons/HANDLING.md) and two-handed spear basics:
rear hand at the hip drives, front hand guides; the stance is side-on (left shoulder toward the target) so the front
hand can reach the shaft; the point stays on the target line; the thrust comes from the rear leg and a forward lean,
with both hands keeping their spacing on the shaft.

The spear grip (origin) is the rear hand; the front hand is a support grip 0.37 m up the shaft, re-solved on every frame
between support keys. Relaxed: the spear is carried like a staff, point up and slightly forward, butt beside the foot.
Feet: (x, y, yaw, heel, pivot about the ball, lift). The lead foot stays square (no pivot)."""
import clips_club as cc
from clips_club import LEAD, REAR, CASUAL, OPEN, HANG

MID = tuple((a + b) / 2 for a, b in zip(CASUAL, REAR))
SIDE_L = LEAD                                                  # lead foot square (was pivoted 15 deg)
STAFF = dict(fk=((-0.25, -0.12, -1), (-0.15, -0.9, -0.4), -15, 0, 0))   # staff carry at the right side
REAR_HAND = dict(palm=(0.88, 0.21, 1.4), pole=(0.23, 1.64, -0.42), roll_free=90)   # elbow back, close to the ribs
SUPPORT = dict(support=0.37, palm=(-1.24, 0.4, 0), pole=(0, 0.2, -1.42), roll_free=90, shrug=(3, 10))
AIM = (0, -0.99, 0.2)                                        # point straight ahead, slightly up


def line(y):
    """Rear-hand grip on the thrust line: moving it only slides the spear along its own shaft."""
    return (-0.28, y, 0.90 - (y + 0.08) * AIM[2] / -AIM[1])


def rear(grip, shaft=AIM, shrug=(0, 0)):
    return dict(REAR_HAND, grip=grip, shaft=shaft, shrug=shrug)


def k(hips, pelvis, spine, chest, R, L, lfoot=SIDE_L, rfoot=REAR, look=(0, -3)):
    return dict(hips=hips, pelvis=pelvis, spine=spine, chest=chest, look=look, feet={'L': lfoot, 'R': rfoot}, R=R, L=L)


def ready(b=0.0):
    return k((0, 0.015, -0.06 - 0.006 * b), (-30, 3, 0), (-10, 3 + .8 * b, 0), (-9, 3 + .8 * b, 0),
             rear(line(-0.08)), dict(SUPPORT))


def relaxed(b=0.0):
    s = cc.relaxed(b); s['R'] = dict(STAFF); return s


CLIPS = {
    'Thrust2H_Idle_Relaxed': dict(loop=True, keys=[(0, relaxed(0)), (45, relaxed(1)), (90, relaxed(0))]),
    'Thrust2H_Idle_Ready': dict(loop=True, keys=[(0, ready(0)), (30, ready(1)), (60, ready(0))]),
    # relaxed -> guard (16 frames): weight onto the left foot, the spear tips forward and down while the free hand
    #   comes to meet it; the right foot steps back and the lead foot pivots side-on; the hands settle on the shaft
    'Thrust2H_Relaxed_To_Ready': dict(loop=False, keys=[
        (0, relaxed(0)),
        (4, k((0.035, -0.01, -0.03), (-8, 1, 1), (-3, 2, 0), (-3, 2, 0),
              rear((-0.32, -0.22, 1.02), (0.15, -0.6, 0.78)), dict(OPEN, fk=((0.2, -0.3, -0.95), (0.0, -0.8, -0.3), 10, 0, 0)),
              lfoot=LEAD + (0, -5), rfoot=CASUAL)),
        (8, k((0.04, 0.0, -0.045), (-20, 2, 1), (-7, 3, 0), (-6, 3, 0), rear((-0.29, -0.14, 0.96), (0.08, -0.92, 0.37)),
              dict(SUPPORT), lfoot=LEAD + (0, -10), rfoot=MID + (0, 0, 0.05))),
        (12, k((0.01, 0.015, -0.058), (-29, 3, 0), (-10, 3, 0), (-9, 3, 0), rear(line(-0.09)), dict(SUPPORT))),
        (16, ready(0)),
    ]),
    # guard -> relaxed (20 frames): the front hand lets go, the spear is lifted upright while the right foot steps up
    'Thrust2H_Ready_To_Relaxed': dict(loop=False, keys=[
        (0, ready(0)),
        (4, k((0.03, 0.005, -0.055), (-22, 2, 1), (-8, 3, 0), (-7, 3, 0), rear((-0.29, -0.12, 0.97), (0.1, -0.9, 0.42)),
              dict(SUPPORT))),
        (9, k((0.04, -0.005, -0.035), (-9, 1, 1), (-3, 2, 0), (-3, 2, 0), rear((-0.32, -0.22, 1.02), (0.15, -0.6, 0.78)),
              dict(OPEN, fk=((0.22, -0.2, -0.97), (0.1, -0.6, -0.8), 5, 0, 0)), lfoot=LEAD + (0, -5), rfoot=MID + (0, 0, 0.04))),
        (14, k((0.015, 0.0, -0.016), (-7, 0, 0), (-1, 1, 0), (-1, 1, 0), dict(fk=((-0.29, -0.14, -1), (-0.17, -0.9, -0.4), -15, 0, 0)),
               dict(HANG), lfoot=LEAD, rfoot=CASUAL)),
        (20, relaxed(0)),
    ]),
    # thrust (26 frames): draw back, then drive the point straight down the target line from the rear leg and a forward
    #   lean, hands keeping their spacing; hold briefly; withdraw along the same line
    'Thrust2H_Attack_Thrust': dict(loop=False, keys=[
        (0, ready(0)),
        # 5 DRAW: weight back onto the rear leg, the spear draws back along its line
        (5, k((-0.02, 0.04, -0.065), (-33, 0, 0), (-11, 1, 0), (-10, 1, 0), rear(line(0.01)), dict(SUPPORT))),
        # 9 CONTACT: rear foot drives (heel lifts and pivots), hips forward, torso leans in; point at chest height dead ahead
        (9, k((0.02, -0.07, -0.085), (-28, 6, 0), (-10, 5, 0), (-9, 4, 0), rear(line(-0.25)),
              dict(SUPPORT), rfoot=REAR + (18, 18))),
        # 12 hold the extension a moment (decelerating, no wobble)
        (12, k((0.018, -0.065, -0.083), (-28, 6, 0), (-10, 5, 0), (-9, 4, 0), rear(line(-0.23)),
               dict(SUPPORT), rfoot=REAR + (16, 16))),
        # 18 withdraw: weight comes back, the spear slides back along the line
        (18, k((0.0, 0.0, -0.065), (-30, 3, 0), (-10, 3, 0), (-9, 3, 0), rear(line(-0.06)), dict(SUPPORT),
               rfoot=REAR + (4, 4))),
        (26, ready(0)),
    ]),
}
