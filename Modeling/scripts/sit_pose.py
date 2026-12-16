"""Re-authors Sit_M / Sit_F in ArtSource/Cavefolk.blend from anatomical targets.

Each bone is aimed at an armature-space direction (rest facing is -Y, up is +Z, character's
right is -X) with rotation-only keys; only Hips gets a location key, which lowers the pelvis
onto the seat. Seat top is SEAT_TOP above the feet's ground plane (menu seats are built to it).
The 192-frame loop has breathing, a slow look-around and one gesture (blended in via `gesture`).
Hand.R holds the menu's placeholder props (CharacterShowcase attaches them).
Re-runnable: the old fcurves are wiped first.
"""
import bpy, math
from mathutils import Vector as V, Quaternion as Q, Matrix

SEAT_TOP = 0.40   # metres; CampSeating placeholder seats use the same height
LOOP = 192

def n(x, y, z): return V((x, y, z)).normalized()

# Per-character pose. Keys without a side apply to both (.R mirrored by flipping x); 'Bone.R' overrides.
POSES = {
    'Caveman': dict(
        action='Sit_M', pelvis=SEAT_TOP + 0.10,
        dirs={
            'Hips': n(0, 0.05, 1),
            'Spine': n(0, -0.16, 1), 'Chest': n(0, -0.24, 1), 'Neck': n(0, -0.30, 1), 'Head': n(0, -0.06, 1),
            'Shoulder': n(1, -0.10, -0.08),
            'UpperArm': n(0.02, -0.50, -1),      # left: hanging forward to the knee
            'LowerArm': n(-0.12, -1, -0.75),
            'Hand': n(-0.05, -0.55, -1),         # draped over the knee
            'UpperArm.R': n(-0.08, -0.42, -1),   # right: elbow on thigh, fist out holding the roasting stick
            'LowerArm.R': n(0.06, -1, -0.12),
            'Hand.R': n(0.04, -1, 0.02),
            'UpperLeg': n(0.14, -1, -0.10),
            'LowerLeg': n(0.03, -0.22, -1),
            'Foot': n(0.04, -1, -0.50), 'Toes': n(0.04, -1, 0),
        },
        # lifts the stick to check the meat, leaning in
        gesture={'LowerArm.R': n(0.08, -1, 0.22), 'Hand.R': n(0.10, -1, 0.28),
                 'Chest': n(0, -0.32, 1), 'Head': n(0, -0.30, 1)},
        gesture_at=(96, 112, 136, 156),
        breath=dict(Chest=1.6, Spine=0.8), look=16),
    'Cavewoman': dict(
        action='Sit_F', pelvis=SEAT_TOP + 0.085,
        dirs={
            'Hips': n(0, 0.04, 1),
            'Spine': n(0, -0.12, 1), 'Chest': n(0, -0.18, 1), 'Neck': n(0, -0.22, 1), 'Head': n(0, -0.02, 1),
            'Shoulder': n(1, -0.12, -0.06),
            'UpperArm': n(0.10, -0.30, -1),      # relaxed, elbows by the ribs
            'LowerArm': n(-0.50, -0.85, -0.18),  # forearms across the thighs
            'Hand': n(-0.50, -0.80, -0.32),      # hands resting together in the lap
            'UpperLeg': n(0.08, -1, -0.04),
            'LowerLeg': n(0.02, -0.50, -1),      # shorter legs: feet further forward
            'Foot': n(0.03, -1, -0.45), 'Toes': n(0.03, -1, 0),
        },
        # brings the right hand up for a bite
        gesture={'UpperArm.R': n(-0.20, -0.50, -1), 'LowerArm.R': n(0.30, -0.40, 1), 'Hand.R': n(0.25, -0.25, 1),
                 'Head': n(0, -0.18, 1)},
        gesture_at=(120, 136, 152, 170),
        breath=dict(Chest=1.4, Spine=0.7), look=20),
}

ORDER = ['Hips', 'Spine', 'Chest', 'Neck', 'Head']
for S in 'LR':
    ORDER += [b + '.' + S for b in ('Shoulder', 'UpperArm', 'LowerArm', 'Hand', 'UpperLeg', 'LowerLeg', 'Foot', 'Toes')]

def target_dir(dirs, bone):
    if bone in dirs: return dirs[bone].copy()
    base, _, side = bone.partition('.')
    if base not in dirs: return None
    d = dirs[base].copy()
    if side == 'R': d.x = -d.x
    return d

def solve(rig, dirs, gesture, w, pelvis_z, extra, twist):
    """Pose bones parent-first so each bone's Y axis points along its target direction."""
    pb = rig.pose.bones
    for b in pb: b.rotation_mode = 'QUATERNION'; b.rotation_quaternion = Q(); b.location = V()
    hip_joint_z = rig.data.bones['UpperLeg.L'].head_local.z
    bpy.context.view_layer.update()
    drop = pelvis_z - hip_joint_z
    rest = rig.data.bones['Hips'].matrix_local.to_3x3()
    pb['Hips'].location = rest.inverted() @ V((0, 0.03, drop))   # small shift back onto the seat
    posed = {}
    for name in ORDER:
        bone = rig.data.bones[name]; p = pb[name]
        R = bone.matrix_local
        if bone.parent:
            P = posed[bone.parent.name]; Rp = bone.parent.matrix_local
            M0 = P @ Rp.inverted() @ R
        else:
            M0 = R.copy()
        y0 = M0.to_3x3().col[1].normalized()
        d = target_dir(dirs, name)
        g = target_dir(gesture, name) if w > 0 else None
        if g is not None: d = d.lerp(g, w).normalized()
        if name in extra: d = (Matrix.Rotation(math.radians(extra[name][0]), 3, extra[name][1]) @ d).normalized()
        rot = y0.rotation_difference(d).to_matrix().to_4x4()
        if name in twist: rot = Matrix.Rotation(math.radians(twist[name]), 4, d) @ rot   # look left/right
        M = M0.copy(); M.translation = V()
        L = (M.inverted() @ (rot @ M)).to_quaternion()
        p.rotation_quaternion = L
        bpy.context.view_layer.update()
        posed[name] = p.matrix.copy()

def weight(f, at):
    a, b, c, e = at
    s = lambda t: t * t * (3 - 2 * t)
    if f <= a or f >= e: return 0.0
    if f < b: return s((f - a) / (b - a))
    if f <= c: return 1.0
    return s((e - f) / (e - c))

def bake(name, cfg):
    rig = bpy.data.objects[name + '_Rig']
    act = bpy.data.actions[cfg['action']]
    for layer in act.layers:
        for strip in layer.strips:
            for cb in strip.channelbags:
                for fc in list(cb.fcurves): cb.fcurves.remove(fc)
    ad = rig.animation_data
    prev, prev_slot = ad.action, ad.action_slot
    mutes = [(t, t.mute) for t in ad.nla_tracks]
    for t, _ in mutes: t.mute = True   # NLA would override the active action while keying
    ad.action = act
    if act.slots: ad.action_slot = act.slots[0]
    X = V((1, 0, 0)); Y = V((0, 1, 0))
    last = {}
    for f in range(1, LOOP + 2, 8):
        u = (f - 1) / LOOP
        breath = 0.5 - 0.5 * math.cos(u * 4 * 2 * math.pi)          # four breaths per loop
        look = cfg['look'] * math.sin(u * 2 * math.pi) * (1 - 0.6 * weight(f, cfg['gesture_at']))
        extra = {k: (-a * breath, X) for k, a in cfg['breath'].items()}
        extra['Head'] = (2.5 * math.sin(u * 4 * math.pi + 1.0), Y)  # small side tilt
        solve(rig, cfg['dirs'], cfg['gesture'], weight(f, cfg['gesture_at']), cfg['pelvis'], extra,
              {'Neck': look * 0.4, 'Head': look * 0.6})
        for b in ORDER:
            q = rig.pose.bones[b].rotation_quaternion
            if b in last and last[b].dot(q) < 0: q.negate()          # keep keys on one hemisphere
            last[b] = q.copy()
            rig.pose.bones[b].keyframe_insert('rotation_quaternion', frame=f, group=b)
        rig.pose.bones['Hips'].keyframe_insert('location', frame=f, group='Hips')
    for t, m in mutes: t.mute = m
    for t in ad.nla_tracks:
        for s in t.strips:
            if s.action == act:
                s.action_frame_end = LOOP + 1; s.frame_end = LOOP + 1
    ad.action = prev
    if prev_slot: ad.action_slot = prev_slot
    print('baked', cfg['action'])

for name, cfg in POSES.items():
    bake(name, cfg)
