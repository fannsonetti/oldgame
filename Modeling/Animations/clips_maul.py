"""Overhead2H archetype (Stone Maul): relaxed shoulder carry, two-handed upright guard, transitions, overhead strike.
30 fps, male Avg scale. References: two-handed sledgehammer swing (see Weapons/HANDLING.md) and the common way a heavy
hammer is carried: the haft over the shoulder with the head resting behind it. Strike: the maul is raised high in front,
the weight goes back, then the torso folds forward and the knees give as the hands pull the head over and down; high
head inertia means a slow recovery.

Grip: right hand at the grip wrap (origin), left hand a support grip 0.26 m up the haft (re-solved every frame between
support keys). The hammer grip holds the haft nearly at right angles to the forearm, so at impact the hands are low and
in front (belly height) and the head lands about 1.1 m ahead at ~0.9 m.
Relaxed: haft over the right shoulder (5+ cm above it), hand at the front of the shoulder, head resting behind."""
import clips_club as cc
from clips_club import LEAD, REAR, CASUAL, MID, OPEN, HANG

SHOULDER = dict(fk=((-0.25, -0.3, -0.92), (0.1, -0.8, 0.6), -20, 0, 0))
SUPPORT = dict(support=0.26, palm=(-1, 0, 0), pole=(1, 0.2, -0.6), roll_free=90, shrug=(4, 12))
HAND = dict(palm=(1, 0, 0), pole=(-0.8, 0.2, -0.6), roll_free=90)


def r(grip, shaft, **kw):
    return dict(HAND, grip=grip, shaft=shaft, **kw)


def k(hips, pelvis, spine, chest, R, L, rfoot=REAR, look=(0, -3)):
    return dict(hips=hips, pelvis=pelvis, spine=spine, chest=chest, look=look, feet={'L': LEAD, 'R': rfoot}, R=R, L=L)


def ready(b=0.0):
    return k((0, 0.015, -0.06 - 0.006 * b), (-12, 3, 0), (-3, 3 + .8 * b, 0), (-2, 3 + .8 * b, 0),
             r((-0.06, -0.40, 1.05 - 0.006 * b), (0.15, -0.2, 0.97)), dict(SUPPORT))


def relaxed(b=0.0):
    s = cc.relaxed(b); s['R'] = dict(SHOULDER); return s


UPRIGHT = r((-0.20, -0.35, 1.25), (0.0, 0.15, 1))     # maul held upright outside the right shoulder

CLIPS = {
    'Overhead2H_Idle_Relaxed': dict(loop=True, keys=[(0, relaxed(0)), (45, relaxed(1)), (90, relaxed(0))]),
    'Overhead2H_Idle_Ready': dict(loop=True, keys=[(0, ready(0)), (30, ready(1)), (60, ready(0))]),
    # relaxed -> ready (18 frames): the maul is lifted off the shoulder and brought upright in front, the free hand
    #   takes the haft, the right foot steps back into the stance
    'Overhead2H_Relaxed_To_Ready': dict(loop=False, keys=[
        (0, relaxed(0)),
        (6, dict(cc.relaxed(0), hips=(0.03, -0.005, -0.03), pelvis=(-8, 1, 1), R=r((-0.19, -0.42, 1.30), (0.0, 0.15, 1)),
                 L=dict(OPEN, fk=((0.24, -0.25, -0.94), (0.16, -0.8, -0.1), 10, 0, 0)))),
        (10, k((0.04, 0.0, -0.045), (-10, 2, 1), (-3, 3, 0), (-2, 3, 0), r((-0.08, -0.38, 1.12), (0.1, -0.1, 0.99)),
               dict(SUPPORT), rfoot=MID + (0, 0, 0.05))),
        (14, k((0.01, 0.015, -0.058), (-12, 3, 0), (-3, 3, 0), (-2, 3, 0), r((-0.06, -0.40, 1.06), (0.15, -0.2, 0.97)), dict(SUPPORT))),
        (18, ready(0)),
    ]),
    # ready -> relaxed (22 frames): the left hand lets go, the maul goes back up onto the shoulder, the right foot steps up
    'Overhead2H_Ready_To_Relaxed': dict(loop=False, keys=[
        (0, ready(0)),
        (5, k((0.03, 0.005, -0.055), (-10, 2, 1), (-3, 3, 0), (-2, 3, 0), r((-0.08, -0.38, 1.12), (0.1, -0.1, 0.99)), dict(SUPPORT))),
        # 7 the left hand lets go and moves out to the left first, clear of the right arm
        (7, k((0.035, 0.0, -0.045), (-9, 2, 1), (-3, 3, 0), (-2, 3, 0), r((-0.1, -0.37, 1.18), (0.05, 0.0, 1)),
              dict(OPEN, fk=((0.3, -0.25, -0.92), (0.28, -0.85, -0.3), 5, 0, 0)))),
        (10, k((0.04, -0.005, -0.035), (-8, 1, 1), (-2, 2, 0), (-2, 2, 0), dict(UPRIGHT),
               dict(OPEN, fk=((0.28, -0.15, -0.95), (0.2, -0.55, -0.8), 5, 0, 0)), rfoot=MID + (0, 0, 0.04))),
        (16, k((0.015, 0.0, -0.016), (-7, 0, 0), (-1, 1, 0), (-1, 1, 0), dict(SHOULDER), dict(HANG), rfoot=CASUAL)),
        (22, relaxed(0)),
    ]),
    # overhead strike (42 frames)
    'Overhead2H_Attack_Overhead': dict(loop=False, keys=[
        (0, ready(0)),
        # 4 the hands start up together in front of the chest (keeps the arms from crossing on the way up)
        (4, k((-0.01, 0.025, -0.055), (-9, 0, 0), (-3, -1, 0), (-2, -1, 0), r((-0.06, -0.38, 1.28), (0.1, -0.1, 0.99)),
              dict(SUPPORT), look=(0, 2))),
        # 8 RAISE: the maul goes up high in front, head tipping back, weight onto the rear leg, chest opens up
        (8, k((-0.02, 0.04, -0.05), (-4, -4, 0), (-2, -5, 0), (-2, -5, 0), r((-0.06, -0.30, 1.48), (0.03, 0.3, 0.95)),
              dict(SUPPORT), look=(0, 6))),
        # 11 top: a brief hang as the head tips further back
        (11, k((-0.025, 0.045, -0.05), (-4, -5, 0), (-2, -6, 0), (-2, -6, 0),
               r((-0.06, -0.28, 1.5), (0.03, 0.45, 0.89), palm=(0.7, 0, -0.7), pole=(-1, 0, 0)),
               dict(SUPPORT, palm=(-1, 0, 0.5)), look=(0, 6))),
        # 14 DRIVE: hips forward, torso starts to fold, the hands pull the head over the top in front
        (14, k((0.015, -0.04, -0.075), (-9, 7, 0), (-5, 5, 0), (-3, 4, 0),
               r((-0.06, -0.5, 1.2), (0.05, -0.55, 0.83), palm=(0.7, 0, 0.7), pole=(-1, 0, 0)),
               dict(SUPPORT, palm=(-1, 0, -0.5)), rfoot=REAR + (10, 10), look=(0, -4))),
        # 17 CONTACT: torso folded forward (~22 deg), knees give, hands low in front, the head lands ahead at ~0.95 m
        (17, k((0.02, -0.06, -0.08), (-10, 9, 0), (-6, 7, 0), (-4, 6, 0),
               r((-0.06, -0.47, 0.92), (0.1, -0.98, 0.15), palm=(0.7, 0, 0.7), pole=(-1, 0, 0)),
               dict(SUPPORT, palm=(-1, 0, -0.7)), rfoot=REAR + (14, 14), look=(0, -14))),
        # 21 the heavy head is stopped: the body sinks a little more behind it (deceleration, no rebound)
        (21, k((0.02, -0.06, -0.09), (-10, 10, 0), (-6, 7, 0), (-4, 6, 0),
               r((-0.06, -0.46, 0.91), (0.1, -0.98, 0.15), palm=(0.7, 0, 0.7), pole=(-1, 0, 0)),
               dict(SUPPORT, palm=(-1, 0, -0.7)), rfoot=REAR + (14, 14), look=(0, -15))),
        # 32 RECOVER: the body straightens and lifts the maul back to upright, weight returns to centre
        (32, k((0.005, 0.0, -0.065), (-11, 4, 0), (-3, 4, 0), (-2, 3, 0), r((-0.06, -0.42, 1.0), (0.1, -0.5, 0.85)),
               dict(SUPPORT, palm=(-1, 0, -0.5)), rfoot=REAR + (4, 4))),
        (42, ready(0)),
    ]),
}
