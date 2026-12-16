"""The Primal building pieces (walls, floors, roofs, frames). exec() camp_lib.py first, then this, inside the
live Blender (Blender MCP), then call build_all() or one builder. Each piece is built component by component as <id>_c<N>
objects, in the order PrimalBuildingCatalog.cs lists the components; each fills that component's part box, so colliders
and sockets keep their dimensions. Coordinates are given in the Unity piece frame (x right, y up, z forward); U() turns
them into Blender's.

Construction (2026-12-06 redesign): heavy round logs for posts, sills and wall plates; dense wattle woven over a packed
core so no light shows through; split half-log (puncheon) decks; rafters and battens under thick coursed thatch; fibre cord
lashings wherever two members are tied. Structural pieces use building_tex (same tile layout as camp_tex). The livestock
fence and gate are not built here: they keep their original hand-built models (Camp collection, camp_tex).

Joints must overlap, never just touch: round members are faceted (up to 10% thinner than their radius) and the PS1 shader snaps
vertices to a pixel grid, so parts that only meet show slits of light. Cores run into their frame, and neighbouring pieces lap
1-5 cm past the cell edge. hut_leak_check.py verifies it.
"""
import bpy, math, random
from mathutils import Vector

S, H = 3.0, 2.4
PX, POST_R = 1.37, .125          # wall posts: a .25 log ending flush with the cell edge
RAIL_R = .11                     # wall plate; the posts stop under it
PITCH = math.atan(.5)            # roofs rise 1.5 m over 3 m


def U(x, y, z):
    """Unity piece frame (y up) -> Blender local (z up). The FBX export maps Blender (x, y, z) to Unity (x, z, y)."""
    return Vector((x, z, y))


def piece(pid, coll='Building', camp=False):
    """Removes pid's old components and returns make(c): the empty object for component c at the piece's layout spot."""
    old = [o for o in bpy.data.objects if o.name.startswith(pid + '_c')]
    at = old[0].location.copy() if old else Vector()
    for o in old:
        m = o.data; bpy.data.objects.remove(o)
        if m and m.users == 0: bpy.data.meshes.remove(m)
    def make(c):
        o = obj('%s_c%d' % (pid, c), coll); o.location = at
        if not camp: o.data.materials[0] = bpy.data.materials['building_mat']
        return o
    return make


# ------------------------------------------------------------------ members
def pole(o, a, b, r, r1=None, sides=6, tile=BARK, caps=END, seed=0, twist=0.0):
    """A straight round member between two Unity-frame points, cut only where the texture tile needs it."""
    log(o, U(*a), U(*b), r, r1, sides=sides, tile=tile, caps=caps, seed=seed, twist=twist, seg=99)


def ring(o, at, axis, r, width=.045, sides=6, seed=0):
    """One band of cord round a member (Unity frame)."""
    c, ax = U(*at), U(*axis).normalized()
    log(o, c - ax * width / 2, c + ax * width / 2, r, sides=sides, tile=CORD, caps=None, seed=seed)


def tie(o, at, a1, r1, a2, r2, seed=0):
    """A lashed crossing of member 1 (axis a1, radius r1) over member 2: turns round member 1 on both sides of member 2,
    and two diagonal turns that bind the pair."""
    at, a1, a2 = Vector(at), Vector(a1).normalized(), Vector(a2).normalized()
    for s in (-1, 1): ring(o, at + a1 * s * (r2 + .035), a1, r1 * 1.12, seed=seed + s)
    for d in (a1 + a2, a1 - a2): ring(o, at, d.normalized(), (r1 + r2) * .7, width=.035, seed=seed + 7)


def wattle(o, x0, x1, y0, y1, z=0.0, depth=.15, spacing=.5, rod=.034, pitch=.064, seed=0, lap=(.06, .06, .03, .06), core=.45):
    """Dense wattle filling x0..x1, y0..y1: stakes, rods woven tight between them, and a packed core behind the rods so
    nothing shows through. lap: how far the core runs on into the members at its left, right, foot and top (0 at an opening);
    core: its share of the depth, different where two cores lap so their faces do not coincide."""
    rnd = random.Random(seed); l, r_, b, t = lap
    slab(o, U((x0 - l + x1 + r_) / 2, (y0 - b + y1 + t) / 2, z), (x1 - x0 + l + r_, depth * core, y1 - y0 + b + t), side=BARK, ends=BARK, grain='z')
    sr = .032; n = max(2, round((x1 - x0) / spacing) + 1)
    xs = [x0 + sr + (x1 - x0 - 2 * sr) * i / (n - 1) for i in range(n)]
    for i, x in enumerate(xs): pole(o, (x, y0, z), (x, y1 + rnd.uniform(0, .02), z), sr, sr * .85, sides=5, seed=seed * 31 + i)
    a = depth / 2 - rod * .75; rows = max(1, int((y1 - y0) / pitch))
    for r in range(rows):
        y = y0 + (y1 - y0) * (r + .5) / rows
        pts = [(x0 - min(l, .035) if i == 0 else x1 + min(r_, .035) if i == n - 1 else x, y + rnd.uniform(-.006, .006), z + a * (1 if (i + r) % 2 else -1)) for i, x in enumerate(xs)]
        tile = POLE if rnd.random() < .3 else BARK
        for k in range(n - 1):
            log(o, U(*pts[k]), U(*pts[k + 1]), rod, sides=4, twist=math.pi / 4, tile=tile, caps=END if k in (0, n - 2) else None, seed=seed * 97 + r * 13 + k, seg=99)


def _quad(bm, uv, pts, want, tile, rnd, grain=None):
    """A face whose winding is turned to point along `want`, UV'd at true size inside one tile. grain: the direction
    the tile's v (its long axis: straw stalks, wood grain) should follow; default the shared planar mapping."""
    n = (pts[1] - pts[0]).cross(pts[2] - pts[0])
    if n.length < 1e-10: n = (pts[2] - pts[0]).cross(pts[3] - pts[0])
    if n.dot(want) < 0: pts = pts[::-1]; n = -n
    n = n.normalized()
    if grain is None: face(bm, uv, pts, planar(tile, pts, n, rnd)); return
    w = (grain - n * grain.dot(n)).normalized(); u = w.cross(n)
    us, ws = [p.dot(u) * D for p in pts], [p.dot(w) * D for p in pts]
    ou = fit(max(us) - min(us), RECT[tile][2], rnd) - min(us); ow = fit(max(ws) - min(ws), RECT[tile][3], rnd) - min(ws)
    face(bm, uv, pts, [tile_uv(tile, a + ou, b + ow) for a, b in zip(us, ws)])


def plate(o, a0, a1, b0, b1, n, tb, th, tile=STRAW, cell=.5, rag=.05, seed=0):
    """A thick course (Unity frame corners of its underside): a0-a1 its butt edge, b0-b1 its head, n outward; tb, th its
    thickness at butt and head. Cut along the butt so every face fits inside one tile; the stalks run from butt to head,
    and the butt edge is ragged by up to `rag` metres."""
    rnd = random.Random(seed); a0, a1, b0, b1 = (U(*p) for p in (a0, a1, b0, b1)); n = U(*n).normalized()
    k = max(1, math.ceil((a1 - a0).length / cell))
    along, up = (a1 - a0).normalized(), (b0 - a0).normalized()
    ba = [a0.lerp(a1, i / k) - up * (rnd.uniform(0, rag) if 0 < i < k else 0) for i in range(k + 1)]; bb = [b0.lerp(b1, i / k) for i in range(k + 1)]
    ta = [p + n * tb * (rnd.uniform(.8, 1.15) if 0 < i < k else 1) for i, p in enumerate(ba)]; tt = [p + n * th for p in bb]
    g = (b0 + b1 - a0 - a1).normalized()
    with Add(o) as (bm, uv):
        for i in range(k):
            _quad(bm, uv, [ta[i], ta[i + 1], tt[i + 1], tt[i]], n, tile, rnd, g)
            _quad(bm, uv, [ba[i], ba[i + 1], bb[i + 1], bb[i]], -n, tile, rnd, g)
            _quad(bm, uv, [ba[i], ba[i + 1], ta[i + 1], ta[i]], -up, tile, rnd, n)
            _quad(bm, uv, [bb[i], bb[i + 1], tt[i + 1], tt[i]], up, tile, rnd, n)
        _quad(bm, uv, [ba[0], bb[0], tt[0], ta[0]], -along, tile, rnd, g)
        _quad(bm, uv, [ba[k], bb[k], tt[k], ta[k]], along, tile, rnd, g)


def puncheon(o, a, b, r, seed=0):
    """A split half-log between Unity points a and b on its flat face, flat side up, bark underneath."""
    rnd = random.Random(seed); A, B = U(*a), U(*b); z = (B - A).normalized(); up = Vector((0, 0, 1)); side = z.cross(up).normalized()
    sec = [side * math.cos(t) * r - up * math.sin(t) * r * .8 for t in [math.pi * i / 4 for i in range(5)]]
    ra, rb = [A + p for p in sec], [B + p for p in sec]
    with Add(o) as (bm, uv):
        for i in range(4):
            mid = (sec[i] + sec[i + 1]) / 2
            _quad(bm, uv, [ra[i], ra[i + 1], rb[i + 1], rb[i]], mid, BARK, rnd)
        _quad(bm, uv, [ra[0], ra[4], rb[4], rb[0]], up, POLE, rnd)
        for ring_, w in ((ra, -z), (rb, z)): _quad(bm, uv, list(ring_), w, END, rnd)


def course(o, a, b, down, length, width=.26, seed=0, depth=.035):
    """A fringe of thatch tufts from a to b (Unity frame), each hanging `length` along `down`."""
    rnd = random.Random(seed); a, b, down = U(*a), U(*b), U(*down).normalized()
    n = max(1, round((b - a).length / (width * .8)))
    for i in range(n):
        base = a.lerp(b, (i + rnd.uniform(.3, .7)) / n)
        tuft(o, base, base + down * length * rnd.uniform(.9, 1.1), width * rnd.uniform(.95, 1.2), depth=depth, seed=seed * 101 + i, flare=1.15, roll=0)


def coursed(o, x0, x1, z0, z1, y, n, step=.6, run=.76, tb=.2, th=.08, seed=0, hip=None):
    """Thatch laid in overlapping courses up a slope: y(z) the underside height, n the outward normal. hip(z) clips each
    course's near end (a hipped corner), else the courses span x0..x1."""
    z = z0; k = 0
    while z < z1 - .05:
        za, zb = z, min(z + run, z1)
        xa, xb = (hip(za) if hip else x0), (hip(zb) if hip else x0)
        plate(o, (xa, y(za), za), (x1, y(za), za), (xb, y(zb), zb), (x1, y(zb), zb), n, tb, th, seed=seed + k)
        z += step; k += 1


# ------------------------------------------------------------------ pieces
def posts(P, height, r=POST_R, x=PX, seed=0):
    """Components 0 and 1 of every wall: end posts set in the ground, let 5 cm into the wall plate. A packing rod on the outer
    side reaches 1 cm past the cell edge, so it crosses the next wall's and closes the joint between the two round posts."""
    for c, s in ((0, -1), (1, 1)):
        o = P(c); pole(o, (s * x, -.02, 0), (s * x, height + .05, 0), r, r * .94, sides=7, seed=seed + c)
        pole(o, (s * 1.465, -.02, 0), (s * 1.465, height + .05, 0), .05, sides=6, twist=math.pi / 2, seed=seed + c + 5)


def plate_rail(o, y, r=RAIL_R, seed=0):
    pole(o, (-S / 2 - .01, y, 0), (S / 2 + .01, y, 0), r, r * .95, sides=7, seed=seed)


def plate_ties(o, y, x=PX, r=POST_R, rr=RAIL_R):
    """The wall plate lashed down onto both posts, and bindings that hold the wattle to the posts."""
    for s in (-1, 1):
        tie(o, (s * x, y - rr * .45, 0), (1, 0, 0), rr, (0, 1, 0), r, seed=s)
        for yb in (.7, 1.7):
            if yb < y - .3: ring(o, (s * x, yb, 0), (0, 1, 0), r * 1.12, width=.05)


def foundation():
    P = piece('foundation'); h = S / 2; o = P(0)
    # two courses of rough stones under the sills, the lower half buried, joints staggered
    for k, (y, ht) in enumerate(((-.42, .34), (-.1, .34))):
        n = 24
        for i in range(n):
            t = ((i + .5 * k) / n) * 4; side, f = int(t) % 4, t % 1; c = -1.29 + 2.58 * f
            x, zz = [(c, -1.29), (1.29, c), (-c, 1.29), (-1.29, -c)][side]
            stone(o, U(x, y, zz), (.5, .44, ht), seed=k * 100 + i, subdiv=1)
    for c, (a, b) in enumerate((((-h, .25, h - .16), (h, .25, h - .16)), ((-h, .25, -h + .16), (h, .25, -h + .16)),
                                ((h - .16, .25, -h), (h - .16, .25, h)), ((-h + .16, .25, -h), (-h + .16, .25, h)))):
        pole(P(c + 1), a, b, .16, .15, sides=7, seed=10 + c)
    o = P(5)
    for i in range(20):
        x = -h + .075 + .15 * i
        puncheon(o, (x, .45, -h), (x, .45, h), .075, seed=i)
    for s in (-1, 1):      # rods under the deck's rim, crossing the next foundation's
        pole(o, (-h - .01, .37, s * (h - .03)), (h + .01, .37, s * (h - .03)), .055, sides=6, seed=30 + s)
        pole(o, (s * (h - .03), .37, -h - .01), (s * (h - .03), .37, h + .01), .055, sides=6, seed=33 + s)


def floor():
    P = piece('floor'); h = S / 2
    # each edge log carries an end joist, closing the side under the deck ends where the floor lies on a wall
    for c, s in ((0, 1), (1, -1)):
        o = P(c); pole(o, (-h, .1, s * (h - .1)), (h, .1, s * (h - .1)), .1, sides=7, seed=c + 1)
        pole(o, (s * (h - .02), .075, -h - .01), (s * (h - .02), .075, h + .01), .1, sides=7, seed=c + 3)
        pole(o, (-h - .01, .03, s * (h - .02)), (h + .01, .03, s * (h - .02)), .06, sides=6, seed=c + 5)
    o = P(2)
    for i in range(20):
        x = -h + .075 + .15 * i
        puncheon(o, (x, .2, -h), (x, .2, h), .075, seed=40 + i)


def wall():
    P = piece('wall'); top = H - 2 * RAIL_R
    posts(P, top)
    wattle(P(2), -PX + POST_R, PX - POST_R, 0, 1.15, seed=1, lap=(.06, .06, .03, .03))
    wattle(P(3), -PX + POST_R, PX - POST_R, 1.15, top, seed=2, core=.41)
    plate_rail(P(4), H - RAIL_R, seed=3)
    plate_ties(P(5), H - RAIL_R)


def half_wall():
    P = piece('half_wall'); r, x, rr = .1, 1.4, .1; top = 1.2 - 2 * rr
    posts(P, top, r, x)
    wattle(P(2), -x + r, x - r, 0, top, seed=5)
    plate_rail(P(3), 1.2 - rr, rr, seed=6)
    plate_ties(P(4), 1.2 - rr, x, r, rr)


def doorway():
    P = piece('doorway'); top = H - 2 * RAIL_R; jr, ly = .1, 2.075
    posts(P, top)
    for c, s in ((2, -1), (3, 1)): pole(P(c), (s * .6, -.02, 0), (s * .6, top + .05, 0), jr, jr * .95, sides=7, seed=20 + c)
    pole(bpy.data.objects['doorway_c3'], (-.56, -.015, 0), (.56, -.015, 0), .055, sides=6, seed=25)     # a low threshold, set with the second jamb: closes the door's foot
    wattle(P(4), -PX + POST_R, -.6 - jr, 0, top, seed=7)
    wattle(P(5), .6 + jr, PX - POST_R, 0, top, seed=8)
    o = P(6); pole(o, (-.78, ly, .02), (.78, ly, .02), .085, sides=6, seed=26)
    slab(o, U(0, (ly + top + .06) / 2, 0), (1.2, .0675, top + .06 - ly), side=BARK, ends=BARK)     # packing between lintel and plate
    plate_rail(P(7), H - RAIL_R, seed=27)
    o = P(8); plate_ties(o, H - RAIL_R)
    for s in (-1, 1):
        tie(o, (s * .6, ly, .02), (1, 0, 0), .085, (0, 1, 0), jr, seed=30 + s)
        tie(o, (s * .6, H - RAIL_R, 0), (1, 0, 0), RAIL_R, (0, 1, 0), jr, seed=33 + s)


def window_frame():
    P = piece('window_frame'); top = H - 2 * RAIL_R; sy, ly, wr = 1.05, 1.86, .06
    posts(P, top)
    wattle(P(2), -PX + POST_R, PX - POST_R, 0, sy - wr, seed=9)
    pole(P(3), (-.78, sy, .02), (.78, sy, .02), wr, sides=6, seed=40)
    wattle(P(4), -PX + POST_R, -.5, sy - wr, top, seed=10, lap=(.06, 0, .03, .06), core=.41)
    wattle(P(5), .5, PX - POST_R, sy - wr, top, seed=11, lap=(0, .06, .03, .06), core=.41)
    pole(P(6), (-.78, ly, .02), (.78, ly, .02), wr, sides=6, seed=41)
    wattle(P(7), -.5, .5, ly + wr, top, spacing=.34, seed=12, lap=(.05, .05, .06, .06))
    plate_rail(P(8), H - RAIL_R, seed=42)
    o = P(9); plate_ties(o, H - RAIL_R)
    for s in (-1, 1):
        for y in (sy, ly): tie(o, (s * .53, y, .02), (1, 0, 0), wr, (0, 1, 0), .035, seed=int(y * 10) + s)


def door():
    P = piece('door'); o = P(0)
    for i in range(10):
        x = -.477 + .106 * i
        pole(o, (x, .02, 0), (x, 1.95 + random.Random(i).uniform(0, .03), 0), .052, .05, sides=5, seed=50 + i)
    slab(o, U(0, 1.0, 0), (1.06, .03, 2.02), side=POLE, ends=POLE, grain='z')     # backing behind the slats, snug to jambs, sill and lintel
    o = P(1); lz = .085
    for y in (.4, 1.55): pole(o, (-.44, y, lz), (.44, y, lz), .035, sides=5, seed=int(y * 10))
    pole(o, (-.36, .45, lz), (.36, 1.5, lz), .03, sides=5, seed=59)
    o = P(2)
    for y in (.4, 1.55):
        for x in (-.36, .36): tie(o, (x, y, lz - .02), (1, 0, 0), .035, (0, 1, 0), .05, seed=int(y * 10 + x * 10))
        ring(o, (-.42, y + .06, .02), (0, 1, 0), .09, width=.035)     # rope hinge loops round the hinge-side slat


def post():
    P = piece('post'); pole(P(0), (0, 0, 0), (0, H, 0), .12, .115, sides=7, seed=60)


def beam():
    P = piece('beam'); pole(P(0), (-S / 2, .11, 0), (S / 2, .11, 0), .11, .105, sides=7, seed=61)
    o = P(1)
    for s in (-1, 1):
        for d in (-.06, .06): ring(o, (s * 1.38 + d, .11, 0), (1, 0, 0), .125)
        for d in ((1, 1, 0), (1, -1, 0)): ring(o, (s * 1.38, .02, 0), d, .15, width=.035)


def verge(o, a, b, n, seed=0):
    """A straw roll bound into a thatch edge, half outside it: it buries itself in the next roof's thatch, or finishes a free edge.
    a, b lie on the thatch's underside; n is its outward normal."""
    n = Vector(n).normalized() * .05
    pole(o, Vector(a) + n, Vector(b) + n, .05, sides=6, tile=STRAW, caps=STRAW, seed=seed)


def eave_fill(o, a, b, seed=0):
    """A straw bundle bedded on the wall plate from a to b, filling the height of the rafters up to the thatch."""
    up = Vector((0, .105, 0)); d = (Vector(b) - Vector(a)).normalized() * .01
    pole(o, Vector(a) + up - d, Vector(b) + up + d, .14, sides=8, tile=STRAW, caps=STRAW, seed=seed)


def _slope_y(z, lift=0.0): return .5 * z + lift
SLOPE_N = (0, 1, -.5)


def roof_slope():
    P = piece('roof_slope'); h = S / 2; rr, br = .08, .028
    for c, x in ((0, -1.38), (1, 1.38), (2, 0.0)):
        pole(P(c), (x, _slope_y(-.25, .07), -.25), (x, _slope_y(S, .07), S), rr, sides=6, seed=70 + c)
    o = P(3); bz = [.15, .75, 1.35, 1.95, 2.55]
    for i, z in enumerate(bz): pole(o, (-h, _slope_y(z, .19), z), (h, _slope_y(z, .19), z), br, sides=5, seed=75 + i)
    o = P(4)
    for z in bz:
        for x in (-1.38, 0, 1.38): tie(o, (x, _slope_y(z, .17), z), (1, 0, 0), br, (0, .5, 1), rr, seed=int(z * 10 + x))
    o = P(5)
    coursed(o, -h, h, -.32, S, lambda z: _slope_y(z, .22), SLOPE_N, seed=80)
    course(o, (-h, _slope_y(-.32, .3), -.32), (h, _slope_y(-.32, .3), -.32), (0, -.5, -1), .14, seed=81)
    for s in (-1, 1): verge(o, (s * h, _slope_y(-.3, .22), -.3), (s * h, _slope_y(S, .22), S), SLOPE_N, seed=82 + s)
    pole(o, (-h - .01, _slope_y(S, .25), S - .02), (h + .01, _slope_y(S, .25), S - .02), .1, sides=6, tile=STRAW, caps=STRAW, seed=85)   # ridge roll, crossing the opposite slope's
    eave_fill(o, (-h, 0, 0), (h, 0, 0), seed=86)


def roof_flat():
    P = piece('roof_flat'); h = S / 2; o = P(0)
    for i in range(21):
        z = -h + .0715 + .143 * i
        pole(o, (-h, .07, z), (h, .07, z), .07, sides=5, seed=90 + i)
    slab(o, U(0, .1, 0), (S, S, .03), side=BARK, ends=BARK)     # bark lining: straw showing between the poles reads as daylight
    # bearers round the rim, bedded on the wall plates: they close the hollows between the round poles
    for s in (-1, 1):
        pole(o, (-h - .01, .04, s * (h - .03)), (h + .01, .04, s * (h - .03)), .07, sides=6, seed=112 + s)
        pole(o, (s * (h - .03), .06, -h - .01), (s * (h - .03), .06, h + .01), .09, sides=6, seed=115 + s)
    o = P(1)
    for k, (z0, z1) in enumerate(((-h, 0), (0, h))):
        plate(o, (-h, .14, z0), (h, .14, z0), (-h, .14, z1), (h, .14, z1), (0, 1, 0), .16 + .01 * k, .16 + .01 * k, seed=95 + k)
    o = P(2)
    for x in (-.75, .75): pole(o, (x, .33, -h), (x, .33, h), .03, sides=5, seed=97)
    o = P(3)
    for x in (-.75, .75):
        for z in (-1.1, -.37, .37, 1.1): ring(o, (x, .33, z), (0, 0, 1), .045, width=.04)


def roof_corner():
    """A hipped corner: the front face (z <= x) rises toward +z, the left face (x <= z) toward +x; the hip runs from the
    front-left corner up to the apex over (+h, +h)."""
    P = piece('roof_corner'); h = S / 2; rr, br = .08, .028
    fy = lambda z, lift=0.0: .5 * (z + h) + lift      # front face height over plan z (left face: the same over x)
    pole(P(0), (-h - .25, fy(-h - .25, .04), -h - .25), (h, fy(h, .04), h), .09, sides=6, seed=100)
    # front face rafters run along z; the left face's are their mirror (x and z swapped)
    def mirror(p, left): return (p[2], p[1], p[0]) if left else p
    for c, left in ((1, False), (2, True)):
        o = P(c)
        pole(o, mirror((1.38, fy(-h - .25, .07), -h - .25), left), mirror((1.38, fy(h, .07), h), left), rr, sides=6, seed=101 + c)
        pole(o, mirror((0, fy(-h - .25, .07), -h - .25), left), mirror((0, fy(-.08, .07), -.08), left), rr, sides=6, seed=103 + c)
    bz = [-1.35, -.75, -.15, .45, 1.05]
    o = P(3)
    for left in (False, True):
        for z in bz: pole(o, mirror((z, fy(z, .19), z), left), mirror((h, fy(z, .19), z), left), br, sides=5, seed=110 + int(z * 10))
    o = P(4)
    for left in (False, True):
        for z in bz:
            for x in (0, 1.38):
                if x > z + .1: tie(o, mirror((x, fy(z, .17), z), left), mirror((1, 0, 0), left), br, mirror((0, .5, 1), left), rr, seed=int(z * 10 + x))
    o = P(5)
    coursed(o, -h - .37, h, -h - .32, h, lambda z: fy(z, .22), SLOPE_N, seed=120, hip=lambda z: z - .06)
    # the left face: the same courses with x and z swapped, normal mirrored
    for k, z in enumerate([-h - .32 + .6 * i for i in range(6)]):
        za, zb = z, min(z + .76, h)
        if za >= h - .05: break
        a0, a1, b0, b1 = ((za, fy(za, .22), za - .06), (za, fy(za, .22), h), (zb, fy(zb, .22), zb - .06), (zb, fy(zb, .22), h))
        plate(o, a0, a1, b0, b1, (-.5, 1, 0), .2, .08, seed=130 + k)
    course(o, (-h - .32, fy(-h - .32, .3), -h - .32), (h, fy(-h - .32, .3), -h - .32), (0, -.5, -1), .14, seed=140)
    course(o, (-h - .32, fy(-h - .32, .3), -h - .32), (-h - .32, fy(-h - .32, .3), h), (-1, -.5, 0), .14, seed=141)
    pole(o, (-h - .3, fy(-h - .3, .42), -h - .3), (h, fy(h, .42), h), .11, sides=6, tile=STRAW, seed=142)   # straw roll over the hip
    for left in (False, True):
        verge(o, mirror((h, fy(-h - .3, .22), -h - .3), left), mirror((h, fy(h, .22), h), left), mirror(SLOPE_N, left), seed=143 + left)
        eave_fill(o, mirror((-h, 0, -h), left), mirror((h, 0, -h), left), seed=146 + left)


def gable():
    """The triangle under a sloped roof's side: stands on the side wall's top, rising toward +x with the roof (turned half round
    for the other slope). Its core runs up into the thatch's edge; a king post stands at the ridge."""
    P = piece('gable'); h = S / 2; under = lambda x, lift=.22: .5 * (x + h) + lift      # the thatch's underside over x
    o = P(0)
    pole(o, (PX, -.02, 0), (PX, under(PX), 0), .115, .11, sides=7, seed=150)
    pole(o, (1.465, -.02, 0), (1.465, under(1.465), 0), .05, sides=6, twist=math.pi / 2, seed=151)
    pole(o, (-h, under(-h, .15), 0), (h, under(h, .15), 0), .06, sides=6, seed=152)
    o = P(1); rnd = random.Random(153); d = .034; k = 6; xs = [-h + S * i / k for i in range(k + 1)]; up, out = Vector((0, 0, 1)), Vector((0, 1, 0))
    with Add(o) as (bm, uv):
        for a, b in zip(xs, xs[1:]):
            foot, ta, tb = -.03, under(a, .27), under(b, .27)
            for s in (-1, 1): _quad(bm, uv, [U(a, foot, s * d), U(b, foot, s * d), U(b, tb, s * d), U(a, ta, s * d)], out * s, BARK, rnd, up)
            _quad(bm, uv, [U(a, ta, -d), U(b, tb, -d), U(b, tb, d), U(a, ta, d)], up, BARK, rnd)
            _quad(bm, uv, [U(a, foot, -d), U(b, foot, -d), U(b, foot, d), U(a, foot, d)], -up, BARK, rnd)
        for x, w in ((-h, -1), (h, 1)): _quad(bm, uv, [U(x, -.03, -d), U(x, -.03, d), U(x, under(x, .27), d), U(x, under(x, .27), -d)], Vector((w, 0, 0)), BARK, rnd, up)
    end = PX - POST_R + .035; stakes = [-1.0, -.5, 0.0, .5, 1.0]
    for i, x in enumerate(stakes): pole(o, (x, 0, 0), (x, under(x, .15), 0), .032, .028, sides=5, seed=154 + i)
    for r in range(24):      # rods woven as in the walls, each from the raking pole to the king post
        y = .034 + .064 * r; x0 = max(-h + .02, (y - .15) * 2 - h)
        if x0 > end - .12: break
        pts = [x0] + [x for x in stakes if x > x0 + .06] + [end]; odd = len(stakes) + 2 - len(pts) + r
        pts = [(x, y + rnd.uniform(-.006, .006), .05 * (1 if (i + odd) % 2 else -1)) for i, x in enumerate(pts)]
        tile = POLE if rnd.random() < .3 else BARK
        for i in range(len(pts) - 1):
            log(o, U(*pts[i]), U(*pts[i + 1]), .034, sides=4, twist=math.pi / 4, tile=tile, caps=END if i in (0, len(pts) - 2) else None, seed=160 + r * 13 + i, seg=99)
    o = P(2); tie(o, (PX, under(PX, .13), 0), (1, .5, 0), .06, (0, 1, 0), .115, seed=3)
    ring(o, (PX, .6, 0), (0, 1, 0), .13, width=.05)
    for x in (-.5, .5): ring(o, (x, under(x, .15), 0), (1, .5, 0), .075, width=.06)


PIECES = ['foundation', 'floor', 'wall', 'half_wall', 'doorway', 'window_frame', 'door', 'post', 'beam',
          'roof_slope', 'roof_flat', 'roof_corner', 'gable']


def build_all():
    for pid in PIECES: globals()[pid]()


def tris(pid):
    return sum(len(p.vertices) - 2 for o in bpy.data.objects if o.name.startswith(pid + '_c') and o.type == 'MESH' for p in o.data.polygons)


def export(pid, folder=r'D:\Vibecoded\OldGame\Assets\Primal\Resources\Camp'):
    """<pid>_PS1.fbx with every <pid>_c* object, taken to the origin for the export (their layout spot is kept)."""
    objs = [o for o in bpy.data.objects if o.name.startswith(pid + '_c') and o.type == 'MESH']
    keep = {o: o.location.copy() for o in objs}
    bpy.ops.object.select_all(action='DESELECT')
    # half a turn about Z for the export, as the camp pieces carry: Unity then reads Blender +x as +x and +y as +z
    for o in objs: o.location = (0, 0, 0); o.rotation_euler = (0, 0, math.pi); o.select_set(True)
    # Unity collapses a lone top-level mesh into the file's root and renames it, so a one-component piece gets an empty sibling
    holder = None
    if len(objs) == 1:
        holder = bpy.data.objects.new(pid + '_origin', None); bpy.context.scene.collection.objects.link(holder); holder.select_set(True)
    try:
        bpy.ops.export_scene.fbx(filepath='%s\\%s_PS1.fbx' % (folder, pid), use_selection=True, object_types={'MESH', 'EMPTY'},
                                 apply_scale_options='FBX_SCALE_ALL', mesh_smooth_type='FACE', use_mesh_modifiers=True, bake_anim=False)
    finally:
        if holder: bpy.data.objects.remove(holder)
        for o, l in keep.items(): o.location = l; o.rotation_euler = (0, 0, 0)
    return [o.name for o in objs]
