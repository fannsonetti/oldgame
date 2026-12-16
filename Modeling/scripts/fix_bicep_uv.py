"""One-off: add_elbow_loops merged faces across the left-elbow UV seam on the male bodies (black stripe on the
bicep). Re-maps those three faces from the pre-elbow-fix islands, saves the blend and re-exports the male FBX.
Run: blender -b Cavemen_Loincloth_PS1.blend --python scripts/fix_bicep_uv.py"""
import bpy, os
from mathutils import Vector
from mathutils.geometry import barycentric_transform

ROOT = os.path.dirname(bpy.data.filepath)
OLD = os.path.join(ROOT, 'Backups', 'pre_elbowfix_2026-11-30', 'Cavemen_Loincloth_PS1.blend')
OUT = os.path.join(ROOT, '..', 'Assets', 'Resources', 'Characters', 'Bodies')
NAMES = ['Male_Body_Avg', 'Male_Body_Lean', 'Male_Body_Stocky']
# the old elbow quad's two UV islands, as pre-fix triangles
TRI_A, TRI_B = (247, 252, 246), (247, 253, 252)


def span(uv, p):
    us = [uv[l].uv for l in p.loop_indices]
    return max((a - b).length for a in us for b in us)


with bpy.data.libraries.load(OLD) as (f, t):
    t.objects = list(NAMES)
old_objs = dict(zip(NAMES, t.objects))
for name in NAMES:
    me = bpy.data.objects[name].data
    old = old_objs[name].data
    uv, ouv = me.uv_layers.active.data, old.uv_layers.active.data
    done = 0
    for p in me.polygons:
        # broken = left-elbow faces whose UVs jump across the atlas (new-vertex numbering differs per body)
        if not (set(p.vertices) & {246, 247, 252, 253} and span(uv, p) > 0.2):
            continue
        tri = TRI_A if 246 in p.vertices else TRI_B
        src = next(q for q in old.polygons if set(q.vertices) == set(tri))
        at = {old.loops[l].vertex_index: ouv[l].uv.to_3d() for l in src.loop_indices}
        for l in p.loop_indices:
            co = me.vertices[me.loops[l].vertex_index].co
            r = barycentric_transform(co, *[old.vertices[i].co for i in tri], *[at[i] for i in tri])
            assert 0 <= r.x <= 1 and 0 <= r.y <= 1, (name, r)
            uv[l].uv = (r.x, r.y)
        assert span(uv, p) < 0.15, (name, p.index, span(uv, p))
        done += 1
    assert done == 3, (name, done)
    print('FIXED', name)
for o in old_objs.values():
    m = o.data
    bpy.data.objects.remove(o)
    if not m.users:
        bpy.data.meshes.remove(m)
bpy.ops.wm.save_mainfile()

# export settings: see memory/character-default-pose (NLA unmuted, frame 1, no leaf bones)
scene = bpy.data.scenes['Rigged']
bpy.context.window.scene = scene
for name in NAMES:
    body = scene.objects[name]
    rig = body.find_armature()
    for o in scene.objects:
        o.select_set(False)
    for o in (rig, body):
        o.hide_set(False)
        o.select_set(True)
    bpy.context.view_layer.objects.active = rig
    tracks = rig.animation_data.nla_tracks
    print('EXPORT', name, rig.name, [(tr.name, tr.mute, [s.name for s in tr.strips]) for tr in tracks])
    muted = [tr.mute for tr in tracks]
    for tr in tracks:
        tr.mute = False
    scene.frame_set(1)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + '.fbx'), use_selection=True, add_leaf_bones=False,
                             bake_anim_use_all_actions=False, path_mode='AUTO', embed_textures=False)
    for tr, m in zip(tracks, muted):
        tr.mute = m
