# PRIMAL rabbit: quadruped skeleton + IK animation controls.
# Every deform bone has local X == world X (sagittal bending = local X rotation).
# Non-deform *Ctl bones drive the legs through IK and are dropped on export (deform-only FBX).
import bpy, builtins
from mathutils import Vector as V

SC = bpy.data.scenes['Rabbit']
ob = bpy.data.objects['Rabbit']
R = builtins._rabbit
J = {
    'Root': ((0, 0, 0), (0, -0.06, 0)),
    'Pelvis': ((0, 0.130, 0.146), (0, 0.068, 0.155)),
    'Spine': ((0, 0.068, 0.155), (0, -0.010, 0.148)),
    'Chest': ((0, -0.010, 0.148), (0, -0.066, 0.146)),
    'Neck': ((0, -0.066, 0.146), (0, -0.102, 0.184)),
    'Head': ((0, -0.102, 0.184), (0, -0.194, 0.172)),
    'Jaw': ((0, -0.140, 0.168), (0, -0.190, 0.159)),
    'Tail': ((0, 0.152, 0.150), (0, 0.178, 0.168)),
    'Nose': ((0, -0.180, 0.179), (0, -0.201, 0.169)),
}
for s, S in ((1, 'L'), (-1, 'R')):
    m = lambda x, y, z: (x * s, y, z)
    er, ed = R['legs'][S]['ear_root'], R['legs'][S]['ear_dir']
    J.update({
        'Thigh.' + S: (m(0.048, 0.104, 0.128), m(0.062, 0.086, 0.074)),
        'Shin.' + S: (m(0.062, 0.086, 0.074), m(0.060, 0.128, 0.022)),
        'Foot.' + S: (m(0.060, 0.128, 0.022), m(0.061, 0.046, 0.009)),
        'Toe.' + S: (m(0.061, 0.046, 0.009), m(0.062, 0.010, 0.006)),
        'UpperArm.' + S: (m(0.030, -0.048, 0.116), m(0.037, -0.025, 0.071)),
        'Forearm.' + S: (m(0.037, -0.025, 0.071), m(0.036, -0.040, 0.025)),
        'Paw.' + S: (m(0.036, -0.040, 0.025), m(0.036, -0.065, 0.005)),
        'Ear.' + S: (tuple(er - ed * 0.006), tuple(er + ed * 0.040)),
        'EarTip.' + S: (tuple(er + ed * 0.040), tuple(er + ed * 0.080)),
    })
K = R['K']
J = {n: (V(h) * K, V(t) * K) for n, (h, t) in J.items()}
PARENT = {'Pelvis': 'Root', 'Spine': 'Pelvis', 'Chest': 'Spine', 'Neck': 'Chest', 'Head': 'Neck', 'Jaw': 'Head', 'Nose': 'Head', 'Tail': 'Pelvis'}
for S in 'LR':
    PARENT.update({'Thigh.' + S: 'Pelvis', 'Shin.' + S: 'Thigh.' + S, 'Foot.' + S: 'Shin.' + S, 'Toe.' + S: 'Foot.' + S,
                   'UpperArm.' + S: 'Chest', 'Forearm.' + S: 'UpperArm.' + S, 'Paw.' + S: 'Forearm.' + S,
                   'Ear.' + S: 'Head', 'EarTip.' + S: 'Ear.' + S})
CONNECT = {'Spine', 'Chest', 'Neck', 'Head'} | {b + '.' + S for S in 'LR' for b in ('Shin', 'Foot', 'Toe', 'Forearm', 'Paw', 'EarTip')}

old = bpy.data.objects.get('Rabbit_Rig')
if old: bpy.data.objects.remove(old)
arm = bpy.data.armatures.new('Rabbit_Rig')
rig = bpy.data.objects.new('Rabbit_Rig', arm)
SC.collection.objects.link(rig)
bpy.context.window.scene = SC
for o in SC.objects: o.select_set(False)
bpy.context.view_layer.objects.active = rig; rig.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
eb = arm.edit_bones
X = V((1, 0, 0))
for n, (h, t) in J.items():
    b = eb.new(n); b.head = V(h); b.tail = V(t)
for n, p in PARENT.items():
    eb[n].parent = eb[p]; eb[n].use_connect = n in CONNECT
for b in eb:
    b.align_roll(X.cross(b.tail - b.head))
# IK controls (non-deform), parented to Root so in-place locomotion is authored in the root frame
for S in 'LR':
    for src, ctl in (('Foot.' + S, 'FootCtl.' + S), ('Paw.' + S, 'PawCtl.' + S)):
        c = eb.new(ctl); c.head = eb[src].head.copy(); c.tail = eb[src].tail.copy(); c.roll = eb[src].roll
        c.parent = eb['Root']; c.use_deform = False
bpy.ops.object.mode_set(mode='OBJECT')
arm.display_type = 'STICK'; rig.show_in_front = True

bpy.ops.object.mode_set(mode='POSE')
for pb in rig.pose.bones:
    pb.rotation_mode = 'XYZ'
for S in 'LR':
    for chain_end, ctl, end in (('Shin.' + S, 'FootCtl.' + S, 'Foot.' + S), ('Forearm.' + S, 'PawCtl.' + S, 'Paw.' + S)):
        ik = rig.pose.bones[chain_end].constraints.new('IK')
        # chain tip (shin/forearm tail = hock/wrist) reaches for the ctl bone's head
        ik.target = rig; ik.subtarget = ctl; ik.use_tail = True; ik.chain_count = 2; ik.use_stretch = False
        cr = rig.pose.bones[end].constraints.new('COPY_ROTATION')
        cr.target = rig; cr.subtarget = ctl
    for b in ('Thigh.' + S, 'Shin.' + S, 'UpperArm.' + S, 'Forearm.' + S):
        pb = rig.pose.bones[b]; pb.lock_ik_y = True; pb.lock_ik_z = True
    for b in ('Thigh.' + S, 'UpperArm.' + S):  # a little stiff abduction so paws can be placed off the sagittal plane (turns)
        pb = rig.pose.bones[b]; pb.lock_ik_z = False; pb.ik_stiffness_z = 0.6
bpy.ops.object.mode_set(mode='OBJECT')
for pb in rig.pose.bones:
    pb.rotation_mode = 'XYZ'

ob.parent = rig
for mo in list(ob.modifiers): ob.modifiers.remove(mo)
am = ob.modifiers.new('Armature', 'ARMATURE'); am.object = rig
missing = [g.name for g in ob.vertex_groups if g.name not in arm.bones]
print('bones', len(arm.bones), 'deform', sum(b.use_deform for b in arm.bones), 'missing groups', missing,
      'unweighted', sum(1 for v in ob.data.vertices if not v.groups))
