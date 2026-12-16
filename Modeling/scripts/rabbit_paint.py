# PRIMAL rabbit texture: same painter as paint.py (smart UV, painted by 3D position/normal/region,
# 4x4 ordered dither + 15-bit colour, Closest filtering). 128x128 like the cavepeople.
import bpy, math, builtins
import numpy as np
from mathutils import Vector as V

OUT = builtins._outdir
K = builtins._rabbit['K']
ob = bpy.data.objects['Rabbit']; me = ob.data
for o in bpy.context.view_layer.objects: o.select_set(o == ob)
bpy.context.view_layer.objects.active = ob
if bpy.context.object.mode != 'OBJECT': bpy.ops.object.mode_set(mode='OBJECT')


def texel_density(o):
    """texels per metre over the body (head excluded: the cavepeople's faces get extra texels)"""
    m = o.data; uv = m.uv_layers.active.data; rg = m.attributes['region'].data
    img = next(n.image for n in o.data.materials[0].node_tree.nodes if n.type == 'TEX_IMAGE')
    a3 = a2 = 0.0
    for p in m.polygons:
        if rg[p.index].value == 1: continue
        u = [uv[i].uv for i in p.loop_indices]
        a3 += p.area; a2 += abs((u[1] - u[0]).cross(u[2] - u[0])) / 2
    return math.sqrt(a2 / a3) * img.size[0]


REF = texel_density(bpy.data.objects['Caveman'])  # ~45 texels/m
# every island at the same scale: smart project, equalise island density, pack at a fixed scale
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(55), island_margin=0.0, area_weight=0.0, scale_to_bounds=False)
bpy.ops.uv.select_all(action='SELECT')
bpy.ops.uv.average_islands_scale()
bpy.ops.uv.pack_islands(rotate=True, margin=0.03, scale=True)
bpy.ops.object.mode_set(mode='OBJECT')
reg = me.attributes['region'].data
uvl = me.uv_layers.active.data
a3 = sum(p.area for p in me.polygons)
a2 = sum(abs((uvl[p.loop_indices[1]].uv - uvl[p.loop_indices[0]].uv).cross(uvl[p.loop_indices[2]].uv - uvl[p.loop_indices[0]].uv)) / 2 for p in me.polygons)
need = REF / math.sqrt(a2 / a3)          # texture size at which the packed atlas matches the caveman
RES = 32 if need <= 32 else 64
for l in uvl: l.uv *= need / RES         # keep island scale, atlas occupies the corner it needs
print('ref texels/m', round(REF, 1), 'packed atlas needs', round(need, 1), 'px -> RES', RES)

rng = np.random.default_rng(5)
NZ = rng.random((64, 64, 64))


def noise(p, f):
    q = np.array(p) * f
    i = np.floor(q).astype(int) % 64; fr = q - np.floor(q); fr = fr * fr * (3 - 2 * fr)
    def g(dx, dy, dz): return NZ[(i[0] + dx) % 64, (i[1] + dy) % 64, (i[2] + dz) % 64]
    x00 = g(0, 0, 0) * (1 - fr[0]) + g(1, 0, 0) * fr[0]; x10 = g(0, 1, 0) * (1 - fr[0]) + g(1, 1, 0) * fr[0]
    x01 = g(0, 0, 1) * (1 - fr[0]) + g(1, 0, 1) * fr[0]; x11 = g(0, 1, 1) * (1 - fr[0]) + g(1, 1, 1) * fr[0]
    y0 = x00 * (1 - fr[1]) + x10 * fr[1]; y1 = x01 * (1 - fr[1]) + x11 * fr[1]
    return y0 * (1 - fr[2]) + y1 * fr[2]


def mix(a, b, t): t = min(1, max(0, t)); return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))
def mul(a, k): return tuple(c * k for c in a)
def G(d, s): return math.exp(-(d / s) ** 2)
def ss(a, b, x): t = min(1, max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t)


BACK = (120, 103, 84); BACK_D = (88, 74, 61); TICK_D = (56, 48, 42); TICK_L = (150, 136, 114)
NAPE = (138, 102, 72)
BELLY = (178, 172, 158); BELLY_S = (150, 144, 130)
EAR_IN = (170, 124, 108); EAR_RIM = (46, 38, 34)
EYE = (20, 15, 13); EYE_RING = (172, 156, 126); NOSE = (92, 66, 60); MUZZLE = (168, 150, 124)
SCUT = (214, 208, 196); TAIL_TOP = (72, 60, 50)
SOLE = (118, 102, 84)


def fur(p, n):
    """agouti ground colour: grey-brown, darker along the spine, cream underneath"""
    x, y, z = p; ax = abs(x)
    t = noise(p, 26) * 0.75 + noise(p, 60) * 0.25   # coherent patches a few texels across
    c = mix(BACK, BACK_D, 0.35 * ss(0.03, 0.0, ax) * ss(0.17, 0.2, z))
    if t > 0.62: c = mix(c, BACK_D, 0.42)       # darker saddle patches
    elif t < 0.36: c = mix(c, TICK_L, 0.25)     # paler agouti patches
    under = ss(-0.15, -0.65, n[2])                # faces looking down
    c = mix(c, BELLY if noise(p, 30) < 0.6 else BELLY_S, under)
    # painted light: top lit, darker underneath (same as the cavepeople)
    return mul(c, 0.84 + 0.22 * max(-0.4, min(1, n[2] * 0.6 + 0.4)))


EYE_C = V((0.0, -0.150, 0.207))


def head(p, n, c):
    x, y, z = p; ax = abs(x)
    if ax < 0.03 and y < -0.11 and z > 0.205: c = mix(c, NAPE, 0.0)
    # muzzle and chin lighter, cheeks slightly warm
    c = mix(c, MUZZLE, 0.5 * ss(-0.170, -0.193, y) * ss(0.19, 0.165, z))
    c = mix(c, BELLY_S, 0.5 * ss(0.160, 0.148, z) * ss(-0.15, -0.18, y) * ss(-0.4, -0.8, n[2]))
    # nose leather + split lip
    if y < -0.193 and abs(z - 0.168) < 0.008 and ax < 0.010: c = NOSE
    if y < -0.188 and ax < 0.004 and 0.152 < z < 0.163: c = mul(NOSE, 0.8)
    # eye: small, dark, set on the side of the head with the pale wild-rabbit eye ring
    if abs(n[0]) > 0.3:
        dy, dz = (y - EYE_C.y) / 0.0095, (z - EYE_C.z) / 0.0080
        r = dy * dy + dz * dz
        if r < 1: return EYE
    return c


def paint(p, n, r):
    x, y, z = p; ax = abs(x)
    c = fur(p, n)
    if r == 1:
        # rufous nape patch behind the head
        c = mix(c, NAPE, 0.65 * G(y + 0.115, 0.02) * ss(0.19, 0.215, z))
        return head(p, n, c)
    if r == 0 or r == 2:
        c = mix(c, NAPE, 0.6 * G(y + 0.09, 0.02) * ss(0.17, 0.2, z) * (1 - ss(0.02, 0.05, ax)))
        c = mix(c, mul(BACK_D, 0.85), 0.3 * G(ax, 0.02) * ss(0.18, 0.22, z))  # dark dorsal line
        if r == 2: c = mix(c, (120, 104, 84), 0.2)  # flanks of the haunch a touch warmer
    if r == 5:  # ears: grey-brown outside, pinkish inside, black-edged tips
        er = V((math.copysign(0.0, x), 0, 0))
        inner = n[1] < -0.35
        tip = ss(0.255, 0.28, z)
        c = mix(fur(p, (n[0], n[1], 0.4)), BACK_D, 0.25)
        if inner:
            edge = ss(0.008, 0.002, abs(abs(x) - (0.034 + (z - 0.21) * 0.28)))
            c = EAR_IN
            c = mix(c, BACK, 0.35 + 0.0 * edge)
            c = mix(EAR_IN, c, 0.45)
        c = mix(c, EAR_RIM, tip * 0.9)
        return c
    if r == 6:  # scut: white underneath, dark on top
        return mix(SCUT, TAIL_TOP, ss(-0.2, 0.6, n[2] + (n[1] * -0.3)))
    if r in (3, 7):  # feet and front paws: pale, buff soles
        c = mix(c, mix(BELLY, TICK_L, 0.5), 0.3)
        if n[2] < -0.5: c = SOLE
        return c
    if r == 4:  # front legs: slightly warmer and paler at the back
        c = mix(c, (128, 110, 88), 0.3)
    return c


uvl = me.uv_layers.active.data
img = np.zeros((RES, RES, 3), float); filled = np.zeros((RES, RES), bool)
verts = me.vertices
for poly in me.polygons:
    r = reg[poly.index].value; n = tuple(poly.normal)
    li = list(poly.loop_indices)
    uv = [uvl[i].uv * RES for i in li]
    P = [verts[me.loops[i].vertex_index].co for i in li]
    (x0, y0), (x1, y1), (x2, y2) = uv
    den = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2)
    if abs(den) < 1e-9: continue
    for py in range(max(0, int(min(y0, y1, y2)) - 1), min(RES, int(max(y0, y1, y2)) + 2)):
        for px in range(max(0, int(min(x0, x1, x2)) - 1), min(RES, int(max(x0, x1, x2)) + 2)):
            cx, cy = px + 0.5, py + 0.5
            a = ((y1 - y2) * (cx - x2) + (x2 - x1) * (cy - y2)) / den
            b = ((y2 - y0) * (cx - x2) + (x0 - x2) * (cy - y2)) / den
            g = 1 - a - b
            e = -0.6 / max(1, abs(den) ** 0.5)
            if a < e or b < e or g < e: continue
            a, b, g = [min(1, max(0, t)) for t in (a, b, g)]
            s = a + b + g; a, b, g = a / s, b / s, g / s
            pos = (P[0] * a + P[1] * b + P[2] * g) / K  # paint in unit space
            img[py, px] = paint(tuple(pos), n, r); filled[py, px] = True
for _ in range(4):
    nf = filled.copy(); ni = img.copy()
    for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
        sh = np.roll(np.roll(filled, dy, 0), dx, 1); si = np.roll(np.roll(img, dy, 0), dx, 1)
        m = sh & ~nf; ni[m] = si[m]; nf |= m
    img, filled = ni, nf
img[~filled] = BACK_D
bayer = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16.0 - 0.5
dith = np.tile(bayer, (RES // 4, RES // 4))[..., None] * 8.0
img = np.clip(np.floor((img + dith) / 8.0) * 8.0 + 4, 0, 255)
name = 'rabbit_tex'
im = bpy.data.images.get(name) or bpy.data.images.new(name, RES, RES, alpha=False)
if im.size[0] != RES: im.scale(RES, RES)
rgba = np.concatenate([img / 255.0, np.ones((RES, RES, 1))], 2)
im.pixels.foreach_set(rgba.astype(np.float32).ravel())
im.filepath_raw = OUT + '/rabbit_tex.png'; im.file_format = 'PNG'; im.save()
mat = bpy.data.materials.get('Rabbit_MAT') or bpy.data.materials.new('Rabbit_MAT')
mat.use_nodes = True; nt = mat.node_tree
for nd in list(nt.nodes): nt.nodes.remove(nd)
outn = nt.nodes.new('ShaderNodeOutputMaterial'); bs = nt.nodes.new('ShaderNodeBsdfPrincipled')
tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = im; tx.interpolation = 'Closest'
bs.inputs['Roughness'].default_value = 1.0
for k in ('Specular IOR Level', 'Specular'):
    if k in bs.inputs: bs.inputs[k].default_value = 0.0
nt.links.new(tx.outputs['Color'], bs.inputs['Base Color']); nt.links.new(bs.outputs[0], outn.inputs['Surface'])
me.materials.clear(); me.materials.append(mat)
print('painted', round(float(filled.mean()), 3))
