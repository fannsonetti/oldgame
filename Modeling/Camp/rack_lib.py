"""Helpers for the drying rack (drying_rack_c0..c3 in Camp_PS1.blend). exec() camp_lib.py and building_lib.py first.
The rack itself was modelled step by step in the live Blender; DryingRack.cs mirrors RIDGE_Y and the hook positions, and
PrimalBuildingCatalog.cs the members. Unity frame: x right, y up, z forward.
"""
LEG, RIDGE_Y, RIDGE_R = .046, 1.835, .044


def at(sx, sz, y):
    """Axis of a post (sx: end, sz: front -1 / back 1) at height y. The pair cross side by side at 1.55 and hold the ridge in the fork."""
    t = (y + .05) / 1.6
    return (sx * (1.38 + ((1.22 if sz < 0 else 1.32) - 1.38) * t), y, sz * .5 * (1 - t))


def legdir(sx, sz): return (Vector(at(sx, sz, 1)) - Vector(at(sx, sz, 0))).normalized()


def bind(o, ca, a, ra, cb, b, rb, diags=(1, -1), turns=1, width=.04, gap=.005, seed=0):
    """Cord loops pulled tight round two members that cross side by side (axes a, b through ca, cb; radii ra, rb): each loop
    lies square to a diagonal of the crossing. diags=(1,) with more turns suits members at a narrow angle."""
    ca, cb, a, b = Vector(ca), Vector(cb), Vector(a).normalized(), Vector(b).normalized()
    if a.dot(b) < 0: b = -b
    n = (cb - ca).normalized(); rnd = random.Random(seed)
    for k in diags:
        d = a + b * k; d = (d - n * d.dot(n)).normalized(); p = d.cross(n)
        for t in range(turns):
            s = d * ((t - (turns - 1) / 2) * width * 1.12); loop = []
            for c, r, ax, sg in ((ca, ra, a, -1), (cb, rb, b, 1)):
                e = r * 1.12 + gap   # pulled in closer than the true slanted section, so the cord bites into the wood instead of standing off it
                for deg in (0, 60, 120, 180):
                    th = math.radians(deg); loop.append(c + s - p * e * math.cos(th) * sg + n * sg * (r + gap) * math.sin(th))
            with Add(o) as (bm, uv):
                for i in range(len(loop)):
                    u, v = loop[i], loop[(i + 1) % len(loop)]; h = d * width / 2; L = (v - u).length * D
                    x0, y0 = fit(L, 32, rnd), fit(width * D, RECT[CORD][3], rnd)
                    pts = [U(*(u - h)), U(*(v - h)), U(*(v + h)), U(*(u + h))]
                    uvs = [tile_uv(CORD, x0, y0), tile_uv(CORD, x0 + L, y0), tile_uv(CORD, x0 + L, y0 + width * D), tile_uv(CORD, x0, y0 + width * D)]
                    out = sum(pts, Vector()) / 4 - U(*((ca + cb) / 2 + s))
                    if (pts[1] - pts[0]).cross(pts[2] - pts[0]).dot(out) < 0: pts.reverse(); uvs.reverse()
                    face(bm, uv, pts, uvs)


def _hull(P):
    P = sorted(set(P)); cr = lambda o, a, b: (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])
    def half(Q):
        h = []
        for p in Q:
            while len(h) > 1 and cr(h[-2], h[-1], p) <= 1e-7: h.pop()
            h.append(p)
        return h[:-1]
    return half(P) + half(P[::-1])


def wrap(o, ca, a, ra, cb, b, rb, k=1, width=.034, gap=.006, seed=0):
    """One taut turn of cord round two members of different thickness crossing side by side (log_holder_c5): the hull of both
    slanted sections, square to a diagonal of the crossing (k = 1 or -1). Do not finish() these: they are open bands, wound outward here."""
    ca, cb, a, b = Vector(ca), Vector(cb), Vector(a).normalized(), Vector(b).normalized(); n = (cb - ca).normalized()
    d = a + b * k; d = (d - n * d.dot(n)).normalized(); p = d.cross(n); mid = (ca + cb) / 2; rnd = random.Random(seed); pts = []
    for c, r, ax in ((ca, ra, a), (cb, rb, b)):
        q = c + ax * ((mid - c).dot(d) / ax.dot(d)); e = r / abs(ax.dot(d))   # where the axis meets the cord's plane, and the slanted radius
        for i in range(6):
            t = math.radians(60 * i + 30); pts.append((round((q - mid).dot(p) + (e + gap) * math.cos(t) * 1.06, 5), round((q - mid).dot(n) + (r + gap) * math.sin(t) * 1.06, 5)))
    H = _hull(pts)
    with Add(o) as (bm, uv):
        for i in range(len(H)):
            u, v = (mid + p * h[0] + n * h[1] for h in (H[i], H[(i + 1) % len(H)])); h = d * width / 2; L = (v - u).length * D
            x0, y0 = fit(L, 32, rnd), fit(width * D, RECT[CORD][3], rnd)
            q = [U(*(u - h)), U(*(v - h)), U(*(v + h)), U(*(u + h))]
            t = [tile_uv(CORD, x0, y0), tile_uv(CORD, x0 + L, y0), tile_uv(CORD, x0 + L, y0 + width * D), tile_uv(CORD, x0, y0 + width * D)]
            if (q[1] - q[0]).cross(q[2] - q[0]).dot(sum(q, Vector()) / 4 - U(*mid)) < 0: q.reverse(); t.reverse()
            face(bm, uv, q, t)
