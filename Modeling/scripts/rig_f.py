import bpy
from mathutils import Vector as V
ob = bpy.data.objects['Cavewoman']
me = ob.data
# normalise height to 1.8 m, feet on ground
zs = [v.co.z for v in me.vertices]
k = 1.62 / (max(zs) - min(zs)); z0 = min(zs)
for v in me.vertices:
    v.co = V((v.co.x * k, v.co.y * k, (v.co.z - z0) * k))
me.update()

d = V((0.74, 0, -0.67)).normalized()
Sp = V((0.245, 0.04, 1.44))
J = {
    'Hips': ((0, 0.01, 0.90), (0, 0.015, 1.04)),
    'Spine': ((0, 0.015, 1.04), (0, 0.03, 1.22)),
    'Chest': ((0, 0.03, 1.22), (0, 0.0, 1.50)),
    'Neck': ((0, 0.0, 1.50), (0, -0.03, 1.60)),
    'Head': ((0, -0.03, 1.60), (0, -0.04, 1.81)),
}
for s, S in ((1, 'L'), (-1, 'R')):
    m = lambda p: V((p[0] * s, p[1], p[2]))
    sp = m(Sp); dd = V((d.x * s, 0, d.z))
    J.update({
        'Shoulder.' + S: (m((0.05, 0.03, 1.44)), sp),
        'UpperArm.' + S: (sp, sp + dd * 0.28),
        'LowerArm.' + S: (sp + dd * 0.28, sp + dd * 0.5),
        'Hand.' + S: (sp + dd * 0.5, sp + dd * 0.71 + V((0, 0, -0.025))),
        'UpperLeg.' + S: (m((0.105, 0.005, 0.85)), m((0.125, -0.012, 0.47))),
        'LowerLeg.' + S: (m((0.125, -0.012, 0.47)), m((0.135, 0.03, 0.09))),
        'Foot.' + S: (m((0.135, 0.03, 0.09)), m((0.14, -0.08, 0.022))),
        'Toes.' + S: (m((0.14, -0.08, 0.022)), m((0.14, -0.15, 0.022))),
    })
PARENT = {'Spine': 'Hips', 'Chest': 'Spine', 'Neck': 'Chest', 'Head': 'Neck'}
for S in 'LR':
    PARENT.update({'Shoulder.' + S: 'Chest', 'UpperArm.' + S: 'Shoulder.' + S, 'LowerArm.' + S: 'UpperArm.' + S,
                   'Hand.' + S: 'LowerArm.' + S, 'UpperLeg.' + S: 'Hips', 'LowerLeg.' + S: 'UpperLeg.' + S,
                   'Foot.' + S: 'LowerLeg.' + S, 'Toes.' + S: 'Foot.' + S})
CONNECT = {'Spine', 'Chest', 'Neck', 'Head'} | {b + '.' + S for S in 'LR' for b in ('UpperArm', 'LowerArm', 'Hand', 'LowerLeg', 'Foot', 'Toes')}

old = bpy.data.objects.get('Cavewoman_Rig')
if old: bpy.data.objects.remove(old)
arm = bpy.data.armatures.new('Cavewoman_Rig')
rig = bpy.data.objects.new('Cavewoman_Rig', arm)
bpy.context.collection.objects.link(rig)
for o in bpy.context.selected_objects: o.select_set(False)
bpy.context.view_layer.objects.active = rig; rig.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
eb = arm.edit_bones
for n, (h, t) in J.items():
    b = eb.new(n); b.head = (V(h) - V((0, 0, z0))) * k; b.tail = (V(t) - V((0, 0, z0))) * k
for n, p in PARENT.items():
    eb[n].parent = eb[p]; eb[n].use_connect = n in CONNECT
# rolls: arms roll so local Z points up-ish; legs/spine Z forward
for b in eb:
    b.align_roll(V((0, -1, 0)) if not b.name.startswith(('UpperArm', 'LowerArm', 'Hand', 'Shoulder')) else V((0, 0, 1)))
bpy.ops.object.mode_set(mode='OBJECT')
arm.display_type = 'STICK'
rig.show_in_front = True

ob.parent = rig
for mo in list(ob.modifiers): ob.modifiers.remove(mo)
am = ob.modifiers.new('Armature', 'ARMATURE'); am.object = rig
missing = [g.name for g in ob.vertex_groups if g.name not in arm.bones]
print('missing groups', missing, 'bones', len(arm.bones))
unweighted = sum(1 for v in me.vertices if not v.groups)
print('unweighted verts', unweighted)
