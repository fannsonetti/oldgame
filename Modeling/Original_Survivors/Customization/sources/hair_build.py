"""Modelled hairstyles, built in the scene 'Work | Hair' through the Blender MCP. M and F are fitted to their own heads.
   ns={}; exec(open(r'<workspace>/tools/hair_build.py').read(), ns); ns['make'](r'<workspace>', 'mohawk', 'afro')
   New shapes are functions below; locs keep their geometry and only pass through rescale()."""
import math, random, json, bpy
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree
PX = 48.0                                                    # texels per metre, same on both sexes
R = {'strand': (64, 24, 32, 40), 'curl': (96, 24, 16, 40), 'braid': (112, 24, 16, 40), 'drape': (25, 24, 25, 15)}
sin, cos, rad = math.sin, math.cos, math.radians
lerp = lambda a, b, t: a + (b - a) * t
def line(L, x):
    if x <= L[0][0]: return L[0][1]
    for (a, p), (b, q) in zip(L, L[1:]):
        if x <= b: return lerp(p, q, (x - a) / (b - a))
    return L[-1][1]

class Head:
    def __init__(s, W, sex):
        s.W, s.sex, s.m = W, sex, sex == 'M'; s.k = 1 if s.m else .77
        d, zt, e, n, mo, hr = (79, 1.810126582, 11, 15, 18, 7) if s.m else (73.5, 1.629523810, 9, 12, 14, 5); zr = lambda r: zt - (r + .5) / d
        s.ht = [[0, 1.51 if s.m else 1.3887], [1, zr(mo)], [2, zr(n)], [3, zr(e)], [4, zr(hr)], [5, 1.80 if s.m else 1.62]]
        s.yc = -.026 if s.m else .001; s.c = V((0, s.yc, 1.645 if s.m else 1.49))
        b = W.models['Original' + sex]['parts']['Body']; P = [V(b['base'][i:i+3]) for i in range(0, len(b['base']), 3)]
        s.bvh = BVHTree.FromPolygons(P, [t[:3] for t in b['tris']['head']], epsilon=0); s.torso = []; hv = sorted({i for t in b['tris']['head'] for i in t[:3]}); s.skull = [P[i] for i in hv] + [(P[t[i]] + P[t[(i+1) % 3]]) / 2 for t in b['tris']['head'] for i in range(3)]; s.skull += [V((-p.x, p.y, p.z)) for p in s.skull]
        for mod in ('Original', 'Tor', 'Lark'):
            for pn in ('Body', 'Top'):
                q = W.models[mod + sex]['parts'].get(pn)
                if q: s.torso.append(BVHTree.FromPolygons([V(q['base'][i:i+3]) for i in range(0, len(q['base']), 3)], [t[:3] for n, T in q['tris'].items() if n != 'head' for t in T], epsilon=0))
    def z(s, h): return line(s.ht, h)
    def far(s, o, d):                                        # outermost head surface along a ray from inside
        h = None; p = o
        for _ in range(6):
            q = s.bvh.ray_cast(p, d)[0]
            if q is None: break
            h = q; p = q + d * 1e-4
        return h or o + d * .1 * s.k
    def ray(s, d, off=0): d = V(d).normalized(); return s.far(s.c, d) + d * off
    def dir(s, az, el): a, e = rad(az), rad(el); return V((sin(a) * cos(e), -cos(a) * cos(e), sin(e)))
    def at(s, az, el, off=0): return s.ray(s.dir(az, el), off)
    def lev(s, az, h, off=0): a = rad(az); d = V((sin(a), -cos(a), 0)); return s.far(V((0, s.yc, s.z(h))), d) + d * off  # at a face height
    def el(s, az, h): d = s.lev(az, h) - s.c; return math.degrees(math.atan2(d.z, math.hypot(d.x, d.y)))
    def back(s, x, z):                                       # rearmost body behind (x,z), over all three bodies
        y = [q[0].y for t in s.torso for q in [t.ray_cast(V((x, 1, z)), V((0, -1, 0)))] if q[0]]; return max(y) if y else -9
    def chest(s, z):                                         # head hair that lies on the torso follows the chest
        a, b = (1.53, 1.42) if s.m else (1.40, 1.31); return min(1, max(0, (a - z) / (a - b)))

LONG = ('long-straight', 'ponytail', 'back-braid', 'twin-braids', 'side-swept', 'original-long')   # these rest on the torso; the rest belongs to the head alone

class Shape:
    def __init__(s, H): s.H, s.v, s.ix, s.f, s.u, s.n = H, [], {}, [], [], 0
    def vert(s, p, piece):
        k = (piece, *[round(c, 4) for c in p])
        if k not in s.ix: s.ix[k] = len(s.v); s.v.append([round(c, 5) for c in p])
        return s.ix[k]
    def face(s, pts, uv, reg):                               # uv in texels; the face slides by whole tiles until it lies inside its region
        ids = [s.vert(p, s.n) for p in pts]; keep = [i for i, a in enumerate(ids) if a != ids[i-1]]
        if len(keep) < 3: return
        out = []
        for a in (0, 1):
            lo = min(uv[i][a] for i in keep); w = max(uv[i][a] for i in keep) - lo; L = R[reg][2+a]; o = min(lo % L, max(0, L - w - .03)) + .015
            out.append([R[reg][a] + min(o + uv[i][a] - lo, L - .015) for i in keep])
        s.f.append([ids[i] for i in keep]); s.u.append([(x / 128, 1 - y / 64) for x, y in zip(*out)])
    def grid(s, P, reg='strand', closed=False, swap=False, u0=0, v0=0, k=1, even=False):
        """P[row][col]; strands run along the rows' index (V). swap: strands run across instead. even: straight columns, measured on the widest row. k: density correction"""
        s.n += 1
        if closed: P = [r + [r[0]] for r in P]
        if swap: P = [list(c) for c in zip(*P)]
        n = len(P[0]); U = []; vv = [[v0] * n]
        for r in P:
            a = [0]
            for p, q in zip(r, r[1:]): a.append(a[-1] + (V(q) - V(p)).length * PX)
            U.append([x - a[-1] / 2 + 16 + u0 for x in a])
        if even: U = [max(U, key=lambda r: r[-1] - r[0])] * len(P)
        for r, q in zip(P, P[1:]): d = [(V(b) - V(a)).length * PX for a, b in zip(r, q)]; vv.append([x + y for x, y in zip(vv[-1], d)])
        for i in range(len(P) - 1):
            for j in range(n - 1):
                c = [(i, j), (i, j+1), (i+1, j+1), (i+1, j)]
                if j < (n - 1) / 2: c = c[1:] + c[:1]        # mirrored diagonals
                s.face([P[a][b] for a, b in c], [(U[a][b] * k, vv[a][b] * k) for a, b in c], reg)
        return s
    def tube(s, path, rx, ry, sides=6, reg='strand', side=(1, 0, 0), turn=0, half=None, u0=0):
        """rings along a path; rx along 'side', ry across. half=(a,b): only that arc of the ring, in degrees, when the rest lies inside the head"""
        s.grid(rings(path, rx, ry, sides, side, turn, half), reg, closed=half is None, u0=u0); return s
    def bake(s, name):
        w = [{'Head': 1 - c, 'Chest': c} if c > .001 else {'Head': 1} for p in s.v for c in [s.H.chest(p[2]) if name in LONG else 0]]
        return s.H.W.new(name, s.H.sex, s.v, s.f, s.u, w)

def rings(path, rx, ry, sides=6, side=(1, 0, 0), turn=0, half=None):
    P = [V(p) for p in path]; out = []
    for i, p in enumerate(P):
        t = (P[min(i+1, len(P)-1)] - P[max(i-1, 0)]).normalized(); sd = V(side(i) if callable(side) else side); x = (sd - t * sd.dot(t)).normalized(); y = t.cross(x)
        A = [turn + 360 * j / sides for j in range(sides)] if half is None else [lerp(*half, j / sides) for j in range(sides + 1)]
        out.append([p + x * rx[i] * cos(rad(a)) + y * ry[i] * sin(rad(a)) for a in A])
    return out

def lanes(H, A, M, B, rows, off):
    """hair combed over the head: every lane runs from direction A through M to B (az, el); off(row 0-1, lane 0-1) = height over the scalp"""
    n = len(A); P = []
    for i in range(rows + 1):
        t = i / rows; r = []
        for j in range(n):
            a, m, b = H.dir(*A[j]), H.dir(*M[j]), H.dir(*B[j]); r.append(H.ray(a * (1-t)**2 + m * 2.2*t*(1-t) + b * t*t, off(t, j / (n - 1), i, j)))
        P.append(r)
    return P

def clear(H, P, gap=.003, smooth=0, sym=False, free=None):
    """lift a shell wherever the straight faces between its points would cut through the scalp; rows and columns meant to be embedded stay"""
    rad_ = lambda p: (p - H.c).length; top = lambda p: (H.ray(p - H.c) - H.c).length
    free = free or [[rad_(p) > top(p) + .001 and p.z > H.z(.6) for p in r] for r in P]
    P = [[p + (p - H.c).normalized() * max(0, top(p) + gap - rad_(p)) if free[i][j] else p for j, p in enumerate(r)] for i, r in enumerate(P)]
    for _ in range(6):
        for i in range(len(P) - 1):
            for j in range(len(P[0]) - 1):
                q = [(i, j), (i, j+1), (i+1, j+1), (i+1, j)]
                for g in [(0, 1), (1, 2), (2, 3), (3, 0), (0, 2), (1, 3)]:
                    c = [q[a] for a in g]
                    if not all(free[a][b] for a, b in c): continue
                    m = sum((P[a][b] for a, b in c), V()) / len(c); d = top(m) + gap - rad_(m)
                    if d > 0:
                        for a, b in c: P[a][b] = P[a][b] + (P[a][b] - H.c).normalized() * d
    n = len(P[0]); F = [(i*n+j, i*n+j+1, (i+1)*n+j+1, (i+1)*n+j) for i in range(len(P) - 1) for j in range(n - 1)]
    for _ in range(16):                                      # corners of the skull that still come through a face
        T = BVHTree.FromPolygons([p for r in P for p in r], F, epsilon=0); up = {}
        for v in H.skull:
            d = v - H.c; L = d.length; d.normalize(); o, _n, q, _d = T.ray_cast(H.c + d * .02, d)
            if o is not None and (o - H.c).length < L + gap and all(free[a // n][a % n] for a in F[q]):
                w = [1 / ((P[a // n][a % n] - o).length + .002) ** 2 for a in F[q]]; w = [x / sum(w) for x in w]; m = L + gap + .0005 - (o - H.c).length   # the nearest corner moves most
                for a, x in zip(F[q], w): up[a] = max(up.get(a, 0), m * x / sum(y * y for y in w))
        if not up: break
        for a, x in up.items(): p = P[a // n][a % n]; P[a // n][a % n] = p + (p - H.c).normalized() * x
    if sym:
        for r in P:
            for j in range(n // 2):
                a, b = r[j], r[-1-j]; m = max(rad_(a), rad_(b)); q = (b + V((-a.x, a.y, a.z))) / 2; q = H.c + (q - H.c).normalized() * m
                if abs(a.x + b.x) < .02: r[-1-j] = q; r[j] = V((-q.x, q.y, q.z))
    if smooth:                                               # even out the steps the lifting left, then lift again
        Q = [[(r[j-1] + r[j+1] + P[i-1][j] + P[i+1][j] + r[j] * 2) / 6 if 0 < j < len(r) - 1 and 0 < i < len(P) - 1 and free[i][j] else r[j] for j in range(len(r))] for i, r in enumerate(P)]
        return clear(H, Q, gap, smooth - 1, sym, free)
    return P

def resample(path, n):
    P = [V(p) for p in path]; L = [0]
    for a, b in zip(P, P[1:]): L.append(L[-1] + (b - a).length)
    return [V([line([[l, p[k]] for l, p in zip(L, P)], L[-1] * i / n) for k in range(3)]) for i in range(n + 1)]

def braid(S, path, r, lobes, taper=.55, side=(1, 0, 0), flat=.8, tail=True, root=True, u0=-6):
    """three-strand plait: swelling lobes that swing left and right of the line, closed ends"""
    Q = resample(path, 2 * lobes); n = 2 * lobes; P = []; X = []; Y = []
    for i, p in enumerate(Q):
        f = lerp(1, taper, i / n); sd = V(side); odd = i % 2; w = (1 if i % 4 == 1 else -1) * odd
        P.append(p + sd * w * .20 * r * f); X.append(r * f * (1.12 if odd else .86)); Y.append(r * f * flat * (1.08 if odd else .76))
    if root: X[0] *= 1.15; Y[0] *= 1.15
    if tail:
        d = (Q[-1] - Q[-2]).normalized(); e = r * taper; X[-1] = e * .55; Y[-1] = e * .5
        P += [Q[-1] + d * r * .9, Q[-1] + d * r * 2.2]; X += [e * .95, 0]; Y += [e * .7, 0]
    S.tube(P, X, Y, 6, 'braid', side, u0=u0); return S

def taut(P):
    """hair hung over a back does not follow its hollows: outward envelope of a (0,y,z) path"""
    for _ in P:
        for i in range(1, len(P) - 1):
            a, b, c = P[i-1], P[i], P[i+1]; P[i] = (b[0], max(b[1], lerp(a[1], c[1], (b[2] - a[2]) / (c[2] - a[2] or 1))), b[2])
    return P

def knot(S, o, axis, r, depth, layers, sides=8, dens=1):
    """wound bun: coils stacked along an axis, each ring turned against the last so the hair reads as wrapped. o lies on the scalp."""
    a = V(axis).normalized(); x = (V((1, 0, 0)) - a * a.x).normalized(); y = a.cross(x); P = []
    for i, (f, d) in enumerate(layers):
        P.append([V(o) + a * d * depth + x * r * f * cos(rad(360 * j / sides + 22 * i)) + y * r * f * sin(rad(360 * j / sides + 22 * i)) for j in range(sides)])
    S.grid(P, 'strand', closed=True, swap=True, k=dens); return S

# ------------------------------------------------------------------ styles
def hang(H, P, r, ease=.25):
    """y of a tail that falls from its tie and lies on the nape and back of all three bodies; ease: how much it bridges the hollow of the neck"""
    raw = []
    for (y, z), q in zip(P, r): raw.append((0, max(y, H.back(0, z) + q + .003, H.far(V((0, H.yc, z)), V((0, 1, 0))).y + q if z > H.z(.55) else -9), z))
    Y = [lerp(a[1], b[1], ease) for a, b in zip(raw, taut(list(raw)))]
    for _ in range(2): Y = [max(raw[i][1], (Y[i-1] + 2 * Y[i] + Y[i+1]) / 4) if 1 < i < len(Y) - 1 else Y[i] for i in range(len(Y))]   # one soft curve, never inside the body
    return [(0, y, a[2]) for y, a in zip(Y, raw)]

def ponytail(H):
    k, S = H.k, Shape(H); h = 2.35; zt = H.z(h); yb = H.lev(180, h).y; end = 1.335 if H.m else 1.222
    S.tube([(0, yb - .012*k, zt + .006), (0, yb + .002*k, zt + .005), (0, yb + .014*k, zt + .003), (0, yb + .028*k, zt - .003)], [.037*k, .039*k, .039*k, .031*k], [.037*k, .039*k, .039*k, .031*k], 6, 'braid')
    zs = [zt + .004*k, zt - .026*k, zt - .065*k] + [lerp(zt - .065*k, end, t) for t in (.22, .46, .72, .94, 1)]
    rx = [.034, .043, .050, .055, .056, .050, .034, 0]; ry = [.030, .034, .036, .038, .037, .032, .020, 0]; y0 = [.034, .044, .030, 0, 0, 0, 0, 0]
    P = hang(H, [(yb + y * k if y else -9, z) for y, z in zip(y0, zs)], [.8 * k * a for a in ry])
    S.tube([(0, yb - .015*k, zt + .004)] + P, [a*k for a in [.028] + rx], [a*k for a in [.028] + ry], 6); return S

def topknot(H):
    k, S = H.k, Shape(H); o = H.ray((0, .30 if H.m else .22, 1)); a = V((0, .22, 1)).normalized()
    knot(S, o, a, .064*k, .078*k, [(1.05, -.25), (.98, .06), (.80, .16), (.96, .26), (1, .50), (.88, .68), (.70, .74), (.66, .84), (.38, 1.02), (0, 1.04)], dens=.80); return S

def low_bun(H):
    k, S = H.k, Shape(H); o = H.lev(180, 1.75); a = V((0, 1, -.12))
    knot(S, o, a, .060*k, .066*k, [(.80, -.35), (1, .05), (1.02, .34), (.90, .58), (.70, .72), (.62, .70), (.42, .96), (0, 1.0)], dens=.87); return S

def back_braid(H):
    k, S = H.k, Shape(H); zt = H.z(2.6); yb = H.lev(180, 2.6).y; end = 1.24 if H.m else 1.17; n = 10
    zs = [lerp(zt - .006*k, end, i / n) for i in range(n + 1)]; r = [lerp(.037, .022, i / n) * k for i in range(n + 1)]
    P = hang(H, [(yb + .012*k if i == 0 else -9, z) for i, z in enumerate(zs)], [a * .68 for a in r])
    braid(S, [(0, yb - .028*k, zt + .012*k)] + P, .037*k, 8, .6); return S

def twin_braids(H):
    k, S = H.k, Shape(H); a = H.lev(98, 1.75)
    for sx in (1, -1):
        P = [(a.x - .022*k, a.y + .004, a.z + .022*k), (a.x + .006*k, a.y, a.z - .012*k)]
        P += [(.142, -.022, 1.550), (.142, -.058, 1.500), (.135, -.100, 1.435), (.127, -.134, 1.36), (.121, -.150, 1.30)] if H.m else [(.100, -.006, 1.400), (.098, -.022, 1.355), (.094, -.048, 1.305), (.089, -.085, 1.255), (.085, -.115, 1.205)]
        braid(S, [(x * sx, y, z) for x, y, z in P], .031*k, 8, .7, side=(sx, 0, 0), u0=-9.5)
    return S

def mohawk(H):
    k, S = H.k, Shape(H); n = 13; a0 = H.el(0, 3.95); a1 = 180 - H.el(180, .75); prof = [[0, .030], [.12, .062], [.35, .088], [.6, .080], [.85, .052], [1, .026]]; cols = []
    for i in range(n):
        t = i / (n - 1); a = rad(lerp(a0, a1, t)); d = V((0, -cos(a), sin(a))); h = line(prof, t) * k * (1 if i % 2 else .74); w = line([[0, .020], [.2, .030], [.8, .030], [1, .020]], t) * k
        p = H.ray(d); lean = V((0, .30, .10)) * h * (1 - t * .5); s = lambda x, u: p + d * (u * h) + lean * u * u + V((x, 0, 0))
        base = lambda x: H.ray(V((x / .12 / (1 if H.m else .8), d.y, d.z)), -.002)
        cols.append([base(-w) , s(-w * .85, .38), s(-w * .35, .80), s(0, 1), s(w * .35, .80), s(w * .85, .38), base(w)])
    S.grid(cols, swap=True)
    for c, e in ((cols[0], -1), (cols[-1], 1)): m = H.ray(V((0, -cos(rad(a0)), sin(rad(a0)))) if e < 0 else V((0, -cos(rad(a1)), sin(rad(a1)))), -.002); [S.face([m, c[j], c[j+1]], [(0, 0), (1, 2), (2, 2)] , 'strand') for j in range(6)]
    return S

def swept_back(H):
    k, S = H.k, Shape(H); n = 11; A = []; M = []; B = []
    for j in range(n):
        s = 2 * j / (n - 1) - 1; g = 1 if s >= 0 else -1; q = abs(s); odd = j % 2
        az = line([[0, 0], [.6, 42], [.8, 62], [1, 76]], q); h = line([[0, 4.10], [.6, 4.02], [.8, 3.65], [1, 2.75]], q); A.append((g * az, H.el(g * az, h)))
        M.append((g * line([[0, 0], [.4, 60], [1, 106]], q), line([[0, 89], [.4, 66], [1, 20]], q)))
        B.append((g * line([[0, 180], [1, 128]], q), H.el(180 - 50*q, .75) - (0 if odd else 5)))
    prof = [[0, -.004], [.10, .024], [.25, .032], [.5, .020], [.75, .016], [.93, .018], [1, -.006]]
    def off(t, s, i, j): return -.004 if t in (0, 1) else .003 if j in (0, n-1) else k * (lerp(line(prof, t), .014, abs(2*s - 1) ** 2) + (.004 if j % 2 else -.003))
    P = clear(H, lanes(H, A, M, B, 12, off), smooth=1, sym=True)
    S.grid(P); return S

def afro(H):
    k, S = H.k, Shape(H); rnd = random.Random(7); phi = (1 + 5 ** .5) / 2
    ico = [V(p).normalized() for p in [(-1, phi, 0), (1, phi, 0), (-1, -phi, 0), (1, -phi, 0), (0, -1, phi), (0, 1, phi), (0, -1, -phi), (0, 1, -phi), (phi, 0, -1), (phi, 0, 1), (-phi, 0, -1), (-phi, 0, 1)]]
    F = [(0,11,5),(0,5,1),(0,1,7),(0,7,10),(0,10,11),(1,5,9),(5,11,4),(11,10,2),(10,7,6),(7,1,8),(3,9,4),(3,4,2),(3,2,6),(3,6,8),(3,8,9),(4,9,5),(2,4,11),(6,2,10),(8,6,7),(9,8,1)]
    bottom = [[0, 4.12], [46, 4.0], [60, 3.6], [72, 2.6], [90, 1.9], [125, 1.1], [180, .9]]; spots = []
    for az in (0, 27, 53, 76, 100, 126, 154, 180):           # one row along the hairline, then rows up to the crown
        for g in ((1,) if az in (0, 180) else (1, -1)): spots.append((g * az, H.el(az, line(bottom, az)), .86))
    for n, e, r in ((9, 30, 1.08), (8, 52, 1.12), (3, 76, 1.2)):
        for i in range(n):
            az = (i + .5) * 360 / n - 180 + rnd.uniform(-6, 6)
            if e > H.el(abs(az), line(bottom, abs(az))) + 13: spots.append((az, e + rnd.uniform(-4, 4), r))
    for az in (112, -112, 145, -145, 180): spots.append((az, 7 + rnd.uniform(-4, 4), 1))
    balls = []
    for az, e, r in spots: r *= .054 * k * rnd.uniform(.90, 1.12); p = H.at(az, e, .006 * k); balls.append((p, r, V((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-1, 1))).normalized().to_track_quat('Z', 'Y')))
    inside = lambda q, me: (q - H.c).length < (H.ray(q - H.c) - H.c).length - .001 or any((q - p).length < r * .78 for n, (p, r, _) in enumerate(balls) if n != me)
    for n, (p, r, rot) in enumerate(balls):
        S.n += 1; pts = [p + (rot @ v) * r for v in ico]; d = (p - H.c).normalized(); ux = V((0, 0, 1)).cross(d).normalized(); uy = d.cross(ux); o = [rnd.randrange(16), rnd.randrange(40)]
        for a, b, c in F:
            q = [pts[a], pts[b], pts[c]]
            if not all(inside(x, n) for x in [*q, (q[0] + q[1] + q[2]) / 3, (q[0] + q[1]) / 2, (q[1] + q[2]) / 2, (q[0] + q[2]) / 2]): S.face(q, [(o[0] + (x - p).dot(ux) * PX * 1.42, o[1] - (x - p).dot(uy) * PX * 1.42) for x in q], 'curl')
    return S

def crown_braid(H):
    k, S = H.k, Shape(H); lobes = 13; n = lobes * 2; r = .033 * k; P = []
    for i in range(n):
        az = 360 * i / n + 180 / n; q = abs((az + 180) % 360 - 180); e = line([[0, H.el(0, 4.0) + (14 if H.m else 11)], [60, H.el(60, 4.0) + 9], [100, 28], [180, 24]], q); up = (H.at(az, e + 12) - H.at(az, e - 12)).normalized(); c = H.at(az, e); d = (c - H.c).normalized(); d = (d - up * d.dot(up)).normalized()
        odd = i % 2; w = (1 if i % 4 == 1 else -1) * odd * .16 * r; a, b = (r * 1.10, r * .92) if odd else (r * .84, r * .66); c = c + up * w
        P.append([c + up * a * cos(rad(t)) + (d * b * sin(rad(t)) if 0 < t < 180 else -d * .012 * k) for t in (0, 40, 90, 140, 180)])
    P.append(P[0]); S.grid(P, 'braid', u0=-12); return S

def side_swept(H):
    k, S = H.k, Shape(H); n = 13; A = []; M = []; B = []     # parted on the right, everything combed over to the left shoulder
    for j in range(n):
        t = j / (n - 1)
        A.append((line([[0, -22], [.35, -60], [.6, -128], [1, -118]], t), line([[0, H.el(22, 4.05)], [.2, 62], [.35, 68], [.6, 40], [1, H.el(118, 1.0)]], t)))
        M.append((line([[0, 22], [.35, 60], [.6, 168], [1, 180]], t), line([[0, 47 if H.m else 55], [.35, 60], [.6, 30], [1, H.el(180, .9)]], t)))
        B.append((line([[0, 70], [.35, 92], [.6, 110], [1, 128]], t), line([[0, -14], [1, H.el(128, .4)]], t)))
    prof = [[0, -.004], [.12, .014], [.4, .020], [.75, .030], [1, .020]]
    S.grid(clear(H, lanes(H, A, M, B, 11, lambda t, s, i, j: -.004 if t == 0 else k * (line(prof, t) + (.003 if j % 2 else -.003)) if 0 < j < n - 1 else (.002 if t < 1 else .006)), smooth=2))
    a = H.lev(98, 1.9); q = lambda P, x, y: S.tube(P, [v*k for v in x], [v*k for v in y], 8)
    P = [(a.x - .060*k, a.y + .03*k, a.z + .07*k), (a.x - .030*k, a.y + .012*k, a.z + .030*k), (a.x - .004*k, a.y, a.z - .012*k)]
    P += [(.140, -.034, 1.530), (.146, -.074, 1.465), (.136, -.112, 1.405), (.134, -.126, 1.350), (.114, -.138, 1.285)] if H.m else [(.102, -.012, 1.385), (.106, -.030, 1.335), (.098, -.062, 1.285), (.097, -.088, 1.235), (.082, -.108, 1.175)]
    q(P, (.020, .036, .046, .054, .058, .054, .040, 0), (.04, .062, .066, .056, .046, .036, .026, 0))
    P = [(x - (.020 + .004*i) * k, y - (.004 + .012*i) * k * (i < 4), z + (0 if i < 3 else .022 * k * (i - 2))) for i, (x, y, z) in enumerate(P[1:])]   # a shorter front layer
    q(P, (.020, .032, .040, .042, .036, .026, 0), (.04, .050, .042, .034, .028, .020, 0)); return S

def original_long(H):
    k, S = H.k, Shape(H); cols = [-180 + c for c in (-88, -62, -36, -14)]; cols = [92, 118, 144, 166, 180]
    zh = [1.700, 1.615, 1.525] if H.m else [1.530, 1.461, 1.392]; zb = [1.470, 1.412, 1.335] if H.m else [1.345, 1.300, 1.240]; tip = [1.335, 1.300, 1.272, 1.255, 1.245] if H.m else [1.245, 1.222, 1.200, 1.186, 1.180]
    X = [[None]*5, [None]*5, [.150, .140, .100, .045, 0], [.146, .132, .098, .046, 0], [.134, .116, .084, .042, 0], [.122, .102, .074, .036, 0], [.110, .092, .064, .032, 0]]
    P = []
    for i, z in enumerate(zh + zb + [None]):
        r = []
        for j, az in enumerate(cols):
            a = rad(az); d = V((sin(a), -cos(a), 0)); zz = z or tip[j]
            if i < 3: p = H.far(V((0, H.yc, zz)), d) + d * (-.002 if i == 0 else [0, .010, .022][i]) * (1 if H.m else .8)
            else: x = X[i][j] * (1 if H.m else .74); y = H.back(x, zz); y = max(y, lerp(.045, .10, j / 4) * k) + [0, 0, 0, .018, .016, .014, .008][i] * (1 if H.m else .85) + (.004 if j % 2 else 0); p = V((x, y, zz))
            r.append(p)
        P.append([V((-p.x, p.y, p.z)) for p in r[:-1]] + r[::-1]); P[-1] = P[-1][:4] + [r[4]] + r[3::-1]
    P[3:3] = [[a.lerp(b, .5) + V((0, .010, 0) if H.m else (0, .004, .022)) * k for a, b in zip(P[2], P[3])]]
    S.grid(P, 'drape'); return S

def dome(H, P):
    """crown as one low dome over the flat skull: highest on the centre line, the parting only a 3 mm groove"""
    y0, y1 = (-.060, .095) if H.m else (-.042, .085); up, fall, w, wide = (.022, .024, .10, .148) if H.m else (.018, .017, .078, .105)
    z0 = lambda y: H.bvh.ray_cast(V((0, min(y1, max(y0, y)), 3)), V((0, 0, -1)))[0].z + up
    for r in P:
        for j, p in enumerate(r):
            if p.z < H.z(3.8): continue
            p = r[j] = V((max(-wide, min(wide, p.x)), p.y, p.z))
            if p.z < H.z(4.4): continue
            t = z0(p.y); mid = abs(p.x) < .002
            r[j] = V((p.x, p.y, t - .003 if mid and y0 < p.y < y1 else min(p.z, t - fall * (p.x / w) ** 2)))
    return P

def curtain(H, long):
    """centre-parted hair as one closed shell: from the parting over the sides, to the chin (bob) or down the back (long)"""
    k, S = H.k, Shape(H); az = [64, 80, 98, 118, 140, 160, 180]; p0 = H.el(0, 4.12); ph = [p0, p0 + 12, p0 + 26, 78, 96, 110, 124]; n = len(az); half = []
    sag = lambda f, o: H.ray(V((0, -cos(rad(f)), sin(rad(f)))), o)
    side = [[2.9, .016], [2.0, .020], [1.2, .022], [.55, .024]] if long else [[2.9, .018], [2.0, .026], [1.2, .032], [.45, .030]]
    for j in range(n):                                       # one column from the parting down
        f = ph[j]; A = V((0, -cos(rad(f)), sin(rad(f)))); e1 = H.el(az[j], 2.9); Md = H.dir(az[j] * (.55 if j < 2 else .8 if j < 4 else 1), [56, 60, 62, 62, 58, 52, 48][j] if H.m else [64, 66, 66, 62, 58, 54, 50][j]); B = H.dir(az[j], e1); c = [sag(f, -.003 if j == 0 else .010 * k if j < 3 else .026 * k)]
        for t in (.22, .46, .72): c.append(H.ray(A * (1-t)**2 + Md * 2.2*t*(1-t) + B * t*t, k * ((.010 if t < .3 else .015) + (.003 if j % 2 else 0))))
        for h, o in side: c.append(H.lev(az[j], h, k * (o + (.003 if j % 2 else 0)) * (.8 if j == 0 else 1)))
        half.append(c)
    edge = [sag(p0, -.004)] + [H.ray(p - H.c + V((0, .006, 0)), -.004) for p in half[0][1:4]] + [H.lev(az[0] + 9, h, -.004) for h, _ in side]
    if long:
        zb = [1.472, 1.412, 1.335] if H.m else [1.345, 1.300, 1.240]; tip = [1.30, 1.29, 1.278, 1.268, 1.26, 1.254, 1.25] if H.m else [1.222, 1.214, 1.206, 1.200, 1.194, 1.189, 1.185]
        X = [[.150, .146, .128, .100, .066, .032, 0], [.146, .140, .122, .096, .064, .032, 0], [.136, .130, .114, .090, .060, .030, 0], [.120, .115, .100, .080, .054, .027, 0]]
        for i in range(4):
            for j in range(n):
                z = zb[i] if i < 3 else tip[j] - (.010 * k if j % 2 else 0); x = X[i][j] * (1 if H.m else .74); y = max(H.back(x, z), lerp(.045, .10, j / 6) * k) + [.020, .018, .016, .010][i] * (1 if H.m else .85) + (.003 if j % 2 else 0); half[j].append(V((x, y, z)))
            p = half[0][-1]; edge.append(V((p.x * .95, p.y - .014 * k, p.z)))
    else:
        for j in range(n): half[j].append(H.lev(az[j], .45, -.002) + V((0, 0, .012 * k)))
        edge.append(half[0][-1])
    if long:
        for c in [edge] + half:
            a, b = c[7], c[8]; c[8:8] = [a.lerp(b, .5) + (V((0, .014, .004) if H.m else (0, .004, .022)) * k if c is not edge else V())]
            if not H.m: c.insert(10, (c[9] + c[10]) / 2 + V((0, .005, .005)))   # rides over the hump of an old back
    cols = [edge] + half; mir = [[V((-p.x, p.y, p.z)) for p in c] for c in cols[:-1]]
    P = clear(H, [list(r) for r in zip(*(mir + cols[::-1]))], smooth=1, sym=True)
    P = dome(H, clear(H, dome(H, P), sym=True)); c = len(P[0]) // 2
    for i in range(0, len(P) - 2):                           # two centre points on one spot make a nick at the back of the crown
        if (P[i][c] - P[i+1][c]).length < .015: P[i+1][c] = (P[i][c] + P[i+2][c]) / 2 + V((0, .004, .004)) * k
    S.grid(P, even=True, k=.9); return S

def shaggy(H):
    """three overlapping layers of uneven locks; the top layer is also the fringe, and lies on the forehead"""
    k, S = H.k, Shape(H); rnd = random.Random(5)
    def layer(cols, top, hem, long, short, off, rows, closed):
        P = [[] for _ in range(rows + 1)]
        for i, az in enumerate(cols):
            q = abs((az + 180) % 360 - 180); tipd = i % 2 == 1; h = line(hem, q) - (line(long, q) if tipd else -short) + rnd.uniform(-.14, .14); sw = rnd.uniform(-4, 4) + (5 if tipd else 0); e0 = top(q)
            for r in range(rows + 1):
                t = r / rows; e1 = None; low = h < .5
                b = H.dir(az + sw, H.el(az + sw, max(h, .5))); a = H.dir(az, e0); d = a * (1 - t) + b * t; o = -.005 if r == 0 and not closed else k * (line(off, t) + (.005 if tipd else -.002) * t) * (1 - .6 * t * t if q < 50 else 1)
                p = H.ray(d, o)
                if low and r == rows: p = p + V((0, .008 * k, (h - .5) * .05))
                P[r].append(p)
        if closed: P = [r + [r[0]] for r in P]
        S.grid(clear(H, P), even=True, k=.8)
    layer([i * 15 for i in range(24)], lambda q: 90, [[0, 3.95], [40, 3.8], [60, 3.3], [90, 2.9], [180, 2.9]], [[0, .38], [40, .5], [70, .8], [180, .8]], .12, [[0, .014], [.5, .022], [.85, .020], [1, .011]], 4, True)
    layer([70 + i * 14.667 for i in range(16)], lambda q: 34, [[70, 1.8], [100, 1.6], [180, 1.6]], [[70, .8], [180, .8]], .15, [[0, 0], [.4, .016], [.75, .026], [1, .016]], 3, False)
    layer([104 + i * 13.818 for i in range(12)], lambda q: 4, [[104, 1.0], [140, .6], [180, .5]], [[104, .8], [180, 1.3]], .1, [[0, 0], [.5, .012], [1, .012]], 2, False); return S

BUILD = {'long-straight': lambda H: curtain(H, True), 'bob': lambda H: curtain(H, False), 'shaggy': shaggy, 'ponytail': ponytail, 'topknot': topknot, 'low-bun': low_bun, 'back-braid': back_braid, 'twin-braids': twin_braids, 'mohawk': mohawk, 'swept-back': swept_back, 'afro': afro, 'crown-braid': crown_braid, 'side-swept': side_swept, 'original-long': original_long}

def rescale(W, mesh, sex):
    """geometry kept: every UV island shrinks or grows to PX texels/m inside its own tile"""
    o = W.load(mesh, sex); me = o.data; me.calc_loop_triangles(); uv = me.uv_layers.active.data; root = list(range(len(uv)))
    def find(i):
        while root[i] != i: i = root[i]
        return i
    seen = {}
    for p in me.polygons:
        for li in p.loop_indices:
            root[find(li)] = find(p.loop_start); k = (me.loops[li].vertex_index, round(uv[li].uv.x * 128, 2), round(uv[li].uv.y * 64, 2)); seen[k] = seen.get(k, li); root[find(li)] = find(seen[k])
    isl = {}
    for t in me.loop_triangles:
        q = [uv[l].uv for l in t.loops]; ua = abs((q[1].x-q[0].x)*128*(q[2].y-q[0].y)*64 - (q[2].x-q[0].x)*128*(q[1].y-q[0].y)*64) / 2; isl.setdefault(find(t.loops[0]), []).append((ua, t.area))
    tiles = [R[n] for n in ('strand', 'curl', 'braid')]
    for n, (r, T) in enumerate(isl.items()):
        D = sorted(((u / a) ** .5, a) for u, a in T if a > 1e-8 and u > 0)
        if not D: continue
        tot = sum(a for _, a in D); c = 0
        for d, a in D:
            c += a
            if c >= tot / 2: break
        L = [l for l in range(len(uv)) if find(l) == r]; xy = [(uv[l].uv.x * 128, (1 - uv[l].uv.y) * 64) for l in L]; mx, my = [sum(p[i] for p in xy) / len(xy) for i in (0, 1)]
        t = next(t for t in tiles if t[0] <= mx <= t[0] + t[2]); f = PX / d; lo = [min(p[i] for p in xy) for i in (0, 1)]; hi = [max(p[i] for p in xy) for i in (0, 1)]; f = min(f, *[(t[2+i] - .1) / (hi[i] - lo[i]) for i in (0, 1)])
        o2 = [int((t[2+i] - .06 - (hi[i] - lo[i]) * f) * random.Random(n * 2 + i).random()) + .03 for i in (0, 1)]
        for l, p in zip(L, xy): uv[l].uv = [(t[0] + o2[0] + (p[0] - lo[0]) * f) / 128, 1 - (t[1] + o2[1] + (p[1] - lo[1]) * f) / 64]
    return o

def work(root):
    ns = {}; exec(open(root + '/tools/blender_work.py').read(), ns); return ns['Work'](root, 'Work | Hair')
def make(root, *names):
    W = work(root)
    for n in names:
        for s in 'MF': BUILD[n](Head(W, s)).bake(n) if n in BUILD else rescale(W, n, s)
        print(n, W.export(n))
