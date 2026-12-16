"""Helpers for the primitive hide set in Clothing_PS1.blend. Garments are built in rig space on the bind pose,
one piece per step from the Blender MCP; this module only holds the shared geometry/UV tools."""
import bpy, bmesh, math, random
from mathutils import Vector
from mathutils.bvhtree import BVHTree

TILES = {'hide': (0, 0), 'smoked': (1, 0), 'patch': (0, 1), 'thong': (1, 1)}  # (col,row) from top-left
PX_PER_M = 64.0
SIDES = ('.L', '.R')

_bvh = {}


def bvh(body):
    if body.name not in _bvh:
        bm = bmesh.new(); bm.from_mesh(body.data); _bvh[body.name] = BVHTree.FromBMesh(bm); bm.free()
    return _bvh[body.name]


def J(body, bone, tail=False):
    b = body.parent.data.bones[bone]; return (b.tail_local if tail else b.head_local).copy()


def ring(body, centre, axis, n, off, front=(0, -1, 0), start=0.0):
    """n points on the skin around `axis` through `centre`, found by rays cast outward from the axis
    (so the first hit is this limb/torso, never a neighbour), pushed out by off(i, angle) or off."""
    c, ax = Vector(centre), Vector(axis).normalized()
    f = Vector(front); f = (f - ax * f.dot(ax)).normalized(); s = ax.cross(f)
    out = []
    for i in range(n):
        a = start + 2 * math.pi * i / n
        d = f * math.cos(a) + s * math.sin(a)
        hit = bvh(body).ray_cast(c, d, 1.0)[0]
        p = hit if hit else c + d * .1
        o = off(i, a) if callable(off) else off
        out.append(p + d * o)
    return out


def surf(body, p, off=0.0):
    near, nrm, _, _ = bvh(body).find_nearest(Vector(p))
    d = Vector(p) - near
    n = d.normalized() if d.length > 1e-5 and d.normalized().dot(nrm) > 0 else nrm
    return near + n * off, n


def loft(bm, rows, closed=True, skip=()):
    """Quads between rows of points; columns listed in `skip` are left open (a slit)."""
    vr = [[bm.verts.new(Vector(p)) for p in r] for r in rows]
    m = len(rows[0])
    for a, b in zip(vr, vr[1:]):
        for i in range(m if closed else m - 1):
            if i in skip: continue
            j = (i + 1) % m
            bm.faces.new((a[i], a[j], b[j], b[i]))
    return vr


def strip(bm, pts, normals, width, thick=.004):
    """A flat thong/strip through pts lying on the given normals (one per point)."""
    rows = []
    for k, p in enumerate(pts):
        p = Vector(p); n = Vector(normals[k]).normalized()
        t = (Vector(pts[min(k + 1, len(pts) - 1)]) - Vector(pts[max(k - 1, 0)])).normalized()
        a = t.cross(n).normalized()
        rows.append([p - a * width / 2, p + a * width / 2, p + a * width / 2 + n * thick, p - a * width / 2 + n * thick])
    return loft(bm, rows, closed=True)


def cord(bm, pts, r=.005, sides=3):
    """A thin round thong through pts (open ends)."""
    rows = []
    for k, p in enumerate(pts):
        p = Vector(p)
        t = (Vector(pts[min(k + 1, len(pts) - 1)]) - Vector(pts[max(k - 1, 0)])).normalized()
        a = t.orthogonal().normalized(); b = t.cross(a)
        rows.append([p + (a * math.cos(2 * math.pi * i / sides) + b * math.sin(2 * math.pi * i / sides)) * r for i in range(sides)])
    return loft(bm, rows, closed=True)


def clear(bm, body, margin=.005, iters=4, near=.04, cap=.012, perp=.9):
    """Push hide out wherever skin pokes through between its vertices. A body vertex counts only when it lies
    straight under a face (perpendicular to it) and is not at least `margin` beneath it; that face's vertices move
    out (away from the skin) by at most `cap` per pass, feathered at half strength into their neighbours."""
    bv = [v.co.copy() for v in body.data.vertices]; moved = set()
    for _ in range(iters):
        bm.faces.ensure_lookup_table(); bm.normal_update()
        tree = BVHTree.FromBMesh(bm); push = {}
        for q in bv:
            p, n, fi, d = tree.find_nearest(q)
            if d is None or d > near: continue
            f = bm.faces[fi]; c = f.calc_center_median()
            sk, _, _, _ = bvh(body).find_nearest(c)
            out = f.normal if f.normal.dot(c - sk) >= 0 else -f.normal
            w = q - p
            if w.length > 1e-5 and abs(w.normalized().dot(out)) < perp: continue   # beside the face, not under it
            s = w.dot(out)
            if s > -margin:
                for v in f.verts:
                    push[v] = max(push.get(v, 0), min(cap, s + margin))
        if not push: return moved
        moved |= set(push)
        for v, a in list(push.items()):
            for e in v.link_edges:
                o = e.other_vert(v); push[o] = max(push.get(o, 0), a * .5)
        for v, a in push.items():
            sk, _, _, _ = bvh(body).find_nearest(v.co)
            d = (v.co - sk); new = v.co + (d.normalized() if d.length > 1e-6 else Vector((0, 0, 1))) * a
            if not inside(body, new): v.co = new        # where skin meets skin (thighs), never push into the other side
    return moved


def inside(body, p):
    """Ray parity on two skew directions: is p inside the (rest) body?"""
    def odd(d):
        d = d.normalized(); n = 0; o = Vector(p)
        for _ in range(40):
            hit = bvh(body).ray_cast(o, d, 5.0)[0]
            if hit is None: break
            n += 1; o = hit + d * 1e-4
        return n % 2 == 1
    return odd(Vector((1, .013, .007))) and odd(Vector((.011, -.017, 1)))


def rim(bm, body, depth=.005, faces=None):
    """Turn every open edge of `faces` (default all) in toward the skin by `depth`, so cut hide shows a thickness."""
    fs = set(faces) if faces is not None else set(bm.faces)
    edges = [e for e in bm.edges if e.is_boundary and e.link_faces[0] in fs]
    if not edges: return []
    ret = bmesh.ops.extrude_edge_only(bm, edges=edges)
    new = [g for g in ret['geom'] if isinstance(g, bmesh.types.BMVert)]
    for v in new:
        near, nrm, _, _ = bvh(body).find_nearest(v.co)
        d = v.co - near
        if d.length > depth + .002: v.co = near + d.normalized() * (d.length - depth)
    return [g for g in ret['geom'] if isinstance(g, bmesh.types.BMFace)]


def material(name='Hide_MAT', image='hide_tex'):
    m = bpy.data.materials.get(name)
    if m: return m
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    tex = nt.nodes.new('ShaderNodeTexImage'); tex.interpolation = 'Closest'
    tex.image = bpy.data.images.get(image) or bpy.data.images.load(bpy.path.abspath('//' + image + '.png'))
    nt.links.new(tex.outputs['Color'], bsdf.inputs['Base Color'])
    bsdf.inputs['Roughness'].default_value = 1.0
    m.use_backface_culling = False
    return m


def make(name, body, build, collection='Hide', mat=None):
    """build(bm) adds geometry; returns an object parented to the body's rig (rig space)."""
    bm = bmesh.new(); build(bm)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    old = bpy.data.objects.get(name)
    if old: bpy.data.objects.remove(old)
    ob = bpy.data.objects.new(name, me)
    col = bpy.data.collections.get(collection)
    if not col:
        col = bpy.data.collections.new(collection); bpy.context.scene.collection.children.link(col)
    col.objects.link(ob); ob.parent = body.parent
    me.materials.append(mat or material())
    for p in me.polygons: p.use_smooth = False
    return ob


def uv(ob, tile, faces=None, ppm=PX_PER_M):
    """Dominant-axis projection of `faces` (default all) into one 64 px tile at the shared density,
    scaled down only if a projection group is larger than the tile."""
    me = ob.data
    if not me.uv_layers: me.uv_layers.new(name='UVMap')
    data = me.uv_layers.active.data; col, row = TILES[tile] if isinstance(tile, str) else tile
    polys = [me.polygons[i] for i in faces] if faces is not None else list(me.polygons)
    groups = {0: [], 1: [], 2: []}
    for p in polys:
        n = p.normal; groups[max(range(3), key=lambda i: abs(n[i]))].append(p)
    for ax, ps in groups.items():
        if not ps: continue
        ui, vi = [(1, 2), (0, 2), (0, 1)][ax]
        cs = [me.vertices[me.loops[l].vertex_index].co for p in ps for l in p.loop_indices]
        mu, mv = min(c[ui] for c in cs), min(c[vi] for c in cs)
        ext = max(max(c[ui] for c in cs) - mu, max(c[vi] for c in cs) - mv, 1e-4)
        k = min(ppm, 62 / ext)
        for p in ps:
            for l in p.loop_indices:
                c = me.vertices[me.loops[l].vertex_index].co
                u, v = (c[ui] - mu) * k, (c[vi] - mv) * k
                data[l].uv = ((col * 64 + 1 + u) / 128, 1 - (row * 64 + 63 - v) / 128)


def join(name, obs):
    """Join part objects (each already UV'd into its tile) into one garment named `name`."""
    old = bpy.data.objects.get(name)
    if old and old not in obs: bpy.data.objects.remove(old)
    with bpy.context.temp_override(active_object=obs[0], selected_editable_objects=obs, object=obs[0]):
        bpy.ops.object.join()
    obs[0].name = obs[0].data.name = name
    return obs[0]


def tris(ob): return sum(len(p.vertices) - 2 for p in ob.data.polygons)
