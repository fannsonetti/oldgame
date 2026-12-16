import bpy, bmesh, math, random
import numpy as np
from mathutils import Vector as V
import builtins
M = builtins._marks
OUT = builtins._outdir
RES = 128
ob = bpy.data.objects['Caveman']
me = ob.data
bpy.context.view_layer.objects.active = ob
for o in bpy.context.view_layer.objects: o.select_set(o == ob)
if bpy.context.object and bpy.context.object.mode != 'OBJECT': bpy.ops.object.mode_set(mode='OBJECT')

# ---------- UV unwrap: smart project, enlarge head for texel density, pack
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.smart_project(angle_limit=math.radians(62), island_margin=0.0, area_weight=0.0, scale_to_bounds=False)
bpy.ops.object.mode_set(mode='OBJECT')
reg = me.attributes['region'].data
uvl = me.uv_layers.active.data
SCALE = {1: 1.7, 5: 1.4, 6: 1.2}  # head, hands, cloth get more texels
for p in me.polygons:
    k = SCALE.get(reg[p.index].value)
    if k:
        for li in p.loop_indices: uvl[li].uv *= k
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.select_all(action='SELECT')
bpy.ops.uv.pack_islands(rotate=True, margin=2.5 / RES, scale=True)
bpy.ops.object.mode_set(mode='OBJECT')

# ---------- painter
rng = np.random.default_rng(3)
NZ = rng.random((64, 64, 64))


def noise(p, f):
    q = np.array(p) * f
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
EYE_W = (170, 150, 118); PUPIL = (22, 14, 10)
MOUTH = (70, 30, 24); NAIL = (190, 160, 120); MUD = (86, 64, 44)
hc = M['headc']; Az = M['Az']; Bz = M['Bz']; EZ = M['eyez']; MZ = M['mouthz']; HW = M['hw']
LIP = FACE.get('lip', (128, 72, 58)); IRIS = (40, 26, 18); EYE_W = (150, 128, 100)


def G(d, s): return math.exp(-(d / s) ** 2)


def head(p, n, c):
    x, y, z = p; ax = abs(x)
    front = n[1] < -0.3 and y < hc[1] - 0.05
    back = y > hc[1] + 0.01
    hairline = Bz + 0.03 + 0.006 * math.sin(x * 60) - 0.9 * ax * ax
    st = noise((x * 3, y * 3, z * 0.5), 34)
    hairc = mix(HAIR, HAIR_L, 0.55 if st > 0.62 else 0.1 * noise(p, 80))
    if z > hairline or (back and z > 1.6) or (not front and ax > 0.1 and z > Az - 0.02):
        return hairc
    beard = z < Az - 0.004 - 0.02 * G(ax, 0.02) * 0 or (ax > 0.09 and z < EZ - 0.005)
    if beard:
        # beard amount: 0 = clean-shaven, 1 = full (original look)
        bc = mix(c, mix(hairc, (34, 22, 14), 0.25), FACE.get('beard', 1.0))
        if front and ax < 0.045:
            dm = z - MZ
            if abs(dm) < 0.0045 and ax < 0.035: return MOUTH
            if -0.013 < dm < -0.0045 and ax < 0.028: return mix(LIP, bc, 0.35)
        return bc
    # painted face shading on a flat mesh
    k = 1.0 - 0.45 * (ax / HW) ** 2
    k *= 1 - 0.5 * G(z - (EZ + 0.002), 0.011) * (1 - G(ax, 0.012))  # brow shadow over sockets
    k *= 1 + 0.18 * G(ax - 0.07, 0.02) * G(z - (EZ - 0.025), 0.012)  # cheekbones
    if ax < 0.028 and Az - 0.004 < z < EZ + 0.004:  # nose
        k *= 1.18 if ax < 0.008 else (0.78 if ax > 0.016 else 1.0)
        if z < Az + 0.007 and 0.008 < ax < 0.022: k *= 0.45  # nostrils
    c = mul(c, k)
    if FACE.get('paint') and ax < 0.09 and abs(z - (EZ + 0.002)) < 0.0055:  # war-paint band over the eyes
        c = mix(c, FACE['paint'], 0.85)
    if FACE.get('scar') and 0.03 < ax < 0.08 and abs(z - (EZ + 0.02 - (ax - 0.03) / 0.05 * (EZ + 0.01 - Az))) < 0.0022:
        c = mix(c, (150, 80, 72), 0.8)  # scar across the cheek
    if FACE.get('freck') and ax < 0.075 and Az < z < EZ and noise(p, 140) > 0.7:
        c = mul(c, 0.7)  # freckles
    dx = ax - 0.048; dz = z - EZ
    if (dx / 0.015) ** 2 + (dz / 0.0055) ** 2 < 1:
        c = EYE_W if abs(dx) > 0.006 else IRIS
    by = EZ + 0.017 - 0.006 * (1 - min(1, ax / 0.085))
    bt, bm = FACE.get('brow', (0.0075, 0.85))  # brow thickness, darkness
    if abs(z - by) < bt and ax < 0.088:
        c = mix(c, hairc, bm)
    if abs(z - (Bz + 0.012)) < 0.002 and ax < 0.05: c = mul(c, 0.85)  # forehead crease
    return c


def skin(p, n):
    x, y, z = p
    t = noise(p, 9) * 0.65 + noise(p, 26) * 0.35
    c = mix(SKIN_D, SKIN_L, 0.25 + 0.55 * t)
    # painted light: top lit, darker underneath
    c = mul(c, 0.82 + 0.25 * max(-0.4, min(1, n[2] * 0.6 + 0.4)))
    return c


def paint(p, n, r):
    x, y, z = p; ax = abs(x)
    if r == 6:  # hide loincloth
        t = noise(p, 18)
        c = mix(HIDE, HIDE_D, 0.75 if t > 0.66 else 0.15 * noise(p, 50))
        c = mix(c, (176, 140, 92), 0.3 * noise(p, 31))
        if z < 0.73 + 0.03 * math.sin(x * 40 + y * 30): c = mix(c, HIDE_E, 0.7)  # worn hem
        if 0.925 < z < 0.95: c = (64, 44, 26)  # rawhide belt cord
        if 0.925 < z < 0.95 and int((x + 1) * 60) % 3 == 0: c = (110, 82, 50)
        return c
    if r == 3:  # sole
        return mix(MUD, (60, 44, 30), noise(p, 40))
    c = skin(p, n)
    if r == 1 or (z > 1.57 and ax < 0.2):  # head: the face is faked entirely by paint
        return head(p, n, c)
    # torso detail
    if r == 0 and n[1] < -0.2:
        nip = M['nip']
        if (ax - 0.11) ** 2 + (z - (nip.z - 0.005)) ** 2 < 0.009 ** 2: c = mul(c, 0.68)
        if -0.06 < z - nip.z < -0.03 and ax < 0.2: c = mul(c, 0.8 + 4 * abs(z - nip.z + 0.045))  # pec underside
        if ax < 0.006 and 1.0 < z < 1.28: c = mul(c, 0.8)  # linea alba
        if 0.02 < ax < 0.1 and 1.1 < z < 1.24: c = mul(c, 0.93 + 0.07 * math.cos(z * 105))  # abs
        if ax < 0.01 and abs(z - 1.06) < 0.008: c = mul(c, 0.55)  # navel
        if ax < 0.07 and 1.22 < z < 1.36: c = mix(c, HAIR, 0.35 * noise(p, 45))  # chest hair
    if r in (0, 4) and z < 1.0 and n[1] < -0.2: pass
    if r == 4 and ax > 0.3 and noise(p, 100) > 0.62: c = mix(c, HAIR_L, 0.35)  # arm hair
    if r == 5:  # hand: knuckle lines + nails
        if noise(p, 30) > 0.6: c = mul(c, 0.92)
        dd = V((math.copysign(0.74, x), 0, -0.67)).normalized()
        t = (V(p) - V((math.copysign(0.28, x), 0.04, 1.45))).dot(dd)
        if t > 0.7:
            fy = (y - 0.03) / 0.045
            if abs(fy - round(fy)) < 0.12 and abs(fy) < 1.6: c = mul(c, 0.6)  # finger gaps
            if t > 0.775: c = mix(c, NAIL, 0.35)
    if r in (2, 7) or z < 0.35:  # mud gradient on legs/feet
        k = max(0.0, min(1.0, (0.35 - z) / 0.3)) * (0.5 + 0.5 * noise(p, 25))
        c = mix(c, MUD, k * 0.8)
        if r == 7 and y < M.get('toey', -0.17): c = mix(c, NAIL, 0.4)
    if r == 2 and abs(z - 0.47) < 0.03 and n[1] < -0.3: c = mul(c, 0.85)  # knee
    return c


reg = me.attributes['region'].data; uvl = me.uv_layers.active.data
print(len(uvl), len(me.loops))
img = np.zeros((RES, RES, 3), float); filled = np.zeros((RES, RES), bool)
verts = me.vertices
for p in me.polygons:
    r = reg[p.index].value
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
            e = -0.6 / max(1, abs(den) ** 0.5)  # conservative: include edge texels
            if a < e or b < e or g < e: continue
            a, b, g = [min(1, max(0, t)) for t in (a, b, g)]
            s = a + b + g; a, b, g = a / s, b / s, g / s
            pos = P[0] * a + P[1] * b + P[2] * g
            img[py, px] = paint(tuple(pos), n, r); filled[py, px] = True
# dilate into gutters
for _ in range(4):
    nf = filled.copy(); ni = img.copy()
    for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
        sh = np.roll(np.roll(filled, dy, 0), dx, 1); si = np.roll(np.roll(img, dy, 0), dx, 1)
        m = sh & ~nf
        ni[m] = si[m]; nf |= m
    img, filled = ni, nf
img[~filled] = (60, 40, 26)
# PS1 look: 4x4 ordered dither + 15-bit colour (5 bits/channel)
bayer = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16.0 - 0.5
dith = np.tile(bayer, (RES // 4, RES // 4))[..., None] * 8.0
img = np.clip(np.floor((img + dith) / 8.0) * 8.0 + 4, 0, 255)
name = 'caveman_tex'
im = bpy.data.images.get(name) or bpy.data.images.new(name, RES, RES, alpha=False)
if im.size[0] != RES: im.scale(RES, RES)
rgba = np.concatenate([img / 255.0, np.ones((RES, RES, 1))], 2)
im.pixels.foreach_set(rgba.astype(np.float32).ravel())
im.filepath_raw = OUT + '/caveman_tex.png'; im.file_format = 'PNG'; im.save()
# ---------- single material
mat = bpy.data.materials.get('Caveman_MAT') or bpy.data.materials.new('Caveman_MAT')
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
