"""Modelled facial hair, built in the scene 'Work | Beards'. Run through the Blender MCP:
   B={'ROOT':r'<workspace>'}; exec(open(r'<workspace>/tools/beards_build.py').read(), B); B['build']('beard-full')
   All sizes are metres on the male head; K scales them for the smaller female head."""
import bmesh, math, random
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree
ns = {}; exec(open(ROOT + '/tools/blender_work.py').read(), ns); W = ns['Work'](ROOT, 'Work | Beards')
D = 48                                                                   # texels per metre
HEAD = {                                                                 # jaw: azimuth, x, y, z of the jaw edge; nose and mouth: heights of those texel rows
 'M': dict(k=1, hw=.137, hd=.159, yc=-.026, nose=1.614, mouth=1.576, ears=1.64, jaw=[(0,0,-.15,1.51),(38,.067,-.126,1.522),(64.5,.103,-.083,1.545),(89,.116,-.029,1.545)]),
 'F': dict(k=.78, hw=.102, hd=.111, yc=.001, nose=1.459, mouth=1.432, ears=1.478, jaw=[(0,0,-.08,1.389),(33,.042,-.07,1.393),(58,.061,-.041,1.397),(92,.073,.005,1.40)])}
def line(L, x):
    if x <= L[0][0]: return L[0][1]
    for a, b in zip(L, L[1:]):
        if x <= b[0]: return a[1] + (b[1]-a[1])*(x-a[0])/(b[0]-a[0])
    return L[-1][1]

class Shape:
    def __init__(s, sex):
        s.sex = sex; s.__dict__.update(HEAD[sex]); s.bm = bmesh.new(); s.off = s.bm.faces.layers.int.new('off'); s.rnd = random.Random(7); s.tile = 'strand'
        b = W.models['Original'+sex]['parts']['Body']; s.tree = BVHTree.FromPolygons([b['base'][i:i+3] for i in range(0, len(b['base']), 3)], [t[:3] for t in b['tris']['head']])
    def out(s, th): a = math.radians(th); return V((math.sin(a)*s.hw, -math.cos(a)*s.hd, 0)).normalized()
    def surf(s, th, z, out=0):
        """point on the face at azimuth th (signed, + = the character's left) and height z, moved outward"""
        d = s.out(th); o = V((0, s.yc, z)); h = s.tree.ray_cast(o + d*.6, -d)[0]; assert h, (s.sex, th, z); return h + d*out
    def at(s, x, z, out=0):
        """point on the front of the face at x"""
        h = s.tree.ray_cast(V((x, -1, z)), V((0, 1, 0)))[0]; assert h, (s.sex, x, z); return h + V((0, -out, 0))
    def jaw_at(s, th):
        a = abs(th); return V((math.copysign(line([(j[0], j[1]) for j in s.jaw], a), th), line([(j[0], j[2]) for j in s.jaw], a), line([(j[0], j[3]) for j in s.jaw], a)))
    def z(s, h):                                                           # face height: 0 jaw front, 1 mouth, 2 nose, 3 ear
        return line([(0, s.jaw[0][3]), (1, s.mouth), (2, s.nose), (3, s.ears)], h)
    def grid(s, cols, off=0, close=False):
        vs = [[s.bm.verts.new(p) for p in c] for c in cols]; n = len(cols[0])
        for a, b in zip(vs, vs[1:]):
            for i in range(n if close else n-1):
                j = (i+1) % n; f = [a[i], b[i], b[j], a[j]]
                if len({tuple(round(c, 5) for c in v.co) for v in f}) > 2: s.bm.faces.new(f)[s.off] = off
        return vs
    def hull(s, ths, top, mid, low, drop, taper=1, mids=.45, close=True, und=.8, deep=.74):
        """volume that grows out of the face at height top(th), is fullest at the jaw and turns under it. top in face heights, mid/low/drop in metres.
           Both ends and every rim lie inside the head."""
        cols = []
        for n, th in enumerate(ths):
            end = n in (0, len(ths)-1) and close; J = s.jaw_at(th); d = s.out(th); a = abs(th); zt = s.z(line(top, a)); zm = zt + (J.z-zt)*mids; k = s.k; inn = V((J.x*.62, s.yc + (J.y-s.yc)*.62, J.z+.008))
            if end: cols.append([s.surf(th, zt, -.0025), s.surf(th, zm, -.0025), V((J.x*.95, s.yc+(J.y-s.yc)*.95, J.z+.006)), inn, inn, inn]); continue
            m, l, dr = line(mid, a)*k, line(low, a)*k, line(drop, a)*k
            cols.append([s.surf(th, zt, -.0025), s.surf(th, zm, m), J + d*l + V((0, 0, -dr*.25)), J + d*l*taper + V((0, 0, -dr)), V((J.x*deep, s.yc+(J.y-s.yc)*deep, J.z-dr*und)), inn])
        s.grid(cols)
    def lock(s, path, w, dep, off=None, side=None):
        """tapered clump with a ridge on its outer side. path: points, first one buried; w, dep: full width and ridge height at each point but the last, the tip"""
        cols = []
        for i, p in enumerate(path[:-1]):
            t = (path[i+1]-path[max(0, i-1)]).normalized(); o = V((p.x/s.hw**2, (p.y-s.yc)/s.hd**2, 0)).normalized() if side is None else side
            r = t.cross(o).normalized(); o = r.cross(t).normalized(); cols.append([p - r*w[i]/2, p + o*dep[i], p + r*w[i]/2, p - o*dep[i]*.55])
        cols.append([path[-1]]*4); s.grid(cols, s.rnd.randrange(0, 14) if off is None else off, True)
    def hang(s, th, z0, length, w, dep=.014, out=.012, sweep=0, flick=0, n=3, inset=.006):
        """lock from the face or jaw at azimuth th, height z0, falling length metres; sweep moves the tip round the head, flick moves it outward"""
        k = s.k; J = s.jaw_at(th); d = s.out(th); side = V((-d.y, d.x, 0)); p0 = s.surf(th, max(z0, J.z+.002), -inset); p0.z = z0; pts = [p0]
        for i in range(1, n+1):
            t = i/n; pts.append(p0 + d*((inset + out*k*math.sin(min(1, t*1.5)*math.pi/2)) + flick*k*t*t) + side*sweep*k*t*t + V((0, 0, -length*k*t)))
        W_ = [w*k*a for a in ([.8, 1, .62] if n == 3 else [.8, 1.05, .9, .5])]; s.lock(pts, W_, [dep*k*a for a in ([.7, 1, .7] if n == 3 else [.7, 1, .9, .55])])
    def tube(s, path, rz, ry, off=3):
        """four-sided tapered roll lying in the plane of the face; rz across, ry towards the viewer"""
        cols = []
        for i, p in enumerate(path):
            t = (path[min(i+1, len(path)-1)] - path[max(0, i-1)]).normalized(); f = V((0, -1, 0)); r = t.cross(f).normalized(); f = r.cross(t)
            cols.append([p + r*rz[i], p + f*ry[i], p - r*rz[i], p - f*ry[i]])
        vs = s.grid(cols, off, True)
        for e in (vs[0], vs[-1]): s.bm.faces.new(e)[s.off] = off
    def lump(s, c, a, b, d, off=0):
        p = [s.bm.verts.new(c+v) for v in (a, b, -a, -b, d, -d)]
        for i in range(4):
            for e in (4, 5): s.bm.faces.new([p[i], p[(i+1) % 4], p[e]])[s.off] = off
    def moustache(s, w=.058, fall=.03, fat=1):
        """two thick lobes over the upper lip that run down into the beard beside the mouth"""
        k = s.k; m = (s.nose+s.mouth)/2+.003*k
        for q in (1, -1):
            p = [s.at(q*x*k, z, o*k) for x, z, o in ((-.002, m, -.003), (w*.4, m-.001*k, .008), (w*.8, s.mouth+.004*k, .009), (w, s.mouth-fall*k, .003))]
            s.tube(p, [.009*k*fat, .0115*k*fat, .011*k*fat, .006*k], [.010*k*fat, .011*k*fat, .011*k*fat, .006*k], 2)
    def finish(s, mesh, mirror=False):
        bm = s.bm
        if mirror:
            g = bmesh.ops.duplicate(bm, geom=list(bm.verts)+list(bm.edges)+list(bm.faces))['geom']
            for v in g:
                if isinstance(v, bmesh.types.BMVert): v.co.x *= -1
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-5); bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.verts.index_update(); verts = [tuple(v.co) for v in bm.verts]; faces, uvs = [], []; T = {'strand': (64, 24, 32, 40)}[s.tile]
        for f in bm.faces:                                               # each face keeps its true size in texels, strands down its slope, placed by azimuth and height so neighbours nearly continue
            c = f.calc_center_median(); n = f.normal; d = V((0, 0, -1)); d = d - n*d.dot(n); d = d.normalized() if d.length > .25 else (V((0, -1, 0)) - n*n.dot(V((0, -1, 0)))).normalized(); u = n.cross(d)
            if u.x*(1 if c.y < s.yc+.02 else -1) < 0: u = -u
            uc = 16 + math.atan2(c.x/s.hw, -(c.y-s.yc)/s.hd)*s.hw*D + (f[s.off]*5 % 7 - 3 if f[s.off] else 0); vc = 4 + (s.ears-c.z)*D + f[s.off]
            q = [[uc + (v.co-c).dot(u)*D, vc + (v.co-c).dot(d)*D] for v in f.verts]
            for k, lim in ((0, T[2]), (1, T[3])):
                lo, hi = min(x[k] for x in q), max(x[k] for x in q); m = .2-lo if lo < .2 else lim-.2-hi if hi > lim-.2 else 0
                for x in q: x[k] += m
            faces.append([v.index for v in f.verts]); uvs.append([((T[0]+x)/128, 1-(T[1]+y)/64) for x, y in q])
        bm.free(); W.new(mesh, s.sex, verts, faces, uvs); return len(verts)
FAN = [-86, -72, -57, -43, -29, -14, 0, 14, 29, 43, 57, 72, 86]
# top edge of the geometry, a little under the top of the paint so that paint carries the hairline
TOP = [(0, .5), (14, .56), (29, .84), (43, 1.1), (57, 1.45), (72, 2.0), (86, 2.4)]

def full(s):
    s.hull(FAN, TOP, [(0, .017), (43, .017), (72, .010)], [(0, .032), (29, .031), (57, .025), (72, .014)], [(0, .062), (14, .056), (29, .05), (43, .038), (57, .024), (72, .008)], .6, und=.75)
    for th, z, l, w in ((-40, .4, .07, .062), (-14, .34, .088, .066), (13, .32, .095, .068), (38, .42, .076, .062)): s.hang(th, s.z(z), l, w, .012, .027, 0, -.014)
    s.moustache()
def long(s):
    g = .94 if s.sex == 'M' else .86
    s.hull(FAN, TOP, [(0, .02), (43, .02), (72, .011)], [(0, .036), (29, .035), (57, .026), (72, .013)], [(0, .13), (14, .14), (29, .11), (43, .085), (57, .05), (72, .018)], .55, und=.62, deep=.95)
    for th, z, l, w, o, sw in ((-62, .6, .06, .05, .014, .008), (62, .6, .052, .05, .014, -.008), (-50, .6, .125, .06, .027, .016), (50, .6, .138, .06, .027, -.016), (-33, .45, .185, .064, .034, .024), (34, .45, .17, .064, .034, -.024),
                           (-16, .4, .235, .062, .038, .012), (17, .4, .212, .064, .038, -.008), (1, .42, .252, .062, .042, .004), (-25, .3, .145, .052, .044, 0), (9, .34, .155, .054, .049, -.004), (-8, .34, .115, .048, .047, 0)):
        s.hang(th, s.z(z), l*g, w, .02, o, sw, .001, 4)
    s.moustache(.062, .04, 1.1)
def bushy(s):
    s.hull(FAN, TOP, [(0, .022), (43, .025), (72, .016)], [(0, .038), (29, .04), (57, .04), (72, .026)], [(0, .06), (29, .06), (57, .045), (72, .02)], .8)
    for i, th in enumerate((-70, -57, -45, -31, -17, -3, 11, 26, 40, 54, 68)): s.hang(th, s.z(line([(0, .35), (72, .6)], abs(th))), (.06, .07, .108, .09, .125, .10, .132, .085, .115, .078, .058)[i], .058, .02, .04 if abs(th) < 60 else .03, (th and math.copysign(.016, th))*(.3+abs(th)/90), .014 if abs(th) < 60 else .004)
    for i, th in enumerate((-66, -42, -22, 20, 45, 64)): s.hang(th, s.z(line([(0, .6), (43, .95), (66, 1.0)], abs(th))), (.066, .062, .058, .064, .058, .07)[i], .052, .018, .028 if abs(th) < 50 else .02, math.copysign(.004, th), .01)
    s.moustache(.066, .03, 1.2)
def dutch(s):
    s.hull(FAN, [(0, .5), (14, .55), (29, .84), (43, 1.12), (57, 1.5), (72, 2.0), (86, 2.4)], [(0, .014), (43, .016), (72, .009)], [(0, .029), (29, .031), (57, .028), (72, .014)], [(0, .06), (14, .066), (29, .056), (43, .052), (57, .03), (72, .01)], 1.45, und=.95, deep=.8)
    for th, z, l, w in ((-46, .3, .07, .074), (-23, .22, .084, .078), (1, .2, .088, .08), (24, .22, .08, .078), (46, .3, .074, .074)): s.hang(th, s.z(z), l, w, .012, .03, 0, .016)
def chops(s):
    s.hull([30, 38, 48, 59, 70, 80, 89], [(30, .9), (38, 1.3), (48, 1.7), (59, 2.1), (70, 2.45), (89, 2.8)], [(30, .012), (48, .02), (70, .018), (80, .01)], [(30, .016), (38, .026), (59, .04), (70, .034), (80, .016)], [(30, .006), (38, .016), (59, .034), (70, .028), (80, .01)], 1.05)
    for th, z, l, w, sw, fl in ((42, .75, .056, .046, 0, .004), (55, .8, .075, .056, .004, .006), (69, .75, .066, .064, .002, 0)): s.hang(th, s.z(z), l, w, .016, .034 if th < 60 else .02, sw, fl)
def pointed(s):
    k = s.k; J = s.jaw_at(0); f = V((0, -1, 0)); dn = V((0, 0, -1)); c = []
    for x, o, h in ((-.046, 0, .3), (-.028, .75, .5), (0, 1, .56), (.028, .75, .5), (.046, 0, .3)):  # chin cap, rims buried
        x *= k; a = s.at(x, s.z(h), -.0025); b = s.at(x, s.z(.2), .018*k*o-.0025); j = s.at(x, J.z+(.02 if s.sex == 'M' else .012), .022*k*o-.0025); j.z = J.z-.016*k*o
        c.append([a, b, j, V((x*.6, J.y+.05*k, J.z+.006))])
    s.grid(c); tip = J + f*.002*k + dn*.112*k
    s.lock([V((0, J.y+.012*k, J.z+.02*k)), J + f*.008*k + dn*.012*k, J + f*.014*k + dn*.055*k, tip], [.066*k, .066*k, .044*k], [.016*k, .024*k, .018*k], 2)
    for q in (1, -1): s.lock([V((q*.02*k, J.y+.004*k, J.z+.02*k)), V((q*.023*k, J.y-.010*k, J.z-.012*k)), V((q*.013*k, J.y-.012*k, J.z-.062*k))], [.03*k, .032*k], [.012*k, .014*k], 5+q)
    s.moustache(.048, .014, .85)
def braided(s):
    k = s.k
    s.hull(FAN, TOP, [(0, .016), (43, .014), (72, .008)], [(0, .026), (29, .026), (57, .018), (72, .01)], [(0, .036), (14, .034), (29, .024), (57, .014), (72, .006)], .55)
    J = s.jaw_at(0); y = J.y - .008*k; z = J.z - .03*k; n = 5; h = .019*k; lean = lambda a: -.022*k*a/(n*h)
    s.lock([V((0, y, z+.03*k)), V((0, y+lean(.05*k), z-.05*k)), V((0, y+lean(n*h), z-n*h)), V((0, y+lean(n*h), z-n*h-.01*k))], [.02*k]*3, [.010*k]*3, 1)
    for i in range(n):
        sd = 1 if i % 2 else -1; q = (1.22-.06*i)*k
        s.lump(V((sd*.008*q, y+lean(i*h), z - i*h)), V((-sd*.017*q, 0, -.024*q)), V((.018*q*sd, 0, -.002*q)), V((0, -.02*q, 0)), 1 + (i*5) % 9)
    e = V((0, y+lean(n*h), z - n*h + .004*k)); s.lock([e + V((0, 0, .016*k)), e + V((0, 0, -.004*k)), e + V((0, 0, -.022*k)), e + V((0, -.004*k, -.04*k))], [.026*k, .018*k, .034*k], [.012*k, .010*k, .016*k], 3)
    s.moustache(.056, .03, .9)
def handlebar(s):
    k = s.k; m = (s.nose+s.mouth)/2+.002*k; c = .72*s.hw; P = lambda x, z, o: s.at(min(x, c), m + z*k, o*k) + V((max(0, x-c), 0, 0))
    up, q = (.002, 1) if s.sex == 'M' else (.004, .9)                      # the female lip sits closer to the nose: higher, slimmer lobes keep it visible
    p = [P(0, up+.002, .000), P(.024*k, up, .009), P(.052*k, up-.007, .014), P(.084*k, -.010, .019), P(.110*k, -.005, .021), P(.122*k, .008, .022), P(.115*k, .019, .022), P(.103*k, .017, .022), P(.103*k, .009, .022)]
    s.tube(p, [.0125*k*q, .0175*k*q, .0165*k*q, .0125*k, .009*k, .007*k, .0058*k, .005*k, .003*k], [.011*k, .018*k, .017*k, .013*k, .010*k, .008*k, .007*k, .005*k, .003*k])
def drooping(s):
    k = s.k; m = (s.nose+s.mouth)/2+.002*k; J = s.jaw_at(0).z; lip = s.mouth
    P = lambda x, z, o: s.at(x*k, z, o*k)
    e = P(.060, J+.016*k, .009); p = [P(0, m+.003*k, 0), P(.024, m, .008), P(.048, lip+.005*k, .009), P(.059, lip-.026*k, .009), e, V((.058*k, e.y-.002*k, J-.03*k)), V((.050*k, e.y+.006*k, J-.085*k))]
    s.tube(p, [.011*k, .014*k, .0145*k, .0135*k, .0125*k, .010*k, .002*k], [.010*k, .015*k, .014*k, .013*k, .013*k, .011*k, .002*k])
SHAPES = {'beard-full': full, 'beard-long': long, 'beard-bushy': bushy, 'beard-dutch': dutch, 'beard-mutton-chops': chops, 'beard-pointed': pointed, 'beard-braided': braided, 'moustache-handlebar': handlebar, 'moustache-drooping': drooping}
MIRROR = {'beard-mutton-chops', 'moustache-handlebar', 'moustache-drooping'}
def build(*names):
    for n in names or SHAPES:
        for sex in 'MF': s = Shape(sex); SHAPES[n](s); s.finish(n, n in MIRROR)
        print(n, W.export(n))
