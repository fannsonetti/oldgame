"""Exposed roots welded into the wall they grow from. exec after environment_lib.py.

foot() builds the wall round the foot of a stump (or the collar round a notable tree) out of n panels. A root takes the place of one or two
panels and starts from their own vertices, so wall and root are one surface. Roots are data, so every formation is designed, not scattered:
    (first panel, panels wide 1|2, crest height, length, bow, skew, fork)
bow = radians it curves over its length, skew = degrees it leaves off the radial, fork = 0 or where (0..1) a two-panel root divides.
Only what shows is built: no undersides, and a root ends where it slips under the ground."""


def grow(p, rng, row, a, length, segs, bow, crest, fork, sink, tint, bend_at=.5):
    """Carries a section (bottom, tops..., bottom) along the ground until it goes under."""
    U = rng.uniform; k = len(row) - 2; mid = (row[0] + row[-1]) / 2; c = Vector((mid.x, mid.y, 0)); W = Vector((row[-1].x - row[0].x, row[-1].y - row[0].y, 0)).length / 2
    v = 0.; last = 0.; lean = U(-.25, .25); split = max(1, min(segs - 1, round(segs * fork))) if fork and k == 3 else 0
    def shade(q): return grey(.86 * (.68 + .32 * min(1, max(0, (q.z + .02) / .3))), 0, tint)                      # soil stains it where it goes in
    for i in range(1, segs + 1):
        t = (i / segs) ** 1.25; step = length * (t - last); last = t
        a += bow * (1.5 if i / segs > bend_at else .5) / segs + (U(-.16, .16) if i < segs else 0); d = Vector((math.cos(a), math.sin(a), 0)); side = Vector((-d.y, d.x, 0)); c = c + d * step
        w = W * (.12 + .88 * (1 - t) ** (1.0 if k == 2 else 1.35)) * (U(.88, 1.12) if i < segs else .6)
        z = (crest * (1 - t) ** 2.6 + w * .6 * min(1, t * 3)) * (1 - t ** 5) * U(.9, 1.08) - .07 * t ** 4 if i < segs else -.06 - .2 * sink
        if k == 2: tops = [(-.5 + lean, .88), (.45 + lean, 1)] if lean > 0 else [(-.45 + lean, 1), (.5 + lean, .88)]
        else: tops = [(-.62, .66), (lean, 1), (.62, .7)]
        new = [c - side * w - UP * sink] + [c + side * w * x + UP * (z * h if z > 0 else z) for x, h in tops] + [c + side * w - UP * sink]
        v1 = v + max(.02, step); u = [0.]
        for j in range(k + 1): u.append(u[-1] + max(.04, (row[j + 1] - row[j]).length) / (TILE_R * math.tau))
        for j in range(k + 1):
            q = [row[j + 1], row[j], new[j], new[j + 1]]; p.face(q, [(u[j + 1], v), (u[j], v), (u[j], v1), (u[j + 1], v1)], [shade(x) for x in q])
        row, v = new, v1
        if i == split:                                         # the crest becomes the crotch: each half keeps its own side and gains an inner wall
            M = row[2]; V = Vector((M.x, M.y, -sink)); rest = length * (1 - t); big = rng.random() < .5
            for half, s, n in (([row[0], row[1], M, V], -1, big), ([V, M, row[3], row[4]], 1, not big)):
                grow(p, rng, half, a + s * U(.3, .5) * (.7 if n else 1.25), rest * (1.1 if n else .65), max(2, segs - i), -s * U(.1, .45), max(0, M.z * .8), 0, sink, tint)
            return


def foot(m, part, mats, r, heights, roots, low=-.22, sink=.13, flare_k=.22, tint=(1, 1, 1), jitter=0., segs=4, axis=None, radius=None, mid=True, rough=.13, n=None, tuck=None):
    """The bark wall from below ground up to the rim at `heights` (a list, one per panel corner, or a function of the corner's x, y), with its roots.
    `n` panels when heights is a function; `tuck`: the rim's radius instead, to hide a collar's top edge inside the trunk it hugs. Returns the part and the rim. Corner s stands at angle s/n, off by up to `jitter` of a panel."""
    p = m.part(part, *mats); seed = m.U(0, 90); rng = random.Random(m.name + ' foot'); n = n or len(heights); tiles = max(1, round(r / TILE_R)); ang = [math.tau * (s + rng.uniform(-jitter, jitter)) / n for s in range(n)]
    def P(s, z):
        a = ang[s % n]; k = 1 + flare_k * math.exp(-max(0, z) * 5) + rough * noise.noise(Vector((math.cos(a) * 2 + seed, math.sin(a) * 2, z * 1.5)))
        R = radius(z) if radius else r * k
        return (axis(z) if axis else UP * z) + Vector((math.cos(a) * R, math.sin(a) * R, 0))
    H = [heights(P(s, .4)) for s in range(n)] if callable(heights) else heights
    knee = [[] for _ in range(n)]; taken = {}
    for R in roots:
        s0, span, crest = R[:3]
        for j in range(span):
            assert (s0 + j) % n not in taken, (m.name, 'two roots on panel', s0 + j); taken[(s0 + j) % n] = 1
        for j in range(span + 1): knee[(s0 + j) % n].append(crest * (1 if span == 1 or j == 1 else .68))
    knee = [min(sum(k) / len(k) if k else .10, H[s] - .07) for s, k in enumerate(knee)]
    rim = [P(s, H[s]) if not tuck else axis(H[s]) + Vector((math.cos(ang[s]), math.sin(ang[s]), 0)) * tuck(H[s]) for s in range(n)]; B = [P(s, low) for s in range(n)]; K = [P(s, knee[s]) for s in range(n)]
    rows = [K] + ([[P(s, knee[s] + min(.24, (H[s] - knee[s]) * .5)) for s in range(n)]] if mid else []) + [rim]
    C = lambda v: grey(.62 + .34 * min(1, max(0, v.z) / .35), 0, tint)
    for s in range(n):
        j = (s + 1) % n; u0, u1 = s / n * tiles, (s + 1) / n * tiles
        for a, b in ([] if s in taken else [(B, K)]) + list(zip(rows, rows[1:])):
            q = [a[s], a[j], b[j], b[s]]; p.face(q, [(u0, q[0].z), (u1, q[1].z), (u1, q[2].z), (u0, q[3].z)], [C(v) for v in q])
    for s0, span, crest, length, bow, skew, fork in roots:
        ids = [(s0 + j) % n for j in range(span + 1)]; row = [B[ids[0]]] + [K[i] for i in ids] + [B[ids[-1]]]; o = row[-1] - row[0]
        grow(p, rng, row, math.atan2(-o.x, o.y) + math.radians(skew), length, segs + (1 if length > r * 2.4 else 0), bow, crest, fork, sink, tint)
    return p, rim


def open_edges(name, part, above=-.02):
    """Edges with one face that stand above ground, outside loose splinters: each would be a gap. [] means the surface is closed."""
    import bmesh
    o = next(c for c in bpy.data.objects[name].children if c['part'] == part); bm = bmesh.new(); bm.from_mesh(o.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=.0005); bm.verts.ensure_lookup_table()
    first = min(bm.verts, key=lambda v: v.co.z); seen, todo = {first}, [first]
    while todo:
        for e in todo.pop().link_edges:
            for v in e.verts:
                if v not in seen: seen.add(v); todo.append(v)
    out = [tuple(round(x, 2) for x in (e.verts[0].co + e.verts[1].co) / 2) for e in bm.edges if len(e.link_faces) != 2 and e.verts[0] in seen and max(v.co.z for v in e.verts) > above]
    bm.free(); return out
