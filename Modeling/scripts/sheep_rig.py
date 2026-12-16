# PRIMAL sheep: quadruped skeleton for the ewe and the ram, built from each base mesh's own joint rings.
#   exec(open(r'D:\Vibecoded\OldGame\Modeling\scripts\sheep_rig.py').read())   (live Blender, scene 'Sheep')
# One rig per sex (Sheep_Ewe_Rig, Sheep_Ram_Rig) with identical bone names, so the clips are shared data.
# Every deform bone has local X == world X (sagittal bending = local X rotation), as the rabbit and the chicken.
# Legs: UpperArm -> Forearm -> Cannon -> Hoof and Thigh -> Shin -> HindCannon -> HindHoof. The two upper bones are an IK
# hinge reaching ForeCtl / HindCtl (non-deform, dropped on export): a copy of the cannon, which copies its rotation, so a
# planted hoof is placed by its control alone.
# Weights: each joint ring (a ring shared by two segments) is 50/50, its neighbours 82/18, everything else rigid on its
# segment (rules: gradient across the joint). Horns ride the head.
import bpy, sys
from mathutils import Vector as V
sys.path.insert(0, r'D:\Vibecoded\OldGame\Modeling\scripts')
import importlib, sheep_lib as L; importlib.reload(L)

SC = bpy.data.scenes['Sheep']
SEXES = {'Ewe': 'Sheep_Base', 'Ram': 'Sheep_RamBase'}
STATES = ['', '_Half', '_Short', '_Shorn']
PARENT = {'Pelvis': 'Root', 'Spine': 'Pelvis', 'Chest': 'Spine', 'Neck': 'Chest', 'Head': 'Neck',
          'Ear.L': 'Head', 'Ear.R': 'Head', 'Tail1': 'Pelvis', 'Tail2': 'Tail1'}
for S in 'LR':
    PARENT.update({'UpperArm.' + S: 'Chest', 'Forearm.' + S: 'UpperArm.' + S, 'Cannon.' + S: 'Forearm.' + S, 'Hoof.' + S: 'Cannon.' + S,
                   'Thigh.' + S: 'Pelvis', 'Shin.' + S: 'Thigh.' + S, 'HindCannon.' + S: 'Shin.' + S, 'HindHoof.' + S: 'HindCannon.' + S})
CONNECT = {'Spine', 'Chest', 'Neck', 'Head', 'Tail2'} | {b + '.' + S for S in 'LR' for b in ('Forearm', 'Cannon', 'Hoof', 'Shin', 'HindCannon', 'HindHoof')}
# (parent segment, child segment, ring): the joint rings. A segment's verts outside these rings stay rigid.
JOINTS = [('Pelvis', 'Spine', 'T2'), ('Spine', 'Chest', 'T4'), ('Chest', 'Neck', 'T8'), ('Neck', 'Head', 'N3'), ('Pelvis', 'Tail1', 'TL0'),
          ('Tail1', 'Tail2', 'TL1')]
for S in 'LR':
    JOINTS += [('Chest', 'UpperArm.' + S, 'F0.' + S), ('UpperArm.' + S, 'Forearm.' + S, 'F1.' + S), ('Forearm.' + S, 'Cannon.' + S, 'F3.' + S),
               ('Cannon.' + S, 'Hoof.' + S, 'F6.' + S), ('Pelvis', 'Thigh.' + S, 'H0.' + S), ('Thigh.' + S, 'Shin.' + S, 'H1.' + S),
               ('Shin.' + S, 'HindCannon.' + S, 'H3.' + S), ('HindCannon.' + S, 'HindHoof.' + S, 'H6.' + S)]


AFTER = {'T8': 'N1', 'N3': 'H0'}   # chains that continue under another ring name
# share of an upper-leg vertex that follows the leg, by its place from the shoulder / hip joint (0) to the elbow /
# stifle ring (1): eased, so the barrel stays put and the joint ring keeps its gradient
BODY_TO_LIMB = lambda t: .08 + .92 * (t * t * (3 - 2 * t))
FLEECE_FREE = .7


def ring_order(rings, key):
    """The rings either side of `key` along the body (parent side, child side); None at the ends."""
    stem, side = (key.split('.') + [''])[:2]
    head = stem.rstrip('0123456789'); num = int(stem[len(head):]); side = '.' + side if side else ''
    get = lambda n: rings.get('%s%d%s' % (head, n, side))
    return get(num - 1), rings.get(AFTER[key]) if key in AFTER else get(num + 1)


def joints(base):
    me = base.data; R = L.rings_of(me); co = lambda k: sum((me.vertices[i].co for i in R[k]), V()) / len(R[k])
    names = L.seg_names(me)
    seg = lambda n: [v.co for v in me.vertices if names[v.index] == n]
    J = {'Root': (V((0, 0, 0)), V((0, -.12, 0)))}
    J['Pelvis'] = (co('T2'), co('T0'))
    J['Spine'] = (co('T2'), co('T4'))
    J['Chest'] = (co('T4'), co('T8'))
    J['Neck'] = (co('T8'), co('N3'))
    nose = min(seg('Head'), key=lambda p: p.y)
    J['Head'] = (co('N3'), V((0, nose.y, co('H5').z)))
    tip = min(seg('Tail2'), key=lambda p: p.z)
    J['Tail1'] = (co('TL0'), co('TL1')); J['Tail2'] = (co('TL1'), V((0, tip.y, tip.z)))
    for s, S in ((1, 'L'), (-1, 'R')):
        ear = [p for p in seg('Ear.' + S)]; out = max(ear, key=lambda p: p.x * s)
        J['Ear.' + S] = (co('E0.' + S), out)
        f = {k: co('F%d.%s' % (k, S)) for k in (0, 1, 3, 6, 10)}; h = {k: co('H%d.%s' % (k, S)) for k in (0, 1, 3, 6, 10)}
        shoulder = V((f[0].x * .8, f[0].y - .01, f[0].z + .09)); hip = V((h[0].x * .85, h[0].y + .01, h[0].z + .07))
        J['UpperArm.' + S] = (shoulder, f[1]); J['Forearm.' + S] = (f[1], f[3]); J['Cannon.' + S] = (f[3], f[6])
        J['Hoof.' + S] = (f[6], V((f[10].x, f[10].y - .03, 0)))
        J['Thigh.' + S] = (hip, h[1]); J['Shin.' + S] = (h[1], h[3]); J['HindCannon.' + S] = (h[3], h[6])
        J['HindHoof.' + S] = (h[6], V((h[10].x, h[10].y - .03, 0)))
    return J


def weights(base, J, wool):
    """vertex index -> {bone: weight}, from the segment labels and the joint rings. The upper leg (UpperArm, Thigh)
    sits inside the barrel under the fleece, as the wolf's does: its skin follows the body at the top and the leg
    only toward the elbow / stifle, so a swinging leg slides under the wool instead of tearing it into flaps."""
    me = base.data; R = L.rings_of(me)
    names = [('Head' if n.startswith('Horn') or n == 'Jaw' else n) for n in L.seg_names(me)]
    W = [{n: 1.0} for n in names]
    ring = set()
    for parent, child, key in JOINTS:
        for i in R[key]: W[i] = {parent: .5, child: .5}; ring.add(i)
    for parent, child, key in JOINTS:
        for side, own, other in zip(ring_order(R, key), (parent, child), (child, parent)):
            for i in side or ():
                if i in ring: continue                      # joint rings stay 50/50
                if W[i] == {own: 1.0}: W[i] = {own: .82, other: .18}
                else: W[i][other] = W[i].get(other, 0) + .18   # a short segment between two joints shares both
    # the fleece skirt over the forearm / gaskin hangs from the body: by its depth, up to FLEECE_FREE of a lower-leg
    # share goes half to the upper leg and half to the body, so a flexed elbow / stifle no longer flings it out as a flap
    for S in 'LR':
        for lower, upper, body in (('Forearm.' + S, 'UpperArm.' + S, 'Chest'), ('Shin.' + S, 'Thigh.' + S, 'Pelvis')):
            for i, w in enumerate(W):
                if lower not in w or wool[i] <= 0: continue
                move = w[lower] * FLEECE_FREE * min(1.0, wool[i] / .9)
                w[lower] -= move; w[upper] = w.get(upper, 0) + move / 2; w[body] = w.get(body, 0) + move / 2
    for S in 'LR':
        for limb, body, low in (('UpperArm.' + S, 'Chest', 'F1.' + S), ('Thigh.' + S, 'Pelvis', 'H1.' + S)):
            top = J[limb][0]; bottom = sum((me.vertices[i].co for i in R[low]), V()) / len(R[low]); d = bottom - top
            for i, w in enumerate(W):
                if limb not in w: continue
                t = max(0.0, min(1.0, (me.vertices[i].co - top).dot(d) / d.length_squared))
                s = BODY_TO_LIMB(t); share = w.pop(limb)
                w[limb] = share * s; w[body] = w.get(body, 0) + share * (1 - s)
    out = []
    for w in W:
        top = sorted(w.items(), key=lambda kv: -kv[1])[:3]; t = sum(v for _, v in top)
        out.append({k: v / t for k, v in top})
    return out


def build(sex):
    base = bpy.data.objects[SEXES[sex]]
    full = bpy.data.objects['Sheep_%s' % sex].data   # fleece depth per vertex (shared topology; full coat)
    J = joints(base); W = weights(base, J, [d.value for d in full.attributes['wool'].data])
    name = 'Sheep_%s_Rig' % sex
    old = bpy.data.objects.get(name)
    if old: bpy.data.objects.remove(old)
    arm = bpy.data.armatures.new(name); rig = bpy.data.objects.new(name, arm)
    SC.collection.objects.link(rig)
    bpy.context.window.scene = SC
    for o in SC.objects: o.select_set(False)
    bpy.context.view_layer.objects.active = rig; rig.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    eb = arm.edit_bones; X = V((1, 0, 0))
    for n, (h, t) in J.items():
        b = eb.new(n); b.head = h; b.tail = t
    for n, p in PARENT.items():
        eb[n].parent = eb[p]; eb[n].use_connect = n in CONNECT
    for b in eb: b.align_roll(X.cross(b.tail - b.head))
    for S in 'LR':
        for ctl, src in (('ForeCtl.', 'Cannon.'), ('HindCtl.', 'HindCannon.')):
            c = eb.new(ctl + S); s = eb[src + S]
            c.head = s.head.copy(); c.tail = s.tail.copy(); c.roll = s.roll; c.parent = eb['Root']; c.use_deform = False
    eb['Root'].use_deform = False
    bpy.ops.object.mode_set(mode='OBJECT')
    arm.display_type = 'STICK'; rig.show_in_front = True
    bpy.ops.object.mode_set(mode='POSE')
    for S in 'LR':
        for upper, lower, foot, ctl in (('UpperArm.', 'Forearm.', 'Cannon.', 'ForeCtl.'), ('Thigh.', 'Shin.', 'HindCannon.', 'HindCtl.')):
            ik = rig.pose.bones[lower + S].constraints.new('IK')
            ik.target = rig; ik.subtarget = ctl + S; ik.use_tail = True; ik.chain_count = 2; ik.use_stretch = False
            cr = rig.pose.bones[foot + S].constraints.new('COPY_ROTATION'); cr.target = rig; cr.subtarget = ctl + S
            for b in (upper, lower):
                pb = rig.pose.bones[b + S]; pb.lock_ik_y = True; pb.lock_ik_z = True
            pb = rig.pose.bones[upper + S]; pb.lock_ik_z = False; pb.ik_stiffness_z = .7   # a little abduction
            # the hinge may not reverse: elbows bend forward-closing, stifles the other way (rest bend sign)
            pb = rig.pose.bones[lower + S]; a, b, c = J[upper + S][0], J[lower + S][0], J[lower + S][1]
            sign = 1 if (b - a).cross(c - b).x > 0 else -1
            pb.use_ik_limit_x = True
            pb.ik_min_x, pb.ik_max_x = (0, 2.6) if sign > 0 else (-2.6, 0)
    bpy.ops.object.mode_set(mode='OBJECT')
    for pb in rig.pose.bones: pb.rotation_mode = 'XYZ'
    deform = [b.name for b in arm.bones if b.use_deform]
    for st in STATES:
        ob = bpy.data.objects['Sheep_%s%s' % (sex, st)]
        assert len(ob.data.vertices) == len(base.data.vertices), ob.name
        ob.parent = rig; ob.matrix_parent_inverse.identity(); ob.location = (0, 0, 0)
        for mo in list(ob.modifiers):
            if mo.type == 'ARMATURE': ob.modifiers.remove(mo)
        ob.vertex_groups.clear()
        groups = {n: ob.vertex_groups.new(name=n) for n in deform}
        for i, w in enumerate(W):
            for n, v in w.items(): groups[n].add([i], v, 'REPLACE')
        am = ob.modifiers.new('Armature', 'ARMATURE'); am.object = rig
        print(ob.name, 'unweighted', sum(1 for v in ob.data.vertices if not v.groups))
    print(name, 'bones', len(arm.bones), 'deform', len(deform))
    return rig


for sex in SEXES: build(sex)
