"""Cacti and rocks. exec after environment_lib.py and the textures, then build_cacti() / build_rocks('Boulder_A')."""

# ================================================================ cacti  (one part 'Cactus': slot 0 ribbed skin, 1 pad skin)

CACTUS = ('cactus_skin', 'cactus_pad')


def flesh(m, path, radii, sides=8, low=.7):
    """A ribbed stem with a domed end: the texture's ribs run up it, whole tiles round it."""
    p = m.part('Cactus', *CACTUS); n = len(path) - 1; v = path[0].z; tiles = max(1, round(max(radii) * math.tau * PX / 32))
    R = [[c + (x * math.cos(a) + y * math.sin(a)) * r for a in (math.tau * s / sides for s in range(sides))] for (c, x, y), r in zip(ring_path(path, sides), radii)]
    for i in range(n):
        l = math.hypot((path[i + 1] - path[i]).length, radii[i + 1] - radii[i]); c0, c1 = [grey(low + (1 - low) * min(1, max(0, path[k].z) / .5)) for k in (i, i + 1)]
        for s in range(sides):
            j = (s + 1) % sides; u0, u1 = s / sides * tiles, (s + 1) / sides * tiles
            if radii[i + 1] < .001: p.face([R[i][s], R[i][j], path[i + 1]], [(u0, v), (u1, v), ((u0 + u1) / 2, v + l)], [c0, c0, c1])
            else: p.face([R[i][s], R[i][j], R[i + 1][j], R[i + 1][s]], [(u0, v), (u1, v), (u1, v + l), (u0, v + l)], [c0, c0, c1, c1])
        v += l


def column(m, base, h, r, bow=0., sides=8, waist=.82):
    b = Vector(base); d = yaw_dir(m.U(0, 360), 0) * bow
    flesh(m, [b - UP * .2, b + UP * h * .3 + d * .3, b + UP * (h * .66) + d * .8, b + UP * (h - r * .8) + d, b + UP * (h - r * .25) + d, b + UP * h + d], [r * waist, r, r * 1.04, r * .86, r * .52, 0], sides)


def arm(m, yaw, z, r_stem, r, out, up, sides=6):
    """An arm: straight out of the stem, round a tight elbow, then up."""
    d = yaw_dir(yaw, 0); s = UP * z + d * r_stem * .7; e = s + d * (out + .02)
    flesh(m, [s, s + d * out * .7 + UP * r * .1, s + d * out + UP * r * 1.3, e + UP * (up - r * .8), e + UP * (up - r * .22), e + UP * up], [r * .78, r * .95, r * 1.04, r * .9, r * .52, 0], sides, low=1)


def pad(m, at, up, face, size, tint=(1, 1, 1)):
    """A prickly-pear pad: a thick eight-cornered paddle, narrow at the joint. Returns the points round its rim."""
    p = m.part('Cactus', *CACTUS); up = up.normalized(); f = (face - up * face.dot(up)).normalized(); s = up.cross(f); L, W = size, size * .4
    P = [at + s * x * W + up * y * L for x, y in ((0, .0), (.75, .24), (1, .56), (.72, .88), (.0, 1), (-.72, .88), (-1, .56), (-.75, .24))]
    for sg in (1, -1):
        mid = at + up * L * .56 + f * sg * size * .13
        for i in range(8):
            q = [P[i], P[(i + 1) % 8], mid][::sg]
            p.face(q, [((v - at).dot(s) * 2 + .5, (v - at).dot(up)) for v in q], [grey(1 if v is mid else .72 if v.z < .1 else .92, 0, tint) for v in q], 1)
    return P


def fruit(m, at, d, s=.07):
    p = m.part('Cactus', *CACTUS); x = d.orthogonal().normalized(); y = d.cross(x); r = [at + d * s * .9 + (x * math.cos(a) + y * math.sin(a)) * s * .55 for a in (0, 2.094, 4.189)]
    for i in range(3):
        j = (i + 1) % 3; p.face([at, r[j], r[i]], [(0, 0), (.1, .1), (0, .1)], [(1, .3, .5, 0)] * 3, 1); p.face([r[i], r[j], at + d * s * 1.5], [(0, 0), (.1, 0), (0, .1)], [(1, .42, .6, 0)] * 3, 1)


def saguaro(m, h, r, arms=(), bow=.04):
    column(m, (0, 0, 0), h, r, bow, 9 if h > 2 else 8)
    for yaw, z, k, out, up in arms: arm(m, yaw, z * h, r, r * k, out, up * h)
    return r, h


def barrel(m, balls):
    for x, y, r, h in balls:
        b = Vector((x, y, 0)); flesh(m, [b - UP * .12, b + UP * h * .22, b + UP * h * .58, b + UP * h * .88, b + UP * h * .97], [r * .75, r, r * .98, r * .55, 0], 9)
        for i in range(4): o = yaw_dir(i * 90 + r * 57, 0); fruit(m, b + UP * h * .92 + o * r * .3, (UP * 2 + o).normalized(), .055)
    return balls[0][2], balls[0][3]


def prickly(m, stems, levels, size):
    top = 0
    for i in range(stems):
        o = yaw_dir(i * 360 / stems + m.U(-20, 20), 0); row = [(o * m.U(.06, .2) - UP * .08, (UP + o * m.U(.2, .5)).normalized(), o, size)]
        for lv in range(levels):
            nxt = []
            for at, up, face, s in row:
                P = pad(m, at, up, face, s, (1, 1, 1) if lv else (.9, .92, .8)); top = max(top, max(v.z for v in P)); side = up.cross(face).normalized()
                if lv < levels - 1:
                    for k in m.rng.sample([3, 4, 5], 2):
                        nxt.append((P[k] - up * s * .05, (up + side * (4 - k) * m.U(.5, .8) + UP * .3).normalized(), (face + side * m.U(-.9, .9)).normalized(), s * m.U(.72, .9)))
                else:
                    for k in (3, 4, 5):
                        if m.rng.random() < .5: fruit(m, P[k], ((P[k] - at).normalized() + UP * .3).normalized())
            row = nxt
    return size * .55, top


def organ(m, pipes):
    for x, y, h, r in pipes: column(m, (x, y, 0), h, r, .12, 7, .7)
    return .34, max(p[2] for p in pipes)


CACTI = {
    'Saguaro_A': (saguaro, dict(h=1.6, r=.15)),
    'Saguaro_B': (saguaro, dict(h=2.5, r=.19, arms=[(20, .42, .68, .34, .34)])),
    'Saguaro_C': (saguaro, dict(h=3.3, r=.23, arms=[(0, .36, .7, .42, .42), (165, .47, .62, .36, .30)])),
    'Saguaro_D': (saguaro, dict(h=4.4, r=.28, arms=[(10, .34, .72, .52, .46), (130, .44, .66, .46, .42), (235, .38, .6, .44, .26), (300, .56, .55, .38, .28)], bow=.12)),
    'BarrelCactus_A': (barrel, dict(balls=[(0, 0, .30, .72)])),
    'BarrelCactus_B': (barrel, dict(balls=[(0, 0, .27, .52), (.46, .14, .20, .36), (-.12, .42, .17, .28), (.2, -.38, .14, .22)])),
    'PricklyPear_A': (prickly, dict(stems=4, levels=2, size=.46)),
    'PricklyPear_B': (prickly, dict(stems=4, levels=3, size=.54)),
    'OrganPipe_A': (organ, dict(pipes=[(0, 0, 2.5, .13), (.26, .08, 2.0, .12), (-.2, .2, 2.2, .12), (-.14, -.24, 1.6, .11), (.16, -.28, 1.2, .11), (.1, .36, 1.35, .10), (-.42, -.02, .95, .10)])),
}

# ================================================================ rocks  (one part 'Rock', one material, faceted, 64 texels a metre)

def rock_mesh(m, mat, solids, tris=76, low=-.3, tops=1.):
    """solids: [(centre, half sizes, planes, rough, yaw)]. Each is a ball cut by flat planes (the joints real stone breaks along), roughened,
    reduced to its share of `tris` and cut off at `low`: the buried underside is never built."""
    import bmesh
    p = m.part('Rock', mat)
    for c, half, planes, rough, yaw in solids:
        bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=4, radius=1); seed = Vector((m.U(0, 99), m.U(0, 99), m.U(0, 99))); rot = Matrix.Rotation(math.radians(yaw), 3, 'Z')
        for v in bm.verts:
            q = v.co.copy()
            for d, k in planes:
                d = Vector(d).normalized(); e = q.dot(d)
                if e > k: q -= d * (e - k) * .93
            q *= 1 + rough * noise.noise(q * 1.6 + seed) + rough * .45 * noise.noise(q * 4 + seed); v.co = rot @ Vector((q.x * half[0], q.y * half[1], q.z * half[2])) + Vector(c)
        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, low), plane_no=(0, 0, 1), clear_inner=True)
        me = bpy.data.meshes.new('tmp'); bm.to_mesh(me); bm.free()
        ob = bpy.data.objects.new('tmp', me); bpy.context.scene.collection.objects.link(ob); me.calc_loop_triangles()
        md = ob.modifiers.new('d', 'DECIMATE'); md.ratio = tris / len(solids) / len(me.loop_triangles); md.use_collapse_triangulate = True
        ev = ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
        for f in ev.polygons:
            q = [ev.vertices[i].co.copy() for i in f.vertices]; n = f.normal; ax = max(range(3), key=lambda i: abs(n[i]) * (tops if i == 2 else 1)); sh = m.U(.86, 1.0) * (.9 + .1 * max(0, n.z))
            uv = [(v.x, v.y) if ax == 2 else (v.y if n.x > 0 else -v.y, v.z) if ax == 0 else (-v.x if n.y > 0 else v.x, v.z) for v in q]
            p.face(q, uv, [grey(sh * (.72 + .28 * min(1, max(0, v.z + .02) / .22))) for v in q])
        bpy.data.objects.remove(ob); bpy.data.meshes.remove(me)


def columns(m, mat, cells, r=.27):
    """Basalt: a clump of joined six-sided columns, broken off at different heights, leaning together."""
    p = m.part('Rock', mat); lean = Vector((.16, .05, 0))
    for cx, cy, h in cells:
        c = Vector((cx, cy, 0)); tilt = Vector((m.U(-.22, .22), m.U(-.22, .22), 0)); P = [c + yaw_dir(k * 60, 0) * r for k in range(6)]; sh = m.U(.82, 1)
        top = [v + lean * h + UP * (h + (v - c).dot(tilt)) for v in P]; foot = [v - lean * .3 - UP * .3 for v in P]
        for k in range(6):
            j = (k + 1) % 6; out = c + ((P[k] + P[j]) / 2 - c) * 2
            if any((Vector((x, y, 0)) - out).length < r * .5 and hh >= h + .12 for x, y, hh in cells): continue          # hidden against a taller neighbour
            c0, c1 = grey(sh * .6), grey(sh * (.88 + .1 * (k % 2))); p.face([foot[k], foot[j], top[j], top[k]], [(k * r, -.3), (k * r + r, -.3), (k * r + r, top[j].z), (k * r, top[k].z)], [c0, c0, c1, c1])
        p.face(top, [(v.x, v.y) for v in top], [grey(1)] * 6)


X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)
ROCKS = {
    # five temperate boulders, the size of the old procedural rock (about 1.2 x 1.0 m radius, .9 m tall) so the scatter's scales still fit
    'Boulder_A': ('rock_granite', dict(solids=[((0, 0, .16), (1.22, 1.02, .82), [((1, .3, .5), .72), ((-.6, .8, .3), .74), ((-.3, -1, .2), .78), ((.2, .1, 1), .84)], .16, 0)])),
    'Boulder_B': ('rock_granite', dict(solids=[((0, 0, .22), (1.15, .95, 1.0), [(X, .62), ((-1, .1, .2), .6), (Y, .62), ((0, -1, .25), .58), ((.35, .1, 1), .62)], .09, 18)])),
    'Boulder_C': ('rock_granite', dict(solids=[((0, 0, .08), (1.34, 1.05, .62), [((.12, .06, 1), .5), ((1, .4, .1), .74), ((-.8, .7, .1), .7), ((-.2, -1, .3), .66)], .10, 40)])),
    'Boulder_D': ('rock_granite', dict(solids=[((.05, 0, .25), (1.0, .88, 1.42), [((1, .2, .55), .5), ((-1, .3, .38), .52), ((.1, 1, .4), .55), ((-.1, -1, .6), .5)], .11, 70)])),
    'Boulder_E': ('rock_granite', dict(solids=[((-.5, .05, .2), (.82, .98, .95), [((1, .1, .12), .42), ((-.5, .6, .6), .74), ((0, -1, .3), .72)], .10, 0),
                                               ((.55, -.08, .06), (.70, .9, .74), [((-1, .05, -.1), .40), ((.5, -.3, 1), .62), ((.6, 1, .2), .7)], .10, 0)], tris=96)),
    'Sandstone_A': ('rock_sandstone', dict(solids=[((0, 0, .0), (1.2, 1.0, .5), [(Z, .7), (X, .8), ((-1, .4, 0), .76)], .12, 0), ((.12, .05, .48), (.92, .8, .36), [(Z, .7), ((0, 0, -1), .7), (Y, .8)], .14, 30),
                                                   ((-.02, -.05, .84), (1.08, .86, .30), [(Z, .7), ((0, 0, -1), .7), ((1, -.6, 0), .74)], .13, 65)], tris=150, tops=.8)),
    'Sandstone_B': ('rock_sandstone', dict(solids=[((-.1, 0, .12), (1.32, 1.0, .66), [(Z, .62), (X, .66), ((-1, .1, 0), .72), (Y, .7), ((.1, -1, 0), .64)], .07, 8),
                                                   ((.2, .12, .66), (.82, .70, .42), [(Z, .6), (X, .7), ((-1, 0, 0), .66), ((0, -1, 0), .62)], .07, 20)], tris=120, tops=.8)),
    'Limestone_A': ('rock_limestone', dict(solids=[((0, 0, .18), (1.2, 1.02, .88), [((.1, 0, 1), .66), ((1, .5, .1), .78), ((-1, -.2, .1), .76)], .26, 0)], tris=92)),
    'Limestone_B': ('rock_limestone', dict(solids=[((-.55, .1, .15), (.46, .92, 1.15), [((-1, 0, .3), .7), ((.1, .5, 1), .72)], .2, 8), ((.12, -.1, .1), (.42, 1.0, .9), [((.2, -.4, 1), .7)], .2, -6),
                                                   ((.74, .12, .05), (.38, .72, .68), [((.6, .2, 1), .68)], .2, 12)], tris=138)),
    'Basalt_A': ('rock_basalt', None),
    'Basalt_B': ('rock_basalt', dict(solids=[((0, 0, .15), (1.18, 1.0, .95), [((1, .2, .6), .6), ((-.8, .5, .7), .66), ((0, -1, .5), .62)], .30, 0)], tris=96)),
    # big ones modelled at their own size, so a house-sized stone keeps 64 texels a metre instead of stretching a small one
    'Boulder_Large_A': ('rock_granite', dict(solids=[((0, 0, .75), (2.5, 2.1, 1.9), [((1, .2, .4), .7), ((-.8, .7, .2), .72), ((-.1, -1, .25), .68), ((.15, .05, 1), .76)], .14, 0),
                                                     ((2.5, -1.0, .2), (.95, .8, .75), [((.3, -.2, 1), .6), (X, .7)], .12, 30)], tris=190, low=-.5)),
    'Boulder_Large_B': ('rock_granite', dict(solids=[((0, 0, .5), (2.2, 1.8, 1.25), [((.05, 0, 1), .62), (X, .74), ((-1, .3, 0), .72), ((0, -1, .1), .7)], .09, 10),
                                                     ((.15, .1, 1.95), (1.75, 1.45, .95), [((-.1, .05, 1), .66), ((0, 0, -1), .7), ((1, .5, 0), .72), ((-.6, -1, 0), .7)], .10, 48),
                                                     ((-.1, 0, 3.05), (1.1, 1.0, .72), [((.2, 0, 1), .62), ((0, 0, -1), .7)], .13, 80)], tris=240, low=-.5)),
    'Boulder_Large_C': ('rock_granite', dict(solids=[((0, 0, 1.0), (1.5, 1.25, 3.3), [((1, .2, .3), .52), ((-1, .4, .16), .55), ((.1, 1, .35), .52), ((-.2, -1, .2), .55)], .11, 0),
                                                     ((-1.45, .5, .3), (1.0, .9, 1.35), [((-1, .1, .5), .55), ((.2, -1, .3), .6), ((0, .3, 1), .7)], .12, 25)], tris=190, low=-.5)),
}
BASALT = [(.27 * 1.7320508 * .8660254 * q, .27 * 1.7320508 * (s + q * .5), h) for q, s, h in ((0, 0, 1.12), (1, 0, .86), (0, 1, .98), (-1, 1, .7), (-1, 0, .92), (0, -1, .66), (1, -1, .52), (2, -1, .34), (-2, 1, .46),
                                                                                             (1, 1, .44), (-1, 2, .3), (0, -2, .24))]


def build_cacti(*names):
    for i, (n, (fn, kw)) in enumerate(CACTI.items()):
        if names and n not in names: continue
        with Model(n, (i * 2.6, -22, 0), 'Cacti', kind='Cactus') as m: r, h = fn(m, **kw); m.info.update(radius=round(r, 3), top=round(h, 3), protoHeight=round(h, 3))


def build_rocks(*names):
    for i, (n, (mat, kw)) in enumerate(ROCKS.items()):
        if names and n not in names: continue
        with Model(n, (i * 3.4 + max(0, i - 10) * 4, -32, 0), 'Rocks', kind='Rock', protoHeight=1) as m: rock_mesh(m, mat, **kw) if kw else columns(m, mat, BASALT)
