"""Key-pose authoring helpers for Primal's combat animation library.

Each key pose is a small dict of intent (stance, torso turn, where the weapon grip is and
which way the weapon points). solve_key() turns it into FK bone rotations on a rig, using
two-bone IK only to place limbs, then the clip is baked as ordinary quaternion keys.
Character space: forward -Y, left +X, up +Z, origin between the feet. Specs are authored
on the male Avg rig and scaled by rig height for other bodies.
"""
import bpy, math
from mathutils import Vector, Matrix, Quaternion

FWD, UP = Vector((0, -1, 0)), Vector((0, 0, 1))
GRIP_TILT = math.radians(35)  # diagonal swinging grip: shaft leans 35 deg from the thumb line toward the fingertips
MALE_HEIGHT_HIPS = 0.870
# Grip correction fitted by hand by the user on the male rig, in the Prop.R frame (+Z = back of the hand):
# the shaft turns ~29 deg toward the thumb line and the handle sits 3.5 cm deeper toward the palm.
GRIP_FIX_ROT = Matrix(((0.8549, -0.4956, 0.1535), (0.4749, 0.8666, 0.1531), (-0.2088, -0.0580, 0.9762)))
GRIP_FIX_POS = Vector((-0.0071, 0.0043, -0.0355))


def rad(d): return math.radians(d)


def rot(axis, deg): return Matrix.Rotation(rad(deg), 3, axis)


def euler(yaw=0, pitch=0, roll=0):
    """World-axis rotation: yaw about +Z (positive turns the chest to the character's left),
    pitch about +X (positive leans forward), roll about -Y (positive leans to the character's right)."""
    return rot('Z', yaw) @ rot('X', pitch) @ Matrix.Rotation(rad(roll), 3, Vector((0, -1, 0)))  # +pitch: forward (toward -Y)


def frame(y, hint_x):
    """Orthonormal 3x3 with columns X, Y, Z; Y exact, X as close to hint_x as possible."""
    y = y.normalized(); x = (hint_x - y * hint_x.dot(y)).normalized(); z = x.cross(y)
    return Matrix((x, y, z)).transposed()


class Rig:
    def __init__(self, obj):
        self.obj = obj
        self.rest = {b.name: b.matrix_local.copy() for b in obj.data.bones}
        self.len = {b.name: b.length for b in obj.data.bones}
        self.scale = obj.data.bones['Hips'].head_local.z / MALE_HEIGHT_HIPS
        self.hand = {s: self._hand_axes(s) for s in 'LR'}
        self.torso = Matrix.Identity(3)  # world turn of the chest; the clavicles ride on it

    def _hand_axes(self, s):
        """Thumb and palm directions in Hand.<s> local space, from the Thumb bone or else the body mesh."""
        palm = Vector((0, 0, -1))  # measured: back of hand is +Z on both sides of these rigs
        if 'Thumb.' + s in self.rest:
            x = (self.rest['Hand.' + s].inverted() @ self.rest['Thumb.' + s].translation).x
            return Vector((1 if x > 0 else -1, 0, 0)), palm
        body = next(c for c in self.obj.children if c.type == 'MESH' and 'Hand.' + s in c.vertex_groups and not c.name.startswith('Loincloth'))
        g = body.vertex_groups['Hand.' + s].index; inv = self.rest['Hand.' + s].inverted(); L = self.len['Hand.' + s]
        pts = [inv @ v.co for v in body.data.vertices if any(x.group == g and x.weight > .6 for x in v.groups)]
        near = [p for p in pts if .12 * L < p.y < .4 * L] or pts
        thumb = Vector((1 if sum(p.x for p in near) > 0 else -1, 0, 0))
        palm = Vector((0, 0, -1))  # measured: back of hand is +Z on both sides of these rigs
        return thumb, palm

    def prop_local(self, s):
        """Prop.<s> frame in Hand.<s> local space: origin at the grip, +Y along the shaft toward the head,
        +X the working face (perpendicular to the shaft, in the palm plane, toward the fingertips)."""
        thumb, palm = self.hand[s]; L = self.len['Hand.' + s]
        shaft = (thumb * math.cos(GRIP_TILT) + Vector((0, 1, 0)) * math.sin(GRIP_TILT)).normalized()
        face = Vector((0, 1, 0)) - shaft * shaft.y
        M = frame(shaft, face).to_4x4(); M.translation = Vector((0, .5 * L, 0)) + palm * .012 * self.scale
        # the user's hand-fitted correction on the male Avg rig (2026-11-30): club seated in the palm, not the mitten
        D = GRIP_FIX_ROT.to_4x4(); D.translation = GRIP_FIX_POS * self.scale
        if s == 'L':  # Prop.L is the mirror image: its Z points to the palm
            S = Matrix.Diagonal((1, 1, -1, 1)); D = S @ D @ S
        return M @ D

    # --- posing -------------------------------------------------------------------------
    def put(self, name, M):
        pb = self.obj.pose.bones[name]; pb.matrix = M; bpy.context.view_layer.update()

    def world(self, name): return self.obj.pose.bones[name].matrix.copy()

    def fk(self, name, delta3, origin=None):
        """Bone keeps its rest orientation turned by delta3 (world axes); head at origin or where its parent put it."""
        pb = self.obj.pose.bones[name]
        if origin is None:
            par = pb.parent; pr = self.rest[par.name]
            origin = par.matrix @ (pr.inverted() @ self.rest[name].translation)
        M = (delta3 @ self.rest[name].to_3x3()).to_4x4(); M.translation = origin; self.put(name, M); return delta3

    def two_bone(self, a, b, root, target, pole):
        la, lb = self.len[a], self.len[b]; d = target - root; dist = min(d.length, (la + lb) * .999)
        dn = d.normalized(); p = (pole - dn * pole.dot(dn)).normalized()
        x = (la * la - lb * lb + dist * dist) / (2 * dist); h = math.sqrt(max(la * la - x * x, 0))
        elbow = root + dn * x + p * h
        return elbow, root + dn * dist

    def aim(self, name, head, tail, hinge=None):
        """Point bone from head to tail with the smallest turn from rest (or with its X on the hinge axis)."""
        r3 = self.rest[name].to_3x3(); y = (tail - head).normalized()
        if hinge is None:
            q = r3.col[1].rotation_difference(y); M = (q.to_matrix() @ r3).to_4x4()
        else:
            M = frame(y, hinge).to_4x4()
        M.translation = head; self.put(name, M); return M

    def arm(self, s, grip, shaft, face, pole, shrug=(0, 0)):
        """Hand holds Prop.<s> at grip with the weapon's +Y on shaft and +X toward face.
        pole: direction the elbow points. shrug: (raise, protract) degrees for the clavicle."""
        side = 1 if s == 'L' else -1
        sh = self.fk('Shoulder.' + s, self.torso @ rot("Y", -side * shrug[0]) @ rot("Z", -side * shrug[1]))  # clavicle rides on the chest
        weapon = frame(shaft, face).to_4x4(); weapon.translation = grip
        hand = weapon @ self.prop_local(s).inverted()
        wrist = hand.translation; root = self.world('UpperArm.' + s).translation
        elbow, wrist = self.two_bone('UpperArm.' + s, 'LowerArm.' + s, root, wrist, pole)
        # elbow hinge: the rest arm's hinge (arm x forward) carried with the limb
        hinge = (elbow - root).cross(wrist - elbow)
        if hinge.length < 1e-4: hinge = (elbow - root).cross(FWD)
        hinge.normalize()
        rest_hinge_local = self._rest_hinge(s)
        up = self.aim('UpperArm.' + s, root, elbow, None)
        # roll the upper arm so its rest hinge axis lines up with the actual hinge
        y = (elbow - root).normalized(); cur = (up.to_3x3() @ rest_hinge_local); cur = (cur - y * cur.dot(y)).normalized()
        ang = cur.angle(hinge); sgn = 1 if cur.cross(hinge).dot(y) > 0 else -1
        U = (Quaternion(y, sgn * ang).to_matrix() @ up.to_3x3()).to_4x4(); U.translation = root; self.put('UpperArm.' + s, U)
        # forearm: pure hinge from the upper arm, then pronation shared with the hand
        yl = (wrist - elbow).normalized(); q = y.rotation_difference(yl)
        F0 = q.to_matrix() @ U.to_3x3() @ (self.rest['UpperArm.' + s].to_3x3().inverted() @ self.rest['LowerArm.' + s].to_3x3())
        h3 = hand.to_3x3(); rel = F0.inverted() @ h3
        rest_wrist = self.rest['LowerArm.' + s].to_3x3().inverted() @ self.rest['Hand.' + s].to_3x3()
        rel = rel @ rest_wrist.inverted()
        twist = swing_twist(rel.to_quaternion(), Vector((0, 1, 0)))[1]
        pron = twist_angle(twist, Vector((0, 1, 0)))
        self._forearm(s, F0, elbow, yl, pron)
        H = h3.to_4x4(); H.translation = self.world('LowerArm.' + s) @ Vector((0, self.len['LowerArm.' + s], 0)); self.put('Hand.' + s, H)
        return self.wrist_report(s, pron)

    def arm_fk(self, s, udir, fdir, pron=0, flex=0, ulnar=0, shrug=(0, 0)):
        """Forward-kinematic arm: upper arm and forearm directions (character space), forearm pronation (+ turns
        the palm down from thumb-up), wrist flexion (+ toward the palm) and ulnar deviation (+ toward the little
        finger), all in degrees. The weapon simply follows the hand."""
        side = 1 if s == 'L' else -1
        self.fk('Shoulder.' + s, self.torso @ rot("Y", -side * shrug[0]) @ rot("Z", -side * shrug[1]))
        root = self.world('UpperArm.' + s).translation
        elbow = root + udir.normalized() * self.len['UpperArm.' + s]
        wrist = elbow + fdir.normalized() * self.len['LowerArm.' + s]
        hinge = (elbow - root).cross(wrist - elbow)
        if hinge.length < 1e-4: hinge = (elbow - root).cross(FWD)
        hinge.normalize()
        up = self.aim('UpperArm.' + s, root, elbow, None)
        y = (elbow - root).normalized(); cur = (up.to_3x3() @ self._rest_hinge(s)); cur = (cur - y * cur.dot(y)).normalized()
        ang = cur.angle(hinge); sgn = 1 if cur.cross(hinge).dot(y) > 0 else -1
        U = (Quaternion(y, sgn * ang).to_matrix() @ up.to_3x3()).to_4x4(); U.translation = root; self.put('UpperArm.' + s, U)
        yl = (wrist - elbow).normalized(); q = y.rotation_difference(yl)
        F0 = q.to_matrix() @ U.to_3x3() @ (self.rest['UpperArm.' + s].to_3x3().inverted() @ self.rest['LowerArm.' + s].to_3x3())
        thumb = self.hand[s][0]
        p = rad(pron) * thumb.x  # same anatomical sense on both sides
        self._forearm(s, F0, elbow, yl, p)
        rest_wrist = self.rest['LowerArm.' + s].to_3x3().inverted() @ self.rest['Hand.' + s].to_3x3()
        W = rot('Z', ulnar * thumb.x) @ rot('X', -flex)
        H = (Quaternion(yl, p).to_matrix() @ F0 @ rest_wrist @ W).to_4x4()
        H.translation = self.world('LowerArm.' + s) @ Vector((0, self.len['LowerArm.' + s], 0)); self.put('Hand.' + s, H)
        return self.wrist_report(s, p)

    def curl(self, s, fingers, thumb, adduct=0):
        """Closes Fingers.<s> toward the palm and folds Thumb.<s> across it, in the hand's own frame."""
        if 'Fingers.' + s not in self.rest: return
        H = self.world('Hand.' + s); Hr = self.rest['Hand.' + s].inverted(); tx = self.hand[s][0].x
        for name, R in (('Fingers.' + s, rot('X', -fingers)), ('Thumb.' + s, rot('Y', thumb * tx) @ rot('Z', adduct * tx))):
            rel = Hr @ self.rest[name]
            M = H @ Matrix.Translation(rel.translation) @ R.to_4x4() @ rel.to_3x3().to_4x4()
            self.put(name, M)

    def _rest_hinge(self, s):
        r = self.rest['UpperArm.' + s].to_3x3(); y = r.col[1]
        hinge = y.cross(FWD)  # flexion brings the forearm forward
        return r.inverted() @ hinge.normalized()

    def forearm_twist(self, s):
        return 'LowerArmTwist.' + s if 'LowerArmTwist.' + s in self.rest else 'LowerArm.' + s

    def _forearm(self, s, F0, elbow, yl, pron):
        """LowerArm is a pure hinge (no twist reaches the elbow ring); LowerArmTwist carries 60% of the pronation
        and the hand the rest. Without a twist bone, LowerArm carries the 60% as before."""
        T = (Quaternion(yl, pron * .6).to_matrix() @ F0).to_4x4()
        tw = self.forearm_twist(s)
        F = F0.to_4x4() if tw != 'LowerArm.' + s else T.copy(); F.translation = elbow; self.put('LowerArm.' + s, F)
        if tw != 'LowerArm.' + s:
            T.translation = F @ (self.rest['LowerArm.' + s].inverted() @ self.rest[tw].translation); self.put(tw, T)

    def wrist_report(self, s, pron):
        """Hand angle relative to the forearm: flexion(+)/extension, ulnar(+)/radial deviation, twist."""
        F = self.world(self.forearm_twist(s)).to_3x3(); H = self.world('Hand.' + s).to_3x3()
        rest_wrist = self.rest['LowerArm.' + s].to_3x3().inverted() @ self.rest['Hand.' + s].to_3x3()
        rel = rest_wrist.inverted() @ (F.inverted() @ H)
        thumb, palm = self.hand[s]
        y = rel.col[1]  # where the fingertips point in the forearm-neutral hand frame
        flex = math.degrees(math.atan2(y.dot(palm), y.y))
        dev = math.degrees(math.atan2(-y.dot(thumb), y.y))
        tw = math.degrees(twist_angle(swing_twist(rel.to_quaternion(), Vector((0, 1, 0)))[1], Vector((0, 1, 0))))
        return dict(flex=round(flex), ulnar=round(dev), hand_twist=round(tw), pronation=round(math.degrees(pron)))

    def leg(self, s, foot, yaw=0, heel=0, pivot=0):
        """foot: ankle (x, y) when flat at `yaw`. heel: heel lift (deg) and pivot: extra turn (deg), both about the
        ball of the foot, which stays planted (rear-foot pivot as the hips open)."""
        root = self.world('UpperLeg.' + s).translation
        a0, b0 = self.rest['Foot.' + s].translation, self.rest['Toes.' + s].translation
        ankle = foot + Vector((0, 0, a0.z)); ball = ankle + rot('Z', yaw) @ (b0 - a0)
        turn = rot('Z', yaw + pivot); lateral = turn @ Vector((1, 0, 0))
        lift = Matrix.Rotation(rad(heel), 3, lateral)
        if (lift @ (a0 - b0)).z < (a0 - b0).z: lift = Matrix.Rotation(-rad(heel), 3, lateral)
        R = lift @ turn; ankle = ball + R @ (a0 - b0)
        pole = turn @ FWD
        knee, ankle = self.two_bone('UpperLeg.' + s, 'LowerLeg.' + s, root, ankle, pole)
        self.aim('UpperLeg.' + s, root, knee); self.aim('LowerLeg.' + s, knee, ankle)
        self.fk('Foot.' + s, R, ankle)
        self.fk('Toes.' + s, turn)

    def reset(self):
        for pb in self.obj.pose.bones:
            pb.rotation_mode = 'QUATERNION'; pb.location = (0, 0, 0); pb.rotation_quaternion = (1, 0, 0, 0); pb.scale = (1, 1, 1)
        bpy.context.view_layer.update()


def swing_twist(q, axis):
    p = Vector((q.x, q.y, q.z)).project(axis)
    t = Quaternion((q.w, p.x, p.y, p.z)); t = t.normalized() if t.magnitude > 1e-6 else Quaternion()
    return q @ t.inverted(), t


def twist_angle(t, axis):
    a = 2 * math.atan2(Vector((t.x, t.y, t.z)).dot(axis), t.w)
    return (a + math.pi) % (2 * math.pi) - math.pi


def V(*a): return Vector(a)


def solve_key(rig, k):
    """k: dict(hips=(x,y,z offset), pelvis=(yaw,pitch,roll), spine=(...), chest=(...), look=(yaw,pitch),
    feet={'L':(x,y,yaw), 'R':(...)}, R=dict(grip,shaft,face,pole,shrug), L=dict(...))."""
    s = rig.scale; rig.reset(); rep = {}
    hips0 = rig.rest['Hips'].translation
    d = euler(*k.get('pelvis', (0, 0, 0))); rig.fk('Hips', d, hips0 + V(*k.get('hips', (0, 0, 0))) * s)
    d = d @ euler(*k.get('spine', (0, 0, 0))); rig.fk('Spine', d)
    d = d @ euler(*k.get('chest', (0, 0, 0))); rig.fk('Chest', d); rig.torso = d
    lyaw, lpitch = k.get('look', (0, 0))
    # neck and head undo the torso turn so the eyes stay on the target
    tor = d.to_quaternion(); head_d = euler(lyaw, -lpitch, 0).to_quaternion()  # look pitch: negative = eyes down
    rig.fk('Neck', tor.slerp(head_d, .5).to_matrix()); rig.fk('Head', head_d.to_matrix())
    for side in 'LR':
        f = (tuple(k['feet'][side]) + (0, 0, 0))[:6]; rig.leg(side, V(f[0], f[1], f[5]) * s, f[2], f[3], f[4])
    for side in sorted('LR', key=lambda x: 'support' in (k.get(x) or {})):  # support hands after the weapon hand
        a = k.get(side)
        if a and 'support' in a:
            rep[side] = support_arm(rig, side, a)
        elif a and 'fk' in a:
            u, f, pr, fl, ul = a['fk']
            rep[side] = rig.arm_fk(side, V(*u), V(*f), pr, fl, ul, a.get('shrug', (0, 0)))
        elif a:
            rep[side] = arm_best(rig, side, a)
        else:
            rig.fk('Shoulder.' + side, rig.torso)
        rig.curl(side, *(a.get('curl', GRIP_CURL) if a else RELAXED))
    return rep


GRIP_CURL = (95, 55, 15)   # fingers, thumb fold, thumb adduction (deg): closed around a 3-4 cm handle
FIST = (115, 60, 25)
RELAXED = (25, 10, 5)


def wrist_cost(r):
    f, u, P = r['flex'], r['ulnar'], r['pronation']
    over = max(0, f - 65) + max(0, -f - 50) + max(0, u - 30) + max(0, -u - 20) + max(0, abs(P) - 85)
    return over * over * 10 + (f * f + u * u + .3 * P * P) / 100


def support_arm(rig, s, a, fixed=None):
    """Two-handed support grip: the hand holds the weapon in the other hand at a['support'] metres along its shaft
    (constant spacing), palm a['palm'] given in that weapon's Prop frame, elbow toward a['pole']."""
    other = 'R' if s == 'L' else 'L'; P = rig.world('Prop.' + other)
    y = P.col[1].to_3d().normalized(); grip = P.translation + y * a['support'] * rig.scale
    spec = dict(a, grip=tuple(grip / rig.scale), shaft=tuple(y), palm=tuple(P.to_3x3() @ V(*a['palm'])))
    return arm_best(rig, s, spec, fixed)


def arm_best(rig, s, a, fixed=None):
    """Holds the weapon as specified, but lets the roll about the shaft and the elbow direction move a little
    (roll within a['roll_free'] deg, elbow within 40 deg) to keep the wrist inside comfortable limits.
    fixed=(roll, pole offset) skips the search (per-frame re-solves between keys)."""
    sc = rig.scale; grip = V(*a['grip']) * sc; shaft = V(*a['shaft']).normalized()
    palm0 = V(*a['palm']); palm0 = (palm0 - shaft * palm0.dot(shaft)).normalized()
    pole0 = V(*a['pole']).normalized(); shrug = a.get('shrug', (0, 0)); free = a.get('roll_free', 45)
    axis = (grip - rig.world('UpperArm.' + s).translation).normalized()
    best = None
    if fixed is not None:
        r, p = fixed; palm = Quaternion(shaft, rad(r)) @ palm0; pole = Quaternion(axis, rad(p)) @ pole0
        rep = rig.arm(s, grip, shaft, face_of(s, palm, shaft), pole, shrug); rep.update(roll=r, pole=p)
        return rep
    for r in range(-free, free + 1, 15):
        palm = Quaternion(shaft, rad(r)) @ palm0
        for p in (-40, -20, 0, 20, 40):
            pole = Quaternion(axis, rad(p)) @ pole0
            rep = rig.arm(s, grip, shaft, face_of(s, palm, shaft), pole, shrug)
            c = wrist_cost(rep) + (r * r + p * p) / 1500
            if best is None or c < best[0]: best = (c, palm, pole, r, p)
    c, palm, pole, r, p = best
    rep = rig.arm(s, grip, shaft, face_of(s, palm, shaft), pole, shrug); rep.update(roll=r, pole=p)
    return rep


def face_of(s, palm, shaft):
    """Prop +X from the palm direction; the left prop frame is the mirror image, so the cross product flips."""
    return palm.cross(shaft) if s == 'R' else shaft.cross(palm)


def key_pose(rig, frame_no, bones=None):
    prev = getattr(rig, '_prev', {})
    for pb in rig.obj.pose.bones:
        if bones and pb.name not in bones: continue
        q = pb.rotation_quaternion.copy()
        if pb.name in prev and prev[pb.name].dot(q) < 0: q.negate(); pb.rotation_quaternion = q
        prev[pb.name] = q.copy()
        pb.keyframe_insert('rotation_quaternion', frame=frame_no, group=pb.name)
        if pb.name == 'Hips': pb.keyframe_insert('location', frame=frame_no, group=pb.name)
    rig._prev = prev


def bake(rig, name, keys, loop=False):
    """keys: list of (frame, spec). Writes one action; returns per-key wrist reports."""
    obj = rig.obj
    act = bpy.data.actions.get(name)
    if act: bpy.data.actions.remove(act)
    act = bpy.data.actions.new(name); act.use_fake_user = True
    obj.animation_data_create(); obj.animation_data.action = act
    rig._prev = {}; reports = []
    for f, spec in keys:
        reports.append((f, solve_key(rig, spec))); key_pose(rig, f)
    for fc in fcurves(act):
        for kp in fc.keyframe_points:
            kp.interpolation = 'BEZIER'; kp.handle_left_type = kp.handle_right_type = 'AUTO_CLAMPED'
        if loop:
            fc.modifiers.new('CYCLES')
        fc.update()
    plant_feet(rig, keys)
    hold_support(rig, keys, reports)
    act.frame_range = (keys[0][0], keys[-1][0]); act.use_frame_range = True
    return reports


ARM = ('Shoulder', 'UpperArm', 'LowerArm', 'LowerArmTwist', 'Hand', 'Fingers', 'Thumb')


def hold_support(rig, keys, reports):
    """Between two keys that both hold a support grip, re-solve that hand on every frame against the interpolated
    weapon, so it stays on the haft at constant spacing instead of drifting with the interpolated bones."""
    sc = bpy.context.scene; rep = dict(reports)
    for s in 'LR':
        for (f0, a), (f1, b) in zip(keys, keys[1:]):
            A, B = a.get(s) or {}, b.get(s) or {}
            if 'support' not in A or 'support' not in B: continue
            ra, rb = rep[f0][s], rep[f1][s]
            for f in range(f0 + 1, f1):
                t = (f - f0) / (f1 - f0); t = t * t * (3 - 2 * t)
                sc.frame_set(f)
                rig.torso = rig.world('Chest').to_3x3() @ rig.rest['Chest'].to_3x3().inverted()
                spec = {k: A[k] for k in A}
                for k in ('support', 'palm', 'pole'):
                    spec[k] = A[k] + (B[k] - A[k]) * t if k == 'support' else tuple(x + (y - x) * t for x, y in zip(A[k], B[k]))
                r0 = ra['roll'] + (rb['roll'] - ra['roll']) * t; p0 = ra['pole'] + (rb['pole'] - ra['pole']) * t
                prev = getattr(rig, '_sup_prev', None) if f > f0 + 1 else (ra['roll'], ra['pole'])
                best = None
                for dr in (-40, -30, -20, -10, 0, 10, 20, 30, 40):      # search around the interpolated roll, kept smooth
                    for dp in (-20, 0, 20):
                        rr, pp = r0 + dr, p0 + dp
                        rep_ = support_arm(rig, s, spec, (rr, pp))
                        c = wrist_cost(rep_) + ((rr - prev[0]) ** 2 + (pp - prev[1]) ** 2) / 150 + (dr * dr + dp * dp) / 600
                        if best is None or c < best[0]: best = (c, rr, pp)
                support_arm(rig, s, spec, best[1:]); rig._sup_prev = best[1:]
                rig.curl(s, *spec.get('curl', GRIP_CURL))
                key_pose(rig, f, {n + '.' + s for n in ARM})


LEGS = ('UpperLeg', 'LowerLeg', 'Foot', 'Toes')


def plant_feet(rig, keys):
    """The torso turns between key poses would drag the feet; re-solve the legs every frame against the
    (interpolated) foot placements and key them, so planted feet stay planted."""
    sc = bpy.context.scene; s = rig.scale
    foot = lambda k, side: (tuple(k[1]['feet'][side]) + (0, 0, 0))[:6]

    def lerp(ks, f, comps, lifted=()):
        i = max(j for j in range(len(ks)) if ks[j][0] <= f); a = ks[i]; b = ks[min(i + 1, len(ks) - 1)]
        t = 0 if b[0] == a[0] else (f - a[0]) / (b[0] - a[0])
        if any(a[0] < k < b[0] for k in lifted):  # a step: the foot clears the ground before it travels, lands after
            t = min(1, max(0, (t - .2) / .6))
        t = t * t * (3 - 2 * t)
        return {c: a[1][c] + (b[1][c] - a[1][c]) * t for c in comps}
    for f in range(keys[0][0], keys[-1][0] + 1):
        sc.frame_set(f)
        for side in 'LR':
            fk = [(k[0], foot(k, side)) for k in keys]
            # a step: the foot travels in one smooth move between the keys where it is grounded; lifted keys
            # only set the height (and do not stop the foot mid-air)
            ground = [k for k in fk if k[1][5] == 0] or fk
            p = lerp(ground, f, range(5), [k[0] for k in fk if k[1][5] > 0]); p.update(lerp(fk, f, (5,)))
            rig.leg(side, V(p[0], p[1], p[5]) * s, p[2], p[3], p[4])
        key_pose(rig, f, {n + '.' + side for n in LEGS for side in 'LR'})


def fcurves(act):
    if hasattr(act, 'fcurves') and len(act.fcurves): return list(act.fcurves)
    out = []
    for layer in getattr(act, 'layers', []):
        for strip in layer.strips:
            for bag in strip.channelbags: out.extend(bag.fcurves)
    return out


def add_props(obj):
    """Adds or refits the non-deforming Prop.L / Prop.R grip bones (children of the hands)."""
    rig = Rig(obj); locs = {s: rig.rest['Hand.' + s] @ rig.prop_local(s) for s in 'LR'}
    bpy.context.view_layer.objects.active = obj; bpy.ops.object.mode_set(mode='EDIT'); eb = obj.data.edit_bones
    for s in 'LR':
        b = eb.get('Prop.' + s) or eb.new('Prop.' + s); M = locs[s]
        b.head = M.translation; b.tail = M.translation + M.col[1].to_3d() * .1; b.align_roll(M.col[2].to_3d())
        b.parent = eb['Hand.' + s]; b.use_deform = False; b.use_connect = False
    bpy.ops.object.mode_set(mode='OBJECT')


def hold(weapon, obj, s='R'):
    """Parents a weapon (grip at origin, shaft +Z, face +X in Blender) to Prop.<s>."""
    weapon.parent = obj; weapon.parent_type = 'BONE'; weapon.parent_bone = 'Prop.' + s
    weapon.matrix_parent_inverse = Matrix.Identity(4)
    weapon.matrix_basis = Matrix.Translation((0, -.1, 0)) @ Matrix.Rotation(-math.pi / 2, 4, 'X')


def bake_all(obj, clips, suffix):
    """Bakes every clip onto obj with its review NLA muted, then restores the review track."""
    ad = obj.animation_data_create(); tracks = list(ad.nla_tracks)
    for t in tracks: t.mute = True
    rig = Rig(obj); reports = {n: bake(rig, n + suffix, c['keys'], c['loop']) for n, c in clips.items()}
    ad.action = None
    for t in tracks: t.mute = False
    return reports


def review_track(obj, seq):
    """seq: list of (action name, start frame, optional end frame in the action). Review only; not exported."""
    ad = obj.animation_data_create(); tr = ad.nla_tracks.get('Review') or ad.nla_tracks.new(); tr.name = 'Review'
    for s in list(tr.strips): tr.strips.remove(s)
    end = 0
    for i, item in enumerate(seq):
        a = bpy.data.actions[item[0]]; s = tr.strips.new(f'{item[0]}_{i}', item[1], a)
        if len(item) > 2: s.action_frame_end = item[2]
        end = s.frame_end
    return end


def export_fbx(obj, clips, suffix, path):
    """One take per clip, named exactly as the clip (no rig prefix). Armature only; Prop/Fingers/Thumb included."""
    ad = obj.animation_data; saved = [(t, t.mute) for t in ad.nla_tracks]
    for t in ad.nla_tracks: t.mute = True
    made = []
    for n in clips:
        t = ad.nla_tracks.new(); t.name = n; t.strips.new(n, int(bpy.data.actions[n + suffix].frame_range[0]), bpy.data.actions[n + suffix]); made.append(t)
    ad.action = None
    for o in bpy.context.view_layer.objects: o.select_set(False)
    obj.select_set(True); bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE'}, add_leaf_bones=False,
                             bake_anim=True, bake_anim_use_nla_strips=True, bake_anim_use_all_actions=False,
                             bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0, armature_nodetype='NULL')
    for t in made: ad.nla_tracks.remove(t)
    for t, m in saved: t.mute = m


# --- validation -------------------------------------------------------------------------
TORSO = ('Hips', 'Spine', 'Chest', 'Neck', 'Head')
LIMIT = dict(elbow=145, knee=140, flex=65, ext=50, ulnar=30, radial=20, hand_twist=34, spine_twist=60,
             weapon_gap=.04, arm_gap=.03, elbow_volume=.25)


def capsules(obj):
    """Per deforming bone: (radius) from the skinned mesh at rest, 75th percentile of vertex distance to the bone."""
    body = next(c for c in obj.children if c.type == 'MESH' and 'Chest' in c.vertex_groups and not c.name.startswith('Loincloth'))
    out = {}
    for b in obj.data.bones:
        if b.name not in body.vertex_groups: continue
        g = body.vertex_groups[b.name].index; a, t = b.head_local, b.tail_local
        d = sorted(_seg_dist(v.co, a, t) for v in body.data.vertices if any(x.group == g and x.weight > .6 for x in v.groups))
        if d: out[b.name] = d[int(len(d) * .75)]
    return out


def _seg_dist(p, a, b):
    ab = b - a; t = max(0, min(1, (p - a).dot(ab) / max(ab.length_squared, 1e-9))); return (p - (a + ab * t)).length


def _seg_seg(a, b, c, d, n=12):
    return min(_seg_dist(a + (b - a) * (i / n), c, d) for i in range(n + 1))


def check_clip(obj, action, weapons=(), step=.5):
    """Samples the action every `step` frames and returns (violations, worst values).
    weapons: list of (side, length_from_grip, pommel_length, head_radius)."""
    sc = bpy.context.scene; ad = obj.animation_data; muted = [(t, t.mute) for t in ad.nla_tracks]
    for t in ad.nla_tracks: t.mute = True
    ad.action = action; cap = capsules(obj); rig = Rig(obj)
    a0, a1 = action.frame_range; f = a0; bad = []; worst = {}
    seg = lambda n: (obj.pose.bones[n].head.copy(), obj.pose.bones[n].tail.copy())
    def note(k, v, lim, fr, more=True):
        if (k not in worst) or (v > worst[k][0] if more else v < worst[k][0]): worst[k] = (round(v, 3), round(fr, 1))
        if (v > lim) if more else (v < lim): bad.append((round(fr, 1), k, round(v, 3)))
    feet0 = None
    while f <= a1 + 1e-6:
        sc.frame_set(int(f), subframe=f - int(f)); pb = obj.pose.bones
        for s in 'LR':
            u, l = pb['UpperArm.' + s], pb['LowerArm.' + s]
            note('elbow.' + s, math.degrees((u.tail - u.head).angle(l.tail - l.head)), LIMIT['elbow'], f)
            ul, ll = pb['UpperLeg.' + s], pb['LowerLeg.' + s]
            note('knee.' + s, math.degrees((ul.tail - ul.head).angle(ll.tail - ll.head)), LIMIT['knee'], f)
            r = rig.wrist_report(s, 0)
            note('wrist_flex.' + s, r['flex'], LIMIT['flex'], f); note('wrist_ext.' + s, -r['flex'], LIMIT['ext'], f)
            note('ulnar.' + s, r['ulnar'], LIMIT['ulnar'], f); note('radial.' + s, -r['ulnar'], LIMIT['radial'], f)
            note('hand_twist.' + s, abs(r['hand_twist']), LIMIT['hand_twist'], f)
            # forearm and hand clear of the torso and head
            for limb in ('LowerArm.' + s, 'Hand.' + s):
                la, lb = seg(limb)
                for t in ('Spine', 'Chest', 'Head', 'Neck'):
                    gap = _seg_seg(la, lb, *seg(t)) - cap.get(t, .1) - cap.get(limb, .04)
                    note('gap.%s~%s' % (limb, t), gap, LIMIT['arm_gap'], f, more=False)
        # arms clear of each other
        gap = _seg_seg(*seg('LowerArm.L'), *seg('LowerArm.R')) - cap.get('LowerArm.L', .04) - cap.get('LowerArm.R', .04)
        note('gap.forearms', gap, LIMIT['arm_gap'], f, more=False)
        # spine twist: chest heading vs hips heading
        hx = (pb['Hips'].matrix.to_3x3() @ Vector((1, 0, 0))); cx = (pb['Chest'].matrix.to_3x3() @ Vector((1, 0, 0)))
        hx.z = cx.z = 0; note('spine_twist', math.degrees(hx.angle(cx)), LIMIT['spine_twist'], f)
        for side, length, pommel, head_r in weapons:
            P = pb['Prop.' + side].matrix; y = P.col[1].to_3d(); g = P.translation
            for t in TORSO + ('UpperLeg.L', 'UpperLeg.R', 'UpperArm.L', 'UpperArm.R', 'LowerArm.L' if side == 'R' else 'LowerArm.R'):
                gap = _seg_seg(g + y * .09, g + y * length, *seg(t)) - cap.get(t, .08) - head_r
                note('weapon~' + t, gap, LIMIT['weapon_gap'], f, more=False)
                if pommel > .03:
                    gap = _seg_seg(g - y * .07, g - y * pommel, *seg(t)) - cap.get(t, .08) - .02
                    note('pommel~' + t, gap, LIMIT['weapon_gap'] * .5, f, more=False)
        feet = [pb['Toes.L'].head.copy(), pb['Toes.R'].head.copy()]  # the ball of the foot stays planted
        if feet0 is None: feet0 = feet
        note('foot_slide', max((feet[i] - feet0[i]).length for i in range(2)), .01, f)
        f += step
    ad.action = None
    for t, m in muted: t.mute = m
    return bad, worst


GROUPS = dict(torso=('Hips', 'Spine', 'Chest', 'Neck', 'Head', 'Shoulder.L', 'Shoulder.R'),
              armL=('UpperArm.L', 'LowerArm.L', 'LowerArmTwist.L', 'Hand.L', 'Fingers.L', 'Thumb.L'),
              armR=('UpperArm.R', 'LowerArm.R', 'LowerArmTwist.R', 'Hand.R', 'Fingers.R', 'Thumb.R'),
              legs=('UpperLeg.L', 'LowerLeg.L', 'UpperLeg.R', 'LowerLeg.R'))
DEPTH = dict(torso=.06, armL=.05, armR=.05, legs=.06)  # trust 'behind the face' only this close; penetrations start shallow
FOREARM = {s: ('LowerArm.' + s, 'LowerArmTwist.' + s, 'Hand.' + s, 'Fingers.' + s, 'Thumb.' + s) for s in 'LR'}


def _body(obj):
    return next(c for c in obj.children if c.type == 'MESH' and 'Chest' in c.vertex_groups and not c.name.startswith('Loincloth'))


def _owner(body):
    """Dominant deform bone per vertex."""
    names = {g.index: g.name for g in body.vertex_groups}
    return [names[max(v.groups, key=lambda x: x.weight).group] if v.groups else None for v in body.data.vertices]


def surface_gaps(obj, body, owner, weapons):
    """Signed clearances on the deformed mesh (negative = penetrating), world space."""
    from mathutils.bvhtree import BVHTree
    dg = bpy.context.evaluated_depsgraph_get(); ev = body.evaluated_get(dg); me = ev.to_mesh(); W = body.matrix_world
    co = [W @ v.co for v in me.vertices]
    def tree(group):
        polys = [list(p.vertices) for p in me.polygons if sum(owner[i] in group for i in p.vertices) * 2 > len(p.vertices)]
        return BVHTree.FromPolygons(co, polys, all_triangles=False) if polys else None
    def signed(tr, p, depth=.1):
        hit = tr.find_nearest(p)
        if hit[0] is None: return 9
        loc, n, _, d = hit; return d if (p - loc).dot(n) >= 0 or d > depth else -d  # inside only within the part's thickness
    trees = {k: tree(v) for k, v in GROUPS.items()}
    out = {}
    for s in 'LR':  # forearm and hand vertices against the torso, legs and the other arm
        pts = [co[i] for i in range(len(co)) if owner[i] in FOREARM[s]]
        for k in ('torso', 'legs', 'arm' + ('R' if s == 'L' else 'L')):
            out['skin.forearm%s~%s' % (s, k)] = min(signed(trees[k], p, DEPTH[k]) for p in pts)
    R = obj.matrix_world
    for w in weapons:
        side, length, pommel, head_r = w[:4]; sup = w[4] if len(w) > 4 else None  # sup: support-hand grip distance
        hl = w[5] if len(w) > 5 else .2                                           # head length
        P = R @ obj.pose.bones['Prop.' + side].matrix; y = P.col[1].to_3d().normalized(); g = P.translation
        samples = [(g + y * t, .02 if t < length - hl else head_r) for t in [i * .03 for i in range(4, int(length / .03) + 1)]]
        samples += [(g - y * t, .02) for t in [i * .03 for i in range(3, int(pommel / .03) + 1)]]
        own = 'arm' + side; other = 'arm' + ('L' if side == 'R' else 'R')
        for k in ('torso', 'legs', 'armL', 'armR'):
            pts = samples if k != own else [s for s in samples if (s[0] - g).length > .3]  # own hand holds it
            if k == other and sup is not None:
                pts = [s for s in pts if (s[0] - (g + y * sup * obj.data.bones['Hips'].head_local.z / MALE_HEIGHT_HIPS)).length > .25]  # support hand holds it (main hand: .3)
            if pts: out['weapon%s~%s' % (side, k)] = min(signed(trees[k], p, DEPTH[k]) - r for p, r in pts)
    out.update(joint_volume(obj, body, co))
    ev.to_mesh_clear()
    return out


_JOINT_REST = {}
_VOL_REF = {}


def _interp(table, x):
    xs = sorted(table); x = max(xs[0], min(xs[-1], x)); i = max(j for j in range(len(xs)) if xs[j] <= x)
    if i == len(xs) - 1: return table[xs[i]]
    t = (x - xs[i]) / (xs[i + 1] - xs[i]); return table[xs[i]] * (1 - t) + table[xs[i + 1]] * t


def volume_reference(obj, body):
    """elbow_volume of a clean hinge flexion (no twist, arm to the side, forearm folding up) at 0..150 deg, per side.
    A clip's elbow is compared with this: a twisted or badly weighted elbow falls well below it."""
    if body.name in _VOL_REF: return _VOL_REF[body.name]
    rig = Rig(obj); table = {'L': {}, 'R': {}}
    for b in range(0, 151, 10):
        rig.reset(); a = rad(b)
        for s, sx in (('R', -1), ('L', 1)):
            rig.arm_fk(s, Vector((sx, -0.15, -0.1)).normalized(), Vector((sx * math.cos(a), -0.15, math.sin(a) - 0.1 * math.cos(a))).normalized())
        bpy.context.view_layer.update()
        dg = bpy.context.evaluated_depsgraph_get(); me = body.evaluated_get(dg).to_mesh()
        co = [body.matrix_world @ v.co for v in me.vertices]
        _JOINT_REST.pop(body.name, None)
        for s, v in joint_volume(obj, body, co).items(): table[s[-1]][b] = v
        body.evaluated_get(dg).to_mesh_clear()
    rig.reset(); _VOL_REF[body.name] = table
    return table


def joint_volume(obj, body, co):
    """Smallest (deformed / rest) distance from an elbow-blend vertex to the arm bones. A collapsing elbow ring
    (sharp inner crease, twisted forearm leaking into the elbow) drops this toward 0."""
    from mathutils.geometry import intersect_point_line
    def sd(p, h, t):
        q, f = intersect_point_line(p, h, t); f = max(0, min(1, f)); return (p - h.lerp(t, f)).length
    W = obj.matrix_world; B = obj.data.bones; pb = obj.pose.bones; out = {}
    if body.name not in _JOINT_REST:
        g = {x.name: x.index for x in body.vertex_groups}; rest = {}
        for s in 'LR':
            u, l = g['UpperArm.' + s], g['LowerArm.' + s]; segs = ('UpperArm.' + s, 'LowerArm.' + s)
            ids = [v.index for v in body.data.vertices if {u, l} <= {x.group for x in v.groups if x.weight > .01}]
            rest[s] = [(i, min(sd(body.matrix_world @ body.data.vertices[i].co, W @ B[b].head_local, W @ B[b].tail_local) for b in segs)) for i in ids]
        _JOINT_REST[body.name] = rest
    for s, rows in _JOINT_REST[body.name].items():
        segs = ('UpperArm.' + s, 'LowerArm.' + s)
        out['elbow_volume.' + s] = min(min(sd(co[i], W @ pb[b].head, W @ pb[b].tail) for b in segs) / r for i, r in rows)
    return out


def check_clip2(obj, action, weapons=(), step=.5, contact=None):
    """Joint limits, foot slide and mesh clearances on every `step` frames. Returns (violations, worst).
    contact: {gap key: minimum} for deliberate contact (e.g. the draw hand anchored on the cheek: touch, never enter)."""
    sc = bpy.context.scene; ad = obj.animation_data; muted = [(t, t.mute) for t in ad.nla_tracks]
    for t in ad.nla_tracks: t.mute = True
    ad.action = None; rig = Rig(obj); body = _body(obj); owner = _owner(body); vref = volume_reference(obj, body)
    ad.action = action
    a0, a1 = action.frame_range; f = a0; bad = []; worst = {}; feet0 = None
    def note(k, v, lim, fr, more=True):
        if (k not in worst) or (v > worst[k][0] if more else v < worst[k][0]): worst[k] = (round(v, 3), round(fr, 1))
        if (v > lim) if more else (v < lim): bad.append((round(fr, 1), k, round(v, 3)))
    while f <= a1 + 1e-6:
        sc.frame_set(int(f), subframe=f - int(f)); pb = obj.pose.bones
        for s in 'LR':
            u, l = pb['UpperArm.' + s], pb['LowerArm.' + s]
            note('elbow.' + s, math.degrees((u.tail - u.head).angle(l.tail - l.head)), LIMIT['elbow'], f)
            ul, ll = pb['UpperLeg.' + s], pb['LowerLeg.' + s]
            note('knee.' + s, math.degrees((ul.tail - ul.head).angle(ll.tail - ll.head)), LIMIT['knee'], f)
            r = rig.wrist_report(s, 0)
            note('wrist_flex.' + s, r['flex'], LIMIT['flex'], f); note('wrist_ext.' + s, -r['flex'], LIMIT['ext'], f)
            note('ulnar.' + s, r['ulnar'], LIMIT['ulnar'], f); note('radial.' + s, -r['ulnar'], LIMIT['radial'], f)
            note('hand_twist.' + s, abs(r['hand_twist']), LIMIT['hand_twist'], f)
        hx = pb['Hips'].matrix.to_3x3() @ Vector((1, 0, 0)); cx = pb['Chest'].matrix.to_3x3() @ Vector((1, 0, 0))
        hx.z = cx.z = 0; note('spine_twist', math.degrees(hx.angle(cx)), LIMIT['spine_twist'], f)
        for k, v in surface_gaps(obj, body, owner, weapons).items():
            lim = LIMIT['elbow_volume'] if k.startswith('elbow') else LIMIT['weapon_gap'] if k.startswith('weapon') else LIMIT['arm_gap'] if 'arm' in k.split('~')[1] or 'legs' in k else .0
            if k.startswith('elbow_volume'):  # relative to this body's own clean hinge flexion at the same bend
                u_, l_ = pb['UpperArm.' + k[-1]], pb['LowerArm.' + k[-1]]
                bend = math.degrees((u_.tail - u_.head).angle(l_.tail - l_.head))
                lim = min(LIMIT['elbow_volume'], .8 * _interp(vref[k[-1]], bend))
            if contact and k in contact: lim = contact[k]
            note(k, v, lim, f, more=False)
        # the ball of a grounded foot stays planted; a foot that lifts (a step) re-anchors where it lands
        if feet0 is None: feet0 = [None, None]; ground = [obj.data.bones['Toes.' + s].head_local.z for s in 'LR']
        for i, s in enumerate('LR'):
            p = pb['Toes.' + s].head.copy()
            if p.z > ground[i] + .002: feet0[i] = None; continue
            if feet0[i] is None: feet0[i] = p
            note('foot_slide', (p - feet0[i]).length, .01, f)
        f += step
    ad.action = None
    for t, m in muted: t.mute = m
    return bad, worst


def summarize(bad):
    kinds = {}
    for f, k, v in bad: kinds.setdefault(k, []).append((f, v))
    return {k: (len(l), l[0][0], l[-1][0], min(x[1] for x in l) if 'skin' in k or 'weapon' in k or 'elbow_v' in k else max(x[1] for x in l)) for k, l in kinds.items()}


def probe(obj, spec, weapons=()):
    """Solves one key pose and returns (wrist reports, mesh gaps) for quick tuning."""
    ad = obj.animation_data; act = ad.action; ad.action = None
    muted = [(t, t.mute) for t in ad.nla_tracks]
    for t in ad.nla_tracks: t.mute = True
    rig = Rig(obj); rep = solve_key(rig, spec); body = _body(obj)
    gaps = surface_gaps(obj, body, _owner(body), weapons)
    for t, m in muted: t.mute = m
    ad.action = act
    return rep, {k: round(v, 3) for k, v in gaps.items()}
