import bpy, bmesh, math, random
import numpy as np
from mathutils import Vector as V
import builtins
M = builtins._marks
OUT = builtins._outdir
RES = 128
TARGET_H = 1.62                 # 90 % of the male's 1.80 m
MALE_BODY_PX, MALE_HEAD_PX = 43.9, 73.6   # measured on the male, px per final metre
ob = bpy.data.objects['Cavewoman']
me = ob.data
bpy.context.view_layer.objects.active = ob
for o in bpy.context.view_layer.objects: o.select_set(o == ob)
if bpy.context.object and bpy.context.object.mode != 'OBJECT': bpy.ops.object.mode_set(mode='OBJECT')
zs = [v.co.z for v in me.vertices]
SC = TARGET_H / (max(zs) - min(zs))      # build units -> final metres
BODY_PX = MALE_BODY_PX * SC              # px per build unit
HEAD_PX = MALE_HEAD_PX * SC

# ---------- UV unwrap (same recipe as the male)
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(62), island_margin=0.0, area_weight=0.0, scale_to_bounds=False)
bpy.ops.object.mode_set(mode='OBJECT')
reg = me.attributes['region'].data
uvl = me.uv_layers.active.data
SCALE = {1: 1.7, 5: 1.3, 6: 1.15, 8: 1.15}   # male ratios
for p in me.polygons:
    k = SCALE.get(reg[p.index].value)
    if k:
        for li in p.loop_indices: uvl[li].uv *= k

# face block: front projection of the face triangles, snapped to whole texels at male head density
CH = M['chinz']; FL = 1.5 * (M['Bz'] - CH)
FW = FL * 1.25
NPX = int(round(FW * HEAD_PX / 2)) * 2       # even, so x=0 falls on a texel boundary
FW = NPX / HEAD_PX                           # exact metres per texel
FZ0 = CH - 0.02
ISFACE = set()
for p in me.polygons:
    if reg[p.index].value != 1: continue
    c = p.center
    if p.normal.y < -0.35 and FZ0 < c.z < FZ0 + FW and abs(c.x) < FW * 0.5:
        ISFACE.add(p.index)


def set_face_uv(px0, py0, npx):
    for i in ISFACE:
        for li in me.polygons[i].loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            u = min(1, max(0, (co.x + FW * 0.5) / FW)); v = min(1, max(0, (co.z - FZ0) / FW))
            uvl[li].uv = ((px0 + u * npx) / RES, (py0 + v * npx) / RES); uvl[li].pin_uv = True


def measured_body_px():
    a = u = 0.0
    for p in me.polygons:
        if reg[p.index].value != 0: continue
        uv = [uvl[i].uv for i in p.loop_indices]
        u += abs((uv[1] - uv[0]).cross(uv[2] - uv[0])) / 2; a += p.area
    return (u / a) ** 0.5 * RES


f = 1.0
for it in range(2):  # pack around a provisional face block, then shrink everything to male density
    prov = (NPX + 3) / f
    set_face_uv(RES - prov - 0.5, RES - prov - 0.5, prov)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.pack_islands(rotate=True, margin=2.5 / RES, scale=True, pin=True, pin_method='LOCKED')
    bpy.ops.object.mode_set(mode='OBJECT')
    reg = me.attributes['region'].data; uvl = me.uv_layers.active.data
    f = BODY_PX / measured_body_px()
for l in uvl: l.uv *= f
fx0 = int(math.ceil((RES - prov - 0.5) * f))
assert fx0 + NPX <= (RES - 0.5) * f + 0.01, 'face block does not fit its reserved space'
set_face_uv(fx0, fx0, NPX)
for l in uvl: l.pin_uv = False
print('uv scale', round(f, 3), 'face block', NPX, 'px at', fx0, 'body px/m', round(measured_body_px() / SC, 1))

# ---------- painter (male palette + male technique)
rng = np.random.default_rng(3)
NZ = rng.random((64, 64, 64))


def noise(p, fq):
    q = np.array(p) * fq
    i = np.floor(q).astype(int) % 64; fr = q - np.floor(q)
    fr = fr * fr * (3 - 2 * fr)
    def g(dx, dy, dz): return NZ[(i[0] + dx) % 64, (i[1] + dy) % 64, (i[2] + dz) % 64]
    x00 = g(0, 0, 0) * (1 - fr[0]) + g(1, 0, 0) * fr[0]
    x10 = g(0, 1, 0) * (1 - fr[0]) + g(1, 1, 0) * fr[0]
    x01 = g(0, 0, 1) * (1 - fr[0]) + g(1, 0, 1) * fr[0]
    x11 = g(0, 1, 1) * (1 - fr[0]) + g(1, 1, 1) * fr[0]
    y0 = x00 * (1 - fr[1]) + x10 * fr[1]; y1 = x01 * (1 - fr[1]) + x11 * fr[1]
    return y0 * (1 - fr[2]) + y1 * fr[2]


def mix(a, b, t): return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))
def mul(a, k): return tuple(c * k for c in a)


# per-variant look, set by the caller via builtins._variant (defaults = original look)
_V = getattr(builtins, '_variant', {})
SKIN, SKIN_D, SKIN_L = _V.get('skin', ((160, 100, 66), (124, 74, 48), (182, 122, 82)))
HAIR, HAIR_L = _V.get('hair', ((48, 31, 20), (84, 56, 34)))
FACE = _V.get('face', {})
HIDE = (150, 114, 70); HIDE_D = (92, 64, 38); HIDE_E = (84, 58, 34)
EYE_W = (150, 128, 100); PUPIL = (22, 14, 10)
MOUTH = (70, 30, 24); LIP = FACE.get('lip', (128, 72, 58)); NAIL = (190, 160, 120); MUD = (86, 64, 44)
hc = M['headc']; Az = M['Az']; Bz = M['Bz']; EZ = M['eyez']; MZ = M['mouthz']; HW = M['hw']


def skin(p, n):
    t = noise(p, 9) * 0.65 + noise(p, 26) * 0.35
    c = mix(SKIN_D, SKIN_L, 0.25 + 0.55 * t)
    return mul(c, 0.82 + 0.25 * max(-0.4, min(1, n[2] * 0.6 + 0.4)))


def hairc(p):
    st = noise((p[0] * 3, p[1] * 3, p[2] * 0.6), 30)
    return mix(HAIR, HAIR_L, 0.6 if st > 0.6 else 0.12 * noise(p, 90))


def is_hair(x, y, z):
    ax = abs(x)
    hairline = Bz + 0.03 + 0.006 * math.sin(x * 60) - 0.9 * ax * ax
    return z > hairline or (y > hc[1] + 0.02 and z > 1.6) or (ax > 0.095 and z > Az - 0.01)


def face_texel(col, row, p, n):
    """Texel-exact crude face. col/row index the face block; m = columns out from the centre line."""
    x, y, z = p
    if is_hair(x, y, z): return hairc(p)
    kc = col - NPX // 2
    m = kc if kc >= 0 else -kc - 1
    rowz = lambda zz: int(math.floor((zz - FZ0) / FW * NPX))
    re, rn, rm, rb = rowz(EZ), rowz(Az), rowz(MZ), rowz(EZ) + 1
    mp = max(1, int(round(0.039 * HEAD_PX - 1)))          # pupil column (inner)
    c = skin(p, n)
    c = mul(c, 1.0 - 0.45 * (abs(x) / HW) ** 2)            # male: sides of the face darker
    if FACE.get('paint') and row == re - 1 and m <= mp + 3:  # war-paint band above the eyes
        c = mix(c, FACE['paint'], 0.85)
    if FACE.get('scar') and row == rm + 2 and m == 3:      # short cut across the cheek
        c = mix(c, (150, 80, 72), 0.8)
    if FACE.get('freck') and rn < row < re and 2 <= m <= 6 and noise(p, 140) > 0.7:
        c = mul(c, 0.7)                                    # freckles
    if row == re:
        if m == mp: return PUPIL                           # pupils on the inner side -> cross-eyed
        if m == mp + 1: return EYE_W
        if m in (mp - 1, mp + 2): c = mul(c, 0.7)          # socket shadow
    bstyle = FACE.get('brow', 'normal')                    # 'heavy' | 'normal' | 'thin'
    if row == rb and mp - 1 <= m <= mp + 2:                # blocky brows
        if bstyle == 'thin': c = mix(c, HAIR, 0.5)
        else: return mix(HAIR, HAIR_L, 0.2)
    if bstyle == 'heavy' and row == rb + 1 and mp - 2 <= m <= mp + 3: return mix(HAIR, HAIR_L, 0.2)
    if row == rb + 1 and mp <= m <= mp + 1: c = mul(c, 0.85)
    if rn < row < re and m == 0: c = mul(c, 1.12)          # nose bridge
    if row == rn:
        if m == 1: c = mul(c, 0.55)                        # nostrils
        elif m == 0: c = mul(c, 0.9)
    if row == rm and m <= 1: return MOUTH                  # straight mouth line
    if row == rm - 1 and m <= 1: return mix(LIP, c, 0.2)   # fuller lower lip
    if row == rm + 1 and m == 0: c = mix(c, LIP, 0.45)     # hint of upper lip
    return c


def head(p, n):
    x, y, z = p
    if is_hair(x, y, z): return hairc(p)
    return mul(skin(p, n), 1.0 - 0.45 * min(1, (abs(x) / HW)) ** 2)


def paint(p, n, r):
    x, y, z = p; ax = abs(x)
    if r == 6:  # hide skirt
        t = noise(p, 18)
        c = mix(HIDE, HIDE_D, 0.75 if t > 0.66 else 0.15 * noise(p, 50))
        c = mix(c, (176, 140, 92), 0.3 * noise(p, 31))
        if z < 0.73 + 0.03 * math.sin(x * 40 + y * 30): c = mix(c, HIDE_E, 0.7)
        if 0.925 < z < 0.95: c = (64, 44, 26)
        if 0.925 < z < 0.95 and int((x + 1) * 60) % 3 == 0: c = (110, 82, 50)
        return c
    if r == 8:  # hair flap
        return hairc(p)
    if r == 3:
        return mix(MUD, (60, 44, 30), noise(p, 40))
    if r == 1 or (z > 1.57 and ax < 0.2):
        return head(p, n)
    c = skin(p, n)
    if r == 0:  # one-shoulder hide dress
        ztop = 1.355 + (x + 0.2) * 0.43 + 0.008 * math.sin(x * 90 + y * 40)
        if z < ztop:
            t = noise(p, 18)
            h = mix(HIDE, HIDE_D, 0.75 if t > 0.66 else 0.15 * noise(p, 50))
            h = mix(h, (176, 140, 92), 0.3 * noise(p, 31))
            h = mul(h, 0.78 + 0.3 * max(-0.4, min(1, n[2] * 0.7 + 0.35)))
            if ztop - z < 0.022: h = mix((196, 170, 128), (150, 124, 88), noise(p, 70))
            if abs(z - 1.235) < 0.008 and n[1] < -0.2: h = mul(h, 0.7)
            return h
    if r == 4 and ax > 0.3 and noise(p, 100) > 0.7: c = mix(c, HAIR_L, 0.2)
    if r == 5:
        if noise(p, 30) > 0.6: c = mul(c, 0.92)
        dd = V((math.copysign(0.74, x), 0, -0.67)).normalized()
        t = (V(p) - V((math.copysign(0.245, x), 0.04, 1.44))).dot(dd)
        if t > 0.62:
            fy = (y - 0.025) / 0.035
            if abs(fy - round(fy)) < 0.12 and abs(fy) < 1.6: c = mul(c, 0.6)
            if t > 0.705: c = mix(c, NAIL, 0.35)
    if r in (2, 7) or z < 0.35:
        k = max(0.0, min(1.0, (0.35 - z) / 0.3)) * (0.5 + 0.5 * noise(p, 25))
        c = mix(c, MUD, k * 0.8)
        if r == 7 and y < M.get('toey', -0.13): c = mix(c, NAIL, 0.4)
    if r == 2 and abs(z - 0.47) < 0.03 and n[1] < -0.3: c = mul(c, 0.85)
    return c


img = np.zeros((RES, RES, 3), float); filled = np.zeros((RES, RES), bool)
verts = me.vertices
for p in me.polygons:
    r = reg[p.index].value
    isf = p.index in ISFACE
    n = tuple(p.normal)
    li = list(p.loop_indices)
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
            pos = tuple(P[0] * a + P[1] * b + P[2] * g)
            if isf:
                img[py, px] = face_texel(px - fx0, py - fx0, pos, n)
            else:
                img[py, px] = paint(pos, n, r)
            filled[py, px] = True
for _ in range(4):
    nf = filled.copy(); ni = img.copy()
    for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
        sh = np.roll(np.roll(filled, dy, 0), dx, 1); si = np.roll(np.roll(img, dy, 0), dx, 1)
        m = sh & ~nf
        ni[m] = si[m]; nf |= m
    img, filled = ni, nf
img[~filled] = (60, 40, 26)
bayer = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16.0 - 0.5
dith = np.tile(bayer, (RES // 4, RES // 4))[..., None] * 8.0
img = np.clip(np.floor((img + dith) / 8.0) * 8.0 + 4, 0, 255)
name = 'cavewoman_tex'
im = bpy.data.images.get(name) or bpy.data.images.new(name, RES, RES, alpha=False)
if im.packed_file: im.unpack(method='REMOVE')
if im.size[0] != RES: im.scale(RES, RES)
rgba = np.concatenate([img / 255.0, np.ones((RES, RES, 1))], 2)
im.pixels.foreach_set(rgba.astype(np.float32).ravel())
im.filepath_raw = OUT + '/cavewoman_tex.png'; im.file_format = 'PNG'; im.save()
mat = bpy.data.materials.get('Cavewoman_MAT') or bpy.data.materials.new('Cavewoman_MAT')
mat.use_nodes = True
nt = mat.node_tree
for nd in list(nt.nodes): nt.nodes.remove(nd)
outn = nt.nodes.new('ShaderNodeOutputMaterial')
bs = nt.nodes.new('ShaderNodeBsdfPrincipled')
tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = im; tx.interpolation = 'Closest'
bs.inputs['Roughness'].default_value = 1.0
for k in ('Specular IOR Level', 'Specular'):
    if k in bs.inputs: bs.inputs[k].default_value = 0.0
nt.links.new(tx.outputs['Color'], bs.inputs['Base Color'])
nt.links.new(bs.outputs[0], outn.inputs['Surface'])
mat.use_backface_culling = False
me.materials.clear(); me.materials.append(mat)
print('painted', filled.mean())
