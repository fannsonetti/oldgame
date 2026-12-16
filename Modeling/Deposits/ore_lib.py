"""Metal deposits made from the ordinary rocks. exec() in the live Blender after environment_lib.py and deposit_lib.py.

The host is an ordinary rock's mesh, its faces nudged a few centimetres so no deposit is an exact copy, wearing that rock's 64x64 tile.
Angular chunks of pure ore are sunk into it, and the ore patches on the stone around them are painted from the same 3D position.
64 texels a metre, one part 'Rock', one material, like every other rock.
"""
from mathutils import Euler


def srgb(x): return x * 12.92 if x <= .0031308 else 1.055 * x ** (1 / 2.4) - .055


class Ore(Deposit):
    def __init__(self, metal, base, at, turn=0):
        super().__init__('Deposit_' + metal, at, 'ore_' + metal.lower(), base=base); self.group = 'Ore deposits'
        ob = bpy.data.objects['Base ' + base]; me = ob.data; R = Matrix.Rotation(math.radians(turn), 3, 'Z'); self.chunks = []; self.fit = []
        tile = next(n for n in me.materials[0].node_tree.nodes if n.type == 'TEX_IMAGE').image
        if base.startswith('Boulder'):                                           # deposits wear the granite tile without its lichen
            tile = bpy.data.images.get('rock_granite_bare') or bpy.data.images.load(ROOT + r'\Textures\rock_granite_bare.png'); tile.name = 'rock_granite_bare'
        self.tile = np.array(tile.pixels[:]).reshape(tile.size[1], tile.size[0], 4)[..., :3] * 255
        uv, col = me.uv_layers[0].data, me.color_attributes[0].data
        sh = Vector([self.seedof(metal, k) for k in range(3)]); moved = []; turned = np.array(R)
        def nudge(v):                                                             # broad, shallow dents and swells; the buried rim stays level
            d = noise.noise_vector(v * .9 + sh) * .15 + noise.noise_vector(v * 2.3 + sh) * .07; return v + Vector((d.x, d.y, d.z * max(0, min(1, v.z / .3))))
        for f in me.polygons:
            ls = list(f.loop_indices); raw = [me.vertices[i].co for i in f.vertices]; t = [uv[l].uv for l in ls]
            A = [(abs(sum((Vector((s0 * v[a], v[b])) - w).length for v, w in zip(raw, t))), a, b, s0) for a, b in ((0, 1), (0, 2), (1, 2)) for s0 in (1, -1)]
            err, a, b, s0 = min(A); assert err < 1e-3; M = np.zeros((3, 2)); M[a, 0] = s0; M[b, 1] = 1     # the axis this face's tile is projected along
            q = [nudge(R @ v) for v in raw]; c = [tuple(srgb(x) for x in col[l].color[:3]) + (0,) for l in ls]; moved += [(x - R @ y).length for x, y in zip(q, raw)]
            for k in range(1, len(q) - 1): self.p.face([q[0], q[k], q[k + 1]], [(0, 0)] * 3, [c[0], c[k], c[k + 1]]); self.fit.append(turned @ M)
        self.info.update(hosts=len(self.p.f), nudge=[round(sum(moved) / len(moved), 3), round(max(moved), 3)]); print('  host moved, mean and most (m):', self.info['nudge'])
        self.hosts = len(self.p.f); assert self.hosts == len(self.fit)
        self.bvh = BVHTree.FromPolygons(self.p.v, self.p.f)

    @staticmethod
    def seedof(metal, k): return random.Random(metal + str(k)).uniform(0, 99)

    def chunk(self, yaw, elev, size, turn=0, tilt=(0, 0), out=.1, aim=(0, 0, .25), cuts=3, rough=.2):
        """An angular block of ore broken out of the stone. size: half sizes (across, across, out of the rock); out: how far its middle stands proud."""
        d = yaw_dir(yaw, elev); at, n, _, _ = self.bvh.ray_cast(Vector(aim) + d * 6, -d); n = n if n.dot(d) > 0 else -n
        x = (UP.cross(n) if abs(n.z) < .95 else Vector((1, 0, 0))).normalized(); M = Matrix((x, n.cross(x), n)).transposed() @ Euler([math.radians(a) for a in (*tilt, turn)]).to_matrix()
        c = at + n * size[2] * out; cut = self.rng.sample(range(4), min(cuts, 4)); pts = []
        for i, (a, b) in enumerate(((-1, -1), (1, -1), (1, 1), (-1, 1))):
            for z in (-1, 1):
                k = Vector((a * self.U(1 - rough, 1 + rough), b * self.U(1 - rough, 1 + rough), z * self.U(1 - rough, 1 + rough))); k = Vector((k.x * (.74 if z > 0 else 1.06), k.y * (.74 if z > 0 else 1.06), k.z))
                if z > 0 and i in cut:
                    for j in range(3): e = k.copy(); e[j] *= 1 - self.U(.3, .75); pts.append(e)
                else: pts.append(k)
        pts = [c + M @ Vector([k[j] * size[j] for j in range(3)]) for k in pts]
        before = len(self.p.f); self.convex(pts, 'ore', n, flatten=9)
        self.prune(before); return c

    def prune(self, start):
        """Drop the facets that lie wholly inside the stone."""
        p = self.p; k = sum(len(f) for f in p.f[:start]); f2, uv, c, nn, mm = p.f[:start], p.uv[:k], p.c[:k], p.n[:k], p.m[:start]
        def deep(v):
            q, n, _, d = self.bvh.find_nearest(Vector(v)); return (Vector(v) - q).dot(n) < -.015
        for i in range(start, len(p.f)):
            f = p.f[i]; e = k + len(f); V = [Vector(p.v[j]) for j in f]; mid = sum(V, Vector()) / len(V)
            rim = [V[j - 1].lerp(V[j], t) for j in range(len(V)) for t in (.25, .5, .75, 1)]
            if not all(deep(mid.lerp(v, t)) for v in rim for t in (0, .33, .66, 1)): f2.append(f); uv += p.uv[k:e]; c += p.c[k:e]; nn += p.n[k:e]; mm.append(p.m[i])
            k = e
        p.f, p.uv, p.c, p.n, p.m = f2, uv, c, nn, mm


def stone(T, m):
    """The ordinary rock's tile, read through its own UVs."""
    c = np.ones((len(T.P), 3)) * m.tile.mean((0, 1)); h, w = m.tile.shape[:2]
    for i, M in enumerate(m.fit):
        s = T.face == i; uv = T.P[s] @ M
        c[s] = m.tile[np.floor(uv[:, 1] * h + 1e-4).astype(int) % h, np.floor(uv[:, 0] * w + 1e-4).astype(int) % w]
    return c


def dist(T, where, bvh):
    """Distance (m) from the texels to a mesh; 9 elsewhere."""
    d = np.full(len(T.P), 9.); ix = np.nonzero(where)[0]
    for i in ix: r = bvh.find_nearest(Vector(T.P[i])); d[i] = r[3] if r[3] is not None else 9
    return d


def ore(T, tones, scale=5.5, fleck=.3, seed=0):
    """Blotches of a few flat mineral colours. tones: [(colour, share)], in order: neighbours in the list lie side by side on the rock."""
    q = (np.floor(T.P * 32) + .5) / 32                                           # two-texel clusters
    n = T.noise(scale, 70 + seed, q) + .55 * T.noise(scale * 2.6, 71 + seed, q) + fleck * .4 * T.noise(16, 72 + seed, q)
    r = np.argsort(np.argsort(n)) / max(1, len(n) - 1); c = np.zeros((len(n), 3)); a = 0
    for col, share in tones: c[(r >= a - 1e-9)] = col; a += share / sum(s for _, s in tones)
    return c * (1 + T.grit(2, 73) * .05 + T.grit(1, 74) * .035)[:, None]


def paint_ore(m, tones, halo=.24, spots=(), veins=(), stain=None, edge=1.2, tone=.12, scale=5, pure=None):
    """halo: how far (m) the ore spreads into the stone round a chunk. spots: [(x, y, z, radius)] patches without a chunk.
    pure: {index in tones: colour} what a tone that looks like stone (quartz, grey) becomes on a chunk, which is ore and nothing else.
    veins: [(from, to, half width)] stringers joining patches. stain: colour that tints the stone just past the ore."""
    H, F = m.hosts, m.p.f
    rock, chunks = BVHTree.FromPolygons(m.p.v, F[:H]), BVHTree.FromPolygons(m.p.v, F[H:])
    def paint(T):
        c = stone(T, m); host = T.face < H; near = dist(T, host, chunks); sunk = dist(T, ~host, rock); o = ore(T, tones, scale); o2 = ore(T, [((pure or {}).get(i, c0), n0) for i, (c0, n0) in enumerate(tones)], scale)
        rag = T.noise(5, 80) * .5 + T.noise(12, 81) * .38 + T.grit(2, 82) * .2
        f = 1 - near / halo                                                       # 1 at a chunk, 0 at the halo's rim
        for x, y, z, r in spots: f = np.maximum(f, .85 * (1 - np.linalg.norm(T.P - (x, y, z), axis=1) / r))
        for a, b, w in veins:
            a, b = np.array(a, float), np.array(b, float); ab = b - a; k = np.clip((T.P - a) @ ab / (ab @ ab), 0, 1)
            f = np.maximum(f, .8 - np.linalg.norm(T.P + (T.noise(3, 83) * .07)[:, None] - a - k[:, None] * ab, axis=1) / w * .5)
        on = host & (f + rag * .75 > .42); fringe = host & ~on & (f + rag * .6 > .12)
        if stain is not None: mix(c, fringe * .34, stain)
        bare = T.noise(9, 85) + .5 * T.grit(2, 86) > .62; on &= ~(bare & (f < .62))                # stone showing through the patch
        shade = c.mean(1) / c[host].mean()                                        # the stone's own light and dark carries on under the ore
        c[on] = (o * (.58 + .34 * shade)[:, None])[on]
        mul(c, on & (f + rag * .75 < .50), .84)                                   # a soft dark rim where the patch ends
        # chunks: ore through and through, a tone per broken face, a worn lit arris
        k = 1 + (_hash(np.stack([T.face, T.face * 0, T.face * 0], -1), T.seed) * 2 - 1) * tone; mix(c, ~host, o2, k)
        mul(c, ~host & (T.E < 1.0) & (T.grit(2, 84) > -.75), edge)
        mul(c, host & (near < .018), .76); mul(c, ~host & (sunk < .018), .82)     # contact shadow in the joint
        print('  ore on %.0f%% of the stone' % (100 * on.sum() / host.sum()))
        return c
    bake(m, paint)


# ================================================================ the ten base deposits: one entry each, built one at a time with build('Copper')
# chunks: yaw, elevation, half sizes (across, across, out), then chunk()'s options. -90 is the front. (dx, dy, dz) aims the ray elsewhere on the rock.
ORES = {
    # malachite crust over iron-stained copper
    'Copper': dict(base='Boulder_A', chunks=[(-58, 50, (.36, .26, .33), dict(turn=20, tilt=(10, -12), out=-.28)), (-124, 22, (.33, .25, .30), dict(turn=-24, tilt=(-12, 10), out=-.32)),
            (-175, 42, (.17, .14, .19), dict(turn=30, out=-.2)), (-20, 12, (.16, .15, .17), dict(turn=14, out=-.25)), (72, 20, (.28, .22, .26), dict(turn=35, tilt=(8, 6), out=-.35))],
        tones=[((74, 103, 88), 3), ((93, 123, 104), 1.5), ((80, 90, 74), 1), ((114, 84, 60), 1.8), ((92, 65, 49), 1.4)],
        look=dict(spots=[(-.8, -.5, .2, .42), (.15, -.75, .4, .28)], veins=[((-.55, -.6, .45), (.35, -.5, .8), .05)], stain=(90, 100, 78), pure={2: (84, 112, 92)})),
    # cassiterite: near-black brown, pale quartz
    'Tin': dict(base='Boulder_C', chunks=[(-60, 35, (.32, .25, .32), dict(turn=12, tilt=(6, 14), out=-.2, aim=(.25, -.1, .2))), (-115, 18, (.25, .21, .26), dict(turn=-30, tilt=(-8, 0), out=-.25, aim=(-.35, 0, .15))),
            (-15, 18, (.16, .14, .18), dict(turn=25, out=-.2, aim=(.2, .1, .15))), (170, 50, (.18, .15, .20), dict(turn=50, out=-.2, aim=(-.45, .25, .2))), (85, 18, (.27, .21, .26), dict(turn=-15, out=-.3, aim=(.1, 0, .15)))],
        tones=[((66, 51, 44), 3), ((84, 66, 53), 2), ((50, 41, 38), 1.6), ((122, 110, 92), .9)],
        look=dict(spots=[(.1, -.85, .2, .3)], veins=[((-.5, -.6, .35), (.35, -.5, .45), .05)], stain=(124, 115, 98), pure={3: (104, 78, 58)}, edge=1.4)),
    # rust-red haematite with grey metal
    'Iron': dict(base='Boulder_A', turn=165, chunks=[(-72, 46, (.38, .24, .32), dict(turn=-28, tilt=(8, 8), out=-.26)), (-30, 34, (.22, .18, .25), dict(turn=20, out=-.22)), (-132, 14, (.24, .20, .25), dict(turn=-35, out=-.25)),
            (-178, 40, (.16, .14, .18), dict(turn=10, out=-.2)), (88, 22, (.28, .22, .27), dict(turn=10, out=-.32))],
        tones=[((106, 61, 47), 3), ((84, 50, 42), 2), ((124, 79, 60), 1.2), ((92, 82, 80), 1.2), ((64, 46, 43), 1)],
        look=dict(spots=[(.75, -.45, .1, .3)], veins=[((-.5, -.65, .4), (.1, -.5, .75), .045)], stain=(104, 80, 68), pure={3: (88, 62, 60)}, edge=1.25)),
    # smithsonite: chalky blue-grey
    'Zinc': dict(base='Boulder_B', chunks=[(-62, 44, (.31, .24, .31), dict(turn=18, tilt=(8, -8), out=-.28)), (-118, 16, (.23, .19, .25), dict(turn=-25, out=-.28)),
            (-20, 14, (.16, .14, .18), dict(turn=15, out=-.25)), (178, 34, (.17, .14, .18), dict(turn=40, out=-.25)), (95, 24, (.25, .20, .25), dict(turn=20, out=-.35))],
        tones=[((124, 138, 143), 3), ((148, 158, 158), 1.6), ((99, 113, 121), 1.8), ((126, 120, 105), .9), ((82, 93, 101), .8)],
        look=dict(spots=[(.45, -.6, .2, .28)], veins=[((-.35, -.6, .4), (.25, -.5, .75), .045)], stain=(114, 120, 119), pure={3: (136, 148, 148)}, edge=1.14)),
    # galena: lead-grey cubes
    'Lead': dict(base='Limestone_A', chunks=[(-64, 46, (.30, .27, .32), dict(turn=28, tilt=(6, -10), out=-.22, cuts=1, rough=.1)), (-116, 20, (.25, .23, .28), dict(turn=-16, tilt=(-8, 8), out=-.25, cuts=1, rough=.1)),
            (-40, 14, (.16, .15, .18), dict(turn=45, out=-.2, cuts=1, rough=.1)), (178, 38, (.18, .17, .20), dict(turn=10, out=-.2, cuts=1, rough=.1)), (85, 20, (.25, .23, .27), dict(turn=30, out=-.28, cuts=1, rough=.1))],
        tones=[((80, 82, 91), 3), ((100, 103, 111), 1.8), ((62, 64, 72), 1.8)],
        look=dict(spots=[(.1, -.85, .3, .28)], veins=[((-.45, -.7, .4), (.3, -.6, .75), .045)], stain=(116, 115, 110), edge=1.22, tone=.18)),
    # native silver: white metal, black tarnish
    'Silver': dict(base='Boulder_D', chunks=[(-72, 34, (.27, .21, .29), dict(turn=24, tilt=(0, 10), out=-.28, aim=(0, 0, .6))), (-122, 10, (.24, .19, .26), dict(turn=-25, out=-.28, aim=(0, 0, .25))),
            (-30, 8, (.17, .14, .18), dict(turn=35, out=-.25, aim=(0, 0, .25))), (-170, 35, (.15, .13, .17), dict(turn=10, out=-.2, aim=(0, 0, .75))), (85, 18, (.23, .18, .24), dict(turn=15, out=-.32, aim=(0, 0, .5)))],
        tones=[((160, 161, 162), 3), ((186, 186, 184), 1.6), ((127, 129, 133), 1.8), ((82, 81, 85), 1.0)],
        look=dict(spots=[(.1, -.7, .25, .28)], veins=[((-.35, -.5, .35), (.1, -.35, 1.1), .04)], stain=(116, 115, 113), pure={3: (98, 100, 110)}, edge=1.14)),
    # native gold in the Badlands' orange sandstone
    'Gold': dict(base='Sandstone_B', chunks=[(-95, 30, (.28, .22, .28), dict(turn=14, tilt=(6, -6), out=-.3, aim=(-.1, -.05, .42))), (-150, 18, (.20, .16, .21), dict(turn=-25, out=-.25, aim=(-.1, 0, .25))),
            (-48, 6, (.18, .15, .19), dict(turn=35, out=-.25, aim=(0, 0, .2))), (-35, 45, (.17, .14, .18), dict(turn=10, out=-.25, aim=(.2, .1, .75))), (95, 20, (.24, .19, .24), dict(turn=20, out=-.32, aim=(0, 0, .35)))],
        tones=[((184, 141, 60), 3), ((208, 170, 86), 1.6), ((152, 107, 48), 2), ((124, 80, 46), 1.2)],
        look=dict(spots=[(-.45, -.65, .1, .25)], veins=[((-.8, -.5, .3), (-.1, -.7, .55), .045), ((-.1, -.6, .55), (.6, -.6, .2), .04)], stain=(152, 106, 64), edge=1.18)),
    # platinum: warm steel-white in dark ultramafic rock
    'Platinum': dict(base='Basalt_B', chunks=[(-76, 26, (.31, .23, .29), dict(turn=-24, tilt=(6, 4), out=-.26)), (-118, 48, (.21, .17, .23), dict(turn=32, out=-.28)),
            (-24, 18, (.18, .15, .19), dict(turn=15, out=-.28)), (-150, 10, (.16, .14, .18), dict(turn=40, out=-.25)), (85, 22, (.25, .20, .25), dict(turn=25, out=-.32))],
        tones=[((148, 142, 128), 3), ((170, 164, 150), 1.3), ((124, 118, 107), 2), ((100, 95, 87), 1)],
        look=dict(halo=.2, veins=[((-.35, -.35, .8), (.25, -.75, .35), .05)], stain=(80, 77, 71), pure={3: (112, 107, 98)}, edge=1.15)),
    # garnierite: dull apple green, limonite brown
    'Nickel': dict(base='Boulder_E_joined', turn=-35, chunks=[(-86, 40, (.32, .25, .31), dict(turn=-18, tilt=(8, 8), out=-.28, aim=(-.35, .3, .4))), (-120, 14, (.22, .18, .24), dict(turn=24, out=-.28, aim=(-.4, .2, .2))),
            (-62, 40, (.23, .19, .25), dict(turn=-30, out=-.26, aim=(.45, -.35, .15))), (-20, 12, (.16, .14, .18), dict(turn=35, out=-.25, aim=(.4, -.3, .15))), (95, 24, (.27, .21, .26), dict(turn=10, out=-.32, aim=(-.3, .3, .3)))],
        tones=[((112, 119, 76), 3), ((134, 141, 96), 1.5), ((90, 97, 63), 2), ((104, 87, 61), 1.2), ((80, 71, 54), .8)],
        look=dict(spots=[(.2, -.95, .1, .28)], stain=(102, 102, 78), edge=1.18)),
    # ilmenite: black with a violet cast, rusty rutile
    'Titanium': dict(base='Boulder_B', turn=180, chunks=[(-58, 42, (.30, .23, .31), dict(turn=-20, tilt=(6, -10), out=-.26)), (-114, 20, (.25, .20, .27), dict(turn=28, out=-.28)),
            (-26, 10, (.16, .14, .18), dict(turn=10, out=-.25)), (-172, 34, (.17, .14, .19), dict(turn=45, out=-.25)), (92, 22, (.25, .20, .25), dict(turn=20, out=-.34))],
        tones=[((60, 56, 67), 3), ((79, 74, 87), 1.8), ((45, 42, 50), 1.8), ((94, 62, 53), .6)],
        look=dict(spots=[(.4, -.6, .2, .28)], veins=[((-.35, -.5, .45), (.3, -.5, .7), .04)], stain=(84, 79, 84), edge=1.3, tone=.16)),
}


def build(metal):
    i = list(ORES).index(metal); o = ORES[metal]
    with Ore(metal, o['base'], (i % 5 * 3.4, 8 - i // 5 * 3.6, 0), o.get('turn', 0)) as m:
        for yaw, elev, size, kw in o['chunks']: m.chunk(yaw, elev, size, **kw)
        paint_ore(m, o['tones'], **o['look'])


def check(metal):
    """The stone is nudged but not redrawn, every chunk is closed above the stone, and the texture keeps 64 texels a metre."""
    root = bpy.data.objects['Deposit_' + metal]; me = root.children[0].data; info = json.loads(root['info']); h = info['hosts']; nudge = info.get('nudge'); assert nudge is None or .01 < nudge[0] and nudge[1] < .16, nudge
    bvh = BVHTree.FromPolygons([v.co for v in me.vertices], [f.vertices for f in me.polygons][:h]); n = {}
    for f in me.polygons[h:]:
        for e in f.edge_keys: n[e] = n.get(e, 0) + 1
    for e, k in n.items():
        if k == 1:
            for t in (0, .5, 1): v = me.vertices[e[0]].co.lerp(me.vertices[e[1]].co, t); q, nn, _, d = bvh.find_nearest(v); assert v.z < 0 or (v - q).dot(nn) < .005, 'open edge at %s' % v
    W, H = me.materials[0].node_tree.nodes['Image Texture'].image.size if 'Image Texture' in me.materials[0].node_tree.nodes else next(x for x in me.materials[0].node_tree.nodes if x.type == 'TEX_IMAGE').image.size
    uv = me.uv_layers[0].data
    for f in me.polygons:
        a, b = f.loop_indices[0], f.loop_indices[1]; d = me.vertices[me.loops[a].vertex_index].co - me.vertices[me.loops[b].vertex_index].co; n2 = f.normal
        ax = max(range(3), key=lambda i: abs(n2[i])); flat = [d[i] for i in range(3) if i != ax]; du = uv[a].uv - uv[b].uv
        if f.area > 1e-3: assert abs(math.hypot(du.x * W, du.y * H) - math.hypot(*flat) * PX) < .2, 'density'
    return 'ok'


def export_ores(names=None, scene='Ore deposits', folder=None):
    """One FBX and one PNG each. Works in its own scene whichever scene the window shows."""
    import shutil
    folder = folder or ROOT + r'\Export'; os.makedirs(folder, exist_ok=True); sc = bpy.data.scenes[scene]; vl = sc.view_layers[0]
    for metal in names or ORES:
        root = bpy.data.objects['Deposit_' + metal]; c = root.children[0]; name = c.name; c.name = 'Rock~'; c.name = 'Rock'; assert c.name == 'Rock', c.name; c.parent = None
        try:
            with bpy.context.temp_override(scene=sc, view_layer=vl, selected_objects=[c], active_object=c, object=c):
                for o in vl.objects: o.select_set(o == c, view_layer=vl)
                bpy.ops.export_scene.fbx(filepath=folder + '\\Deposit_' + metal + '_PS1.fbx', use_selection=True, object_types={'MESH'}, colors_type='LINEAR', apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='OFF', bake_space_transform=True, bake_anim=False)
        finally: c.parent = root; c.name = name
        shutil.copyfile(ROOT + '\\Textures\\ore_' + metal.lower() + '.png', folder + '\\ore_' + metal.lower() + '.png')
