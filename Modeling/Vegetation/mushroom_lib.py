# PRIMAL Age I mushrooms: six silhouette families on ONE shared UV layout, so any colour x pattern texture fits any shape.
# Load into the live Blender (MCP) with  exec(open(r'D:\Vibecoded\OldGame\Modeling\Vegetation\mushroom_lib.py').read())
# then build one model per call (see MUSHROOMS.md for the per-model specs and the texture/material contract).
#
# UV layout (64 x 64 px texture, square texels ~4 mm on a 12 cm cap, like the item atlas):
#   cap  = u 0-.5, v .5-1   radial: apex at the tile centre, rim at the tile edge (rings/spirals read round the cap)
#   gill = u .5-1, v .5-1   radial: rim at the edge, stem at the centre (the underside)
#   stem = u 0-.5, v 0-.5   u round the stem, v base -> top
#   acc  = u .5-1, v 0-.5   accent: the ONLY emissive tile (orbs, crystal tips, glow beads). Ordinary families never use it.
import bpy, bmesh, math, random, os
import numpy as np
from mathutils import Vector as V, Matrix as M

ROOT = r'D:\Vibecoded\OldGame\Modeling\Vegetation\Mushrooms'
TEX = os.path.join(ROOT, 'tex')
OUT = r'D:\Vibecoded\OldGame\Assets\Primal\Resources\Vegetation\Mushrooms'
S = 64
TILES = {'cap': (0, .5), 'gill': (.5, .5), 'stem': (0, 0), 'acc': (.5, 0)}
TAU = math.tau
SCN_NAME = 'Mushrooms'   # build in our own scene: other sessions may be driving the window's scene
SCN = bpy.data.scenes.get(SCN_NAME) or bpy.data.scenes.new(SCN_NAME)

# ---------------------------------------------------------------- textures

COLORS = {  # cap, pattern, gill, stem, accent (sRGB). Category is meaning only: shape stays the classifier.
    'red':    ((.70, .15, .12), (.96, .89, .76), (.92, .80, .72), (.90, .82, .72), (1.0, .38, .26)),
    'blue':   ((.18, .34, .70), (.76, .88, .98), (.68, .76, .88), (.78, .84, .92), (.35, .78, 1.0)),
    'purple': ((.44, .19, .58), (.88, .72, .96), (.72, .60, .80), (.84, .76, .88), (.86, .45, 1.0)),
    'green':  ((.29, .52, .19), (.82, .92, .56), (.74, .82, .60), (.82, .86, .70), (.55, 1.0, .35)),
    'orange': ((.88, .44, .09), (1.0, .86, .42), (.95, .78, .55), (.93, .81, .62), (1.0, .66, .16)),
    'black':  ((.11, .10, .11), (.56, .54, .52), (.26, .23, .23), (.30, .28, .28), (.92, .16, .14)),
    'white':  ((.92, .90, .86), (.62, .70, .82), (.88, .86, .82), (.95, .94, .90), (.88, .96, 1.0)),
    'brown':  ((.50, .32, .18), (.80, .64, .44), (.80, .70, .58), (.86, .80, .68), (.98, .76, .44)),
}
PATTERNS = ('plain', 'speckled', 'ringed', 'striped', 'spiral', 'cracked', 'glowing')


def _spots(rs, n, w, h, rmin, rmax, keep=lambda x, y: True):
    out = []
    while len(out) < n:
        x, y = rs.uniform(0, w), rs.uniform(0, h)
        if keep(x, y): out.append((x, y, rs.uniform(rmin, rmax)))
    return out


def _voronoi_edges(xx, yy, seeds, wrap=None):
    d = []
    for sx, sy in seeds:
        dx = np.abs(xx - sx)
        if wrap: dx = np.minimum(dx, wrap - dx)
        d.append(np.hypot(dx, yy - sy))
    d = np.sort(np.stack(d), axis=0)
    return d[1] - d[0]


def pattern_masks(pattern):
    """(cap mask, stem mask, cap glow, stem glow) for a 32 px tile. Seeded per pattern, so every colour gets the same marks."""
    h = S // 2
    rs = np.random.RandomState(PATTERNS.index(pattern) * 31 + 5)
    yy, xx = np.mgrid[0:h, 0:h] + .5
    dx, dy = xx - h / 2, yy - h / 2
    r, a = np.hypot(dx, dy) / (h / 2), np.arctan2(dy, dx)
    z = np.zeros((h, h), bool)
    cap, stem = z.copy(), z.copy()
    if pattern == 'speckled':
        for x, y, s in _spots(rs, 15, h, h, .8, 1.9, lambda x, y: .18 < math.hypot(x - h / 2, y - h / 2) / (h / 2) < .9):
            cap |= np.hypot(xx - x, yy - y) < s
        for x, y, s in _spots(rs, 12, h, h, .6, 1.2): stem |= np.hypot(np.minimum(abs(xx - x), h - abs(xx - x)), yy - y) < s
    elif pattern == 'ringed':
        cap = (np.abs(((r + .02) * 3.3) % 1 - .5) < .15) & (r > .2) & (r < .97)
        stem = (yy % 8) < 2
    elif pattern == 'striped':
        cap = ((a * 9 / TAU) % 1 < .3) & (r > .22)
        stem = (xx % 8) < 2.2
    elif pattern == 'spiral':
        cap = (((r * 2.4 - a * 2 / TAU) % 1) < .34) & (r > .07)
        stem = ((xx + yy) % 11) < 3
    elif pattern == 'cracked':
        seeds = [(rs.uniform(0, h), rs.uniform(0, h)) for _ in range(13)]
        cap = (_voronoi_edges(xx, yy, seeds) < 1.15) & (r > .16) & (r < .96)
        seeds = [(rs.uniform(0, h), rs.uniform(0, h)) for _ in range(10)]
        stem = _voronoi_edges(xx, yy, seeds, wrap=h) < 1.0
    elif pattern == 'glowing':
        for x, y, s in _spots(rs, 9, h, h, 1.2, 2.3, lambda x, y: .2 < math.hypot(x - h / 2, y - h / 2) / (h / 2) < .78):
            cap |= np.hypot(xx - x, yy - y) < s
        cap |= (r > .86) & (r < .98)
        for x, y, s in _spots(rs, 7, h, h, .8, 1.4): stem |= np.hypot(np.minimum(abs(xx - x), h - abs(xx - x)), yy - y) < s
        return cap, stem, cap, stem
    return cap, stem, z, z


def paint(color, pattern):
    """RGB (S, S, 3) and emission mask (S, S) for one colour x pattern. Rows run bottom -> top like Blender pixels."""
    capc, patc, gillc, stemc, accc = (np.array(c, float) for c in COLORS[color])
    h = S // 2
    rs = np.random.RandomState(99)                        # the same grain under every colour and pattern
    yy, xx = np.mgrid[0:h, 0:h] + .5
    dx, dy = xx - h / 2, yy - h / 2
    r, a = np.hypot(dx, dy) / (h / 2), np.arctan2(dy, dx)
    grain = lambda j: (1 + j * rs.uniform(-1, 1, (h, h)))[..., None]
    capm, stemm, capg, stemg = pattern_masks(pattern)
    glow = pattern == 'glowing'
    img, emit = np.zeros((S, S, 3)), np.zeros((S, S))
    # cap: lighter crown, darker rim, then the marks
    base = capc * (1.1 - .28 * np.clip(r, 0, 1))[..., None] * grain(.05)
    if glow: base *= .62
    mark = accc if glow else (stemc * .9 if pattern == 'cracked' else patc)
    cap = np.where(capm[..., None], mark * grain(.04), base)
    if pattern == 'cracked': cap = np.where(capm[..., None], cap, base * 1.0)
    img[h:, :h] = cap; emit[h:, :h] = capg
    # gills: dense radial lamellae, darker where they meet the stem
    lam = ((a * 26 / TAU) % 1) < .45
    gill = gillc * np.where(lam, .78, 1.0)[..., None] * (.75 + .25 * np.clip(r, 0, 1))[..., None] * grain(.03)
    if glow: gill = np.where(lam[..., None] & (r[..., None] > .5), gill * .7 + accc * .3, gill)
    img[h:, h:] = gill
    # stem: faint length fibres, darker foot, then the marks
    fib = np.where((xx % 5) < 1, .93, 1.0)[..., None]
    stem = stemc * fib * (.82 + .18 * np.clip(yy / h * 1.6, 0, 1))[..., None] * grain(.04)
    smark = accc if glow else (capc if pattern in ('ringed', 'striped', 'spiral') else (capc * .7 + stemc * .3 if pattern == 'cracked' else patc * .9 + capc * .1))
    img[:h, :h] = np.where(stemm[..., None], smark * grain(.03), stem); emit[:h, :h] = stemg
    # accent: a bright core fading to the accent colour (always emissive)
    acc = accc * (.8 + .2 * np.clip(1 - r, 0, 1))[..., None] + (1 - accc) * np.clip(1 - r * 1.6, 0, 1)[..., None] * .35
    img[:h, h:] = acc; emit[:h, h:] = 1
    img = np.round(np.clip(img, 0, 1) * 31) / 31        # PS1 15-bit colour
    return img, emit


def save_png(path, rgb, alpha=None):
    name = os.path.basename(path)
    im = bpy.data.images.get(name) or bpy.data.images.new(name, rgb.shape[1], rgb.shape[0], alpha=True)
    if tuple(im.size) != (rgb.shape[1], rgb.shape[0]): im.scale(rgb.shape[1], rgb.shape[0])
    px = np.ones((rgb.shape[0], rgb.shape[1], 4)); px[..., :3] = rgb if rgb.ndim == 3 else rgb[..., None]
    if alpha is not None: px[..., 3] = alpha
    im.pixels.foreach_set(px.astype(np.float32).ravel())
    im.filepath_raw = path; im.file_format = 'PNG'; im.save()
    return im


def paint_all():
    """56 albedo PNGs (mush_<colour>_<pattern>.png), 7 emission masks (mush_emit_<pattern>.png) and two contact sheets."""
    os.makedirs(TEX, exist_ok=True)
    sheet = np.zeros((S * len(PATTERNS), S * len(COLORS), 3))
    for j, pat in enumerate(PATTERNS):
        for i, col in enumerate(COLORS):
            rgb, emit = paint(col, pat)
            save_png(os.path.join(TEX, 'mush_%s_%s.png' % (col, pat)), rgb)
            sheet[(len(PATTERNS) - 1 - j) * S:(len(PATTERNS) - j) * S, i * S:(i + 1) * S] = rgb
        save_png(os.path.join(TEX, 'mush_emit_%s.png' % pat), emit)
    save_png(os.path.join(ROOT, 'mushroom_texture_sheet.png'), sheet)
    for im in [i for i in bpy.data.images if i.name.startswith('mush_') and i.users == 0]: bpy.data.images.remove(im)


# ---------------------------------------------------------------- materials

def mat(color='brown', pattern='plain'):
    """One modular material: albedo + emission mask, both swappable. Emission = albedo x mask (only acc and 'glowing' marks)."""
    name = 'mush_%s_%s' % (color, pattern)
    m = bpy.data.materials.get(name)
    if m: return m
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; bsdf = next(n for n in nt.nodes if n.type == 'BSDF_PRINCIPLED')
    def tex(fname, data=False):
        n = nt.nodes.new('ShaderNodeTexImage'); n.interpolation = 'Closest'
        p = os.path.join(TEX, fname)
        n.image = bpy.data.images.get(fname) or bpy.data.images.load(p, check_existing=True)
        if data: n.image.colorspace_settings.is_data = True
        return n
    alb, emi = tex(name + '.png'), tex('mush_emit_%s.png' % pattern, True)
    mul = nt.nodes.new('ShaderNodeVectorMath'); mul.operation = 'MULTIPLY'
    nt.links.new(alb.outputs[0], bsdf.inputs['Base Color'])
    nt.links.new(alb.outputs[0], mul.inputs[0]); nt.links.new(emi.outputs[0], mul.inputs[1])
    nt.links.new(mul.outputs[0], bsdf.inputs['Emission Color'])
    bsdf.inputs['Emission Strength'].default_value = 1.2; bsdf.inputs['Roughness'].default_value = .85
    return m


# ---------------------------------------------------------------- geometry

def tuv(tile, u, v):
    x0, y0 = TILES[tile]; e = .6 / S
    return (x0 + e + min(max(u, 0), 1) * (.5 - 2 * e), y0 + e + min(max(v, 0), 1) * (.5 - 2 * e))


def radial(tile, r, a):
    return tuv(tile, .5 + .5 * r * math.cos(a), .5 + .5 * r * math.sin(a))


def frame(at=(0, 0, 0), up=(0, 0, 1), spin=0.0):
    up = V(up).normalized()
    return M.Translation(V(at)) @ V((0, 0, 1)).rotation_difference(up).to_matrix().to_4x4() @ M.Rotation(spin, 4, 'Z')


def collection(name, parent=None):
    c = bpy.data.collections.get(name) or bpy.data.collections.new(name)
    p = SCN.collection if parent is None else parent
    if c.name not in p.children: p.children.link(c)
    return c


class Model:
    """with Model(name, at, coll) as m: build. Re-running replaces the mesh only, so object moves in the viewport survive."""
    def __init__(self, name, at=(0, 0, 0), coll='Mushrooms', material=None):
        self.name, self.at, self.coll, self.material = name, at, coll, material

    def __enter__(self):
        self.bm = bmesh.new(); self.uv = self.bm.loops.layers.uv.verify(); return self

    def __exit__(self, kind, *a):
        if kind: self.bm.free(); return
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=1e-5)
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        me = bpy.data.meshes.new(self.name); self.bm.to_mesh(me); self.bm.free()
        for p in me.polygons: p.use_smooth = True
        me.materials.append(self.material or mat())
        o = bpy.data.objects.get(self.name)
        if o:
            old = o.data; o.data = me; bpy.data.meshes.remove(old); me.name = self.name
        else:
            o = bpy.data.objects.new(self.name, me); o.location = self.at
            (bpy.data.collections.get(self.coll) or collection(self.coll)).objects.link(o)
        me.calc_loop_triangles()
        cs = [v.co for v in me.vertices]
        print(self.name, 'tris', len(me.loop_triangles), 'size', [round(max(c[i] for c in cs) - min(c[i] for c in cs), 3) for i in range(3)],
              'zmin', round(min(c.z for c in cs), 3))
        self.obj = o

    def face(self, pts, uvs):
        vs = [self.bm.verts.new(p) for p in pts]
        try: f = self.bm.faces.new(vs)
        except ValueError: return
        for l, t in zip(f.loops, uvs): l[self.uv].uv = t


def cap(m, F, top, under=(), sides=10, warp=None, arc=None, cap_tile='cap', gill_tile='gill', crop=.97):
    """A surface of revolution placed by matrix F. `top` = [(r, z)] apex -> rim, `under` = [(r, z)] rim -> stem (gill side).
    warp(a, t) -> (radial scale, dz) bends each ring (t: 0 apex, 1 rim, 2 stem). arc=(a0, a1) leaves an open fan (brackets)
    whose two cut sides are closed flat."""
    prof = list(top) + list(under)
    nt = len(top)
    L = [0.0]
    for (r0, z0), (r1, z1) in zip(top, top[1:]): L.append(L[-1] + math.hypot(r1 - r0, z1 - z0))
    Lu = [0.0]
    for (r0, z0), (r1, z1) in zip(prof[nt - 1:], prof[nt:]): Lu.append(Lu[-1] + math.hypot(r1 - r0, z1 - z0))
    ts = [l / L[-1] for l in L] + [1 + l / max(Lu[-1], 1e-9) for l in Lu[1:]]
    closed = arc is None
    angs = [TAU * k / sides for k in range(sides + 1)] if closed else [arc[0] + (arc[1] - arc[0]) * k / sides for k in range(sides + 1)]

    def P(i, a):
        r, z = prof[i]; w = warp(a, ts[i]) if warp else (1, 0); s, dz = w[0], w[1]; a = a + (w[2] if len(w) > 2 else 0)   # optional 3rd value: swirl
        return F @ V((r * s * math.cos(a), r * s * math.sin(a), z + dz))

    rmax = max(r for r, z in prof)

    def UV(i, a, gill):
        t = ts[i]
        if not gill: return radial(cap_tile, t * crop, a)
        return radial(gill_tile, max(.18, 1 - (t - 1) * .82), a)

    for i in range(len(prof) - 1):
        gill = i >= nt - 1
        for k in range(sides):
            a0, a1 = angs[k], angs[k + 1]
            q = [(i, a0), (i, a1), (i + 1, a1), (i + 1, a0)]
            if prof[i][0] == 0: q = [(i, a0), (i + 1, a1), (i + 1, a0)]
            elif prof[i + 1][0] == 0: q = [(i, a0), (i, a1), (i + 1, a0)]
            m.face([P(j, a) for j, a in q], [UV(j, a, gill) for j, a in q])
    if not closed:
        for a, rev in ((angs[0], True), (angs[-1], False)):
            idx = list(range(len(prof)))
            if rev: idx.reverse()
            m.face([P(i, a) for i in idx], [tuv(gill_tile, .5 + .45 * prof[i][0] / rmax, .5 + prof[i][1] / rmax * .45) for i in idx])


def tube(m, path, radii, sides=6, tile='stem', squash=1.0, twist=0.0, ends=(True, False), closed=False, v_span=(0, 1), u_span=(0, 1)):
    """A tube through path (stems, spikes, horns, rings). Radius 0 collapses a ring to a point (a tip).
    squash flattens the section, twist turns it along the length (corkscrew ribs)."""
    n = len(path); rings, x = [], None
    L = [0.0]
    for p0, p1 in zip(path, path[1:]): L.append(L[-1] + (p1 - p0).length)
    for i, p in enumerate(path):
        if closed: d = (path[(i + 1) % n] - path[i - 1]).normalized()
        else: d = (path[min(i + 1, n - 1)] - path[max(i - 1, 0)]).normalized()
        x = (d.orthogonal() if x is None else x - d * x.dot(d)).normalized(); y = d.cross(x)
        tw = twist * i / max(n - 1, 1)
        ring = []
        for k in range(sides):
            a = TAU * k / sides + tw
            ring.append(p + (x * math.cos(a) + y * math.sin(a) * squash) * radii[i])
        rings.append(ring)
    segs = n if closed else n - 1
    for i in range(segs):
        j = (i + 1) % n
        v0 = v_span[0] + (v_span[1] - v_span[0]) * L[i] / L[-1]
        v1 = v_span[0] + (v_span[1] - v_span[0]) * (L[j] / L[-1] if j else 1)
        for k in range(sides):
            u0 = u_span[0] + (u_span[1] - u_span[0]) * k / sides; u1 = u_span[0] + (u_span[1] - u_span[0]) * (k + 1) / sides
            kk = (k + 1) % sides
            if radii[j] == 0:
                m.face([rings[i][k], rings[i][kk], rings[j][0]], [tuv(tile, u0, v0), tuv(tile, u1, v0), tuv(tile, (u0 + u1) / 2, v1)])
            elif radii[i] == 0:
                m.face([rings[i][0], rings[j][kk], rings[j][k]], [tuv(tile, (u0 + u1) / 2, v0), tuv(tile, u1, v1), tuv(tile, u0, v1)])
            else:
                m.face([rings[i][k], rings[i][kk], rings[j][kk], rings[j][k]], [tuv(tile, u0, v0), tuv(tile, u1, v0), tuv(tile, u1, v1), tuv(tile, u0, v1)])
    if closed: return rings
    for end, rv in ((0, True), (n - 1, False)):
        if not ends[0 if end == 0 else 1] or radii[end] == 0: continue
        ring = rings[end][::-1] if rv else rings[end]
        ks = list(range(sides))[::-1] if rv else list(range(sides))
        m.face(ring, [tuv(tile, .5 + .35 * math.cos(TAU * k / sides), .1 + .08 * math.sin(TAU * k / sides)) for k in ks])
    return rings


def orb(m, c, r, tile='acc', subdiv=1, stretch=(1, 1, 1)):
    """A small sphere (glow bead, puffball, crystal knob). UVs radial from the top."""
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1)
    for f in bm.faces:
        pts, uvs = [], []
        for v in f.verts:
            n = v.co.normalized()
            pts.append(V(c) + V((n.x * r * stretch[0], n.y * r * stretch[1], n.z * r * stretch[2])))
            uvs.append(radial(tile, math.acos(max(-1, min(1, n.z))) / math.pi * .97, math.atan2(n.y, n.x)))
        m.face(pts, uvs)
    bm.free()


def path(h, segs=4, lean=(0, 0), bow=(0, 0), helix=0.0, turns=0.0, base=(0, 0, 0), wob=0.0, seed=0, phase=0.0):
    """A stem centre line from base, h tall. lean = top offset (grows as t^1.6), bow = mid-height bulge, helix = corkscrew."""
    rnd = random.Random(seed); pts = []
    for i in range(segs + 1):
        t = i / segs
        x = lean[0] * t ** 1.6 + bow[0] * math.sin(math.pi * t)
        y = lean[1] * t ** 1.6 + bow[1] * math.sin(math.pi * t)
        hr = helix * min(1, t * 2.5)
        x += hr * math.cos(phase + TAU * turns * t); y += hr * math.sin(phase + TAU * turns * t)
        if 0 < i < segs: x += rnd.uniform(-wob, wob); y += rnd.uniform(-wob, wob)
        pts.append(V(base) + V((x, y, h * t)))
    return pts


def tip_dir(p, k=1):
    return (p[-1] - p[-1 - k]).normalized()


def wavy(n=5, amp=.15, dz=0.0, phase=0.0, rim_only=True, irregular=0.0, seed=0):
    """A warp: n lobes round the rim (radius x (1 +- amp)), the rim lifting/dropping by dz with the same lobes."""
    rnd = random.Random(seed); jit = [rnd.uniform(-1, 1) for _ in range(64)]
    def w(a, t):
        k = min(t, 1) if rim_only else 1
        j = jit[int((a % TAU) / TAU * 64) % 64] * irregular
        s = math.sin(n * a + phase)
        return 1 + (amp * s + j) * k ** 1.5, dz * s * k ** 2
    return w


# ---------------------------------------------------------------- export & review

def export(names, out=OUT, scene=None, items=False):
    """One FBX per object at the origin. Clusters: one FBX holding the separate mushroom objects under their empty.
    Runs in our scene's view layer, never the window's. items=True uses the Items convention (medical_items.py: a
    '<name>_origin' empty holds the mesh, no baked axis)."""
    os.makedirs(out, exist_ok=True)
    sc = scene or SCN; vl = sc.view_layers[0]
    for name in names:
        o = bpy.data.objects[name]; keep = o.location.copy(); o.location = (0, 0, 0)
        holder = None
        if items:
            holder = bpy.data.objects.new(name + '_origin', None); sc.collection.objects.link(holder); o.parent = holder
        objs = [o] + list(o.children_recursive) + ([holder] if holder else [])
        tmp = bpy.data.collections.new('_fbx_export'); sc.collection.children.link(tmp)   # selection does not reach a scene no window shows
        for x in objs: tmp.objects.link(x)
        shared = {x: x.data for x in objs if x.type == 'MESH' and x.data.users > 1}   # cluster members are linked duplicates
        for x, d in shared.items(): x.data = d.copy()
        try:
            with bpy.context.temp_override(scene=sc, view_layer=vl):
                bpy.ops.export_scene.fbx(filepath=os.path.join(out, name + ('' if name.endswith('_PS1') else '_PS1') + '.fbx'),
                                         collection=tmp.name, object_types={'MESH', 'EMPTY'}, apply_scale_options='FBX_SCALE_ALL',
                                         mesh_smooth_type='FACE', bake_space_transform=not items, bake_anim=False, path_mode='STRIP')
        finally:
            bpy.data.collections.remove(tmp)
            for x, d in shared.items():
                c = x.data; x.data = d; bpy.data.meshes.remove(c)
            if holder: o.parent = None; bpy.data.objects.remove(holder)
            o.location = keep


REVIEW = os.path.join(os.environ.get('TEMP', ROOT), 'mush_review')


def review(names, views=((0, -1, .25), (.6, -.8, .9)), out='review.png', size=(520, 340), silhouette=False, ortho=False, scene=None, _rad=None):
    """Renders the named objects (or collections) of our scene from each view, side by side, into REVIEW/out, without
    touching the window's scene. Workbench, textured (or flat black silhouettes on white)."""
    sc = scene or SCN
    objs = []
    for n in names:
        if n in bpy.data.collections: objs += [o for o in bpy.data.collections[n].all_objects if o.type == 'MESH']
        else: o = bpy.data.objects[n]; objs += [o] if o.type == 'MESH' else [x for x in o.children_recursive if x.type == 'MESH']
    W = lambda o: (W(o.parent) @ o.matrix_parent_inverse if o.parent else M()) @ o.matrix_basis   # matrix_world lags in a scene no window shows
    pts = [W(o) @ V(c) for o in objs for c in o.bound_box]
    lo = V([min(p[i] for p in pts) for i in range(3)]); hi = V([max(p[i] for p in pts) for i in range(3)])
    c = (lo + hi) / 2; rad = max((hi - lo).length / 2, .02)
    if _rad: rad = _rad * .9
    cam = bpy.data.objects.get('ReviewCam_M') or bpy.data.objects.new('ReviewCam_M', bpy.data.cameras.new('ReviewCam_M'))
    if cam.name not in sc.collection.objects: sc.collection.objects.link(cam)
    sc.camera = cam; cam.data.lens = 50; cam.data.type = 'ORTHO' if ortho else 'PERSP'; cam.data.ortho_scale = rad * 2.3
    cam.data.clip_start = .005
    hidden = {o: o.hide_render for o in sc.objects}
    for o in sc.objects: o.hide_render = o.type == 'MESH' and o not in objs
    r = sc.render; r.engine = 'BLENDER_WORKBENCH'; r.resolution_x, r.resolution_y = size; r.resolution_percentage = 100
    r.film_transparent = False
    sh = sc.display.shading
    sh.light = 'FLAT' if silhouette else 'STUDIO'; sh.color_type = 'SINGLE' if silhouette else 'TEXTURE'
    sh.single_color = (0, 0, 0); sh.background_type = 'VIEWPORT'
    sh.background_color = (1, 1, 1) if silhouette else (.32, .34, .3); sh.show_shadows = False; sh.show_cavity = False
    sc.display.render_aa = 'OFF'
    os.makedirs(REVIEW, exist_ok=True); tiles = []
    for k, d in enumerate(views):
        d = V(d).normalized(); cam.location = c + d * rad * (2.4 if ortho else 3.1)
        cam.rotation_euler = (c - cam.location).to_track_quat('-Z', 'Y').to_euler()
        r.filepath = os.path.join(REVIEW, '_v%d.png' % k)
        with bpy.context.temp_override(scene=sc):
            bpy.ops.render.render(write_still=True, scene=sc.name)
        im = bpy.data.images.load(r.filepath); a = np.array(im.pixels[:]).reshape(size[1], size[0], 4); bpy.data.images.remove(im)
        tiles.append(a[..., :3])
    for o, h in hidden.items(): o.hide_render = h
    p = os.path.join(REVIEW, out); save_png(p, np.concatenate(tiles, axis=1))
    im = bpy.data.images.get(os.path.basename(p))
    if im: bpy.data.images.remove(im)
    return p


def grid(names, views=((0, -1, .3), (.7, -.6, .8)), out='grid.png', cell=220, silhouette=False, scene=None, same_scale=True):
    """One cell per object (rows = views). same_scale frames every cell like the largest object, so sizes compare."""
    objs = []
    for n in names:
        if n in bpy.data.collections: objs += sorted((o.name for o in bpy.data.collections[n].objects if o.type in ('MESH', 'EMPTY') and not o.parent))
        else: objs.append(n)
    rows = []
    rad = None
    if same_scale:
        rad = max(max(V(c).length for o in [bpy.data.objects[n]] + list(bpy.data.objects[n].children_recursive) if o.type == 'MESH' for c in o.bound_box) for n in objs)
    for d in views:
        row = []
        for n in objs:
            p = review([n], views=(d,), out='_cell.png', size=(cell, cell), silhouette=silhouette, scene=scene, _rad=rad)
            im = bpy.data.images.load(p); row.append(np.array(im.pixels[:]).reshape(cell, cell, 4)[..., :3]); bpy.data.images.remove(im)
        rows.append(np.concatenate(row, axis=1))
    p = os.path.join(REVIEW, out); save_png(p, np.concatenate(rows[::-1], axis=0))
    im = bpy.data.images.get(os.path.basename(p))
    if im: bpy.data.images.remove(im)
    return p
