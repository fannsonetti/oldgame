"""Age I fur set for cold places: after hide. Pelts worn hair-out, sewn from irregular sections (seams and whip
stitches in the texture, a few raised sinew stitches in the mesh), bound with sinew thongs, layered thick.
Fur is read from low-poly bulk, lumpy offsets and ragged tufted edges; there are no hair cards.
One function per piece, each relative to the body's own joints (bind pose) so both bodies (and the other four) fit.
Game slots (CharacterOutfit.Outfit): Jacket -> HideVest, Leggings -> Leggings (worn instead of the loincloth),
Boots -> HideBoots, Mitts (gauntlets + hide mittens) -> HandWraps, Cap -> Headband.
Build order (each lies over the one before): leggings, boots, jacket, mitts, cap.
Run in Blender:  import fur_tex; fur_tex.paint(); import fur_pieces as U; U.build_all()"""
import math, random
import bpy, bmesh
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import hide_lib as H
import hide_test as HT
from hide_pieces import _key, _torso_rows, _limb_rows, _foot_rows, _binding, breeches as _breeches

TILE = {'fur': (0, 0), 'fur2': (1, 0), 'leather': (0, 1), 'sinew': (1, 1)}
COL = 'Fur'
SLOT = {'Jacket': 'HideVest', 'Leggings': 'Leggings', 'Boots': 'HideBoots', 'Mitts': 'HandWraps', 'Cap': 'Headband'}
HT.ALLOW.update({'Jacket': ('Hips', 'Spine', 'Chest', 'Neck', 'Shoulder', 'UpperArm', 'UpperLeg'),
                 'Sleeve': ('Shoulder', 'UpperArm', 'LowerArm'),
                 'Leggings': ('Hips', 'Spine', 'UpperLeg', 'LowerLeg'),
                 'Boots': ('LowerLeg', 'Foot', 'Toes'),
                 'Mitts': ('LowerArm', 'LowerArmTwist', 'Hand', 'Thumb', 'Fingers'),
                 'Cap': ('Head', 'Neck')})
UP = Vector((0, 0, 1))


def _mat(): return H.material('Fur_MAT', 'fur_tex')


def _make(name, body, build): return H.make(name, body, build, COL, _mat())


def _uv(ob, tile, faces=None): H.uv(ob, TILE[tile], faces)


def _finish(ob, piece):
    ob['set'] = 'Fur'; ob['piece'] = piece; ob['slot'] = SLOT[piece]
    return ob


def cord(bm, pts, r=.004, sides=3): return H.cord(bm, pts, r, sides)


def tufts(bm, ring, centre, rnd, ln=(.02, .045), chance=.7, down=-UP, out=.008, closed=True, skip=()):
    """Ragged fur along an edge: a tapering tuft between each pair of edge vertices, hanging along `down` and
    a little out from `centre` (a point, or a function of the point), like the uneven edge of a cut pelt."""
    m = len(ring); vs = [v if isinstance(v, bmesh.types.BMVert) else bm.verts.new(Vector(v)) for v in ring]
    for i in range(m if closed else m - 1):
        if i in skip or rnd.random() > chance: continue
        a, b = vs[i], vs[(i + 1) % m]
        p = a.co.lerp(b.co, rnd.uniform(.35, .65)); c = centre(p) if callable(centre) else Vector(centre)
        o = p - c; o = (o - down * o.dot(down)).normalized()
        bm.faces.new((b, a, bm.verts.new(p + down * rnd.uniform(*ln) + o * out)))


def whip(bm, pts, out, w=.009, lift=.005, r=.0028):
    """Raised whip stitches along a seam: a sinew zigzag crossing the seam line pts, `out(p)` = outward normal."""
    pts = [Vector(p) for p in pts]; zz = []
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized(); s = t.cross(out(p)).normalized()
        zz.append(p + out(p) * lift + s * (w if i % 2 else -w))
    cord(bm, zz, r)


def pop(bm, body, off=.006):
    """Last pass: any vertex still inside the rest body goes to the nearest skin plus `off`."""
    for v in bm.verts:
        if H.inside(body, v.co):
            near, nrm, _, _ = H.bvh(body).find_nearest(v.co); v.co = near + nrm * off


def copy_weights(ob, src, body):
    """Weights of the nearest vertex of `src` (the garment this one lies on), so the two layers move together
    and the outer one cannot sink into the inner one. Armature modifier to the body's rig."""
    from mathutils.kdtree import KDTree
    kd = KDTree(len(src.data.vertices))
    for v in src.data.vertices: kd.insert(v.co, v.index)
    kd.balance()
    names = {g.index: g.name for g in src.vertex_groups}
    for g in list(ob.vertex_groups): ob.vertex_groups.remove(g)
    for v in ob.data.vertices:
        acc = {}
        for co, idx, dist in kd.find_n(v.co, 3):
            w = 1 / max(dist, 1e-4)
            for g in src.data.vertices[idx].groups: acc[names[g.group]] = acc.get(names[g.group], 0) + g.weight * w
        top = sorted(acc.items(), key=lambda kv: -kv[1])[:4]; tot = sum(x for _, x in top)
        for g, x in top:
            (ob.vertex_groups.get(g) or ob.vertex_groups.new(name=g)).add([v.index], x / tot, 'REPLACE')
    mod = ob.modifiers.get('Armature') or ob.modifiers.new('Armature', 'ARMATURE'); mod.object = body.parent


def exposed(body, garments, groups, reach=.09):
    """Body vertices (weighted > .5 to any bone whose name starts with one of `groups`) whose outward normal ray
    meets no garment within `reach`: skin left showing. Rest pose."""
    trees = [_tree(g) for g in garments]
    gi = {x.index: x.name for x in body.vertex_groups}
    out = []
    for v in body.data.vertices:
        if not any(x.weight > .5 and gi[x.group].startswith(groups) for x in v.groups): continue
        o = v.co + v.normal * .002
        if H.bvh(body).ray_cast(o, v.normal, reach)[0]: continue             # faces into the body itself: hidden
        if not any(t.ray_cast(o, v.normal, reach)[0] for t in trees): out.append(v.index)
    return out


def hand_faces_out(body, mitts, sides=('.L', '.R')):
    """Posed (current frame) hand faces whose outward normal ray from their centre meets no mitten: skin showing."""
    dg = bpy.context.evaluated_depsgraph_get(); dg.update()
    be = body.evaluated_get(dg); bm = bmesh.new(); bm.from_mesh(be.to_mesh()); be.to_mesh_clear(); bm.normal_update()
    me = mitts.evaluated_get(dg); b2 = bmesh.new(); b2.from_mesh(me.to_mesh()); t = BVHTree.FromBMesh(b2); me.to_mesh_clear(); b2.free()
    gi = {x.index: x.name for x in body.vertex_groups}
    hand = {v.index for v in body.data.vertices
            if sum(x.weight for x in v.groups if gi[x.group].startswith(('Hand', 'Fingers', 'Thumb'))) > .5}
    out = [f.index for f in bm.faces if all(v.index in hand for v in f.verts)
           and not t.ray_cast(f.calc_center_median() + f.normal * .002, f.normal, .1)[0]]
    bm.free(); return out


def cover_web(ob, body, gap=.01):
    """Rest-pose hand faces the mitten misses (thumb web between bag and stall): nearby mitten vertices move out
    along the face normal until they sit `gap` above it."""
    bm = bmesh.new(); bm.from_mesh(ob.data); t = BVHTree.FromBMesh(bm); bm.free()
    gi = {x.index: x.name for x in body.vertex_groups}
    hand = {v.index for v in body.data.vertices
            if sum(x.weight for x in v.groups if gi[x.group].startswith(('Hand', 'Fingers', 'Thumb'))) > .5}
    for f in body.data.polygons:
        if not set(f.vertices) <= hand or t.ray_cast(f.center + f.normal * .002, f.normal, .1)[0]: continue
        for v in ob.data.vertices:
            d = v.co - f.center
            if d.length < .03 and d.dot(f.normal) < gap: v.co += f.normal * (gap - d.dot(f.normal))
    ob.data.update()


def _resample(pts, n):
    """n points evenly along the polyline pts."""
    pts = [Vector(p) for p in pts]; arc = [0.]
    for a, b in zip(pts, pts[1:]): arc.append(arc[-1] + (b - a).length)
    out = []
    for i in range(n):
        s = arc[-1] * i / (n - 1); j = max(k for k in range(len(arc)) if arc[k] <= s + 1e-9); j = min(j, len(pts) - 2)
        out.append(pts[j].lerp(pts[j + 1], (s - arc[j]) / max(arc[j + 1] - arc[j], 1e-9)))
    return out


def _tree(ob):
    bm = bmesh.new(); bm.from_mesh(ob.data); t = BVHTree.FromBMesh(bm); bm.free(); return t


def _over(rows, cen, tree, gap):
    """Push each row point out along its ray from its row centre until it lies `gap` outside the garment `tree`."""
    for row, c in zip(rows, cen):
        for i, p in enumerate(row):
            d = (p - c); d = d.normalized()
            hit = tree.ray_cast(c, d, (p - c).length + .04)[0]       # only the layer just under this one, never a neighbour
            if hit and (hit - c).length + gap > (p - c).length: row[i] = c + d * ((hit - c).length + gap)
    return rows


# ------------------------------------------------------------------------------------------------------------ leggings
def leggings(body, seed=71):
    """Fur breeches (the hide cut: pelvis tube, sewn crotch, so no loincloth) carried to the knee, and separate fur
    shin tubes from just above the knee down into the boots, held up by a sinew garter under each knee."""
    rnd = random.Random(seed); s = _key(body)['h']
    br = _breeches(body, seed, mat=_mat(), col=COL, tiles=(TILE['fur'], TILE['fur'], TILE['sinew']), name='_FurLegTmp',
                   patch=False, legs_ts=((.2, .45, .7, .9), (.2, .45, .7, .92)))
    parts = [br]
    for side, sx in (('.L', 1), ('.R', -1)):
        k0 = H.J(body, 'LowerLeg' + side); an = H.J(body, 'Foot' + side); L = (an - k0).length
        ts = [-.07 / L * s, .12, .32, .55, .72]
        rows = _limb_rows(body, k0, an, ts, 8, [.024, .018, .017, .015, .014], jag=.015 * s, rnd=rnd, spiral=.01 * s,
                          phase=sx)
        rows = [[p + (p - (k0 + (an - k0) * t)).normalized() * rnd.uniform(0, .004) for p in r] for r, t in zip(rows, ts)]
        cen = [k0 + (an - k0) * t for t in ts]

        def shin(bm, rows=rows, cen=cen):
            vr = H.loft(bm, rows)
            tufts(bm, vr[0], lambda p, c=cen[0]: c, rnd, ln=(.012, .025), chance=.6)
            H.clear(bm, body); H.rim(bm, body, .006); pop(bm, body)
        sh = _make('tmp_shin' + side, body, shin); _uv(sh, 'fur'); parts.append(sh)

        def garter(bm, rows=rows, cen=cen, sx=sx):
            loop = _binding(bm, rows, cen, .6, 1.0, .15, r=.0045, lift=.005)
            p = loop[2 if sx > 0 else 6]; o = (p - cen[1]).normalized()
            cord(bm, [p, p + o * .006 + Vector((0, 0, -.035)) * s, p + o * .008 + Vector((0, -.004, -.06)) * s], .0035)
        g = _make('tmp_garter' + side, body, garter); _uv(g, 'sinew'); parts.append(g)
    ob = H.join(body.name + '_FurLeggings', parts)
    return _finish(ob, 'Leggings')


# --------------------------------------------------------------------------------------------------------------- boots
def _foot_rows_mesh(body, sx, fr, n, off, z=.05):
    """As hide_pieces._foot_rows, but heel and toe come from the foot mesh: the Toes bone runs on well past the
    toes (and outward), which made the boot long and pointed."""
    foot = [v.co for v in body.data.vertices if sx * v.co.x > .03 and v.co.z < .09]
    y0, y1 = min(c.y for c in foot), max(c.y for c in foot)
    fx = lambda ys: sum(c.x for c in ys) / len(ys)
    toe = Vector((fx([c for c in foot if c.y < y0 + .025]), y0 + .002, z))
    heel = Vector((fx([c for c in foot if c.y > y1 - .025]), y1 - .012, z))
    rows = []
    for f, o in zip(fr, off):
        c = heel.lerp(toe, f); u = (toe - heel).normalized(); side = u.cross(Vector((0, 0, 1)))
        pts = []
        for i in range(n):
            a = 2 * math.pi * i / n
            d = Vector((0, 0, 1)) * math.cos(a) - side * math.sin(a)       # i=0 up (instep), n/2 under the sole
            hit = H.bvh(body).ray_cast(c, d, .07)[0]
            o_ = o(i) if callable(o) else o
            pts.append(hit + d * o_ if hit else H.surf(body, c + d * .05, o_)[0])
        rows.append(pts)
    return rows, heel, toe


def boots(body, seed=73):
    """Fur-out bag boots: a pelt gathered round the foot over a doubled leather sole, an upper to mid-calf over the
    leggings with a pale turned-down fur cuff, bound at the ankle and round the cuff with sinew."""
    rnd = random.Random(seed); s = _key(body)['h']; parts = []
    leg = bpy.data.objects.get(body.name + '_FurLeggings'); tree = _tree(leg) if leg else None
    for side, sx in (('.L', 1), ('.R', -1)):
        n = 10; fr = [0, .2, .45, .7, .92]
        rows, heel, toe = _foot_rows_mesh(body, sx, fr, n, [lambda i: .02 + rnd.uniform(0, .006)] * 4 + [.016], z=.05)
        for r in rows:
            for p in r: p.z = max(p.z, .004)
        an = H.J(body, 'Foot' + side); k0 = H.J(body, 'LowerLeg' + side); L = (k0 - an).length

        # rounded toe box: past the last ring two smaller rings, lower and forward, then a short blunt end;
        # the heel is closed the same way, so neither end comes to a point
        fwd = (toe - heel).normalized(); back = -fwd
        def cap(ring, d, steps):
            cc = sum(ring, Vector()) / len(ring); cc.z = max(cc.z - .006, .02)
            out = []
            for sh, mv in steps:
                out.append([Vector((q.x, q.y, max(q.z, .004))) for q in (cc + (p - cc) * sh + d * mv for p in ring)])
            return out, cc + d * (steps[-1][1] + .006)
        toe_rows, toe_pt = cap(rows[-1], fwd, ((.88, .014), (.6, .024)))
        heel_rows, heel_pt = cap(rows[0], back, ((.8, .012), (.45, .02)))
        frows = list(reversed(heel_rows)) + rows + toe_rows

        def foot(bm, frows=frows, toe_pt=toe_pt, heel_pt=heel_pt):
            vr = H.loft(bm, frows)
            for ring, t in ((vr[0], heel_pt), (vr[-1], toe_pt)):
                t = bm.verts.new(t)
                for i in range(n): bm.faces.new((ring[i], ring[(i + 1) % n], t))
            H.clear(bm, body); pop(bm, body)
        fo = _make('tmp_bfoot' + side, body, foot); _uv(fo, 'fur'); parts.append(fo)

        # leather sole: the outline of the bag seen from below (2D hull), so it is exactly as round as the boot
        from mathutils.geometry import convex_hull_2d
        pts2 = [v.co.to_2d() for v in fo.data.vertices if v.co.z < .012] + \
               [v.co.to_2d() + (v.co.to_2d() - an.to_2d()).normalized() * .008 for v in body.data.vertices
                if v.co.z < .012 and sx * v.co.x > .02]                              # the bag's bottom edge and the foot's own
        out_ = [Vector((pts2[i].x, pts2[i].y, 0)) for i in convex_hull_2d(pts2)]
        c = sum(out_, Vector()) / len(out_)
        out_ = [p + (p - c).normalized() * .003 for p in out_]

        def sole(bm, out_=out_, c=c):
            m = len(out_); z0, z1 = -.008, .006
            lo = [bm.verts.new(p + Vector((0, 0, z0))) for p in out_]; hi = [bm.verts.new(p + Vector((0, 0, z1))) for p in out_]
            ct, cb = bm.verts.new(c + Vector((0, 0, z1))), bm.verts.new(c + Vector((0, 0, z0)))
            for i in range(m):
                j = (i + 1) % m
                bm.faces.new((hi[i], hi[j], ct)); bm.faces.new((lo[j], lo[i], cb)); bm.faces.new((lo[i], lo[j], hi[j], hi[i]))
        so = _make('tmp_bsole' + side, body, sole); _uv(so, 'leather'); parts.append(so)

        # upper: ankle to mid-calf over the leggings, then the cuff folds out and down
        ts = [.03, .15, .3, .44]          # starts above the ankle: lower, its rays would run along the top of the foot
        urows = _limb_rows(body, an, k0, ts, 10, [.032, .028, .026, .03], jag=0, rnd=rnd)
        ucen = [an + (k0 - an) * t for t in ts]
        if tree: urows = _over(urows, ucen, tree, .01)
        top, tc = urows[-1], ucen[-1]
        lip = [tc + (p - tc) * 1.0 + (p - tc).normalized() * .022 + (k0 - an).normalized() * .012 for p in top]
        fold = [tc + (p - tc).normalized() * ((p - tc).length + .028 + rnd.uniform(0, .006)) - (k0 - an).normalized() * rnd.uniform(.03, .075) * s
                for p in top]
        cen_f = (sum(fold, Vector()) / len(fold))

        def upper(bm, urows=urows, lip=lip, fold=fold, cen_f=cen_f):
            H.loft(bm, urows)
            vr = H.loft(bm, [urows[-1], lip, fold])
            tufts(bm, vr[-1], cen_f, rnd, ln=(.015, .04), chance=.6)
            H.clear(bm, body); pop(bm, body)
        up = _make('tmp_bupper' + side, body, upper); per = 10
        _uv(up, 'fur', range(0, 3 * per)); _uv(up, 'fur2', range(3 * per, len(up.data.polygons))); parts.append(up)

        def ties(bm, urows=urows, ucen=ucen, rows=rows, sx=sx):
            loop = _binding(bm, urows, ucen, .2, .7, .3, r=.0045, lift=.005)        # round the ankle, over the instep
            _binding(bm, urows, ucen, 2.4, 2.8, .05, r=.0045, lift=.005)              # under the cuff
            arch = rows[2]; c = sum(arch, Vector()) / n                                # under the sole and over the arch
            ring = [p + (p - c).normalized() * .006 for p in arch]
            for p in ring: p.z = max(p.z, -.011)
            cord(bm, ring + [ring[0]], .0045)
            e = loop[3 if sx > 0 else 7]; o = (e - ucen[0]).normalized()
            cord(bm, [e, e + o * .006 + Vector((0, -.004, -.03)) * s, e + o * .01 + Vector((0, -.008, -.05)) * s], .0035)
        tt = _make('tmp_bties' + side, body, ties); _uv(tt, 'sinew'); parts.append(tt)
    return _finish(H.join(body.name + '_FurBoots', parts), 'Boots')


# -------------------------------------------------------------------------------------------------------------- jacket
def _skin(ob, body, key):
    HT.skin(ob, body, key); _side_fix(ob); return ob


def _side_fix(ob):
    """HT.skin falls back to the unsided first allowed bone when nothing allowed is near; give it the vertex's side."""
    bones = ob.parent.data.bones
    for g in [g for g in ob.vertex_groups if g.name not in bones]:
        for v in ob.data.vertices:
            w = next((x.weight for x in v.groups if x.group == g.index), None)
            if w is None: continue
            sg = ob.vertex_groups.get(g.name + ('.L' if v.co.x > 0 else '.R')) or ob.vertex_groups.new(name=g.name + ('.L' if v.co.x > 0 else '.R'))
            sg.add([v.index], w, 'ADD')
        ob.vertex_groups.remove(g)


def jacket(body, seed=79):
    """Three layers, each pelt fur-out: a body pelt from the upper chest to the top of the thighs, lapped shut at
    the front right with three sinew ties and bone toggles and belted with a leather strap; sleeves to the elbow
    tied on under the mantle; and a pale shoulder mantle with a thick rolled collar and a ragged hem, one leg of
    the pelt hanging at the front left. Lies over the leggings."""
    rnd = random.Random(seed); k = _key(body); s = k['h']; tau = 2 * math.pi
    slit, gap = -.42, .04
    angs = sorted([a for a in (tau * i / 20 - math.pi for i in range(20)) if abs(a - slit) > gap + .1] + [slit - gap, slit + gap])
    m = len(angs); A = angs.index(slit - gap)
    chest = [v.co for v in body.data.vertices if abs(v.co.x) < .15 and k['arm'] - .1 < v.co.z < k['arm'] + .2]
    bust = min(chest, key=lambda c: c.y).z
    tops = [k['arm'] + .09 * s * abs(math.cos(a)) ** .5 - .02 * s * abs(math.sin(a)) + rnd.uniform(-.008, .004) * s for a in angs]
    tops = [max(t, bust + .06 * s * abs(math.cos(a))) for t, a in zip(tops, angs)]
    hem = [k['hip'] - .11 * s - .02 * s * math.cos(a) + rnd.uniform(-.02, .01) * s for a in angs]
    fr = [0, .25, .5, .7, .85, 1.0]; belt = 3
    zs = [[tops[i] + (hem[i] - tops[i]) * f for i in range(m)] for f in fr]
    offs = [[.024 + rnd.uniform(0, .008) for _ in angs] for _ in fr]      # fitted: armour may go over it later
    for i in range(m): offs[belt][i] = .024; offs[4][i] = .034 + rnd.uniform(0, .006); offs[5][i] = .04 + rnd.uniform(0, .01)
    leg = bpy.data.objects.get(body.name + '_FurLeggings')
    rows = _torso_rows(body, k, angs, zs, offs, hang=.04, under=_tree(leg) if leg else None, gap=.012)
    out = lambda p: Vector((p.x, p.y - k['cy'], 0)).normalized()
    rows = [[p + (out(p) * .008 if i == (A + 1) % m else Vector()) for i, p in enumerate(r)] for r in rows]   # lap lies over
    for j in (2, belt):                                     # the belt pulls it in: bulk puffs out above and below
        rows[j] = [p - out(p) * (.006 if j == belt else 0) for p in rows[j]]
    for j in (1, 4):
        rows[j] = [p + out(p) * rnd.uniform(.002, .008) for p in rows[j]]
    col = lambda a: min(range(m), key=lambda i: abs((angs[i] - a + math.pi) % tau - math.pi))
    parts = []

    def over_shoulder(pf, pb, off):
        """Over the shoulder from a front point to a back one, `off` out from the skin."""
        pf, pb = Vector(pf), Vector(pb); path = [pf]
        c0 = Vector(((pf.x + pb.x) / 2, k['cy'], k['arm'] + .02))
        af = math.atan2(pf.y - c0.y, pf.z - c0.z); ab = math.atan2(pb.y - c0.y, pb.z - c0.z)
        for t in (.15, .3, .45, .6, .75, .88):
            a = af + (ab - af) * t; d = Vector((0, math.sin(a), math.cos(a)))
            c = Vector((pf.x + (pb.x - pf.x) * t, c0.y, c0.z))
            hit = H.bvh(body).ray_cast(c, d, .35)[0] or c + d * .1
            path.append(H.surf(body, hit + d * off, off + rnd.uniform(0, .004))[0])
        return path + [pb]
    # yoke: the body pelt carries on over each shoulder from its front top edge to its back top edge (neck free),
    # and its outer edge drops onto the shoulder cap over the top of the sleeve
    yokes = []
    for sx in (1, -1):
        paths = [over_shoulder(rows[0][col(sx * math.radians(a))], rows[0][col(sx * math.radians(180 - a))], .022)
                 for a in (36, 54, 72)]
        cap_ = [p + Vector((sx * .055 * s, 0, -.02 * s)) for p in paths[-1][1:-1]]
        cap_ = [cap_[0] + (paths[-1][0] - paths[-1][1]) * .5] + cap_ + [cap_[-1] + (paths[-1][-1] - paths[-1][-2]) * .5]
        cap_ = [H.surf(body, p, .026)[0] for p in cap_]
        yokes.append(paths + [cap_])

    def build(bm):
        vr = H.loft(bm, rows, skip=(A,))
        for y in yokes: H.loft(bm, y, closed=False)
        tufts(bm, vr[-1], lambda p: Vector((0, k['cy'], p.z)), rnd, ln=(.025, .055), chance=.75, out=.012, skip=(A,))
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        H.clear(bm, body); H.rim(bm, body, .01); pop(bm, body)
    bd = _make('tmp_jbody', body, build); _uv(bd, 'fur'); copy_weights(bd, body, body); parts.append(bd)   # moves with the skin
    hg = bd.vertex_groups.get('Head')                                  # the collar stays on the neck, not the skull
    if hg:
        ng = bd.vertex_groups.get('Neck') or bd.vertex_groups.new(name='Neck')
        for v in bd.data.vertices:
            for g in v.groups:
                if g.group == hg.index: ng.add([v.index], g.weight, 'ADD')
        bd.vertex_groups.remove(hg)

    def strap(bm):
        bp = [Vector(p) + out(p) * .004 for p in rows[belt]]
        nm = [out(p) for p in bp]
        H.strip(bm, bp + [bp[0]], nm + [nm[0]], .04 * s, .006)
        kn = bp[col(.35)]
        for dx, ln in ((-.01, .12), (.012, .09)):            # tongue ends hanging from the knot
            e = [kn, kn + out(kn) * .008 + Vector((dx, 0, -ln * .5)) * s, kn + out(kn) * .01 + Vector((dx * 1.5, -.004, -ln)) * s]
            H.strip(bm, e, [out(kn)] * 3, .022 * s, .005)
    st = _make('tmp_jbelt', body, strap); _uv(st, 'leather'); parts.append(_skin(st, body, 'Jacket'))

    def ties(bm):
        for jf in (.35, 1.4, 2.25):                           # across the lap: sinew loop round a bone toggle
            j0 = int(jf); t = jf - j0
            pa = rows[j0][A].lerp(rows[j0 + 1][A], t); pb = rows[j0][(A + 1) % m].lerp(rows[j0 + 1][(A + 1) % m], t)
            mid = (pa + pb) / 2 + out(pa) * .014
            cord(bm, [pa + out(pa) * .003, mid, pb + out(pb) * .005], .0035)
            ax = (pb - pa).normalized()
            cord(bm, [mid - ax * .018 + UP * .004, mid + ax * .018 - UP * .004], .0055, 4)   # toggle
        seam = [Vector(rows[j][col(2.4)]).lerp(Vector(rows[j][col(2.4) + 1]), .4) for j in range(belt)]    # back-left pelt seam
        whip(bm, _resample(seam, 9), out)
        seam = [Vector(rows[j][col(-1.6)]) for j in range(belt + 1, len(rows))]
        whip(bm, _resample(seam, 6), out)
    tt = _make('tmp_jties', body, ties); _uv(tt, 'sinew'); parts.append(_skin(tt, body, 'Jacket'))

    # sleeves: shoulder to just below the elbow, tied at the cuff; the top edge hides under the mantle
    sleeves = []
    for side, sx in (('.L', 1), ('.R', -1)):
        a = H.J(body, 'UpperArm' + side); b = H.J(body, 'UpperArm' + side, tail=True); e = H.J(body, 'Hand' + side)
        ts = [.02, .3, .6, .88]; tl = [.14, .3]                  # upper arm, then over the elbow onto the forearm
        srows = _limb_rows(body, a, b, ts, 8, [.03, .026, .026, .026], rnd=rnd) + \
            _limb_rows(body, b, e, tl, 8, [.026, .03], jag=.01 * s, rnd=rnd, spiral=.008 * s, phase=sx)
        cen = [a + (b - a) * t for t in ts] + [b + (e - b) * t for t in tl]
        srows = [[p + (p - c).normalized() * rnd.uniform(0, .005) for p in r] for r, c in zip(srows, cen)]

        def sleeve(bm, srows=srows, cen=cen, a=a, b=b):
            vr = H.loft(bm, srows)
            tufts(bm, vr[-1], lambda p: cen[-1], rnd, ln=(.015, .03), chance=.7, down=(e - b).normalized(), out=.006)
            H.clear(bm, body); H.rim(bm, body, .008); pop(bm, body)
        sl = _make('tmp_sleeve' + side, body, sleeve); _uv(sl, 'fur'); sleeves.append(sl)

        def sties(bm, srows=srows, cen=cen, sx=sx):
            loop = _binding(bm, srows, cen, 4.3, 4.7, .15, r=.004, lift=.005)      # cuff tie on the forearm
            p = loop[4]; o = (p - cen[5]).normalized(); cord(bm, [p, p + o * .006 + Vector((0, .004, -.035)) * s], .0035)
            _binding(bm, srows, cen, 1.6, 2.0, .1, r=.004, lift=.005)              # above the elbow
            under = [Vector(r[4]) for r in srows[:4]]                # seam along the underside
            whip(bm, _resample(under, 7), lambda q, cc=cen[1]: (q - cc).normalized())
        st_ = _make('tmp_sties' + side, body, sties); _uv(st_, 'sinew'); sleeves.append(st_)
    parts += [_skin(o, body, 'Sleeve') for o in sleeves]

    # mantle: rays from the base of the neck, collar up round the neck, hem over the shoulders and upper arms
    c = Vector((0, k['cy'], k['neck'] - .03 * s))
    near = [v.co for v in body.data.vertices if v.co.z < k['neck'] + .03 * s and v.co.z > k['arm'] - .25 * s]
    trees = [_tree(o) for o in parts]
    n = 22
    def fit(az, el, off):
        d = Vector((math.sin(az) * math.cos(el), -math.cos(az) * math.cos(el), math.sin(el)))
        w = math.cos(math.pi / n * 1.3)
        hit = H.bvh(body).ray_cast(c, d, .5)[0]
        r = max([(hit - c).length if hit else .06] + [(q - c).dot(d) for q in near if (q - c).length > 1e-4 and (q - c).normalized().dot(d) > w])
        for t in trees:
            hit = t.ray_cast(c, d, 1.0)[0]
            if hit: r = max(r, (hit - c).length - off + .012)
        return c + d * (min(r, .42 * s) + off)
    hem_el = [-math.radians(60 - 36 * abs(math.sin(2 * math.pi * i / n)) ** 1.5 + rnd.uniform(-3, 3)) for i in range(n)]   # low front/back, high over the arms
    # collar: two rings hugging the neck (horizontal rays from the neck axis), then the cape falls from the base of the neck
    neck = [v.co for v in body.data.vertices if k['neck'] - .02 * s < v.co.z < k['neck'] + .08 * s and abs(v.co.x) < .12]
    def ring_pt(az, z, off):
        d = Vector((math.sin(az), -math.cos(az), 0)); o = Vector((0, H.J(body, 'Neck').y, z))
        hit = H.bvh(body).ray_cast(o, d, .3)[0]; r = (hit - o).length if hit else .06
        r = max([r] + [(q - o).dot(d) for q in neck if abs(q.z - z) < .025 and (q - o).to_2d().length > 1e-4
                        and (q - o).to_2d().normalized().dot(d.to_2d()) > math.cos(math.pi / n * 1.4)])
        for t in trees:                                   # over the yoke's neck edge
            for dz in (-.012, 0, .012):
                hit = t.ray_cast(o + Vector((0, 0, dz)), d, .3)[0]
                if hit: r = max(r, (hit - o - Vector((0, 0, dz))).length - off + .01)
        return o + d * (r + off)
    mrows = [[ring_pt(2 * math.pi * i / n, k['neck'] + (.05 + .025 * max(0., -math.cos(2 * math.pi * i / n))) * s,
                      .014 + rnd.uniform(0, .003)) for i in range(n)],                 # higher at the nape
             [ring_pt(2 * math.pi * i / n, k['neck'] + .015 * s, .024 + rnd.uniform(0, .004)) for i in range(n)]]
    for f, off in ((0, .03), (.35, .028), (.7, .03), (1.0, .034)):
        mrows.append([fit(2 * math.pi * i / n, math.radians(2) + (hem_el[i] - math.radians(2)) * f, off + rnd.uniform(0, .004))
                      for i in range(n)])
    # soften the shoulders: radii from the neck base only ever grow, toward the mean of their neighbours (no peaks
    # left from single shoulder vertices, no dents), so the pelt drapes rather than shrink-wraps
    for j in range(2, len(mrows)):
        rr = [(p - c).length for p in mrows[j]]; dd = [(p - c).normalized() for p in mrows[j]]
        for _ in range(4):
            rr = [max(rr[i], (rr[i - 1] + 2 * rr[i] + rr[(i + 1) % n]) / 4 + .003) for i in range(n)]
        mrows[j] = [c + d * r for d, r in zip(dd, rr)]

    def mantle(bm):
        vr = H.loft(bm, mrows)
        tufts(bm, vr[-1], c, rnd, ln=(.03, .06), chance=.85, out=.01)
        tufts(bm, vr[0], c, rnd, ln=(.006, .012), chance=.4, down=UP, out=.003)
        a_, b_ = vr[-1][1], vr[-1][2]                        # a foreleg of the pelt hanging at the front left
        mid = (a_.co + b_.co) / 2; o = (mid - Vector((0, c.y, mid.z))).normalized()
        tip = mid + Vector((0, 0, -.2 * s)) + o * .02
        bm.faces.new((b_, a_, bm.verts.new(tip + (a_.co - b_.co) * .25), bm.verts.new(tip - (a_.co - b_.co) * .05)))
        H.clear(bm, body); H.rim(bm, body, .012); pop(bm, body)
    mt = _make('tmp_mantle', body, mantle); _uv(mt, 'fur2')

    def mties(bm):
        p0 = Vector(mrows[2][0]) + (Vector(mrows[2][0]) - c).normalized() * .006      # throat tie under the collar
        cord(bm, [Vector(mrows[2][n - 1]).lerp(p0, .5), p0 + Vector((0, -.006, 0)), Vector(mrows[2][1]).lerp(p0, .5)], .0045)
        cord(bm, [p0, p0 + Vector((.004, -.01, -.05)) * s, p0 + Vector((.008, -.012, -.09)) * s], .0035)
        cord(bm, [p0, p0 + Vector((-.006, -.01, -.04)) * s], .0035)
        seam = [Vector(r[n // 2 + 2]) for r in mrows[2:]]          # mantle seam down the back right
        whip(bm, _resample(seam, 6), lambda q: (q - c).normalized())
    mtt = _make('tmp_mties', body, mties); _uv(mtt, 'sinew')
    cps = []
    for o in parts:                                               # copies: the mantle moves with what it lies on
        cp = o.copy(); cp.data = o.data.copy(); bpy.data.collections[COL].objects.link(cp); cps.append(cp)
    under = H.join('tmp_under', cps)
    for o in (mt, mtt): copy_weights(o, under, body)
    bpy.data.objects.remove(under)
    parts += [mt, mtt]
    return _finish(H.join(body.name + '_FurJacket', parts), 'Jacket')


# ---------------------------------------------------------------------------------------------------------------- mitts
def skin_thumbs(ob, body):
    """The thumb stall follows the thumb: nearest-face weights gave it to the palm, so a curled thumb came out of
    it. Every mitten vertex whose nearest body vertex is mostly thumb takes that vertex's weights."""
    from mathutils.kdtree import KDTree
    hand = [v for v in body.data.vertices if any(body.vertex_groups[g.group].name.startswith(('Hand', 'Fingers', 'Thumb'))
                                                 and g.weight > .3 for g in v.groups)]
    kd = KDTree(len(hand))
    for i, v in enumerate(hand): kd.insert(v.co, i)
    kd.balance()
    for v in ob.data.vertices:
        co, i, d = kd.find(v.co)
        src = {body.vertex_groups[g.group].name: g.weight for g in hand[i].groups}
        if d > .04 or not any(k.startswith('Thumb') and w >= .5 for k, w in src.items()): continue
        for g in list(v.groups): ob.vertex_groups[g.group].remove([v.index])
        for k, w in src.items():
            (ob.vertex_groups.get(k) or ob.vertex_groups.new(name=k)).add([v.index], w, 'REPLACE')


def _hull(rows, cen, u, pts, off, slab):
    """Push each row point out along its ray until it clears every point of `pts` in its sector of the row's
    slab (+-`slab` along u) by `off`: covers whatever sticks out, however far (curled fingertips)."""
    for row, c in zip(rows, cen):
        m = len(row)
        for i, p in enumerate(row):
            d = (p - c); d = (d - u * d.dot(u)).normalized()
            far = [(q - c).dot(d) for q in pts if abs((q - c).dot(u)) < slab and (q - c).dot(d) > 0
                   and ((q - c) - u * (q - c).dot(u)).normalized().dot(d) > math.cos(math.pi / m * 1.2)]
            if far and max(far) + off > (p - c).dot(d): row[i] = p + d * (max(far) + off - (p - c).dot(d))
    return rows


def _bag(bm, rows, cen, ax, tip=.016, shrink=.45):
    """Loft rows and close the far end with a rounded cap: one ring pulled in toward the axis, then a point."""
    vr = H.loft(bm, rows)
    last = rows[-1]; c = cen[-1]
    ring = [bm.verts.new(c + (p - c) * shrink + ax * tip * .6) for p in last]
    m = len(last)
    for i in range(m): bm.faces.new((vr[-1][i], vr[-1][(i + 1) % m], ring[(i + 1) % m], ring[i]))
    t = bm.verts.new(c + ax * tip)
    for i in range(m): bm.faces.new((ring[i], ring[(i + 1) % m], t))
    return vr


def mitts(body, seed=83):
    """Hide mittens on fur gauntlets: a fur tube from below the elbow (its pale cuff turned over the sleeve end)
    to the wrist, then a leather bag over palm and fingers with a rounded end and a separate thumb stall, sewn
    with whip stitches down the outer side and bound round the wrist with sinew."""
    rnd = random.Random(seed); s = _key(body)['h']; parts = []
    jk = bpy.data.objects.get(body.name + '_FurJacket'); tree = _tree(jk) if jk else None
    g = {x.name: x.index for x in body.vertex_groups}
    def wt(v, name): return next((x.weight for x in v.groups if x.group == g.get(name)), 0)
    for side, sx in (('.L', 1), ('.R', -1)):
        a = H.J(body, 'LowerArm' + side); w = H.J(body, 'Hand' + side); ft = H.J(body, 'Fingers' + side, tail=True)
        th0 = H.J(body, 'Thumb' + side); th1 = H.J(body, 'Thumb' + side, tail=True)
        tax = (th1 - th0); tl = tax.length; tax = tax / tl
        root = lambda q: (q - th0).dot(tax) < .3 * tl                  # the thumb's root belongs to the palm bag
        hand = [v.co for v in body.data.vertices if (wt(v, 'Thumb' + side) < .3 or root(v.co))
                and (v.co - w).length < (ft - w).length + .03 and (v.co - w).dot(ft - w) > -.02]
        thumb = [v.co for v in body.data.vertices if wt(v, 'Thumb' + side) >= .3]
        th_ids = {v.index for v in body.data.vertices if wt(v, 'Thumb' + side) >= .3}
        hand += [body.data.polygons[f].center.copy() for f in range(len(body.data.polygons))       # thumb web
                 if 0 < len(th_ids & set(body.data.polygons[f].vertices)) < len(body.data.polygons[f].vertices)
                 and (body.data.polygons[f].center - w).length < (ft - w).length + .03]
        # gauntlet: cuff over the sleeve's end, down to the wrist
        ts = [.24, .36, .6, .86, 1.0]
        grows = _limb_rows(body, a, w, ts, 8, [.03, .024, .02, .017, .014], front=(0, 0, 1), rnd=rnd)
        gcen = [a + (w - a) * t for t in ts]
        if tree: grows[:2] = _over(grows[:2], gcen[:2], tree, .008)
        grows[0] = [p - (w - a).normalized() * .01 + (p - gcen[0]).normalized() * .006 for p in grows[0]]   # flared cuff
        # mitten bag over palm and fingers, then the thumb stall
        hts = [.12, .35, .6, .82, 1.0]
        hrows = _limb_rows(body, w, ft, hts, 8, [.013, .014, .015, .017, .019], front=(0, 0, 1), rnd=rnd, skin=hand)
        hcen = [w + (ft - w) * t for t in hts]
        # thumb stall: a round tube round the thumb's own vertices (its bone axis lies outside the low-poly thumb,
        # so no rays from it); centre and radius per ring from the vertices near that ring
        tts = [-.3, .05, .35, .65, .92]; tcen, trows = [], []
        ref = (tax.orthogonal()).normalized(); ref2 = tax.cross(ref)
        for t in tts:
            near = [q for q in thumb if abs((q - th0).dot(tax) - t * tl) < tl * .3] or thumb
            cc = sum(near, Vector()) / len(near); cc = cc - tax * ((cc - th0).dot(tax) - t * tl)
            r = max(.013, max(((q - cc) - tax * (q - cc).dot(tax)).length for q in near) + .011)
            tcen.append(cc); trows.append([cc + (ref * math.cos(2 * math.pi * i / 6) + ref2 * math.sin(2 * math.pi * i / 6)) * r for i in range(6)])
        _hull(hrows, hcen, (ft - w).normalized(), hand, .013, (ft - w).length * .14)
        hrows = [[c + (p - c).normalized() * max((p - c).length, .6 * max((q - c).length for q in r)) for p in r]
                 for r, c in zip(hrows, hcen)]                                                                      # fuller bag

        def gauntlet(bm, grows=grows, gcen=gcen, a=a, w=w):
            vr = H.loft(bm, grows)
            tufts(bm, vr[0], lambda p: gcen[0], rnd, ln=(.01, .02), chance=.6, down=(a - w).normalized(), out=.006)
            H.clear(bm, body); H.rim(bm, body, .005); pop(bm, body, .004)
        gt = _make('tmp_gaunt' + side, body, gauntlet)
        _uv(gt, 'fur2', range(0, 8)); _uv(gt, 'fur', range(8, len(gt.data.polygons))); parts.append(gt)

        def mitten(bm, hrows=hrows, hcen=hcen, trows=trows, tcen=tcen, w=w, ft=ft, th0=th0, th1=th1):
            _bag(bm, [grows[-1]] + hrows, [gcen[-1]] + hcen, (ft - w).normalized(), tip=.026, shrink=.72)
            _bag(bm, trows, tcen, (th1 - th0).normalized(), tip=.008, shrink=.6)
            base = [bm.verts.new(p) for p in trows[0]]; cb = bm.verts.new(tcen[0] - tax * .004)   # closed base
            for i in range(6): bm.faces.new((base[(i + 1) % 6], base[i], cb))
            H.clear(bm, body); pop(bm, body, .004)
        mt = _make('tmp_mitten' + side, body, mitten); _uv(mt, 'leather'); parts.append(mt)

        def ties(bm, grows=grows, gcen=gcen, hrows=hrows, hcen=hcen, trows=trows, tcen=tcen):
            loop = _binding(bm, grows, gcen, 3.2, 3.8, .2, r=.0035, lift=.004)        # wrist binding
            p = loop[4]; cord(bm, [p, p + (p - gcen[3]).normalized() * .006 + Vector((0, .004, -.035)) * s], .003)
            whip(bm, _resample([Vector(r[2]) for r in hrows], 7), lambda q, cc=hcen[2]: (q - cc).normalized(), w=.005, lift=.003)
            whip(bm, _resample([Vector(r[3]) for r in trows[1:]], 4), lambda q, cc=tcen[1]: (q - cc).normalized(), w=.004, lift=.003)
        tt = _make('tmp_mties' + side, body, ties); _uv(tt, 'sinew'); parts.append(tt)
    return _finish(H.join(body.name + '_FurMitts', parts), 'Mitts')


# ------------------------------------------------------------------------------------------------------------------ cap
def cap(body, seed=89):
    """A thick fur cap sewn from four gores, a pale rolled fur brim, and leather-lined fur flaps down over the ears
    to the jaw, with sinew tie ends left loose. Fur over the crown, so it reads bulky in silhouette."""
    rnd = random.Random(seed); s = _key(body)['h']
    hz = H.J(body, 'Head').z; crown = max(v.co.z for v in body.data.vertices)
    c = Vector((0, H.J(body, 'Head').y, (hz + crown) / 2))
    head = [v.co for v in body.data.vertices if v.co.z > hz - .02]
    n = 16

    def fit(az, el, off, w=math.pi / 16 * 1.2):
        d = Vector((math.sin(az) * math.cos(el), -math.cos(az) * math.cos(el), math.sin(el)))
        h = H.bvh(body).ray_cast(c, d, .4)[0]; r0 = (h - c).length if h else .11
        near = [(q - c).dot(d) for q in head if (q - c).length > 1e-4 and (q - c).normalized().dot(d) > math.cos(w)]
        return c + d * (max([r0] + [x for x in near if x < r0 + .03]) + off)
    brim = lambda az: math.radians(20 * math.cos(az) + 8 * (1 - abs(math.cos(az))) - 34 * max(0., -math.cos(az)) ** 1.5)   # low over the nape
    top = math.radians(78); fr = [0, .3, .6, .85, 1.0]
    rows = []
    for f in fr:
        rows.append([fit(2 * math.pi * i / n, top + (brim(2 * math.pi * i / n) - top) * f, .022 + rnd.uniform(0, .008))
                     for i in range(n)])
    apex = fit(0, math.radians(90), .028)
    # rolled brim: out and down from the last row
    roll = [[fit(2 * math.pi * i / n, brim(2 * math.pi * i / n) - math.radians(e), o + rnd.uniform(0, .005)) for i in range(n)]
            for e, o in ((-9, .03), (-3, .04), (4, .04), (10, .03), (13, .014))]

    def build(bm):
        vr = H.loft(bm, rows)
        t = bm.verts.new(apex)
        for i in range(n): bm.faces.new((vr[0][(i + 1) % n], vr[0][i], t))
        H.clear(bm, body); pop(bm, body)
    cp = _make('tmp_cap', body, build); _uv(cp, 'fur')

    def rollb(bm):
        vr = H.loft(bm, roll)
        tufts(bm, vr[3], c, rnd, ln=(.01, .02), chance=.5, out=.006)
        H.clear(bm, body); pop(bm, body)
    rb = _make('tmp_roll', body, rollb); _uv(rb, 'fur2')

    def flaps(bm):
        for az0 in (math.pi / 2, -math.pi / 2):                     # over each ear, down to the jaw
            cols = [az0 + math.radians(d) for d in (-26, -8, 10, 26)]
            fl = [[fit(az, brim(az) - math.radians(e), .03 + (.006 if 0 < j < 3 else 0)) for j, az in enumerate(cols)]
                  for e in (10, 30, 52, 70)]
            fl[-1] = [p + Vector((0, 0, -rnd.uniform(0, .012))) for p in fl[-1]]
            vr = H.loft(bm, fl, closed=False)
            tufts(bm, vr[-1], c, rnd, ln=(.01, .02), chance=.6, closed=False, out=.004)
        H.clear(bm, body); H.rim(bm, body, .008); pop(bm, body)
    fp = _make('tmp_flaps', body, flaps); _uv(fp, 'fur')

    def ties(bm):
        seams = []
        for az in (math.radians(8), math.radians(98), math.radians(188), math.radians(278)):   # four gore seams
            sm = [fit(az, math.radians(e), .03) for e in (84, 70, 55, 40, 26)]
            whip(bm, _resample(sm, 7), lambda q: (q - c).normalized(), w=.006, lift=.002)
        for az in (math.pi / 2, -math.pi / 2):                    # loose tie ends from the bottom of each flap
            p = fit(az + math.radians(-14), brim(az) - math.radians(70), .036); o = (p - c); o.z = 0; o.normalize()
            cord(bm, [p, p + o * .01 + Vector((0, -.006, -.03)) * s, p + o * .016 + Vector((0, -.01, -.065)) * s], .0035)
        pop(bm, body, .006)
    tt = _make('tmp_capties', body, ties); _uv(tt, 'sinew')
    return _finish(H.join(body.name + '_FurCap', [cp, rb, fp, tt]), 'Cap')


# ---------------------------------------------------------------------------------------------------------------- build
def build_all(bodies=('Male_Body_Avg', 'Female_Body_Avg')):
    """Builds and skins every piece on each body, in layering order. The jacket skins its own parts."""
    out = []
    for name in bodies:
        body = bpy.data.objects[name]
        for fn in (leggings, boots, jacket, mitts, cap):
            ob = fn(body)
            if ob['piece'] != 'Jacket': _skin(ob, body, ob['piece'])
            if ob['piece'] == 'Mitts': skin_thumbs(ob, body); cover_web(ob, body)
            out.append(ob)
    return out


# ---------------------------------------------------------------------------------------------------------- checks
def _tile_of(me, p):
    uv = me.uv_layers.active.data; u = sum(uv[l].uv.x for l in p.loop_indices) / p.loop_total
    v = sum(uv[l].uv.y for l in p.loop_indices) / p.loop_total
    return min(TILE, key=lambda k: abs(TILE[k][0] * .5 + .25 - u) + abs((1 - TILE[k][1] * .5 - .25) - v))


def poke_report(body, frames, pairs, reach=.1, tol=.004):
    """Layer order in posed frames. pairs: (label, outer, inner) with each side (object name suffix, tiles or None).
    From every posed skin vertex a ray goes out along its normal; where it meets the inner layer more than `tol`
    beyond the outer one, the inner layer pokes through. Returns {frame: {label: (rays, worst metres)}}."""
    dg = bpy.context.evaluated_depsgraph_get(); out = {}
    for fr in frames:
        bpy.context.scene.frame_set(fr); dg.update()
        be = body.evaluated_get(dg); bme = bmesh.new(); bme.from_mesh(be.to_mesh()); be.to_mesh_clear(); bme.normal_update()
        trees = {}
        def tree(spec):
            if spec not in trees:
                name, tiles = spec; ob = bpy.data.objects[body.name + name].evaluated_get(dg); me = ob.to_mesh()
                bm = bmesh.new(); bm.from_mesh(me)
                if tiles:
                    keep = {p.index for p in me.polygons if _tile_of(me, p) in tiles}
                    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.index not in keep], context='FACES')
                trees[spec] = BVHTree.FromBMesh(bm); bm.free(); ob.to_mesh_clear()
            return trees[spec]
        row = {}
        for label, outer, inner in pairs:
            to, ti = tree(outer), tree(inner); n = 0; worst = 0
            for v in bme.verts:
                o = v.co + v.normal * .002
                ho = to.ray_cast(o, v.normal, reach)
                if ho[0] is None: continue
                hi = ti.ray_cast(ho[0] + v.normal * tol, v.normal, .025)
                if hi[0] is not None:
                    n += 1; worst = max(worst, (hi[0] - ho[0]).length)
            row[label] = (n, round(worst, 3))
        bme.free(); out[fr] = row
    return out


PAIRS = [('mantle/jacket', ('_FurJacket', ('fur2',)), ('_FurJacket', ('fur',))),
         ('jacket/leggings', ('_FurJacket', ('fur',)), ('_FurLeggings', None)),
         ('boots/leggings', ('_FurBoots', None), ('_FurLeggings', None)),
         ('mitts/sleeve', ('_FurMitts', ('fur2', 'fur')), ('_FurJacket', ('fur',)))]
