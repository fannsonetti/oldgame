# PRIMAL Age I medical items, built headless from the existing items' own texels (items_tex.png), no new texture:
#   blender -b --factory-startup --python Modeling/scripts/medical_items.py
# Outputs go to Resources/Items (loaded by ItemModels as Items/<Id>_PS1, which also renders their HUD icons):
#   WoolBandage_PS1    a fat roll of pale wool pad bound with cord          (FAT tile + Cord texels)
#   Splint_PS1         two split laths with fibre padding between, two cord bindings  (Stick + Cord texels)
#   HerbPoultice_PS1   crushed flowers folded in a leaf, tied with fibre    (LEAF + BERRY tiles + Cord)
#   FungusSalve_PS1    rendered fat worked with mushroom, in a cupped leaf  (FAT + HIDE flecks + LEAF)
# Length along +Y, lying in XY, like the other items. A preview PNG per item goes to PREVIEW if set.
import bpy, bmesh, math, os, sys
from mathutils import Vector as V

ITEMS = r'D:\Vibecoded\OldGame\Assets\Primal\Resources\Items'
PREVIEW = os.environ.get('MED_PREVIEW', '')
TW, TH = 128, 256   # items_tex


def tile(x, y, w, h):
    """A tile's UV box (u0, v0, u1, v1) on items_tex, one texel in from each edge."""
    return ((x + 1) / TW, (y + 1) / TH, (x + w - 1) / TW, (y + h - 1) / TH)


CLOTH, FAT, LEAF, BERRY, HIDE = tile(96, 64, 32, 32), tile(0, 36, 32, 12), tile(32, 112, 32, 16), tile(32, 96, 32, 16), tile(64, 64, 32, 32)


def load(name):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(ITEMS, name + '_PS1.fbx'))
    new = [o for o in bpy.data.objects if o not in before]
    mesh = next(o for o in new if o.type == 'MESH')
    for o in new:
        if o is not mesh: bpy.data.objects.remove(o)
    return mesh


def uv_box(ob):
    uv = [l.uv for l in ob.data.uv_layers.active.data]
    u0, u1 = min(p.x for p in uv), max(p.x for p in uv); v0, v1 = min(p.y for p in uv), max(p.y for p in uv)
    return (u0 + 1 / TW, v0 + 1 / TH, u1 - 1 / TW, v1 - 1 / TH)


def tube(bm, uvl, path, radius, box, sides=6, squash=1.0):
    """A closed tube along path, UVs wrapped round box. squash flattens it along the path's up axis (a lath, a band)."""
    rings = []
    for i, p in enumerate(path):
        t = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
        side = t.cross(V((0, 0, 1))).normalized() if abs(t.z) < .9 else V((1, 0, 0))
        up = side.cross(t)
        rings.append([bm.verts.new(p + (side * math.cos(a) + up * math.sin(a) * squash) * radius)
                      for a in (2 * math.pi * k / sides + math.pi / sides for k in range(sides))])
    u0, v0, u1, v1 = box
    for i in range(len(rings) - 1):
        for k in range(sides):
            f = bm.faces.new((rings[i][k], rings[i][(k + 1) % sides], rings[i + 1][(k + 1) % sides], rings[i + 1][k]))
            for loop, (a, b) in zip(f.loops, ((k, i), (k + 1, i), (k + 1, i + 1), (k, i + 1))):
                loop[uvl].uv = (u0 + (u1 - u0) * a / sides, v0 + (v1 - v0) * (b % 2))
    for ring in (rings[0], rings[-1][::-1]):
        f = bm.faces.new(ring)
        for loop in f.loops: loop[uvl].uv = ((u0 + u1) / 2, (v0 + v1) / 2)


def band(bm, uvl, y, rx, rz, box, width=.012, sides=8, cx=0.0):
    """A cord loop round the item at Y = y: an elliptical ring of rx by rz, `width` wide."""
    path = []
    for k in range(sides + 1):
        a = 2 * math.pi * k / sides
        path.append(V((cx + rx * math.cos(a), y, rz * math.sin(a))))
    rings = []
    u0, v0, u1, v1 = box
    for p in path:
        out = V((p.x - cx, 0, p.z)).normalized()
        rings.append([bm.verts.new(p + V((0, -width / 2, 0)) + out * .002), bm.verts.new(p + V((0, width / 2, 0)) + out * .002),
                      bm.verts.new(p + V((0, width / 2, 0)) + out * .006), bm.verts.new(p + V((0, -width / 2, 0)) + out * .006)])
    for i in range(sides):
        for k in range(4):
            f = bm.faces.new((rings[i][k], rings[i][(k + 1) % 4], rings[i + 1][(k + 1) % 4], rings[i + 1][k]))
            for loop, (a, b) in zip(f.loops, ((k, i), (k + 1, i), (k + 1, i + 1), (k, i + 1))):
                loop[uvl].uv = (u0 + (u1 - u0) * a / 4, v0 + (v1 - v0) * (b % 2))


def lump(bm, uvl, centre, size, box, subdiv=2, seed=0, top_box=None, flatten_below=None):
    """A lumpy ellipsoid, UVs projected from above onto box (faces whose centre lies above the middle use top_box)."""
    geom = bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1)
    verts = geom['verts']
    for i, v in enumerate(verts):
        n = v.co.normalized()
        wob = 1 + .09 * math.sin(7.1 * n.x + seed) * math.cos(5.3 * n.y + 2 * seed) + .05 * math.sin(11 * n.z + seed)
        p = V((n.x * size.x, n.y * size.y, n.z * size.z)) * wob
        if flatten_below is not None and p.z < flatten_below: p.z = flatten_below + (p.z - flatten_below) * .25
        v.co = centre + p
    faces = {f for v in verts for f in v.link_faces}
    for f in faces:
        b = top_box if top_box and f.calc_center_median().z > centre.z else box
        u0, v0, u1, v1 = b
        for loop in f.loops:
            q = loop.vert.co - centre
            loop[uvl].uv = (u0 + (u1 - u0) * (q.x / size.x * .5 + .5), v0 + (v1 - v0) * (q.y / size.y * .5 + .5))


def new_item(name, material):
    old = bpy.data.objects.get(name)
    if old: bpy.data.objects.remove(old)
    me = bpy.data.meshes.new(name); ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    me.materials.append(material)
    bm = bmesh.new(); return ob, bm, bm.loops.layers.uv.new('UVMap')


def finish(ob, bm):
    bm.normal_update(); bm.to_mesh(ob.data); bm.free()
    me = ob.data
    print('ITEM', ob.name, 'tris', sum(len(p.vertices) - 2 for p in me.polygons),
          'size', [round(max(v.co[i] for v in me.vertices) - min(v.co[i] for v in me.vertices), 3) for i in range(3)])


def export(ob):
    bpy.ops.object.select_all(action='DESELECT')
    holder = bpy.data.objects.new(ob.name + '_origin', None); bpy.context.scene.collection.objects.link(holder)
    ob.parent = holder; ob.select_set(True); holder.select_set(True)
    path = os.path.join(ITEMS, ob.name + '.fbx')
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'}, apply_scale_options='FBX_SCALE_ALL',
                             mesh_smooth_type='FACE', use_mesh_modifiers=True, bake_anim=False, path_mode='STRIP')
    ob.parent = None; bpy.data.objects.remove(holder)
    print('EXPORTED', path)


def wool_bandage(m, cord):
    """A roll of carded wool pad, fatter and softer than the fibre bandage, its loose end lapped round and bound with cord."""
    ob, bm, uvl = new_item('WoolBandage_PS1', m)
    tube(bm, uvl, [V((0, y, 0)) for y in (-.07, -.035, 0, .035, .07)], .052, FAT, sides=9)
    tube(bm, uvl, [V((.05, -.06, -.01)), V((.062, -.02, -.035)), V((.06, .03, -.045))], .012, FAT, sides=5, squash=.4)   # the loose tail
    band(bm, uvl, -.04, .056, .056, cord); band(bm, uvl, .045, .056, .056, cord)
    finish(ob, bm); return ob


def splint(m, wood, cord):
    """Two split laths a forearm long, a pad of fibre between them, bound at each end: laid along the limb and tied on."""
    ob, bm, uvl = new_item('Splint_PS1', m)
    for x in (-.026, .026):
        tube(bm, uvl, [V((x, y, 0)) for y in (-.19, -.06, .06, .19)], .016, wood, sides=4, squash=.35)
    tube(bm, uvl, [V((0, y, 0)) for y in (-.15, 0, .15)], .02, CLOTH, sides=5, squash=.45)   # fibre pad between
    for y in (-.13, .13):
        band(bm, uvl, y, .047, .012, cord, width=.016)
    finish(ob, bm); return ob


def herb_poultice(m, cord):
    """A palm-sized packet: crushed flowers and leaves folded inside a broad leaf, tied round with fibre."""
    ob, bm, uvl = new_item('HerbPoultice_PS1', m)
    lump(bm, uvl, V((0, 0, 0)), V((.045, .065, .02)), LEAF, subdiv=2, seed=1.3, flatten_below=-.012)
    lump(bm, uvl, V((.012, .05, .016)), V((.016, .014, .008)), BERRY, subdiv=1, seed=4)    # the crushed flowers showing at the fold
    band(bm, uvl, 0, .048, .024, cord, width=.01)
    finish(ob, bm); return ob


def fungus_salve(m):
    """Rendered fat worked with crushed bracket fungus, a pale lump flecked brown, carried in a cupped leaf."""
    ob, bm, uvl = new_item('FungusSalve_PS1', m)
    lump(bm, uvl, V((0, 0, -.004)), V((.055, .07, .018)), LEAF, subdiv=2, seed=2.2, flatten_below=-.01)   # the leaf cup
    lump(bm, uvl, V((0, 0, .012)), V((.038, .048, .016)), FAT, subdiv=2, seed=.7)
    for i, (x, y) in enumerate(((-.014, .012), (.012, -.016), (.004, .022))):
        lump(bm, uvl, V((x, y, .024)), V((.008, .007, .004)), HIDE, subdiv=1, seed=i)   # fungus flecks
    finish(ob, bm); return ob


def preview(ob):
    if not PREVIEW: return
    for o in bpy.context.scene.objects: o.hide_render = o is not ob
    sc = bpy.context.scene
    cam = bpy.data.objects.get('PreviewCam') or bpy.data.objects.new('PreviewCam', bpy.data.cameras.new('PreviewCam'))
    if cam.name not in sc.collection.objects: sc.collection.objects.link(cam)
    lo = V([min(v.co[i] for v in ob.data.vertices) for i in range(3)]); hi = V([max(v.co[i] for v in ob.data.vertices) for i in range(3)])
    c = (lo + hi) / 2; r = (hi - lo).length
    cam.location = c + V((.9, -1.1, 1.0)).normalized() * r * 2.2
    cam.rotation_euler = (c - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.camera = cam
    sc.render.engine = 'BLENDER_WORKBENCH'; sc.display.shading.color_type = 'TEXTURE'; sc.display.shading.light = 'STUDIO'
    sc.render.resolution_x = sc.render.resolution_y = 320
    sc.render.filepath = os.path.join(PREVIEW, ob.name + '.png'); bpy.ops.render.render(write_still=True)


bpy.ops.wm.read_factory_settings(use_empty=True)
src = {n: load(n) for n in ('Bandage', 'Stick', 'Cord')}
m = src['Bandage'].data.materials[0]   # items_mat on items_tex
wood, cord = uv_box(src['Stick']), uv_box(src['Cord'])
img = next((n.image for n in m.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image), None) if m.use_nodes else None
if img is None or not img.has_data:   # the FBX strips paths; point the preview at the atlas
    img = bpy.data.images.load(os.path.join(ITEMS, 'items_tex.png')); m.use_nodes = True
    bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'); tex = m.node_tree.nodes.new('ShaderNodeTexImage')
    tex.image = img; tex.interpolation = 'Closest'; m.node_tree.links.new(tex.outputs[0], bsdf.inputs[0])
made = [wool_bandage(m, cord), splint(m, wood, cord), herb_poultice(m, cord), fungus_salve(m)]
for o in src.values(): bpy.data.objects.remove(o)
for o in made:
    export(o); preview(o)
