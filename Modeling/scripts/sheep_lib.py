"""PRIMAL sheep helpers. exec() inside the live Blender (Blender MCP) before each modeling step; defines helpers only.
Same construction language as the wolf / rabbit (lofted rings, limbs lofted out of the torso, flat shaded), at higher
resolution: 16-vert body rings, 8-vert limb rings. Painted, point-filtered textures at one density (DENS texels/m on
every face of every sheep asset).
Blender axes: front = -Y, left = +X, up = +Z, metres, ground at z = 0.

Sheep_Base (in Sheep_PS1.blend) is the shorn ewe body, Sheep_RamBase the shorn ram (same build, own shape + horns).
Rings are N-vert loops (j = 0 on top, increasing towards +X); mesh['rings'] maps ring name -> vertex indices and
mesh['N'] is the ring size. Per-vertex int 'seg' names the future deform bone (SEG), per-face int 'region' the
surface (RID). Every live variant keeps its base's topology:
  woolly = base pushed out along its normals by the wool field, shorn = the same with ~1 cm of stubble.
"""
import bpy, bmesh, math
import numpy as np
from mathutils import Vector as V, noise as mnoise

ROOT = r'D:\Vibecoded\OldGame\Modeling'
OUT = ROOT + r'\Sheep'
DENS = 45.0   # texels per metre: rabbit, chicken, cavepeople
RID = {'body': 0, 'head': 1, 'leg': 2, 'hoof': 3, 'ear': 4, 'tail': 5, 'horn': 6, 'muzzle': 7, 'udder': 8}
SEG = ['Pelvis', 'Spine', 'Chest', 'Neck', 'Head', 'Jaw', 'Ear.L', 'Ear.R', 'Tail1', 'Tail2',
       'UpperArm.L', 'Forearm.L', 'Cannon.L', 'Hoof.L', 'UpperArm.R', 'Forearm.R', 'Cannon.R', 'Hoof.R',
       'Thigh.L', 'Shin.L', 'HindCannon.L', 'HindHoof.L', 'Thigh.R', 'Shin.R', 'HindCannon.R', 'HindHoof.R',
       'Horn.L', 'Horn.R']
WOOL_REG = {RID['body'], RID['leg'], RID['tail'], RID['head']}


def ss(a, b, x):
    t = min(1, max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t)


def seg_names(me):
    return [SEG[a.value] for a in me.attributes['seg'].data]


def wool_field(me):
    """0..1 fleece depth per vertex of a base-topology mesh (rest pose)."""
    names = seg_names(me); N = me['N']; h0 = {i: j for j, i in enumerate(rings_of(me)['H0'])}; out = []
    horned = any(n.startswith('Horn') for n in names)
    reg = [a.value for a in me.attributes['region'].data]; vreg = {}
    for p in me.polygons:
        for i in p.vertices: vreg.setdefault(i, set()).add(reg[p.index])
    for v in me.vertices:
        s = names[v.index].split('.')[0]; z = v.co.z
        if s in ('Pelvis', 'Spine', 'Chest'): t = 1.0
        elif s == 'Neck': t = .9
        elif s == 'Head':
            j = h0.get(v.index)
            a = 1 if j is None else min(j, N - j) / N   # 0 on top .. .5 underneath
            t = 0 if horned else .5 if a < .1 else .25 if a < .16 else 0   # topknot behind the ears (polled ewes only)
        elif s == 'Tail1': t = .55
        elif s == 'Tail2': t = .3
        elif s in ('UpperArm', 'Thigh'): t = .9
        elif s in ('Forearm', 'Shin'): t = .55 * ss(.27 * z_scale(me), .37 * z_scale(me), z)
        else: t = 0
        if v.normal.z < -.4: t *= .7
        if vreg.get(v.index) == {RID['udder']}: t = 0
        out.append(t)
    return out


def rings_of(me):
    return {k: list(v) for k, v in me['rings'].items()}


def z_scale(me):
    return me.get('scale', 1.0)


def assign_wool(o, T):
    reg = [a.value for a in o.data.attributes['region'].data]
    for p in o.data.polygons:
        p.material_index = 1 if reg[p.index] in WOOL_REG and max(T[i] for i in p.vertices) > 0 else 0


def horn_bvh(me):
    """BVH of the horn faces (None if the mesh has none)."""
    from mathutils.bvhtree import BVHTree
    names = seg_names(me); reg = [a.value for a in me.attributes['region'].data]
    polys = [list(p.vertices) for p in me.polygons if reg[p.index] == RID['horn']]
    return BVHTree.FromPolygons([v.co.copy() for v in me.vertices], polys) if polys else None


def make_variant(src, name, thick, lump=.45, seed=0, mats=(), clear=.03):
    """A live variant: src (base topology) with every vertex pushed out by thick * wool field, lumpy like locks.
    Near a horn the fleece is never thicker than its distance to the horn minus `clear`, so no horn
    ever sinks into the wool. Stores the field as the point attribute 'wool' (0..1)."""
    me = src.data.copy(); me.name = name
    old = bpy.data.objects.get(name)
    if old: bpy.data.objects.remove(old)
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    T = wool_field(src.data); hb = horn_bvh(src.data)
    a = me.attributes.get('wool') or me.attributes.new('wool', 'FLOAT', 'POINT')
    for v, t, n in zip(me.vertices, T, [v.normal.copy() for v in src.data.vertices]):
        a.data[v.index].value = t
        if t > 0:
            q = v.co + V((seed, 0, 0))
            k = 1 - lump + 2 * lump * (.5 + .35 * mnoise.noise(q * 9) + .15 * mnoise.noise(q * 31))   # staples and locks
            off = n * thick * t * k - V((0, 0, thick * t * .35 * ss(-.1, -.7, n.z)))   # the fleece hangs under the belly
            if hb:   # never thicker than the gap to the nearest horn surface: thins smoothly under the curl
                dh = hb.find_nearest(v.co)[3]
                if dh is not None: off = off * min(1, max(0, dh - clear) / max(off.length, 1e-6))
            v.co += off
    # the udder / scrotum hangs from its rim: it moves with the rim's fleece offset instead of sinking into the wool
    reg = [p_.value for p_ in me.attributes['region'].data]; vreg = {}
    for p_ in me.polygons:
        for i in p_.vertices: vreg.setdefault(i, set()).add(reg[p_.index])
    pure = [i for i, r in vreg.items() if r == {RID['udder']}]
    rim = [i for i, r in vreg.items() if RID['udder'] in r and len(r) > 1]
    if pure and rim:
        src_co = src.data.vertices
        d = sum((me.vertices[i].co - src_co[i].co for i in rim), V()) / len(rim)
        for i in pure: me.vertices[i].co = src_co[i].co + d
    me.materials.clear()
    for m in mats: me.materials.append(m)
    assign_wool(ob, T)
    for p in me.polygons: p.use_smooth = False
    return ob


def build_horns(ob, x=.046, y=-.640, cy=.040, cz=-.080, turn=330, base_r=.046, flare=.17, n=24, sides=8, gap=.006):
    """Wild-type spiral horns (mouflon-like): out of the top of the skull behind the brow, up and back, round the ear,
    tips forward and out. The root is snapped onto the skull (sunk 1.2 cm, so horn and head meet with no gap); every
    later ring is pushed off the skin until it clears it by `gap`. 8-sided, slightly triangular section with raised
    growth ridges; seg Horn.L / Horn.R. Re-runnable."""
    from mathutils.bvhtree import BVHTree
    me = ob.data; bm = bmesh.new(); bm.from_mesh(me)
    rl = bm.faces.layers.int['region']; sl = bm.verts.layers.int['seg']
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if SEG[v[sl]].startswith('Horn')], context='VERTS')
    body = BVHTree.FromBMesh(bm); roots = []
    for s in (1, -1):
        sd = '.L' if s > 0 else '.R'
        p, nrm, _, _ = body.ray_cast(V((x * s, y, 3)), V((0, 0, -1)))
        C = p + V((s * .02, cy, cz)); dy, dz = p.y - C.y, p.z - C.z
        r0 = math.hypot(dy, dz); ph0 = math.atan2(dz, -dy); tr = math.radians(turn)
        pts, rad = [], []
        for k in range(n + 1):
            u = k / n; ph = ph0 + tr * u; r = r0 * (1 - .38 * u)
            pts.append(V((p.x + s * flare * u ** 1.2, C.y - math.cos(ph) * r, C.z + math.sin(ph) * r)))
            rad.append(base_r * (1 - u) ** .9 + .005)
        pts[0] = p - nrm * .012                           # seated in the skull
        roots.append(list(p))
        for it in range(12):                              # clear the skin everywhere past the root, curve kept smooth
            if it:
                for k in range(2, n):
                    pts[k] = pts[k] * .6 + (pts[k - 1] + pts[k + 1]) * .2
            for k in range(1, n + 1):
                q, nq, _, _ = body.find_nearest(pts[k])
                d = (pts[k] - q).dot(nq); need = rad[k] + gap
                if d < need: pts[k] += nq * (need - d)
        prev = None; hint = V((s, 0, 0))
        for k, (pt, r) in enumerate(zip(pts, rad)):
            t = (pts[min(k + 1, n)] - pts[max(k - 1, 0)]).normalized()
            if k == 0: t = (nrm * .7 + (pts[1] - pts[0]).normalized() * .3).normalized()
            u_ = (hint - t * hint.dot(t)).normalized(); w_ = t.cross(u_); hint = u_
            rv = []
            for j in range(sides):
                a = 2 * math.pi * j / sides; rr = r * (1.0 + .12 * math.cos(3 * a)) * (1.07 if k % 2 and 1 < k < n - 2 else 1.0)
                v = bm.verts.new(pt + u_ * rr * math.cos(a) * .8 + w_ * rr * math.sin(a)); v[sl] = SEG.index('Horn' + sd); rv.append(v)
            if prev:
                for j in range(sides): bm.faces.new([prev[j], prev[(j + 1) % sides], rv[(j + 1) % sides], rv[j]])[rl] = RID['horn']
            else:
                bm.faces.new(rv[::-1])[rl] = RID['horn']
            prev = rv
        tip = bm.verts.new(pts[-1] + (pts[-1] - pts[-2]).normalized() * .025); tip[sl] = SEG.index('Horn' + sd)
        for j in range(sides): bm.faces.new([prev[j], prev[(j + 1) % sides], tip])[rl] = RID['horn']
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(me); bm.free(); me['horn_roots'] = roots
    for p in me.polygons: p.use_smooth = False


def horn_report(ob):
    """Horn vertices inside the rest of ob (skin or wool) and the smallest skin clearance past the roots."""
    from mathutils.bvhtree import BVHTree
    me = ob.data; reg = [a.value for a in me.attributes['region'].data]
    rest = [list(p.vertices) for p in me.polygons if reg[p.index] != RID['horn']]
    co = [v.co.copy() for v in me.vertices]; body = BVHTree.FromPolygons(co, rest)
    hv = sorted({i for p in me.polygons if reg[p.index] == RID['horn'] for i in p.vertices})
    inside, near = 0, 9
    for i in hv[16:] + hv[len(hv) // 2 + 16:]:   # skip each horn's first two rings (seated in the skull)
        q, nq, _, d = body.find_nearest(co[i])
        if (co[i] - q).dot(nq) < 0: inside += 1
        near = min(near, d)
    return inside, round(near, 4)

def solo(names):
    """Show only these objects (the Ref collection stays hidden)."""
    ref = bpy.data.collections.get('Ref')
    for o in bpy.context.scene.objects:
        if ref and o.name in ref.objects: continue
        o.hide_set(o.name not in names)


# ---------------------------------------------------------------- UVs at one density
def uv_area(me, faces, layer=None):
    uv = (layer or me.uv_layers.active).data; a3 = a2 = 0
    for p in faces:
        u = [uv[i].uv for i in p.loop_indices]
        for k in range(1, len(u) - 1): a2 += abs((u[k] - u[0]).cross(u[k + 1] - u[0])) / 2
        a3 += p.area
    return a2, a3


def _pack(ob, sel, angle, margin):
    me = ob.data
    for o in bpy.context.view_layer.objects: o.select_set(False)
    ob.hide_set(False); bpy.context.view_layer.objects.active = ob; ob.select_set(True)
    for p in me.polygons: p.select = sel(p)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_mode(type='FACE')
    bpy.ops.mesh.hide(unselected=True)   # other faces' UVs must not take part in the packing
    if angle: bpy.ops.uv.smart_project(angle_limit=math.radians(angle), island_margin=0.0, area_weight=0.0, scale_to_bounds=False)
    bpy.ops.uv.select_all(action='SELECT'); bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(rotate=True, scale=True, margin_method='FRACTION', margin=margin)
    bpy.ops.mesh.reveal(select=False)
    bpy.ops.object.mode_set(mode='OBJECT')


def unwrap(ob, sel, angle=66, px_margin=1.5):
    """UVs for the faces chosen by sel(poly), packed alone in 0..1, then shrunk so they are exactly DENS texels/m on
    the smallest square power-of-two texture that holds them. Returns (res, measured density)."""
    me = ob.data
    if not me.uv_layers: me.uv_layers.new(name='UVMap')
    faces = lambda: [p for p in me.polygons if sel(p)]
    _pack(ob, sel, angle, .01)
    for _ in range(2):   # re-pack once with a gutter of ~px_margin texels at the final size
        a2, a3 = uv_area(me, faces()); per_m = math.sqrt(a2 / a3)
        res = 16
        while res * per_m < DENS: res *= 2
        _pack(ob, sel, None, px_margin / res * (res * per_m / DENS))
    a2, a3 = uv_area(me, faces()); per_m = math.sqrt(a2 / a3)
    res = 16
    while res * per_m < DENS: res *= 2
    k = DENS / (res * per_m); uv = me.uv_layers.active.data
    for p in faces():
        for i in p.loop_indices: uv[i].uv = uv[i].uv * k
    a2, a3 = uv_area(me, faces())
    return res, round(math.sqrt(a2 / a3) * res, 2)


# ---------------------------------------------------------------- painter (as wolf / rabbit: by 3D position, normal, region)
BAYER = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16.0 - .5


def mix(a, b, t):
    t = min(1, max(0, t)); return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def nz(p, f, seed=0):
    return .5 + .5 * mnoise.noise(V(p) * f + V((seed * 17.3, seed * 5.1, 0)))


def raster(ob, sel, res, paint, coords=None):
    """paint(p, n, poly) -> rgb 0..255 for every texel of the faces chosen by sel. coords: optional list of rest
    positions per vertex (paint in the rest pose while UVs come from ob). Gutters bled 4 texels; dither + 15-bit."""
    me = ob.data; uvl = me.uv_layers.active.data
    img = np.zeros((res, res, 3)); filled = np.zeros((res, res), bool)
    co = coords or [v.co.copy() for v in me.vertices]
    for poly in me.polygons:
        if not sel(poly): continue
        n = tuple(poly.normal); li = list(poly.loop_indices); vi = list(poly.vertices)
        for t in range(1, len(li) - 1):
            ids = (0, t, t + 1)
            uv = [uvl[li[i]].uv * res for i in ids]; P = [co[vi[i]] for i in ids]
            (x0, y0), (x1, y1), (x2, y2) = uv
            den = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2)
            if abs(den) < 1e-9: continue
            e = -0.6 / max(1, abs(den) ** 0.5)
            for py in range(max(0, int(min(y0, y1, y2)) - 1), min(res, int(max(y0, y1, y2)) + 2)):
                for px in range(max(0, int(min(x0, x1, x2)) - 1), min(res, int(max(x0, x1, x2)) + 2)):
                    cx, cy = px + .5, py + .5
                    a = ((y1 - y2) * (cx - x2) + (x2 - x1) * (cy - y2)) / den
                    b = ((y2 - y0) * (cx - x2) + (x0 - x2) * (cy - y2)) / den
                    c = 1 - a - b
                    if a < e or b < e or c < e: continue
                    a, b, c = [min(1, max(0, q)) for q in (a, b, c)]; s = a + b + c
                    img[py, px] = paint((P[0] * a + P[1] * b + P[2] * c) / s, n, poly); filled[py, px] = True
    for _ in range(4):
        nf = filled.copy(); ni = img.copy()
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            sh = np.roll(filled, (dy, dx), (0, 1)); si = np.roll(img, (dy, dx), (0, 1))
            m = sh & ~nf; ni[m] = si[m]; nf |= m
        img, filled = ni, nf
    img[~filled] = img[filled].mean(0) if filled.any() else 0
    img = np.clip(np.floor((img + np.tile(BAYER, (res // 4, res // 4))[..., None] * 8) / 8) * 8 + 4, 0, 255)
    return img


def save_png(name, rgb, path):
    h, w = rgb.shape[:2]
    rgba = np.dstack([rgb / 255.0, np.ones((h, w))])
    im = bpy.data.images.get(name)
    if im and tuple(im.size) != (w, h): bpy.data.images.remove(im); im = None
    im = im or bpy.data.images.new(name, w, h, alpha=False)
    im.pixels.foreach_set(rgba.astype(np.float32).ravel())
    im.filepath_raw = path; im.file_format = 'PNG'; im.save()
    return im


def tex_mat(name, im, tint=None):
    """Point-filtered, matte material. tint: the wool colour, multiplied over a grey detail texture (node 'WoolTint')."""
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True; nt = m.node_tree; nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial'); bs = nt.nodes.new('ShaderNodeBsdfPrincipled')
    tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = im; tx.interpolation = 'Closest'
    bs.inputs['Roughness'].default_value = 1.0
    if 'Specular IOR Level' in bs.inputs: bs.inputs['Specular IOR Level'].default_value = 0.0
    if tint is None:
        nt.links.new(tx.outputs['Color'], bs.inputs['Base Color'])
    else:
        rgb = nt.nodes.new('ShaderNodeRGB'); rgb.name = rgb.label = 'WoolTint'; rgb.outputs[0].default_value = (*tint, 1)
        mx = nt.nodes.new('ShaderNodeMix'); mx.data_type = 'RGBA'; mx.blend_type = 'MULTIPLY'
        mx.inputs['Factor'].default_value = 1.0
        nt.links.new(tx.outputs['Color'], mx.inputs['A']); nt.links.new(rgb.outputs[0], mx.inputs['B'])
        nt.links.new(mx.outputs['Result'], bs.inputs['Base Color'])
        m['wool_tint'] = list(tint)
        m.diffuse_color = (*tint, 1)
    nt.links.new(bs.outputs[0], out.inputs['Surface'])
    return m


def set_tint(rgb, names=None):
    """Dye: any linear RGB on every wool material (or those named)."""
    for m in bpy.data.materials:
        if 'wool_tint' in m and (names is None or m.name in names):
            next(n for n in m.node_tree.nodes if n.name == 'WoolTint').outputs[0].default_value = (*rgb, 1)
            m['wool_tint'] = list(rgb); m.diffuse_color = (*rgb, 1)


# ---------------------------------------------------------------- paint functions (positions in Sheep_Base space)
FACE, FACE_D, PALE, NOSE, EYE = (160, 128, 92), (104, 80, 58), (206, 190, 160), (58, 46, 42), (30, 24, 20)
IRIS, SKIN, EARIN, HOOF, HOOF_L = (150, 112, 40), (176, 136, 118), (172, 124, 110), (50, 42, 36), (92, 78, 62)
HORN, HORN_D, HORN_T = (172, 154, 122), (108, 94, 74), (200, 188, 160)


def light(c, n):
    k = .86 + .20 * max(-.4, min(1, n[2] * .6 + .4))   # painted top light, as the wolf / rabbit
    return tuple(v * k for v in c)


def fur(p, base, dark, pale, f=40):
    """Short hair: streaky two-tone noise, darker one way, paler the other (one value per texel at 45/m)."""
    t = nz(p, f) * .7 + nz(V(p) * V((1, .4, 1)), 90) * .3
    return mix(base, dark, .55) if t > .62 else mix(base, pale, .35) if t < .36 else base


def paint_body(p, n, poly, seg):
    """Skin-side colours: face, ears, legs, hooves, horns, udder."""
    x, y, z = p; ax = abs(x); r = REG[poly.index]
    c = fur(p, FACE, FACE_D, PALE)
    if r in (RID['head'], RID['muzzle']):
        c = mix(c, FACE_D, .45 * ss(.81, .85, z + (y + .6) * .25))                        # darker crown and bridge
        c = mix(c, PALE, .9 * ss(-.70, -.735, y))                                          # pale muzzle
        c = mix(c, PALE, .8 * ss(.765, .735, z + (y + .6) * -.4) * ss(-.57, -.63, y))      # pale jaw and throat
        c = mix(c, PALE, .55 * ss(.012, .0, abs(ax - .058)) * ss(.80, .77, z) * ss(-.63, -.69, y))   # cheek stripe
        if y < -.754 and z > .668 and ax < .024 and n[1] < -.5: c = mix(NOSE, SKIN, .25)   # nose pad
        if abs(ax - .013) < .006 and abs(z - .677) < .006 and y < -.745: c = NOSE          # nostrils
        if y < -.72 and abs(z - (.652 - (y + .74) * .30)) < .006 and abs(n[2]) < .85: c = NOSE   # mouth
        if y < -.745 and z < .660 and abs(n[2]) < .85: c = mix(SKIN, PALE, .4)            # lips
        ey, ez = y + .610, z - .797
        if ax > .045:                                                                      # eye: pale ring, brow, dark lid, amber iris
            q = (ey / .016) ** 2 + (ez / .011) ** 2
            if ((ey + .002) / .026) ** 2 + ((ez - .013) / .010) ** 2 < 1: c = mix(c, PALE, .85)
            if q < 1.9: c = mix(c, PALE, .7)
            if q < 1: c = EYE
            if q < .35 and n[1] < .2: c = IRIS
            if abs(ey) < .004 and abs(ez) < .003: c = EYE
        if ax > .03 and ss(-.63, -.67, y) and abs(z - .735) < .004 and y > -.70: c = mix(c, FACE_D, .5)   # jaw line
    elif r == RID['ear']:
        c = fur(p, FACE, FACE_D, PALE, 60)
        if n[1] < -.15 or n[2] < -.55: c = mix(EARIN, PALE, .35 * nz(p, 80))                # inner ear
        c = mix(c, FACE_D, .65 * ss(.09, .12, ax))                                         # dark tips
    elif r == RID['leg']:
        inner = ss(.15, .75, -n[0] * math.copysign(1, x))
        c = mix(c, PALE, max(.65 * inner, .5 * ss(.2, .7, n[1] if y < 0 else -n[1] * .3)))
        c = mix(c, FACE_D, .55 * ss(-.3, -.8, n[1]) * ss(.30, .10, z))                     # dark front of the cannons
        c = mix(c, FACE_D, .5 * ss(.06, .085, z) * ss(.10, .085, z))                       # fetlock band
        c = mix(c, PALE, .8 * ss(.055, .040, z))                                           # pale coronet
    elif r == RID['hoof']:
        c = HOOF if n[2] > -.7 else HOOF_L
        c = mix(c, HOOF_L, .35 * nz(V(p) * V((1, 1, 6)), 60))                              # growth lines
        if abs(ax - X_HOOF) < .003 and n[1] < -.2: c = (24, 20, 18)                        # cleft between the claws
    elif r == RID['horn']:
        k = SEGPOS.get(poly.index, 0)
        c = mix(HORN, HORN_D, .45 if k % 2 else .1)                                        # growth ridges
        c = mix(c, HORN_D, .25 * (nz(p, 120) - .3))
        c = mix(c, HORN_T, ss(16, 24, k))                                                  # paler worn tips
    elif r == RID['udder']:
        c = mix(SKIN, PALE, .3 * nz(p, 70)); c = mix(c, FACE_D, .35 * ss(.33, .31, z))
    return light(c, n)


# Wool states, freshly shorn -> full fleece: (suffix, fleece thickness ewe / ram in m, lock lumpiness, lock cells per m,
# crevice depth). Every state has the base topology, so the game can swap meshes or blend between neighbours.
# cells 0 = shorn: close-cropped fleece with blade tracks instead of locks. Every state is natural wool under the tint.
STATES = [('_Shorn', .010, .011, .20, 0, 0), ('_Short', .025, .028, .30, 40, .12),
          ('_Half', .050, .055, .42, 30, .20), ('', .085, .095, .55, 22, .26)]


def paint_wool(p, n, poly, seg, cells=22, depth=.26):
    """Grey detail only (the colour comes from the material tint), so any dye keeps the same locks and shading.
    Shorter states have smaller, shallower locks; cells=0 is the shorn stubble."""
    x, y, z = p
    if cells:
        g = wool_grey(p, cells, depth)
    else:
        g = .80 + .10 * (nz(p, 90) - .5) + .04 * math.sin(y * 70 + nz(p, 8) * 6)        # stubble and blade tracks
    g *= 1 - .16 * ss(0, -.8, n[2])                                                      # grubby underside
    g *= 1 - .10 * ss(.42, .30, z)                                                       # and lower legs / breeching
    g = light((g * 255,) * 3, n)[0] / 1.06
    return (g, g, g)


def wool_grey(p, cells=22, depth=.26):
    """Locks: cells ~5 cm (dark crevices between), crimp inside each lock, lighter weathered tips."""
    d, _ = mnoise.voronoi(V(p) * cells)
    edge = ss(.0, .35, d[1] - d[0])                     # 0 in a crevice, 1 in the middle of a lock
    crimp = .5 + .5 * math.sin(V(p).dot(V((0, 0, 1))) * 260 + nz(p, 30) * 8)
    g = .86 - depth + depth * edge + .06 * crimp + .07 * (nz(p, 70) - .5)
    return min(1.0, g)


REG = []; SEGPOS = {}; X_HOOF = .088


def paint_object(ob, mat_index, res, painter, scale=1.0):
    """Rasterise one material slot of ob in its rest pose (Sheep_Base space = ob coords / scale)."""
    global REG, SEGPOS
    me = ob.data; REG = [a.value for a in me.attributes['region'].data]
    names = seg_names(me); first = {}
    for i, s in enumerate(names):
        if s.startswith('Horn'): first.setdefault(s, i)
    SEGPOS = {p.index: (min(p.vertices) - first[names[p.vertices[0]]]) // 8
              for p in me.polygons if REG[p.index] == RID['horn']}
    coords = [v.co / scale for v in me.vertices]
    def seg_of(poly): return names[poly.vertices[0]]
    return raster(ob, lambda q: q.material_index == mat_index, res, lambda p, n, poly: painter(p, n, poly, seg_of(poly)), coords)


# ---------------------------------------------------------------- carcass pose (rigid FK on the seg labels, rest pivots)
# (moved segments, joint segment whose proximal ring is the pivot, degrees about +X: + swings a down-pointing limb back)
def carcass_pose_spec():
    out = []
    for sd in ('.L', '.R'):
        F = ['UpperArm', 'Forearm', 'Cannon', 'Hoof']; H = ['Thigh', 'Shin', 'HindCannon', 'HindHoof']
        out += [([s + sd for s in F], 'UpperArm' + sd, -42), ([s + sd for s in F[1:]], 'Forearm' + sd, -40),
                ([s + sd for s in F[2:]], 'Cannon' + sd, -4),
                ([s + sd for s in H], 'Thigh' + sd, 48), ([s + sd for s in H[2:]], 'HindCannon' + sd, 34)]
    head = ['Neck', 'Head', 'Jaw', 'Ear.L', 'Ear.R', 'Horn.L', 'Horn.R']
    out += [(head, 'Neck', 38), (head[1:], 'Head', -52), (['Tail1', 'Tail2'], 'Tail1', 68)]
    return out


def joint_rings(base):
    """seg -> indices of its proximal ring (its verts that share an edge with a vert of another, earlier segment)."""
    me = base.data; names = seg_names(me); nb = {}
    for e in me.edges:
        a, b = e.vertices; nb.setdefault(a, set()).add(b); nb.setdefault(b, set()).add(a)
    return names, nb


def pose_coords(base, coords, spec=None):
    """Applies the carcass pose to coords (any variant with base topology). Pivots come from base's rest shape."""
    from mathutils import Matrix
    names, nb = joint_rings(base); rest = [v.co.copy() for v in base.data.vertices]
    out = [V(c) for c in coords]; R = {}   # world rotation accumulated per vertex, for the pivots of later joints
    piv_now = lambda idx: sum((out[i] for i in idx), V()) / len(idx)
    for segs, joint, deg in (spec or carcass_pose_spec()):
        moved = [i for i, n in enumerate(names) if n in segs]
        if not moved: continue
        ring = [i for i in moved if names[i] == joint and any(names[j] not in segs for j in nb.get(i, ()))]
        if not ring: ring = [i for i in moved if names[i] == joint]
        p = piv_now(ring); rs = set(ring)
        for i in moved:
            M = Matrix.Rotation(math.radians(deg * (.5 if i in rs else 1)), 3, 'X')
            out[i] = p + M @ (out[i] - p)
    return out


# ---------------------------------------------------------------- hides and wool items
def skin_rows(base, scale=1.0):
    """Pelt outline from the animal's own rings: (x along the back from the neck, half the ring girth, 0), neck to rump.
    The skin is opened along the belly, so its width is the full girth (shrunk 8% as a drying hide)."""
    me = base.data; rows = []; x = 0; prev = None; RG = rings_of(me)
    for k in SKIN_RINGS:
        P = [me.vertices[i].co for i in RG[k]]; n = len(P)
        girth = sum((P[i] - P[(i + 1) % n]).length for i in range(n))
        top = P[0]
        if prev is not None: x += (top - prev).length
        prev = top; rows.append((x, girth / 2 * .92, 0))
    return rows


def paint_wool_item(p, n, poly, seg):
    """Loose wool (fleece, tufts, hide): the same crimped locks, no body-position shading."""
    g = wool_grey(p)
    g *= 1 - .12 * ss(0, -.8, n[2])
    g = light((g * 255,) * 3, n)[0] / 1.06
    return (g, g, g)


# ---------------------------------------------------------------- construction (each step: B = Build(name) ... B.done())
SKIN_RINGS = ['N2', 'N1', 'T8', 'T7', 'T6', 'T5', 'T4', 'T3', 'T2', 'T1', 'T0']   # pelt outline, neck to rump


class Build:
    """Open a base mesh as bmesh with its named rings; done() writes it back (rings kept as vertex indices)."""
    def __init__(self, name, N=16, fresh=False):
        me = bpy.data.meshes.get(name)
        if fresh and me: bpy.data.meshes.remove(me); me = None
        me = me or bpy.data.meshes.new(name)
        ob = bpy.data.objects.get(name)
        if not ob:
            ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
        ob.data = me
        self.ob, self.me = ob, me
        self.bm = bm = bmesh.new(); bm.from_mesh(me)
        self.rl = bm.faces.layers.int.get('region') or bm.faces.layers.int.new('region')
        self.sl = bm.verts.layers.int.get('seg') or bm.verts.layers.int.new('seg')
        bm.verts.ensure_lookup_table()
        self.N = me.get('N', N)
        self.R = {k: [bm.verts[i] for i in v] for k, v in me['rings'].items()} if 'rings' in me else {}

    def vert(self, p, seg):
        v = self.bm.verts.new(V(p)); v[self.sl] = SEG.index(seg); return v

    def face(self, vs, reg):
        f = self.bm.faces.new(vs); f[self.rl] = RID[reg]; return f

    def ring_pos(self, y, z, w, hu, hd, t=(0, -1, 0), p=.9, offs=None, x=0, n=None):
        n = n or self.N; t = V(t).normalized(); X = V((1, 0, 0)); up = X.cross(t).normalized()
        if up.z < 0: up = -up
        out = []
        for j in range(n):
            a = 2 * math.pi * j / n; s, co = math.sin(a), math.cos(a)
            h = (hu if co > 0 else hd) * math.copysign(abs(co) ** p, co)
            pos = V((x, y, z)) + X * w * math.copysign(abs(s) ** p, s) + up * h
            k = min(j, n - j)
            if offs and k in offs:
                o = V(offs[k]); o.x = -o.x if j > n // 2 else o.x; pos += o
            out.append(pos)
        return out

    def ring(self, name, y, z, w, hu, hd, seg, **kw):
        self.R[name] = [self.vert(p, seg) for p in self.ring_pos(y, z, w, hu, hd, **kw)]; return self.R[name]

    def reshape(self, name, y, z, w, hu, hd, **kw):
        for v, p in zip(self.R[name], self.ring_pos(y, z, w, hu, hd, n=len(self.R[name]), **kw)): v.co = p

    def bridge(self, a, b, reg, skip=()):
        a = self.R[a] if isinstance(a, str) else a; b = self.R[b] if isinstance(b, str) else b
        for i in range(len(a)):
            if i not in skip: self.face([a[i], a[(i + 1) % len(a)], b[(i + 1) % len(a)], b[i]], reg)

    def cap(self, r, c, reg, seg):
        r = self.R[r] if isinstance(r, str) else r; cv = self.vert(c, seg)
        for i in range(len(r)): self.face([r[i], r[(i + 1) % len(r)], cv], reg)
        return cv

    def quadloop(self, a, b, js):
        ra, rb = self.R[a], self.R[b]; n = len(ra); j0, j1 = js[0], js[-1] + 1
        return [ra[j % n] for j in range(j0, j1 + 1)] + [rb[j % n] for j in range(j1, j0 - 1, -1)]

    def loft(self, base, specs, hint=V((1, 0, 0)), centre=None, names=None):
        """specs: (centre, tangent, ru, rv, region, seg[, [(direction, metres), ...] bumps]).
        A bump pushes the ring's vertices that face `direction` (world) outwards along it: point of hock, carpus,
        fetlock, elbow. Rings keep the base loop's angular layout (parallel-transported frame)."""
        c0 = sum((b.co for b in base), V()) / len(base); nrm = V()
        for i in range(len(base)): nrm += (base[i].co - c0).cross(base[(i + 1) % len(base)].co - c0)
        t0 = nrm.normalized(); ref = centre if centre is not None else V((0, c0.y, .5))
        if t0.dot(c0 - ref) < 0: t0 = -t0
        u0 = (hint - t0 * hint.dot(t0)).normalized(); v0 = t0.cross(u0)
        angs = [math.atan2((b.co - c0).dot(v0), (b.co - c0).dot(u0)) for b in base]
        prev = base; out = []
        for k, sp in enumerate(specs):
            c, t, ru, rv, reg, seg = sp[:6]; bumps = sp[6] if len(sp) > 6 else ()
            t = V(t).normalized(); u = (hint - t * hint.dot(t)).normalized(); v = t.cross(u)
            r = []
            for i, a in enumerate(angs):
                p = V(c) + u * ru * math.cos(a) + v * rv * math.sin(a)
                rad = (p - V(c)).normalized()
                for d, amt in bumps:
                    d = V(d).normalized(); p += d * amt * max(0, rad.dot(d)) ** 2
                r.append(self.vert(p, seg))
            self.bridge(prev, r, reg); prev = r; out.append(r)
            if names: self.R[names[k]] = r
        return out

    def done(self, flat=True):
        bm = self.bm
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        bm.verts.index_update()
        rings = {k: [v.index for v in vs] for k, vs in self.R.items() if all(v.is_valid for v in vs)}
        bm.to_mesh(self.me); bm.free()
        self.me['rings'] = rings; self.me['N'] = self.N
        for p in self.me.polygons: p.use_smooth = not flat
        return self.ob


def wool_lump(name, size, subdiv, seed, tint, roll=False, coll='Items'):
    """Harvested wool: a lumpy icosphere settled on the ground (roll=True: a rolled fleece), own dyeable material."""
    old = bpy.data.objects.get(name)
    if old: bpy.data.objects.remove(old)
    me = bpy.data.meshes.get(name) or bpy.data.meshes.new(name); bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=.5)
    for v in bm.verts:
        d = v.co.normalized(); q = v.co * 4 + V((seed, 0, 0))
        k = .85 + .25 * mnoise.noise(q) + .10 * mnoise.noise(q * 3.3)
        if roll: k *= 1 + .06 * math.sin(math.atan2(d.z, d.y) * 3 + d.x * 4)
        v.co = V((d.x * size[0], d.y * size[1], d.z * size[2])) * k
        if v.co.z < -size[2] * .35: v.co.z = -size[2] * .35 + (v.co.z + size[2] * .35) * .15
    lo = min(v.co.z for v in bm.verts)
    for v in bm.verts: v.co.z -= lo
    me.materials.clear(); bm.to_mesh(me); bm.free()
    for u in list(me.uv_layers): me.uv_layers.remove(u)
    o = bpy.data.objects.new(name, me); bpy.data.collections[coll].objects.link(o)
    for p in me.polygons: p.use_smooth = False
    r = unwrap(o, lambda p: True)
    return o, r


def inside_count(ob, root_r=.06):
    """Horn vertices inside the rest of the (closed) mesh, by ray parity, skipping the part seated in the skull
    (within root_r of the roots that build_horns stores in mesh['horn_roots'])."""
    from mathutils.bvhtree import BVHTree
    me = ob.data; reg = [a.value for a in me.attributes['region'].data]; names = seg_names(me)
    rest = [list(p.vertices) for p in me.polygons if reg[p.index] != RID['horn']]
    co = [v.co.copy() for v in me.vertices]; body = BVHTree.FromPolygons(co, rest)
    bad = []
    for side in ('Horn.L', 'Horn.R'):
        roots = [V(r) for r in me.get('horn_roots', [])]
        hv = [i for i, n in enumerate(names) if n == side and all((co[i] - r).length > root_r for r in roots)]
        for i in hv:
            votes = 0
            for d in (V((1, .1, .05)), V((-1, .07, .1)), V((.05, 1, .1)), V((.1, -.05, 1))):
                hits, o = 0, co[i]
                while True:
                    h = body.ray_cast(o, d.normalized())
                    if h[0] is None: break
                    hits += 1; o = h[0] + d.normalized() * 1e-4
                votes += hits % 2
            if votes >= 3: bad.append(i)
    return bad


def clear_wool_under_horns(ob, base, radius=.07, keep=.012, rounds=12):
    """Pulls the fleece back (towards the skin of `base`) wherever a horn vertex is still inside it, a few
    centimetres around it, until no horn vertex is inside the wool. Returns how many remain (0 when done)."""
    me = ob.data; rest = [v.co.copy() for v in base.data.vertices]
    wool = [a.value for a in me.attributes['wool'].data]
    wv = [i for i, t in enumerate(wool) if t > 0]
    for _ in range(rounds):
        bad = inside_count(ob)
        if not bad: return 0
        hc = [me.vertices[i].co.copy() for i in bad]
        for i in wv:
            c = me.vertices[i].co
            d = min((c - h).length for h in hc)
            if d < radius:
                f = .55 + .45 * ss(0, radius, d)          # strongest right under the horn
                me.vertices[i].co = rest[i] + (c - rest[i]) * f
    return len(inside_count(ob))


# ---------------------------------------------------------------- injury regions (human convention: R = (part + 1) * 40)
PART = {'Head': 0, 'Torso': 1, 'ForelegL': 2, 'ForelegR': 3, 'HindLegL': 4, 'HindLegR': 5}


def part_of(seg):
    b, _, sd = seg.partition('.')
    if b in ('Head', 'Jaw', 'Ear', 'Horn'): return 'Head'
    if b in ('UpperArm', 'Forearm', 'Cannon', 'Hoof'): return 'Foreleg' + sd
    if b in ('Thigh', 'Shin', 'HindCannon', 'HindHoof'): return 'HindLeg' + sd
    return 'Torso'


def _poly_part(names, poly):
    from collections import Counter
    return Counter(part_of(names[i]) for i in poly.vertices).most_common(1)[0][0]


def regions(ob, mi, res, path):
    """Region index map for material slot mi, matching its UVs; exact bytes (no dither)."""
    import numpy as np, os
    names = seg_names(ob.data)
    img = raster(ob, lambda q: q.material_index == mi, res, lambda p, n, poly: ((PART[_poly_part(names, poly)] + 1) * 40, 0, 0))
    img[..., 0] = np.clip(np.round(img[..., 0] / 40) * 40, 0, 240); img[..., 1:] = 0
    return save_png(os.path.basename(path)[:-4], img, path)


def injury_colors(ob):
    """The same regions as the face-corner colour 'injury_region', which the FBX carries."""
    me = ob.data; names = seg_names(me)
    ca = me.color_attributes.get('injury_region') or me.color_attributes.new('injury_region', 'BYTE_COLOR', 'CORNER')
    for p in me.polygons:
        r = (PART[_poly_part(names, p)] + 1) * 40 / 255
        for li in p.loop_indices: ca.data[li].color_srgb = (r, 0, 0, 1)
    me.color_attributes.active_color = ca


# ---------------------------------------------------------------- limb roots on the body surface
def seat_limb_root(ob, ring, inset=.55, lift=.006):
    """Moves a limb's top ring (e.g. 'F0.L') onto the torso surface, inset inside the patch of junction faces that
    joins it to the torso, so the limb grows out of the body side instead of standing off it in a fold. Topology,
    ring indices and seg labels are unchanged."""
    from mathutils.bvhtree import BVHTree
    me = ob.data; R = rings_of(me); top = R[ring]; n = len(top); tops = set(top)
    # junction faces: the quads that hold an edge of the top ring and two torso verts
    limb = {i for k, v in R.items() if k != ring and k[0] == ring[0] and k[-2:] == ring[-2:] for i in v}   # F1.L, F2.L ...
    side = {}
    for p in me.polygons:
        vs = list(p.vertices); inn = [i for i in vs if i in tops]
        if len(inn) == 2 and len(vs) == 4 and not limb & set(vs):
            a, b = (top.index(i) for i in inn)
            if (b - a) % n != 1: a, b = b, a
            side[a] = [i for i in vs if i not in tops]
    bnd = {i for v in side.values() for i in v}
    # fill the hole with the plain torso strip between the boundary rings (the skin as if no limb were there)
    by_ring = {k: {j: i for j, i in enumerate(v) if i in bnd} for k, v in R.items() if k != ring}
    rk = sorted(by_ring, key=lambda k: -len(by_ring[k]))[:2]   # a vertex can sit in several rings: take the two that hold most of the boundary
    js = sorted(set(by_ring[rk[0]]) & set(by_ring[rk[1]]))
    co = [v.co.copy() for v in me.vertices]
    quads = [[by_ring[rk[0]][j], by_ring[rk[0]][j + 1], by_ring[rk[1]][j + 1], by_ring[rk[1]][j]] for j in js[:-1]]
    surf = BVHTree.FromPolygons(co, quads)
    pc = sum((co[i] for i in bnd), V()) / len(bnd)
    pc, nc, _, _ = surf.find_nearest(pc)
    axis = sum((co[i] for i in R[rk[0]]), V()) / len(R[rk[0]])
    if nc.dot(pc - axis) < 0: nc = -nc                  # outward
    for j in range(n):
        A, B = side[j]                       # torso verts beside top[j] .. top[j+1]; top[j] sits between side[j-1] and side[j]
        PA, PB = side[(j - 1) % n]
        m = (co[PA] + co[PB] + co[A] + co[B]) / 4
        q = pc + (m - pc) * inset
        s, sn, _, _ = surf.find_nearest(q)
        if sn.dot(nc) < 0: sn = -sn
        me.vertices[top[j]].co = s + sn * lift
    me.update()


def fix_forelegs(ob, inset=.9, elbow=(.92, .85)):
    """Front-body fix: each foreleg's top ring seated on the chest (no fold at the armpit), the elbow ring pulled in
    round its centre (x, y factors) so the point of the elbow no longer stands off as a fin. Run once per base."""
    me = ob.data; R = rings_of(me)
    for s in ('.L', '.R'):
        seat_limb_root(ob, 'F0' + s, inset)
        ring = R['F1' + s]; c = sum((me.vertices[i].co for i in ring), V()) / len(ring)
        for i in ring:
            d = me.vertices[i].co - c
            me.vertices[i].co = c + V((d.x * elbow[0], d.y * elbow[1], d.z))
    me.update()


# ---------------------------------------------------------------- udder / scrotum grown out of the belly skin
BAGS = {   # centre (x, y), profile rings (depth below the belly, half-width x, half-length y), teat drop
    'Sheep_Base': ((0, .315), [(0, .030, .028), (-.022, .044, .042), (-.042, .040, .040), (-.054, .026, .028)], .018),
    'Sheep_RamBase': ((0, .455), [(0, .028, .026), (-.036, .042, .036), (-.072, .046, .040), (-.092, .030, .028)], 0)}


def integrate_bag(ob):
    """Replaces the separate closed udder / scrotum with one grown out of the belly: the 4 belly quads under it are
    inset (a skin rim that keeps its wool), then extruded down through the bag profile. Teats are the bottom ring's
    side points pulled down. One manifold piece with the body. New verts are appended, so ring indices stay valid."""
    from mathutils.bvhtree import BVHTree
    (cx, cy), rings, teat = BAGS[ob.name]
    me = ob.data; bm = bmesh.new(); bm.from_mesh(me)
    sl = bm.verts.layers.int['seg']; rl = bm.faces.layers.int['region']
    old = [v for v in bm.verts if v.link_faces and all(f[rl] == RID['udder'] for f in v.link_faces)]
    bmesh.ops.delete(bm, geom=old, context='VERTS')
    bm.verts.ensure_lookup_table(); bm.faces.ensure_lookup_table()
    tree = BVHTree.FromBMesh(bm)
    hit = tree.ray_cast(V((cx, cy, 2)), V((0, 0, -1)))
    loc, nrm, fi, _ = tree.ray_cast(V((cx, cy, hit[0].z - .01)), V((0, 0, -1)))   # underside of the belly
    f0 = bm.faces[fi]; v0 = min(f0.verts, key=lambda v: (v.co - loc).length)
    region = list(v0.link_faces); zb = loc.z
    def ellipse(v, rx, ry, z):
        d = V((v.co.x - cx, v.co.y - cy)); a = math.atan2(d.y / ry, d.x / rx) if d.length > 1e-6 else 0
        v.co = V((cx + rx * math.cos(a), cy + ry * math.sin(a), z))
    def bound(fs):
        S = set(fs); return [v for v in {v for f in fs for v in f.verts} if any(g not in S for e in v.link_edges for g in e.link_faces)]
    res = bmesh.ops.inset_region(bm, faces=region, thickness=.01, depth=0)
    for f in res['faces']: f[rl] = RID['body']                       # the rim stays belly skin (woolly)
    for v in bound(region): ellipse(v, rings[0][1], rings[0][2], zb)
    bag = set(bound(region))
    for v in {v for f in region for v in f.verts} - set(bound(region)): v.co = V((cx, cy, zb - .004)); v[sl] = SEG.index('Pelvis')
    for dz, rx, ry in rings[1:]:
        ext = bmesh.ops.extrude_face_region(bm, geom=region)
        bmesh.ops.delete(bm, geom=region, context='FACES')           # the op keeps the originals here: drop them
        region = [g for g in ext['geom'] if isinstance(g, bmesh.types.BMFace)]
        B = bound(region)
        for v in B: ellipse(v, rx, ry, zb + dz); v[sl] = SEG.index('Pelvis')
        for v in {v for f in region for v in f.verts} - set(B): v.co = V((cx, cy, zb + dz - .006))
        bag = {v for v in bag if v.is_valid} | {v for f in region for v in f.verts}
    for f in {f for v in bag for f in v.link_faces}:
        if all(v in bag for v in f.verts): f[rl] = RID['udder']
    if teat:
        B = bound(region)
        for s in (1, -1):
            t = max(B, key=lambda v: s * (v.co.x - cx)); t.co += V((-s * .004, 0, -teat))
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(me); bm.free()
    for p in me.polygons: p.use_smooth = False
    me.update()
