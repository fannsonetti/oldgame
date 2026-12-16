"""Helpers for Primal's artifacts and salvaged fragments. exec() Camp/camp_lib.py (and building_lib.py or items_lib.py for the
tiles a piece uses), then this, inside the live Blender. Helpers only: every artifact is shaped in its own steps.
Weapon artifacts start from copies of the game's own weapons (src_* objects, weapons_tex). Every artifact is authored lying as
it would be found, on z = 0 about its middle, with age in its vertex colours (alpha 0: the PS1 shader sways by alpha).
"""
import bpy, bmesh, math, random
from mathutils import Vector, Matrix

OUT = r'D:\Vibecoded\OldGame\Assets\Primal\Resources\Items'


def art(name, material):
    """An empty artifact object using one of the game's atlas materials."""
    c = bpy.data.collections.get('Artifacts') or bpy.data.collections.new('Artifacts')
    s = bpy.data.scenes['Artifacts']
    if c.name not in s.collection.children: s.collection.children.link(c)
    old = bpy.data.objects.get(name)
    if old: bpy.data.objects.remove(old)
    o = bpy.data.objects.new(name, bpy.data.meshes.new(name)); c.objects.link(o)
    o.data.materials.append(bpy.data.materials[material]); return o


def take(name, source):
    """An artifact object holding a copy of a source weapon's mesh."""
    o = art(name, bpy.data.objects[source].data.materials[0].name)
    m = bpy.data.objects[source].data.copy(); m.name = name; o.data = m; return o


def islands(bm):
    """Vertex lists of the mesh's loose parts, in the order they were modelled."""
    bm.verts.ensure_lookup_table(); seen, out = set(), []
    for v in bm.verts:
        if v in seen: continue
        st, isl = [v], []; seen.add(v)
        while st:
            x = st.pop(); isl.append(x)
            for e in x.link_edges:
                y = e.other_vert(x)
                if y not in seen: seen.add(y); st.append(y)
        out.append(isl)
    return out


class Edit:
    """with Edit(o) as (bm, uv, parts): change the mesh; written back on exit, flat shaded."""
    def __init__(self, o): self.o = o
    def __enter__(self):
        self.bm = bmesh.new(); self.bm.from_mesh(self.o.data); self.uv = self.bm.loops.layers.uv.verify()
        return self.bm, self.uv, islands(self.bm)
    def __exit__(self, *a):
        for f in self.bm.faces: f.smooth = False
        self.bm.to_mesh(self.o.data); self.bm.free(); self.o.data.update()


def snap(bm, uv, part, at, direction, long=.05, seed=0):
    """Breaks a shaft off at a point: everything beyond goes, and the fibres end in uneven splinters along `direction`."""
    rnd = random.Random(seed); d = Vector(direction).normalized(); at = Vector(at)
    geom = list({f for v in part for f in v.link_faces}) + list({e for v in part for e in v.link_edges}) + list(part)
    r = bmesh.ops.bisect_plane(bm, geom=geom, plane_co=at, plane_no=d, clear_outer=True, dist=1e-6)
    rim = [e for e in r['geom_cut'] if isinstance(e, bmesh.types.BMEdge) and len(e.link_faces) == 1]
    if not rim: return
    # order the rim into a loop
    loop = [rim[0].verts[0], rim[0].verts[1]]; left = set(rim[1:])
    while left:
        e = next((e for e in left if loop[-1] in e.verts), None)
        if not e: break
        left.discard(e); n = e.other_vert(loop[-1])
        if n is loop[0]: break
        loop.append(n)
    mid = sum((v.co for v in loop), Vector()) / len(loop)
    tips = [bm.verts.new(mid.lerp(v.co, .72) + d * long * (rnd.uniform(.55, 1) if i % 2 else rnd.uniform(.02, .3))) for i, v in enumerate(loop)]
    core = bm.verts.new(mid + d * long * .12)
    for i in range(len(loop)):
        j = (i + 1) % len(loop)
        src = next((e.link_faces[0] for e in loop[i].link_edges if loop[j] in e.verts and e.link_faces), None)
        base = [next((l[uv].uv.copy() for l in src.loops if l.vert is v), Vector((.1, .5))) if src else Vector((.1, .5)) for v in (loop[i], loop[j])]
        for vs, k in (((loop[i], loop[j], tips[j], tips[i]), (0, 1, 1, 0)), ((tips[i], tips[j], core), (0, 1, 0))):
            f = bm.faces.new(vs); f.material_index = src.material_index if src else 0
            for l, q in zip(f.loops, k): l[uv].uv = base[q] + (Vector((0, .02)) if l.vert in tips else Vector((0, .035)) if l.vert is core else Vector((0, 0)))
    bmesh.ops.recalc_face_normals(bm, faces=list({f for v in loop + tips + [core] for f in v.link_faces}))


def splinter(bm, uv, at, direction, long, wide, uv_at):
    """One torn sliver of wood standing off a crack."""
    d = Vector(direction).normalized(); x = d.orthogonal().normalized(); y = d.cross(x); at = Vector(at)
    b = [bm.verts.new(at + (x * math.cos(a) + y * math.sin(a)) * wide) for a in (0, 2.1, 4.2)]; t = bm.verts.new(at + d * long)
    for i in range(3):
        f = bm.faces.new((b[i], b[(i + 1) % 3], t))
        for l in f.loops: l[uv].uv = Vector(uv_at) + Vector((0, .04 if l.vert is t else 0))


def bend(verts, at, axis, degrees, beyond):
    """Turns the vertices past `at` (along `beyond`) about an axis through it."""
    m = Matrix.Rotation(math.radians(degrees), 3, Vector(axis)); at = Vector(at); b = Vector(beyond)
    for v in verts:
        if (v.co - at).dot(b) > 0: v.co = at + m @ (v.co - at)


def settle(o, turn=(0, 0, 0)):
    """Lays the model down: turned, lowest point on the ground, middle over the origin."""
    m = (Matrix.Rotation(math.radians(turn[2]), 3, 'Z') @ Matrix.Rotation(math.radians(turn[1]), 3, 'Y') @ Matrix.Rotation(math.radians(turn[0]), 3, 'X'))
    vs = o.data.vertices
    for v in vs: v.co = m @ v.co
    lo = [min(v.co[i] for v in vs) for i in range(3)]; hi = [max(v.co[i] for v in vs) for i in range(3)]
    for v in vs: v.co -= Vector(((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, lo[2]))
    o.data.update(); return [round(h - l, 3) for l, h in zip(lo, hi)]


def weather(o, tone=(.78, .74, .67), dirt=.3, seed=0, tones=None):
    """Age as flat per-face colour: a faded tone, uneven from face to face, darkest where it lay in the earth.
    tones: {tile: tone} for pieces on the items atlas (undyed cloth tinted to tanned leather)."""
    rnd = random.Random(seed); me = o.data; uv = me.uv_layers.active.data
    dyed = me.materials[0].name.startswith('Weapons')                # the weapons' red dye tile: bleached to a brown
    for c in list(me.color_attributes): me.color_attributes.remove(c)
    col = me.color_attributes.new('Col', 'BYTE_COLOR', 'CORNER'); top = max(v.co.z for v in me.vertices) or 1
    for p in me.polygons:
        k = rnd.uniform(.86, 1.04) * (1 - dirt * (1 - min(1, p.center.z / top)))
        u = sum((uv[l].uv for l in p.loop_indices), Vector((0, 0))) / len(p.loop_indices); red = dyed and u.x > .75 and .5 < u.y < .75
        t = (.5, .95, .85) if red else tone
        for tile, other in (tones or {}).items():
            x, y, w, h = RECT[tile]
            if x <= u.x * RES <= x + w and y <= u.y * H <= y + h: t = other
        for l in p.loop_indices: col.data[l].color_srgb = (t[0] * k, t[1] * k, t[2] * k, 0)
    me.update()


def show_age(material):
    """Makes an atlas material multiply by the vertex colours, as the game's shader does (preview only)."""
    nt = bpy.data.materials[material].node_tree
    if any(n.type == 'VERTEX_COLOR' for n in nt.nodes): return
    tex = next(n for n in nt.nodes if n.type == 'TEX_IMAGE'); b = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    a = nt.nodes.new('ShaderNodeVertexColor'); a.layer_name = 'Col'; x = nt.nodes.new('ShaderNodeMix'); x.data_type = 'RGBA'; x.blend_type = 'MULTIPLY'; x.inputs[0].default_value = 1
    c = [s for s in x.inputs if s.type == 'RGBA']; nt.links.new(tex.outputs[0], c[0]); nt.links.new(a.outputs[0], c[1])
    nt.links.new(next(s for s in x.outputs if s.type == 'RGBA'), b.inputs['Base Color']); b.inputs['Alpha'].default_value = 1


def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)


def export(name):
    """<name>_PS1.fbx, lying at the origin, the way the camp items are exported."""
    o = bpy.data.objects[name]; keep = o.location.copy(); bpy.ops.object.select_all(action='DESELECT')
    o.location = (0, 0, 0); o.rotation_euler = (0, 0, math.pi); o.select_set(True)
    try:
        bpy.ops.export_scene.fbx(filepath='%s\\%s_PS1.fbx' % (OUT, name), use_selection=True, object_types={'MESH'}, apply_scale_options='FBX_SCALE_ALL',
                                 mesh_smooth_type='FACE', use_mesh_modifiers=True, bake_anim=False, colors_type='SRGB', path_mode='STRIP')
    finally: o.location = keep; o.rotation_euler = (0, 0, 0)


# ---------------------------------------------------------------- limp hide and fur (items atlas)
LEATHER = (.62, .43, .28)


def sheet(o, rows, z, cols=4, tile=None, hem=None, fold=.012, seed=0, lift=.012, rim_drop=True):
    """A limp panel lying on the ground: rows of (y, left x, right x), creased across, its rim turned down to the earth."""
    tile = RFUR if tile is None else tile; hem = CLOTH if hem is None else hem
    rnd = random.Random(seed); ph = rnd.uniform(0, 6); g = []
    for j, (y, a, b) in enumerate(rows):
        r = []
        for i in range(cols + 1):
            x = a + (b - a) * i / cols; e = i in (0, cols) or j in (0, len(rows) - 1)
            h = z + (0 if e else lift + fold * math.sin(x * 31 + y * 13 + ph) + fold * .7 * math.sin(y * 37 - x * 9 + ph) + rnd.uniform(-.003, .003))
            r.append(Vector((x + rnd.uniform(-.004, .004), y + (rnd.uniform(-.008, .008) if e else 0), max(h, z * .6 + .004))))
        g.append(r)
    with Add(o) as (bm, uv):
        def q(p, t):
            n = (p[1] - p[0]).cross(p[2] - p[0])
            if n.length > 1e-9: face(bm, uv, p, planar(t, p, n.normalized(), rnd))
        for j in range(len(rows) - 1):
            for i in range(cols): q([g[j][i], g[j][i + 1], g[j + 1][i + 1], g[j + 1][i]], tile)
        rim = [g[0][i] for i in range(cols + 1)] + [r[-1] for r in g[1:]] + [g[-1][i] for i in range(cols - 1, -1, -1)] + [r[0] for r in reversed(g[1:-1])]
        for a, b in zip(rim, rim[1:] + rim[:1]): q([b, a, Vector((a.x, a.y, 0)), Vector((b.x, b.y, 0))], hem)
    return g


def stitches(o, a, b, n, seed=0, gone=()):
    """Cord passed over a seam, stitch by stitch; the ones in `gone` have rotted out."""
    a, b = Vector(a), Vector(b); d = (b - a).normalized(); side = d.cross(Vector((0, 0, 1))).normalized()
    for i in range(n):
        if i in gone: continue
        c = a.lerp(b, (i + .5) / n); log(o, c - side * .017 + d * .004, c + side * .017 - d * .004, .0048, sides=4, tile=CORD, caps=None, seed=seed + i, seg=99)
