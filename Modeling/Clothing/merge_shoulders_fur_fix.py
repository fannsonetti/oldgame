"""2026-12-15: shoulder plates become part of the chestplates, and the fur legs get their clearances.
Run headless, once per file (each saves itself in place and re-exports the affected FBXs):
  blender -b HeavyAssault_PS1.blend      --python merge_shoulders_fur_fix.py -- heavy
  blender -b Clothing_PS1_AllBodies.blend --python merge_shoulders_fur_fix.py -- age1
heavy: HAPauldrons joins HAChestplate on every body.   age1: WoodShoulders joins WoodChest; then the fur leggings and
boots are pushed out (rest space, along the skin normal) so that (1) no idle frame has skin through them and
(2) the outer of the two never lies within CLEAR of the other (boot cuff vs legging hem)."""
import os, sys
import bpy, bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree

HERE = os.path.dirname(os.path.abspath(bpy.data.filepath))
OUT = os.path.normpath(os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'Characters', 'Armor'))
BODIES = ('Male_Body_Avg', 'Male_Body_Lean', 'Male_Body_Stocky', 'Female_Body_Avg', 'Female_Body_Lean', 'Female_Body_Broad')
SKIN_GAP, CLEAR, CAP = .014, .02, .03          # metres: fur to skin, fur layer to fur layer, biggest single push


def join_into(host, extra):
    host, extra = bpy.data.objects[host], bpy.data.objects[extra]
    with bpy.context.temp_override(active_object=host, selected_editable_objects=[host, extra], object=host):
        bpy.ops.object.join()


def export(body_name, set_name):
    for c in ('Bodies', set_name):
        bpy.data.collections[c].hide_viewport = False
        lc = bpy.context.view_layer.layer_collection.children[c]; lc.exclude = False; lc.hide_viewport = False
    rig = bpy.data.objects[body_name + '_Rig']
    pieces = [o for o in bpy.data.collections[set_name].objects if o.name.startswith(body_name + '_')]
    bpy.ops.object.select_all(action='DESELECT')
    for o in [rig] + pieces: o.hide_set(False); o.select_set(True)
    bpy.context.view_layer.objects.active = rig
    path = os.path.join(OUT, '%s_%s.fbx' % (set_name, body_name))
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                             bake_anim=False, path_mode='STRIP', embed_textures=False)
    print('EXPORTED', path, [o.name for o in pieces])


def evaluated(ob):
    e = ob.evaluated_get(bpy.context.evaluated_depsgraph_get()); me = e.to_mesh(); bm = bmesh.new(); bm.from_mesh(me); e.to_mesh_clear()
    return bm


def horizontal(n):
    h = Vector((n.x, n.y, 0)); return h.normalized() if h.length > .2 else n.normalized()


def fur_legs(bn):
    g = 'M' if bn.startswith('Male') else 'F'
    rig = bpy.data.objects[bn + '_Rig']; body = bpy.data.objects[bn]
    parts = [bpy.data.objects[bn + '_FurLeggings'], bpy.data.objects[bn + '_FurBoots']]
    rb = bmesh.new(); rb.from_mesh(body.data); rest = BVHTree.FromBMesh(rb)
    kz = rig.data.bones['LowerLeg.L'].head_local.z                # the knee: low-poly skin bulges between the fur's rings
    for v in parts[0].data.vertices:
        if abs(v.co.z - kz) < .07:
            loc, n, i, _ = rest.find_nearest(v.co); v.co = v.co + horizontal(n) * .006
    push = {p.name: [0.] * len(p.data.vertices) for p in parts}
    # 1. skin through the fur in the idle: deepest deficit over the loop
    rig.animation_data.action = bpy.data.actions['%s|Idle_%s' % (bn, g)]
    for fr in range(1, 98, 6):
        bpy.context.scene.frame_set(fr)
        pb = evaluated(body); pb.faces.ensure_lookup_table(); pt = BVHTree.FromBMesh(pb)
        for p in parts:
            pe = evaluated(p); pe.verts.ensure_lookup_table()
            for v in pe.verts:
                if v.co.z > .8 or v.co.z < .12: continue
                loc, n, i, d = pt.find_nearest(v.co)
                if loc is None or d > .1: continue
                signed = (v.co - loc).dot(pb.faces[i].normal)
                push[p.name][v.index] = max(push[p.name][v.index], SKIN_GAP - signed)
            pe.faces.ensure_lookup_table()
            for f in pe.faces:                                  # skin can bulge through the middle of a face too
                c = f.calc_center_median()
                if c.z > .8 or c.z < .12: continue
                loc, n, i, d = pt.find_nearest(c)
                if loc is None or d > .1: continue
                deficit = SKIN_GAP - (c - loc).dot(pb.faces[i].normal)
                for v in f.verts: push[p.name][v.index] = max(push[p.name][v.index], deficit)
            pe.free()
        pb.free()
    rig.animation_data.action = bpy.data.actions['%s|Idle_%s' % (bn, g)]; bpy.context.scene.frame_set(1)
    moved = 0
    for p in parts:
        for v in p.data.vertices:
            d = min(push[p.name][v.index], CAP)
            if d <= .001: continue
            loc, n, i, _ = rest.find_nearest(v.co)
            v.co = v.co + horizontal(n) * d; moved += 1
    # 2. the outer layer clears the inner one (boot cuff against legging hem)
    skin_d = lambda co: rest.find_nearest(co)[3]
    for _ in range(3):
        for a, b in ((parts[0], parts[1]), (parts[1], parts[0])):
            bm = bmesh.new(); bm.from_mesh(b.data); tb = BVHTree.FromBMesh(bm); bm.free()
            for v in a.data.vertices:
                q, _n, _i, gap = tb.find_nearest(v.co)
                if q is None or gap >= CLEAR or not .12 < v.co.z < .45: continue
                if skin_d(v.co) < skin_d(q): continue                  # the inner one stays; the other side moves
                loc, n, i, _ = rest.find_nearest(v.co)
                if abs(n.z) > .5: continue                             # soles and toe caps do not flare sideways
                v.co = v.co + horizontal(n) * min(CLEAR - gap, CAP); moved += 1
    for p in parts: p.data.update()
    print('FURFIX', bn, 'moved', moved)


mode = sys.argv[sys.argv.index('--') + 1]
if mode == 'heavy':
    for bn in BODIES:
        join_into(bn + '_HAChestplate', bn + '_HAPauldrons')
    bpy.ops.wm.save_mainfile()
    for bn in BODIES: export(bn, 'HeavyAssault')
elif mode == 'age1':
    for bn in BODIES:
        join_into(bn + '_WoodChest', bn + '_WoodShoulders')
        fur_legs(bn); fur_legs(bn)                  # twice: pushing one vertex out can uncover its neighbour
    bpy.ops.wm.save_mainfile()
    for bn in BODIES:
        export(bn, 'Wood'); export(bn, 'Fur')
