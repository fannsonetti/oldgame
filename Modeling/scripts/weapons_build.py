"""PS1-style stone-age weapon pack for Primal (v2). Low-poly, flat-shaded, one 128px point-filtered atlas,
48 texels/m. Every part is a loft (rings along a path), UV'd as it is built.
Run inside the live Blender through Blender MCP: exec(open(r'...\\weapons_build.py').read())
Replaces all objects in the open scene. Outputs: Weapons_PS1.blend, Weapons/*.fbx, weapons_tex.png, previews.
"""
import bpy, bmesh, random, math
from pathlib import Path
from mathutils import Vector
import numpy as np

ROOT = Path(r'D:\Vibecoded\OldGame\Modeling')
OUT = ROOT / 'Weapons'
OUT.mkdir(exist_ok=True)
random.seed(11)
scene = bpy.context.scene
for o in list(bpy.data.objects): bpy.data.objects.remove(o)
for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.images, bpy.data.cameras, bpy.data.lights):
    for d in list(coll):
        if d.users == 0: coll.remove(d)

# --- Atlas 128x128, tile rects (x, y, w, h) ---
RES, D = 128, 48.0
WOOD, DARK, STONE, FLINT, BONE, HIDE, SINEW, OCHRE = range(8)
RECT = [(0, 0, 32, 128), (32, 0, 32, 128), (64, 0, 32, 32), (96, 0, 32, 32),
        (64, 32, 32, 32), (96, 32, 32, 32), (64, 64, 32, 32), (96, 64, 32, 32)]
BASE = [(122, 82, 46), (76, 50, 31), (122, 118, 108), (66, 64, 74),
        (202, 188, 148), (104, 64, 36), (168, 142, 96), (152, 50, 28)]
rng = np.random.default_rng(11)

def blocky(h, w, cell):
    g = rng.random((h // cell + 2, w // cell + 2))
    return np.kron(g, np.ones((cell, cell)))[:h, :w]

px = np.zeros((RES, RES, 3)); px[:] = (60, 50, 40)
for t, (x0, y0, w, h) in enumerate(RECT):
    yy, xx = np.mgrid[0:h, 0:w]
    k = 1 + 0.22 * (blocky(h, w, 3) - 0.5) + 0.10 * (rng.random((h, w)) - 0.5)
    if t in (WOOD, DARK):
        k = k - 0.24 * (((xx + np.round(1.5 * np.sin(yy / 9 + xx))).astype(int) % 5) == 0) + 0.09 * ((xx % 5) == 2)
        for _ in range(7):
            cx, cy = rng.integers(2, w - 2), rng.integers(4, h - 4)
            r = ((xx - cx) / 1.6) ** 2 + ((yy - cy) / 2.8) ** 2
            k = k - 0.32 * (r < 1) + 0.12 * ((r >= 1) & (r < 2.4))
    if t in (STONE, FLINT):
        k = k + 0.20 * (blocky(h, w, 5) > 0.7) - 0.20 * (blocky(h, w, 4) < 0.25)
    if t == FLINT:
        for _ in range(7):
            cx, cy = rng.integers(0, w), rng.integers(0, h); r = np.hypot(xx - cx, yy - cy)
            k = k + 0.30 * ((r.astype(int) % 4) == 0) * (r < 9)
    if t == BONE:
        k = k - 0.14 * ((xx + yy // 6) % 7 == 0) - 0.25 * (rng.random((h, w)) < 0.04)
    if t in (HIDE, SINEW):
        p = 4 if t == HIDE else 3
        k = k - 0.38 * (((yy + xx // 5) % p) == 0) + 0.12 * (((yy + xx // 5) % p) == 1)
    if t == OCHRE:
        k = k - 0.22 * (blocky(h, w, 4) < 0.3)
    px[y0:y0 + h, x0:x0 + w] = np.array(BASE[t]) * k[..., None]
bayer = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16.0 - 0.5
px = np.clip(np.floor((px + np.tile(bayer, (RES // 4, RES // 4))[..., None] * 8) / 8) * 8 + 4, 0, 255)
img = bpy.data.images.new('weapons_tex', RES, RES, alpha=False)
img.pixels.foreach_set(np.concatenate([px / 255, np.ones((RES, RES, 1))], 2).astype(np.float32).ravel())
img.filepath_raw = str(OUT / 'weapons_tex.png'); img.file_format = 'PNG'; img.save()

mat = bpy.data.materials.new('Weapons_MAT'); mat.use_nodes = True
bsdf = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
bsdf.inputs['Roughness'].default_value = 1
if 'Specular IOR Level' in bsdf.inputs: bsdf.inputs['Specular IOR Level'].default_value = 0
tex = mat.node_tree.nodes.new('ShaderNodeTexImage'); tex.image = img; tex.interpolation = 'Closest'
mat.node_tree.links.new(tex.outputs['Color'], bsdf.inputs['Base Color'])

def loft(tile, rings, n=6, jitter=0.0, side=(1, 0, 0), twist=0.0):
    """rings = [(centre, rx, ry)]; rx runs along `side`, ry across it. rx=ry=0 makes a point. Ends are capped."""
    C = [Vector(r[0]) for r in rings]
    bm = bmesh.new(); uvl = bm.loops.layers.uv.new('UVMap')
    verts = []
    for i, (c, (_, rx, ry)) in enumerate(zip(C, rings)):
        d = (C[min(i + 1, len(C) - 1)] - C[max(i - 1, 0)]).normalized()
        s = Vector(side); s = (s - d * s.dot(d)).normalized(); t = d.cross(s)
        if rx == 0 and ry == 0:
            verts.append([bm.verts.new(c)] * n); continue
        ring = []
        for j in range(n):
            a = j * math.tau / n + twist
            wob = Vector([random.uniform(-jitter, jitter) for _ in range(3)])
            ring.append(bm.verts.new(c + s * math.cos(a) * rx + t * math.sin(a) * ry + wob))
        verts.append(ring)
    length = [0.0]
    for a, b in zip(C, C[1:]): length.append(length[-1] + (b - a).length)
    perim = max(math.pi * (rx + ry) for _, rx, ry in rings)
    x0, y0, w, h = RECT[tile]
    k = min(D, (w - 2) / max(perim, 1e-6), (h - 2) / max(length[-1], 1e-6))  # fixed density, shrink to fit
    ou = random.uniform(0, max(0, w - 2 - perim * k)); ov = random.uniform(0, max(0, h - 2 - length[-1] * k))
    uv = lambda u, v: ((x0 + 1 + u) / RES, (y0 + 1 + v) / RES)

    def face(pairs):
        seen, vs, uvs = set(), [], []
        for v, q in pairs:
            if v not in seen: seen.add(v); vs.append(v); uvs.append(q)
        if len(vs) < 3: return
        f = bm.faces.new(vs)
        for l, q in zip(f.loops, uvs): l[uvl].uv = q

    for i in range(len(C) - 1):
        v0, v1 = ov + length[i] * k, ov + length[i + 1] * k
        for j in range(n):
            u0, u1 = ou + perim * k * j / n, ou + perim * k * (j + 1) / n
            m = (j + 1) % n
            face([(verts[i][j], uv(u0, v0)), (verts[i][m], uv(u1, v0)),
                  (verts[i + 1][m], uv(u1, v1)), (verts[i + 1][j], uv(u0, v1))])
    for i, flip in ((0, True), (len(C) - 1, False)):
        _, rx, ry = rings[i]
        if rx == 0 and ry == 0: continue
        cap = [(verts[i][j], uv(w / 2 - 1 + math.cos(j * math.tau / n) * rx * k,
                                h / 2 - 1 + math.sin(j * math.tau / n) * ry * k)) for j in range(n)]
        face(cap[::-1] if flip else cap)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    me = bpy.data.meshes.new('part'); bm.to_mesh(me); bm.free()
    me.materials.append(mat)
    ob = bpy.data.objects.new('part', me); scene.collection.objects.link(ob)
    return ob

def tube(tile, pts, radii, n=6, jitter=0.0, **kw):
    return loft(tile, [(p, r, r) for p, r in zip(pts, radii)], n, jitter, **kw)

def wrap(z0, z1, r, tile=HIDE, x=0.0, n=6):
    """lashing band: bevelled so it reads as cord wound round the shaft"""
    e = min(0.008, (z1 - z0) / 4)
    return tube(tile, [(x, 0, z0), (x, 0, z0 + e), (x, 0, z1 - e), (x, 0, z1)], [r * 0.86, r, r, r * 0.86], n)

def cord(a, b, r=0.006, tile=SINEW):
    return tube(tile, [a, b], [r, r], 4)

def weapon(name, parts):
    bpy.ops.object.select_all(action='DESELECT')
    for p in parts: p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    ob = bpy.context.object; ob.name = name; ob.data.name = name + '_Mesh'
    return ob  # origin at grip, business end towards +Z

W = []
# 1 Club: bent hardwood limb swelling into a gnarled burl, branch stubs, hide grip, flared butt
W.append(weapon('Club', [
    tube(WOOD, [(0, 0, -.15), (0, 0, -.12), (0, 0, -.09), (0, 0, .14), (.008, 0, .32), (.018, 0, .44),
                (.022, .004, .54), (.016, 0, .62), (.012, 0, .665)],
         [.030, .036, .023, .026, .034, .060, .074, .052, .018], 7, .005),
    tube(DARK, [(.045, 0, .47), (.105, 0, .50)], [.024, .012], 5, .002, side=(0, 1, 0)),
    tube(DARK, [(-.02, .02, .54), (-.065, .06, .59)], [.022, .008], 5, .002),
    tube(DARK, [(.02, -.04, .57), (.025, -.09, .60)], [.02, .008], 5, .002),
    wrap(-.09, .10, .031), wrap(.095, .115, .034, SINEW),
    cord((.02, -.03, -.08), (.045, -.035, -.20), .005, HIDE)]))

# 2 Stone axe: curved haft, knapped head (blunt poll, wide sharp bit) seated through it, cross lashing
W.append(weapon('StoneAxe', [
    tube(WOOD, [(-.012, 0, -.13), (-.006, 0, -.10), (0, 0, .06), (.008, 0, .24), (0, 0, .38), (0, 0, .47), (-.004, 0, .50)],
         [.028, .022, .021, .019, .028, .030, .016], 6, .002),
    loft(STONE, [((-.085, 0, .41), .022, .016), ((-.055, 0, .41), .040, .030), ((0, 0, .41), .046, .034),
                 ((.065, 0, .41), .048, .027), ((.12, 0, .40), .068, .014), ((.16, 0, .395), .082, .002)],
         6, .004, side=(0, 0, 1), twist=math.pi / 6),
    cord((-.032, -.036, .35), (.034, -.036, .47)), cord((.034, -.036, .35), (-.032, -.036, .47)),
    cord((-.032, .036, .35), (.034, .036, .47)), cord((.034, .036, .35), (-.032, .036, .47)),
    wrap(.335, .36, .033, SINEW), wrap(.455, .48, .033, SINEW), wrap(-.09, .08, .027)]))

# 3 Flint spear: tapered shaft, notched leaf point, sinew socket, ochre bands, two feathers
spear = [
    tube(WOOD, [(0, 0, -.62), (0, 0, -.55), (.004, 0, .2), (0, 0, .75), (0, 0, 1.17)], [.006, .018, .019, .017, .015], 6, .0015),
    loft(FLINT, [((0, 0, 1.13), .010, .008), ((0, 0, 1.17), .030, .011), ((0, 0, 1.19), .022, .012),
                 ((0, 0, 1.235), .052, .015), ((0, 0, 1.31), .038, .012), ((0, 0, 1.41), 0, 0)], 4, .0025),
    wrap(1.08, 1.17, .022, SINEW), cord((-.024, -.012, 1.15), (.022, -.012, 1.20), .005),
    cord((.024, -.012, 1.15), (-.022, -.012, 1.20), .005),
    wrap(.99, 1.02, .020, OCHRE), wrap(.945, .96, .020, OCHRE), wrap(-.09, .13, .025)]
for sx, drop, tile in ((-1, .22, BONE), (1, .17, OCHRE)):
    top = Vector((sx * .02, 0, 1.09)); mid = Vector((sx * .05, 0, 1.04))
    spear.append(cord(top, mid, .003))
    spear.append(loft(tile, [(mid, .003, .002), ((sx * .068, 0, mid.z - drop * .35), .022, .003),
                             ((sx * .072, 0, mid.z - drop * .75), .017, .003), ((sx * .065, 0, mid.z - drop), 0, 0)], 4))
W.append(weapon('Spear', spear))

# 4 Bone knife: curved sharpened bone with a double-condyle pommel
W.append(weapon('BoneKnife', [
    loft(BONE, [((0, 0, .055), .022, .012), ((.002, 0, .09), .034, .011), ((.008, 0, .16), .030, .009),
                ((.020, 0, .23), .021, .006), ((.042, 0, .30), 0, 0)], 4, .001),
    tube(BONE, [(0, 0, -.07), (0, 0, .07)], [.017, .015], 6),
    tube(BONE, [(-.006, 0, -.06), (-.019, 0, -.08), (-.024, 0, -.10), (-.018, 0, -.112)], [.012, .019, .017, .005], 6),
    tube(BONE, [(.006, 0, -.06), (.019, 0, -.08), (.024, 0, -.095), (.018, 0, -.106)], [.012, .017, .015, .005], 6),
    wrap(-.055, .045, .022), wrap(.048, .068, .024, SINEW)]))

# 5 Stone maul: grooved river boulder lashed into a forked haft
maul = [
    tube(DARK, [(0, 0, -.17), (0, 0, -.13), (0, 0, -.10), (.006, 0, .25), (0, 0, .52), (0, 0, .62)],
         [.036, .042, .029, .028, .036, .040], 7, .003),
    loft(STONE, [((-.17, 0, .66), .045, .045), ((-.14, 0, .66), .088, .082), ((-.07, 0, .665), .105, .098),
                 ((-.035, 0, .66), .074, .070), ((.035, 0, .66), .074, .070), ((.075, 0, .655), .112, .100),
                 ((.14, 0, .66), .086, .080), ((.168, 0, .66), .040, .040)], 7, .009, side=(0, 0, 1)),
    wrap(.52, .575, .044, SINEW), wrap(-.10, .14, .036), wrap(.135, .16, .039, SINEW)]
for y in (-.076, .076):
    maul += [cord((-.035, y * .5, .55), (.030, y, .68), .009), cord((.035, y * .5, .55), (-.030, y, .68), .009),
             cord((-.030, y, .68), (.030, y * .35, .745), .009), cord((.030, y, .68), (-.030, y * .35, .745), .009)]
W.append(weapon('StoneMaul', maul))

# 6 Spiked club: scorched flat-headed club set with two rows of flint teeth
spiked = [
    loft(DARK, [((0, 0, -.14), .030, .030), ((0, 0, -.11), .036, .036), ((0, 0, -.08), .023, .023), ((0, 0, .18), .027, .025),
                ((0, 0, .34), .042, .030), ((0, 0, .58), .060, .034), ((0, 0, .68), .052, .030), ((0, 0, .73), .020, .012)], 6, .003),
    wrap(-.08, .11, .031), wrap(.105, .125, .034, OCHRE), wrap(.64, .665, .060, SINEW)]
for sx in (-1, 1):
    for i, z in enumerate((.36, .44, .52, .60)):
        edge = sx * (.042 + .018 * min(1, i / 2))
        spiked.append(loft(FLINT, [((edge * .7, 0, z), .030, .012), ((edge + sx * .028, 0, z + .008), .022, .007),
                                   ((edge + sx * .065, 0, z + .032), 0, 0)], 4, .002, side=(0, 0, 1)))
spiked.append(loft(FLINT, [((0, 0, .71), .018, .012), ((0, 0, .75), .016, .007), ((.004, 0, .80), 0, 0)], 4))
W.append(weapon('SpikedClub', spiked))

for ob in W:
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True)
    bpy.ops.export_scene.fbx(filepath=str(OUT / f'{ob.name}_PS1.fbx'), use_selection=True,
                             apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                             path_mode='COPY', embed_textures=True)
    print(ob.name, 'tris', len(ob.data.polygons), 'size', [round(v, 2) for v in ob.dimensions])

# --- Preview: row layout, one render sample and no filter (PS1), upscaled with hard pixels ---
for ob, x in zip(W, (-.95, -.55, -.17, .17, .55, 1.02)): ob.location.x = x
cam = bpy.data.objects.new('Cam', bpy.data.cameras.new('Cam')); scene.collection.objects.link(cam)
cam.data.type = 'ORTHO'; scene.camera = cam
for eng in ('BLENDER_EEVEE', 'BLENDER_EEVEE_NEXT'):
    try: scene.render.engine = eng; break
    except TypeError: pass
scene.eevee.taa_render_samples = 1
scene.render.filter_size = 0.01
scene.view_settings.view_transform = 'Standard'
world = bpy.data.worlds.new('W'); scene.world = world; world.use_nodes = True
bg = next(n for n in world.node_tree.nodes if n.type == 'BACKGROUND')
bg.inputs['Color'].default_value = (0.09, 0.08, 0.07, 1); bg.inputs['Strength'].default_value = 3.0
sun = bpy.data.objects.new('Sun', bpy.data.lights.new('Sun', 'SUN')); scene.collection.objects.link(sun)
sun.data.energy = 3.0; sun.rotation_euler = (math.radians(50), 0, math.radians(30))

def shot(name, pos, target, scale, res):
    cam.location = pos; cam.rotation_euler = (Vector(target) - Vector(pos)).to_track_quat('-Z', 'Y').to_euler()
    cam.data.ortho_scale = scale; scene.render.resolution_x, scene.render.resolution_y = res
    path = str(OUT / name); scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(path, check_existing=False); w, h = im.size
    a = np.array(im.pixels[:], dtype=np.float32).reshape(h, w, 4).repeat(3, 0).repeat(3, 1)
    big = bpy.data.images.new(name + '_x3', w * 3, h * 3, alpha=True)
    big.pixels.foreach_set(a.ravel()); big.filepath_raw = path; big.file_format = 'PNG'; big.save()
    bpy.data.images.remove(im); bpy.data.images.remove(big)

shot('weapons_preview.png', (0, -5, .39), (0, 0, .39), 2.45, (400, 340))
shot('weapons_preview_3q.png', (2.2, -4, 1.6), (0, 0, .39), 2.5, (400, 340))
for ob in W: ob.hide_render = ob.name == 'Spear'
for ob, x in zip((W[0], W[1], W[3], W[4], W[5]), (-.66, -.30, 0, .36, .76)): ob.location.x = x
shot('weapons_closeup.png', (.6, -4, 1.1), (.04, 0, .30), 1.75, (420, 300))
for ob, x in zip(W, (-.95, -.55, -.17, .17, .55, 1.02)): ob.hide_render = False; ob.location.x = x
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT / 'Weapons_PS1.blend'))
print('done')
