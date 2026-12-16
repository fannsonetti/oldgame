"""Chop1H archetype (Hand Axe, Stone Axe, Antler Pick): relaxed/ready idles and transitions (same carry and stance as
Swing1H: the axe is carried low and forward with the blade down-forward, and cocked at the shoulder with the blade
toward the target), a diagonal downward chop, and a looping wood-harvest chop into a trunk.
30 fps, male Avg scale. References: greenstone-axe felling experiments (Austrian Archaeological Institute, see
Weapons/HANDLING.md); overhand hatchet chopping: the axe is cocked behind the shoulder, the elbow leads, the wrist
snaps into ulnar deviation at impact so the blade leads, and the body drops its weight onto the front leg.
Felling: the axe bites at about waist height with a ~30 deg downward stroke and is levered out before the next cut.

fk = (upper arm dir, forearm dir, pronation, wrist flexion, ulnar dev)."""
import clips_club as cc
from clips_club import LEAD, REAR, OPEN, BALANCE, key, idle

ready, relaxed = idle, cc.relaxed
HIPBACK = dict(OPEN, fk=((0.3, 0.25, -0.92), (0.3, 0.05, -0.95), 0, 0, 0))   # free arm pulled back by the left hip
UP = dict(grip=(-0.10, -0.42, 1.20), shaft=(-0.1, -0.25, 1), palm=(1, 0, 0), pole=(-0.6, 0.2, -1), roll_free=60)


def lk(grip, shaft=(0.1, -0.5, 0.85), palm=(-1, 0.3, 0), pole=(0.8, 0.6, -0.4)):
    return dict(OPEN, grip=grip, shaft=shaft, palm=palm, pole=pole)


CLIPS = {
    'Chop1H_Idle_Relaxed': dict(cc.CLIPS['Swing1H_Idle_Relaxed']),
    'Chop1H_Idle_Ready': dict(cc.CLIPS['Swing1H_Idle_Ready']),
    'Chop1H_Relaxed_To_Ready': dict(cc.CLIPS['Swing1H_Relaxed_To_Ready']),
    'Chop1H_Ready_To_Relaxed': dict(cc.CLIPS['Swing1H_Ready_To_Relaxed']),
    # diagonal chop (36 frames), high right to low left
    'Chop1H_Attack_Chop': dict(loop=False, keys=[
        (0, ready(0)),
        # 6 LOAD: weight back on the rear leg, torso coils right and leans back a little; the axe is lifted high behind
        #   the head, blade up and back; the free arm reaches forward across the body
        (6, key((-0.03, 0.05, -0.065), (-30, -2, -2), (-10, -3, 0), (-9, -3, 0),
                dict(fk=((-0.5, 0.1, 0.85), (0.0, 0.5, 0.85), -60, 0, -15), shrug=(8, -4)),
                lk((-0.02, -0.40, 1.15), (-0.3, -0.4, 1), (-1, 0.3, 0), (0.7, 0.3, -0.6)))),
        # 9 DRIVE: hips open first, the elbow comes forward and down, the axe still cocked (lags), rear heel lifts
        (9, key((-0.01, 0.02, -0.07), (-8, 4, 0), (-5, 3, 0), (-4, 2, 0),
                dict(fk=((-0.4, -0.45, 0.8), (-0.1, 0.2, 1), -50, 0, -10), shrug=(6, 2)),
                lk((0.12, -0.34, 1.10), (-0.1, -0.5, 1), (-1, 0, 0), (0.8, 0.4, -0.6)), heel=8, pivot=8)),
        # 11 RELEASE: chest catching up and leaning forward; forearm swings down, the wrist starts its snap
        (11, key((0.02, -0.02, -0.08), (8, 6, 0), (0, 5, 0), (-1, 4, 0),
                 dict(fk=((-0.2, -0.7, 0.1), (0.0, -0.6, 0.8), -30, 0, 10), shrug=(4, 6)),
                 lk((0.24, -0.18, 1.03), (0, -0.6, 1), (-1, 0.2, 0), (0.6, 0.8, -0.5)), heel=16, pivot=16)),
        # 13 CONTACT: weight on the front leg, torso forward and turned left, arm long, wrist snapped (ulnar),
        #   blade leading down-left into the target at chest height straight ahead; free arm pulled back by the hip
        (13, key((0.035, -0.05, -0.09), (18, 8, 0), (6, 6, 0), (4, 6, 0),
                 dict(fk=((0.1, -0.7, -0.65), (0.25, -0.9, -0.3), -10, 0, 30), shrug=(2, 10)),
                 dict(HIPBACK), look=(0, -8), heel=24, pivot=24)),
        # 17 FOLLOW-THROUGH: the axe carries on down and left past the front thigh (outside it), torso keeps turning
        (17, key((0.045, -0.045, -0.095), (28, 10, 2), (9, 6, 0), (6, 6, 0),
                 dict(fk=((0.3, -0.6, -0.75), (0.55, -0.65, -0.5), -20, 0, 25), shrug=(1, 10)),
                 dict(HIPBACK), look=(4, -8), heel=28, pivot=28)),
        # 23 SETTLE: momentum spent, axe low on the left, weight still forward
        (23, key((0.04, -0.035, -0.085), (26, 8, 2), (8, 5, 0), (5, 4, 0),
                 dict(fk=((0.28, -0.62, -0.74), (0.5, -0.7, -0.45), -15, 0, 15), shrug=(1, 8)),
                 dict(HIPBACK), look=(4, -6), heel=26, pivot=26)),
        # 30 RECOVER: weight back to centre, the axe lifted up in front of the body (clear of the face)
        (30, key((0.01, 0.0, -0.06), (6, 3, 0), (2, 3, 0), (0, 2, 0), dict(UP), dict(BALANCE, grip=(0.28, -0.18, 0.98)),
                 heel=8, pivot=8)),
        (36, ready(0)),
    ]),
    # wood harvest (30 frames, loops through the ready pose): chop into a trunk in front at waist height
    'Chop1H_Harvest': dict(loop=True, keys=[
        (0, ready(0)),
        # 7 LOAD: coil right, axe drawn back behind the right shoulder, eyes on the cut
        (7, key((-0.025, 0.04, -0.07), (-28, 4, -2), (-9, 2, 0), (-8, 2, 0),
                dict(fk=((-0.6, 0.15, 0.6), (-0.05, 0.5, 0.85), -60, 0, -10), shrug=(6, -4)),
                lk((-0.02, -0.38, 1.10), (-0.3, -0.4, 1), (-1, 0.3, 0), (0.7, 0.3, -0.6)), look=(0, -14))),
        # 11 DRIVE: hips open, elbow leads, the axe lags behind the hand
        (11, key((0.0, 0.0, -0.08), (-4, 6, 0), (-3, 5, 0), (-3, 4, 0),
                 dict(fk=((-0.5, -0.45, 0.3), (-0.1, -0.4, 0.9), -50, 0, 0), shrug=(4, 2)),
                 lk((0.16, -0.30, 1.05), (-0.1, -0.5, 1), (-1, 0, 0), (0.8, 0.4, -0.6)), look=(0, -16), heel=8, pivot=8)),
        # 13 BITE: blade buried in the trunk at about 1.1 m (forward lean 25 deg), stroke ~30 deg downward, weight on the front leg
        (13, key((0.03, -0.04, -0.11), (14, 10, 0), (5, 8, 0), (3, 7, 0),
                 dict(fk=((0.05, -0.6, -0.78), (0.3, -0.9, -0.35), -30, 0, 30), shrug=(2, 9)),
                 dict(HIPBACK), look=(0, -18), heel=20, pivot=20)),
        # 15 the axe is stuck: the body settles a little behind it, arm unchanged (no wobble)
        (15, key((0.028, -0.035, -0.11), (12, 10, 0), (4, 8, 0), (3, 7, 0),
                 dict(fk=((0.05, -0.6, -0.78), (0.3, -0.9, -0.35), -30, 0, 30), shrug=(2, 9)),
                 dict(HIPBACK), look=(0, -18), heel=18, pivot=18)),
        # 20 LEVER OUT: the hand pulls back and up toward the right shoulder, weight comes back
        (20, key((0.0, 0.01, -0.07), (-6, 5, 0), (-2, 4, 0), (-2, 3, 0),
                 dict(grip=(-0.16, -0.40, 1.12), shaft=(-0.05, -0.55, 0.85), palm=(1, 0, 0), pole=(-0.6, 0.3, -1), roll_free=60),
                 dict(BALANCE, grip=(0.28, -0.2, 0.98)), look=(0, -12), heel=8, pivot=8)),
        (30, ready(0)),
    ]),
}
