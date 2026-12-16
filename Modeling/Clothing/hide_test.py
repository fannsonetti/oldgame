"""Fit testing for the hide set: skin a garment from its body, pose test strides, and count body clipping.
ClothTest_* actions are test poses only (the game's locomotion is procedural); they are never exported."""
import bpy, bmesh, math
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

# which body bones each piece may follow (others are dropped, the rest renormalised)
ALLOW = {
    'Wrap': ('Hips', 'Spine', 'Chest', 'Neck', 'Shoulder', 'UpperLeg'),
    'Breeches': ('Hips', 'Spine', 'UpperLeg'),
    'Footwraps': ('LowerLeg', 'Foot', 'Toes'),
    'ArmWraps': ('LowerArm', 'LowerArmTwist', 'Hand'),
    'Cap': ('Head', 'Neck'),
}
SOFT = {}   # hide lying on skin moves with the skin's own weights (any boost makes it stiffer than the skin)

# test poses: (bone, world axis, degrees) applied in order, parents first. -X swings a limb forward.
L, R = '.L', '.R'
POSES = {
    'walk': [('UpperLeg' + L, 'X', -30), ('LowerLeg' + L, 'X', 15), ('UpperLeg' + R, 'X', 18), ('LowerLeg' + R, 'X', 35),
             ('UpperArm' + L, 'X', 22), ('UpperArm' + R, 'X', -22), ('LowerArm' + R, 'X', -20)],
    'run': [('Spine', 'X', 12), ('UpperLeg' + L, 'X', -65), ('LowerLeg' + L, 'X', 85), ('UpperLeg' + R, 'X', 28),
            ('LowerLeg' + R, 'X', 100), ('UpperArm' + L, 'X', 40), ('LowerArm' + L, 'X', -60),
            ('UpperArm' + R, 'X', -45), ('LowerArm' + R, 'X', -80)],
    'crouch': [('Spine', 'X', 22), ('Chest', 'X', 10), ('UpperLeg' + L, 'Y', -15), ('UpperLeg' + L, 'X', -105),
               ('LowerLeg' + L, 'X', 125), ('UpperLeg' + R, 'Y', 15), ('UpperLeg' + R, 'X', -105), ('LowerLeg' + R, 'X', 125),
               ('Foot' + L, 'X', -30), ('Foot' + R, 'X', -30), ('UpperArm' + L, 'X', -35), ('UpperArm' + R, 'X', -35),
               ('LowerArm' + L, 'X', -50), ('LowerArm' + R, 'X', -50)],
}
FRAMES = {'rest': 1, 'walk': 11, 'run': 21, 'crouch': 31}


def make_test_action(rig):
    """ClothTest_<rig>: rest, walk, run, crouch on frames 1/11/21/31 (linear, test only)."""
    name = 'ClothTest_' + rig.name
    old = bpy.data.actions.get(name)
    if old: bpy.data.actions.remove(old)
    rig.animation_data_create(); keep = rig.animation_data.action
    rig.animation_data.action = None
    rig.data.pose_position = 'POSE'
    act = bpy.data.actions.new(name)
    rig.animation_data.action = act
    for pose, frame in FRAMES.items():
        for pb in rig.pose.bones:
            pb.rotation_mode = 'QUATERNION'; pb.rotation_quaternion = (1, 0, 0, 0); pb.location = (0, 0, 0)
        bpy.context.view_layer.update()
        for bone, ax, deg in POSES.get(pose, []):
            pb = rig.pose.bones[bone]
            h = pb.head.copy()
            pb.matrix = Matrix.Translation(h) @ Matrix.Rotation(math.radians(deg), 4, ax) @ Matrix.Translation(-h) @ pb.matrix
            bpy.context.view_layer.update()
        for pb in rig.pose.bones:
            pb.keyframe_insert('rotation_quaternion', frame=frame)
    return act, keep


def skin(garment, body, piece):
    """Weights from the nearest body surface, limited to the piece's bones; Armature modifier to the rig."""
    allow = ALLOW[piece]; softf = SOFT.get(piece)
    bm = bmesh.new(); bm.from_mesh(body.data); bm.faces.ensure_lookup_table()
    tree = BVHTree.FromBMesh(bm)
    names = {g.index: g.name for g in body.vertex_groups}
    bw = [{names[g.group]: g.weight for g in v.groups} for v in body.data.vertices]
    for g in list(garment.vertex_groups): garment.vertex_groups.remove(g)
    groups = {}
    for v in garment.data.vertices:
        soft = softf(v.co, body) if softf else {}
        p, n, fi, d = tree.find_nearest(v.co)
        f = bm.faces[fi]
        acc = {}
        ws = [1 / max((fv.co - p).length, 1e-4) for fv in f.verts]
        for fv, w in zip(f.verts, ws):
            for g, x in bw[fv.index].items():
                base = next((a for a in allow if g.startswith(a)), None)
                if base is None: continue
                acc[g] = acc.get(g, 0) + x * w * soft.get(base, 1)
        if not acc:  # nothing allowed nearby: follow the first allowed bone on this side
            acc = {allow[0]: 1}
        top = sorted(acc.items(), key=lambda kv: -kv[1])[:4]; tot = sum(x for _, x in top)
        for g, x in top:
            vg = groups.get(g) or garment.vertex_groups.new(name=g); groups[g] = vg
            vg.add([v.index], x / tot, 'REPLACE')
    bm.free()
    mod = garment.modifiers.get('Armature') or garment.modifiers.new('Armature', 'ARMATURE')
    mod.object = body.parent


def _inside(tree, p, d):
    """Ray parity: an odd number of body surface crossings along d means p is inside the body."""
    d = d.normalized(); n = 0; o = p.copy()
    for _ in range(40):
        hit = tree.ray_cast(o, d, 5.0)[0]
        if hit is None: break
        n += 1; o = hit + d * 1e-4
    return n % 2 == 1


def clip_report(body, garments, frames, depth=.003):
    """For each frame: garment vertices more than `depth` inside the posed body."""
    dg = bpy.context.evaluated_depsgraph_get(); out = {}
    for fr in frames:
        bpy.context.scene.frame_set(fr); dg.update()
        be = body.evaluated_get(dg); bme = bmesh.new(); bme.from_mesh(be.to_mesh()); be.to_mesh_clear()
        bme.faces.ensure_lookup_table(); tree = BVHTree.FromBMesh(bme)
        row = {}
        for g in garments:
            ge = g.evaluated_get(dg); me = ge.to_mesh()
            bad = 0; worst = 0
            for v in me.vertices:
                if not (_inside(tree, v.co, Vector((1, .013, .007))) and _inside(tree, v.co, Vector((.011, -.017, 1)))): continue
                d = tree.find_nearest(v.co)[3]
                if d > depth: bad += 1; worst = max(worst, d)
            ge.to_mesh_clear()
            row[g.name.split('_')[-1]] = (bad, round(worst, 3))
        bme.free(); out[fr] = row
    return out
