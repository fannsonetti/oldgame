"""Stumps and the notable trees. exec after environment_lib.py and the textures, then build_stumps() / build_notable('OldOak')."""

# ================================================================ stumps  (one part 'Stump': slot 0 bark, 1 end grain, 2 split wood)

def grain(q): return (.5 + q.x, .5 + q.y)                  # end grain is centred on the pith, 64 texels a metre


def stump_felled(m, r=.33, h=.58):
    """Felled with an axe: a sloped notch on one side, the higher back cut on the other, torn hinge fibres between them."""
    n = 10; H = [h - .17 * max(0, math.cos(math.tau * s / n)) + (.05 if math.cos(math.tau * s / n) < 0 else 0) for s in range(n)]
    p, rim = foot(m, 'Stump', ('bark_oak', 'wood_endgrain', 'wood_split'), r, H, [(1, 2, .27, .78, .5, 12, .5), (4, 1, .15, .34, -.4, -20, 0), (6, 2, .22, .66, -.8, 8, 0), (9, 1, .18, .62, .6, -14, 0)])
    inner = [Vector((v.x * .86, v.y * .86, v.z + .022)) for v in rim]           # the axe leaves a hewn bevel inside the bark
    for s in range(n):
        j = (s + 1) % n; l = (rim[j] - rim[s]).length
        p.face([rim[s], rim[j], inner[j], inner[s]], [(0, 0), (l * 2, 0), (l * 2, .06), (0, .06)], [grey(.86)] * 4, 2)
    front = [8, 9, 0, 1, 2]; back = [3, 4, 5, 6, 7]                             # s = 0 faces +x, the way the tree fell
    a, b = inner[8], inner[2]; A, B = a + Vector((-.03, 0, .075)), b + Vector((-.03, 0, .075))
    p.face([inner[i] for i in front], [grain(inner[i]) for i in front], [grey(.97)] * 5, 1)
    top = [B] + [inner[i] for i in back] + [A]
    p.face(top, [grain(v) for v in top], [grey(.9)] * len(top), 1)
    p.face([a, b, B, A], [(0, 0), (1, 0), (1, .1), (0, .1)], [grey(.75)] * 4, 2)
    p.face([inner[7], a, A], [(0, 0), (.4, 0), (.4, .1)], [grey(.8)] * 3, 2); p.face([b, inner[3], B], [(0, 0), (.4, 0), (0, .1)], [grey(.8)] * 3, 2)
    for i in range(6):                                    # the hinge: a row of torn splinters
        e = A.lerp(B, (i + .5) / 6); w = (B - A) * .075; q = [e - w, e + w, e + Vector((m.U(-.03, .03), 0, m.U(.05, .15)))]
        for tri in (q, q[::-1]): p.face(tri, [(0, 0), (.2, 0), (.1, .15)], [grey(1)] * 3, 2)
    return r, h


def stump_snapped(m, r=.36, h=.62):
    """Broken off by a storm: a tall splintered shell on the side that tore last, a ragged pit of split wood inside."""
    n = 10; H = [h + .62 * max(0, math.cos(math.tau * s / n - .5)) ** 1.4 + (.17 if s % 2 else -.06) * m.U(.6, 1.2) for s in range(n)]
    p, rim = foot(m, 'Stump', ('bark_spruce', 'wood_endgrain', 'wood_split'), r, H, [(0, 1, .20, .45, .5, 18, 0), (2, 2, .33, .95, -.6, -10, .55), (5, 1, .16, .30, .3, 10, 0), (7, 2, .26, .66, .8, 14, 0)])
    inner = [Vector((v.x * .66, v.y * .66, h * .78 + (v.z - h) * .42 * (1 if s % 2 else .4))) for s, v in enumerate(rim)]; pit = Vector((-.02, .02, h * .68))
    for s in range(n):
        j = (s + 1) % n; u = s * .35
        p.face([rim[s], rim[j], inner[j], inner[s]], [(u, rim[s].z), (u + .4, rim[j].z), (u + .4, inner[j].z), (u, inner[s].z)], [grey(1), grey(1), grey(.7), grey(.7)], 2)
        p.face([inner[s], inner[j], pit], [(0, 0), (.3, 0), (.15, .3)], [grey(.7), grey(.7), grey(.5)], 2)
    for i in range(7):                                    # standing splinters
        a = m.U(0, math.tau); d = m.U(.1, .62) * r; b = Vector((math.cos(a) * d, math.sin(a) * d, h * .66)); tall = m.U(.18, .42) + .25 * max(0, math.cos(a - .5)); w = m.U(.025, .05)
        tip = b + Vector((m.U(-.05, .05), m.U(-.05, .05), tall)); base = [b + Vector((math.cos(a + k * 2.094) * w, math.sin(a + k * 2.094) * w, 0)) for k in range(3)]
        for k in range(3): p.face([base[k], base[(k + 1) % 3], tip], [(k * .1, 0), (k * .1 + .1, 0), (k * .1 + .05, tall)], [grey(.7), grey(.7), grey(1)], 2)
    return r, h + .12


def stump_hollow(m, r=.43, h=.46):
    """Long dead: the heart has rotted out, one side of the shell has fallen away, moss outside, bracket fungus on the bark."""
    n = 11; H = [h * (1 + .22 * math.sin(s * 2.3)) + m.U(-.05, .05) for s in range(n)]; H[0] = .30; H[1] = .33; H[n - 1] = .37
    p, rim = foot(m, 'Stump', ('bark_mossy', 'wood_endgrain_old', 'wood_split_old'), r, H, [(0, 1, .14, .40, .5, 20, 0), (2, 2, .24, .86, .7, 6, 0), (5, 1, .15, .52, -.8, -16, 0), (8, 2, .20, 1.0, -.5, -12, .5)], tint=(.95, 1, .95))
    lip = [Vector((v.x * .78, v.y * .78, v.z - .03)) for v in rim]; deep = [Vector((v.x * .6, v.y * .6, .05)) for v in rim]
    for s in range(n):
        j = (s + 1) % n; q = [rim[s], rim[j], lip[j], lip[s]]; p.face(q, [grain(v) for v in q], [grey(.95)] * 4, 1)
        p.face([lip[s], lip[j], deep[j], deep[s]], [(s * .4, lip[s].z), (s * .4 + .4, lip[j].z), (s * .4 + .4, 0), (s * .4, 0)], [grey(.72), grey(.72), grey(.3), grey(.3)], 2)
    p.face(deep, [grain(v) for v in deep], [grey(.34, 0, (1, .9, .7))] * n, 1)
    for a, z, s in ((2.2, .30, .11), (2.55, .20, .14), (4.3, .26, .12)):            # bracket fungi
        o = Vector((math.cos(a), math.sin(a), 0)); c = o * r * 1.02 + UP * z; t = Vector((-o.y, o.x, 0))
        arc = [c + t * s * math.cos(k * math.pi / 4) + o * s * math.sin(k * math.pi / 4) for k in range(5)]; top = c + UP * s * .35; uv = [(.5, .5), (.6, .5), (.55, .6)]
        for k in range(4):
            p.face([arc[k + 1], arc[k], top], uv, [grey(1, 0, (1, .78, .5))] * 2 + [grey(.7, 0, (1, .7, .42))], 1); p.face([arc[k], arc[k + 1], c - UP * .02], uv, [grey(.95)] * 3, 1)
    return r, h


def stump_veteran(m, r=.60, h=.44):
    """A great old tree cut long ago: broad, low, greyed and split by checks, on heavy forked roots that still grip the ground."""
    n = 13; H = [h + .06 * math.cos(math.tau * s / n - 2) + m.U(-.025, .025) for s in range(n)]
    p, rim = foot(m, 'Stump', ('bark_oak', 'wood_endgrain_old', 'wood_split_old'), r, H, [(0, 2, .28, 1.25, .6, 10, .45), (3, 1, .16, .45, -.5, -18, 0), (5, 2, .24, .80, -.6, -8, 0), (8, 1, .18, .95, .9, 16, 0), (10, 2, .30, 1.05, -.4, -14, .55)], flare_k=.16)
    inner = [Vector((v.x * .9, v.y * .9, v.z + .03)) for v in rim]; c = Vector((.03, -.02, h + .02))
    for s in range(n):
        j = (s + 1) % n; a, b = inner[s], inner[j]; p.face([rim[s], rim[j], b, a], [(0, 0), (.6, 0), (.6, .08), (0, .08)], [grey(.82)] * 4, 2)
        if s in (3, 8):                                    # drying has opened a wedge: two walls meeting at the bottom of the split
            low = a.lerp(b, .5) - UP * .16; g = [grain(a), grain(low), grain(c)]
            p.face([a, low, c], g, [grey(.85), grey(.2), grey(.7)], 1); p.face([low, b, c], [g[1], grain(b), g[2]], [grey(.2), grey(.85), grey(.7)], 1); p.face([a, b, low], [(0, .2), (.3, .2), (.15, 0)], [grey(.5)] * 3, 2)
        else: p.face([a, b, c], [grain(a), grain(b), grain(c)], [grey(.97)] * 3, 1)
    return r, h


def bevel(p, rim, k=.88, lift=.02, shade=.86):
    """The hewn edge inside the bark. Returns the inner ring."""
    inner = [Vector((v.x * k, v.y * k, v.z + lift)) for v in rim]; n = len(rim)
    for s in range(n):
        j = (s + 1) % n; l = (rim[j] - rim[s]).length; p.face([rim[s], rim[j], inner[j], inner[s]], [(0, 0), (l * 2, 0), (l * 2, .06), (0, .06)], [grey(shade)] * 4, 2)
    return inner


def splinters(m, p, at, count, spread, tall, lean=(0, 0), w=(.018, .035)):
    """Torn fibres standing out of the wood, their feet sunk in it."""
    for i in range(count):
        a = m.U(0, math.tau); b = at + Vector((math.cos(a), math.sin(a), 0)) * spread * math.sqrt(m.U(0, 1)) - UP * .04; r = m.U(*w); h = m.U(*tall)
        tip = b + Vector((lean[0] + m.U(-.2, .2), lean[1] + m.U(-.2, .2), 1)) * h; q = [b + Vector((math.cos(a + k * 2.094) * r, math.sin(a + k * 2.094) * r, 0)) for k in range(3)]
        for k in range(3): p.face([q[k], q[(k + 1) % 3], tip], [(k * .1, 0), (k * .1 + .1, 0), (k * .1 + .05, h)], [grey(.7), grey(.7), grey(1)], 2)


def stump_chopped(m, r, h, mat, n, roots, style, tilt=0., toward=0., ridge=.0, slopes=(.3, .5), flare_k=.2, tint=(1, 1, 1)):
    """An ordinary stump. style 'plane': one cut, `tilt` degrees down toward `toward`. 'roof': chopped from both sides to a ridge `ridge` off centre,
    each side falling at its own slope. 'hacked': cut round with a stone axe, sloping up from a low rim to the torn core it snapped off at."""
    d = yaw_dir(toward, 0)
    if style == 'roof': H = lambda v: h - abs(v.dot(d) - ridge) * slopes[v.dot(d) < ridge]
    else: H = lambda v: h - v.dot(d) * math.tan(math.radians(tilt)) + (m.U(-.02, .02) if style == 'hacked' else 0)
    p, rim = foot(m, 'Stump', (mat, 'wood_endgrain', 'wood_split'), r, H, roots, flare_k=flare_k, jitter=.28, n=n, tint=tint); inner = bevel(p, rim)
    if style == 'plane': p.face(inner, [grain(v) for v in inner], [grey(.96)] * n, 1)
    elif style == 'roof':
        side = [v.dot(d) >= ridge for v in inner]; i = next(s for s in range(n) if side[s] and not side[s - 1]); j = next(s for s in range(n) if not side[s] and side[s - 1])
        A = [inner[(i + k) % n] for k in range((j - i) % n)]; B = [inner[(j + k) % n] for k in range((i - j) % n)]          # two facets, stitched along a ragged crest
        a, b = (B[-1] + A[0]) / 2, (A[-1] + B[0]) / 2; crest = [a.lerp(b, t) for t in (.28, .62)]; top = max(v.z for v in inner)
        for c, up in zip(crest, (.035, .012)): c.z = top + up
        for q, line, c in ((A, crest[::-1], .97), (B, crest, .88)): p.face(q + line, [grain(v) for v in q + line], [grey(c)] * len(q + line), 1)
        p.face([B[-1], A[0], crest[0]], [grain(B[-1]), grain(A[0]), grain(crest[0])], [grey(.8)] * 3, 2); p.face([A[-1], B[0], crest[1]], [grain(A[-1]), grain(B[0]), grain(crest[1])], [grey(.8)] * 3, 2)
        splinters(m, p, (crest[0] + crest[1]) / 2, 4, r * .22, (.07, .14))
    else:
        core = [Vector((v.x * .42, v.y * .42, v.z + .10 + m.U(-.03, .05))) for v in rim]; c = Vector((0, 0, sum(v.z for v in core) / n - .035))
        for s in range(n):
            j = (s + 1) % n; k = m.U(.82, .98); q = [inner[s], inner[j], core[j], core[s]]; p.face(q, [(s * .3, 0), (s * .3 + .4, 0), (s * .3 + .3, r * .6), (s * .3 + .1, r * .6)], [grey(k)] * 4, 2)
            p.face([core[s], core[j], c], [grain(core[s]), grain(core[j]), grain(c)], [grey(.92), grey(.92), grey(.7)], 1)
        splinters(m, p, c, 5, r * .3, (.08, .17))
    return r, h


def stump_broken(m, r, h, tall, toward, mat, n, roots, sharp=1.6, rag=.12, pit=.7, shards=6, old=False, flare_k=.2):
    """Broken by wind: the shell stands `tall` above the break on the side that tore last, the rest is a ragged bowl of torn wood."""
    a0 = math.radians(toward); H = [h + tall * max(0, math.cos(math.tau * s / n - a0)) ** sharp + rag * m.U(-.5, 1) * (1 if s % 2 else -.35) for s in range(n)]; o = '_old' if old else ''
    p, rim = foot(m, 'Stump', (mat, 'wood_endgrain' + o, 'wood_split' + o), r, H, roots, jitter=.2, flare_k=flare_k)
    inner = [Vector((v.x * .7, v.y * .7, h * pit + (v.z - h) * m.U(.3, .55) + m.U(-.03, .05))) for v in rim]; c = Vector((-math.cos(a0) * r * .2, -math.sin(a0) * r * .2, h * pit - .07))
    for s in range(n):
        j = (s + 1) % n; u = s * .35; p.face([rim[s], rim[j], inner[j], inner[s]], [(u, rim[s].z), (u + .35, rim[j].z), (u + .3, inner[j].z), (u + .05, inner[s].z)], [grey(1), grey(1), grey(.72), grey(.72)], 2)
        p.face([inner[s], inner[j], c], [(0, 0), (.3, 0), (.15, .3)], [grey(.72), grey(.72), grey(.5)], 2)
    splinters(m, p, c + Vector((math.cos(a0), math.sin(a0), 0)) * r * .25 + UP * .03, shards, r * .4, (.12, .22 + tall * .45), w=(.022, .05))
    return r, h + tall * .25


def stump_weathered(m, r=.30, h=.40):
    """Years old: the bark has slipped from the upper edge, the bare wood is grey and rounded, its heart a little sunken. Nothing dramatic."""
    n = 11; H = [h - .08 - .09 * abs(math.sin(s * 1.9 + .6)) for s in range(n)]
    p, rim = foot(m, 'Stump', ('bark_dead', 'wood_endgrain_old', 'wood_split_old'), r, H, [(0, 2, .19, .55, -.7, 10, 0), (4, 1, .13, .70, .7, 14, 0), (7, 1, .12, .26, .2, -12, 0)], jitter=.28, tint=(.9, .82, .74))
    R = [rim]
    for k, z in ((.94, None), (.91, .0), (.78, .028), (.34, -.004)): R.append([Vector((v.x * k, v.y * k, v.z - .004 if z is None else h + z + .03 * math.cos(s * .57 - 1) + m.U(-.008, .008))) for s, v in enumerate(rim)])
    for i, (c0, c1, slot) in enumerate(((.5, .62, 2), (.72, .95, 2), (.95, 1, 1), (1, .86, 1))):
        for s in range(n):
            j = (s + 1) % n; q = [R[i][s], R[i][j], R[i + 1][j], R[i + 1][s]]
            uv = [grain(v) for v in q] if slot == 1 else [(s * .34, q[0].z), (s * .34 + .34, q[1].z), (s * .34 + .34, q[2].z), (s * .34, q[3].z)]; p.face(q, uv, [grey(c0)] * 2 + [grey(c1)] * 2, slot)
    c = Vector((.01, -.02, h - .022))
    for s in range(n): q = [R[-1][s], R[-1][(s + 1) % n], c]; p.face(q, [grain(v) for v in q], [grey(.86), grey(.86), grey(.66)], 1)
    return r, h


def stump_portable(m, r=.21, h=.44):
    """A cut round to carry home and sit on: level top and bottom, no roots, its origin on the ground under its middle."""
    n = 12; p = m.part('Stump', 'bark_oak', 'wood_endgrain', 'wood_split'); tiles = max(1, round(r / TILE_R)); seed = m.U(0, 90); zs = (.012, .15, .30, h - .012)
    def P(s, z): a = math.tau * (s % n) / n; k = 1 + .10 * noise.noise(Vector((math.cos(a) * 1.6 + seed, math.sin(a) * 1.6, z * 2))) + .05 * (1 - z / h); return Vector((math.cos(a) * r * k, math.sin(a) * r * k, z))
    for z0, z1 in zip(zs, zs[1:]):
        for s in range(n): u0, u1 = s / n * tiles, (s + 1) / n * tiles; p.face([P(s, z0), P(s + 1, z0), P(s + 1, z1), P(s, z1)], [(u0, z0), (u1, z0), (u1, z1), (u0, z1)], [grey(.76 + .2 * z / h) for z in (z0, z0, z1, z1)])
    for z, flat, up in ((zs[-1], h, 1), (zs[0], 0, -1)):
        rim = [P(s, z) for s in range(n)][::up]; inner = [Vector((v.x * .9, v.y * .9, flat)) for v in rim]
        for s in range(n): j = (s + 1) % n; p.face([rim[s], rim[j], inner[j], inner[s]], [(0, 0), (.22, 0), (.22, .06), (0, .06)], [grey(.82)] * 4, 2)
        p.face(inner, [grain(v) for v in inner], [grey(.97 if up > 0 else .7)] * n, 1)
    return r, h


# ================================================================ notable trees

def lump(m, part, mat, c, out, s, tint):
    """A burr: half a dented ball, its back against the bole."""
    p = m.part(part, mat); out = out.normalized(); x = out.orthogonal().normalized(); y = out.cross(x); R = []
    for d, w in ((-.1, 1), (.42, .85), (.72, .45)): R.append([c + out * s * d + (x * math.cos(a) + y * math.sin(a)) * s * w * m.U(.85, 1.15) for a in (k * math.tau / 7 for k in range(7))])
    uv = lambda v: ((v - c).dot(x) / .69 + .5, (v - c).dot(y))
    for a, b, k0, k1 in ((R[0], R[1], .6, .85), (R[1], R[2], .85, .95)):
        for i in range(7): j = (i + 1) % 7; q = [a[i], a[j], b[j], b[i]]; p.face(q, [uv(v) for v in q], [grey(k0, 0, tint)] * 2 + [grey(k1, 0, tint)] * 2)
    p.face(R[2], [uv(v) for v in R[2]], [grey(.95, 0, tint)] * 7)


def notable(m, r0, r1, height, crown, lean, limbs, elev, length, limb_r, canopy, roots, tint=(1, 1, 1), bias=0., dead_limb=False, hollow=False, scar=False,
            burls=0, great_limb=False, clump_r=2.1):
    """An individual giant. The trunk is the TrunkShape the game already uses for it (same radii, height and crown start), twelve-sided and
    fluted; heavy crooked limbs; a crown of its own shape; a great forked root flare in 'Stump Roots'. It leans toward, and its crown favours, +x."""
    t = Trunk(m, r0, r1, height + .7, lean, 0, base=.7, crown=crown + .7, mat='bark_oak', rough=.10, sway=0, sides=12)
    m.info.update(lean=lean, toward=0); B, F = 'Tree Bark', 'Foliage'; heart = t.at(height * .62 + .7); yaw0 = m.U(0, 360); span = length[1] * 1.6; wood = (1, .97, .93)
    flat = dict(dome=.6, column=.95, umbrella=.34, lopsided=.7)[canopy]; wide = canopy == 'umbrella'
    def leaf(c, r, k=1.): clump(m, F, c, r, 'oak', heart, int(6 + r * 3.1), flat, [x * k for x in tint], (.5, 1), .24, span=span, size=2.0, bump=.2)
    for i in range(limbs):
        a = (yaw0 + i * (137.5 if canopy == 'column' else 360 / limbs) + m.U(-12, 12)) % 360; a = a - 360 if a > 180 else a; a *= 1 - bias * m.U(.5, 1)
        el, L = m.U(*elev), m.U(*length); great = great_limb and i == 0; gone = dead_limb and i == limbs // 2
        if great: a, el, L = 0, 14, length[1] * 1.45
        z = crown + .7 + (height - .6 - crown) * i / max(1, limbs - 1) * .85; d = yaw_dir(a, el); r = limb_r * m.U(.85, 1.12) * (1.15 if great else 1)
        path = bend(m, t.at(z) + d * t.r(z) * .25, d, L * (.5 if gone else 1), 6 if great else 5, -.22 if great else .12 if wide else .22 if canopy == 'column' else .5, .08 if great else .17); n = len(path) - 1
        w = [r * 1.25] + [r * (1 - .82 * (k / n) ** .9) for k in range(1, n + 1)]; col = wood
        if gone: w[-1] = r * .3
        tube(m, B, t.mat, path, w, 7, col, (0, .25), start_shade=.85, rough=.06)
        if gone:                                          # the dead limb: snapped short, splintered, bare
            for k in range(3): tube(m, B, t.mat, [path[-1], path[-1] + (path[-1] - path[-2]).normalized() * m.U(.5, 1) + Vector((m.U(-.2, .2), m.U(-.2, .2), m.U(0, .3)))], [r * .16, 0], 3, col, (0, 0), start_shade=1)
            s = bend(m, path[2], yaw_dir(a + 50, 35), L * .25, 3, .2, .3); tube(m, B, t.mat, s, [r * .3, r * .2, r * .12, 0], 4, col, (0, 0)); continue
        leaf(path[-1] + UP * .4, clump_r)
        for k, side in (((2, 1), (3, -1), (4, 1), (5, -1)) if great else ((n - 3, 1), (n - 2, -1), (n - 1, 1))):
            q = bend(m, path[k], yaw_dir(a + side * m.U(38, 62), el * .6 + m.U(8, 28) * (.3 if wide else 1)), L * (m.U(.12, .19) if great else m.U(.24, .36)), 3, .1 if wide else .35, .2); rr = w[k] * .55
            tube(m, B, t.mat, q, [rr, rr * .7, rr * .42, rr * .12], 5, col, (.05, .25)); leaf(q[-1] + UP * .35, clump_r * m.U(.78, .98), m.U(.93, 1.04))
    top = t.at(height + .7)
    if canopy == 'column':
        path = bend(m, top - t.dir * .1, t.dir, height * .2, 3, .1, .1); tube(m, B, t.mat, path, [r1, r1 * .66, r1 * .36, .04], 8, wood, (0, .25), start_shade=1)
        for k in range(5): leaf(path[0].lerp(path[-1], k / 4) + yaw_dir(k * 137, 0) * (1.7 - .3 * k) * (k < 4) + UP * .6, clump_r * (1.2 - .07 * k))
    else:
        N = 5 if wide else 4
        for k in range(N):
            a = yaw0 + 40 + k * 360 / N; path = bend(m, top - t.dir * .25 + yaw_dir(a, 0) * r1 * .4, yaw_dir(a, 30 if wide else 58), length[0] * (.5 if wide else .42), 3, 0, .15); rr = r1 * .52
            tube(m, B, t.mat, path, [rr, rr * .7, rr * .42, rr * .12], 6, wood, (0, .25), start_shade=.95); leaf(path[-1] + UP * .3, clump_r * 1.08); leaf(path[2] + yaw_dir(a + 70, 10) * 1.6 + UP * (.9 if wide else .6), clump_r * .95)
        leaf(top + UP * length[0] * (.24 if wide else .46), clump_r * 1.15, 1.04)
    for k in range(burls):
        h = m.U(2.9, crown + .5); a = m.U(0, 360); lump(m, B, t.mat, t.at(h) + yaw_dir(a, 0) * t.r(h) * .94, yaw_dir(a, m.U(-10, 20)), m.U(.3, .52) * r0 / 1.6, (.92, .9, .88))
    if scar:                                              # lightning: a charred groove between rolled lips, from the crown down to head height
        p = m.part(B, t.mat); rows = []
        for k in range(8):
            f = k / 7; h = 2.9 + (crown - 1.3) * f; a = math.radians(250) + .5 * f + .06 * math.sin(k * 2.1); R = t.r(h); w = (.34 - .14 * abs(f - .35)) * (.25 if k in (0, 7) else 1)
            rows.append([t.at(h) + t.q @ Vector((math.cos(a + o * w / R) * R * g, math.sin(a + o * w / R) * R * g, 0)) for o, g in (((-1.6, .86), (-1, 1.15), (0, 1.05), (1, 1.15), (1.6, .86)) if 0 < k < 7 else ((-1.6, .86), (-1, .88), (0, .9), (1, .88), (1.6, .86)))] + [h])
        for q0, q1 in zip(rows, rows[1:]):
            for j, (c0, c1) in enumerate(((.8, 1), (.95, .2), (.2, .95), (1, .8))):
                p.face([q0[j], q0[j + 1], q1[j + 1], q1[j]], [(j * .3, q0[5]), (j * .3 + .3, q0[5]), (j * .3 + .3, q1[5]), (j * .3, q1[5])], [grey(c0), grey(c1), grey(c1), grey(c0)])
    # the flare: one closed collar with its roots. It stays under CUT, where the trunk is felled, and tucks its top edge into the trunk's flat sides
    n = roots[0]; H = [.40] * n; axis = lambda z: t.dir * (z / t.dir.z)
    for s0, span, crest, *_ in roots[1]:
        for j in range(span + 1): H[(s0 + j) % n] = max(H[(s0 + j) % n], min(CUT, crest + .26))
    H = [min(h, (CUT - r0 * .78 * math.cos(math.tau * s / n) * t.dir.x) / t.dir.z) for s, h in enumerate(H)]      # the cut is square to the leaning trunk
    foot(m, 'Stump Roots', (t.mat,), r0, H, roots[1], low=-.36, sink=.36, segs=6, axis=axis, mid=False, jitter=.22, radius=lambda z: t.r(z + .7) * 1.05 + r0 * .13 * math.exp(-max(0, z) * 3.5), tuck=lambda z: t.r(z + .7) * .78)
    if hollow:                                             # a low cave between two roots: a rolled lip round darkness
        p = m.part('Stump Roots', t.mat); o = yaw_dir(270, 0); s = Vector((-o.y, o.x, 0)); c = UP * .34; N = 10; wall = lambda q: q + o * (t.r(q.z + .7) * 1.05 + r0 * .13 * math.exp(-max(0, q.z) * 3.5))
        pt = lambda a, w, h, z: wall(c + s * math.copysign(abs(math.cos(a)) ** (1 if math.sin(a) > 0 else .2), math.cos(a)) * w + UP * (math.sin(a) * h * (1 if math.sin(a) > 0 else 1.4)) + o * (z - .16 * max(0, math.sin(a))))
        ring = ((.74, .60, -.42), (.60, .50, .13), (.45, .37, .05))
        for k in range(N):
            a, b = k * math.tau / N, (k + 1) * math.tau / N
            for (w0, h0, z0), (w1, h1, z1), c0, c1 in ((ring[0], ring[1], .75, .95), (ring[1], ring[2], .95, .12)):
                p.face([pt(a, w0, h0, z0), pt(b, w0, h0, z0), pt(b, w1, h1, z1), pt(a, w1, h1, z1)], [(k * .4, 0), (k * .4 + .4, 0), (k * .4 + .4, .3), (k * .4, .3)], [grey(c0)] * 2 + [grey(c1)] * 2)
            p.face([pt(a, *ring[2]), pt(b, *ring[2]), wall(c) + o * .05], [(0, 0)] * 3, [(.1, .08, .06, 0)] * 2 + [(.04, .03, .03, 0)])


STUMPS = {
    'Stump_A': (stump_felled, {}), 'Stump_B': (stump_snapped, {}), 'Stump_C': (stump_hollow, {}), 'Stump_D': (stump_veteran, {}),
    # ordinary chopped stumps
    'Stump_E': (stump_chopped, dict(r=.31, h=.30, mat='bark_oak', n=10, style='plane', tilt=9, toward=200, roots=[(0, 2, .17, .62, .7, 14, 0), (4, 1, .10, .30, -.3, -10, 0), (6, 1, .12, .80, -.9, 18, 0)])),
    'Stump_F': (stump_chopped, dict(r=.20, h=.66, mat='bark_pine', n=8, style='roof', toward=35, ridge=.03, slopes=(.55, .95), flare_k=.28, roots=[(1, 1, .20, .42, .6, 16, 0), (4, 2, .24, .72, -.9, -12, 0)])),
    'Stump_G': (stump_chopped, dict(r=.26, h=.42, mat='bark_spruce', n=9, style='hacked', tilt=5, toward=80, roots=[(0, 1, .15, .66, -.8, -14, 0), (1, 1, .12, .34, .6, 22, 0), (4, 2, .20, .62, .8, 8, 0), (7, 1, .10, .24, 0, 0, 0)])),
    'Stump_H': (stump_chopped, dict(r=.145, h=.40, mat='bark_birch', n=7, style='plane', tilt=27, toward=-40, flare_k=.3, roots=[(1, 1, .10, .30, .5, 10, 0), (4, 1, .12, .46, -.7, -18, 0)])),
    # broken by wind
    'Stump_I': (stump_broken, dict(r=.23, h=.58, tall=.50, toward=150, mat='bark_pine', n=9, sharp=2.4, roots=[(2, 1, .16, .36, -.5, -10, 0), (5, 2, .26, .74, .6, 12, 0), (8, 1, .13, .52, .8, 20, 0)])),
    'Stump_J': (stump_broken, dict(r=.34, h=.34, tall=.24, toward=20, mat='bark_oak', n=11, sharp=1.1, rag=.16, pit=.62, shards=8, roots=[(0, 1, .13, .44, .6, 14, 0), (3, 2, .20, .92, -.7, -8, .55), (8, 1, .14, .60, -.8, -20, 0)])),
    'Stump_K': (stump_weathered, {}), 'Stump_Portable': (stump_portable, {}),
}
CUT = .88       # metres up the trunk from the ground: the game fells a notable tree at 1.1-1.3 m, and the notch reaches .15 m below that
NOTABLE = {     # roots: (panels round the collar, the roots: see roots.py); radii, heights and crown starts are the ones PrimalNotableTrees.NotableOaks uses, so effort and timber stay the same
    'OldOak': dict(r0=2.05, r1=1.25, height=8.6, crown=4.4, lean=3, limbs=9, elev=(8, 30), length=(8.0, 11), limb_r=.78, canopy='dome', roots=(16, [(0, 2, .68, 3.3, .5, 8, .45), (3, 1, .42, 1.5, -.5, -14, 0), (4, 2, .62, 2.5, -.7, 4, .55), (7, 2, .55, 1.9, .6, 12, 0), (9, 2, .69, 3.9, -.4, -10, .4), (13, 1, .45, 2.3, .8, 16, 0), (14, 1, .50, 1.3, -.2, 0, 0)]), dead_limb=True, hollow=True, burls=5,
                   tint=(.94, .96, .9), clump_r=2.4),
    'TwinOak_Tall': dict(r0=1.2, r1=.62, height=17, crown=7.5, lean=9, limbs=10, elev=(22, 42), length=(4.4, 7), limb_r=.42, canopy='column', roots=(12, [(0, 1, .42, 1.1, .5, 10, 0), (2, 2, .64, 2.4, -.6, -8, .5), (6, 2, .68, 2.9, .5, 6, .4), (9, 1, .46, 1.9, -.8, -16, 0)]), bias=.15, tint=(1, 1, .95)),
    'TwinOak_Scarred': dict(r0=1.05, r1=.55, height=14.5, crown=6.2, lean=7, limbs=8, elev=(24, 48), length=(4.2, 6.5), limb_r=.38, canopy='column', roots=(12, [(1, 2, .62, 2.3, .6, 10, .5), (4, 1, .38, .9, -.3, -10, 0), (5, 1, .45, 1.9, .8, 18, 0), (8, 2, .58, 1.5, -.5, -6, 0), (11, 1, .40, 2.2, -.7, -12, 0)]), bias=.35, scar=True, tint=(.97, 1, .92)),
    'MootOak': dict(r0=1.5, r1=.95, height=11.5, crown=8, lean=1.5, limbs=9, elev=(4, 15), length=(8.5, 11), limb_r=.58, canopy='umbrella', roots=(14, [(0, 1, .46, 2.4, -.8, -14, 0), (2, 2, .66, 3.1, .5, 6, .45), (5, 1, .40, 1.1, .3, 8, 0), (7, 2, .68, 2.2, -.6, 10, 0), (10, 2, .60, 3.4, -.5, -8, .5), (13, 1, .42, 1.4, .6, 12, 0)]), burls=4, tint=(1, .98, .82), clump_r=2.3),
    'BrookOak': dict(r0=1.1, r1=.58, height=12.5, crown=4.8, lean=12, limbs=7, elev=(16, 46), length=(5, 8), limb_r=.46, canopy='lopsided', roots=(12, [(11, 2, .69, 4.3, .5, -6, .4), (1, 2, .66, 3.2, -.6, 12, .5), (3, 1, .42, 1.5, .5, 14, 0), (6, 1, .36, 1.0, -.4, -10, 0), (8, 1, .48, 2.7, .7, -16, 0), (9, 2, .60, 2.2, -.5, 8, 0)]), bias=.55, great_limb=True, tint=(.9, 1, .96)),
}


def build_stumps(*names):
    for i, n in enumerate(STUMPS):
        if names and n not in names: continue
        with Model(n, (i % 4 * 3.4, -14 + i // 4 * 3.0, 0), 'Stumps', kind='Seat' if n == 'Stump_Portable' else 'Stump') as m: fn, kw = STUMPS[n]; r, h = fn(m, **kw); m.info.update(radius=r, top=round(h, 3))


def build_notable(*names):
    for i, n in enumerate(NOTABLE):
        if names and n not in names: continue
        with Model(n, (i * 34, 40, 0), 'Notable', kind='NotableTree') as m: notable(m, **NOTABLE[n])
