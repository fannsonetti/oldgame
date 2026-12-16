"""Exports the six survivor bodies (idle + sit clips, morphs), their hair/beard/linen and every refitted clothing set.
Run in the 'Survivor integration' scene of Survivors_Rigged.blend: exec(open(path).read())."""
import bpy, contextlib, glob, io, os, shutil, time

sc = bpy.data.scenes['Survivor integration']; bpy.context.window.scene = sc; sc.render.fps = 24
GAME = 'D:/Vibecoded/OldGame/Assets/Resources/Characters/'
OUT = bpy.app.tempdir.replace('\\', '/') + 'survivor_export/'   # staged: Unity may hold a file open while it imports
for d in ('Bodies', 'Armor'): os.makedirs(OUT + d, exist_ok=True)
BODIES = ('Male_Body_Avg', 'Female_Body_Avg', 'Male_Body_Lean', 'Male_Body_Stocky', 'Female_Body_Lean', 'Female_Body_Broad')
SETS = {'Fiber': 'Fiber', 'Hide': 'Hide', 'Wood': 'Wood', 'Fur': 'Fur', 'HA': 'HeavyAssault'}


def export(path, rig, objs, anim=False):
    for o in bpy.context.selected_objects: o.select_set(False)
    for o in [rig] + objs: o.hide_set(False); o.select_set(True)
    bpy.context.view_layer.objects.active = rig
    with contextlib.redirect_stdout(io.StringIO()):
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False, use_triangles=True,
                                 bake_anim=anim, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=True, bake_anim_simplify_factor=0, path_mode='STRIP', embed_textures=False)


def named(o, n):
    x = bpy.data.objects.get(n)
    if x and x is not o: x.name = n + '_was'
    o.name = n; assert o.name == n; o.data.name = n


def run(bodies=BODIES):
    for body in bodies:
        ob = bpy.data.objects[body + '_New']; rig = bpy.data.objects[ob['rig']]; loc = rig.location.copy(); rig.location = (0, 0, 0)
        on, rn = ob.name, rig.name; named(ob, body); named(rig, body + '_Rig')
        for kb in ob.data.shape_keys.key_blocks: kb.value = 0
        tracks = rig.animation_data.nla_tracks
        for t in tracks: t.mute = False
        sc.frame_set(1); export(OUT + 'Bodies/' + body + '.fbx', rig, [ob], True)
        for t in tracks: t.mute = True
        for pb in rig.pose.bones: pb.matrix_basis.identity()
        sc.frame_set(1)
        export(OUT + 'Armor/Survivor_%s.fbx' % body, rig, [bpy.data.objects[body + '_' + k] for k in ('Braies', 'Shift', 'Hair', 'Beard') if body + '_' + k in bpy.data.objects])
        for k, f in SETS.items():
            objs = [o for o in sc.objects if o.name.startswith('fit_' + body + '_' + k) and o.get('piece')]
            for o in objs: named(o, body + '_' + o['piece'])
            export(OUT + 'Armor/%s_%s.fbx' % (f, body), rig, objs)
            for o in objs: o.name = 'fit_' + body + '_' + o['piece']
        ob.name = on; rig.name = rn; rig.location = loc
        print(body, os.path.getsize(OUT + 'Bodies/' + body + '.fbx'))
    for f in glob.glob(OUT + '*/*.fbx'):
        to = GAME + os.path.relpath(f, OUT).replace('\\', '/')
        for attempt in range(20):
            try: shutil.copyfile(f, to); break
            except OSError: time.sleep(.5)
        else: raise RuntimeError('Locked: ' + to)
        os.remove(f)
