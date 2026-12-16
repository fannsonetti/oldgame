import bpy, builtins, math
from mathutils import Vector as V, Matrix
# Rest-geometry posture fix. Same smooth deformation D(p) moves mesh verts and bone joints,
# so UVs, texture, weights and topology stay untouched. Re-runnable: restores originals first.
P = builtins.__dict__.setdefault('_post_params', {
    'Caveman':   dict(head_dy=0.065, hump=0.38, arm_rot=12, chest_dy=0.012),
    'Cavewoman': dict(head_dy=0.045, hump=0.33, arm_rot=12, chest_dy=0.010),
})
ORIG = builtins.__dict__.setdefault('_post_orig', {})

def ss(a, b, x):
    t = min(1, max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t)

def deform_fn(name, rig):
    p = P[name]; s = 1.8 if name == 'Caveman' else 1.62; s /= 1.8
    bones = ORIG[name]['bones']
    znb = bones['Neck'][0].z
    arms = {S: (bones['UpperArm.' + S][0], (bones['UpperArm.' + S][1] - bones['UpperArm.' + S][0]).normalized()) for S in 'LR'}
    def D(co, region=None):
        x, y, z = co
        # 1. neck/head: slide back, ramp across the neck (straightens neck, head stays upright)
        wx = 1 - ss(0.07 * s, 0.15 * s, abs(x))
        wn = ss(znb - 0.07 * s, znb + 0.08 * s, z) * wx
        dy = p['head_dy'] * wn
        # 2. upper chest: tiny lean back of the stack above mid-spine (removes slump)
        dy += p['chest_dy'] * ss(1.10 * s, 1.40 * s, z) * (1 - wn)
        # 3. upper-back hump: compress back side toward the spine line
        if region not in (4, 5):
            yc = 0.03 * s
            if y > yc and abs(x) < 0.24 * s:
                bump = math.exp(-((z - 1.40 * s) / (0.12 * s)) ** 2)
                y = yc + (y - yc) * (1 - p['hump'] * bump)
        out = V((x, y + dy, z))
        # 4. arms: slight external rotation about the upper-arm axis
        if region in (4, 5):
            S = 'L' if x > 0 else 'R'
            j, a = arms[S]
            th = math.radians(p['arm_rot']) * (-1 if S == 'L' else 1)
            w = ss(0.03 * s, 0.12 * s, (V(co) - j).length)
            out = j + Matrix.Rotation(th * w, 3, a) @ (out - j)
        return out
    return D

for name in ('Caveman', 'Cavewoman'):
    ob = bpy.data.objects[name]; rig = bpy.data.objects[name + '_Rig']; me = ob.data
    if name not in ORIG:
        ORIG[name] = {'co': [v.co.copy() for v in me.vertices],
                      'bones': {b.name: (b.head_local.copy(), b.tail_local.copy()) for b in rig.data.bones}}
    rl = me.attributes['region']
    vreg = {}
    for poly in me.polygons:
        r = rl.data[poly.index].value
        for vi in poly.vertices:
            if r in (4, 5) or vi not in vreg: vreg[vi] = r
    D = deform_fn(name, rig)
    for v, c in zip(me.vertices, ORIG[name]['co']):
        v.co = D(c, vreg.get(v.index))
    me.update()
    # bones
    for o in bpy.context.view_layer.objects: o.select_set(o == rig)
    if bpy.context.object and bpy.context.object.mode != 'OBJECT': bpy.ops.object.mode_set(mode='OBJECT')
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    for eb in rig.data.edit_bones:
        h, t = ORIG[name]['bones'][eb.name]
        reg = 4 if eb.name.startswith(('UpperArm', 'LowerArm', 'Hand')) else None
        eb.head = D(h, reg); eb.tail = D(t, reg)
    for eb in rig.data.edit_bones:
        if eb.parent and eb.use_connect: eb.head = eb.parent.tail
        eb.align_roll(V((0, -1, 0)) if not eb.name.startswith(('UpperArm', 'LowerArm', 'Hand', 'Shoulder')) else V((0, 0, 1)))
    bpy.ops.object.mode_set(mode='OBJECT')
    rig.select_set(False)
print('posture applied', P)
