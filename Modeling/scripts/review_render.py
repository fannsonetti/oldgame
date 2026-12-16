# Headless review sheet: renders the named objects (workbench, material colours) from several views into one PNG.
#   blender -b <file> --python review_render.py -- <out.png> <obj1,obj2,...> [frame]
import bpy, sys, math, os
from mathutils import Vector
args = sys.argv[sys.argv.index('--') + 1:]
out, names = args[0], args[1].split(',')
frame = int(args[2]) if len(args) > 2 else None
sc = bpy.context.scene
if frame is not None: sc.frame_set(frame)
objs = [bpy.data.objects[n] for n in names]
for o in sc.objects: o.hide_render = True
show = set()
for o in objs:
    show.add(o); show.update(o.children_recursive)
for o in show: o.hide_render = False; o.hide_set(False)
dg = bpy.context.evaluated_depsgraph_get()
pts = [o.matrix_world @ Vector(c) for o in show if o.type == 'MESH' for c in o.evaluated_get(dg).bound_box]
lo = Vector([min(p[i] for p in pts) for i in range(3)]); hi = Vector([max(p[i] for p in pts) for i in range(3)])
c = (lo + hi) / 2; r = (hi - lo).length / 2
sc.render.engine = 'BLENDER_WORKBENCH'; sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'TEXTURE'
sc.render.resolution_x, sc.render.resolution_y = 480, 360; sc.render.film_transparent = False
cam = bpy.data.objects.new('ReviewCam', bpy.data.cameras.new('ReviewCam')); sc.collection.objects.link(cam); sc.camera = cam
cam.data.type = 'ORTHO'; cam.data.ortho_scale = r * 2.3
import numpy as np
tiles = []
for d in ((-1, 0, .15), (0, -1, .2), (.7, -.7, .5), (0, 0, 1), (.6, .8, .3), (0, 1, .1)):
    d = Vector(d).normalized(); cam.location = c + d * 3
    cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = out + '_t.png'; bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(sc.render.filepath); a = np.array(im.pixels[:]).reshape(360, 480, 4); bpy.data.images.remove(im)
    a[:2] = 0; a[:, :2] = 0; tiles.append(a)
rows = [np.concatenate(tiles[i:i + 3], 1) for i in (0, 3)]
sheet = np.concatenate(rows[::-1], 0)
im = bpy.data.images.new('sheet', sheet.shape[1], sheet.shape[0]); im.pixels = sheet.ravel(); im.filepath_raw = out; im.file_format = 'PNG'; im.save()
os.remove(out + '_t.png'); print('SHEET', out)
