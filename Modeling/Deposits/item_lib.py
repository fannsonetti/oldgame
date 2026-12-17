"""One raw piece of each of the 14 minerals, for the hand, the ground and the inventory. exec() in the live Blender after host_lib.py.

A piece is built at the size of a deposit's own chunks and painted with the deposit's own colours at 64 texels a metre, then exported at a
fifth of that (SCALE): about 13 cm, the size of the Stone item, with its pixels as fine as a hand-held thing needs.
Like the other items it is one mesh, longest along Y, resting on z = 0 with its middle over the origin. Nothing but mineral, closed all round.
"""
SCALE = .2
ITEM = {n: n if n in MINERALS else n + 'Ore' for n in VARIANTS}                    # CopperOre, Coal, ...


class Piece(Mineral):
    def __init__(self, name, at):
        Deposit.__init__(self, 'Item_' + ITEM.get(name, name), at, 'item_' + ITEM.get(name, name).lower()); self.group = 'Resource items'; self.info['kind'] = 'Item'; self.hosts = 0; self.bvh = None
        self.mats[ITEM.get(name, name)] = self.mats.pop('Rock'); self.parts[ITEM.get(name, name)] = self.parts.pop('Rock'); self.shells = []

    def prune(self, start): pass

    def solid(self, pts, axis, flatten=4, **kw):
        n = len(self.p.f); self.convex([Vector(p) + UP * 9 for p in pts], 'ore', axis, flatten=flatten, **kw); self.shells.append((n, len(self.p.f)))     # lifted: convex() drops what lies under ground

    def lump(self, at, half, turn=0, tilt=(0, 0), cuts=3, rough=.2, taper=.8, flatten=9):
        """A block broken out of a vein: uneven corners, some knocked off."""
        M = Euler([math.radians(a) for a in (*tilt, turn)]).to_matrix(); cut = self.rng.sample(range(8), cuts); pts = []
        for i in range(8):
            s = [1 if i >> j & 1 else -1 for j in range(3)]; k = Vector([s[j] * self.U(1 - rough, 1 + rough) * (taper if s[2] > 0 and j < 2 else 1) for j in range(3)])
            if i in cut:
                for j in range(3): e = k.copy(); e[j] *= 1 - self.U(.35, .75); pts.append(e)
            else: pts.append(k)
        self.solid([Vector(at) + M @ Vector([k[j] * half[j] for j in range(3)]) for k in pts], M @ UP, flatten)

    def nugget(self, at, half, turn=0, points=12, rough=.16, flatten=12):
        """Native metal: a rounded, dented lump."""
        M = Matrix.Rotation(math.radians(turn), 3, 'Z'); pts = []
        for i in range(points):
            z = 1 - 2 * (i + .5) / points; r = math.sqrt(1 - z * z); a = i * 2.39996 + self.U(-.3, .3); k = self.U(1 - rough, 1 + rough); pts.append(Vector(at) + M @ Vector((math.cos(a) * r * half[0] * k, math.sin(a) * r * half[1] * k, z * half[2] * k)))
        self.solid(pts, UP, flatten)

    def settle(self):
        """Drop facets buried in a neighbouring piece, lay the piece on the ground, centre it, shade it a little towards the ground."""
        p = self.p; tree = [BVHTree.FromPolygons(p.v, p.f[a:b]) for a, b in self.shells]; keep = []
        def inside(v, t):
            q, n, _, d = t.find_nearest(v); return (v - q).dot(n) < -.004
        for s, (a, b) in enumerate(self.shells):
            for i in range(a, b):
                V = [Vector(p.v[j]) for j in p.f[i]]; mid = sum(V, Vector()) / len(V); probe = [mid.lerp(V[j - 1].lerp(V[j], t), k) for j in range(len(V)) for t in (.25, .5, .75, 1) for k in (.33, .66, 1)] + [mid]
                keep.append(not any(o != s and all(inside(v, t) for v in probe) for o, t in enumerate(tree)))
        f2, uv, c, nn, mm, k = [], [], [], [], [], 0
        for i, f in enumerate(p.f):
            e = k + len(f)
            if keep[i]: f2.append(f); uv += p.uv[k:e]; c += p.c[k:e]; nn += p.n[k:e]; mm.append(p.m[i])
            k = e
        used = sorted({j for f in f2 for j in f}); ix = {j: i for i, j in enumerate(used)}; V = [Vector(p.v[j]) for j in used]
        lo = Vector([min(v[i] for v in V) for i in range(3)]); hi = Vector([max(v[i] for v in V) for i in range(3)]); off = Vector(((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, lo.z))
        p.v[:] = [tuple(v - off) for v in V]; p.f[:] = [tuple(ix[j] for j in f) if isinstance(f, tuple) else [ix[j] for j in f] for f in f2]; p.uv, p.n, p.m = uv, nn, mm; h = hi.z - lo.z; loops = [j for f in p.f for j in f]
        p.c[:] = [grey(x[0] * (.84 + .16 * min(1, p.v[j][2] / (.45 * h)))) for x, j in zip(c, loops)]
        for t in self.tags:
            if 'foot' in t: t['foot'] = t['foot'] + UP * 9 - off
            if 'mid' in t: t['mid'] = t['mid'] - off


def paint_piece(m, name):
    """The colours a deposit's chunks have: flat blotches, a tone for each broken face, a worn lit edge."""
    if name in ('Quartz', 'Obsidian'): skin = quartz_skin(m, 14) if name == "Quartz" else glass_skin(m); return bake(m, lambda T: skin(T, np.zeros(len(T.P), bool)))
    tones, look = PAINT[name]; pure = look.get('pure') or {}; tone, edge = look.get('tone', .12), look.get('edge', 1.2)
    def paint(T):
        c = ore(T, [(pure.get(i, a), b) for i, (a, b) in enumerate(tones)], look.get('scale', 5) * 1.5); k = 1 + (_hash(np.stack([T.face, T.face * 0, T.face * 0], -1), T.seed) * 2 - 1) * tone
        c *= k[:, None]; mul(c, (T.E < 1.0) & (T.grit(2, 84) > -.75), edge); return c
    bake(m, paint)


def copper(m): m.lump((0, .03, .2), (.19, .25, .18), 8, (24, -18), 5, .24, .86); m.lump((.12, -.20, .15), (.14, .15, .14), 50, (-16, 26), 4, .22, .85)      # two blocks grown together
def tin(m): m.lump((0, .02, .2), (.19, .23, .21), 30, (10, 8), 4, .15, .62); m.lump((-.15, -.17, .13), (.11, .13, .13), 60, (-14, 0), 2, .15, .6)     # stubby crystals
def iron(m): m.lump((0, .04, .2), (.22, .27, .18), -18, (20, 22), 7, .26, .82); m.lump((-.09, -.19, .15), (.15, .14, .13), 35, (-18, 12), 5, .24, .8); m.lump((.16, .02, .12), (.11, .15, .11), 10, (6, -24), 4, .24, .85)   # a heavy, knobbly lump
def zinc(m): m.nugget((0, .10, .22), (.26, .27, .21), 10, 15); m.nugget((.11, -.20, .17), (.20, .20, .17), 50, 13); m.nugget((-.18, -.12, .15), (.15, .17, .15), 0, 12)     # a bubbly crust
def lead(m): m.lump((0, .06, .2), (.19, .19, .19), 14, (5, -4), 1, .06, .97, 3); m.lump((.11, -.17, .13), (.13, .13, .13), 42, (12, 8), 1, .06, .97, 3)          # cubes
def silver(m): m.lump((0, .04, .17), (.17, .29, .14), -10, (8, 10), 4, .26, .7); m.lump((-.10, -.18, .12), (.11, .15, .12), 34, (-10, -16), 3, .25, .6)      # a jagged, torn sheet
def gold(m): m.nugget((0, .07, .19), (.23, .28, .18), 12, 20, .13, 8); m.nugget((.10, -.20, .15), (.18, .18, .15), 30, 16, .13, 8); m.nugget((-.15, -.10, .12), (.12, .14, .11), 80, 12, .12, 8)    # a water-worn nugget
def platinum(m): m.nugget((0, 0, .21), (.27, .30, .19), 35, 18, .18, 8); m.lump((-.15, .17, .17), (.14, .13, .14), 20, (18, 10), 4, .2, .8)            # a dense knob
def nickel(m): m.lump((0, 0, .17), (.23, .27, .15), 24, (-6, 4), 4, .28, .72); m.lump((.04, .10, .26), (.12, .14, .11), -20, (10, 12), 3, .25, .7)      # a crumbly wedge
def titanium(m): m.lump((.02, .02, .16), (.20, .30, .09), -8, (12, 20), 4, .16, .92, 5); m.lump((-.06, -.06, .25), (.17, .20, .08), 24, (10, 26), 4, .16, .9, 5); m.lump((.12, .08, .10), (.13, .16, .09), 40, (-6, -12), 3, .16, .9, 5)   # slipped plates
def coal_piece(m): m.lump((0, 0, .2), (.22, .28, .20), 16, (9, -7), 7, .28, .8, 7); m.lump((-.12, -.20, .12), (.12, .12, .12), -30, (0, 18), 4, .26, .75, 7)
def sulfur_piece(m): m.lump((0, .06, .2), (.18, .22, .17), -14, (18, 24), 6, .2, .8); m.lump((.13, -.15, .15), (.13, .15, .14), 40, (28, -16), 4, .2, .8); m.lump((-.15, -.09, .12), (.11, .13, .11), 70, (-20, 22), 4, .2, .8)
def quartz_piece(m): m.quartz((0, -.30, .17), 90, 4, .17, .66, 0, skew=(.2, .15)); m.quartz((.05, -.18, .18), 44, 18, .15, .42, 38, ridge=.1)             # one fallen crystal and its twin, snapped off at the foot
def obsidian_piece(m):                                                            # a sharp flake: thick where it broke off, thin and pointed at the other end
    m.solid([(-.10, -.38, .03), (.13, -.34, 0), (.03, -.36, .15), (-.21, -.14, .01), (.20, -.18, .03), (-.03, -.12, .23), (.07, -.07, .20), (-.15, .14, 0), (.15, .10, .02), (.01, .17, .16), (.08, .52, .02), (.03, .47, .06), (-.03, .40, .01)], Vector((0, 1, 0)), 1, foot=Vector((0, -.38, .08)), length=.9, r=.2)


PIECES = dict(Copper=copper, Tin=tin, Iron=iron, Zinc=zinc, Lead=lead, Silver=silver, Gold=gold, Platinum=platinum, Nickel=nickel, Titanium=titanium, Coal=coal_piece, Quartz=quartz_piece, Sulfur=sulfur_piece, Obsidian=obsidian_piece)


def build_item(name):
    i = list(VARIANTS).index(name)
    with Piece(name, (i % 7 * 1.2, -(i // 7) * 1.2, 0)) as m: PIECES[name](m); m.settle(); paint_piece(m, name)


def export_items(folder=None, names=None, scene="Resource items"):
    """One FBX and one PNG each, at hand size: a lone mesh named like its file, the way Stone_PS1 is."""
    import shutil
    folder = folder or ROOT + r'\Export\Items'; os.makedirs(folder, exist_ok=True); sc = bpy.data.scenes[scene]; vl = sc.view_layers[0]
    for it in names or ITEM.values():
        me = bpy.data.objects['Item_' + it].children[0].data.copy(); me.transform(Matrix.Scale(SCALE, 4)); o = bpy.data.objects.new(it + '_PS1', me); assert o.name == it + '_PS1', o.name
        sc.collection.objects.link(o)
        try:
            vl.update()
            with bpy.context.temp_override(scene=sc, view_layer=vl, selected_objects=[o], active_object=o, object=o):
                for x in vl.objects: x.select_set(x == o, view_layer=vl)
                bpy.ops.export_scene.fbx(filepath=folder + '\\' + it + '_PS1.fbx', use_selection=True, object_types={'MESH'}, colors_type='LINEAR', apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='OFF', bake_space_transform=False, bake_anim=False)
        finally: bpy.data.objects.remove(o); bpy.data.meshes.remove(me)
        shutil.copyfile(ROOT + '\\Textures\\item_' + it.lower() + '.png', folder + '\\item_' + it.lower() + '.png')
