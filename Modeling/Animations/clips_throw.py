"""Throwing by hand: wind up, then drive through. 30 fps, male Avg scale, right-handed; gameplay mirrors it for the left.
Reference: an overhand stone or hatchet throw and a standing javelin throw. The thrower steps the right foot back, turns
side-on with the free hand pointing at the target, cocks the arm outside the head, then legs -> hips -> chest -> elbow ->
hand: the elbow leads, the forearm whips over, the hand finishes low across the body and the rear foot steps up.

Throw_Wind (27 frames = PlayerInteraction.ThrowTime) is scrubbed by the charge and holds its last frame. Stones, sticks and
hand weapons share it: the palm faces the head, so a shaft points back and up, away from the body. Throw_Wind_Spear
does the same with a spear back beside the shoulder, point at the target. Throw_Release starts on Throw_Wind's last frame (a
spear blends into it over a few frames). Gameplay lets the item go on its first frame; the hand is empty from there on."""
import combat_rig as cr
from clips_club import LEAD, REAR, CASUAL, MID
from clips_unarmed import relaxed, HANG_R, HANG_L
import clips_spear as cs

OPEN = (20, 10, 5)      # the hand after it lets go
LOOSE = (35, 18, 8)


def pose(hips, pelvis, spine, chest, R, L, rfoot=REAR, look=(0, -3)):
    return dict(hips=hips, pelvis=pelvis, spine=spine, chest=chest, look=look, feet={'L': LEAD, 'R': rfoot}, R=R, L=L)


def arm(u, f, pron=0, flex=0, ulnar=0, shrug=(0, 0), curl=LOOSE):
    return dict(fk=(u, f, pron, flex, ulnar), shrug=shrug, curl=curl)


def held(grip, shaft, palm, pole, shrug=(0, 0), free=60):
    return dict(grip=grip, shaft=shaft, palm=palm, pole=pole, roll_free=free, shrug=shrug, curl=cr.GRIP_CURL)


def grip_relaxed(k):
    k['R'] = dict(k['R'], curl=cr.GRIP_CURL); return k


POINT_L = arm((.12, -.93, -.12), (-.12, -.97, .12), 45, 0, 0, (3, 8))      # free hand out toward the target
RISE_L = arm((.25, -.6, -.75), (0, -.95, .05), 25, 0, 0, (1, 4))
START_L = arm((.22, -.25, -.94), (.1, -.7, -.65), 10)


def wind(R1, R2, R3, R4, first):
    """Weight onto the left foot, the right foot steps back (6-13), the body turns side-on, the arm cocks last."""
    return [
        (0, first),
        (5, pose((.035, -.01, -.03), (-9, 1, 1), (-2, 1, 0), (-2, 1, 0), R1, START_L, CASUAL)),
        (9, pose((.04, 0, -.045), (-16, 1, 1), (-5, 1, 0), (-4, 0, 0), R2, RISE_L, MID + (0, 0, .05))),
        (14, pose((.005, .02, -.058), (-22, 1, 0), (-8, 0, 0), (-6, -1, 0), R3, POINT_L)),
        # 27 cocked: weight on the rear leg, chest side-on and a little back, the free hand on the target
        (27, pose((-.015, .04, -.07), (-26, 0, 1), (-10, -2, 0), (-8, -3, 0), R4, POINT_L)),
    ]


COCK = (-.39, -.31, -.87)  # elbow below and a little ahead of the side-on shoulder
COCKED = held((-.48, .15, 1.58), (0, .9, .4), (.96, -.07, .26), COCK, (8, -4), 15)
WIND = wind(
    arm((-.25, -.08, -.96), (-.1, -.88, -.3), -12, 0, 8, curl=cr.GRIP_CURL),
    held((-.42, -.16, 1.28), (-.08, -.2, 1), (1, -.1, 0), (-.4, .1, -.9)),
    held((-.48, .02, 1.48), (-.02, .55, .8), (.97, -.1, .25), (-.4, -.25, -.9), (5, 0)),
    COCKED, grip_relaxed(relaxed(0)))

# spear: the point stays toward the target and the thumb toward the point, so the spear is never turned over in the
# hand; the forearm rolls one way only, palm down and out, as the hand goes back beside the shoulder
SPEAR = wind(
    held((-.47, -.13, 1.07), (-.02, -.56, .83), (.64, -.6, -.4), (-.02, .28, -.95), free=0),
    held((-.52, .0, 1.15), (0, -.68, .73), (.3, -.75, -.6), (0, .2, -.95), free=15),
    held((-.51, .2, 1.4), (.05, -.87, .48), (-.5, -.42, -.76), (0, 0, -1), (5, 0), free=15),
    held((-.56, .31, 1.58), (.15, -.95, .25), (-.8, -.26, -.5), (-.49, .2, -.82), (8, -2), free=15), grip_relaxed(cs.relaxed(0)))

RELEASE = [
    (0, WIND[-1][1]),
    # 2 drive: the rear knee pushes and the hips open, the chest and arm lag, the free arm starts down
    (2, pose((.005, .005, -.07), (-8, 2, 0), (-10, 1, 0), (-9, 0, 0),
             arm((-.85, -.05, .2), (-.15, .45, .88), -35, 0, 5, (9, 2), cr.GRIP_CURL), arm((.25, -.8, -.5), (0, -.9, -.3), 30, 0, 0, (1, 4)), REAR + (12, 10))),
    # 4 the chest comes round, the elbow leads at shoulder height, the forearm still upright
    (4, pose((.025, -.025, -.07), (8, 4, 0), (2, 4, 0), (2, 3, 0),
             arm((-.5, -.8, .25), (-.1, -.2, .97), 0, 0, 0, (9, 9), LOOSE), arm((.4, -.4, -.82), (.15, -.85, -.45), 15), REAR + (20, 18))),
    # 6 let go: the arm long in front of the shoulder, the palm toward the target, weight on the front leg
    (6, pose((.035, -.045, -.072), (16, 6, 0), (7, 6, 0), (6, 5, 0),
             arm((-.15, -.96, .1), (.05, -.97, .2), 38, 10, 0, (6, 13), OPEN), arm((.45, 0, -.89), (.3, -.6, -.74), 5), REAR + (26, 24))),
    # 10 follow-through: the turn carries the hand down in front of the left thigh, clear of it
    (10, pose((.035, -.05, -.075), (20, 8, 0), (9, 8, 0), (7, 7, 0),
              arm((.1, -.75, -.65), (.35, -.75, -.56), 55, 5, 0, (2, 10), OPEN), arm((.45, .15, -.88), (.35, -.4, -.85), 0), REAR + (28, 26))),
    # 16 the rear foot steps up beside the front one, the trunk straightens, the hand swings back down the front
    (16, pose((.04, -.02, -.045), (6, 4, 1), (3, 4, 0), (2, 3, 0),
              arm((-.08, -.4, -.91), (.02, -.7, -.71), 25, 0, 0, (0, 3)), arm((.3, 0, -.95), (.22, -.4, -.89), 0), MID + (0, 0, .045))),
    (21, pose((.015, 0, -.018), (-5, 1, 0), (-1, 1, 0), (-1, 1, 0), arm((-.18, -.12, -.98), (-.13, -.42, -.9), 5), dict(HANG_L), CASUAL)),
    (26, relaxed(0)),
]

CLIPS = {'Throw_Wind': dict(loop=False, keys=WIND), 'Throw_Wind_Spear': dict(loop=False, keys=SPEAR),
         'Throw_Release': dict(loop=False, keys=RELEASE)}
