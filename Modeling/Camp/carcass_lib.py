"""Carcasses derived from the real animal models (Modeling/Rabbit_PS1.blend, Modeling/Wolf_PS1.blend).
exec() camp_lib.py, items_lib.py, then this, inside the live Blender. The source rigs are appended copies (Src_*);
the animal files themselves are never touched.

One baked "carcass pose" per animal: spine straight, hind legs stretched back, forelegs forward, head in line, tail
straight. The same posed mesh hangs head-down from the skinning frame by its hocks, lies on the table and runs on
the spit (the spit runs along the body, +Y in Blender, which is the animal's own length; head toward -Y).
From that one mesh:
  <A>Whole_PS1   the posed animal with its own fur texture
  <A>Skinned     the same mesh, every face re-UV'd to meat/membrane in the items atlas, split into the cut parts
                 by each face's dominant bone, open cuts capped (meat ring, bone centre)
  <A>Pelt_PS1    the animal's own skin emptied and flattened (same outline: ears, legs, tail)
"""

# Key pose: bone -> direction in armature space (+Y = toward the tail, +Z up, +X the animal's left).
# Bones not listed keep their rest direction relative to their parent.
POSE = {
    'Rabbit': {
        'Pelvis': (0, -1, .05), 'Spine': (0, -1, 0), 'Chest': (0, -1, 0), 'Neck': (0, -.96, .28), 'Head': (0, -1, -.06),
        'Ear.L': (.18, .8, .57), 'EarTip.L': (.15, .9, .4), 'Ear.R': (-.18, .8, .57), 'EarTip.R': (-.15, .9, .4),
        'Thigh.L': (.12, .82, -.35), 'Shin.L': (.04, .97, -.1), 'Foot.L': (.02, 1, 0), 'Toe.L': (.02, 1, 0),
        'Thigh.R': (-.12, .82, -.35), 'Shin.R': (-.04, .97, -.1), 'Foot.R': (-.02, 1, 0), 'Toe.R': (-.02, 1, 0),
        'UpperArm.L': (.08, -.7, -.7), 'Forearm.L': (.02, -.98, -.18), 'Paw.L': (0, -1, -.05),
        'UpperArm.R': (-.08, -.7, -.7), 'Forearm.R': (-.02, -.98, -.18), 'Paw.R': (0, -1, -.05),
        'Tail': (0, 1, .1),
    },
    'Wolf': {
        'Pelvis': (0, -1, 0), 'Spine': (0, -1, 0), 'Chest': (0, -1, 0), 'Neck': (0, -.96, .28), 'Head': (0, -1, -.05),
        'Ear.L': (.25, .6, .76), 'Ear.R': (-.25, .6, .76),
        'Thigh.L': (.06, .8, -.6), 'Shin.L': (.02, .98, -.2), 'Foot.L': (.01, 1, 0), 'Toe.L': (0, 1, 0),
        'Thigh.R': (-.06, .8, -.6), 'Shin.R': (-.02, .98, -.2), 'Foot.R': (-.01, 1, 0), 'Toe.R': (0, 1, 0),
        'UpperArm.L': (.04, -.6, -.8), 'Forearm.L': (.01, -.98, -.2), 'Paw.L': (0, -1, -.05),
        'UpperArm.R': (-.04, -.6, -.8), 'Forearm.R': (-.01, -.98, -.2), 'Paw.R': (0, -1, -.05),
        'Tail1': (0, 1, -.12), 'Tail2': (0, 1, -.08), 'Tail3': (0, 1, -.04),
    },
}

# Cut parts: part -> deform bones whose faces it takes. Every face goes to the part of its dominant bone.
PARTS = {
    'Rabbit': {
        'HindLeg_L': ['Thigh.L', 'Shin.L', 'Foot.L', 'Toe.L'], 'HindLeg_R': ['Thigh.R', 'Shin.R', 'Foot.R', 'Toe.R'],
        'Foreleg_L': ['UpperArm.L', 'Forearm.L', 'Paw.L'], 'Foreleg_R': ['UpperArm.R', 'Forearm.R', 'Paw.R'],
        'Torso': ['Root', 'Pelvis', 'Spine', 'Chest', 'Tail'],
        'Head': ['Neck', 'Head', 'Jaw', 'Nose', 'Ear.L', 'EarTip.L', 'Ear.R', 'EarTip.R'],
    },
    'Wolf': {
        'HindLeg_L': ['Thigh.L', 'Shin.L', 'Foot.L', 'Toe.L'], 'HindLeg_R': ['Thigh.R', 'Shin.R', 'Foot.R', 'Toe.R'],
        'Foreleg_L': ['UpperArm.L', 'Forearm.L', 'Paw.L'], 'Foreleg_R': ['UpperArm.R', 'Forearm.R', 'Paw.R'],
        'Loin': ['Root', 'Pelvis', 'Spine', 'Tail1', 'Tail2', 'Tail3'], 'Ribs': ['Chest'],
        'Head': ['Neck', 'Head', 'Jaw', 'Ear.L', 'Ear.R'],
    },
}
LIMB_CUT = .38   # blurred bone weight where a part is cut off: below .5 so legs keep their whole thigh and shoulder
BACK = {'Pelvis', 'Spine', 'Chest'}   # their upward faces show the silverskin
# Skinned surface: these bones' faces show membrane and sinew (FAT tile) rather than muscle.
MEMBRANE = {'Nose', 'Ear.L', 'EarTip.L', 'Ear.R', 'EarTip.R', 'Paw.L', 'Paw.R', 'Foot.L', 'Foot.R',
            'Toe.L', 'Toe.R', 'Tail', 'Tail2', 'Tail3'}


def pose(animal):
    """Puts Src_<animal>_Rig into the carcass pose (IK/copy-rotation muted on the copy) and returns the rig."""
    rig = bpy.data.objects['Src_%s_Rig' % animal]
    for pb in rig.pose.bones:
        for c in pb.constraints: c.mute = True
        pb.rotation_mode = 'QUATERNION'; pb.rotation_quaternion = (1, 0, 0, 0); pb.location = (0, 0, 0); pb.scale = (1, 1, 1)
    bpy.context.view_layer.update()
    order = [b.name for b in rig.data.bones]   # parents come before children
    for name in order:
        d = POSE[animal].get(name)
        if d is None: continue
        pb = rig.pose.bones[name]; M = pb.matrix.copy()
        q = M.col[1].xyz.normalized().rotation_difference(Vector(d).normalized())
        R = q.to_matrix().to_4x4() @ Matrix.Translation(-M.translation) @ M
        pb.matrix = Matrix.Translation(M.translation) @ R
        bpy.context.view_layer.update()
    return rig


def bake(animal, name, coll='Carcasses'):
    """A static copy of Src_<animal> in its current pose: same vertices, UVs, material and vertex groups."""
    src = bpy.data.objects['Src_' + animal]; dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(src.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    me.transform(src.matrix_world); me.name = name
    old = bpy.data.objects.get(name)
    if old: bpy.data.objects.remove(old)
    o = bpy.data.objects.new(name, me)
    c = bpy.data.collections.get(coll) or bpy.data.collections.new(coll)
    if c.name not in bpy.context.scene.collection.children: bpy.context.scene.collection.children.link(c)
    c.objects.link(o)
    for g in src.vertex_groups: o.vertex_groups.new(name=g.name)
    for v in src.data.vertices:
        for ge in v.groups: o.vertex_groups[ge.group].add([v.index], ge.weight, 'REPLACE')
    return o


def sides_y(o):
    """Cooking side per face from its normal, around the body's length (+Y): 0 back (+Z), 1 left (+X), 2 belly, 3 right."""
    for p in o.data.polygons:
        a = math.atan2(p.normal.x, p.normal.z)
        p.material_index = int(((a + math.pi / 4) % (2 * math.pi)) // (math.pi / 2))


def meat_uv(o, bones, rnd):
    """Every face planar-mapped at true size into MEAT, or FAT (membrane/sinew) for the bones listed in MEMBRANE."""
    uv = o.data.uv_layers.active.data
    strip = max(abs(v.co.x) for v in o.data.vertices) * .16   # silverskin: a narrow band either side of the spine line
    for p, b in zip(o.data.polygons, bones):
        pts = [o.data.vertices[i].co for i in p.vertices]
        t = FAT if b in MEMBRANE or (p.normal.z > .85 and b in BACK and abs(p.center.x) < strip) else MEAT
        for li, q in zip(p.loop_indices, planar(t, pts, p.normal, rnd)): uv[li].uv = q


def cap(o, rnd, bone_r=.3):
    """Closes each open cut: a ring of cut meat around a bone centre, both at true size."""
    bm = bmesh.new(); bm.from_mesh(o.data); uvl = bm.loops.layers.uv.active
    loops, seen = [], set()
    for e in bm.edges:
        if e.is_boundary and e not in seen:
            loop, v, cur = [], e.verts[0], e
            while cur and cur not in seen:
                seen.add(cur); loop.append(v); v = cur.other_vert(v)
                cur = next((x for x in v.link_edges if x.is_boundary and x not in seen), None)
            loops.append(loop)
    def put(f, t):
        n = f.normal if f.normal.length > 0 else Vector((0, 0, 1))
        for l, q in zip(f.loops, planar(t, [l.vert.co for l in f.loops], n, rnd)): l[uvl].uv = q
    for loop in loops:
        if len(loop) < 3: continue
        c = sum((v.co for v in loop), Vector()) / len(loop)
        inner = [bm.verts.new(c + (v.co - c) * bone_r) for v in loop]; mid = bm.verts.new(c)
        for i in range(len(loop)):
            j = (i + 1) % len(loop)
            for vs, t in (([loop[j], loop[i], inner[i]], MEAT), ([loop[j], inner[i], inner[j]], MEAT), ([inner[j], inner[i], mid], BONE)):
                try: f = bm.faces.new(vs)
                except ValueError: continue
                f.material_index = 0; f.normal_update(); put(f, t)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(o.data); bm.free(); o.data.update(); return len(loops)


def clean_cuts(bm, lab, bon, rings=2):
    """Straightens every seam between two parts into one flat cut, as a knife through the joint would make it.
    For each pair of touching parts: fit the plane the seam runs along, slice the faces within `rings` of the seam
    exactly on that plane, and give each sliced face to the part on its side. Both parts then share one clean, planar
    edge loop. lab / bon: int face layers (part index, dominant bone index), copied onto split faces by bisect."""
    import numpy as np
    pairs = set()
    for e in bm.edges:
        if len(e.link_faces) == 2:
            a, b = e.link_faces[0][lab], e.link_faces[1][lab]
            if a != b: pairs.add((min(a, b), max(a, b)))
    for A, B in sorted(pairs):
        seam = {v for v in bm.verts if {f[lab] for f in v.link_faces} >= {A, B}}
        if len(seam) < 3: continue
        P = np.array([v.co[:] for v in seam]); c = P.mean(0); n = np.linalg.svd(P - c)[2][2]
        side_a = np.mean([np.array(f.calc_center_median()[:]) for v in seam for f in v.link_faces if f[lab] == A], 0)
        if np.dot(side_a - c, n) < 0: n = -n   # n points into A
        band, front = set(), set(seam)
        for _ in range(rings):
            nf = {f for v in front for f in v.link_faces if f[lab] in (A, B)} - band
            band |= nf; front = {v for f in nf for v in f.verts}
        geom = list(band) + list({e for f in band for e in f.edges}) + list({v for f in band for v in f.verts})
        res = bmesh.ops.bisect_plane(bm, geom=geom, dist=1e-5, plane_co=Vector(c), plane_no=Vector(n))
        new = {g for g in res['geom'] if isinstance(g, bmesh.types.BMFace)}
        band_verts = {v for f in band for v in f.verts} | {g for g in res['geom'] if isinstance(g, bmesh.types.BMVert)}
        for f in {f for v in band_verts for f in v.link_faces if f[lab] in (A, B)} | new:
            if not all(v in band_verts for v in f.verts): continue
            d = np.dot(np.array(f.calc_center_median()[:]) - c, n)
            f[lab] = A if d > 0 else B
    return pairs


def despeckle(bm, lab):
    """A face whose edge-neighbours mostly belong to another part joins that part (no spikes or teeth along a cut)."""
    for _ in range(6):
        changed = 0
        for f in bm.faces:
            ns = [g[lab] for e in f.edges for g in e.link_faces if g is not f]
            if not ns: continue
            best = max(set(ns), key=ns.count)
            if best != f[lab] and ns.count(f[lab]) <= 1 and ns.count(best) >= 2:   # a tooth: held on by one edge at most
                f[lab] = best; changed += 1
        if not changed: break


def iso_cut(bm, lab, field, inside, take):
    """Slices the faces labelled `inside` along field == 0 (field: vert -> float) and relabels the positive side `take`.
    The zero line of a smooth field is a smooth curve on the real surface, so the cut has no teeth."""
    zero = set()
    region = [f for f in bm.faces if f[lab] == inside]
    for e in list({e for f in region for e in f.edges}):
        a, b = e.verts; fa, fb = field(a), field(b)
        if fa * fb < 0:
            t = fa / (fa - fb)
            if t < .12: zero.add(a)          # next to a vertex: cut through the vertex, no sliver
            elif t > .88: zero.add(b)
            else: ne, v = bmesh.utils.edge_split(e, a, t); zero.add(v)
        elif abs(fa) < 1e-9: zero.add(a)
    for f in [f for f in bm.faces if f[lab] == inside]:
        zs = [v for v in f.verts if v in zero]
        if len(zs) == 2 and not any(e for e in f.edges if set(e.verts) == set(zs)):
            try: bmesh.utils.face_split(f, zs[0], zs[1])
            except ValueError: pass
    for f in bm.faces:
        if f[lab] != inside: continue
        vals = [field(v) for v in f.verts if v not in zero]
        if vals and sum(vals) > 0: f[lab] = take
    # one piece only: stray islands of `take` go back, holes of `inside` within it join it
    islands = connected(bm, lab, take)
    for isl in sorted(islands, key=len)[:-1]:
        for f in isl: f[lab] = inside
    for isl in connected(bm, lab, inside):
        if len(isl) < 6:
            for f in isl: f[lab] = take
    return zero


def connected(bm, lab, value):
    seen, out = set(), []
    for f in bm.faces:
        if f[lab] != value or f in seen: continue
        stack, isl = [f], []
        seen.add(f)
        while stack:
            g = stack.pop(); isl.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h not in seen and h[lab] == value: seen.add(h); stack.append(h)
        out.append(isl)
    return out


def flatten_cuts(bm, lab, amount=.8):
    """Pulls each cut ring most of the way onto its own best-fit plane: a knife-flat face, the surface barely moved."""
    import numpy as np
    rings = {}
    for v in bm.verts:
        ls = sorted({f[lab] for f in v.link_faces})
        if len(ls) == 2: rings.setdefault(tuple(ls), []).append(v)
    for vs in rings.values():
        if len(vs) < 4: continue
        P = np.array([v.co[:] for v in vs]); c = P.mean(0); n = np.linalg.svd(P - c)[2][2]
        for v, p in zip(vs, P): v.co = Vector(p - n * np.dot(p - c, n) * amount)


def split(animal, whole, cut_y=None):
    """The skinned carcass as its cut parts: one object per PARTS entry, parented to <animal>Skinned.
    Faces start with the part of their dominant bone; clean_cuts then straightens each seam into a flat cut;
    a light smoothing (cut edges held) takes the crumple out of the posed surface; UVs are made last, at true size.
    cut_y: torso faces in front of this y start in Ribs (wolf), behind it in Loin."""
    rnd = random.Random(7); bones = dominant_bone(whole)
    names = list(PARTS[animal]); part_of = {b: p for p, bs in PARTS[animal].items() for b in bs}
    bone_names = sorted(set(bones))
    bm = bmesh.new(); bm.from_mesh(whole.data); bm.faces.ensure_lookup_table(); bm.verts.ensure_lookup_table()
    lab = bm.faces.layers.int.new('part'); bon = bm.faces.layers.int.new('bone')
    rest = names.index('Loin' if 'Loin' in names else 'Torso')
    for f, b in zip(bm.faces, bones): f[lab] = rest; f[bon] = bone_names.index(b)
    dl = bm.verts.layers.deform.active; gnames = [g.name for g in whole.vertex_groups]
    for part in [p for p in names if p not in ('Torso', 'Loin', 'Ribs')]:
        own = {gnames.index(b) for b in PARTS[animal][part] if b in gnames}
        w = {}
        for v in bm.verts:
            d = v[dl]; tot = sum(d.values()) or 1; w[v] = sum(x for g, x in d.items() if g in own) / tot
        for _ in range(8):   # blur the weights: their 0.5 line becomes a smooth curve round the joint
            w = {v: .5 * w[v] + .5 * sum(w[e.other_vert(v)] for e in v.link_edges) / max(len(v.link_edges), 1) for v in bm.verts}
        iso_cut(bm, lab, lambda v: w.get(v, .5) - LIMB_CUT, rest, names.index(part))
    if cut_y is not None:   # wolf: loin and ribs part at a straight cross-section of the spine
        iso_cut(bm, lab, lambda v: cut_y - v.co.y, rest, names.index('Ribs'))
    flatten_cuts(bm, lab)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])   # flat triangles: each takes its true-size UVs exactly (smoothing bends quads)
    keep = {v for v in bm.verts if len({f[lab] for f in v.link_faces}) > 1}   # the cut edges stay exactly on their planes
    for _ in range(2):
        bmesh.ops.smooth_vert(bm, verts=[v for v in bm.verts if v not in keep], factor=.35, use_axis_x=True, use_axis_y=True, use_axis_z=True)
    full = bpy.data.meshes.new(animal + '_cutwork'); bm.to_mesh(full); bm.free()
    root = bpy.data.objects.get(animal + 'Skinned') or bpy.data.objects.new(animal + 'Skinned', None)
    c = bpy.data.collections['Carcasses']
    if root.name not in c.objects: c.objects.link(root)
    out = []
    for i, part in enumerate(names):
        name = '%sSkinned_%s' % (animal, part)
        old = bpy.data.objects.get(name)
        if old: bpy.data.objects.remove(old)
        me = full.copy(); me.name = name; o = bpy.data.objects.new(name, me); c.objects.link(o); o.parent = root
        pl = me.attributes['part'].data; bl = me.attributes['bone'].data
        meat_uv(o, [bone_names[x.value] for x in bl], rnd)
        bm = bmesh.new(); bm.from_mesh(me); lay = bm.faces.layers.int['part']
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f[lay] != i], context='FACES')
        for f in bm.faces: f.smooth = True          # soft meat: smooth normals over the surface...
        for e in bm.edges: e.smooth = not e.is_boundary   # ...with a hard edge where the knife went in
        bm.to_mesh(me); bm.free()
        for a in ('part', 'bone'): me.attributes.remove(me.attributes[a])
        me.materials.clear()
        for m in side_mats(): me.materials.append(m)
        holes = cap(o, rnd); sides_y(o)   # the cut faces are new, so they stay flat
        out.append((part, len(me.polygons), holes))
    bpy.data.meshes.remove(full)
    return root, out


def even_fur(o, out_name, density, seed=1, angle=50):
    """Square, even texels on a fur mesh (whole carcass, pelt) without touching its shape.
    The animal's own UVs stretch once the body is posed or flattened, so: unwrap at true scale (one density everywhere),
    bake the animal's painted colours across smoothly (the stretched source pixels averaged, not copied as long blocks),
    then put back a square per-texel grain like the painted source. Saves Camp/<out_name>.png and points the material at it."""
    import numpy as np
    me = o.data
    if me.uv_layers.get('even'): me.uv_layers.remove(me.uv_layers['even'])   # safe to re-run
    src_uv = me.uv_layers[0].name
    m = me.materials[0]; nt = m.node_tree; tex = next(n for n in nt.nodes if n.type == 'TEX_IMAGE'); src = tex.image
    even = me.uv_layers.new(name='even')
    me.uv_layers.active = even
    bpy.ops.object.select_all(action='DESELECT'); bpy.context.view_layer.objects.active = o; o.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(angle), island_margin=.02, scale_to_bounds=False)
    bpy.ops.uv.pack_islands(rotate=True, margin=.02)
    bpy.ops.object.mode_set(mode='OBJECT'); even = me.uv_layers['even']   # edit mode reallocates layer data
    # density now: uv units per metre, the same on every island; pick the smallest square power-of-two that holds `density`
    area3 = sum(p.area for p in me.polygons)
    uv = np.array([l.uv[:] for l in even.data]); area_uv = 0
    for p in me.polygons:
        pts = uv[list(p.loop_indices)]; x, y = pts[:, 0], pts[:, 1]
        area_uv += abs(np.dot(x, np.roll(y, 1)) - np.dot(y, np.roll(x, 1))) / 2
    per_m = math.sqrt(area_uv / area3)
    res = 16
    while res * per_m < density: res *= 2
    k = density / (res * per_m)   # shrink the packed layout so the density is exact
    for l in even.data: l.uv = (l.uv[0] * k, l.uv[1] * k)
    img = bpy.data.images.get(out_name) or bpy.data.images.new(out_name, res, res)
    if tuple(img.size) != (res, res): img.scale(res, res)
    # bake: the material reads the old UVs through a linear (averaging) lookup, emits it, written into the even layout
    tex.interpolation = 'Linear'
    uvn = nt.nodes.new('ShaderNodeUVMap'); uvn.uv_map = src_uv; nt.links.new(uvn.outputs[0], tex.inputs[0])
    emit = nt.nodes.new('ShaderNodeEmission'); nt.links.new(tex.outputs[0], emit.inputs[0])
    outn = next(n for n in nt.nodes if n.type == 'OUTPUT_MATERIAL'); old_link = outn.inputs[0].links[0].from_socket
    nt.links.new(emit.outputs[0], outn.inputs[0])
    target = nt.nodes.new('ShaderNodeTexImage'); target.image = img; nt.nodes.active = target
    sc = bpy.context.scene; eng = sc.render.engine; sc.render.engine = 'CYCLES'; samples = sc.cycles.samples; sc.cycles.samples = 16
    sc.render.bake.margin = 2; sc.render.bake.use_selected_to_active = False
    bpy.ops.object.bake(type='EMIT', uv_layer='even')
    sc.render.engine = eng; sc.cycles.samples = samples
    # put the material back, now on the even layout and the new image (point filtered)
    nt.links.new(old_link, outn.inputs[0]); nt.nodes.remove(emit); nt.nodes.remove(uvn); nt.nodes.remove(target)
    tex.image = img; tex.interpolation = 'Closest'
    px = np.array(img.pixels[:], dtype=np.float32).reshape(res, res, 4)
    g = np.random.default_rng(seed).random((res, res)) - .5   # square fur grain, one value per texel
    px[..., :3] = np.clip(px[..., :3] * (1 + g[..., None] * .22), 0, 1)
    img.pixels.foreach_set(px.ravel()); img.filepath_raw = str(ROOT / (out_name + '.png')); img.file_format = 'PNG'; img.save()
    # the even layout becomes the only one, so the export carries it
    me.uv_layers.remove(me.uv_layers[src_uv]); me.uv_layers.active = me.uv_layers['even']; me.uv_layers['even'].name = 'UVMap'
    return res


def dominant_bone(o):
    """Per face: the deform bone with the most summed weight over its vertices."""
    names = [g.name for g in o.vertex_groups]; out = []
    for p in o.data.polygons:
        acc = {}
        for vi in p.vertices:
            for ge in o.data.vertices[vi].groups: acc[ge.group] = acc.get(ge.group, 0) + ge.weight
        out.append(names[max(acc, key=acc.get)] if acc else 'Root')
    return out
