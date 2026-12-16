"""Blade1H archetype (Bone Knife): relaxed/ready idles, transitions, forehand diagonal slash, underhand stab.
30 fps, male Avg scale. References: cutting with small stone/bone blades (Emory, see Weapons/HANDLING.md) and basic
knife handling: compact closed grip, short travel, the edge leads the cut; the underhand thrust drives the point
forward at belly height from a low guard, the rear foot pushing and the hips turning in behind it.

The grip holds the blade nearly at right angles to the forearm on the thumb side, so the blade points forward when
the forearm is angled down with the thumb forward and the wrist in ulnar deviation (a low knife guard). Elbows point
down: the forearm never drops below the upper-arm line.
fk = (upper arm dir, forearm dir, pronation, wrist flexion, ulnar dev)."""
import clips_club as cc
from clips_club import LEAD, REAR, CASUAL, MID, OPEN, BALANCE, CARRY, HANG, key, step

# low knife guard: hand at hip height in front, point forward and a little up, edge down
LOWGUARD = dict(fk=((-0.3, -0.55, -0.78), (-0.12, -0.75, -0.65), -25, 0, 22))
FREE = dict(OPEN, grip=(0.27, -0.26, 1.0), shaft=(0.2, -0.4, 1), palm=(-1, 0.3, 0), pole=(0.8, 0.6, -0.4))  # free hand low-forward
BACK = dict(OPEN, grip=(0.36, 0.0, 0.98), shaft=(0.2, -0.4, 1), palm=(-1, 0, 0), pole=(0.3, 1, -0.4))      # pulled back by the hip


def ready(b=0.0):
    return dict(hips=(0, 0.015, -0.055 - 0.006 * b), pelvis=(-16, 3, 0), spine=(-3, 4 + .8 * b, 0), chest=(-2, 3 + .8 * b, 0),
                look=(0, -4), feet={'L': LEAD, 'R': REAR}, R=dict(LOWGUARD),
                L=dict(FREE, grip=(0.27, -0.26, 1.0 - 0.006 * b)))


relaxed = cc.relaxed

CLIPS = {
    'Blade1H_Idle_Relaxed': dict(cc.CLIPS['Swing1H_Idle_Relaxed']),
    'Blade1H_Idle_Ready': dict(loop=True, keys=[(0, ready(0)), (30, ready(1)), (60, ready(0))]),
    # relaxed -> low guard (12 frames): step back, the knife hand comes forward, the free hand comes up a little
    'Blade1H_Relaxed_To_Ready': dict(loop=False, keys=[
        (0, relaxed(0)),
        (4, step((0.035, -0.01, -0.03), (-8, 1, 1), (-2, 2, 0), (-2, 2, 0),
                 dict(fk=((-0.2, -0.35, -0.92), (-0.07, -0.66, -0.75), -27, 0, 12)),
                 dict(OPEN, fk=((0.2, -0.15, -1), (0.2, -0.6, -0.8), 0, 0, 0)), CASUAL)),
        (7, step((0.04, 0.0, -0.045), (-12, 2, 1), (-2, 3, 0), (-2, 3, 0), dict(LOWGUARD), dict(FREE), MID + (0, 0, 0.05))),
        (10, step((0.01, 0.015, -0.055), (-16, 3, 0), (-3, 4, 0), (-2, 3, 0), dict(LOWGUARD), dict(FREE), REAR)),
        (12, ready(0)),
    ]),
    'Blade1H_Ready_To_Relaxed': dict(loop=False, keys=[
        (0, ready(0)),
        (5, step((0.035, 0.0, -0.05), (-12, 2, 1), (-2, 3, 0), (-2, 3, 0), dict(LOWGUARD),
                 dict(OPEN, fk=((0.2, -0.15, -1), (0.2, -0.6, -0.8), 0, 0, 0)), REAR)),
        (9, step((0.04, -0.005, -0.035), (-9, 1, 1), (-2, 2, 0), (-2, 2, 0),
                 dict(fk=((-0.22, -0.3, -0.93), (-0.08, -0.65, -0.76), -27, 0, 8)),
                 dict(OPEN, fk=((0.2, -0.12, -1), (0.18, -0.5, -0.9), 0, 0, 0)), MID + (0, 0, 0.04))),
        (13, step((0.015, 0.0, -0.016), (-7, 0, 0), (-1, 1, 0), (-1, 1, 0), dict(CARRY), dict(HANG), CASUAL)),
        (18, relaxed(0)),
    ]),
    # forehand diagonal slash (22 frames): high right to low left, edge leading down-left through chest height
    'Blade1H_Attack_Slash': dict(loop=False, keys=[
        (0, ready(0)),
        # 4 LOAD: coil right, knife hand lifted out beside the right shoulder, point up, edge toward the target
        (4, key((-0.02, 0.04, -0.06), (-28, 2, 0), (-9, 3, 0), (-8, 3, 0),
                dict(fk=((-0.75, -0.35, 0.1), (-0.35, -0.55, 0.75), -45, 0, 10), shrug=(6, 0)),
                dict(OPEN, grip=(0.14, -0.40, 1.10), shaft=(-0.2, -0.45, 1), palm=(-1, 0.3, 0), pole=(0.8, 0.4, -0.6)))),
        # 7 CONTACT: hips and chest turn left, the edge cuts down-left across the centre at chest height
        (7, key((0.025, -0.04, -0.065), (10, 5, 0), (4, 4, 0), (3, 3, 0),
                dict(fk=((-0.2, -0.85, -0.3), (0.3, -0.85, -0.2), -25, 0, 25), shrug=(3, 8)),
                dict(BACK, grip=(0.37, -0.08, 1.0)), heel=16, pivot=16)),
        # 10 FOLLOW-THROUGH: the cut carries on low-left in front of the body; free arm stays back
        (10, key((0.035, -0.045, -0.07), (22, 6, 0), (8, 4, 0), (6, 3, 0),
                 dict(fk=((0.2, -0.8, -0.55), (0.6, -0.65, -0.45), -15, 0, 20), shrug=(2, 9)),
                 dict(BACK), heel=22, pivot=22)),
        (15, key((0.02, -0.02, -0.06), (6, 4, 0), (1, 4, 0), (0, 3, 0),
                 dict(fk=((-0.1, -0.6, -0.8), (0.1, -0.75, -0.65), -20, 0, 20)), dict(FREE), heel=8, pivot=8)),
        (22, ready(0)),
    ]),
    # underhand stab (18 frames): point driven straight forward at belly height
    'Blade1H_Attack_Stab': dict(loop=False, keys=[
        (0, ready(0)),
        # 3 CHAMBER: the knife hand draws back to the hip, elbow behind, weight settles on the rear leg
        (3, key((-0.015, 0.03, -0.065), (-22, 3, 0), (-5, 4, 0), (-4, 3, 0),
                dict(fk=((-0.37, -0.3, -0.88), (-0.15, -0.72, -0.68), -25, 0, 24)),
                dict(FREE, grip=(0.25, -0.3, 1.02)))),
        # 6 CONTACT: rear foot drives, hips turn in, the arm extends ~37 deg down-forward (elbow ~7 deg), point
        #   straight ahead at belly height (~1.0 m), angled slightly up; the free hand comes back for balance
        (6, key((0.03, -0.05, -0.075), (14, 6, 0), (5, 5, 0), (4, 4, 0),
                dict(fk=((0.05, -0.77, -0.64), (0.1, -0.84, -0.54), -25, 0, 30), shrug=(3, 10)),
                dict(BACK, grip=(0.38, -0.04, 1.0)), heel=20, pivot=20)),
        # 9 the point withdraws along the same line
        (9, key((0.015, -0.02, -0.07), (0, 5, 0), (0, 5, 0), (0, 4, 0),
                dict(fk=((-0.12, -0.58, -0.8), (-0.03, -0.78, -0.62), -25, 0, 27)), dict(FREE), heel=10, pivot=10)),
        (18, ready(0)),
    ]),
}
