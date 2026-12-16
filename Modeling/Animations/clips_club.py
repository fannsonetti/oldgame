"""Swing1H archetype (one-handed swing: Club and future clubs/maces).
Clips: relaxed idle (club carried low), combat-ready idle (club raised), transitions between them, horizontal swing.
30 fps, male Avg scale. References: casual one-handed bat carry; one-handed forehand mechanics (tennis forehand /
one-handed bat swing): ground -> hips -> chest -> shoulder -> arm -> weapon, the free arm counterbalancing, the
rear foot pivoting; stepping back into a fighting stance (weight onto the front foot, rear foot steps back).

Arm specs: IK holds use grip/shaft/palm/pole; fk = (upper arm dir, forearm dir, pronation, wrist flexion, ulnar dev).
Feet: (x, y, yaw, heel lift, pivot about the ball, lift off the ground)."""

FPS = 30
LEAD = (0.13, -0.13, 6)                       # left foot forward (planted in every Swing1H clip)
REAR = (-0.17, 0.15, -28)                     # combat stance: right foot back, turned out
CASUAL = (-0.12, -0.02, -10)                  # relaxed stance: right foot beside the left, slightly behind
OPEN = dict(curl=(45, 25, 10))                # relaxed, loosely closed free hand


def feet(heel=0, pivot=0):
    return {'L': LEAD, 'R': REAR + (heel, pivot)}


# relaxed carry: arm by the side, elbow ~28 deg, wrist neutral, club pointing forward and ~34 deg up at hip height
CARRY = dict(fk=((-0.29, -0.26, -1), (-0.08, -0.64, -0.77), -28, 0, 0))
HANG = dict(fk=((0.2, -0.06, -1), (0.16, -0.35, -1), 0, 0, 0), curl=(30, 15, 5))   # free arm hanging, relaxed hand


def relaxed(b=0.0):
    """Relaxed idle. b: breath phase 0..1 (slow, small)."""
    return dict(hips=(0, 0, -0.012 - 0.005 * b), pelvis=(-6, 0, 0), spine=(-1, 1 + .6 * b, 0), chest=(-1, 1 + .6 * b, 0),
                look=(0, -2), feet={'L': LEAD, 'R': CASUAL},
                R=dict(CARRY), L=dict(HANG, fk=((0.2, -0.06 - 0.01 * b, -1), (0.16, -0.35, -1), 0, 0, 0)))


# weapon held cocked at the right shoulder, ready to swing
READY = dict(grip=(-0.31, -0.24, 1.28), shaft=(-0.18, 0.28, 1), palm=(1, 0, 0), pole=(-0.5, 0.4, -1))
# free arm low and forward, relaxed for balance (not a boxing guard)
BALANCE = dict(OPEN, grip=(0.27, -0.22, 0.97), shaft=(0.1, -0.5, 0.85), palm=(-1, 0.3, 0), pole=(0.8, 0.6, -0.4))


def idle(b=0.0):
    """b: breath phase 0..1."""
    return dict(hips=(0, 0.015, -0.05 - 0.006 * b), pelvis=(-16, 3, 0), spine=(-3, 3 + b * .8, 0), chest=(-2, 3 + b * .8, 0),
                look=(0, -2), feet=feet(),
                R=dict(READY, grip=(-0.31, -0.24, 1.28 - 0.008 * b)),
                L=dict(BALANCE, grip=(0.27, -0.22, 0.97 - 0.006 * b)))


def key(hips, pelvis, spine, chest, R, L, look=(0, -2), heel=0, pivot=0):
    return dict(hips=hips, pelvis=pelvis, spine=spine, chest=chest, look=look, feet=feet(heel, pivot), R=R, L=L)


CLIPS = {
    'Swing1H_Idle_Ready': dict(loop=True, keys=[(0, idle(0)), (30, idle(1)), (60, idle(0))]),
    'Swing1H_Idle_Relaxed': dict(loop=True, keys=[(0, relaxed(0)), (45, relaxed(1)), (90, relaxed(0))]),
    'Swing1H_Attack_Horizontal': dict(loop=False, keys=[
        (0, idle(0)),
        # 6 LOAD: weight sinks onto the rear leg, hips and shoulders coil right (55 deg total), club cocked behind
        #   the head; the free arm reaches across the front of the chest, counter to the coil
        (6, key((-0.03, 0.05, -0.068), (-32, 2, -2), (-12, 3, 0), (-11, 2, 0),
                dict(fk=((-0.75, 0.35, -0.35), (-0.2, 0.2, 1), -74, -20, -15), shrug=(6, -4)),
                dict(OPEN, fk=((-0.2, -0.7, -0.68), (-0.6, -0.65, 0.1), 20, 0, 0)))),
        # 9 DRIVE: rear knee drives, hips start to open first while the chest still lags; heel begins to lift;
        #   the elbow leads and the club lags; the free arm starts pulling back
        (9, key((-0.01, 0.02, -0.07), (-10, 3, 0), (-10, 3, 0), (-9, 2, 0),
                dict(fk=((-0.6, -0.35, -0.7), (-0.1, -0.4, 1), -70, -15, -10), shrug=(4, 0)),
                dict(OPEN, grip=(0.10, -0.36, 1.12), shaft=(-0.1, -0.5, 1), palm=(-1, 0, 0), pole=(0.8, 0.4, -0.6)),
                heel=8, pivot=8)),
        # 10 breakdown: keeps the club head on a level arc around the right side (no loop over the top)
        (10, key((0.005, 0.005, -0.07), (-1, 3.5, 0), (-6, 3, 0), (-6, 2, 0),
                 dict(fk=((-0.62, -0.48, -0.6), (-0.3, -0.9, 0.25), -80, -15, 10), shrug=(3, 2)),
                 dict(OPEN, grip=(0.16, -0.28, 1.08), shaft=(-0.05, -0.55, 1), palm=(-1, 0.1, 0), pole=(0.7, 0.6, -0.55)),
                 heel=12, pivot=12)),
        # 11 RELEASE: hips square, chest catching up; forearm unrolls and the wrist releases toward ulnar
        (11, key((0.02, -0.01, -0.07), (8, 4, 0), (-2, 3, 0), (-3, 2, 0),
                 dict(fk=((-0.6, -0.6, -0.5), (-0.2, -0.95, 0.1), -70, -15, 25), shrug=(3, 3)),
                 dict(OPEN, grip=(0.22, -0.20, 1.04), shaft=(0, -0.6, 1), palm=(-1, 0.2, 0), pole=(0.6, 0.8, -0.5)),
                 heel=16, pivot=16)),
        # 13 CONTACT: weight on the front leg, hips open left, chest square to the target; arm long (elbow ~20 deg),
        #   club head straight ahead at head height, palm leading; free arm pulled back beside the left hip
        (13, key((0.04, -0.055, -0.075), (22, 5, 1), (6, 4, 0), (4, 4, 0),
                 dict(fk=((-0.45, -0.93, -0.15), (-0.05, -1, 0.05), 0, -10, 25), shrug=(2, 10)),
                 dict(OPEN, grip=(0.36, -0.02, 0.98), shaft=(0.2, -0.4, 1), palm=(-1, 0, 0), pole=(0.3, 1, -0.4)),
                 heel=24, pivot=24)),
        # 17 FOLLOW-THROUGH: the turn continues (chest 50 deg left) and carries the arm; elbow stays open, the
        #   forearm rolls over (fk) and the club keeps travelling left, outside the body at chest height
        (17, key((0.05, -0.04, -0.07), (32, 4, 2), (10, 3, 0), (8, 2, 0),
                 dict(fk=((0.25, -0.9, -0.2), (0.7, -0.65, 0.15), 40, -10, 20), shrug=(2, 10)),
                 dict(OPEN, grip=(0.36, 0.06, 1.00), shaft=(0.2, -0.3, 1), palm=(-1, 0, 0), pole=(0.2, 1, -0.4)),
                 look=(6, -2), heel=28, pivot=28)),
        # 22 SETTLE: momentum spent; arm relaxed forward-left, club angled down past the left side, clear of the leg
        (22, key((0.045, -0.035, -0.068), (34, 4, 2), (10, 3, 0), (6, 2, 0),
                 dict(grip=(0.18, -0.64, 1.08), shaft=(0.7, 0.45, 0.05), palm=(-0.4, 1, 0), pole=(-0.2, -0.1, -1), roll_free=60),
                 dict(OPEN, grip=(0.39, 0.03, 1.00), shaft=(0.2, -0.4, 1), palm=(-1, 0, 0), pole=(0.3, 1, -0.4)),
                 look=(6, -2), heel=26, pivot=26)),
        # 28 RECOVER: weight comes back to centre, the club is lifted back up in front of the body (well clear of
        #   the face) while the torso turns back; the rear heel settles
        (28, key((0.01, 0.0, -0.06), (6, 3, 0), (2, 3, 0), (0, 2, 0),
                 dict(grip=(-0.10, -0.42, 1.20), shaft=(-0.1, -0.25, 1), palm=(1, 0, 0), pole=(-0.6, 0.2, -1), roll_free=60),
                 dict(BALANCE, grip=(0.28, -0.18, 0.98)),
                 heel=8, pivot=8)),
        # 34 READY again
        (34, idle(0)),
    ]),
}


def step(hips, pelvis, spine, chest, R, L, rfoot, look=(0, -2)):
    return dict(hips=hips, pelvis=pelvis, spine=spine, chest=chest, look=look, feet={'L': LEAD, 'R': rfoot}, R=R, L=L)


MID = tuple((a + b) / 2 for a, b in zip(CASUAL, REAR))   # right foot halfway through its step

CLIPS.update({
    # relaxed -> ready (14 frames): weight shifts onto the left foot, the right foot steps back and turns out into
    # the fighting stance while the club is lifted to the shoulder; the free arm comes up to its balance position
    'Swing1H_Relaxed_To_Ready': dict(loop=False, keys=[
        (0, relaxed(0)),
        # 4 weight onto the left foot, slight dip; the club starts to lift in front of the hip
        (4, step((0.035, -0.01, -0.03), (-8, 1, 1), (-2, 2, 0), (-2, 2, 0),
                 dict(grip=(-0.30, -0.33, 1.02), shaft=(-0.05, -0.75, 0.66), palm=(1, 0, 0), pole=(-0.5, 0.3, -1)),
                 dict(OPEN, fk=((0.2, -0.15, -1), (0.2, -0.6, -0.8), 0, 0, 0)), CASUAL)),
        # 8 right foot in the air halfway back; hips over the left foot, torso starting to turn; club rising
        (8, step((0.04, 0.0, -0.04), (-12, 2, 1), (-2, 3, 0), (-2, 3, 0),
                 dict(grip=(-0.33, -0.33, 1.18), shaft=(-0.12, -0.25, 1), palm=(1, 0, 0), pole=(-0.5, 0.3, -1)),
                 dict(OPEN, grip=(0.26, -0.26, 1.0), shaft=(0.2, -0.4, 1), palm=(-1, 0.3, 0), pole=(0.8, 0.6, -0.4)),
                 MID + (0, 0, 0.05))),
        # 11 right foot lands in the stance; hips settle back between the feet; club arrives at the shoulder
        (11, step((0.01, 0.015, -0.055), (-15, 3, 0), (-3, 3, 0), (-2, 3, 0),
                  dict(READY, grip=(-0.31, -0.25, 1.27)), dict(BALANCE), REAR)),
        (14, idle(0)),
    ]),
    # ready -> relaxed (20 frames, unhurried): the club comes down in front while the right foot steps forward
    # beside the left and the body straightens
    'Swing1H_Ready_To_Relaxed': dict(loop=False, keys=[
        (0, idle(0)),
        # 5 weight onto the left foot; the club starts to lower forward, away from the face
        (5, step((0.035, 0.0, -0.05), (-12, 2, 1), (-2, 3, 0), (-2, 3, 0),
                 dict(grip=(-0.31, -0.32, 1.17), shaft=(-0.08, -0.45, 1), palm=(1, 0, 0), pole=(-0.5, 0.3, -1)),
                 dict(BALANCE, grip=(0.29, -0.2, 0.96)), REAR)),
        # 9 right foot in the air halfway forward; club lowering in front of the hip
        (9, step((0.04, -0.005, -0.035), (-9, 1, 1), (-2, 2, 0), (-2, 2, 0),
                 dict(grip=(-0.30, -0.32, 1.02), shaft=(-0.05, -0.75, 0.66), palm=(1, 0, 0), pole=(-0.5, 0.3, -1)),
                 dict(OPEN, fk=((0.2, -0.12, -1), (0.18, -0.5, -0.9), 0, 0, 0)), MID + (0, 0, 0.04))),
        # 13 foot planted beside the left; body nearly upright; club almost at the carry
        (13, step((0.015, 0.0, -0.016), (-7, 0, 0), (-1, 1, 0), (-1, 1, 0), dict(CARRY),
                  dict(HANG), CASUAL)),
        (20, relaxed(0)),
    ]),
})
