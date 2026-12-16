# PRIMAL sheep: the game's food and item models, built from the sheep scene's carcass, hide and wool objects.
#   exec(open(r'D:\Vibecoded\OldGame\Modeling\scripts\sheep_items.py').read())   (live Blender, Sheep_PS1.blend)
# The game draws a whole carcass, a pelt and a held item with ONE texture, so each model's body + wool slots are packed
# side by side into one atlas at their own pixel size (45 texels/m kept). Outputs go straight to Resources/Items:
#   Sheep<Ewe|Ram>Whole_PS1 + Sheep<K>WholeFur.png     fleeced carcass
#   Sheep<K>Shorn_PS1 + Sheep<K>ShornFur.png           shorn carcass: the shorn state posed like the whole one
#   Sheep<K>Skinned_PS1                                the 8 cuts on items_tex (ram horns moved onto a horn-coloured texel block)
#   Sheep<K>Pelt_PS1 + Sheep<K>PeltFur.png             hide: items_tex flesh side + hide wool
#   Wool_PS1 + SheepWool.png                           a handful of raw wool (grey detail: the game tints it)
#   Shears_PS1                                         bow-spring flint shears from the Stick / Flint / Cord items (items_tex)
import bpy, bmesh, math, os, sys
import numpy as np
from mathutils import Vector as V, Matrix
sys.path.insert(0, r'D:\Vibecoded\OldGame\Modeling\scripts')
import importlib, sheep_lib as L; importlib.reload(L)

ITEMS = r'D:\Vibecoded\OldGame\Assets\Primal\Resources\Items'
SC = bpy.data.scenes['Sheep']
HORN_UV = ((80 + 2) / 128, (245 + 2) / 256)   # 4x4 texels of items_tex closest to the horn colour (measured)
COLL = bpy.data.collections.get('GameItems') or bpy.data.collections.new('GameItems')
if COLL.name not in SC.collection.children: SC.collection.children.link(COLL)


def px(img):
    return np.array(img.pixels[:], dtype=np.float32).reshape(img.size[1], img.size[0], 4)


def save_png(arr, path):
    im = bpy.data.images.new('_atlas', arr.shape[1], arr.shape[0], alpha=True)
    im.pixels = arr.ravel(); im.filepath_raw = path; im.file_format = 'PNG'; im.save(); bpy.data.images.remove(im)


def slot_image(mat):
    return next(n.image for n in mat.node_tree.nodes if n.type == 'TEX_IMAGE' and n.image)


def fresh(name, src, coords=None):
    old = bpy.data.objects.get(name)
    if old: bpy.data.objects.remove(old)
    me = src.data.copy(); me.name = name
    ob = bpy.data.objects.new(name, me); COLL.objects.link(ob)
    if coords is not None:
        for v, c in zip(me.vertices, coords): v.co = c
    return ob


def pack(ob, texture_path, images=None):
    """Packs each material slot's image side by side (left to right, bottom aligned) and remaps the UVs to it."""
    me = ob.data
    imgs = images or [slot_image(m) for m in me.materials]
    W = sum(i.size[0] for i in imgs); H = max(i.size[1] for i in imgs)
    atlas = np.zeros((H, W, 4), np.float32); x = 0; off = []
    for im in imgs:
        w, h = im.size; atlas[:h, x:x + w] = px(im); off.append((x, w, h)); x += w
    uv = me.uv_layers.active.data
    for p in me.polygons:
        x0, w, h = off[p.material_index]
        for li in p.loop_indices:
            u, v = uv[li].uv; uv[li].uv = ((x0 + u * w) / W, v * h / H)
    for p in me.polygons: p.material_index = 0
    mat = me.materials[0]; me.materials.clear(); me.materials.append(mat)
    save_png(atlas, texture_path)
    return W, H


def export(ob, path):
    """One mesh at the origin under an empty, so Unity keeps the mesh name (chicken_carcass.export's convention)."""
    bpy.ops.object.select_all(action='DESELECT')
    holder = bpy.data.objects.new(ob.name + '_origin', None); COLL.objects.link(holder)
    parent, ob.parent = ob.parent, holder
    hidden = ob.hide_get(); ob.hide_set(False)   # a hidden object is not selected, and exports nothing
    ob.select_set(True); holder.select_set(True)
    try:
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'}, apply_scale_options='FBX_SCALE_ALL',
                                 mesh_smooth_type='FACE', use_mesh_modifiers=True, bake_anim=False, path_mode='STRIP')
    finally:
        ob.parent = parent; ob.hide_set(hidden); bpy.data.objects.remove(holder)
    print('EXPORTED', path)


def export_group(root, path):
    bpy.ops.object.select_all(action='DESELECT')
    for o in [root] + list(root.children): o.hide_set(False); o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'}, apply_scale_options='FBX_SCALE_ALL',
                             mesh_smooth_type='FACE', use_mesh_modifiers=True, bake_anim=False, path_mode='STRIP')
    print('EXPORTED', path)


def carcasses(sex):
    base = bpy.data.objects['Sheep_Base' if sex == 'Ewe' else 'Sheep_RamBase']
    whole_src = bpy.data.objects['Sheep%sWholeCarcass_PS1' % sex]
    whole = fresh('Sheep%sWhole_PS1' % sex, whole_src)
    pack(whole, os.path.join(ITEMS, 'Sheep%sWholeFur.png' % sex)); export(whole, os.path.join(ITEMS, whole.name + '.fbx'))
    # the shorn coat in the carcass pose: same topology, so its rest shape goes through the same rigid pose
    shorn_live = bpy.data.objects['Sheep_%s_Shorn' % sex]
    coords = L.pose_coords(base, [v.co.copy() for v in shorn_live.data.vertices])
    check = L.pose_coords(base, [v.co.copy() for v in bpy.data.objects['Sheep_%s' % sex].data.vertices])
    err = max((a - b.co).length for a, b in zip(check, whole_src.data.vertices))
    drop = whole_src.data.vertices[0].co - check[0]   # the whole carcass was lowered onto the ground after posing
    coords = [c + drop for c in coords]
    print(sex, 'pose reproduces the whole carcass to %.4f m before the drop of %.3f m' % (err, drop.z))
    shorn = fresh('Sheep%sShorn_PS1' % sex, whole_src, coords)
    shorn.data.materials[1] = shorn_live.data.materials[1]
    pack(shorn, os.path.join(ITEMS, 'Sheep%sShornFur.png' % sex)); export(shorn, os.path.join(ITEMS, shorn.name + '.fbx'))
    pelt = fresh('Sheep%sPelt_PS1' % sex, bpy.data.objects['Sheep%sHide_PS1' % sex])
    pack(pelt, os.path.join(ITEMS, 'Sheep%sPeltFur.png' % sex)); export(pelt, os.path.join(ITEMS, pelt.name + '.fbx'))
    # cuts: on items_tex already; the ram's horns (5th slot, its body texture) move onto a horn-coloured block
    src = bpy.data.objects['Sheep%sSkinned' % sex]
    root = bpy.data.objects.get('Sheep%sSkinned_PS1' % sex)
    if root:
        for c in list(root.children): bpy.data.objects.remove(c)
        bpy.data.objects.remove(root)
    root = bpy.data.objects.new('Sheep%sSkinned_PS1' % sex, None); COLL.objects.link(root)
    for c in src.children:
        part = fresh(c.name.replace('Sheep', 'Game'), c)   # mesh names must still end in Skinned_<part>
        part.parent = root; part.matrix_world = c.matrix_world
        me = part.data
        if len(me.materials) > 4:
            uv = me.uv_layers.active.data
            for p in me.polygons:
                if p.material_index == 4:
                    for li in p.loop_indices: uv[li].uv = HORN_UV
                    p.material_index = 0
            me.materials.pop(index=4)
    export_group(root, os.path.join(ITEMS, root.name + '.fbx'))


def wool():
    ob = bpy.data.objects['Wool_PS1']
    save_png(px(slot_image(ob.data.materials[0])), os.path.join(ITEMS, 'SheepWool.png'))
    export(ob, os.path.join(ITEMS, 'Wool_PS1.fbx'))


def uv_box(ob):
    """The UV rectangle an item's faces use: (u0, v0, u1, v1), shrunk a texel so tubes never bleed into a neighbour."""
    uv = [l.uv for l in ob.data.uv_layers.active.data]
    u0, u1 = min(p.x for p in uv), max(p.x for p in uv); v0, v1 = min(p.y for p in uv), max(p.y for p in uv)
    return (u0 + 1 / 128, v0 + 1 / 256, u1 - 1 / 128, v1 - 1 / 256)


def tube(bm, uvl, path, radius, box, sides=6):
    """A closed-ended tube along path (list of Vectors), UVs wrapped round box (around = u, along = v)."""
    rings = []
    for i, p in enumerate(path):
        t = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
        side = t.cross(V((0, 0, 1))).normalized() if abs(t.z) < .9 else V((1, 0, 0))
        up = side.cross(t)
        rings.append([bm.verts.new(p + (side * math.cos(a) + up * math.sin(a)) * radius)
                      for a in (2 * math.pi * k / sides for k in range(sides))])
    u0, v0, u1, v1 = box
    for i in range(len(rings) - 1):
        for k in range(sides):
            f = bm.faces.new((rings[i][k], rings[i][(k + 1) % sides], rings[i + 1][(k + 1) % sides], rings[i + 1][k]))
            for loop, (a, b) in zip(f.loops, ((k, i), (k + 1, i), (k + 1, i + 1), (k, i + 1))):
                loop[uvl].uv = (u0 + (u1 - u0) * a / sides, v0 + (v1 - v0) * (b % 2))   # rows alternate ends of the strip
    for ring in (rings[0], rings[-1][::-1]):
        f = bm.faces.new(ring)
        for loop in f.loops: loop[uvl].uv = ((u0 + u1) / 2, (v0 + v1) / 2)


def shears():
    """Bow-spring shears, the form sheep were shorn with for two thousand years, made here of a bent green withy with a
    flint flake bound to each arm: squeezing the arms closes the edges, the bow springs them open. Grip at the bow,
    length along +Y, flat in XY (items lie on their side). Texels come from the Stick, Cord and Flint items' own UVs."""
    parts = {}
    for n in ('Stick', 'Flint', 'Cord'):
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=os.path.join(ITEMS, n + '_PS1.fbx'))
        new = [o for o in bpy.data.objects if o not in before]
        parts[n] = next(o for o in new if o.type == 'MESH')
        for o in new:
            if o is not parts[n]: bpy.data.objects.remove(o)
    wood, cord = uv_box(parts['Stick']), uv_box(parts['Cord'])
    old = bpy.data.objects.get('Shears_PS1')
    if old: bpy.data.objects.remove(old)
    me = bpy.data.meshes.new('Shears_PS1'); ob = bpy.data.objects.new('Shears_PS1', me); COLL.objects.link(ob)
    me.materials.append(parts['Stick'].data.materials[0])
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new('UVMap')
    R, arm = .028, .16
    bow = [V((-R, arm * (1 - k / 4), 0)) for k in range(4)]
    bow += [V((-R * math.cos(math.pi * k / 8), -R * .9 * math.sin(math.pi * k / 8), 0)) for k in range(9)]
    bow += [V((R, arm * k / 4, 0)) for k in range(1, 5)]
    tube(bm, uvl, bow, .0065, wood)
    for s in (-1, 1):
        tube(bm, uvl, [V((s * R, .085, 0)), V((s * R, .105, 0))], .0095, cord)          # binding over each flake's tang
    tube(bm, uvl, [V((-.012, -R * .9 - .002, 0)), V((.012, -R * .9 - .002, 0))], .009, cord)  # whipping round the bow
    # flakes: the Flint item's own mesh, flattened to a blade with its edge toward the other arm
    src = parts['Flint'].data; fl = [parts['Flint'].matrix_world @ v.co for v in src.vertices]
    lo = V([min(p[i] for p in fl) for i in range(3)]); hi = V([max(p[i] for p in fl) for i in range(3)])
    size = V((.011, .075, .026)); order = sorted(range(3), key=lambda i: hi[i] - lo[i])   # thinnest, middle, longest
    for s in (-1, 1):
        vs = []
        for p in fl:
            n = [(p[i] - (lo[i] + hi[i]) / 2) / max(hi[i] - lo[i], 1e-5) for i in range(3)]
            vs.append(bm.verts.new(V((s * (R - .009) + n[order[0]] * size.x, .14 + n[order[2]] * size.y, n[order[1]] * size.z))))
        suv = src.uv_layers.active.data
        for poly in src.polygons:
            vv = [vs[i] for i in poly.vertices]
            if s < 0: vv = vv[::-1]
            try: f = bm.faces.new(vv)
            except ValueError: continue
            li = list(poly.loop_indices)
            if s < 0: li = li[::-1]
            for loop, l in zip(f.loops, li): loop[uvl].uv = suv[l].uv
    bm.normal_update(); bm.to_mesh(me); bm.free()
    for p in parts.values(): bpy.data.objects.remove(p)
    print('shears tris', sum(len(p.vertices) - 2 for p in me.polygons),
          'size', [round(max(v.co[i] for v in me.vertices) - min(v.co[i] for v in me.vertices), 3) for i in range(3)])
    export(ob, os.path.join(ITEMS, 'Shears_PS1.fbx'))
    return ob



ONLY = globals().get('ONLY', ['Ewe', 'Ram', 'wool', 'shears'])
for sex in ('Ewe', 'Ram'):
    if sex in ONLY: carcasses(sex)
if 'wool' in ONLY: wool()
if 'shears' in ONLY: shears()
