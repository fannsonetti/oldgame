# PRIMAL wolf, Stage 1 (model + UV + painted texture + preview). Same construction language as rabbit_build.py /
# rabbit_paint.py: 12-vert lofted rings, limbs lofted out of the torso, flat shaded, 128 px painted atlas.
# Blender axes: front = -Y, left = +X, up = +Z, metres, ground at z = 0.
# Run through the Blender MCP. Works in its own 'Wolf' scene and leaves the rest of the session alone.
import bpy, bmesh, math
import numpy as np
from mathutils import Vector as V

ROOT = r'D:\Vibecoded\OldGame\Modeling'
OUT = ROOT + r'\Wolf'

SC = bpy.data.scenes.get('Wolf') or bpy.data.scenes.new('Wolf')
for o in list(SC.collection.objects):
    bpy.data.objects.remove(o)

bm = bmesh.new()
rl = bm.faces.layers.int.new('region')
RID = {'body': 0, 'head': 1, 'leg': 2, 'paw': 3, 'ear': 4, 'tail': 5}
N = 12


def face(vs, reg):
    f = bm.faces.new(vs); f[rl] = RID[reg]


def ring(y, z, w, hu, hd, t=(0, -1, 0), p=0.9, offs=None):
    """12-vert ring around (0,y,z), perpendicular to t. j=0 top, j increases towards +X."""
    t = V(t).normalized(); X = V((1, 0, 0)); up = X.cross(t).normalized()
    if up.z < 0: up = -up
    out = []
    for j in range(N):
        a = math.radians(j * 360 / N); s, co = math.sin(a), math.cos(a)
        h = (hu if co > 0 else hd) * math.copysign(abs(co) ** p, co)
        pos = V((0, y, z)) + X * w * math.copysign(abs(s) ** p, s) + up * h
        k = min(j, N - j)
        if offs and k in offs:
            o = V(offs[k])
            if j > N // 2: o.x = -o.x
            pos += o
        out.append(bm.verts.new(pos))
    return out


def bridge(a, b, reg, skip=()):
    for i in range(len(a)):
        if i not in skip:
            face([a[i], a[(i + 1) % len(a)], b[(i + 1) % len(a)], b[i]], reg)


def cap(r, c, reg):
    cv = bm.verts.new(c)
    for i in range(len(r)): face([r[i], r[(i + 1) % len(r)], cv], reg)


# ---------------------------------------------------------------- torso, neck, head
R00 = ring(0.575, 0.715, .075, .070, .085, (0, -1, .35))
R0 = ring(0.500, 0.710, .135, .108, .130, (0, -1, .1))
R1 = ring(0.340, 0.700, .160, .122, .135)
R2 = ring(0.140, 0.705, .128, .112, .115)
R3 = ring(-0.040, 0.690, .165, .140, .180)
R4 = ring(-0.230, 0.685, .185, .180, .225, offs={1: (0, 0, .012)})
R5 = ring(-0.400, 0.705, .162, .165, .200, (0, -1, .2), offs={5: (0, -.02, -.01), 6: (0, -.03, -.015)})
R6 = ring(-0.510, 0.790, .158, .142, .180, (0, -1, .65), offs={4: (.012, 0, -.012), 6: (0, -.015, -.02)})
N1 = ring(-0.605, 0.865, .142, .122, .152, (0, -1, .6), offs={4: (.018, .01, -.015), 5: (.008, 0, -.012)})
H0 = ring(-0.685, 0.920, .122, .106, .112, (0, -1, .25), offs={3: (.018, .008, -.006), 4: (.030, .012, -.018)})
H1 = ring(-0.765, 0.925, .112, .088, .100, offs={4: (.012, 0, -.006)})
H2 = ring(-0.835, 0.893, .075, .058, .080)
H3 = ring(-0.915, 0.875, .060, .048, .064)
H4 = ring(-0.978, 0.870, .048, .039, .050)
HIND, FRONT, EAR_L, EAR_R = (3, 4), (3, 4), (1,), (10,)
HIND_R, FRONT_R = (7, 8), (7, 8)
bridge(R00, R0, 'body')
bridge(R0, R1, 'body', skip=HIND + HIND_R)
bridge(R1, R2, 'body'); bridge(R2, R3, 'body'); bridge(R3, R4, 'body')
bridge(R4, R5, 'body', skip=FRONT + FRONT_R)
bridge(R5, R6, 'body'); bridge(R6, N1, 'body'); bridge(N1, H0, 'head')
bridge(H0, H1, 'head', skip=EAR_L + EAR_R)
bridge(H1, H2, 'head'); bridge(H2, H3, 'head'); bridge(H3, H4, 'head')
cap(H4, (0, -1.008, 0.874), 'head')

# ---------------------------------------------------------------- bushy hanging tail, continued from the rump
prev = R00
for y, z, w, h, t in ((.650, .685, .052, .056, (0, -.8, .6)), (.740, .600, .082, .090, (0, -.65, .75)),
                      (.825, .480, .088, .095, (0, -.5, .85)), (.880, .360, .066, .072, (0, -.4, .92)),
                      (.915, .275, .034, .038, (0, -.4, .92))):
    r = ring(y, z, w, h, h, t); bridge(prev, r, 'tail'); prev = r
cap(prev, (0, .935, .222), 'tail')


# ---------------------------------------------------------------- limb loft (parallel-transported frames)
def loft(base, specs, hint=V((1, 0, 0))):
    c0 = sum((b.co for b in base), V()) / len(base)
    nrm = V()
    for i in range(len(base)):
        nrm += (base[i].co - c0).cross(base[(i + 1) % len(base)].co - c0)
    t0 = nrm.normalized()
    if t0.dot(c0 - V((0, c0.y, 0.70))) < 0: t0 = -t0
    u0 = (hint - t0 * hint.dot(t0)).normalized(); v0 = t0.cross(u0)
    angs = [math.atan2((b.co - c0).dot(v0), (b.co - c0).dot(u0)) for b in base]
    prev = base
    for c, t, ru, rv, reg in specs:
        t = V(t).normalized()
        u = (hint - t * hint.dot(t)).normalized(); v = t.cross(u)
        r = [bm.verts.new(V(c) + u * ru * math.cos(a) + v * rv * math.sin(a)) for a in angs]
        bridge(prev, r, reg); prev = r
    return prev


def quadloop(ra, rb, js):
    j0, j1 = js[0], js[-1] + 1
    return [ra[j % N] for j in range(j0, j1 + 1)] + [rb[j % N] for j in range(j1, j0 - 1, -1)]


D = (0, 0, -1)
for s in (1, -1):
    # hind: haunch -> stifle (forward) -> hock (back) -> paw
    end = loft(quadloop(R0, R1, HIND if s > 0 else HIND_R), [
        ((.135 * s, .400, .530), (0, -.1, -1), .068, .125, 'leg'),
        ((.130 * s, .375, .405), (0, .25, -1), .047, .082, 'leg'),
        ((.125 * s, .505, .255), (0, .6, -1), .031, .046, 'leg'),
        ((.125 * s, .495, .095), D, .028, .033, 'leg'),
        ((.125 * s, .475, .050), (0, -.4, -1), .048, .056, 'paw'),
        ((.126 * s, .450, .004), D, .056, .078, 'paw'),
    ])
    cap(end, (.126 * s, .448, 0), 'paw')
    # front: shoulder -> elbow -> straight forearm -> wrist -> paw
    end = loft(quadloop(R4, R5, FRONT if s > 0 else FRONT_R), [
        ((.138 * s, -.295, .445), D, .060, .098, 'leg'),
        ((.128 * s, -.285, .350), D, .042, .062, 'leg'),
        ((.124 * s, -.305, .220), D, .032, .039, 'leg'),
        ((.124 * s, -.312, .095), D, .029, .033, 'leg'),
        ((.125 * s, -.332, .050), (0, -.4, -1), .049, .055, 'paw'),
        ((.126 * s, -.355, .004), D, .058, .078, 'paw'),
    ])
    cap(end, (.126 * s, -.357, 0), 'paw')
    # ears: upright, pointed, cupped forward
    base = quadloop(H0, H1, EAR_L if s > 0 else EAR_R)
    root = sum((b.co for b in base), V()) / 4
    d = V((.28 * s, .12, 1)).normalized(); h = V((1, .35 * s, 0))
    end = loft(base, [(root + d * .028, d, .050, .022, 'ear'), (root + d * .068, d, .031, .013, 'ear')], hint=h)
    cap(end, root + d * .108, 'ear')

bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method='BEAUTY', ngon_method='BEAUTY')
me = bpy.data.meshes.new('Wolf')
bm.to_mesh(me); bm.free()
ob = bpy.data.objects.new('Wolf', me)
SC.collection.objects.link(ob)
for p in me.polygons: p.use_smooth = False
reg = [a.value for a in me.attributes['region'].data]

# ---------------------------------------------------------------- UVs (head gets 2x texels, like the cavepeople)
win = bpy.context.window; old_scene = win.scene
rest = [v.co.copy() for v in me.vertices]
head_v = {i for p in me.polygons if reg[p.index] in (1, 4) for i in p.vertices}
pivot = V((0, -.68, .90))
for i in head_v: me.vertices[i].co = pivot + (rest[i] - pivot) * 2.0
try:
    win.scene = SC
    bpy.context.view_layer.objects.active = ob; ob.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.0)
    bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(rotate=True, margin=0.012, scale=True)
    bpy.ops.object.mode_set(mode='OBJECT')
finally:
    win.scene = old_scene
for i, co in enumerate(rest): me.vertices[i].co = co

# ---------------------------------------------------------------- paint by 3D position / normal / region
RES = 128
NZ = np.random.default_rng(7).random((64, 64, 64))


def noise(p, f):
    q = np.array(p) * f
    i = np.floor(q).astype(int) % 64; fr = q - np.floor(q); fr = fr * fr * (3 - 2 * fr)
    c = np.array([[[NZ[(i[0] + a) % 64, (i[1] + b) % 64, (i[2] + d) % 64] for d in (0, 1)] for b in (0, 1)] for a in (0, 1)])
    for k in (2, 1, 0): c = c[..., 0] * (1 - fr[k]) + c[..., 1] * fr[k]
    return float(c)


def mix(a, b, t): t = min(1, max(0, t)); return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))
def ss(a, b, x): t = min(1, max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t)


COAT = (112, 106, 98); COAT_D = (70, 66, 63); SADDLE = (50, 47, 46); COAT_L = (150, 142, 128)
TAN = (138, 112, 80); CREAM = (190, 180, 160); EAR_IN = (146, 112, 98); BLACK = (24, 20, 19)
EYE = (186, 134, 44); CLAW = (46, 38, 32)


def paint(p, n, r):
    x, y, z = p; ax = abs(x)
    # fur: strokes stretched along the body
    t = noise((x, y * .45, z), 30) * .7 + noise(p, 70) * .3
    c = mix(COAT, COAT_D, .65) if t > .60 else mix(COAT, COAT_L, .55) if t < .40 else COAT
    under = ss(.0, -.6, n[2])
    if r in (0, 5):
        saddle = ss(.74, .84, z + (t - .5) * .10) * ss(-.55, -.35, y)
        c = mix(c, SADDLE, .85 * saddle * (1 if r == 0 else 0))
        c = mix(c, TAN, .45 * ss(.74, .64, z) * ss(.5, .62, z))
        c = mix(c, CREAM, max(under, ss(.62, .52, z + (t - .5) * .08)))
        c = mix(c, CREAM, .8 * ss(-.42, -.52, y) * ss(.80, .70, z + (t - .5) * .1))   # chest and throat bib
    if r == 5:
        c = mix(COAT_D if t > .5 else COAT, CREAM, .6 * under)
        c = mix(c, SADDLE, .7 * ss(.2, .8, n[1] + n[2] * .5))
        c = mix(c, BLACK, ss(.37, .30, z + (t - .5) * .08))
    if r in (2, 3):
        c = mix(c, TAN, .6 * ss(.60, .45, z))
        inner = ss(.2, .75, -n[0] * math.copysign(1, x))
        c = mix(c, CREAM, max(.75 * inner, .6 * ss(.22, .08, z)))
        if r == 3:
            if n[2] < -.7: return CLAW
            front = y < (-.385 if y < 0 else .42)
            if front and z < .028: c = CLAW if abs((ax - .126) % .036 - .018) < .009 else mix(c, COAT_D, .5)
    if r == 1:
        c = mix(c, COAT_D, .55 * ss(.945, .99, z))                                    # forehead / crown
        c = mix(c, CREAM, ss(.915, .865, z + (t - .5) * .04))                          # cheeks and lower jaw
        if y < -.83: c = mix(c, mix(TAN, COAT_D, .45), ss(.87, .90, z))                # muzzle bridge
        if y < -.835 and abs(z - .845 + (y + .84) * -.03) < .0075 and abs(n[2]) < .85: c = BLACK   # lip line
        if y < -.972 and z > .855: c = BLACK                                           # nose leather
        # eyes: dark rim, amber iris, pupil, pale brow spot
        dy, dz = y + .808, z - .933 - (y + .808) * .25
        if ax > .025:
            q = (dy / .025) ** 2 + (dz / .014) ** 2
            if ((dy + .004) / .018) ** 2 + ((dz - .031) / .010) ** 2 < 1: c = mix(c, CREAM, .75)
            if q < 1: c = BLACK
            if q < .45: c = EYE
            if (dy / .0065) ** 2 + (dz / .009) ** 2 < 1: c = BLACK
    if r == 4:
        c = mix(COAT_D, TAN, .4)
        if n[1] < -.35: c = mix(EAR_IN, CREAM, .5 * t)
        c = mix(c, BLACK, .85 * ss(1.050, 1.080, z))
    k = .86 + .20 * max(-.4, min(1, n[2] * .6 + .4))   # painted top light, same as the other assets
    return tuple(v * k for v in c)


uvl = me.uv_layers.active.data
img = np.zeros((RES, RES, 3)); filled = np.zeros((RES, RES), bool)
for poly in me.polygons:
    r = reg[poly.index]; n = tuple(poly.normal)
    uv = [uvl[i].uv * RES for i in poly.loop_indices]
    P = [me.vertices[i].co for i in poly.vertices]
    (x0, y0), (x1, y1), (x2, y2) = uv
    den = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2)
    if abs(den) < 1e-9: continue
    e = -0.6 / max(1, abs(den) ** 0.5)
    for py in range(max(0, int(min(y0, y1, y2)) - 1), min(RES, int(max(y0, y1, y2)) + 2)):
        for px in range(max(0, int(min(x0, x1, x2)) - 1), min(RES, int(max(x0, x1, x2)) + 2)):
            cx, cy = px + .5, py + .5
            a = ((y1 - y2) * (cx - x2) + (x2 - x1) * (cy - y2)) / den
            b = ((y2 - y0) * (cx - x2) + (x0 - x2) * (cy - y2)) / den
            g = 1 - a - b
            if a < e or b < e or g < e: continue
            a, b, g = [min(1, max(0, t)) for t in (a, b, g)]; s = a + b + g
            img[py, px] = paint(tuple((P[0] * a + P[1] * b + P[2] * g) / s), n, r); filled[py, px] = True
for _ in range(4):   # bleed into the gutters
    nf = filled.copy(); ni = img.copy()
    for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
        sh = np.roll(filled, (dy, dx), (0, 1)); si = np.roll(img, (dy, dx), (0, 1))
        m = sh & ~nf; ni[m] = si[m]; nf |= m
    img, filled = ni, nf
img[~filled] = COAT_D
bayer = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16.0 - .5
img = np.clip(np.floor((img + np.tile(bayer, (RES // 4, RES // 4))[..., None] * 8) / 8) * 8 + 4, 0, 255)


def save_png(name, rgba, path):
    h, w = rgba.shape[:2]
    old = bpy.data.images.get(name)
    if old: bpy.data.images.remove(old)
    im = bpy.data.images.new(name, w, h, alpha=False)
    im.pixels.foreach_set(rgba.astype(np.float32).ravel())
    im.filepath_raw = path; im.file_format = 'PNG'; im.save()
    return im


import os
os.makedirs(OUT, exist_ok=True)
im = save_png('wolf_tex', np.dstack([img / 255, np.ones((RES, RES))]), ROOT + r'\wolf_tex.png')
mat = bpy.data.materials.get('Wolf_MAT') or bpy.data.materials.new('Wolf_MAT')
mat.use_nodes = True; nt = mat.node_tree; nt.nodes.clear()
outn = nt.nodes.new('ShaderNodeOutputMaterial'); bs = nt.nodes.new('ShaderNodeBsdfPrincipled')
tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = im; tx.interpolation = 'Closest'
bs.inputs['Roughness'].default_value = 1.0
if 'Specular IOR Level' in bs.inputs: bs.inputs['Specular IOR Level'].default_value = 0.0
nt.links.new(tx.outputs['Color'], bs.inputs['Base Color']); nt.links.new(bs.outputs[0], outn.inputs['Surface'])
me.materials.append(mat)

# ---------------------------------------------------------------- multi-angle preview (2x2 sheet)
world = bpy.data.worlds.get('Wolf_World') or bpy.data.worlds.new('Wolf_World')
world.use_nodes = True
bg = next(n for n in world.node_tree.nodes if n.type == 'BACKGROUND')
bg.inputs['Color'].default_value = (.22, .24, .27, 1); bg.inputs['Strength'].default_value = 1.0
SC.world = world
sun = bpy.data.objects.new('Wolf_Sun', bpy.data.lights.new('Wolf_Sun', 'SUN'))
sun.data.energy = 3.0; sun.rotation_euler = (math.radians(40), math.radians(25), 0)
cam = bpy.data.objects.new('Wolf_Cam', bpy.data.cameras.new('Wolf_Cam'))
cam.data.type = 'ORTHO'
SC.collection.objects.link(sun); SC.collection.objects.link(cam); SC.camera = cam
SC.view_settings.view_transform = 'Standard'
SC.render.resolution_x, SC.render.resolution_y = 800, 600
SC.render.image_settings.file_format = 'PNG'
tiles = []
for name, d, scale in (('side', (1, 0, .04), 2.35), ('front', (0, -1, .08), 1.55),
                       ('three_quarter', (.75, -1, .45), 2.15), ('back_quarter', (-.8, 1, .5), 2.15)):
    d = V(d).normalized(); mid = V((0, -.04, .56))
    cam.location = mid + d * 6; cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler()
    cam.data.ortho_scale = scale
    SC.render.filepath = OUT + '\\wolf_' + name + '.png'
    bpy.ops.render.render(write_still=True, scene=SC.name)
    t = bpy.data.images.load(SC.render.filepath)
    a = np.empty(800 * 600 * 4, np.float32); t.pixels.foreach_get(a); bpy.data.images.remove(t)
    tiles.append(a.reshape(600, 800, 4))
sheet = np.vstack([np.hstack(tiles[2:]), np.hstack(tiles[:2])])   # image rows are bottom-up
save_png('wolf_preview', sheet, OUT + r'\wolf_preview.png')
bpy.data.images.remove(bpy.data.images['wolf_preview'])

# write only the wolf scene, so whatever else is open in this Blender session is left alone
bpy.data.libraries.write(ROOT + r'\Wolf_PS1.blend', {SC}, fake_user=True)
bm = bmesh.new(); bm.from_mesh(me)
open_edges = sum(not e.is_manifold for e in bm.edges); bm.free()
print('tris', len(me.polygons), 'verts', len(me.vertices), 'dims', [round(max(v.co[i] for v in me.vertices) - min(v.co[i] for v in me.vertices), 3) for i in range(3)],
      'non-manifold edges', open_edges, 'min z', round(min(v.co.z for v in me.vertices), 4), 'scene restored to', win.scene.name)
