"""Age V Heavy Assault armour (developer-only set), industrial design: a purpose-built steel suit worn over a
matte black gridded undersuit. Thick angular shells enclose the torso and limbs; the undersuit shows only at the
joints. Six pieces, one game slot each:
  Helmet -> Head, Chestplate -> Torso, Pauldrons -> Neck, Gauntlets -> Hands, Leggings -> Legs, Boots -> Feet.
Every shell is fitted to the body's own bind-pose joints and vertices, so the same recipe fits all six bodies.
Shells are chamfered octagonal sections lofted along a bone, rigid on one bone (or a fixed blend of two at a joint).
Each has reinforced lips at its open ends and recessed seams (dark faces). The undersuit is cut from the body's own
faces and keeps the body's weights.
Run in Blender:  import heavy_tex; heavy_tex.paint(); import heavy_pieces as HA; HA.build_all(body)"""
import math, random
import bpy, bmesh
from mathutils import Vector, Matrix
import hide_lib as H
import hide_test as HT
from hide_pieces import _key

COL = 'HeavyAssault'
TILE = {'steel': (0, 0), 'red': (1, 0), 'suit': (0, 1), 'dark': (1, 1)}
SLOT = {'Helmet': 'Head', 'Chestplate': 'Torso', 'Pauldrons': 'Neck', 'Gauntlets': 'Hands', 'Leggings': 'Legs', 'Boots': 'Feet'}
UP = Vector((0, 0, 1))


def mat():
    """The atlas times the baked vertex shade (as the game's clothing shader draws it)."""
    m = H.material('Heavy_MAT', 'heavy_tex'); nt = m.node_tree
    if not any(n.type == 'VERTEX_COLOR' for n in nt.nodes):
        tex = next(n for n in nt.nodes if n.type == 'TEX_IMAGE'); bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
        vc = nt.nodes.new('ShaderNodeVertexColor'); vc.layer_name = 'Col'
        mix = nt.nodes.new('ShaderNodeMix'); mix.data_type = 'RGBA'; mix.blend_type = 'MULTIPLY'
        mix.inputs['Factor'].default_value = 1
        nt.links.new(tex.outputs['Color'], mix.inputs['A']); nt.links.new(vc.outputs['Color'], mix.inputs['B'])
        nt.links.new(mix.outputs['Result'], bsdf.inputs['Base Color'])
    return m


def make(name, body, build): return H.make(name, body, build, COL, mat())


def finish(ob, piece):
    ob['set'] = 'HeavyAssault'; ob['piece'] = piece; ob['slot'] = SLOT[piece]
    return ob


# ---------------------------------------------------------------------------------------------------------- shells
def _smooth_normals(body):
    acc = {}
    for v in body.data.vertices:
        k = tuple(round(c, 4) for c in v.co); acc[k] = acc.get(k, Vector()) + v.normal
    return [acc[tuple(round(c, 4) for c in v.co)].normalized() for v in body.data.vertices]


def dominant(body):
    names = {g.index: g.name for g in body.vertex_groups}
    return [names[max(v.groups, key=lambda g: g.weight).group] if v.groups else '' for v in body.data.vertices]


def shell(name, body, keep, cuts=(), off=.01, tile='suit', rim=.006, offf=None, fill=None, floor=None, tidy=False):
    """The body's own faces where keep(face_centre, dominant bones of its verts) holds, cut by planes
    (point, normal: the side the normal points to is kept), pushed out `off` (or offf(co)) along the smoothed
    skin normal. Weights are the body's own (bisected edges interpolate them), so the shell moves with the skin."""
    me = body.data; nrm = _smooth_normals(body); dom = dominant(body)
    bm = bmesh.new(); bm.from_mesh(me); dl = bm.verts.layers.deform.verify()
    bm.verts.ensure_lookup_table()
    nl = bm.verts.layers.float_vector.new('n')
    for v in bm.verts: v[nl] = nrm[v.index]
    main = _main_island(bm)        # the small separate body details (tucked away in game) get no cloth
    drop = [f for f in bm.faces if f.verts[0].index not in main or not _keep(keep, f, dom)]
    bmesh.ops.delete(bm, geom=drop, context='FACES')
    for co, no in cuts:
        geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
        bmesh.ops.bisect_plane(bm, geom=geom, plane_co=co, plane_no=no, clear_inner=True)
        for v in bm.verts:
            if v[nl].length < .5:        # new vertex on a cut: average its edge neighbours' normals
                ns = [e.other_vert(v)[nl] for e in v.link_edges if e.other_vert(v)[nl].length > .5]
                v[nl] = sum(ns, Vector()).normalized() if ns else Vector((0, 0, 1))
    if fill:                       # close holes the body leaves under its details (boundary loops near the middle)
        loops = _boundary_loops(bm)
        for lp in loops:
            c = sum((v.co for v in lp), Vector()) / len(lp)
            if fill(c, lp): bmesh.ops.holes_fill(bm, edges=list({e for v in lp for e in v.link_edges if e.is_boundary}), sides=0)
    if tidy:                       # plates: the outline relaxed along itself (no sawtooth from the skin's triangles)
        onplane = lambda v: any(abs((v.co - Vector(co)).dot(Vector(no))) < 1e-4 for co, no in cuts)
        bnd = [v for v in bm.verts if v.is_boundary and not onplane(v)]      # plane cuts are straight already
        for k in range(4):                                                  # Taubin: relax then re-inflate, no shrink
            f = .5 if k % 2 == 0 else -.53; new = {}
            for v in bnd:
                ns = [e.other_vert(v).co for e in v.link_edges if e.is_boundary]
                if len(ns) == 2: new[v] = v.co + ((ns[0] + ns[1]) * .5 - v.co) * f
            for v, co in new.items(): v.co = co
    for v in bm.verts:
        if v[nl].length < .5: v[nl] = Vector((0, -1, 0))
        v.co = v.co + v[nl].normalized() * (offf(v.co) if offf else off)
        if floor is not None: v.co.z = max(v.co.z, floor)
    bm.verts.layers.float_vector.remove(nl)
    nob = bpy.data.meshes.new(name); bm.to_mesh(nob); bm.free()
    old = bpy.data.objects.get(name)
    if old: bpy.data.objects.remove(old)
    ob = bpy.data.objects.new(name, nob); ob.parent = body.parent
    col = bpy.data.collections.get(COL) or bpy.data.collections.new(COL)
    if col.name not in bpy.context.scene.collection.children: bpy.context.scene.collection.children.link(col)
    col.objects.link(ob)
    for g in body.vertex_groups: ob.vertex_groups.new(name=g.name)
    nob.materials.clear(); nob.materials.append(mat())
    for p in nob.polygons: p.use_smooth = False
    if rim:
        bm = bmesh.new(); bm.from_mesh(nob); H.rim(bm, body, rim); bm.to_mesh(nob); bm.free()
    uv_tiled(ob, TILE[tile])
    mod = ob.modifiers.new('Armature', 'ARMATURE'); mod.object = body.parent
    return ob


def uv_tiled(ob, tile, period=6, ppm=H.PX_PER_M):
    """Per-face dominant-axis projection at 64 px/m, each face shifted by whole pattern periods into the tile:
    a texture that repeats every `period` px (the quilting) runs on unbroken over a garment of any size."""
    me = ob.data
    if not me.uv_layers: me.uv_layers.new(name='UVMap')
    data = me.uv_layers.active.data; col, row = tile
    for p in me.polygons:
        ax = max(range(3), key=lambda i: abs(p.normal[i])); ui, vi = [(1, 2), (0, 2), (0, 1)][ax]
        cs = [me.vertices[me.loops[l].vertex_index].co for l in p.loop_indices]
        us = [c[ui] * ppm for c in cs]; vs = [c[vi] * ppm for c in cs]
        du = period * math.floor(min(us) / period); dv = period * math.floor(min(vs) / period)
        ext = max(max(us) - du, max(vs) - dv, 1e-4); k = min(1, 62 / ext)
        for l, u, v in zip(p.loop_indices, us, vs):
            data[l].uv = ((col * 64 + 1 + (u - du) * k) / 128, 1 - (row * 64 + 63 - (v - dv) * k) / 128)


def shade(ob, body, side=.55, back=.42):
    """Baked PS1 shading in the vertex colours the game's clothing shader multiplies in: faces turned edge-on to
    the body (plate edges) are dark, faces toward it darker."""
    me = ob.data
    ca = me.color_attributes.get('Col') or me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER')
    dark = me.attributes.get('dark')
    for p in me.polygons:
        sk = H.bvh(body).find_nearest(p.center)[0]; out = p.center - sk
        d = p.normal.dot(out.normalized()) if out.length > 1e-5 else 1
        f = 1 if d > .5 else side if d > -.3 else back
        if dark and dark.data[p.index].value: f *= {1: .42, 2: .15, 3: .5}[dark.data[p.index].value]   # seam, black, dark steel
        for l in p.loop_indices: ca.data[l].color = (f, f, f, 1)
    me.color_attributes.active_color = ca
    return ob


def darken(ob, level=1):
    """Marks every face for the dark leather shade (1) or near black (2); shade() reads it after the join."""
    a = ob.data.attributes.get('dark') or ob.data.attributes.new('dark', 'INT', 'FACE')
    for d in a.data: d.value = level
    return ob


def _keep(keep, f, dom):
    try: return keep(f.calc_center_median(), [dom[v.index] for v in f.verts], f.index)
    except TypeError: return keep(f.calc_center_median(), [dom[v.index] for v in f.verts])


def _boundary_loops(bm):
    bv = {v for e in bm.edges if e.is_boundary for v in e.verts}; out = []
    while bv:
        v = bv.pop(); lp = [v]; st = [v]
        while st:
            x = st.pop()
            for e in x.link_edges:
                if not e.is_boundary: continue
                o = e.other_vert(x)
                if o in bv: bv.discard(o); lp.append(o); st.append(o)
        out.append(lp)
    return out


def _main_island(bm):
    bm.verts.ensure_lookup_table(); best = set(); seen = set()
    for v in bm.verts:
        if v.index in seen: continue
        comp = {v.index}; st = [v]; seen.add(v.index)
        while st:
            x = st.pop()
            for e in x.link_edges:
                o = e.other_vert(x)
                if o.index not in seen: seen.add(o.index); comp.add(o.index); st.append(o)
        if len(comp) > len(best): best = comp
    return best


def side_of(bone): return bone.split('.')[-1] if '.' in bone else ''


def _axis_cut(body, a_bone, b_bone, t, keep_toward_a=True):
    """A plane across the limb a->b at fraction t, keeping the a side (or the b side)."""
    a = H.J(body, a_bone); b = H.J(body, b_bone); ax = (b - a).normalized(); p = a + (b - a) * t
    return (p, -ax if keep_toward_a else ax)



LAYERS = r'D:\Vibecoded\OldGame\Assets\Resources\Characters\Layers'
_hair = {}


def hair_faces(body):
    """Indices of the faces that draw long hair, found as the game finds them (ClothingArt.Hair): the face's UV
    centre in the first face map points at a palette entry that changes with the hair colour."""
    if not body.name.startswith('Female'): return set()
    if body.name in _hair: return _hair[body.name]
    import numpy as np, os
    def load(name):
        im = bpy.data.images.load(os.path.join(LAYERS, name), check_existing=True)
        a = np.array(im.pixels[:]).reshape(im.size[1], im.size[0], 4); return np.round(a * 255).astype(int), im.size
    idx, (w, h) = load('F_face1_index.png'); pal, (pw, ph) = load('F_palette.png'); rows = ph // 20
    me = body.data; uv = me.uv_layers.active.data; out = set()
    for p in me.polygons:
        c = sum((uv[l].uv for l in p.loop_indices), Vector((0, 0))) / p.loop_total
        e = idx[min(max(int(c.y * h), 0), h - 1), min(max(int(c.x * w), 0), w - 1)]
        at = lambda k: tuple(pal[ph - 1 - e[1] - k * rows, e[0], :3]) if 0 <= ph - 1 - e[1] - k * rows < ph else None
        if at(0) != at(5): out.add(p.index)
    names = {g.index: g.name for g in body.vertex_groups}     # the same palette entry also tints the fingers
    limb = lambda v: sum(g.weight for g in v.groups if names[g.group].startswith(('Fingers', 'Thumb', 'Hand', 'LowerArm', 'UpperArm'))) > .5
    out = {f for f in out if not any(limb(me.vertices[i]) for i in me.polygons[f].vertices)}
    _hair[body.name] = out
    return out


def hair_tree(body):
    from mathutils.bvhtree import BVHTree
    fs = hair_faces(body)
    if not fs: return None
    vs = [v.co.copy() for v in body.data.vertices]
    return BVHTree.FromPolygons(vs, [tuple(body.data.polygons[i].vertices) for i in fs])


def over_hair(grid, body, k, gap=.008):
    """Grid points pushed out (along the ray from the torso axis) to lie `gap` outside every long-hair vertex in
    their patch (half a column either side, 4 cm up and down), so the flat faces between them clear it too."""
    fs = hair_faces(body)
    if not fs: return grid
    hv = {i for f in fs for i in body.data.polygons[f].vertices}
    hp = [(math.atan2(q.x, -(q.y - k['cy'])), q.z, math.hypot(q.x, q.y - k['cy'])) for q in (body.data.vertices[i].co for i in hv)]
    out = []
    for row in grid:
        r_ = []; C = len(row)
        for i, p in enumerate(row):
            c = Vector((0, k['cy'], p.z)); d = p - c; L = d.length; d.normalize()
            a = math.atan2(p.x, -(p.y - k['cy']))
            wa = abs(math.atan2(row[min(i + 1, C - 1)].x, -(row[min(i + 1, C - 1)].y - k['cy'])) -
                     math.atan2(row[max(i - 1, 0)].x, -(row[max(i - 1, 0)].y - k['cy'])))
            wa = (wa + 2 * math.pi) % (2 * math.pi); wa = min(wa, 2 * math.pi - wa) * .5 + .05
            far = [rh * math.cos(da) for ah, zh, rh in hp
                   if abs(da := (ah - a + math.pi) % (2 * math.pi) - math.pi) < wa and abs(zh - p.z) < .04]
            r_.append(c + d * max(L, max(far) + gap) if far else p)
        out.append(r_)
    for _ in range(2):                    # a plate bends smoothly over the hair, never dents round it
        for r_ in out:
            for i in range(1, len(r_) - 1):
                c = Vector((0, k['cy'], r_[i].z)); m = ((r_[i - 1] - c).length + (r_[i + 1] - c).length) / 2
                if (r_[i] - c).length < m: r_[i] = c + (r_[i] - c).normalized() * m
    return out



# --------------------------------------------------------------------------------------------------- shell geometry
KEYS = ('u+', 'u-', 'v+', 'v-', 'pp', 'mp', 'mm', 'pm')      # four sides, then the corners +u+v, -u+v, -u-v, +u-v
SIGN = {'u+': (1, 0), 'u-': (-1, 0), 'v+': (0, 1), 'v-': (0, -1), 'pp': (1, 1), 'mp': (-1, 1), 'mm': (-1, -1), 'pm': (1, -1)}


def frame(a, b, front=(0, -1, 0), side=1):
    """An axis a->b with a cross-section plane: v toward `front`, u across it (mirrored for side=-1, so .L and .R
    pieces come out as mirror images)."""
    a, b = Vector(a), Vector(b); ax = (b - a).normalized()
    f = Vector(front); f = (f - ax * f.dot(ax)).normalized()
    return a, b, ax.cross(f) * side, f


def at(F, t, u, v):
    a, b, s, f = F; return a.lerp(b, t) + s * u + f * v


def fit(body, F, pick, stations=(0, 1), pad=.02):
    """How far the picked body vertices reach from the axis, sideways (u, v) and across each corner, as piecewise
    linear functions of t (fraction along a->b) between `stations`. Every picked vertex up to `pad` beyond either
    end lies inside. pick(co, dominant bone). Returns ext(t) -> {key: metres}."""
    a, b, s, f = F; L = (b - a).length; ax = (b - a) / L; dom = dominant(body); pts = []
    for v in body.data.vertices:
        if not pick(v.co, dom[v.index]): continue
        d = v.co - a; t = d.dot(ax) / L
        if -pad / L <= t <= 1 + pad / L:
            u, w = d.dot(s), d.dot(f)
            pts.append((min(max(t, 0), 1), {k: u * su + w * sv for k, (su, sv) in SIGN.items()}))
    assert pts, 'nothing picked'
    st = list(stations); n = len(st)

    def seg(t):
        i = next((i for i in range(n - 1) if t <= st[i + 1]), n - 2)
        return i, (t - st[i]) / (st[i + 1] - st[i])
    E = [{k: None for k in KEYS} for _ in st]
    for t, x in pts:
        i = min(range(n), key=lambda j: abs(st[j] - t))
        for k in KEYS: E[i][k] = x[k] if E[i][k] is None else max(E[i][k], x[k])
    for k in KEYS:                                  # a station with no vertex near it takes its nearest neighbour's
        got = [(j, e[k]) for j, e in enumerate(E) if e[k] is not None]
        for i in range(n):
            if E[i][k] is None: E[i][k] = min(got, key=lambda g: abs(g[0] - i))[1]
    for t, x in pts:                                # raise both ends of a span until it covers every vertex in it
        i, l = seg(t)
        for k in KEYS:
            need = x[k] - (E[i][k] * (1 - l) + E[i + 1][k] * l)
            if need > 0: E[i][k] += need; E[i + 1][k] += need

    def ext(t):
        i, l = seg(min(max(t, 0), 1)); return {k: E[i][k] * (1 - l) + E[i + 1][k] * l for k in KEYS}
    return ext


def emax(*es): return {k: max(e[k] for e in es) for k in KEYS}


def section(e, gap, grow=0., ch=.3, arc=None, inserts=(), vmin=None, keel=None):
    """The (u, v) outline of a chamfered rectangle `gap[side]` (+ grow) clear of the extents `e`; each corner is cut
    at `ch` of its shorter side, but never into the skin's own corner. Counter-clockwise from the +u side, front
    edge (+v) third. inserts: extra u positions on the front edge (a window's sides). arc=v0: only the part above
    v0 (an open half shell). vmin: a flat floor at this v. keel: an extra front-centre point pushed this far forward
    (a ridge; rings lofted together must all have one or none)."""
    g = lambda k: gap.get(k, gap.get('all', .01)) + grow
    U, Um, V, Vm = (e[k] + g(k) for k in ('u+', 'u-', 'v+', 'v-'))
    if vmin is not None: Vm = -vmin
    c = lambda k, A, B: max(0., min(ch * min(A, B), A + B - e[k] - g(k) * 1.41))
    c1, c2, c3, c4 = c('pp', U, V), c('mp', Um, V), c('mm', Um, Vm), c('pm', U, Vm)
    mid = [(x, V) for x in inserts] + ([(0., V + keel)] if keel is not None else [])
    top = [(U, V - c1), (U - c1, V)] + sorted(mid, key=lambda p: -p[0]) + [(-Um + c2, V), (-Um, V - c2)]
    if arc is not None: return [(U, arc)] + top + [(-Um, arc)]
    return [(U, -Vm + c4)] + top + [(-Um, -Vm + c3), (-Um + c3, -Vm), (U - c4, -Vm)]


def profile(L, lip=.007, lw=.025, seams=(), sd=.005, sw=.014, ends=(True, True), red_ends=(False, False)):
    """Stations (t, grow, dark, red) along a shell of length L: a raised reinforced band `lw` wide at each open end,
    a recessed dark seam `sw` wide at each t in `seams`."""
    a, w = lw / L, sw / L / 2
    if not lip: ends = (False, False)                    # a plain edge: no raised band
    p = [(0, lip, 0, red_ends[0]), (a, lip, 0, 0), (a, 0, 0, 0)] if ends[0] else [(0, 0, 0, 0)]
    for t in seams: p += [(t - w, 0, 1, 0), (t - w, -sd, 1, 0), (t + w, -sd, 1, 0), (t + w, 0, 0, 0)]
    p += [(1 - a, 0, 0, red_ends[1]), (1 - a, lip, 0, red_ends[1]), (1, lip, 0, 0)] if ends[1] else [(1, 0, 0, 0)]
    return p


def loft(bm, F, rings, closed=True, cap=(False, False), hole=None, trim=None):
    """rings: [(t, outline, dark, red)]: quads between consecutive outlines; the band after ring i takes its dark
    level (shade) and red flag (atlas tile). hole=(i, columns): no faces there between rings i and i+1.
    trim(t, u, v) -> metres: moves each point along the axis (a bevelled end, cut back behind a joint)."""
    dl = bm.faces.layers.int.get('dark') or bm.faces.layers.int.new('dark')
    rl = bm.faces.layers.int.get('red') or bm.faces.layers.int.new('red')
    L = (F[1] - F[0]).length; tt = (lambda t, u, v: t + trim(t, u, v) / L) if trim else (lambda t, u, v: t)
    vr = [[bm.verts.new(at(F, tt(t, u, v), u, v)) for u, v in pts] for t, pts, _, _ in rings]; m = len(vr[0])
    for i in range(len(vr) - 1):
        for j in range(m if closed else m - 1):
            if hole and i == hole[0] and j in hole[1]: continue
            k = (j + 1) % m; f = bm.faces.new((vr[i][j], vr[i][k], vr[i + 1][k], vr[i + 1][j]))
            f[dl] = rings[i][2]; f[rl] = int(rings[i][3])
    for end, row in zip(cap, (vr[0], vr[-1])):
        if end: bm.faces.new(row)
    return vr


def bevel(back=0., front=0., at_end=True, reach=.45, sides=.5, most=.06):
    """trim() for a shell end at a hinge: the back (v < 0) and/or front (v > 0) of that end cut back by `back` /
    `front` metres per metre off the axis (1 = 45 degrees), the sides by `sides` of that, fading out over `reach`
    of the shell's length; never more than `most` metres."""
    def trim(t, u, v):
        w = min(max(((t - 1 + reach) if at_end else (reach - t)) / reach, 0), 1)
        cut = min(max(-v + sides * abs(u), 0) * back + max(v + sides * abs(u), 0) * front, most)
        return -cut * w if at_end else cut * w
    return trim


def both(*trims): return lambda t, u, v: sum(f(t, u, v) for f in trims)


def shellpart(bm, body, F, ext, gap, prof, ch=.3, arc=None, cap=(False, False), rim=.008, vmin=None, trim=None):
    """One armour shell: the profile's rings lofted round the fitted extents; open ends turned in `rim` toward the
    skin so the plate shows its thickness. Returns (rings, outline(t, grow))."""
    sec = lambda t, g=0.: section(ext(t), gap, g, ch, arc, vmin=vmin)
    vr = loft(bm, F, [(t, sec(t, g), d, r) for t, g, d, r in prof], closed=arc is None, cap=cap, trim=trim)
    if rim: turn_in(bm, body, rim, F=F)
    return vr, sec


def turn_in(bm, body, depth, floor=.012, F=None):
    """Every open edge turned in by `depth` (the plate's thickness), toward the shell's axis F (or, without one,
    the nearest skin), but never nearer the skin than `floor`, so it stays clear of the undersuit under it."""
    edges = [e for e in bm.edges if e.is_boundary]
    if not edges: return
    ret = bmesh.ops.extrude_edge_only(bm, edges=edges)
    for v in (g for g in ret['geom'] if isinstance(g, bmesh.types.BMVert)):
        near, _, _, L = H.bvh(body).find_nearest(v.co)
        if L <= floor: continue
        if F:
            a, ax = F[0], (F[1] - F[0]).normalized(); d = (a + ax * (v.co - a).dot(ax)) - v.co
            v.co += d.normalized() * min(depth, L - floor, d.length)
        else: v.co = near + (v.co - near) / L * max(L - depth, floor)


def near_axis(F, r, pick):
    """`pick`, limited to vertices within r of the axis (drops the armpit and back skin a limb's bone also moves)."""
    a, b = F[0], F[1]; ax = (b - a).normalized()
    return lambda c, d: pick(c, d) and ((c - a) - ax * (c - a).dot(ax)).length < r


def on(F, outline, t, j, x=.5, lift=0.):
    """A point on edge j of an outline at t (fraction x along it), with the edge's outward normal."""
    (u0, v0), (u1, v1) = outline[j], outline[(j + 1) % len(outline)]
    a, b, s, f = F; n = (s * (v1 - v0) - f * (u1 - u0)).normalized()
    return at(F, t, u0 + (u1 - u0) * x, v0 + (v1 - v0) * x) + n * lift, n


def block(bm, p, n, a, w, h, t):
    """A flat block on a face: centre p, normal n, long side along a, w x h, standing t proud."""
    n = n.normalized(); a = (a - n * a.dot(n)).normalized(); b = n.cross(a)
    vs = [bm.verts.new(p + a * x * w / 2 + b * y * h / 2 + n * z) for z in (-.002, t) for x, y in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    for i in range(4): bm.faces.new((vs[i], vs[(i + 1) % 4], vs[4 + (i + 1) % 4], vs[4 + i]))
    bm.faces.new(vs[4:]); bm.faces.new(vs[3::-1])


def bolt(bm, p, n, r=.0055, h=.0012):
    """A recessed fastening: a dark hex socket barely proud of the plate (reads as set in at PS1 scale)."""
    n = n.normalized(); a = n.orthogonal().normalized(); b = n.cross(a)
    dl = bm.faces.layers.int.get('dark') or bm.faces.layers.int.new('dark')
    rings = [[bm.verts.new(p + (a * math.cos(i * math.pi / 3) + b * math.sin(i * math.pi / 3)) * r + n * z) for i in range(6)] for z in (-.002, h)]
    for i in range(6): bm.faces.new((rings[0][i], rings[0][(i + 1) % 6], rings[1][(i + 1) % 6], rings[1][i]))[dl] = 1
    bm.faces.new(rings[1])[dl] = 1; bm.faces.new(rings[0][::-1])


def tint(bm, F, side, level=3, thr=.7, faces=None):
    """Dark-steel panels: this part's plain faces that face the frame's u side `side` (+1 / -1; 0 = both)."""
    dl = bm.faces.layers.int.get('dark') or bm.faces.layers.int.new('dark'); a, ax, su = F[0], (F[1] - F[0]).normalized(), F[2]
    for f in (faces if faces is not None else bm.faces):
        if f[dl]: continue
        f.normal_update(); c = f.calc_center_median(); rel = c - a - ax * (c - a).dot(ax)
        if abs(f.normal.dot(su)) > thr and (side == 0 or rel.dot(su) * side > 0): f[dl] = level


def front_tint(bm, F, faces, level=3, thr=.55):
    """Dark-steel: the plain faces among `faces` that face the frame's front (v+)."""
    dl = bm.faces.layers.int['dark']; a, ax, fv = F[0], (F[1] - F[0]).normalized(), F[3]
    for f in faces:
        if f[dl]: continue
        f.normal_update(); c = f.calc_center_median(); rel = c - a - ax * (c - a).dot(ax)
        if abs(f.normal.dot(fv)) > thr and rel.dot(fv) > 0: f[dl] = level


def side_edge(outline, sign):
    """Index of the outline edge facing u side `sign` most squarely."""
    m = len(outline)
    def nu(j):
        (u0, v0), (u1, v1) = outline[j], outline[(j + 1) % m]; return (v1 - v0) / (math.hypot(u1 - u0, v1 - v0) or 1)
    return max(range(m), key=lambda j: nu(j) * sign)


def pin(ob, body, weights):
    """Rigid: every vertex on the same fixed bone blend."""
    for g in list(ob.vertex_groups): ob.vertex_groups.remove(g)
    idx = [v.index for v in ob.data.vertices]
    for name, x in weights.items(): ob.vertex_groups.new(name=name).add(idx, x, 'REPLACE')
    mod = ob.modifiers.get('Armature') or ob.modifiers.new('Armature', 'ARMATURE'); mod.object = body.parent
    return ob


def tiles(ob, tile='steel'):
    """Atlas tiles: faces flagged red take the red tile, the rest `tile`."""
    me = ob.data; red = me.attributes.get('red')
    rs = {p.index for p in me.polygons if red and red.data[p.index].value}
    H.uv(ob, TILE[tile], faces=[p.index for p in me.polygons if p.index not in rs])
    if rs: H.uv(ob, TILE['red'], faces=sorted(rs))
    return ob


def part(name, body, build, weights, tile='steel'):
    return pin(tiles(make(name, body, build), tile), body, weights)


def orient(ob, body):
    """Every loose part's faces turned away from the skin (make() orients open shells either way)."""
    bm = bmesh.new(); bm.from_mesh(ob.data); t = H.bvh(body); seen = set()
    for f0 in bm.faces:
        if f0 in seen: continue
        isl, st = [], [f0]; seen.add(f0)
        while st:
            f = st.pop(); isl.append(f)
            for e in f.edges:
                for g in e.link_faces:
                    if g not in seen: seen.add(g); st.append(g)
        score = 0.
        for f in isl:
            c = f.calc_center_median(); d = c - t.find_nearest(c)[0]; score += f.normal.dot(d) * f.calc_area()
        if score < 0: bmesh.ops.reverse_faces(bm, faces=isl)
    bm.to_mesh(ob.data); bm.free(); return ob


def piece(body, name, parts):
    ob = H.join(body.name + '_HA' + name, parts); orient(ob, body)
    if ob.data.attributes.get('red'): ob.data.attributes.remove(ob.data.attributes['red'])
    return finish(shade(ob, body), name)


def bones(*names): return lambda co, d: d.startswith(names)


def suit(name, body, keep_bones, cuts, off, offf=None):
    """Matte black gridded undersuit cut from the body's own faces (keeps the body's weights)."""
    return shell(name, body, lambda c, doms, f=None: all(d.startswith(keep_bones) for d in doms), cuts, off=off, tile='suit', offf=offf)


def hair_push(body, base, gap=.012):
    """offf for a layer over the upper back: `base` (base(co) if callable) plus one smooth swell over the back,
    as deep as the thickest long hair needs to stay `gap` under it, full from the hair's lowest point up and
    across the back (within .9 rad of straight back), fading to nothing 15 cm lower, by 1.6 rad round the side and by 17 cm out (clear of the shoulders)."""
    fs = hair_faces(body); k = _key(body); cy = k['cy']
    b = base if callable(base) else (lambda co: base)
    if not fs: return b
    hv = {i for f in fs for i in body.data.polygons[f].vertices}
    pol = lambda q: (abs((math.atan2(q.x, -(q.y - cy)) + 2 * math.pi) % (2 * math.pi) - math.pi), q.z, math.hypot(q.x, q.y - cy))  # angle from straight back
    hp = [pol(body.data.vertices[i].co) for i in hv]
    sk = [pol(v.co) for v in body.data.vertices if v.index not in hv]
    deep = 0.
    for ah, zh, rh in hp:
        if ah > .9: continue
        near = [r for a, z, r in sk if abs(a - ah) < .3 and abs(z - zh) < .05]
        if near: deep = max(deep, rh + gap - max(near) - b(Vector((0, cy + max(near), zh))))
    z0 = min(zh for ah, zh, rh in hp if ah <= .9)

    def f(co):
        a, z, _ = pol(co)
        return b(co) + deep * min(1., max(0., (1.6 - a) / .7)) * min(1., max(0., (z - (z0 - .15)) / .15)) * min(1., max(0., (.17 - abs(co.x)) / .06))
    return f


# ----------------------------------------------------------------------------------------------------------- helmet
def neck_frame(body):
    """The neck guard's axis and widest outline (base extents and gap): the chestplate's collar is sized from it."""
    k = _key(body); s = k['h']; zb = H.J(body, 'Head').z - .03 * s
    Fn = frame((0, H.J(body, 'Neck').y, k['neck'] + .01 * s), (0, H.J(body, 'Head').y, zb + .035 * s))
    rn = fit(body, Fn, lambda c, d: d == 'Neck', stations=(0, 1), pad=.0)
    return Fn, emax(rn(0), rn(1)), .012 * s + .022 * s


def helmet(body):
    """An industrial protective helm: a domed gunmetal shell over the skull with a slight flare at the nape; a
    dark-steel face frame -- a prow-shaped jaw guard below and an overhanging brow above -- standing forward of a
    wide visor slot that is set deep into it (dark); a stepped three-band neck guard on the neck bone that tucks up
    inside the helm and down inside the chestplate's collar."""
    k = _key(body); s = k['h']; J = lambda n, t=False: H.J(body, n, t); dom = dominant(body)
    head = [v.co for v, d in zip(body.data.vertices, dom) if d == 'Head']
    top = max(p.z for p in head); nose = min(head, key=lambda p: p.y); eye = nose.z + .028 * s
    hy = (min(p.y for p in head) + max(p.y for p in head)) / 2
    zb = J('Head').z - .03 * s; zt = top + .008 * s; L = zt - zb; T = lambda z: (z - zb) / L
    F = frame((0, hy, zb), (0, hy, zt))
    raw = fit(body, F, lambda c, d: d == 'Head', stations=(0, .35, .7, 1))
    gap = {'all': .015 * s, 'v+': .024 * s}
    v0, v1 = T(eye - .024 * s), T(eye + .026 * s); b1 = v1 + .032 * s / L     # visor slot; brow band above it
    face = .26                                                          # squarer chamfer round the face
    o = section(raw(.5 * (v0 + v1)), gap, 0, face)
    vw = .86 * min(o[2][0], -o[3][0])                                   # the visor spans most of the flat front
    # rings: (t, grow, forward push of the front, keel, chamfer, extra flare at the back, dark)
    R = [(0, .004 * s, .006 * s, .006 * s, face, .012 * s, 0),            # jaw guard: angled back under the chin,
         (.55 * v0, .004 * s, .014 * s, .012 * s, face, .008 * s, 0),          # a forward prow at the mouth
         (v0, .002 * s, .012 * s, .009 * s, face, .004 * s, 0),
         (v0, .002 * s, 0, 0, face, .004 * s, 0),                          # its top shelf, the visor's sill
         (v1, 0, 0, 0, face, 0, 0),
         (v1, .003 * s, .017 * s, .008 * s, face, 0, 0),                     # the brow's underside overhangs the slot
         (b1, .003 * s, .014 * s, .006 * s, face, 0, 0),
         (b1 + .03 * s / L, 0, .004 * s, .003 * s, .36, 0, 0),              # a step back up onto the dome
         (.78, 0, 0, 0, .42, 0, 0),
         (.9, -.004 * s, -.002 * s, 0, .5, 0, 0),                          # the crown rounds over
         (1., -.014 * s, -.006 * s, 0, .58, 0, 0)]

    def ring(t, g, fw, kl, ch, fl):
        gg = dict(gap); gg['v+'] = gap['v+'] + fw; gg['v-'] = gap.get('v-', gap['all']) + fl
        return section(raw(t), gg, g, ch, inserts=(vw, -vw), keel=kl)
    hole = 3                                                            # rings 3..4: the visor slot
    jaw = range(0, 3); brow = range(4, 7)

    def shell_(bm):
        rings = [(t, ring(t, g, fw, kl, ch, fl), d, 0) for t, g, fw, kl, ch, fl, d in R]
        n0 = len(bm.faces)
        vr = loft(bm, F, rings, cap=(False, True), hole=(hole, (3, 4)))
        fs = list(bm.faces)[n0:]; m = len(vr[0]); dl = bm.faces.layers.int['dark']
        per = lambda rows: [f for f in fs if any(v in {x for r in rows for x in vr[r]} for v in f.verts)
                            and all(v in {x for r in list(rows) + [rows[-1] + 1] for x in vr[r]} for v in f.verts)]
        front_tint(bm, F, per(jaw) + per(brow), thr=.25)               # the face frame in dark steel
        for f in per(jaw) + per(brow):                                    # ... and its shelf / underside
            if not f[dl]: f.normal_update(); f[dl] = 3 if abs(f.normal.dot(F[1] - F[0]) / L) > .6 else f[dl]
        fr = [vr[hole][3], vr[hole][4], vr[hole][5], vr[hole + 1][5], vr[hole + 1][4], vr[hole + 1][3]]
        bv = [bm.verts.new(p.co - F[3] * .02 * s) for p in fr]           # the slot, set 2 cm back (deeper under the frame)
        for i in range(6):
            bm.faces.new((fr[i], fr[(i + 1) % 6], bv[(i + 1) % 6], bv[i]))[dl] = 2
        bm.faces.new(bv[::-1])[dl] = 2
        turn_in(bm, body, .01, floor=.034 * s)
        for t in (T(eye - .052 * s), T(eye + .05 * s)):                 # fastenings each side: jaw hinge and brow
            o = ring(t, 0, 0, 0, face, 0)
            for sg in (1, -1):
                p, n = on(F, o, t, side_edge(o, sg), .35); bolt(bm, p, n)
    helm = part('tmp_helm', body, shell_, {'Head': 1})

    def ears(bm):                                                       # dark-steel ear guards, one fastening each
        t = T(eye - .012 * s); o = ring(t, 0, 0, 0, face, 0)
        for sg in (1, -1):
            p, n = on(F, o, t, side_edge(o, sg), .55)
            a = n.orthogonal().normalized(); b = n.cross(a)
            rs = [[bm.verts.new(p + (a * math.cos((i + .5) * math.pi / 4) + b * math.sin((i + .5) * math.pi / 4)) * r + n * z)
                   for i in range(8)] for r, z in ((.034 * s, -.003), (.034 * s, .006 * s), (.026 * s, .011 * s))]
            for k in range(2):
                for i in range(8): bm.faces.new((rs[k][i], rs[k][(i + 1) % 8], rs[k + 1][(i + 1) % 8], rs[k + 1][i]))
            bm.faces.new(rs[2]); bm.faces.new(rs[0][::-1])
            tint(bm, F, 0, thr=-1)
            bolt(bm, p + n * .011 * s, n)
    ear = part('tmp_hear', body, ears, {'Head': 1})

    Fn, ne, _ = neck_frame(body); ng = {'all': .012 * s}
    rn = fit(body, Fn, lambda c, d: d == 'Neck', stations=(0, 1), pad=.0)   # neck guard: three telescoping bands, widest at the base
    bands = [(0, .022), (.34, .022), (.34, .014), (.67, .014), (.67, .007), (1, .007)]

    def neck(bm):
        loft(bm, Fn, [(t, section(rn(t), ng, g * s, .3), 1 if i in (1, 3) else 3, 0) for i, (t, g) in enumerate(bands)])
        turn_in(bm, body, .006)
    guard = part('tmp_neckguard', body, neck, {'Neck': 1})
    return piece(body, 'Helmet', [helm, ear, guard])


# ---------------------------------------------------------------------------------------------- anatomical plates
def region(body, bones_, extra=None, need=None):
    """shell() keep: faces whose every vertex is dominated by one of `bones_` (exact names), with at least one on
    a `need` bone if given (a limb's faces reach to the next joint's ring: the cut planes trim them), and that
    pass extra(centre, bind normal)."""
    P = body.data.polygons; B = set(bones_); N = set(need or bones_)
    return lambda c, doms, i=None: all(d in B for d in doms) and any(d in N for d in doms) and (extra is None or extra(c, P[i].normal))


def plane_dist(pl, c): return (Vector(c) - Vector(pl[0])).dot(Vector(pl[1]))


def skinplate(name, body, keep, cuts, off, weights, rim=.005, seams=(), panels=(), paint=(), dark=0, offf=None, seam_at=None):
    """A rigid plate cut from the body's own surface (so it follows the anatomy under it), outline and dents tidied,
    pushed `off` out along the smoothed skin normal, its open edges turned in `rim` to show the plate's thickness,
    and pinned rigid on `weights` (None keeps the body's weights). seams: (point, normal, half width) dark bands;
    panels: (point, normal) planes, the side the normal points to is dark steel; paint: boxes, each a list of
    (point, normal, half width) slabs, faces inside all of a box's slabs painted red. All cut on planes."""
    ob = shell(name, body, keep, cuts, off=off, tile='steel', rim=rim, tidy=True, offf=offf)
    me = ob.data; bm = bmesh.new(); bm.from_mesh(me)
    dl = bm.faces.layers.int.get('dark') or bm.faces.layers.int.new('dark')
    rl = bm.faces.layers.int.get('red') or bm.faces.layers.int.new('red')
    planes = [(Vector(sp) + Vector(sn) * w * sg, Vector(sn)) for sp, sn, w in list(seams) + [sl for box in paint for sl in box] for sg in (-1, 1)]
    planes += [(Vector(pp), Vector(pn)) for pp, pn in panels]
    for co, no in planes:
        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=co, plane_no=no)
    for f in bm.faces:
        c = f.calc_center_median(); f[dl] = dark
        if any(plane_dist(pl, c) > 0 for pl in panels): f[dl] = 3
        if any(abs(plane_dist((sp, sn), c)) < w for sp, sn, w in seams) and (seam_at is None or seam_at(c)): f[dl] = 1
        f[rl] = 1 if any(all(abs(plane_dist((sp, sn), c)) < w for sp, sn, w in box) for box in paint) else 0
    bm.to_mesh(me); bm.free()
    tiles(ob, 'steel')
    return pin(ob, body, weights) if weights else ob


def outer(body, a, b, sd, d=.03):
    """A plane along limb a->b, `d` out from its axis on the outside (+x for .L): its outer side is a dark strip."""
    A, B = H.J(body, a), H.J(body, b); ax = (B - A).normalized(); n = Vector((sd, 0, 0)); n = (n - ax * n.dot(ax)).normalized()
    return (A.lerp(B, .5) + n * d * _key(body)['h'], n)


def surface(ob, origin, direction):
    """Where a ray from `origin` first meets the plate (bind pose), with the outward normal."""
    from mathutils.bvhtree import BVHTree
    bm = bmesh.new(); bm.from_mesh(ob.data); t = BVHTree.FromBMesh(bm); bm.free()
    d = Vector(direction).normalized(); p, n, _, _ = t.ray_cast(Vector(origin), d)
    if p is None: return None, None
    return p, (n if n.dot(d) < 0 else -n)


def studs(name, body, ob, rays, weights, tile='steel', size=None):
    """Recessed fastenings (or, with size=(w, h), small marking blocks) where rays meet plate `ob`."""
    def build(bm):
        for o, d in rays:
            p, n = surface(ob, o, d)
            if p is None: continue
            if size: block(bm, p, n, Vector((1, 0, 0)), size[0], size[1], .002)
            else: bolt(bm, p, n)
    return part(name, body, build, weights, tile)


# ------------------------------------------------------------------------------------------------------- chestplate
def chestplate(body):
    """Torso plates cut from the body's own surface, so they follow the ribcage, pectorals, sides and back: a chest
    plate (Chest) from the lower ribs over the shoulders to the neck, kept clear of the armpits where the arms hang;
    an abdomen plate (Spine) that follows the waist's taper and slides up under it. Dark-steel side panels, a seam
    under the pectorals, a few recessed fastenings and one red marking, over the undersuit's jacket."""
    k = _key(body); s = k['h']; J = lambda n, t=False: H.J(body, n, t)
    zsh = k['arm'] + .03 * s; zc0 = J('Chest').z - .05 * s; zn = k['neck'] - .005 * s
    torso = ('Chest', 'Spine', 'Shoulder.L', 'Shoulder.R', 'Neck')
    zm = J('Chest').z + .15 * s; side = [((.13 * s, 0, 0), (1, 0, 0)), ((-.13 * s, 0, 0), (-1, 0, 0))]
    ridge = lambda co: .02 * s + (.014 * s * max(0., 1 - abs(co.x) / (.09 * s)) if co.y < J('Chest').y else 0.)   # sternum ridge
    chest = skinplate('tmp_chest', body, region(body, torso),
                      [((0, 0, zc0), UP), ((0, 0, zn), -UP), ((.19 * s, 0, 0), (-1, 0, 0)), ((-.19 * s, 0, 0), (1, 0, 0))],
                      .02 * s, {'Chest': 1}, rim=.004 * s, panels=side, offf=hair_push(body, ridge, .024 * s), seam_at=lambda c: c.y < J('Chest').y,
                      seams=[((0, 0, J('Chest').z + .075 * s), UP, .005 * s)])
    fixings = studs('tmp_cbolt', body, chest, [((sg * .1 * s, -1, zc0 + .025 * s), (0, 1, 0)) for sg in (1, -1)]
                    + [((sg, 0, J('Chest').z + .03 * s), (-sg, 0, 0)) for sg in (1, -1)], {'Chest': 1})
    abd = skinplate('tmp_abd', body, region(body, ('Spine', 'Chest', 'Hips')),
                    [((0, 0, k['waist'] - .015 * s), UP), ((0, 0, zc0 + .045 * s), -UP)], .017 * s, {'Spine': 1}, rim=.004 * s, panels=side, offf=hair_push(body, .017 * s, .02 * s),
                    seams=[((0, 0, .5 * (k['waist'] + zc0)), UP, .004 * s)])
    jacket = suit('tmp_jacket', body, ('Spine', 'Chest', 'Neck', 'Shoulder', 'UpperArm', 'Hips'),
                  [((0, 0, k['neck'] + .05 * s), Vector((0, 0, -1))), ((0, 0, k['waist'] - .03 * s), Vector((0, 0, 1)))], .012 * s,
                  offf=hair_push(body, .012 * s))
    sleeves = [suit('tmp_sleeve' + x, body, ('UpperArm' + x, 'LowerArm' + x), [_axis_cut(body, 'LowerArm' + x, 'Hand' + x, .9)], .012 * s)
               for x in ('.L', '.R')]
    return piece(body, 'Chestplate', [chest, fixings, abd, jacket] + sleeves)


# -------------------------------------------------------------------------------------------------------- pauldrons
def pauldrons(body):
    """Shoulder plates curved round each deltoid (cut from its own skin, a red band along the lower edge), upper-arm
    plates round the biceps and triceps, and a small dark-steel cop over each elbow."""
    k = _key(body); s = k['h']; J = lambda n, t=False: H.J(body, n, t); parts = []
    for x, sd in (('.L', 1), ('.R', -1)):
        ua, la, hd = J('UpperArm' + x), J('LowerArm' + x), J('Hand' + x)
        low = _axis_cut(body, 'UpperArm' + x, 'LowerArm' + x, .45)
        ax = (la - ua).normalized(); no = Vector((sd, 0, 0)); no = (no - ax * no.dot(ax)).normalized()
        delt = region(body, ('UpperArm' + x, 'Shoulder' + x), lambda c, n: n.z > -.55)   # not the armpit's underside
        parts.append(skinplate('tmp_paul' + x, body, delt, [low, ((sd * .135 * s, 0, 0), (sd, 0, 0))], .026 * s,
                               {'UpperArm' + x: .8, 'Shoulder' + x: .2}, rim=.006 * s))
        parts.append(skinplate('tmp_upper' + x, body, region(body, ('Shoulder' + x, 'UpperArm' + x, 'LowerArm' + x), need=('UpperArm' + x,)),
                               [_axis_cut(body, 'UpperArm' + x, 'LowerArm' + x, .38, False), _axis_cut(body, 'UpperArm' + x, 'LowerArm' + x, .84)],
                               .017 * s, {'UpperArm' + x: 1}, rim=.005 * s, panels=[outer(body, 'UpperArm' + x, 'LowerArm' + x, sd)]))

        Fe = frame(ua.lerp(la, .78), la.lerp(hd, .22), (0, 1, 0), sd)      # the elbow points back (+y)
        ee = fit(body, Fe, bones('UpperArm' + x, 'LowerArm' + x), stations=(0, 1))

        def cop(bm, Fe=Fe, ee=ee):
            shellpart(bm, body, Fe, lambda t: emax(ee(0), ee(1)), {'all': .018 * s, 'u+': -.008 * s, 'u-': -.008 * s},
                      [(0, 0, 0, 0), (.5, .006 * s, 0, 0), (1, 0, 0, 0)], .45, arc=.012 * s, rim=.005 * s)
            tint(bm, Fe, 0, thr=-1)
        parts.append(part('tmp_elbow' + x, body, cop, {'UpperArm' + x: .5, 'LowerArm' + x: .5}))
    return piece(body, 'Pauldrons', parts)


# -------------------------------------------------------------------------------------------------------- gauntlets
def gauntlets(body):
    """Vambraces cut from the forearm's own surface (tapering to the wrist, a dark-steel strip outside, one seam),
    and segmented gauntlets over a full undersuit glove: a back-of-hand plate (Hand), a knuckle guard across the
    finger roots (Hand/Fingers), a finger plate (Fingers) and a thumb plate (Thumb), each cut from the back of the
    hand's own surface with glove showing between them, so wrist, knuckles and thumb can bend. Palm left soft."""
    k = _key(body); s = k['h']; parts = []; rig = body.parent
    for x, sd in (('.L', 1), ('.R', -1)):
        cut = lambda t, toward_elbow, x=x: _axis_cut(body, 'LowerArm' + x, 'Hand' + x, t, toward_elbow)
        parts.append(skinplate('tmp_fore' + x, body, region(body, ('UpperArm' + x, 'LowerArm' + x, 'Hand' + x), need=('LowerArm' + x,)), [cut(.1, False), cut(.92, True)],
                               .016 * s, {'LowerArm' + x: .6, 'LowerArmTwist' + x: .4}, rim=.005 * s,
                               panels=[outer(body, 'LowerArm' + x, 'Hand' + x, sd)], seams=[(cut(.5, True)[0], cut(.5, True)[1], .004 * s)]))
        dz = rig.data.bones['Hand' + x].matrix_local.to_3x3().col[2].normalized()        # the back of the hand faces the bone's +z
        h0, f0, f1 = H.J(body, 'Hand' + x), H.J(body, 'Fingers' + x), H.J(body, 'Fingers' + x, True)
        t0, t1 = H.J(body, 'Thumb' + x), H.J(body, 'Thumb' + x, True)
        ha, fa, ta = (f0 - h0).normalized(), (f1 - f0).normalized(), (t1 - t0).normalized()
        band = lambda a, b, ax, ta_, tb: [(a.lerp(b, ta_), ax), (a.lerp(b, tb), -ax)]          # keep between two cuts across ax
        back = lambda c, n, dz=dz: n.dot(dz) > .2
        hand = ('LowerArm' + x, 'Hand' + x, 'Fingers' + x, 'Thumb' + x)
        segs = [('tmp_gback' + x, region(body, hand, back, need=('Hand' + x,)), band(h0, f0, ha, .22, .9), {'Hand' + x: 1}),
                ('tmp_gknk' + x, region(body, hand, back), band(f0, f1, fa, -.12, .32), {'Hand' + x: .4, 'Fingers' + x: .6}),
                ('tmp_gfing' + x, region(body, hand, back, need=('Fingers' + x,)), band(f0, f1, fa, .45, 1.1), {'Fingers' + x: 1}),
                ('tmp_gthumb' + x, region(body, hand, lambda c, n, dz=dz: n.dot(dz) > -.3, need=('Thumb' + x,)), band(t0, t1, ta, .3, 1.1), {'Thumb' + x: 1})]
        for nm, keep, cuts, w in segs:
            parts.append(skinplate(nm, body, keep, cuts, .013 * s, w, rim=.004 * s, dark=3 if nm.startswith('tmp_gknk') else 0))
    gloves = [suit('tmp_glove' + x, body, tuple(b + x for b in ('Hand', 'Fingers', 'Thumb', 'LowerArm', 'LowerArmTwist')),   # wrist, palm and fingers
                   [_axis_cut(body, 'LowerArm' + x, 'Hand' + x, .45, False)], .006 * s)
              for x in ('.L', '.R')]
    return piece(body, 'Gauntlets', parts + gloves)


# --------------------------------------------------------------------------------------------------------- leggings
def leggings(body):
    """A pelvis plate cut from the hips' own surface, under the abdomen plate; thigh plates curved over the front and
    outside of each thigh (the back and inside left to the undersuit, as on real leg armour); a small dark-steel
    cap over each knee; over the undersuit's trousers (waist to ankle)."""
    k = _key(body); s = k['h']; J = lambda n, t=False: H.J(body, n, t); parts = []
    parts.append(skinplate('tmp_belt', body, region(body, ('Hips', 'Spine'), need=('Hips',)), [((0, 0, k['hip'] - .035 * s), UP), ((0, 0, k['waist'] + .012 * s), -UP)],
                           .015 * s, {'Hips': 1}, rim=.004 * s, panels=[((.12 * s, 0, 0), (1, 0, 0)), ((-.12 * s, 0, 0), (-1, 0, 0))]))
    for x, sd in (('.L', 1), ('.R', -1)):
        ll = J('LowerLeg' + x)
        cut = lambda t, toward_hip, x=x: _axis_cut(body, 'UpperLeg' + x, 'LowerLeg' + x, t, toward_hip)
        tm = J('UpperLeg' + x).lerp(ll, .5)
        parts.append(skinplate('tmp_thigh' + x, body, region(body, ('Hips', 'UpperLeg' + x, 'LowerLeg' + x), need=('UpperLeg' + x,)),
                               [cut(.1, False), cut(.86, True), (tm + Vector((0, .015 * s, 0)), Vector((0, -1, 0))), (tm - Vector((sd * .035 * s, 0, 0)), Vector((sd, 0, 0)))],
                               .017 * s, {'UpperLeg' + x: 1}, rim=.006 * s, panels=[outer(body, 'UpperLeg' + x, 'LowerLeg' + x, sd, .04)],
                               seams=[(cut(.45, True)[0], cut(.45, True)[1], .004 * s)]))
        parts.append(skinplate('tmp_knee' + x, body, region(body, ('UpperLeg' + x, 'LowerLeg' + x)),   # the front of the knee, cut square
                               [((0, 0, ll.z - .075 * s), UP), ((0, 0, ll.z + .075 * s), -UP), (ll + Vector((0, .005 * s, 0)), Vector((0, -1, 0))),
                                (ll - Vector((.065 * s, 0, 0)), Vector((1, 0, 0))), (ll + Vector((.065 * s, 0, 0)), Vector((-1, 0, 0)))],
                               .022 * s, {'UpperLeg' + x: .5, 'LowerLeg' + x: .5}, rim=.005 * s, dark=3))
    trousers = suit('tmp_trousers', body, ('Spine', 'Hips', 'UpperLeg', 'LowerLeg'),
                    [((0, 0, k['waist'] + .01 * s), Vector((0, 0, -1))),
                     ((0, 0, J('LowerLeg.L').lerp(J('Foot.L'), .8).z), Vector((0, 0, 1)))], .012 * s)   # level cut inside the greave, clear of the boot
    return piece(body, 'Leggings', parts + [trousers])


# ------------------------------------------------------------------------------------------------------------ boots
def boots(body):
    """Heavy steel boots: a thick shin shaft from below the knee to a flared ankle cuff (LowerLeg), an angular
    foot box from heel to toe on the foot bone, and a broad dark sole slab."""
    k = _key(body); s = k['h']; J = lambda n, t=False: H.J(body, n, t); parts = []; dom = dominant(body)
    for x, sd in (('.L', 1), ('.R', -1)):
        ll, ft, to = J('LowerLeg' + x), J('Foot' + x), J('Toes' + x)
        cut = lambda t, toward_knee, x=x: _axis_cut(body, 'LowerLeg' + x, 'Foot' + x, t, toward_knee)
        parts.append(skinplate('tmp_shin' + x, body, region(body, ('UpperLeg' + x, 'LowerLeg' + x, 'Foot' + x), need=('LowerLeg' + x,)), [cut(.16, False), cut(.86, True)],   # a greave round the calf
                               .018 * s, {'LowerLeg' + x: 1}, rim=.006 * s, panels=[outer(body, 'LowerLeg' + x, 'Foot' + x, sd)],
                               seams=[(cut(.45, True)[0], cut(.45, True)[1], .004 * s)]))

        infoot = lambda c, d, x=x: d in ('Foot' + x, 'Toes' + x) or (d == 'LowerLeg' + x and c.z < .12 * s)
        foot = [v.co for v, d in zip(body.data.vertices, dom) if infoot(v.co, d)]
        zf = .05 * s; sole = .03 * s
        Ff = frame((ft.x, max(p.y for p in foot) + .02 * s, zf), (to.x, min(p.y for p in foot) - .022 * s, zf), UP, sd)
        ef = fit(body, Ff, infoot, stations=(0, .6, 1), pad=.01)
        gf = {'all': .025 * s, 'v+': .022 * s}
        out = lambda t, g=0., ef=ef, gf=gf: section(ef(t), gf, g, .3, vmin=sole - .004 - zf)

        def footbox(bm, Ff=Ff, out=out):
            loft(bm, Ff, [(0, out(0), 0, 0), (.08, out(.08), 0, 0), (.62, out(.62), 1, 0), (.62, out(.62, -.004), 1, 0),
                          (.66, out(.66, -.004), 0, 0), (.66, out(.66), 0, 0), (1, out(1, -.012 * s), 0, 0)], cap=(True, True))
            o = out(.3)
            for j in (0, 4):
                p, n = on(Ff, o, .3, j, .6); bolt(bm, p, n)
        parts.append(part('tmp_foot' + x, body, footbox, {'Foot' + x: 1}))

        def slab(bm, Ff=Ff, ef=ef, gf=gf):
            o = section(emax(ef(0), ef(.6), ef(1)), gf, .008 * s, .3)     # the widest footprint, a little proud
            ua, ub = max(u for u, _ in o), min(u for u, _ in o)
            rect = [(ua, -zf), (ua, sole - zf), (ub, sole - zf), (ub, -zf)]
            loft(bm, Ff, [(-.03, rect, 0, 0), (1.02, rect, 0, 0)], cap=(True, True))
        parts.append(part('tmp_sole' + x, body, slab, {'Foot' + x: 1}, 'dark'))
    socks = [suit('tmp_sock' + x, body, ('Foot' + x, 'LowerLeg' + x),  # undersuit over the heel and ankle, under the boot
                  [_axis_cut(body, 'LowerLeg' + x, 'Foot' + x, .8, False)], .012 * s) for x in ('.L', '.R')]
    return piece(body, 'Boots', parts + socks)


def build_all(body):
    return [f(body) for f in (helmet, chestplate, pauldrons, gauntlets, leggings, boots)]


# ---------------------------------------------------------------------------------------------------------- checks
def head_clearance(body, gap=.004):
    """Head vertices that a ray from the head axis reaches before the helmet (or that lie within `gap` of it):
    (co, azimuth deg, clearance or None for open slit)."""
    from mathutils.bvhtree import BVHTree
    hm = bpy.data.objects[body.name + '_HAHelmet']; bm = bmesh.new(); bm.from_mesh(hm.data)
    t = BVHTree.FromBMesh(bm); bm.free()
    hz = H.J(body, 'Head').z; hy = H.J(body, 'Head').y; out = []
    for v in body.data.vertices:
        if v.co.z < hz + .02: continue
        ax = Vector((0, hy, v.co.z)); d = v.co - ax; hit = t.ray_cast(ax, d.normalized(), 1)[0]
        cl = None if hit is None else (hit - ax).length - d.length
        if cl is None or cl < gap:
            out.append((tuple(round(x, 3) for x in v.co), round(math.degrees(math.atan2(v.co.x, -(v.co.y - hy)))), cl))
    return out


def inside_verts(body, ob, depth=.003):
    """Rest-pose vertices of `ob` more than `depth` inside the body: (index, co, depth, dominant vertex group)."""
    from mathutils.bvhtree import BVHTree
    bm = bmesh.new(); bm.from_mesh(body.data); tree = BVHTree.FromBMesh(bm); bm.free(); out = []
    for v in ob.data.vertices:
        if not (HT._inside(tree, v.co, Vector((1, .013, .007))) and HT._inside(tree, v.co, Vector((.011, -.017, 1)))): continue
        d = tree.find_nearest(v.co)[3]
        if d > depth:
            g = max(v.groups, key=lambda g: g.weight).group if v.groups else -1
            out.append((v.index, tuple(round(x, 3) for x in v.co), round(d, 3), ob.vertex_groups[g].name if g >= 0 else ''))
    return out


def posed_inside(body, ob, frame, depth=.01):
    """At `frame` (posed): ob's vertices more than `depth` inside the posed body, counted by atlas tile and by the
    vertex's main bone: {(tile, bone): (count, worst)}."""
    from mathutils.bvhtree import BVHTree
    dg = bpy.context.evaluated_depsgraph_get(); bpy.context.scene.frame_set(frame); dg.update()
    be = body.evaluated_get(dg); bm = bmesh.new(); bm.from_mesh(be.to_mesh()); be.to_mesh_clear()
    tree = BVHTree.FromBMesh(bm); bm.free()
    ge = ob.evaluated_get(dg); me = ge.to_mesh(); uv = ob.data.uv_layers.active.data
    vt = {}
    for p in ob.data.polygons:
        for l in p.loop_indices:
            u = uv[l].uv; vt.setdefault(ob.data.loops[l].vertex_index, (int(u.x * 2), int((1 - u.y) * 2)))
    names = {v: k for k, v in TILE.items()}; out = {}
    for v in me.vertices:
        if not (HT._inside(tree, v.co, Vector((1, .013, .007))) and HT._inside(tree, v.co, Vector((.011, -.017, 1)))): continue
        d = tree.find_nearest(v.co)[3]
        if d <= depth: continue
        src = ob.data.vertices[v.index]
        g = ob.vertex_groups[max(src.groups, key=lambda g: g.weight).group].name if src.groups else ''
        key = (names.get(vt.get(v.index), '?'), g); n, w = out.get(key, (0, 0)); out[key] = (n + 1, max(w, round(d, 3)))
    ge.to_mesh_clear()
    return out


def interpen(body, names, frames, min_depth=.002):
    """Armour against itself in posed frames: every vertex of every loose part (plate, rivet, strap, buckle, cloth
    shell) that lies more than `min_depth` inside another closed part. Returns {frame: [(depth, inside_part,
    of_part)]} worst first, parts named object:index@height."""
    from mathutils.bvhtree import BVHTree
    dg = bpy.context.evaluated_depsgraph_get(); out = {}
    for fr in frames:
        bpy.context.scene.frame_set(fr); dg.update(); parts = []
        for nm in names:
            ob = bpy.data.objects[body.name + nm].evaluated_get(dg); me = ob.to_mesh()
            bm = bmesh.new(); bm.from_mesh(me); ob.to_mesh_clear(); bm.verts.ensure_lookup_table()
            seen = set()
            for v0 in bm.verts:
                if v0.index in seen: continue
                comp, st = [], [v0]; seen.add(v0.index)
                while st:
                    v = st.pop(); comp.append(v)
                    for e in v.link_edges:
                        w = e.other_vert(v)
                        if w.index not in seen: seen.add(w.index); st.append(w)
                fs = {f for v in comp for f in v.link_faces}
                closed = all(len(e.link_faces) == 2 for f in fs for e in f.edges)
                cos = [v.co.copy() for v in comp]
                lo = Vector([min(c[i] for c in cos) for i in range(3)]); hi = Vector([max(c[i] for c in cos) for i in range(3)])
                tree = None
                if closed and len(fs) > 4:
                    idx = {v.index: i for i, v in enumerate(comp)}
                    tree = BVHTree.FromPolygons(cos, [[idx[v.index] for v in f.verts] for f in fs])
                parts.append((f'{nm[3:]}:{len(parts)}@{(lo.z + hi.z) / 2:.2f}/{len(cos)}v/{max(hi - lo):.2f}m', cos, lo, hi, tree))
            bm.free()
        hits = {}
        for la, cos, lo, hi, _ in parts:
            for lb, _c, lo2, hi2, tree in parts:
                if tree is None or la == lb: continue
                if any(lo[i] > hi2[i] or hi[i] < lo2[i] for i in range(3)): continue
                for c in cos:
                    if any(c[i] < lo2[i] or c[i] > hi2[i] for i in range(3)): continue
                    n = 0
                    for d in (Vector((1, .013, .007)), Vector((.011, -.017, 1))):
                        q, k_ = c, 0
                        while True:
                            h = tree.ray_cast(q, d, 2.)
                            if h[0] is None: break
                            k_ += 1; q = h[0] + d * 1e-5
                        n += k_ % 2
                    if n == 2:
                        dep = tree.find_nearest(c)[3]
                        if dep > min_depth and dep > hits.get((lb, la), (0,))[0]: hits[(lb, la)] = (dep, c.copy())
        out[fr] = sorted(((round(d, 4), a, b, tuple(round(x, 3) for x in c)) for (a, b), (d, c) in hits.items()), reverse=True)
    return out


PIECES = ['_HAHelmet', '_HAChestplate', '_HAPauldrons', '_HAGauntlets', '_HALeggings', '_HABoots']


def suite(body, top=2):
    """Every check in every pose: bind, the game's idle and sit, and the walk / run / crouch test poses.
    Returns {pose: (armour-in-armour worst `top`, body clipping {piece: (verts, worst)})}. The boot upper inside
    its own sole is by design and left out. Leaves the rig on its idle action."""
    rig = body.parent; g = 'F' if body.name.startswith('F') else 'M'
    idle = bpy.data.actions[f'{body.name}|Idle_{g}']; sit = bpy.data.actions[f'{body.name}|Sit_{g}']
    obs = [bpy.data.objects[body.name + p] for p in PIECES]
    keep = lambda r: [x for x in r if not (x[1].startswith('Boots') and x[2].startswith('Boots'))][:top]
    clip = lambda fr: {k: v for k, v in HT.clip_report(body, obs, [fr])[fr].items() if v[0]}
    out = {}
    rig.data.pose_position = 'REST'; out['bind'] = (keep(interpen(body, PIECES, [1])[1]), clip(1)); rig.data.pose_position = 'POSE'
    rig.animation_data.action = idle; out['idle'] = (keep(interpen(body, PIECES, [1])[1]), clip(1))
    rig.animation_data.action = sit; out['sit'] = (keep(interpen(body, PIECES, [48])[48]), clip(48))
    HT.make_test_action(rig)
    for pose, fr in (('walk', 11), ('run', 21), ('crouch', 31)):
        out[pose] = (keep(interpen(body, PIECES, [fr])[fr]), clip(fr))
    rig.animation_data.action = idle; bpy.context.scene.frame_set(1)
    return out

