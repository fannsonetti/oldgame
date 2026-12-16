# PRIMAL rabbit animation library. Poses are additive offsets from the bind pose:
#   'Bone': (rx, ry, rz) degrees (local X == world X, so rx is the sagittal bend; +rx tips a forward
#           bone's end down and a downward bone's end backward)
#   'Bone@': (dx, dy, dz) metres in the root frame (Pelvis, *Ctl bones)
# Legs are IK: FootCtl.* (hock->ball, planted foot) and PawCtl.* (wrist->tip). Root only turns.
import bpy, math
from mathutils import Vector as V, Euler, Matrix

rig = bpy.data.objects['Rabbit_Rig']
PB = rig.pose.bones
REST = {b.name: b.matrix_local.to_3x3() for b in rig.data.bones}
import builtins
K = builtins._rabbit['K']  # poses are authored in unit space; translations are scaled by K when applied
ANIMATED = [b.name for b in rig.data.bones]


def add(*poses):
    out = {}
    for p in poses:
        for k, v in p.items():
            o = out.get(k, (0, 0, 0)); out[k] = tuple(o[i] + v[i] for i in range(3))
    return out


def scale(p, k): return {b: tuple(x * k for x in v) for b, v in p.items()}
def lerp(a, b, t): return add(scale(a, 1 - t), scale(b, t))


def mirror(p):
    """swap L/R and mirror: rx stays, ry/rz flip; loc x flips"""
    out = {}
    for k, v in p.items():
        n = k.replace('.L', '.#').replace('.R', '.L').replace('.#', '.R')
        out[n] = (-v[0], v[1], v[2]) if k.endswith('@') else (v[0], -v[1], -v[2])
    return out


def apply(p):
    for b in ANIMATED:
        pb = PB[b]; pb.rotation_euler = (0, 0, 0); pb.location = (0, 0, 0)
    for k, v in p.items():
        if k.endswith('@'):
            b = k[:-1]; PB[b].location = REST[b].inverted() @ (V(v) * K)
        else:
            PB[k].rotation_euler = Euler([math.radians(a) for a in v], 'XYZ')


def key(frame, p):
    apply(p)
    for b in ANIMATED:
        pb = PB[b]
        pb.keyframe_insert('rotation_euler', frame=frame, group=b)
        if b in ('Root', 'Pelvis') or 'Ctl' in b:
            pb.keyframe_insert('location', frame=frame, group=b)


def make_clip(name, keys, loop):
    """keys: list of (frame, pose). Returns the action (stashed in the NLA so it survives)."""
    act = bpy.data.actions.get(name)
    if act: bpy.data.actions.remove(act)
    rig.animation_data_create()
    act = bpy.data.actions.new(name); act.use_fake_user = True
    rig.animation_data.action = act
    for f, p in keys: key(f, p)
    end = keys[-1][0]
    act.frame_range = (keys[0][0], end); act.use_frame_range = True
    act['loop'] = bool(loop)
    return act


# ---------------------------------------------------------------- base poses
Z = {}
# resting sit: haunches lowered onto the folded hind legs, hocks flat on the ground, back rounded,
# front legs straight under the chest, head carried up.
SIT = {
    'Pelvis@': (0, 0.004, -0.050), 'Pelvis': (-16, 0, 0), 'Spine': (6, 0, 0), 'Chest': (2, 0, 0),
    'Neck': (-6, 0, 0), 'Head': (12, 0, 0),
    'FootCtl.L@': (0, -0.008, 0.0), 'FootCtl.R@': (0, -0.008, 0.0),
    'PawCtl.L@': (0, 0.010, 0), 'PawCtl.R@': (0, 0.010, 0),
    'Ear.L': (-8, 0, -6), 'Ear.R': (-8, 0, 6), 'EarTip.L': (-4, 0, 0), 'EarTip.R': (-4, 0, 0), 'Tail': (-10, 0, 0),
}
