# PRIMAL chicken: bird skeleton + IK foot controls, shared by Chicken_Hen and Chicken_Rooster.
# Every deform bone has local X == world X (sagittal bending = local X rotation), as the rabbit.
# Legs: Thigh (femur, inside the body) -> Shin (drumstick) -> Tarsus (bare shank) -> Toe.
# FootCtl.* (non-deform, dropped on export) is a copy of the Tarsus: IK on the Shin reaches its head (the hock),
# the Tarsus copies its rotation, so a planted foot is placed by its control alone.
import bpy
from mathutils import Vector as V

SC = bpy.data.scenes['Chicken']
J = {
    'Root': ((0, 0, 0), (0, -.06, 0)),
    'Pelvis': ((0, .120, .232), (0, .040, .214)),
    'Spine': ((0, .040, .214), (0, -.070, .228)),
    'Neck1': ((0, -.088, .258), (0, -.116, .316)),
    'Neck2': ((0, -.116, .316), (0, -.128, .366)),
    'Head': ((0, -.128, .366), (0, -.190, .384)),
    'Tail': ((0, .150, .260), (0, .182, .304)),
}
for s, S in ((1, 'L'), (-1, 'R')):
    m = lambda x, y, z: (x * s, y, z)
    J.update({
        'Thigh.' + S: (m(.040, .050, .180), m(.053, .030, .136)),
        'Shin.' + S: (m(.053, .030, .136), m(.047, .070, .078)),
        'Tarsus.' + S: (m(.047, .070, .078), m(.045, .047, .012)),
        'Toe.' + S: (m(.045, .047, .012), m(.045, -.004, .004)),
        'Wing.' + S: (m(.074, -.040, .236), m(.086, .050, .224)),
        'WingTip.' + S: (m(.086, .050, .224), m(.068, .130, .224)),
    })
J = {n: (V(h), V(t)) for n, (h, t) in J.items()}
PARENT = {'Pelvis': 'Root', 'Spine': 'Pelvis', 'Neck1': 'Spine', 'Neck2': 'Neck1', 'Head': 'Neck2', 'Tail': 'Pelvis'}
for S in 'LR':
    PARENT.update({'Thigh.' + S: 'Pelvis', 'Shin.' + S: 'Thigh.' + S, 'Tarsus.' + S: 'Shin.' + S, 'Toe.' + S: 'Tarsus.' + S,
                   'Wing.' + S: 'Spine', 'WingTip.' + S: 'Wing.' + S})
CONNECT = {'Spine', 'Neck2', 'Head'} | {b + '.' + S for S in 'LR' for b in ('Shin', 'Tarsus', 'Toe', 'WingTip')}
MESHES = [o for o in SC.objects if o.type == 'MESH' and o.name.startswith('Chicken_')]

old = bpy.data.objects.get('Chicken_Rig')
if old: bpy.data.objects.remove(old)
arm = bpy.data.armatures.new('Chicken_Rig'); rig = bpy.data.objects.new('Chicken_Rig', arm)
SC.collection.objects.link(rig)
bpy.context.window.scene = SC
for o in SC.objects: o.hide_set(False); o.select_set(False)
bpy.context.view_layer.objects.active = rig; rig.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
eb = arm.edit_bones; X = V((1, 0, 0))
for n, (h, t) in J.items():
    b = eb.new(n); b.head = h; b.tail = t
for n, p in PARENT.items():
    eb[n].parent = eb[p]; eb[n].use_connect = n in CONNECT
for b in eb: b.align_roll(X.cross(b.tail - b.head))
for S in 'LR':
    c = eb.new('FootCtl.' + S); src = eb['Tarsus.' + S]
    c.head = src.head.copy(); c.tail = src.tail.copy(); c.roll = src.roll; c.parent = eb['Root']; c.use_deform = False
bpy.ops.object.mode_set(mode='OBJECT')
arm.display_type = 'STICK'; rig.show_in_front = True

bpy.ops.object.mode_set(mode='POSE')
for S in 'LR':
    ik = rig.pose.bones['Shin.' + S].constraints.new('IK')
    ik.target = rig; ik.subtarget = 'FootCtl.' + S; ik.use_tail = True; ik.chain_count = 2; ik.use_stretch = False
    cr = rig.pose.bones['Tarsus.' + S].constraints.new('COPY_ROTATION'); cr.target = rig; cr.subtarget = 'FootCtl.' + S
    for b in ('Thigh.' + S, 'Shin.' + S):
        pb = rig.pose.bones[b]; pb.lock_ik_y = True; pb.lock_ik_z = True
    pb = rig.pose.bones['Thigh.' + S]; pb.lock_ik_z = False; pb.ik_stiffness_z = .6   # a little abduction for turns
bpy.ops.object.mode_set(mode='OBJECT')
for pb in rig.pose.bones: pb.rotation_mode = 'XYZ'

for ob in MESHES:
    ob.parent = rig; ob.location = (0, 0, 0)
    for mo in list(ob.modifiers): ob.modifiers.remove(mo)
    am = ob.modifiers.new('Armature', 'ARMATURE'); am.object = rig
    missing = [g.name for g in ob.vertex_groups if g.name not in arm.bones]
    print(ob.name, 'missing groups', missing, 'unweighted', sum(1 for v in ob.data.vertices if not v.groups))
print('bones', len(arm.bones), 'deform', sum(b.use_deform for b in arm.bones))
