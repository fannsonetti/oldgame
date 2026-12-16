"""Sleeping: lie down, breathe, get up. 30 fps, male Avg scale. Clips start and end on Unarmed_Idle_Relaxed frame 0.

Bed only (raised straw bed, surface 0.37 m): sit on the long edge with the bed behind, lower onto the right side and back
while the legs swing up, settle on the back, arms resting beside the body, palms down, legs rolled out.
Reference: getting into a low bed or cot: sit on the edge, the near hand plants, the legs swing up as the torso lowers.

Layout (character space: forward -Y, left +X, up +Z, origin between the feet): the sleeping surface is behind the
character, centred SURFACE_Y behind and running along X; the sleeper ends with the head toward -X.
Gameplay places the character standing at the long side, facing away from the bed, and shifts the root vertically by
(actual surface - authored surface * body scale) weighted by how far the body is down, so any body meets any surface.

Key spec (solve()):
  std:      a standard combat_rig key (the relaxed idle) solved as is
  hips:     offset from the rest hips (m); pelvis/spine/chest: (yaw, pitch, roll) as in combat_rig.euler
  head:     neck+head turn relative to the chest (yaw, pitch, roll); the neck takes half
  feet:     {'L': (x, y, yaw)} planted flat on the floor, re-solved every frame between planted keys
  legs:     {'L': (thigh dir, shin dir, ankle flex)} free legs, directions in the pelvis frame (as if standing)
  L / R:    dict(fk=(upper arm dir, forearm dir, pronation, flexion, ulnar), curl=...) with directions in the chest frame
  rest:     surface height: after posing, the hips move vertically so the body's lowest skin sits CLEAR above it
"""
import bpy, math
from mathutils import Vector
import combat_rig as cr
from clips_unarmed import relaxed
from clips_club import LEAD, CASUAL

V = cr.V
BED = 0.37                   # authored surface height (m, male Avg)
SURFACE_Y = 0.58             # surface centre line behind the feet
CLEAR = 0.012                # skin above the surface: clothes and straw
SOFT = (30, 14, 6)           # sleeping hands: loose, half open
PLANT = (55, 25, 8)          # a hand pressing on the bed or ground


def arm(u, f, pron=0, flex=0, ulnar=0, curl=SOFT, shrug=(0, 0)):
    return dict(fk=(u, f, pron, flex, ulnar), curl=curl, shrug=shrug)


def _leg_free(rig, s, thigh, shin, flex, out=0):
    """FK leg: thigh and shin directions in world (character) space, knees as true hinges, ankle neutral plus flex.
    out: the whole leg rolls outward about the hip-ankle line (deg), as relaxed legs do lying down."""
    if out:
        R = cr.Matrix.Rotation(math.radians(out if s == 'L' else -out), 3, (thigh.normalized() + shin.normalized()).normalized())
        thigh, shin = R @ thigh, R @ shin
    root = rig.world('UpperLeg.' + s).translation
    knee = root + thigh.normalized() * rig.len['UpperLeg.' + s]
    ankle = knee + shin.normalized() * rig.len['LowerLeg.' + s]
    hinge = thigh.normalized().cross(shin.normalized())          # the bend's axis; rest leg X is its opposite
    if hinge.length < 1e-3: hinge = rig.world('Hips').to_3x3() @ Vector((1, 0, 0))
    x = -hinge.normalized()
    rig.aim('UpperLeg.' + s, root, knee, x); rig.aim('LowerLeg.' + s, knee, ankle, x)
    # foot: carried by the shin from its rest relation, then pointed (plantar flexion) about the ankle hinge
    shin_turn = rig.world('LowerLeg.' + s).to_3x3() @ rig.rest['LowerLeg.' + s].to_3x3().inverted()
    turn = cr.Matrix.Rotation(math.radians(flex), 3, x) @ shin_turn
    rig.fk('Foot.' + s, turn, ankle); rig.fk('Toes.' + s, turn)


def solve(rig, k):
    if 'std' in k: return cr.solve_key(rig, k['std'])
    s = rig.scale; rig.reset()
    hips0 = rig.rest['Hips'].translation
    d = cr.euler(*k.get('pelvis', (0, 0, 0))); P = d.copy()
    rig.fk('Hips', d, hips0 + V(*k.get('hips', (0, 0, 0))) * s)
    d = d @ cr.euler(*k.get('spine', (0, 0, 0))); rig.fk('Spine', d)
    d = d @ cr.euler(*k.get('chest', (0, 0, 0))); rig.fk('Chest', d); rig.torso = d
    h = cr.euler(*k.get('head', (0, 0, 0)))
    rig.fk('Neck', d.to_quaternion().slerp((d @ h).to_quaternion(), .5).to_matrix()); rig.fk('Head', d @ h)
    for side in 'LR':
        if side in k.get('feet', {}):
            x, y, yaw, lift = tuple(k['feet'][side]) + (0,) * (4 - len(k['feet'][side])); rig.leg(side, V(x, y, lift) * s, yaw)
        else:
            t, sh, flex, *out = k['legs'][side]; _leg_free(rig, side, P @ V(*t), P @ V(*sh), flex, *out)
    rep = {}
    order = sorted('LR', key=lambda x: 'at' in k[x])  # free arms, then the body settles, then planted hands reach
    for i, side in enumerate(order):
        a = k[side]; u, f, pr, fl, ul = a['fk']
        if 'rest' in k and 'at' in a and all('at' not in k[x] for x in order[:i]):
            rest_on(rig, k['rest'] * s, k.get('feet', {}), [x for x in 'LR' if 'at' in k[x]])
        u, f = d @ V(*u), d @ V(*f)
        if 'at' in a:  # a planted hand: two-bone IK to the wrist point (character space), elbow toward u
            rig.fk('Shoulder.' + side, rig.torso)
            root = rig.world('UpperArm.' + side).translation
            elbow, wrist = rig.two_bone('UpperArm.' + side, 'LowerArm.' + side, root, V(*a['at']) * s, u)
            u, f = elbow - root, wrist - elbow
        rep[side] = rig.arm_fk(side, u, f, pr, fl, ul, a.get('shrug', (0, 0)))
        rig.curl(side, *a.get('curl', SOFT))
    if 'rest' in k and not any('at' in k[x] for x in 'LR'): rest_on(rig, k['rest'] * s, k.get('feet', {}))
    return rep


def _skins(rig):
    return [cr._body(rig.obj)]  # the skin; the loincloth is cloth and folds against the bed


HALF_WIDTH, LENGTH = 0.45, 0.94   # half size of the surface the sleeper lies on; skin beyond rests on the floor


_OWNERS = {}
FREE = ('LowerArm', 'LowerArmTwist', 'Hand', 'Fingers', 'Thumb')   # hands and forearms place themselves


def lowest(rig, hands=False, surface=0, skip=()):
    """How far the skin sinks below where it may be (negative = clear): over the surface's footprint the surface,
    elsewhere the floor. The body only, or with hands=True only the forearms and hands. skip: sides whose arm is
    not posed yet."""
    dg = bpy.context.evaluated_depsgraph_get(); worst = -9; o = rig.obj.matrix_world.translation; s = rig.scale
    for body in _skins(rig):
        own = _OWNERS.get(body.name) or _OWNERS.setdefault(body.name, cr._owner(body))
        me = body.evaluated_get(dg).to_mesh(); W = body.matrix_world
        for v in me.vertices:
            n = own[v.index]
            if n is None or (n.split('.')[0] in FREE) != hands: continue
            if n[-1] in skip and n.split('.')[0] in ('Shoulder', 'UpperArm') + FREE: continue
            p = W @ v.co - o
            over = abs(p.y - SURFACE_Y * s) < HALF_WIDTH * s and abs(p.x) < LENGTH * s
            worst = max(worst, (surface if over else 0) - p.z)
        body.evaluated_get(dg).to_mesh_clear()
    return worst


def rest_on(rig, surface, feet, skip=()):
    """Moves the whole posed body vertically so its lowest skin rests CLEAR above the surface (and the floor beside
    it); planted feet are re-solved where they stand."""
    for _ in range(4):
        dz = CLEAR * rig.scale + lowest(rig, surface=surface, skip=skip)
        if abs(dz) < .002: break
        pb = rig.obj.pose.bones['Hips']; M = pb.matrix.copy(); M.translation.z += dz; rig.put('Hips', M)
        for side, f in feet.items(): rig.leg(side, V(f[0], f[1], f[3] if len(f) > 3 else 0) * rig.scale, f[2])


def bake(rig, name, keys, loop=False):
    obj = rig.obj; act = bpy.data.actions.get(name)
    if act: bpy.data.actions.remove(act)
    act = bpy.data.actions.new(name); act.use_fake_user = True
    obj.animation_data_create(); obj.animation_data.action = act
    rig._prev = {}; reports = []
    legs = []
    for f, spec in keys:
        reports.append((f, solve(rig, spec))); legs.append(_leg_state(rig))
        skip = spec.get('unkeyed', '')
        cr.key_pose(rig, f, {pb.name for pb in obj.pose.bones if not (pb.name[-1] in skip and pb.name.split('.')[0] in cr.ARM + ('Prop',))})
    for fc in cr.fcurves(act):
        for kp in fc.keyframe_points:
            kp.interpolation = 'BEZIER'; kp.handle_left_type = kp.handle_right_type = 'AUTO_CLAMPED'
        if loop: fc.modifiers.new('CYCLES')
        fc.update()
    _plant(rig, keys, legs)
    act.frame_range = (keys[0][0], keys[-1][0]); act.use_frame_range = True
    return reports


def _feet(k):
    if 'std' in k: return k['std']['feet']
    return k.get('feet', {})


def _leg_state(rig):
    """Per side: ankle, knee direction off the hip-ankle line, and the foot's world turn from rest."""
    out = {}
    for s in 'LR':
        root = rig.world('UpperLeg.' + s).translation; knee = rig.world('LowerLeg.' + s).translation
        ankle = rig.world('Foot.' + s).translation; line = (ankle - root).normalized()
        pole = (knee - root) - line * (knee - root).dot(line)
        turn = (rig.world('Foot.' + s).to_3x3() @ rig.rest['Foot.' + s].to_3x3().inverted()).to_quaternion()
        out[s] = (ankle, pole.normalized(), turn)
    return out


def _swing(rig, side, A, B, t):
    """A free leg between two keys: the ankle travels a straight line (so it never dips through the floor or the
    surface it starts and ends on), the knee keeps to its side, the foot turns smoothly."""
    ankle = A[0].lerp(B[0], t); pole = A[1].lerp(B[1], t)
    if pole.length < 1e-3: pole = B[1]
    root = rig.world('UpperLeg.' + side).translation
    knee, ankle = rig.two_bone('UpperLeg.' + side, 'LowerLeg.' + side, root, ankle, pole.normalized())
    hinge = (knee - root).normalized().cross((ankle - knee).normalized())    # same convention as _leg_free
    if hinge.length < 1e-3: hinge = pole.normalized().cross((knee - root).normalized()) * -1
    x = -hinge.normalized()
    rig.aim('UpperLeg.' + side, root, knee, x); rig.aim('LowerLeg.' + side, knee, ankle, x)
    turn = A[2].slerp(B[2], t).to_matrix()
    rig.fk('Foot.' + side, turn, ankle); rig.fk('Toes.' + side, turn)


def _plant(rig, keys, legs):
    """Between keys where a foot is planted in both, re-solve that leg every frame so the foot stays put; a free leg
    swings its ankle on a straight line between the keys."""
    sc = bpy.context.scene; s = rig.scale
    for i, ((f0, a), (f1, b)) in enumerate(zip(keys, keys[1:])):
        for side in 'LR':
            A, B = _feet(a).get(side), _feet(b).get(side)
            if not A or not B:
                for f in range(f0 + 1, f1):
                    t = (f - f0) / (f1 - f0); t = t * t * (3 - 2 * t)
                    sc.frame_set(f); _swing(rig, side, legs[i][side], legs[i + 1][side], t)
                    cr.key_pose(rig, f, {n + '.' + side for n in cr.LEGS})
                continue
            A, B = tuple(A) + (0,) * (4 - len(A)), tuple(B) + (0,) * (4 - len(B))
            moves = (V(*A[:2]) - V(*B[:2])).length > .01
            for f in range(f0 + 1, f1):
                t = (f - f0) / (f1 - f0); lift = .05 * math.sin(math.pi * t) if moves else 0  # a moving foot steps
                t = t * t * (3 - 2 * t)
                p = [x + (y - x) * t for x, y in zip(A, B)]
                sc.frame_set(f); rig.leg(side, V(p[0], p[1], lift + p[3]) * s, p[2])
                cr.key_pose(rig, f, {n + '.' + side for n in cr.LEGS})


# --- key poses ----------------------------------------------------------------------------------------------------
STAND = dict(std=relaxed(0))
FEET = {'L': LEAD[:3], 'R': CASUAL[:3]}
HANG_L, HANG_R = arm((0.2, -0.06, -1), (0.16, -0.35, -1)), arm((-0.2, -0.06, -1), (-0.16, -0.35, -1))

# Bed. Lying on the back: the pelvis yaws 90 (head to -X) and tips back 90.
BED_SIT = dict(  # sitting on the edge: thighs level, feet where they stood, hands on the bed edge beside the hips
    hips=(0, 0.27, -0.29), pelvis=(0, 0, 0), spine=(0, 8, 0), chest=(0, 4, 0), head=(0, -8, 0), feet=FEET,
    L=arm((0.3, -0.2, -0.93), (0.05, -0.95, -0.3), 40, 0, 0), R=arm((-0.45, -0.08, -0.89), (-0.3, -0.88, -0.36), 40, 0, 0),
    rest=BED)
BED_LIFT = dict(  # weight back onto the seat: the feet lift straight up while the right arm travels on to the brace
    hips=(0, 0.29, -0.29), pelvis=(8, -12, 3), spine=(0, 8, 0), chest=(0, 4, 0), head=(0, -2, 0),
    feet={'L': LEAD[:3] + (0.06,), 'R': CASUAL[:3] + (0.06,)},
    L=arm((0.42, -0.1, -0.9), (0.3, -0.55, -0.78), 40, 0, 0), R=arm((-0.7, 0.2, -0.65), (-0.45, -0.3, -0.8), 55),
    unkeyed='R',  # no keys for this arm here: it turns straight from the seat to the brace (a key here flipped the palm up)
    rest=BED)
BED_LEAN = dict(  # the torso lowers back and to the right onto the right forearm, the legs lift and start to swing
    hips=(0.02, 0.36, -0.41), pelvis=(35, -50, 8), spine=(0, 6, 0), chest=(0, 4, 0), head=(0, 14, 0),
    legs={'L': ((0.03, -0.96, -0.28), (0.0, 0.25, -0.97), 25), 'R': ((-0.03, -0.95, -0.31), (0.0, 0.3, -0.95), 25)},  # thighs high so the heels swing over the bed edge
    L=arm((0.38, 0.0, -0.93), (0.2, -0.2, -0.96), 40, 0, 0), R=dict(arm((-0.6, 0.3, -0.75), (0, 0, 0), 80, -10, 0, PLANT), at=(-0.55, 0.22, 0.6)),  # fingertip brace on the straw beside the shoulder, clear of where the torso lies (a flat palm needs more than the 50 deg wrist limit)
    rest=BED)
BED_ROLL = dict(  # halfway onto the back: the right hand stays planted on the mattress top as the shoulder lowers past it
    hips=(0.01, 0.47, -0.4), pelvis=(62, -66, 4), spine=(0, 2, 0), chest=(0, 1, 0), head=(0, 13, 0),
    legs={'L': ((0.06, -0.86, -0.5), (0.03, 0.6, -0.8), 22), 'R': ((-0.06, -0.84, -0.54), (-0.03, 0.6, -0.8), 22)},  # knees folded so the feet clear the bed edge
    L=arm((0.35, 0.1, -0.93), (0.15, -0.1, -0.98), 45, 0, 0),
    R=dict(arm((-0.45, 0.3, -0.84), (0, 0, 0), 60, -10, 0, PLANT), at=(-0.42, 0.2, 0.58)),
    rest=BED)
BED_TUCK = dict(  # on the back, knees drawn up, about to stretch out
    hips=(0, 0.58, -0.39), pelvis=(88, -82, 0), spine=(0, -2, 0), chest=(0, -2, 0), head=(0, 12, 0),
    legs={'L': ((0.08, -0.7, -0.7), (0.05, 0.6, -0.8), 20), 'R': ((-0.08, -0.7, -0.7), (-0.05, 0.6, -0.8), 20)},
    L=arm((0.19, 0.2, -0.96), (0.1, 0.03, -0.99), 70, 0, 0), R=arm((-0.18, 0.23, -0.96), (-0.1, 0.09, -0.99), 75, 0, 0),
    unkeyed='R',  # the right arm turns straight from the brace to its place by the side
    rest=BED)


def bed_lying(b=0.0):
    """Asleep on the back, arms beside the body, palms down. b: breath, 0 out .. 1 in (chest +0.8 deg)."""
    return dict(hips=(0, SURFACE_Y, -0.39), pelvis=(90, -90, 0), spine=(0, -3 + .5 * b, 0), chest=(0, -2 + .8 * b, 0), head=(-6, 12, 0),
                legs={'L': ((0.1, 0.06, -0.99), (0.1, 0.3, -0.95), 30, 30), 'R': ((-0.08, 0.04, -0.99), (-0.08, 0.28, -0.96), 30, 26)},
                L=arm((0.12, 0.23, -0.97), (0.07, 0.1, -0.99), 80, 0, 0), R=arm((-0.12, 0.23, -0.97), (-0.07, 0.1, -0.99), 80, 0, 0),  # as close as the female hips allow
                rest=BED)


# right arm held a little wide so it comes in past the hip, not through it
BED_SETTLE = dict(bed_lying(0), R=arm((-0.28, 0.23, -0.95), (-0.2, 0.1, -0.97), 78))

CLIPS = {
    # 0 stand, 16 seated, 21 feet lift, 30 lowering onto the right forearm, 41 on the back knees up, 54 asleep
    'Sleep_Bed_LieDown': dict(loop=False, keys=[(0, STAND), (16, BED_SIT), (21, BED_LIFT), (30, BED_LEAN), (35, BED_ROLL), (41, BED_TUCK), (47, BED_SETTLE), (54, bed_lying(0))]),
    'Sleep_Bed_Idle': dict(loop=True, keys=[(0, bed_lying(0)), (45, bed_lying(1)), (90, bed_lying(0))]),
    # the same path back, quicker out of the bed and steadier onto the feet
    'Sleep_Bed_GetUp': dict(loop=False, keys=[(0, bed_lying(0)), (5, BED_SETTLE), (11, BED_TUCK), (16, BED_ROLL), (21, BED_LEAN), (28, BED_LIFT), (33, BED_SIT), (48, STAND)]),
}


def floor_depth(obj, action):
    """(worst depth of any skin vertex below the floor, its frame, its bone): check_clip2 does not test the floor.
    Must stay >= -0.01 (a planted palm may press 1 cm)."""
    body = cr._body(obj); groups = {g.index: g.name for g in body.vertex_groups}
    dg = bpy.context.evaluated_depsgraph_get(); ad = obj.animation_data; saved = ad.action; ad.action = action
    a, b = [int(x) for x in action.frame_range]; worst = (9.0, a, '')
    for f in range(a, b + 1):
        bpy.context.scene.frame_set(f)
        ev = body.evaluated_get(dg); mw = body.matrix_world
        z, i = min(((mw @ v.co).z, v.index) for v in ev.data.vertices)
        if z < worst[0]: worst = (round(z, 3), f, groups[max(body.data.vertices[i].groups, key=lambda g: g.weight).group])
    ad.action = saved
    return worst


def bake_all(obj, suffix):
    ad = obj.animation_data_create(); tracks = list(ad.nla_tracks)
    for t in tracks: t.mute = True
    rig = cr.Rig(obj); out = {n + suffix: bake(rig, n + suffix, c['keys'], c['loop']) for n, c in CLIPS.items()}
    ad.action = None
    for t in tracks: t.mute = False
    return out
