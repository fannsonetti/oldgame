"""Thirteen ingots, cast in one basin. exec() in the live Blender after item_lib.py; the contract is item_lib.py's (built five times too big, exported at SCALE).

Every bar is the same mould: about 18 x 8 x 4.5 cm, longest along Y. `rough` is the craft: 1 is poured into sand by hand, .4 a decent mould, 0 machined.
bar(): outlines stacked from the ground up, (height, half width, half length, corner cut), then what the top does.
"""
MOULD = (.21, .46, .23)                                                            # half width, half length, height: nothing may stick out of this by more than 5 %

# colours: shadow, body, light, glint, stain (oxide or tarnish, crude and middling casts only)
INGOTS = {
    'Copper': dict(rough=1, tones=[(112, 52, 38), (172, 88, 56), (204, 120, 82), (232, 164, 126), (84, 46, 42)], taper=.74, cut=.10, dip=.045, drip=(.10, -.40, .03, .10)),
    'Tin': dict(rough=1, tones=[(128, 127, 122), (174, 173, 166), (200, 199, 192), (224, 223, 216), (112, 108, 100)], taper=.80, cut=.07, dip=.02, high=.90),
    'Lead': dict(rough=1, tones=[(46, 49, 60), (74, 79, 94), (96, 102, 119), (126, 133, 152), (58, 58, 64)], taper=.84, cut=.13, dip=.03, high=.97, drip=(-.13, .36, .03, .11)),
    'Bronze': dict(rough=.45, tones=[(92, 58, 32), (146, 98, 52), (178, 128, 74), (212, 168, 112), (74, 54, 38)], taper=.76, cut=.085, dip=.018),
    'Brass': dict(rough=.4, tones=[(138, 104, 40), (198, 164, 62), (224, 194, 98), (246, 226, 150), (118, 96, 46)], taper=.80, cut=.05, dip=.012),
    'Iron': dict(rough=.5, tones=[(64, 63, 62), (106, 105, 103), (132, 131, 129), (164, 163, 160), (88, 68, 56)], taper=.88, cut=.045, dip=.015),
    'Zinc': dict(rough=.45, tones=[(88, 96, 108), (136, 145, 157), (160, 169, 180), (192, 200, 209), (106, 114, 126)], taper=.72, cut=.065, dip=.0, high=.95, spangle=1),
    'Silver': dict(rough=.35, tones=[(122, 123, 128), (184, 185, 188), (212, 213, 215), (246, 246, 246), (84, 82, 88)], taper=.78, cut=.10, dip=.025),
    'Steel': dict(rough=.28, tones=[(66, 75, 86), (106, 117, 130), (136, 148, 161), (182, 194, 206), (84, 92, 102)], taper=.90, cut=.035, dip=.0, brushed=1),
    'Gold': dict(rough=0, tones=[(150, 88, 22), (218, 148, 34), (240, 182, 62), (255, 222, 124), None], taper=.70, cut=.05, panel=.055),
    'Platinum': dict(rough=0, tones=[(128, 138, 150), (184, 194, 206), (210, 219, 229), (246, 250, 255), None], taper=.80, cut=.10, panel=.04),
    'Nickel': dict(rough=0, tones=[(96, 90, 80), (146, 139, 126), (172, 165, 152), (208, 201, 187), None], taper=.84, cut=.06, panel=.07),
    'Titanium': dict(rough=0, tones=[(42, 45, 52), (74, 79, 88), (100, 106, 117), (142, 150, 163), None], taper=.88, cut=.075, panel=.03),
}
STYLE = {1: 'Crude', 0: 'Pristine'}                                                  # anything between is Intermediate
STAIN = dict(Gold=(132, 84, 38), Platinum=(112, 117, 126), Nickel=(98, 100, 82), Titanium=(70, 62, 66))      # tarnish for metals that were only made pristine
CRUDE, MIDDLING, PRISTINE = ([k for k, v in INGOTS.items() if f(v['rough'])] for f in (lambda r: r == 1, lambda r: 0 < r < 1, lambda r: r == 0))


class Ingot(Piece):
    def __init__(self, name, at, style=''): super().__init__(name + 'Ingot' + (style and '_' + style), at); self.group = 'Ingot variants' if style else 'Ingots'; self.floor = set()

    def bar(self, o):
        r = o['rough']; W, L, H = MOULD; H *= o.get('high', 1); t, cut = o['taper'], o['cut']; seed = Vector([self.U(0, 99) for _ in range(3)]); bend = [self.U(1 - .6 * r, 1 + .8 * r) if r == 1 else 1 for _ in range(4)]
        segs, mid = (2, 2) if r == 1 else (2, 1) if o['cut'] > .08 and r else (1, 1) if r else (1, 0)
        def ring(z, w, l, c):
            P = []
            for k, (sx, sy) in enumerate(((1, -1), (1, 1), (-1, 1), (-1, -1))):
                e = min(c * bend[k], w * .8); arc = [(math.sin(a), math.cos(a)) for a in (math.pi / 2 * i / segs for i in range(segs + 1))]
                for s, q in (arc if k in (0, 2) else arc[::-1]): P.append((sx * (w - e * (1 - s)), sy * (l - e * (1 - q)), z))
                if k in (0, 2):
                    for i in range(mid): P.append((sx * w, sy * (l - e) * (1 - 2 * (i + 1) / (mid + 1)), z))        # along the long sides, so a rough one can wander
            return P
        def wander(p):
            if not r: return Vector(p)
            p = Vector(p); d = noise.noise_vector(p * 2.6 + seed) * .026 * r * r + noise.noise_vector(p * 7 + seed) * .030 * r; return p + Vector((d.x, d.y, d.z * (0 if p.z < .01 else 1)))
        b = .03 if r == 0 else .034 + .03 * r; top = lambda i, dz=0: ring(H + dz, W * t - i, L * (t + .5 * (1 - t)) - i, max(.012, cut * t - i * .4))
        S = [ring(0, W * (.93 if r == 1 else 1), L * (.96 if r == 1 else 1), cut)]
        if r == 1: S.append(ring(H * .34, W * 1.0, L * 1.0, cut * 1.1))                                                                          # slumped: widest above the ground
        k = (H - b) / H; S += [ring(H - b, W * (1 - (1 - t) * k), L * (1 - .5 * (1 - t) * k), cut * (1 - (1 - t) * k)), top(b * .9)]
        if o.get('panel'): S += [top(b * .9 + o['panel']), top(b * .9 + o['panel'] + .016, -.02)]                                                      # a rim and a sunk panel
        elif r: S.append(top(b * .9 + .055, -o['dip'])) if o['dip'] else None                                                                         # the metal shrinks as it sets
        S = [[wander(p) for p in q] for q in S]; n = len(S[0]); fit = [m / max(abs(p[i]) for q in S for p in q) if r else 1 for i, m in enumerate((W * 1.02, L * 1.02))]; S = [[Vector((p.x * fit[0], p.y * fit[1], p.z)) for p in q] for q in S]   # rough or not, it left the same basin
        F = self.p.face; white = lambda q: [grey(1)] * len(q)
        def put(q):
            if len(q) == 4 and r:                                                        # rough quads are not flat: split them along the shorter diagonal
                for x in (((0, 1, 2), (0, 2, 3)) if (q[0] - q[2]).length < (q[1] - q[3]).length else ((0, 1, 3), (1, 2, 3))): F([q[i] for i in x], [(0, 0)] * 3, white(x))
            else: F(q, [(0, 0)] * len(q), white(q))
        for lo, hi in zip(S, S[1:]):
            for i in range(n): j = (i + 1) % n; put([lo[i], lo[j], hi[j], hi[i]])
        first = len(self.p.f)
        if r: c = wander(sum(S[-1], Vector()) / n); [put([S[-1][i], S[-1][(i + 1) % n], c]) for i in range(n)]
        else: put(S[-1])
        if o.get('panel'): self.floor = set(range(first, len(self.p.f)))
        put(S[0][::-1]); self.shells.append((0, len(self.p.f)))
        if 'drip' in o: x, y, z, q = o['drip']; self.nugget((x, y, z - 9), (q, q * .8, q * .55), self.U(0, 90), 9, .2)                                 # metal that ran over the lip


def creases(m, T):
    """Texels to the nearest real edge (the diagonals that only split a bent face do not count), and which texels lie on a narrow strip such as a bevel."""
    p = m.p; V = [np.array(v) for v in p.v]; by = {}; far = np.full(len(T.P), 9.); slim = []
    N = [np.sum([np.cross(V[f[i - 1]], V[f[i]]) for i in range(len(f))], 0) for f in p.f]; A = [np.linalg.norm(n) / 2 for n in N]
    for i, f in enumerate(p.f):
        E = [tuple(sorted((f[k - 1], f[k]))) for k in range(len(f))]; slim.append(A[i] < .07 * max(np.linalg.norm(V[a] - V[b]) for a, b in E))
        for e in E: by.setdefault(e, []).append(i)
    for (a, b), fs in by.items():
        if len(fs) == 2 and N[fs[0]] @ N[fs[1]] > .9 * 4 * A[fs[0]] * A[fs[1]]: continue
        for i in fs: w = T.face == i; d = V[b] - V[a]; t = np.clip((T.P[w] - V[a]) @ d / (d @ d), 0, 1); far[w] = np.minimum(far[w], np.linalg.norm(T.P[w] - V[a] - t[:, None] * d, axis=1))
    return far * 64, np.array(slim)[T.face]


def metal_skin(m, o):
    """Metal without a shiny shader: the light is painted in. Streaks of sheen run on across the facets; roughness breaks them up."""
    dark, body, light, glint, stain = o['tones']; r = o['rough']; H = MOULD[2] * o.get('high', 1)
    def paint(T):
        T.E, strip = creases(m, T); c = np.ones((len(T.P), 3)) * body; up = T.N[:, 2]; h = T.P[:, 2] / H; side = up < .55; floor = np.isin(T.face, list(m.floor)); n = T.noise(6, 40) + .5 * T.noise(15, 41)
        mix(c, side * np.clip(.62 - h * .75, 0, 1), dark); mix(c, side & (np.abs(h - .62 - n * .12 * r) < .09), light) if r < .6 else None                              # ground dark, sky light, as on anything polished
        mix(c, (up > .55) * .28, light)
        if r: mix(c, (n > .55 - .1 * r) * (.5 - .1 * r), light); mix(c, (n < -.5) * (.45 - .15 * r), dark); c *= (1 + (per_face(T, 1) * 2 - 1) * .09 * r)[:, None]
        if r: mix(c, (T.noise(4.5, 43) + .4 * T.noise(14, 44) > .95 - .5 * r) * (.2 + .4 * r), stain)                                                           # oxide
        if o.get('spangle'): who, gap = T.cells(.13, 5); c *= (.88 + .25 * who)[:, None]; mix(c, (gap < .012) * .35, light)                                        # zinc sets in big flat crystals
        if r and r < 1 or o.get('brushed'): line = _hash(np.stack([np.floor(T.P[:, 0] * 64), np.floor(T.P[:, 2] * 64), T.face * 0], -1), T.seed); mul(c, line > .8, 1 + .07 * (2 if o.get('brushed') else 1)); mul(c, line < .16, .93)
        s = (T.P[:, 1] * .8 + T.P[:, 0] * .62 + T.P[:, 2] * .7) / .62 + .18 + T.noise(5, 45) * .16 * r; f = s % 1; live = (T.noise(5, 46) > (-9 if r == 0 else -.35 + .45 * r)) & ~(strip & (r == 0))
        mix(c, ((f < .15) & live) * (.75 - .4 * r), light if r == 1 else glint); mix(c, ((f > .21) & (f < .26) & live) * (.5 if r < 1 else .0), glint)                       # a broad streak and a thin one beside it
        if r:
            hole = T.grit(2, 47) > 1 - .13 * r * r; mix(c, hole * .7, dark); spot = _hash(np.stack([T.xy[:, 0] // 2, T.xy[:, 1] // 2 + 1, T.xy[:, 0] * 0 + 7], -1), T.seed + 47) * 2 - 1 > 1 - .13 * r * r
            mix(c, spot & ~hole, light) if r == 1 else None                                                                                       # blowholes, each with a lit lower lip
            mul(c, side & (np.abs((h * 3.2 + T.noise(3, 48) * .9) % 1 - .5) < .07) & (T.noise(4, 49) > .1), .8) if r == 1 else None                           # folds where the pour hesitated
        rim = T.E < 1; keep = T.noise(4, 50) > -.6 + .7 * r; mix(c, strip & (up > .2) & (up < .95), glint) if r == 0 else mix(c, (rim & keep & (up > -.5)) * (.62 - .25 * r), glint)
        if r == 0: mix(c, strip & (up >= .95), light); mix(c, (strip & (up <= .2) & (up > -.5)) * .55, light); mix(c, rim & ~strip & side & (h > .5), light)
        mix(c, (rim & floor) * .6, dark); return c * (1 + T.grit(1, 51) * (.012 + .035 * r) + T.grit(2, 52) * .03 * r)[:, None]
    return paint


def own_style(name): return STYLE.get(INGOTS[name]['rough'], 'Intermediate')


def recast(name, style):
    """The same metal from another mould: its colours, taper and height stay; the corners, the top and the finish are the style's."""
    o = INGOTS[name]; U = random.Random(name + style).uniform; q = {k: o[k] for k in ('tones', 'taper', 'high') if k in o}; q['tones'] = o['tones'][:4] + [o['tones'][4] or STAIN[name]]
    if style == 'Crude':
        q.update(rough=1, cut=U(.08, .125), dip=U(.022, .045), taper=min(o['taper'], .86), spangle=o.get('spangle'))
    elif style == 'Intermediate': q.update(rough=U(.36, .46), cut=min(max(o['cut'], .05), .09), dip=U(.012, .022))
    else: q.update(rough=0, cut=min(max(o['cut'], .05), .10), panel=U(.035, .065))
    return q


def build_ingot(name, style=''):
    """style '' is the approved ingot; another style is a variant of it, beside the others in its own scene."""
    i = list(INGOTS).index(name); o = recast(name, style) if style else INGOTS[name]
    with Ingot(name, (list(('Crude', 'Intermediate', 'Pristine')).index(style) * .8, -i * 1.4, 0) if style else (i % 7 * .8, -(i // 7) * 1.4, 0), style) as m: m.bar(o); m.settle(); bake(m, metal_skin(m, o))


RECASTS = [(n, s) for n in INGOTS for s in ('Crude', 'Intermediate', 'Pristine') if s != own_style(n)]
