"""Shears (bow-spring flint shears, a tool, not a weapon): bend over the sheep, cutting strokes, straighten up.
30 fps, male Avg scale. Reference: hand shearing with blade (bow) shears: the shearer stands at the sheep's side, bends
from the hips with soft knees and the seat back, steadies the animal with the free hand flat on its back, and takes
short forward bites along the fleece, squeezing the blades shut and letting the bow spring them open on the way back.

Shears are held in the standard Prop grip, points forward and level, at about 0.8 m (male Avg); the free hand rests
on the sheep's back 0.57 m ahead. Clips start and end on Unarmed_Idle_Relaxed frame 0 (the enter/exit) or on the work
pose (the cut), so they chain without pops. fk = (upper arm dir, forearm dir, pronation, wrist flexion, ulnar dev)."""
import combat_rig as cr
from clips_club import LEAD, CASUAL
from clips_unarmed import relaxed as unarmed_relaxed

OPEN_BLADES = (80, 45, 12)    # fist eased: the bow springs the blades apart
SHUT = (108, 58, 18)          # squeezed: blades closed
WORK_R = dict(fk=((-0.1, -0.45, -0.89), (0.05, -0.65, -0.76), -25, 20, 28), curl=OPEN_BLADES)
BITE_R = dict(fk=((-0.08, -0.6, -0.8), (0.03, -0.7, -0.71), -25, 26, 26), curl=SHUT, shrug=(3, 6))
STEADY_L = dict(fk=((0.15, -0.55, -0.82), (0.05, -0.62, -0.78), 75, -25, 0), curl=(20, 10, 5))   # flat on the back


def relaxed():
    k = unarmed_relaxed(0); k['R'] = dict(k['R'], curl=cr.GRIP_CURL); return k


def pose(R, L=STEADY_L, lean=(10, 7, 6), sink=-0.07, back=0.04, yaw=-4, look=-30):
    return dict(hips=(0, back, sink), pelvis=(yaw, lean[0], 0), spine=(0, lean[1], 0), chest=(2, lean[2], 0),
                look=(0, look), feet={'L': LEAD, 'R': CASUAL}, R=R, L=L)


def work(): return pose(dict(WORK_R))


# halfway down: knees soften, seat goes back, chest starts to tip, the shears come up in front of the hip,
# the free hand reaches forward for the sheep's back
HALF = pose(dict(fk=((-0.15, -0.25, -0.96), (-0.03, -0.55, -0.83), -18, 10, 18), curl=cr.GRIP_CURL),
            dict(fk=((0.18, -0.3, -0.93), (0.1, -0.5, -0.86), 40, -10, 0), curl=(25, 10, 5)),
            lean=(5, 3, 3), sink=-0.035, back=0.02, yaw=-5, look=-15)

CLIPS = {
    # relaxed -> work (12 frames): hips lead the bend, chest follows, the arms arrive last
    'Shears_Relaxed_To_Work': dict(loop=False, keys=[(0, relaxed()), (5, HALF), (12, work())]),
    # one cutting stroke (21 frames): open -> bite forward and squeeze -> hold shut -> ease open and draw back
    'Shears_Cut': dict(loop=False, keys=[
        (0, work()),
        # 3 the shoulder starts forward, the hand follows, blades still open
        (3, pose(dict(fk=((-0.09, -0.52, -0.85), (0.04, -0.68, -0.73), -25, 23, 27), curl=OPEN_BLADES, shrug=(2, 3)), lean=(10, 8, 6))),
        # 7 BITE: the hand drives 9 cm forward along the fleece, chest eases down, fist squeezes the blades shut
        (7, pose(dict(BITE_R), lean=(11, 8, 7))),
        # 11 held shut while the stroke slows
        (11, pose(dict(BITE_R, fk=((-0.085, -0.58, -0.81), (0.035, -0.69, -0.72), -25, 25, 26)), lean=(11, 8, 7))),
        # 16 RELEASE: fist eases, the bow springs the blades open, the hand draws back for the next bite
        (16, pose(dict(WORK_R, curl=(90, 50, 14)), lean=(10, 7, 6))),
        (21, work()),
    ]),
    # work -> relaxed (16 frames): unhurried, the free hand lifts off first, then the body straightens
    'Shears_Work_To_Relaxed': dict(loop=False, keys=[(0, work()), (7, HALF), (16, relaxed())]),
}
