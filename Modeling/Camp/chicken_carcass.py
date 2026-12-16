"""The chicken's carcass states and cuts, all from the living hen (Modeling/Chicken_PS1.blend), as carcass_lib does for
the rabbit and wolf. exec() inside Blender with Chicken_PS1.blend open: it builds into its own scene 'Carcass' and never
touches the living bird. Reuses carcass_lib's helpers unchanged (pose, bake, iso_cut, flatten_cuts, cap, meat_uv...).

One baked carcass pose (body straight along +Y, head toward -Y, legs stretched back, wings folded tight). From that one
posed mesh:
  ChickenWhole_PS1    feathered: the living surface with its plumage offset and feather islands, the hen's own texture
  ChickenPlucked_PS1  the same vertices without the plumage offset and without the feather islands: bare skin
                      (ChickenPluckedSkin.png), comb, wattles, beak and scaly feet kept
  ChickenSkinned_*    the plucked surface less comb and wattles, drawn in by the skin's thickness, split into the cuts by
                      each face's dominant bone (breast parted from the frame along a smooth field), every cut capped
  Feather_PS1         one loose feather (the resource plucking gives)
Exports (half a turn about Z, as the camp/items set): Assets/Primal/Resources/Items.
"""
import bpy, bmesh, math, random, os, shutil
from mathutils import Vector, Matrix

CAMPDIR = r'D:\Vibecoded\OldGame\Modeling\Camp'
SCRIPTS = r'D:\Vibecoded\OldGame\Modeling\scripts'
ITEMS = r'D:\Vibecoded\OldGame\Assets\Primal\Resources\Items'
if 'items_tex' not in bpy.data.images: bpy.data.images.load(CAMPDIR + r'\items_tex.png').name = 'items_tex'
if 'camp_tex' not in bpy.data.images: bpy.data.images.load(CAMPDIR + r'\camp_tex.png').name = 'camp_tex'
for lib in ('camp_lib.py', 'items_lib.py', 'carcass_lib.py'): exec(open(CAMPDIR + '\\' + lib).read())
exec(open(SCRIPTS + r'\chicken_build.py').read())   # RID, apply_fluff
exec(open(SCRIPTS + r'\chicken_paint.py').read())   # paint_mesh

POSE['Chicken'] = {
    'Pelvis': (0, -1, -.02), 'Spine': (0, -1, .02), 'Neck1': (0, -1, .06), 'Neck2': (0, -1, .02), 'Head': (0, -1, -.04),
    'Tail': (0, 1, .25),
    'Thigh.L': (.12, .75, -.65), 'Shin.L': (.06, .97, -.25), 'Tarsus.L': (.02, 1, -.04), 'Toe.L': (0, 1, -.1),
    'Thigh.R': (-.12, .75, -.65), 'Shin.R': (-.06, .97, -.25), 'Tarsus.R': (-.02, 1, -.04), 'Toe.R': (0, 1, -.1),
    'Wing.L': (.06, 1, -.1), 'WingTip.L': (-.12, 1, 0), 'Wing.R': (-.06, 1, -.1), 'WingTip.R': (.12, 1, 0),
}
# cut -> bones whose faces it takes; Carcass (the frame) keeps the rest, Breast is parted from it by BREAST below
CUTS = {
    'HeadNeck': ['Neck1', 'Neck2', 'Head'],
    'Wing_L': ['Wing.L', 'WingTip.L'], 'Wing_R': ['Wing.R', 'WingTip.R'],
    'Foot_L': ['Tarsus.L', 'Toe.L'], 'Foot_R': ['Tarsus.R', 'Toe.R'],
    'Drumstick_L': ['Shin.L'], 'Drumstick_R': ['Shin.R'],
    'Thigh_L': ['Thigh.L', 'Shin.L', 'Tarsus.L', 'Toe.L'], 'Thigh_R': ['Thigh.R', 'Shin.R', 'Tarsus.R', 'Toe.R'],   # the leg's whole field: the rest is already off
}
NAMES = ['Carcass', 'Breast'] + list(CUTS)
SKIN = .0025   # metres the bare skin is drawn in when it comes off
BACK.clear(); BACK.update({'Pelvis', 'Spine'})
MEMBRANE.clear(); MEMBRANE.update({'Head', 'Tarsus.L', 'Tarsus.R', 'Toe.L', 'Toe.R', 'Tail'})


def scene():
    """The 'Carcasses' collection of the Chicken scene, emptied. Refuses any other file: Blender may be shared."""
    assert bpy.data.filepath.lower().endswith('chicken_ps1.blend'), 'open Modeling/Chicken_PS1.blend first: ' + bpy.data.filepath
    sc = bpy.data.scenes['Chicken']
    c = bpy.data.collections.get('Carcasses') or bpy.data.collections.new('Carcasses')
    for o in list(c.all_objects): bpy.data.objects.remove(o)
    if c.name not in sc.collection.children: sc.collection.children.link(c)
    return c


def source(c):
    """Src_Chicken_Rig / Src_Chicken: copies of the living rig and hen, for carcass_lib.pose / bake."""
    rig = bpy.data.objects['Chicken_Rig'].copy(); rig.data = rig.data.copy(); rig.name = 'Src_Chicken_Rig'
    if rig.animation_data: rig.animation_data.action = None
    src = bpy.data.objects['Chicken_Hen'].copy(); src.data = src.data.copy(); src.name = 'Src_Chicken'
    for o in (rig, src): c.objects.link(o)
    src.parent = rig; src.modifiers['Armature'].object = rig
    return rig, src


def drop(o, regions):
    bm = bmesh.new(); bm.from_mesh(o.data); lay = bm.faces.layers.int['region']
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f[lay] in {RID[r] for r in regions}], context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bm.to_mesh(o.data); bm.free(); o.data.update()


def shrink(o, d):
    bm = bmesh.new(); bm.from_mesh(o.data); bm.normal_update()
    moves = [v.normal * d for v in bm.verts]
    for v, m in zip(bm.verts, moves): v.co -= m
    bm.to_mesh(o.data); bm.free(); o.data.update()


def skin_paint(p, n, r):
    """bare skin: pale and waxy, darker follicle pits, yellower over the thighs, flushed at the vent; comb and feet as alive"""
    x, y, z = p
    light = .86 + .2 * max(-.4, min(1, n[2] * .6 + .4))
    if r in (RID['comb'], RID['wattle']): return tuple(c * light for c in (150, 62, 50))
    if r == RID['beak']: return (186, 166, 112)
    if r == RID['eye']: return (96, 70, 58)                     # closed lid
    if r in (RID['shank'], RID['toe']): return tuple(c * light for c in (160, 146, 100))
    c = (226, 198, 164)
    if r in (RID['thigh'],): c = (220, 194, 140)
    if r == RID['tail']: c = (214, 172, 148)
    if r == RID['head']: c = (184, 104, 84)
    pit = (int(x * 400) + int(y * 400) * 3 + int(z * 400) * 7) % 5 == 0
    if pit: c = tuple(v * .86 for v in c)
    return tuple(v * light for v in c)


# The chicken's own copy of the items atlas (same size, layout and texel density, so the shared UVs still work):
# MEAT and FAT are its skin, cut faces move up to BREAST or DARK; the four cooking stages stay a quarter apart.
BREAST_Y, DARK_Y = 64, 100   # texel rows of the two flesh tiles, above BONE
LEG = ('Thigh', 'Drumstick', 'Foot')
CHICKEN = [  # skin, pink blotch, yellow skin, breast, breast grain, dark meat, dark grain, bone
    ((228, 200, 164), (220, 170, 154), (224, 192, 126), (232, 170, 166), (246, 208, 202), (202, 116, 114), (228, 164, 156), (228, 216, 192)),   # raw
    ((222, 184, 136), (214, 154, 128), (216, 172, 100), (232, 198, 184), (244, 224, 210), (184, 130, 114), (208, 164, 144), (212, 196, 164)),   # part
    ((194, 128, 60), (164, 94, 44), (200, 138, 54), (228, 208, 172), (244, 230, 200), (168, 120, 82), (196, 154, 112), (186, 156, 112)),        # cooked
]


def chicken_atlas():
    import numpy as np
    src = bpy.data.images['items_tex']; W, Ht = src.size
    px = np.empty(W * Ht * 4, np.float32); src.pixels.foreach_get(px); img = px.reshape(Ht, W, 4).copy()   # rows bottom up, as UVs
    burnt = img[0:36, 96:128].copy()
    def put(x, y, a): img[y:y + a.shape[0], x:x + a.shape[1], :3] = np.clip(a / 255, 0, 1)
    for k, (skin, blush, yellow, breast, bgrain, dark, dgrain, bone) in enumerate(CHICKEN):
        ox = 32 * k
        a = _grain(36, 32, skin, 110 + k, skin, .05)
        a[_noise(36, 32, 120, 3) > .68] = blush
        a[_noise(36, 32, 121) > .9] *= .9   # follicle pits
        put(ox, 0, a)
        put(ox, 36, _grain(12, 32, yellow, 130 + k, np.array(yellow) * .88, .07))
        b = _grain(16, 32, bone, 140 + k, np.array(bone) * .9, .07, along='v')
        if k == 0: b[:3] = (206, 120, 118)
        put(ox, 48, b)
        put(ox, BREAST_Y, _grain(36, 32, breast, 150 + k, bgrain, .07))
        put(ox, DARK_Y, _grain(36, 32, dark, 160 + k, dgrain, .09))
    for y in (0, BREAST_Y, DARK_Y): img[y:y + 36, 96:128] = burnt
    img[36:48, 96:128] = burnt[:12]
    im = bpy.data.images.get('ChickenMeat') or bpy.data.images.new('ChickenMeat', W, Ht, alpha=False)
    im.pixels.foreach_set(img.ravel()); im.filepath_raw = CAMPDIR + r'\ChickenMeat.png'; im.file_format = 'PNG'; im.save()
    shutil.copy(CAMPDIR + r'\ChickenMeat.png', ITEMS + r'\ChickenMeat.png')


def flesh_caps(o, first, part):
    """Faces from `first` on are the caps: their flesh (the MEAT tile) moves to the breast or dark-meat tile."""
    uv = o.data.uv_layers.active.data
    up = (DARK_Y if part.startswith(LEG) else BREAST_Y) / H
    for p in list(o.data.polygons)[first:]:
        if all(uv[i].uv.y <= 36 / H + 1e-5 for i in p.loop_indices):
            for i in p.loop_indices: uv[i].uv.y += up


def split_chicken(base):
    """ChickenSkinned_<cut> under ChickenSkinned, as carcass_lib.split: label by dominant bone, iso-cut each part off the
    frame along its blurred bone weights, part the breast off the frame, flatten the cut rings, true-size meat UVs, caps."""
    rnd = random.Random(7); bones = dominant_bone(base); bone_names = sorted(set(bones))
    bm = bmesh.new(); bm.from_mesh(base.data); bm.faces.ensure_lookup_table(); bm.verts.ensure_lookup_table()
    lab = bm.faces.layers.int.new('part'); bon = bm.faces.layers.int.new('bone')
    for f, b in zip(bm.faces, bones): f[lab] = 0; f[bon] = bone_names.index(b)
    dl = bm.verts.layers.deform.active; gnames = [g.name for g in base.vertex_groups]
    for part, owned in CUTS.items():   # head, wings, then each leg from the toes up: what hangs off a cut comes off first
        own = {gnames.index(b) for b in owned if b in gnames}; w = {}
        for v in bm.verts:
            d = v[dl]; tot = sum(d.values()) or 1; w[v] = sum(x for g, x in d.items() if g in own) / tot
        for _ in range(8):
            w = {v: .5 * w[v] + .5 * sum(w[e.other_vert(v)] for e in v.link_edges) / max(len(v.link_edges), 1) for v in bm.verts}
        iso_cut(bm, lab, lambda v: w.get(v, .5) - LIMB_CUT, 0, NAMES.index(part))
    # the breast: the frame's front underside, below the keel line and ahead of the thighs
    trunk = [v for v in bm.verts if all(f[lab] == 0 for f in v.link_faces)]
    zc = sorted(v.co.z for v in trunk)[len(trunk) // 2]; yb = max(v.co.y for v in trunk if v.co.z < zc) - .085
    iso_cut(bm, lab, lambda v: min(zc + .004 - v.co.z, yb - v.co.y) * 10, 0, NAMES.index('Breast'))
    despeckle(bm, lab)
    flatten_cuts(bm, lab)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    keep = {v for v in bm.verts if len({f[lab] for f in v.link_faces}) > 1}
    for _ in range(2):
        bmesh.ops.smooth_vert(bm, verts=[v for v in bm.verts if v not in keep], factor=.3, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    full = bpy.data.meshes.new('Chicken_cutwork'); bm.to_mesh(full); bm.free()
    c = bpy.data.collections['Carcasses']
    root = bpy.data.objects.new('ChickenSkinned', None); c.objects.link(root)
    out = []
    for i, part in enumerate(NAMES):
        name = 'ChickenSkinned_' + part
        me = full.copy(); me.name = name; o = bpy.data.objects.new(name, me); c.objects.link(o); o.parent = root
        meat_uv(o, [bone_names[x.value] for x in me.attributes['bone'].data], rnd)
        bm = bmesh.new(); bm.from_mesh(me); lay = bm.faces.layers.int['part']
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f[lay] != i], context='FACES')
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
        for f in bm.faces: f.smooth = True
        for e in bm.edges: e.smooth = not e.is_boundary
        bm.to_mesh(me); bm.free()
        for a in ('part', 'bone', 'region', 'fluff'):
            if a in me.attributes: me.attributes.remove(me.attributes[a])
        me.materials.clear()
        for m in side_mats(): me.materials.append(m)
        skin_faces = len(me.polygons)
        holes = cap(o, rnd); flesh_caps(o, skin_faces, part); sides_y(o)
        out.append((part, len(me.polygons), holes))
    bpy.data.meshes.remove(full)
    return root, out


def feather():
    """One loose body feather, 13 cm: a curved, tapering vane round a pale shaft, both faces, its own 16x32 texture."""
    o = bpy.data.objects.new('Feather_PS1', bpy.data.meshes.new('Feather_PS1')); bpy.data.collections['Carcasses'].objects.link(o)
    bm = bmesh.new(); uv = bm.loops.layers.uv.new('UVMap'); L, segs = .13, 6
    rows = []
    for k in range(segs + 1):
        t = k / segs; y = L * t; bend = .012 * math.sin(math.pi * t) + .006 * t * t
        half = .018 * math.sin(math.pi * min(1, .15 + t * .95)) ** .7 * (1 - .25 * t)
        if k == segs: half = 0
        rows.append([(Vector((-half, y, bend - .002)), (0, t)), (Vector((0, y, bend + .0015)), (.5, t)), (Vector((half * 1.1, y, bend - .002)), (1, t))])
    verts = [[bm.verts.new(p) for p, _ in r] for r in rows]
    for k in range(segs):
        for j in range(2):
            for flip in (False, True):
                q = [verts[k][j], verts[k][j + 1], verts[k + 1][j + 1], verts[k + 1][j]]
                uvq = [rows[k][j][1], rows[k][j + 1][1], rows[k + 1][j + 1][1], rows[k + 1][j][1]]
                if flip: q, uvq = q[::-1], uvq[::-1]
                try: f = bm.faces.new(q)
                except ValueError:   # the back face shares the front's verts: give it its own
                    q = [bm.verts.new(v.co) for v in q]; f = bm.faces.new(q)
                for l, u in zip(f.loops, uvq): l[uv].uv = u
    bm.to_mesh(o.data); bm.free()
    for p in o.data.polygons: p.use_smooth = False
    # texture: brown vane with darker bars and a pale shaft, the hen's palette
    import numpy as np
    W, H = 16, 32; img = np.zeros((H, W, 3))
    for yy in range(H):
        for xx in range(W):
            u, v = (xx + .5) / W, (yy + .5) / H
            c = np.array((128, 84, 52)) if (int(v * 9 + abs(u - .5) * 3) % 2) else np.array((96, 62, 40))
            if abs(u - .5) > .38: c = c * .8
            if v > .82: c = np.array((70, 48, 34))
            if abs(u - .5) < .07: c = np.array((206, 190, 150))
            img[yy, xx] = c
    im = bpy.data.images.get('ChickenFeather') or bpy.data.images.new('ChickenFeather', W, H)
    im.pixels.foreach_set(np.concatenate([img / 255, np.ones((H, W, 1))], 2).astype(np.float32).ravel())
    im.filepath_raw = CAMPDIR + r'\ChickenFeather.png'; im.file_format = 'PNG'; im.save()
    m = bpy.data.materials.get('ChickenFeather_MAT') or bpy.data.materials.new('ChickenFeather_MAT'); m.use_nodes = True
    tex = next((n for n in m.node_tree.nodes if n.type == 'TEX_IMAGE'), None) or m.node_tree.nodes.new('ShaderNodeTexImage')
    tex.image = im; tex.interpolation = 'Closest'
    m.node_tree.links.new(tex.outputs[0], next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED').inputs[0])
    o.data.materials.append(m)
    return o


def export(objs, path):
    """Objects at the origin, unturned: the chicken faces -Y in Blender, so Unity reads the model frame as the rabbit's (+z to the head, +y up)."""
    bpy.ops.object.select_all(action='DESELECT')
    keep = {o: (o.location.copy(), o.rotation_euler.copy()) for o in objs}
    for o in objs:
        o.select_set(True)
        if not o.parent: o.location = (0, 0, 0); o.rotation_euler = (0, 0, 0)
    holder = None
    if len([o for o in objs if o.type == 'MESH']) == 1 and len(objs) == 1:   # a lone mesh is collapsed into the root by Unity
        holder = bpy.data.objects.new(objs[0].name + '_origin', None); bpy.context.scene.collection.objects.link(holder); holder.select_set(True)
        holder.rotation_euler = (0, 0, 0)
    try:
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH', 'EMPTY'}, apply_scale_options='FBX_SCALE_ALL', global_scale=GAME_SCALE,
                                 mesh_smooth_type='FACE', use_mesh_modifiers=True, bake_anim=False, path_mode='STRIP')
    finally:
        if holder: bpy.data.objects.remove(holder)
        for o, (l, r) in keep.items(): o.location = l; o.rotation_euler = r


def build(do_export=True):
    sc = scene(); rig, src = source(sc)
    pose('Chicken'); bpy.context.view_layer.update()
    whole = bake('Chicken', 'ChickenWhole_PS1')
    apply_fluff(src, -1); bpy.context.view_layer.update()
    plucked = bake('Chicken', 'ChickenPlucked_PS1'); drop(plucked, ['feather'])
    base = bake('Chicken', 'ChickenSkinBase'); drop(base, ['feather', 'comb', 'wattle']); shrink(base, SKIN)
    # the whole set is centred on the feathered bird, so every state lies where the last one did
    mn = Vector([min((whole.matrix_world @ v.co)[i] for v in whole.data.vertices) for i in range(3)])
    mx = Vector([max((whole.matrix_world @ v.co)[i] for v in whole.data.vertices) for i in range(3)])
    centre = (mn + mx) / 2
    for o in (whole, plucked, base): o.data.transform(Matrix.Translation(-centre))
    ankles = [rig.matrix_world @ rig.pose.bones['Tarsus.' + S].tail for S in 'LR']
    hang = (ankles[0] + ankles[1]) / 2 - centre
    root, report = split_chicken(base)
    for name, parent in (('ChickenWhole_PS1_Hang', None), ('ChickenPlucked_PS1_Hang', None), ('ChickenSkinned_Hang', root)):
        e = bpy.data.objects.new(name, None); bpy.data.collections['Carcasses'].objects.link(e); e.location = hang; e.parent = parent
    paint_mesh(plucked, 'ChickenPluckedSkin', paint=skin_paint, out=CAMPDIR, fill=(220, 192, 158))
    chicken_atlas()
    f = feather()
    for o in (whole, plucked, base, root, f): o.hide_set(False)
    base.hide_set(True); rig.hide_set(True); src.hide_set(True)
    for k, o in enumerate((whole, plucked, root, f)): o.location.x = .6 + .35 * k   # laid out beside the living bird
    for n, o in (('ChickenWhole_PS1_Hang', whole), ('ChickenPlucked_PS1_Hang', plucked)): bpy.data.objects[n].location.x += o.location.x
    print('centre', tuple(round(x, 3) for x in centre), 'hang', tuple(round(x, 3) for x in hang), 'whole', tuple(round(x, 3) for x in (mx - mn)))
    for r in report: print('  cut %-12s %4d faces %d caps' % r)
    if do_export:
        export([whole, bpy.data.objects['ChickenWhole_PS1_Hang']], ITEMS + r'\ChickenWhole_PS1.fbx')
        export([plucked, bpy.data.objects['ChickenPlucked_PS1_Hang']], ITEMS + r'\ChickenPlucked_PS1.fbx')
        export([root] + list(root.children), ITEMS + r'\ChickenSkinned_PS1.fbx')
        export([f], ITEMS + r'\Feather_PS1.fbx')
        shutil.copy(r'D:\Vibecoded\OldGame\Modeling\chicken_hen_tex.png', CAMPDIR + r'\ChickenWholeFeathers.png')
        for t in ('ChickenWholeFeathers', 'ChickenPluckedSkin', 'ChickenFeather'): shutil.copy(CAMPDIR + '\\' + t + '.png', ITEMS + '\\' + t + '.png')
        print('EXPORTED to', ITEMS)
