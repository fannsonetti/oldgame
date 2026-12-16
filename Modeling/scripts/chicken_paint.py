# PRIMAL chicken textures: the rabbit's painter (smart UV at one texel density, painted by 3D position / normal /
# region, 4x4 ordered dither + 15-bit colour, Closest filtering). One 64 px texture per sex.
# Palette: plain landrace birds, browns, tans, reddish and off-white; nothing bright.
import bpy, math
import numpy as np
from mathutils import Vector as V

OUT = r'D:\Vibecoded\OldGame\Modeling'
RID = {'body': 0, 'head': 1, 'neck': 2, 'beak': 3, 'comb': 4, 'wattle': 5, 'wing': 6, 'feather': 7,
       'thigh': 8, 'shank': 9, 'toe': 10, 'tail': 11, 'eye': 12}
REF = 45.0   # texels per metre, as the rabbit and the cavepeople

PAL = {
    'Chicken_Hen': dict(
        back=(126, 82, 50), back_d=(80, 52, 34), fleck=(170, 128, 82), breast=(172, 134, 92), belly=(198, 172, 132),
        hackle=(178, 126, 62), hackle_d=(92, 60, 34), wing=(138, 84, 48), flight=(66, 46, 32), tail=(58, 42, 30), tail_e=(118, 84, 52),
        comb=(150, 66, 52), face=(158, 74, 58), shank=(160, 146, 100), thigh=(120, 84, 56)),
    'Chicken_Rooster': dict(
        back=(118, 50, 30), back_d=(74, 34, 24), fleck=(150, 72, 38), breast=(64, 46, 34), belly=(82, 60, 44),
        hackle=(192, 122, 56), hackle_d=(140, 78, 36), wing=(150, 82, 40), flight=(54, 40, 30), tail=(42, 34, 28), tail_e=(84, 64, 44),
        comb=(166, 48, 36), face=(160, 58, 44), shank=(150, 138, 96), thigh=(70, 50, 38)),
}
BEAK, BEAK_D, EYE, IRIS, SCALE_D, WHITE = (186, 166, 112), (118, 100, 70), (26, 18, 14), (176, 116, 44), (110, 100, 70), (206, 196, 176)

rng = np.random.default_rng(9); NZ = rng.random((64, 64, 64))


def noise(p, f):
    q = np.array(p) * f; i = np.floor(q).astype(int) % 64; fr = q - np.floor(q); fr = fr * fr * (3 - 2 * fr)
    def g(dx, dy, dz): return NZ[(i[0] + dx) % 64, (i[1] + dy) % 64, (i[2] + dz) % 64]
    x00 = g(0, 0, 0) * (1 - fr[0]) + g(1, 0, 0) * fr[0]; x10 = g(0, 1, 0) * (1 - fr[0]) + g(1, 1, 0) * fr[0]
    x01 = g(0, 0, 1) * (1 - fr[0]) + g(1, 0, 1) * fr[0]; x11 = g(0, 1, 1) * (1 - fr[0]) + g(1, 1, 1) * fr[0]
    y0 = x00 * (1 - fr[1]) + x10 * fr[1]; y1 = x01 * (1 - fr[1]) + x11 * fr[1]
    return y0 * (1 - fr[2]) + y1 * fr[2]


def mix(a, b, t): t = min(1, max(0, t)); return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))
def mul(a, k): return tuple(c * k for c in a)
def ss(a, b, x): t = min(1, max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t)


def painter(P):
    def plumage(p, n):
        """the body feathers: ground colour, flecked with darker and paler feather edges, buff underneath"""
        x, y, z = p
        t = noise(p, 70) * .7 + noise(p, 150) * .3
        c = P['back']
        if t > .64: c = mix(c, P['back_d'], .55)
        elif t < .34: c = mix(c, P['fleck'], .45)
        under = ss(-.1, -.7, n[2])
        c = mix(c, mix(P['breast'], P['belly'], ss(.16, .12, z)), under)
        c = mix(c, P['breast'], .6 * ss(-.03, -.08, y) * ss(.3, -.3, n[2]))   # the breast, seen from the front
        return c

    def paint(p, n, r):
        x, y, z = p; ax = abs(x)
        light = .84 + .22 * max(-.4, min(1, n[2] * .6 + .4))
        if r == RID['eye']:
            d = math.hypot(y + .148, z - .398)
            return EYE if d < .0022 else IRIS
        if r == RID['beak']: return mix(BEAK, BEAK_D, ss(.0, .8, n[2]) * .7)
        if r in (RID['comb'], RID['wattle']):
            c = mix(P['comb'], mul(P['comb'], .7), noise(p, 300) * .6)
            return mul(c, light)
        if r in (RID['shank'], RID['toe']):
            c = P['shank']
            if r == RID['shank'] and int(z * 260) % 2 == 0: c = mix(c, SCALE_D, .35)   # scale rings down the shank
            if r == RID['toe'] and n[2] < -.3: c = mix(c, SCALE_D, .5)
            return mul(c, light)
        if r == RID['feather']:
            # tail and flight feathers: dark, with a paler edge along each blade's length
            c = P['tail'] if y > .12 or z > .27 else P['flight']
            e = noise(p, 220)
            if e > .62: c = mix(c, P['tail_e'], .6)
            return mul(c, light)
        if r == RID['head']:
            c = mix(P['hackle'], P['face'], ss(.012, .018, ax) * ss(-.134, -.150, y))   # bare red face round the eye
            c = mix(c, P['face'], .7 * ss(.385, .375, z) * ss(-.14, -.155, y))             # and down to the wattles
            return mul(c, light)
        if r == RID['neck'] or (r == RID['body'] and z > .23 and y < -.07):
            # hackles: streaked, darker at the shaft, the streaks run down the neck
            ang = math.atan2(x, -(y + .11))
            streak = (math.sin(ang * 9 + noise(p, 60) * 3) + 1) * .5
            c = mix(P['hackle'], P['hackle_d'], .55 * ss(.55, .9, streak))
            c = mix(c, P['breast'], ss(-.2, -.8, n[1] * .5 + n[2] * .5) * .6)
            return mul(c, light)
        if r == RID['wing']:
            c = mix(P['wing'], P['back_d'], .5 * ss(.6, .75, noise(p, 90)))
            c = mix(c, P['flight'], ss(.07, .11, y))   # flight feathers toward the tip
            return mul(c, light)
        if r == RID['tail']:
            c = mix(plumage(p, n), P['tail'], .5)
            if n[2] < -.3 and y > .15 and P['breast'][0] < 100: c = mix(c, WHITE, .45)   # the rooster's pale fluff under the tail
            return mul(c, light)
        if r == RID['thigh']:
            return mul(mix(plumage(p, n), P['thigh'], .6), light)
        c = plumage(p, n)
        if z > .24 and y > .08 and P['breast'][0] < 100: c = mix(c, P['hackle'], .6 * ss(.08, .13, y))   # rooster saddle
        return mul(c, light)
    return paint


def unwrap(ob):
    for o in bpy.context.view_layer.objects: o.select_set(o == ob)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(55), island_margin=0.0, area_weight=0.0, scale_to_bounds=False)
    bpy.ops.uv.select_all(action='SELECT'); bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(rotate=True, margin=.02, scale=True)
    bpy.ops.object.mode_set(mode='OBJECT')
    me = ob.data; uvl = me.uv_layers.active.data
    a3 = sum(p.area for p in me.polygons)
    a2 = sum(abs((uvl[p.loop_indices[1]].uv - uvl[p.loop_indices[0]].uv).cross(uvl[p.loop_indices[2]].uv - uvl[p.loop_indices[0]].uv)) / 2 for p in me.polygons)
    need = REF / math.sqrt(a2 / a3); res = 32 if need <= 32 else 64 if need <= 64 else 128
    for l in uvl: l.uv *= need / res
    return res, need


def paint_mesh(ob, tex_name, paint=None, out=OUT, fill=None):
    """Paints ob into <out>\\<tex_name>.png and gives it its material. paint(p, n, region) -> rgb; default: its plumage."""
    res, need = unwrap(ob)
    me = ob.data; reg = me.attributes['region'].data; uvl = me.uv_layers.active.data; paint = paint or painter(PAL[ob.name])
    img = np.zeros((res, res, 3), float); filled = np.zeros((res, res), bool)
    for poly in me.polygons:
        r = reg[poly.index].value; n = tuple(poly.normal); li = list(poly.loop_indices)
        uv = [uvl[i].uv * res for i in li]; P = [me.vertices[me.loops[i].vertex_index].co for i in li]
        (x0, y0), (x1, y1), (x2, y2) = uv
        den = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2)
        if abs(den) < 1e-9: continue
        for py in range(max(0, int(min(y0, y1, y2)) - 1), min(res, int(max(y0, y1, y2)) + 2)):
            for px in range(max(0, int(min(x0, x1, x2)) - 1), min(res, int(max(x0, x1, x2)) + 2)):
                cx, cy = px + .5, py + .5
                a = ((y1 - y2) * (cx - x2) + (x2 - x1) * (cy - y2)) / den
                b = ((y2 - y0) * (cx - x2) + (x0 - x2) * (cy - y2)) / den; g = 1 - a - b
                e = -.6 / max(1, abs(den) ** .5)
                if a < e or b < e or g < e: continue
                a, b, g = [min(1, max(0, t)) for t in (a, b, g)]; s = a + b + g
                pos = (P[0] * a + P[1] * b + P[2] * g) / s
                img[py, px] = paint(tuple(pos), n, r); filled[py, px] = True
    for _ in range(4):
        nf = filled.copy(); ni = img.copy()
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            sh = np.roll(np.roll(filled, dy, 0), dx, 1); si = np.roll(np.roll(img, dy, 0), dx, 1)
            m = sh & ~nf; ni[m] = si[m]; nf |= m
        img, filled = ni, nf
    img[~filled] = fill or PAL[ob.name]['back_d']
    bayer = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16.0 - .5
    img = np.clip(np.floor((img + np.tile(bayer, (res // 4, res // 4))[..., None] * 8) / 8) * 8 + 4, 0, 255)
    im = bpy.data.images.get(tex_name) or bpy.data.images.new(tex_name, res, res, alpha=False)
    if im.size[0] != res: im.scale(res, res)
    im.pixels.foreach_set(np.concatenate([img / 255, np.ones((res, res, 1))], 2).astype(np.float32).ravel())
    im.filepath_raw = out + '\\' + tex_name + '.png'; im.file_format = 'PNG'; im.save()
    mat = bpy.data.materials.get(tex_name + '_MAT') or bpy.data.materials.new(tex_name + '_MAT')
    mat.use_nodes = True; nt = mat.node_tree
    for nd in list(nt.nodes): nt.nodes.remove(nd)
    outn = nt.nodes.new('ShaderNodeOutputMaterial'); bs = nt.nodes.new('ShaderNodeBsdfPrincipled')
    tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = im; tx.interpolation = 'Closest'; bs.inputs['Roughness'].default_value = 1
    for k in ('Specular IOR Level', 'Specular'):
        if k in bs.inputs: bs.inputs[k].default_value = 0
    nt.links.new(tx.outputs['Color'], bs.inputs['Base Color']); nt.links.new(bs.outputs[0], outn.inputs['Surface'])
    me.materials.clear(); me.materials.append(mat)
    print(ob.name, 'texels/m', REF, 'needs', round(need, 1), 'px ->', res, 'filled', round(float(filled.mean()), 3))
