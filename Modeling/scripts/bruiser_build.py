"""Stage-one bruiser model and Blender approval views; no rig or animation."""
import bpy, math, random, builtins, json
from pathlib import Path
from mathutils import Vector
import numpy as np

ROOT = Path(r'D:\Vibecoded\OldGame\Modeling')
OUT = ROOT / 'Bruiser'
OUT.mkdir(exist_ok=True)
random.seed(29)
scene = bpy.data.scenes.new('Bruiser_Approval')
bpy.context.window.scene = scene

# Reuse Primal's connected caveman mesh without deleting other scenes' objects.
source = (ROOT / 'scripts/build.py').read_text()
source = source.replace("for o in list(bpy.data.objects):", "for o in list(bpy.context.scene.objects):")
exec(compile(source, 'build.py', 'exec'), globals())
body = bpy.data.objects['Caveman']
builtins._outdir = str(OUT)
paint_source = (ROOT / 'scripts/paint.py').read_text()
paint_source = paint_source.replace("name = 'caveman_tex'", "name = 'bruiser_tex'")
paint_source = paint_source.replace("'/caveman_tex.png'", "'/bruiser_tex.png'")
paint_source = paint_source.replace("'Caveman_MAT'", "'Bruiser_SkinHide'")
insert = '''
original_paint = paint
def paint(p, n, r):
    x, y, z = p
    c = original_paint(p, n, r)
    if r == 1 and n[1] < -0.28 and y < -0.12:
        # Broken ochre mask below the brow, retaining readable eyes and mouth.
        if abs(z - (EZ - 0.024)) < 0.014 and abs(x) > 0.035:
            return mix((126, 33, 22), (175, 55, 30), noise(p, 95))
        if 0.050 < abs(x) < 0.075 and EZ - 0.075 < z < EZ - 0.021:
            return (137, 37, 24)
    if r == 0 and n[1] < -0.3 and 1.21 < z < 1.39 and x < -0.035:
        stripe = x + 0.35 * (z - 1.3)
        if any(abs(stripe - v) < 0.011 for v in (-0.07, -0.12, -0.17)):
            return (145, 39, 25)
    return c
'''
paint_source = paint_source.replace('reg = me.attributes[\'region\'].data; uvl = me.uv_layers.active.data', insert + '\nreg = me.attributes[\'region\'].data; uvl = me.uv_layers.active.data')
exec(compile(paint_source, 'paint.py', 'exec'), globals())
OUT = ROOT / 'Bruiser'
body.name = 'Bruiser_Body'
body.data.name = 'Bruiser_Body_Mesh'
body.vertex_groups.clear()
regions = body.data.attributes['region'].data
for vert in body.data.vertices:
    x, y, z = vert.co
    # Thick torso, wide stance and neck; larger forearms retain existing UVs.
    width = 1.48 if z < 1.51 else 1.20
    if abs(x) > 0.30 and z > 0.85:
        x *= 1.34
        y = 0.02 + (y - 0.02) * 1.40
    else:
        x *= width
        y *= 1.40 if z < 1.52 else 1.17
    vert.co = (x, y - (0.035 if z > 1.5 else 0), z * 1.13)
body.data.update()

# Equipment uses a small nearest-filtered pixel atlas: fur, bone, hide, ochre.
palette = [(62, 43, 30), (188, 170, 125), (105, 66, 36), (126, 36, 23)]
rng = np.random.default_rng(29)
pixels = np.ones((64, 64, 4), dtype=np.float32)
for row in range(64):
    for col in range(64):
        tile = col // 16
        grain = rng.integers(-14, 15) + (6 if (row // 3 + col // 2) % 5 == 0 else 0)
        pixels[row, col, :3] = np.clip((np.array(palette[tile]) + grain) // 8 * 8, 0, 255) / 255
atlas = bpy.data.images.new('bruiser_gear_tex', width=64, height=64, alpha=False)
atlas.pixels.foreach_set(pixels.ravel())
atlas.filepath_raw = str(OUT / 'bruiser_gear_tex.png')
atlas.file_format = 'PNG'
atlas.save()
gear_mat = bpy.data.materials.new('Bruiser_Gear')
gear_mat.use_nodes = True
nodes = gear_mat.node_tree.nodes
shader = nodes.get('Principled BSDF')
shader.inputs['Roughness'].default_value = 1
shader.inputs['Specular IOR Level'].default_value = 0
tex = nodes.new('ShaderNodeTexImage')
tex.image = atlas
tex.interpolation = 'Closest'
gear_mat.node_tree.links.new(tex.outputs['Color'], shader.inputs['Base Color'])
gear = []

def finish(obj, name, tile):
    obj.name = name
    obj.data.materials.clear()
    obj.data.materials.append(gear_mat)
    for poly in obj.data.polygons:
        poly.use_smooth = False
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(island_margin=0.03)
    bpy.ops.mesh.quads_convert_to_tris()
    bpy.ops.object.mode_set(mode='OBJECT')
    for loop in obj.data.uv_layers.active.data:
        loop.uv.x = (tile + 0.08 + loop.uv.x * 0.84) / 4
        loop.uv.y = 0.04 + loop.uv.y * 0.92
    gear.append(obj)
    return obj

def ellipsoid(name, pos, scale, tile, segments=10, rings=5):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=rings, radius=1, location=pos)
    ob = bpy.context.object
    ob.scale = scale
    return finish(ob, name, tile)

def shaft(name, a, b, r1, r2, tile, count=8):
    a, b = Vector(a), Vector(b)
    bpy.ops.mesh.primitive_cone_add(vertices=count, radius1=r1, radius2=r2, depth=(b-a).length, location=(a+b)/2)
    ob = bpy.context.object
    ob.rotation_euler = (b-a).to_track_quat('Z', 'Y').to_euler()
    return finish(ob, name, tile)

# Asymmetric ragged shoulder pelt, with a light bone clasp and hanging fangs.
ellipsoid('Bruiser_ShoulderPelt', (.43, .055, 1.63), (.29, .245, .19), 0)
for i in range(9):
    angle = math.pi * 2 * i / 9
    x = .43 + .22 * math.cos(angle)
    y = .055 + .19 * math.sin(angle)
    shaft('Bruiser_PeltFringe', (x, y, 1.61), (x + .04 * math.cos(angle), y + .045 * math.sin(angle), 1.36 + .055 * (i % 3)), .064, .008, 0, 5)
ellipsoid('Bruiser_BoneClasp', (.39, -.205, 1.64), (.075, .035, .06), 1)
for i in range(5):
    x = (i-2) * .068
    z = 1.55 + abs(i-2) * .023
    shaft('Bruiser_NecklaceCord', (x-.034, -.226, z+.035), (x+.034, -.226, z+.035), .009, .009, 2, 6)
    shaft('Bruiser_Fang', (x, -.233, z+.026), (x-.008, -.248, z-.062), .023, .002, 1, 6)

# Thick rawhide wrist wraps and a matching shin guard.
for s in (-1, 1):
    for i in range(3):
        a = Vector((s*(.82+i*.028), .015, 1.22-i*.028))
        b = a + Vector((s*.025, 0, -.025))
        shaft('Bruiser_WristWrap', a, b, .096, .096, 2)
for i in range(3):
    shaft('Bruiser_ShinWrap', (.22, .01, .27+i*.040), (.22, .01, .30+i*.040), .118, .118, 2)

# A separate club, suitable for later hand attachment.
club_parts_start = len(gear)
grip = Vector((-1.035, -.015, 1.015))
tip = Vector((-1.48, -.035, .39))
butt = grip + (grip-tip).normalized() * .23
shaft('Bruiser_BoneClub_Shaft', tip, butt, .083, .049, 1, 9)
direction = (butt-tip).normalized()
for i in range(5):
    a = grip + direction*(i-2)*.025
    shaft('Bruiser_BoneClub_Grip', a, a+direction*.018, .073, .073, 2)
ellipsoid('Bruiser_BoneClub_Knuckle', tip+Vector((.085, 0, -.01)), (.19, .135, .16), 1)
ellipsoid('Bruiser_BoneClub_Knuckle', tip+Vector((-.085, 0, .055)), (.18, .14, .17), 1)
ellipsoid('Bruiser_BoneClub_Butt', butt, (.065, .064, .075), 1)
club_parts = gear[club_parts_start:]
bpy.ops.object.select_all(action='DESELECT')
for ob in club_parts: ob.select_set(True)
bpy.context.view_layer.objects.active = club_parts[0]
bpy.ops.object.join()
club = bpy.context.object
club.name = 'Bruiser_BoneClub'
gear = gear[:club_parts_start] + [club]

asset_objects = [body] + gear
for ob in asset_objects:
    ob['asset_stage'] = 'Model approval - no rig or animation'
    ob['style'] = 'Primal PS1 / flat shaded / nearest pixel textures'
    assert len(ob.data.polygons) > 0
    assert ob.data.uv_layers.active is not None
    assert all(len(p.vertices) == 3 for p in ob.data.polygons)
assert not any(ob.type == 'ARMATURE' for ob in scene.objects)

# Neutral presentation stage, kept in a separate collection from the asset.
stage = bpy.data.collections.new('Preview_Stage')
scene.collection.children.link(stage)
def stage_obj(ob):
    for collection in list(ob.users_collection): collection.objects.unlink(ob)
    stage.objects.link(ob)
    return ob
bpy.ops.mesh.primitive_plane_add(size=200, location=(0, 0, -.018))
floor = stage_obj(bpy.context.object)
floor.name = 'Preview_Ground'
mat = bpy.data.materials.new('Preview_Ground_MAT')
mat.diffuse_color = (.045, .055, .063, 1)
floor.data.materials.append(mat)
scene.world = bpy.data.worlds.new('Bruiser_Preview_World')
scene.world.use_nodes = True
scene.world.node_tree.nodes['Background'].inputs[0].default_value = (.13,.16,.19,1)
scene.world.node_tree.nodes['Background'].inputs[1].default_value = .6
def area(name, pos, power, size, color):
    data = bpy.data.lights.new(name, 'AREA')
    ob = bpy.data.objects.new(name, data)
    stage.objects.link(ob)
    ob.location = pos
    ob.rotation_euler = (Vector((0,0,1.1))-ob.location).to_track_quat('-Z','Y').to_euler()
    data.energy, data.shape, data.size, data.color = power, 'DISK', size, color
area('Preview_Key', (-3,-4,5), 420, 4, (1,.84,.69))
area('Preview_Fill', (3,-2,3), 260, 4, (.73,.84,1))
area('Preview_Rim', (1,3,4), 500, 3, (1,.72,.45))
camera_data = bpy.data.cameras.new('Preview_Camera')
camera = bpy.data.objects.new('Preview_Camera', camera_data)
stage.objects.link(camera)
scene.camera = camera
camera_data.type = 'ORTHO'
camera_data.ortho_scale = 3.50
scene.render.engine = 'BLENDER_EEVEE'
scene.render.resolution_x = 900
scene.render.resolution_y = 900
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'PNG'
scene.view_settings.view_transform = 'Standard'
scene.render.film_transparent = False
views = [('front', (0,-7,3.1)), ('three_quarter', (4,-7,3.4)), ('back', (-3,7,3.1))]
for name, pos in views:
    camera.location = pos
    camera.rotation_euler = (Vector((-.12,0,1.04))-camera.location).to_track_quat('-Z','Y').to_euler()
    scene.render.filepath = str(OUT / ('bruiser_'+name+'.png'))
    bpy.ops.render.render(write_still=True)
camera.location = views[1][1]
camera.rotation_euler = (Vector((-.12,0,1.04))-camera.location).to_track_quat('-Z','Y').to_euler()
for image in (atlas, bpy.data.images.get('bruiser_tex')): image.pack()
bpy.ops.object.select_all(action='DESELECT')
body.select_set(True)
bpy.context.view_layer.objects.active = body
for screen in bpy.data.screens:
    for ar in screen.areas:
        if ar.type == 'VIEW_3D':
            ar.spaces.active.region_3d.view_perspective = 'CAMERA'
            ar.spaces.active.shading.type = 'MATERIAL'
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT / 'Bruiser_PS1.blend'))
print(json.dumps({'blend': str(ROOT / 'Bruiser_PS1.blend'), 'triangles': sum(len(o.data.polygons) for o in asset_objects if o.name in bpy.data.objects), 'height': round(body.dimensions.z, 3), 'stage': 'awaiting model approval'}))
