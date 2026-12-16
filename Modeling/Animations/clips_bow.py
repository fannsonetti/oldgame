"""Bow archetype (Bow + Arrow): relaxed carry, ready (bow low, canted), transitions, nock, draw, hold, release.
30 fps, male Avg scale. References: full-draw technique (Online Archery Academy, see Weapons/HANDLING.md): open stance
with the lead (left) foot turned toward the target, the bow arm extended with a soft elbow, the draw elbow lifted
behind the arrow line, the drawing fingers anchored at the right cheek, the head turned to the target; on release the
draw hand continues straight back past the jaw while the bow arm holds. Nocking is done with the bow held low and
canted, the arrow taken from a quiver at the right hip.

Chain: Idle_Ready -> Nock -> Draw -> Hold (loops) -> Release -> Idle_Ready.
The bow is in the left hand (Prop.L, top limb +Y, back of the bow +X, string 12.8 cm behind the grip). The draw hand
is not a grip: its arm directions place the curled fingertips on the string (nocked) or at the anchor (full draw);
they were solved once by two-bone IK and are stored here as data. The arrow is a separate prop for gameplay (nock
point: 4 cm above the grip on the string; its nock follows the draw fingers between Nock frame 14 and Release frame 1).
fk = (upper arm dir, forearm dir, pronation, wrist flexion, ulnar dev)."""
import clips_club as cc
from clips_club import LEAD, CASUAL

STANCE = {'L': LEAD + (0, -41), 'R': (-0.12, 0.2, -62)}            # open archery stance (lead foot pivots on its ball)
LOOSE = (30, 15, 5)
HOOK = (60, 30, 10)                                                # draw fingers hooked on the string
BOWHAND = (80, 45, 10)
# bow held low in front, canted, back of the bow toward the target and down
BOW_LOW = dict(grip=(0.08, -0.58, 1.12), shaft=(-0.45, -0.25, 0.86), palm=(-0.873, -0.082, -0.481), pole=(0.6, 0.3, -0.7),
               roll_free=10, shrug=(0, 4), curl=BOWHAND)
# full draw: bow arm toward the target at shoulder height, bow upright, back of the bow along the arrow line
BOW_AIM = dict(grip=(0.06, -0.8, 1.43), shaft=(0, 0, 1), palm=(-0.949, -0.316, 0.0), pole=(0.5, 0.3, -0.6),
               roll_free=10, shrug=(0, 6), curl=BOWHAND)
R_DOWN = dict(fk=((-0.2, -0.06, -1), (-0.16, -0.35, -1), 0, 0, 0), curl=LOOSE)        # relaxed stance
R_SIDE = dict(fk=((-0.208, 0.012, -1), (-0.27, -0.274, -1), 0, 0, 0), curl=LOOSE)       # same arm, turned with the bow stance
R_QUIVER = dict(fk=((-0.355, 0.342, -0.87), (-0.179, 0.385, -0.9), 0, 0, 0), curl=(50, 35, 10))    # fingers at the hip quiver
R_STRING = dict(fk=((0.409, -0.91, 0.072), (0.384, -0.801, -0.46), 50, 0, 0), curl=HOOK)   # fingertips on the nock
R_ANCHOR = dict(fk=((-0.638, 0.357, 0.683), (0.358, -0.881, -0.308), 50, 0, 0), shrug=(4, -10), curl=HOOK)
R_FOLLOW = dict(fk=((-0.671, 0.335, 0.661), (0.245, -0.934, -0.259), 50, 0, 0), shrug=(4, -12), curl=(20, 10, 5))
BOW_CARRY = dict(fk=((0.29, -0.26, -1), (0.08, -0.64, -0.77), -30, 0, 0), curl=BOWHAND)   # top limb forward and up


def low(R, b=0.0, look=(0, -6)):
    return dict(hips=(0.02, 0.0, -0.035 - 0.005 * b), pelvis=(-12, 2, 0), spine=(-4, 2 + .6 * b, 0), chest=(-4, 1 + .6 * b, 0),
                look=look, feet=STANCE, R=R, L=dict(BOW_LOW))


def aim(R, b=0.0):
    return dict(hips=(0.02, 0.0, -0.03 - 0.003 * b), pelvis=(-32, 1, 0), spine=(-10, 1 + .4 * b, 0), chest=(-8, 0 + .4 * b, 0),
                look=(0, 0), feet=STANCE, R=R, L=dict(BOW_AIM))


def relaxed(b=0.0):
    s = cc.relaxed(b); s['L'] = dict(BOW_CARRY); s['R'] = dict(R_DOWN); return s


ready = lambda b=0.0: low(dict(R_SIDE), b)
MIDL = tuple((a + b) / 2 for a, b in zip(LEAD, LEAD))                # left foot pivots in place
MIDR = tuple((a + b) / 2 for a, b in zip(CASUAL, STANCE['R']))

CLIPS = {
    'Bow_Idle_Relaxed': dict(loop=True, keys=[(0, relaxed(0)), (45, relaxed(1)), (90, relaxed(0))]),
    'Bow_Idle_Ready': dict(loop=True, keys=[(0, ready(0)), (30, ready(1)), (60, ready(0))]),
    # relaxed -> ready (16 frames): weight onto the left foot, it pivots toward the target while the right foot steps
    #   back into the open stance; the bow comes up in front, canted
    'Bow_Relaxed_To_Ready': dict(loop=False, keys=[
        (0, relaxed(0)),
        (5, dict(cc.relaxed(0), hips=(0.035, -0.01, -0.03), pelvis=(-6, 1, 1), feet={'L': LEAD + (0, -15), 'R': CASUAL},
                 L=dict(BOW_LOW, grip=(0.28, -0.5, 1.1), shaft=(-0.1, -0.7, 0.7), roll_free=60), R=dict(R_DOWN))),
        (9, dict(low(dict(R_SIDE)), hips=(0.04, 0.0, -0.04), pelvis=(-9, 2, 1), feet={'L': LEAD + (0, -30), 'R': MIDR + (0, 0, 0.05)})),
        (13, dict(low(dict(R_SIDE)), pelvis=(-11, 2, 0))),
        (16, ready(0)),
    ]),
    'Bow_Ready_To_Relaxed': dict(loop=False, keys=[
        (0, ready(0)),
        (6, dict(low(dict(R_SIDE)), hips=(0.04, 0.0, -0.04), pelvis=(-9, 2, 1), feet={'L': LEAD + (0, -30), 'R': MIDR + (0, 0, 0.04)})),
        (12, dict(cc.relaxed(0), hips=(0.02, -0.005, -0.02), pelvis=(-6, 1, 1), feet={'L': LEAD + (0, -10), 'R': CASUAL},
                  L=dict(BOW_LOW, grip=(0.28, -0.5, 1.1), shaft=(-0.1, -0.7, 0.7), roll_free=60), R=dict(R_DOWN))),
        (16, dict(relaxed(0), L=dict(BOW_CARRY, fk=((0.36, -0.26, -1), (0.12, -0.64, -0.77), -30, 0, 0)))),   # bow swings out past the leg
        (20, relaxed(0)),
    ]),
    # nock (22 frames): the right hand reaches back to the hip quiver, draws an arrow and lays its nock on the string
    'Bow_Nock': dict(loop=False, keys=[
        (0, ready(0)),
        (3, low(dict(R_SIDE, fk=((-0.5, 0.0, -0.87), (-0.45, 0.1, -0.89), 0, 0, 0)), look=(0, -8))),   # out to the side first
        (6, low(dict(R_QUIVER), look=(0, -10))),
        (9, low(dict(R_QUIVER, curl=(80, 50, 15)), look=(0, -10))),
        (11, low(dict(R_SIDE, fk=((-0.55, -0.1, -0.83), (-0.5, -0.05, -0.87), 0, 0, 0), curl=(80, 50, 15)), look=(0, -10))),  # back out past the hip
        # 14 the arrow comes up in front of the right hip, out from the body and below the bow
        (14, low(dict(fk=((-0.673, -0.439, -0.595), (0.475, -0.813, -0.337), 30, 0, 0), curl=HOOK), look=(0, -10))),
        # 18 the arrow is brought up from the hip and its nock laid on the string
        (19, low(dict(R_STRING), look=(0, -8))),
        (23, low(dict(R_STRING))),
    ]),
    # draw (16 frames): the bow arm rises to the target and extends while the torso turns side-on; the draw elbow
    #   lifts behind the arrow line and the fingers come back to the anchor at the right cheek
    'Bow_Draw': dict(loop=False, keys=[
        (0, low(dict(R_STRING))),
        (16, aim(dict(R_ANCHOR))),
    ]),
    # hold at full draw (loop, 60 frames): only a slight breath, the aim stays still
    'Bow_Hold': dict(loop=True, keys=[(0, aim(dict(R_ANCHOR), 0)), (30, aim(dict(R_ANCHOR), 1)), (60, aim(dict(R_ANCHOR), 0))]),
    # release (24 frames): the fingers open and the draw hand flies straight back past the jaw; the bow arm holds
    #   for a moment, then the bow is lowered and the hand drops to the side
    'Bow_Release': dict(loop=False, keys=[
        (0, aim(dict(R_ANCHOR))),
        (2, aim(dict(R_FOLLOW))),
        (8, aim(dict(R_FOLLOW))),
        (24, ready(0)),
    ]),
}
