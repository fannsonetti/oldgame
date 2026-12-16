"""Mineral deposits: coal, quartz, sulfur, obsidian. exec() in the live Blender after environment_lib.py, cacti_rocks.py, deposit_lib.py and ore_lib.py.

Their stone is new, cut by the same rock_mesh() that made the ordinary rocks and wearing the same 64x64 tiles; the rest of the contract is ore_lib.py's.
Coal and sulfur sit in the stone like the metals. Quartz and obsidian are the mineral itself on a small stone foot.
"""


class Mineral(Ore):
    def __init__(self, name, at, tile, solids, tris=80, tone=(1, 1, 1)):
        """tile: an ordinary rock tile, tone: what its colour is multiplied by."""
        Deposit.__init__(self, 'Deposit_' + name, at, 'ore_' + name.lower()); self.group = 'Mineral deposits'
        path = (ROOT if tile.endswith('bare') else ROOT.replace('Deposits', 'Environment')) + '\\Textures\\' + tile + '.png'
        img = bpy.data.images.load(path); self.tile = np.array(img.pixels[:]).reshape(img.size[1], img.size[0], 4)[..., :3] * 255 * np.array(tone); bpy.data.images.remove(img)
        self.rock(solids, tris); self.fit = []; self.hosts = len(self.p.f); self.info['hosts'] = self.hosts
        for f in self.p.f:                                                        # the same box projection as rock_mesh
            a, b, c = (Vector(self.p.v[i]) for i in f); n = (b - a).cross(c - a); ax = max(range(3), key=lambda i: abs(n[i])); M = np.zeros((3, 2))
            if ax == 2: M[0, 0] = M[1, 1] = 1
            elif ax == 0: M[1, 0] = 1 if n.x > 0 else -1; M[2, 1] = 1
            else: M[0, 0] = -1 if n.y > 0 else 1; M[2, 1] = 1
            self.fit.append(M)
        self.bvh = BVHTree.FromPolygons(self.p.v, self.p.f)

    def solid(self, pts, axis, flatten=4, **kw):
        n = len(self.p.f); self.convex(pts, 'ore', axis, flatten=flatten, **kw); self.prune(n)

    def quartz(self, foot, yaw, elev, r, length, spin=0, tip=.8, skew=(0, 0), ridge=0, flat=.9):
        """A six-sided prism with a six-sided point. tip: the point's height in radii; ridge: a chisel edge instead of a point (in radii)."""
        d = yaw_dir(yaw, elev); x = Quaternion(d, math.radians(spin)) @ d.orthogonal().normalized(); y = d.cross(x); at = Vector(foot)
        ring = lambda h, k: [at + d * h + (x * math.cos(i * math.tau / 6) + y * math.sin(i * math.tau / 6) * flat) * r * k for i in range(6)]
        end = at + d * length + (x * skew[0] + y * skew[1]) * r
        self.solid(ring(-.12, 1.04) + ring(length - tip * r, .96) + ([end + x * ridge * r, end - x * ridge * r] if ridge else [end]), d, foot=at, length=length, r=r)

    def shard(self, foot, yaw, elev, wide, deep, length, turn=0, slant=.4, sides=5):
        """A blade of volcanic glass: an uneven prism, narrowing, broken off along a slanting edge."""
        d = yaw_dir(yaw, elev); x = Quaternion(d, math.radians(turn)) @ d.orthogonal().normalized(); y = d.cross(x); at = Vector(foot); U = self.U; pts = []
        for i in range(sides):
            a = (i + U(-.22, .22)) * math.tau / sides; e = x * math.cos(a) * wide + y * math.sin(a) * deep; pts += [at - d * .12 + e * U(.95, 1.12), at + d * length * (U(.5, .66) + slant * .3 * math.cos(a)) + e * U(.74, .95)]
        s = U(-.15, .15); pts += [at + d * length + x * wide * (.5 + s) + y * deep * .3, at + d * length * U(.9, .97) + x * wide * (.36 + s) - y * deep * .36, at + d * length * (1 - slant * .55) + x * wide * (-.34 + s) + y * deep * U(-.2, .2)]
        self.solid(pts, d, 12, foot=at, length=length, r=wide)


def paint_pure(m, skin, tones, halo=.16):
    """skin(T, host): the mineral's colours for every texel. tones: the same mineral as a crust on the stone foot, halo metres wide."""
    H, F = m.hosts, m.p.f; rock, body = BVHTree.FromPolygons(m.p.v, F[:H]), BVHTree.FromPolygons(m.p.v, F[H:])
    def paint(T):
        c = stone(T, m); host = T.face < H; near = dist(T, host, body); sunk = dist(T, ~host, rock)
        f = 1 - near / halo + (T.noise(5, 80) * .5 + T.noise(12, 81) * .38 + T.grit(2, 82) * .2) * .75; on = host & (f > .42)
        c[on] = ore(T, tones)[on]; mul(c, on & (f < .5), .84); c[~host] = skin(T, host)[~host]
        mul(c, host & (near < .018), .76); mul(c, ~host & (sunk < .018), .8)
        print('  mineral on %.0f%% of the texels' % (100 * (on | ~host).mean())); return c
    bake(m, paint)


def per_face(T, k): return _hash(np.stack([T.face, T.face * 0 + k, T.face * 0], -1), T.seed)


def along(T, m):
    """Per texel: height up its own crystal (0..1), place across its face (in radii), and its axis."""
    g = lambda key, z: np.array([t.get(key, z) if not isinstance(t.get(key, z), Vector) else list(t[key]) for t in T.tags])[T.tag]
    ax = np.array([list(t['axis']) for t in T.tags])[T.tag]; rel = T.P - g('foot', [0, 0, 0]); side = np.cross(T.N, ax); side /= np.linalg.norm(side, axis=1)[:, None] + 1e-9
    return (rel * ax).sum(1) / g('length', 1), (rel * side).sum(1) / g('r', 1), np.abs((T.N * ax).sum(1))


def quartz_skin(m, lines=46):
    def skin(T, host):
        h, u, slope = along(T, m); n = len(h); c = np.ones((n, 3)) * (186, 184, 182); point = slope > .25                  # slope: the facets of the point lean towards the axis
        mix(c, np.clip(1.1 - h * 2.6, 0, 1) * .55, (150, 144, 138)); mix(c, np.clip(h * 1.5 - .7, 0, 1) * .5, (190, 197, 206))  # cloudy foot, clearer head
        c *= (.90 + .17 * per_face(T, 1))[:, None]
        veil = T.noise(4, 40) + .5 * T.noise(11, 41); mix(c, (veil > .5) * .45, (216, 214, 211)); mul(c, veil < -.62, .92)        # milky clouds inside
        q = np.floor(h * lines); mul(c, ~point & (_hash(np.stack([q, T.face, q * 0], -1), T.seed) > .86), .94)                      # growth lines across the prism
        at = per_face(T, 2) * .5 - .25; gleam = (np.abs(u - at) < .07) & (T.noise(5, 42) > -.35) & ~point & (h > .14) & (per_face(T, 3) > .3)
        mix(c, gleam * .6, (232, 233, 235)); mix(c, point & (per_face(T, 4) > .62), (222, 225, 229), 1 + T.grit(2, 43) * .02)
        mix(c, (T.E < 1) * np.where(T.noise(3.5, 44) > .05, .8, .25), (230, 230, 230)); return c * (1 + T.grit(2, 45) * .018)[:, None]
    return skin


def glass_skin(m):
    """Volcanic glass with the quartz's depth: smoky clouds, a few flow bands, shell-shaped ripples and broken highlights. Black; only the sheen is purple."""
    def skin(T, host):
        h, u, slope = along(T, m); n = len(h); k = per_face(T, 1); tip = slope > .3
        c = np.ones((n, 3)) * (21, 21, 25); mix(c, k > .4, (28, 27, 32)); mix(c, k > .74, (37, 35, 43))                                # each break catches the sky differently
        mix(c, np.clip(.75 - h * 1.8, 0, 1) * .6, (15, 15, 18)); mix(c, np.clip(h * 1.5 - .7, 0, 1) * .4, (47, 42, 57))                 # black at the foot, smoky towards the thin end
        veil = T.noise(3.4, 40) + .4 * T.noise(8, 41); mix(c, (veil > .4) * .45, (48, 43, 58)); mix(c, (veil > .72) * .4, (63, 56, 75)); mul(c, veil < -.5, .7)   # clouds inside
        q = h * 7 + T.noise(1.6, 46) * 1.3; band = _hash(np.stack([np.floor(q), T.face * 0, T.face * 0 + 9], -1), T.seed); line = (q % 1) < .16
        mix(c, (line & (band > .6) & ~tip) * .3, (74, 67, 88)); mul(c, line & (band < .25), .72)                                       # flow bands, bent like the lava was
        V = np.array([list(v) for v in m.p.v]); hit = np.array([V[f[i % len(f)]] for i, f in enumerate(m.p.f)])[T.face]              # each break spreads from one corner
        r = np.linalg.norm(T.P - hit, axis=1) + T.noise(2.5, 50) * .02; step = .085 + .04 * per_face(T, 2); ring = (r / step) % 1
        shell = (per_face(T, 3) > .55) & (r > .07) & (r < .16 + .18 * per_face(T, 4)) & (T.noise(4, 53) > -.15); mix(c, (shell & (ring < .22)) * .4, (80, 72, 96))
        at = per_face(T, 5) * .6 - .3; gleam = (np.abs(u - at) < .06) & (T.noise(5, 42) > -.2) & ~tip & (h > .18) & (per_face(T, 6) > .4)
        mix(c, gleam * .55, (112, 106, 128)); mix(c, (gleam & (T.noise(7, 47) > .3)) * .55, (168, 164, 180))                          # a broken streak of light, its core almost white
        mix(c, (tip & (per_face(T, 7) > .6)) * .45, (70, 64, 82)); mix(c, (T.grit(1, 48) > .993) * .5, (122, 115, 138))                  # lit breaks, glints
        mix(c, (T.E < 1) * np.where(T.noise(3.5, 44) + (per_face(T, 8) - .5) * .5 > .12, .6, .12), (106, 99, 122)); return c * (1 + T.grit(2, 45) * .02)[:, None]
    return skin


# ================================================================ the four base deposits, built one at a time with build_mineral('Coal')

def coal(at):
    with Mineral('Coal', at, 'rock_limestone', [((-.1, .05, .12), (1.10, .88, .68), [((.15, -.1, 1), .6), ((1, -.4, .2), .7), ((-.9, -.6, .3), .74), ((0, 1, .2), .76)], .17, 25),
                                                ((.38, .20, .43), (.58, .55, .49), [((-.1, -.2, 1), .6), (X, .68), ((-.4, -1, .1), .66)], .14, -15)], 84, (.60, .59, .61)) as m:
        kw = dict(cuts=4, rough=.26)
        m.chunk(-80, 36, (.34, .25, .32), turn=-22, tilt=(8, 10), out=-.12, aim=(-.05, 0, .22), **kw); m.chunk(-146, 24, (.25, .21, .28), turn=30, tilt=(-8, -6), out=-.16, aim=(-.2, 0, .2), **kw)
        m.chunk(-34, 14, (.23, .20, .25), turn=55, tilt=(6, -8), out=-.16, aim=(.25, 0, .18), **kw); m.chunk(-70, 60, (.24, .19, .27), turn=40, out=-.12, aim=(.45, .15, .55), **kw)
        m.chunk(88, 30, (.28, .22, .28), turn=-12, out=-.2, **kw)
        paint_ore(m, [((35, 35, 35), 4), ((45, 44, 43), 1.4), ((25, 25, 26), 1.6)], halo=.15, spots=[(-.45, -.75, .12, .2)], veins=[((-.8, -.5, .2), (.7, -.6, .24), .045)], stain=(66, 64, 63), edge=1.5, tone=.3, scale=4)


def sulfur(at):
    with Mineral('Sulfur', at, 'rock_basalt', [((-.3, 0, .12), (.96, .98, .98), [((-.2, -.2, 1), .58), ((-1, .2, .5), .64), ((.2, -1, .4), .68)], .22, 10),
                                               ((.6, -.1, .05), (.72, .78, .64), [((.3, -.1, 1), .6), ((.9, -.6, .2), .7)], .22, 40)], 96, (1.12, 1.14, 1.12)) as m:
        m.chunk(-84, 44, (.33, .25, .30), turn=24, tilt=(8, -8), out=-.24, aim=(-.3, 0, .4)); m.chunk(-124, 18, (.23, .2, .24), turn=-25, out=-.25, aim=(-.3, 0, .2))
        m.chunk(-62, 36, (.26, .21, .26), turn=15, tilt=(-6, 8), out=-.25, aim=(.6, -.1, .2)); m.chunk(-18, 12, (.17, .15, .19), turn=35, out=-.22, aim=(.5, -.1, .15))
        m.chunk(92, 26, (.27, .21, .25), turn=10, out=-.3, aim=(-.2, 0, .3))
        paint_ore(m, [((186, 172, 80), 3), ((208, 197, 120), 1.5), ((163, 146, 62), 1.8), ((132, 112, 66), .8)], halo=.2, spots=[(.05, -.85, .12, .26)], veins=[((-.5, -.6, .5), (.6, -.6, .4), .045)], stain=(92, 86, 58), pure={3: (174, 150, 74)}, edge=1.12, tone=.1)


def quartz(at):
    with Mineral('Quartz', at, 'rock_granite_bare', [((0, 0, -.02), (1.0, .84, .42), [((.05, -.05, 1), .6), ((1, .3, .1), .78), ((-.4, -1, .1), .76)], .16, 15)], 44) as m:
        q = m.quartz
        q((.10, .08, .0), 40, 76, .32, 1.40, 10, skew=(.15, -.1)); q((-.26, .04, .02), 165, 64, .27, 1.16, 25, ridge=.16); q((.36, -.06, .02), -18, 42, .23, .92, 5, skew=(-.2, .1))
        q((-.10, -.26, .0), -118, 54, .25, .92, 15, skew=(.1, .2)); q((.20, -.32, .0), -70, 30, .17, .66, 0, ridge=.12); q((-.46, -.16, .0), -168, 26, .17, .62, 20, skew=(.2, 0))
        q((.16, .36, .0), 72, 46, .23, .90, 12, ridge=.14); q((-.30, .36, .0), 125, 36, .17, .66, 30)
        paint_pure(m, quartz_skin(m), [((176, 172, 167), 3), ((200, 197, 192), 1.5), ((150, 145, 139), 1.6), ((126, 116, 102), .6)], halo=.26)


def obsidian(at):
    with Mineral('Obsidian', at, 'rock_basalt', [((0, 0, -.02), (1.04, .86, .38), [((-.05, .05, 1), .6), ((1, -.4, .1), .76), ((-.8, -.8, .1), .78)], .2, 35)], 46, (1.45, 1.52, 1.47)) as m:
        s = m.shard
        s((.08, .08, -.05), 60, 80, .56, .46, 1.18, 15, .75); s((-.38, -.04, -.05), 170, 72, .42, .36, .94, 70, .7); s((.46, -.06, -.05), -20, 66, .42, .38, .74, -30, .8)
        s((-.06, -.34, -.05), -100, 64, .46, .34, .70, 35, .8, 6); s((-.62, -.30, .0), -150, 42, .24, .20, .50, 75, .6); s((.48, -.44, .0), -50, 48, .22, .19, .50, 10, .6)
        s((.02, .40, -.05), 95, 60, .42, .30, .76, -35, .7)
        paint_pure(m, glass_skin(m), [((30, 27, 36), 3), ((42, 36, 52), 1.3), ((24, 22, 28), 1.4)], halo=.17)


MINERALS = dict(Coal=coal, Quartz=quartz, Sulfur=sulfur, Obsidian=obsidian)
def build_mineral(name): MINERALS[name]((list(MINERALS).index(name) * 3.4, 0, 0))
