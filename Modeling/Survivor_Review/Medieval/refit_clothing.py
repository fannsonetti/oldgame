"""Refits the modelled clothing sets from the old Avg bodies to the survivors. Run inside the integration scene through the
Blender MCP: exec(open(path).read()). Needs the helpers left in bpy.app.driver_namespace by the rigging steps.
1. The garment is carried by its own weights from the old rest skeleton to the new one.
2. The old skin, carried the same way, is laid onto the new skin; the garment follows that (smoothed) displacement.
3. Garments are pushed clear of the skin (head pieces: of the hair as well), then take the new skin's weights.
Lean / Stocky / Broad are morphs of the Avg survivor with the same vertices, so they follow its skin directly."""
import bpy, numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ns = bpy.app.driver_namespace; sc = bpy.data.scenes['Survivor integration']
co, names, limit, weights_from, skin, Wt = (ns[k] for k in ('co', 'names', 'limit', 'weights_from', 'skin', 'Wt'))
CL = 'D:/Vibecoded/OldGame/Modeling/Clothing/'
SETS = {CL + 'Clothing_PS1_AllBodies.blend': ('Fiber', 'Hide', 'Wood', 'Fur'), CL + 'HeavyAssault_PS1.blend': ('HA',)}
HAIRLESS = ('HideCap', 'FurCap', 'HAHelmet')   # worn with the hair hidden, so fitted to the scalp and beard only
HEAD = ('FiberHeadband', 'HideCap', 'WoodHelmet', 'FurCap', 'HAHelmet')


def verts(o): a = np.empty(len(o.data.vertices) * 3, np.float32); o.data.vertices.foreach_get('co', a); return a.reshape(-1, 3).astype(float)
def world(o, v): m = np.array(o.matrix_world); return v @ m[:3, :3].T + m[:3, 3]
def tris(o): o.data.calc_loop_triangles(); return np.array([t.vertices[:] for t in o.data.loop_triangles])
def bvh(v, t): return BVHTree.FromPolygons([Vector(x) for x in v.tolist()], t.tolist())
def group_weights(o):
    W = np.zeros((len(o.data.vertices), len(names))); g = {x.index: names.index(x.name) for x in o.vertex_groups if x.name in names}
    for v in o.data.vertices:
        for x in v.groups:
            if x.group in g: W[v.index, g[x.group]] += x.weight
    return W / np.maximum(W.sum(1, keepdims=True), 1e-9)


def carry_matrices(old, new):
    out = []
    for n in names:
        if n not in old.data.bones: out.append(None); continue
        a, b = old.data.bones[n], new.data.bones[n]
        A = np.array(old.matrix_world @ a.matrix_local); B = np.array(b.matrix_local); k = b.length / a.length
        if n in ('Hips', 'Head', 'Neck', 'Chest', 'Spine') or n.startswith(('Foot', 'Toes', 'Hand', 'Thumb')): k = 1
        out.append(B @ np.diag([1, k, 1, 1]) @ np.linalg.inv(A))
    return out
RIGID = ('HAGauntlets', 'WoodBracers')   # forearm plates are carried whole as well
EXT = ('Hand', 'Fingers', 'Thumb', 'Foot', 'Toes')
def box_fit(T, old, new, ov, oW, nv, nW):
    # Boots and gloves go over as whole pieces: the box around the old palm, fingers, thumb or foot onto the new one.
    for s in 'LR':
        for keys, frame in ((('Hand', 'Fingers', 'FingerTip'), 'Hand'), (('Thumb',), 'Thumb'), (('Foot', 'Toes'), None), (('LowerArm', 'LowerArmTwist'), 'LowerArm')):
            idx = [i for i, x in enumerate(names) if x.startswith(keys) and x.endswith(s)]
            A = np.array(old.matrix_world @ old.data.bones[frame + '.' + s].matrix_local) if frame else np.eye(4)
            B = np.array(new.data.bones[frame + '.' + s].matrix_local) if frame else np.eye(4)
            loc = lambda v, M: (np.c_[v, np.ones(len(v))] @ np.linalg.inv(M).T)[:, :3]
            a, b = loc(ov[oW[:, idx].sum(1) > .5], A), loc(nv[nW[:, idx].sum(1) > .5], B)
            la, ha, lb, hb = a.min(0), a.max(0), b.min(0), b.max(0); k = np.clip((hb - lb) / (ha - la), .75, 2) * (1.16 if frame == 'LowerArm' or not frame else 1.1)
            if not frame: k[2] = min(k[2], 1.15)
            if frame == 'LowerArm': k[1] = new.data.bones['LowerArm.' + s].length / old.data.bones['LowerArm.' + s].length
            M = np.eye(4); M[:3, :3] = np.diag(k); M[:3, 3] = (lb + hb) / 2 - k * (la + ha) / 2
            if not frame: M[2, 3] = lb[2] - k[2] * la[2]
            if frame == 'LowerArm': M[1, 3] = 0
            for i in idx:
                if T[i] is not None: T[i] = B @ M @ np.linalg.inv(A)
def move(v, W, T):
    h = np.c_[v, np.ones(len(v))]; r = np.zeros_like(v)
    for i, t in enumerate(T):
        if t is not None and W[:, i].any(): r += W[:, i:i + 1] * (h @ t.T)[:, :3]
    return r


# Hands and feet count as mittens: the hull of the fingers, the thumb and the foot, so no garment is pulled between digits.
def hull_tris(pts):
    import bmesh
    bm = bmesh.new(); [bm.verts.new(x) for x in pts.tolist()]; r = bmesh.ops.convex_hull(bm, input=bm.verts[:])
    bmesh.ops.delete(bm, geom=[x for x in bm.verts if not x.link_faces], context='VERTS'); bmesh.ops.triangulate(bm, faces=bm.faces[:]); bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:]); bm.verts.index_update()
    v = np.array([x.co[:] for x in bm.verts]); t = np.array([[x.index for x in f.verts] for f in bm.faces]); bm.free(); return v, t
def mitten(v, t, W):
    V, Tn, F = [v], [t], [parts(W)[t].sum(1).argmax(1)]; n = len(v)
    for s in 'LR':
        for keys, p in ((('Fingers', 'FingerTip'), 3), (('Thumb',), 3), (('Foot', 'Toes'), 5)):
            m = W[:, [i for i, x in enumerate(names) if x.startswith(keys) and x.endswith(s)]].sum(1) > .5
            hv, ht = hull_tris(v[m]); V.append(hv); Tn.append(ht + n); F.append(np.full(len(ht), p + (s == 'R'))); n += len(hv)
    return np.vstack(V), np.vstack(Tn), np.concatenate(F)


part = np.array([1 if n in ('Head', 'Neck') else 2 if n in ('Hips', 'Spine', 'Chest') or 'Shoulder' in n else (3 if 'Arm' in n or 'Hand' in n or 'Finger' in n or 'Thumb' in n else 5) + (n[-1] == 'R') for n in names])
def parts(W): return np.stack([W[:, part == p].sum(1) for p in range(7)], 1)


def islands(adj):
    isl = -np.ones(len(adj), int); c = 0
    for s in range(len(adj)):
        if isl[s] >= 0: continue
        q = [s]; isl[s] = c
        while q:
            for y in adj[q.pop()]:
                if isl[y] < 0: isl[y] = c; q.append(y)
        c += 1
    return isl, c
def layers(v0, v, faces, adj, gap, oldskin, nb, whole):
    # Plates over padding, ties over both: what lay under a piece before lies under it again.
    isl, c = islands(adj); fi = isl[faces[:, 0]]
    if c < 2: return v
    out = lambda tree, vs: np.array([tree.find_nearest(Vector(p.tolist()))[1][:] for p in vs])
    N0 = out(oldskin, v0); order = sorted(range(c), key=lambda k: np.median(gap[isl == k]))
    def through(tree, p, n, L=.04):   # how far the piece in tree lies below p
        h = tree.ray_cast(Vector((p + n * .0005).tolist()), Vector((-n).tolist()), L); return h
    for a, k in enumerate(order[1:], 1):
        mine = np.where(isl == k)[0]; inner = np.isin(isl, order[:a]); lo, hi = v[mine].min(0) - .03, v[mine].max(0) + .03
        iv = np.where(inner & ((v > lo) & (v < hi)).all(1))[0]; f_in = faces[np.isin(fi, order[:a])]; f_me = faces[fi == k]
        if not len(iv) or not len(f_me): continue
        o_in, o_me = bvh(v0, f_in), bvh(v0, f_me)
        rest = {i: through(o_in, v0[i], -N0[i])[3] for i in mine}          # covered by an inner piece already? then it stays under
        under = [i for i in iv if through(o_me, v0[i], N0[i])[0] is None]  # inner corners that did not stand through this piece
        for _ in range(10):
            N = out(nb, v); t_in = bvh(v, f_in); moved = 0
            for i in mine:
                if rest[i] is not None or whole[i]: continue
                h = t_in.ray_cast(Vector(v[i].tolist()), Vector(N[i].tolist()), .04)
                if h[0] is not None: v[i] += N[i] * (h[3] + .003); moved += 1
            t_me = bvh(v, f_me); push = {}
            for i in under:
                h = through(t_me, v[i], N[i])
                if h[0] is None: continue
                for q in f_me[h[2]]:
                    if q not in push or push[q][1] < h[3]: push[q] = (N[i], h[3])
            for q, (n, dist) in push.items():
                if not whole[q]: v[q] += n * (dist + .003) * .8
            if not moved and not push: break
    return v


def refit(g):
    sex = {'M': 'Male', 'F': 'Female'}[g]; avg = sex + '_Body_Avg'
    body = bpy.data.objects[avg + '_New']; rig = bpy.data.objects[avg + '_NewRig']
    nv, nt, fp = mitten(co(body).astype(float), tris(body), Wt); nb = bvh(nv, nt)
    hv, ht = [], []; base = 0
    for o in [body] + [bpy.data.objects[avg + s] for s in ('_Hair', '_Beard') if avg + s in bpy.data.objects]:
        v = co(o).astype(float); hv.append(v); ht.append(tris(o) + base); base += len(v)
    hairy = bvh(np.vstack(hv), np.vstack(ht)); keep = [0] + ([2] if len(hv) > 2 else [])
    base = np.cumsum([0] + [len(x) for x in hv]); bald = bvh(np.vstack(hv), np.vstack([ht[k] for k in keep]))
    made = []
    for path, sets in SETS.items():
        with bpy.data.libraries.load(path, link=False) as (a, b):
            b.objects = [n for n in a.objects if n in (avg, avg + '_Rig') or n.startswith(tuple(avg + '_' + s for s in sets))]
        got = {o.name.split('.0')[0]: o for o in b.objects}; scx = bpy.data.scenes.get('Refit source') or bpy.data.scenes.new('Refit source')
        for o in list(scx.objects):
            if o.name.startswith(avg) and path == next(iter(SETS)): bpy.data.objects.remove(o)
        for o in b.objects: scx.collection.objects.link(o)
        scx.view_layers[0].update()
        ob, orig = got[avg], got[avg + '_Rig']; T = carry_matrices(orig, rig)
        # old skin samples: corners, edge middles and centres of every triangle
        ov = world(ob, verts(ob)); ot = tris(ob); oW = group_weights(ob)
        mixes = [(1, 0, 0), (0, 1, 0), (0, 0, 1), (.5, .5, 0), (0, .5, .5), (.5, 0, .5), (1 / 3,) * 3]
        sv = np.vstack([sum(m[k] * ov[ot[:, k]] for k in range(3)) for m in mixes]); sW = np.vstack([sum(m[k] * oW[ot[:, k]] for k in range(3)) for m in mixes])
        nrm = np.cross(ov[ot[:, 1]] - ov[ot[:, 0]], ov[ot[:, 2]] - ov[ot[:, 0]]); nrm /= np.maximum(np.linalg.norm(nrm, axis=1, keepdims=True), 1e-12); sn = np.vstack([nrm] * len(mixes))
        carried = move(sv, sW, T); tip = move(sv + sn * .01, sW, T); sn2 = tip - carried; sn2 /= np.maximum(np.linalg.norm(sn2, axis=1, keepdims=True), 1e-12)
        sp = parts(sW).argmax(1); at = carried.copy()
        byp = {p: bvh(nv, nt[(fp == p) | ((fp == 2) if p != 1 else False) | ((fp > 2) if p == 2 else False)]) for p in range(1, 7)}
        for rnd in range(3):
            D = np.zeros_like(at); ok = np.zeros(len(at))
            for i, p in enumerate(at):
                q, n, t, d = byp[sp[i]].find_nearest(Vector(p.tolist()))
                if q is None or d > .12: continue
                D[i] = np.array(q) - p; ok[i] = max(.02, float(np.dot(n, sn2[i])))
            S = .045 if rnd == 0 else .028
            sm = np.zeros_like(D)
            for i in range(0, len(at), 800):
                r2 = ((at[i:i + 800, None] - at[None]) ** 2).sum(-1); w = np.exp(-r2 / (2 * S * S)) * ok[None] * ((sp[i:i + 800, None] == sp[None]) + .15); sm[i:i + 800] = (w @ D) / np.maximum(w.sum(1, keepdims=True), 1e-9)
            at = at + sm
        T3 = list(T); box_fit(T3, orig, rig, ov, oW, co(body).astype(float), Wt); T2 = [T[i] if 'LowerArm' in n else T3[i] for i, n in enumerate(names)]
        shift = at - carried; oldskin = bvh(ov, ot)
        for name, o in got.items():
            if name in (avg, avg + '_Rig') or o.type != 'MESH': continue
            piece = name[len(avg) + 1:]; v0 = world(o, verts(o)); W0 = group_weights(o); v = move(v0, W0, T3 if piece in RIGID else T2); ext = W0[:, [i for i, x in enumerate(names) if x.startswith(EXT)]].sum(1)
            gap = np.array([(lambda r: r[3] if np.dot(np.array(p) - np.array(r[0]), r[1]) >= 0 else -r[3])(oldskin.find_nearest(Vector(p.tolist()))) for p in v0])
            gp = parts(W0)
            d = np.zeros_like(v)
            for i in range(len(v)):
                w = np.exp(-((carried - v[i]) ** 2).sum(1) / (2 * .022 ** 2)) * (gp[i][sp] + .02)
                if w.sum() < 1e-6: w = np.zeros(len(carried)); w[((carried - v[i]) ** 2).sum(1).argmin()] = 1
                d[i] = w @ shift / w.sum()
            ext = np.ones(len(v)) if piece in RIGID else ext; whole = ext > .5; v = v + d * (1 - ext[:, None])
            faces = tris(o); adj = [set() for _ in v]
            for e in o.data.edges: a_, b_ = e.vertices; adj[a_].add(b_); adj[b_].add(a_)
            want = np.clip(gap, .005, .014 if piece in HEAD else .026)
            if piece in HEAD:
                solid = bald if piece in HAIRLESS else hairy
                c = np.array(rig.data.bones['Head'].head_local) + [0, -.01, .09]
                for _ in range(3):
                    lift = np.zeros(len(v))
                    for i, p in enumerate(v):
                        r = p - c; L = np.linalg.norm(r); u = r / L; h = solid.ray_cast(Vector((c + u * .35).tolist()), Vector((-u).tolist()), .35)
                        if h[0] is not None: lift[i] = max(0, (.35 - h[3]) + want[i] - L)
                    # a lifted patch takes its neighbours along, so the rim stays a clean curve
                    for _2 in range(2): lift = np.array([max(lift[i], .75 * np.mean([lift[k] for k in adj[i]]) if adj[i] else 0) for i in range(len(v))])
                    r = v - c; v = v + r / np.linalg.norm(r, axis=1, keepdims=True) * lift[:, None]
                    if lift.max() < .0015: break
            else:
                def clear(v):
                    for i, p in enumerate(v):
                        if whole[i]: continue
                        q, n, t, dist = nb.find_nearest(Vector(p.tolist())); s = float((Vector(p.tolist()) - q).dot(n))
                        if s < want[i] and dist < .06: v[i] = np.array(q) + np.array(n) * want[i] if s <= 0 else p + np.array(n) * (want[i] - s)
                    return v
                v = clear(v)
                vn = np.zeros_like(nv); fn = np.cross(nv[nt[:, 1]] - nv[nt[:, 0]], nv[nt[:, 2]] - nv[nt[:, 0]])
                for k in range(3): np.add.at(vn, nt[:, k], fn)
                vn /= np.maximum(np.linalg.norm(vn, axis=1, keepdims=True), 1e-12)
                lo, hi = v.min(0) - .02, v.max(0) + .02; near = np.where(((nv > lo) & (nv < hi)).all(1))[0]
                for _ in range(8):   # skin vertices that stand through a cloth face lift that face
                    gb = bvh(v, faces); push = {}; n_ = 0
                    for i in near:
                        h = gb.ray_cast(Vector((nv[i] + vn[i] * .002).tolist()), Vector((-vn[i]).tolist()), .03)
                        if h[0] is None: continue
                        n_ += 1
                        for k in faces[h[2]]:
                            if k not in push or push[k][1] < h[3]: push[k] = (vn[i], h[3])
                    for k, (n, dist) in push.items():
                        if whole[k]: continue
                        v[k] += n * (dist + .002) * .7
                    if not n_: break
                v = layers(v0, v, faces, adj, gap, oldskin, nb, whole)
            made.append((piece, o, v, W0, faces, adj))
        ns['refit_source'] = scx
    return made


def lift_off(v, faces, nv, nt):   # raise every cloth face a skin vertex stands through
    vn = np.zeros_like(nv); fn = np.cross(nv[nt[:, 1]] - nv[nt[:, 0]], nv[nt[:, 2]] - nv[nt[:, 0]])
    for k in range(3): np.add.at(vn, nt[:, k], fn)
    vn /= np.maximum(np.linalg.norm(vn, axis=1, keepdims=True), 1e-12); v = v.copy()
    near = np.where(((nv > v.min(0) - .02) & (nv < v.max(0) + .02)).all(1))[0]
    for _ in range(8):
        gb = bvh(v, faces); push = {}
        for i in near:
            h = gb.ray_cast(Vector((nv[i] + vn[i] * .002).tolist()), Vector((-vn[i]).tolist()), .03)
            if h[0] is None: continue
            for k in faces[h[2]]:
                if k not in push or push[k][1] < h[3]: push[k] = (vn[i], h[3])
        if not push: break
        for k, (n, dist) in push.items(): v[k] += n * (dist + .003)
    return v


def finish(g, made):
    sex = {'M': 'Male', 'F': 'Female'}[g]; avg = sex + '_Body_Avg'; A0 = co(bpy.data.objects[avg + '_New']).astype(float)
    for o in [o for o in sc.objects if o.name.startswith('fit_' + sex)]: bpy.data.objects.remove(o)
    report = []
    for shape in ('Avg', 'Lean', 'Stocky' if g == 'M' else 'Broad'):
        bodyn = sex + '_Body_' + shape; body = bpy.data.objects[bodyn + '_New']; rig = bpy.data.objects[bodyn + '_NewRig']; B0 = co(body).astype(float)
        for piece, src, v, W0, faces, adj in made:
            nm = bodyn + '_' + piece
            o = src.copy(); o.data = src.data.copy(); o.name = 'fit_' + nm; o['piece'] = piece; o['gen'] = 1; o.parent = None; o.modifiers.clear(); o.matrix_world.identity()
            p = v
            if shape != 'Avg':   # follow this shape's skin: same vertices, so a plain weighted displacement
                D = B0 - A0; p = v.copy()
                for i in range(len(v)):
                    r2 = ((A0 - v[i]) ** 2).sum(1); w = np.exp(-r2 / (2 * .025 ** 2)) + 1e-9 * np.exp(-r2 / .02); p[i] += w @ D / w.sum()
            if shape != 'Avg' and piece not in HEAD:   # a nudge only, and never on hands or feet: a big push turns low-poly corners into spikes
                up = lift_off(p, faces, B0, tris(body)) - p; far = np.linalg.norm(up, axis=1, keepdims=True)
                calm = W0[:, [i for i, x in enumerate(names) if x.startswith(('Hand', 'Finger', 'Thumb', 'Foot', 'Toes'))]].sum(1, keepdims=True) < .3
                p = p + up * calm * np.minimum(1, .014 / np.maximum(far, 1e-9))
            if o.data.shape_keys: o.shape_key_clear()
            o.data.vertices.foreach_set('co', p.astype(np.float32).ravel()); o.data.update(); sc.collection.objects.link(o)
            # rigid parts (plates, helmets, ties) keep their own weights; cloth takes the skin's
            isl, c = islands(adj)
            W = weights_from(o, body)
            for k in range(c):
                m = isl == k
                if np.abs(W0[m] - W0[m][0]).max() < .02 and len(names) and m.sum() > 2: W[m] = W0[m]
            if piece in HEAD: W[:] = 0; W[:, names.index('Head')] = 1
            skin(o, limit(W), rig); o.hide_set(False)
            if shape == 'Avg': report.append((piece, len(v), c))
    return report


# Footwear was modelled for far bigger feet: bring it to the survivor's foot plus this much room (side, toe, heel, sole). Run once after finish().
SNUG = {'HideFootwraps': (.022, .03, .022, -.004), 'FurBoots': (.028, .03, .025, -.004), 'FiberSandals': (.018, .018, .014, -.004), 'HABoots': (.02, .028, .024, -.005)}
def snug_feet():
    for body in (o for o in sc.objects if o.name.endswith('_New') and '_Body_' in o.name and o.type == 'MESH'):
        a = verts(body); W = group_weights(body); foot = {s: [names.index('Foot.' + s), names.index('Toes.' + s)] for s in 'LR'}
        centre = {s: np.median(a[W[:, foot[s]].sum(1) > .5], 0) for s in 'LR'}
        for piece, (side, toe, heel, sole) in SNUG.items():
            o = sc.objects['fit_' + body.name[:-3] + piece]
            if o.get('snug', 0) < 1:
                q = verts(o); r = q.copy(); G = group_weights(o)
                for s in 'LR':
                    skn = a[W[:, foot[s]].sum(1) > .5]; w = G[:, foot[s]].sum(1); box = q[w > .5]
                    lo, hi = np.percentile(box, 1, 0), np.percentile(box, 99, 0); lo[2] = box[:, 2].min()   # straps and fluff may stick out
                    tl, th = skn.min(0) - [side, toe, 0], skn.max(0) + [side, heel, 0]; tl[2], th[2] = sole, hi[2]
                    x = np.clip(w, 0, 1)[:, None]; x = x * x * (3 - 2 * x); m = w > 0; r[m] = (q * (1 - x) + (tl + (q - lo) * (th - tl) / (hi - lo)) * x)[m]
                o.data.vertices.foreach_set('co', r.astype(np.float32).ravel()); o['snug'] = 1
            if o['snug'] < 2 and piece != 'FiberSandals':   # grow the whole shoe a little so most toes are inside; the game hides the foot skin under closed boots
                G = group_weights(o); f = tris(o); p = verts(o); near = W[:, foot['L'] + foot['R']].sum(1) > .5
                for _ in range(3):
                    gb = bvh(p, f); out = {'L': 0, 'R': 0}
                    for i in np.where(near)[0]:
                        s = 'L' if a[i, 0] > 0 else 'R'; c = centre[s]; d = a[i] - c; far = np.linalg.norm(d)
                        h = gb.ray_cast(Vector((c + d * 1.5).tolist()), Vector((-d / far).tolist()), far * 1.5)
                        if h[0] is None or far * 1.5 - h[3] < far + .002: out[s] += 1
                    if max(out.values()) <= 2: break
                    for s in 'LR':
                        if out[s] <= 2: continue
                        x = np.clip(G[:, foot[s]].sum(1), 0, 1)[:, None]; q = centre[s] + (p - centre[s]) * [1.03, 1.02, 1.03]; q[:, 2] = np.where(p[:, 2] < .012, p[:, 2], q[:, 2]); p = p * (1 - x) + q * x
                o.data.vertices.foreach_set('co', p.astype(np.float32).ravel()); o['snug'] = 2
            o.data.update()


# The game draws one side of a face. Cloth whose only layer faces the skin would vanish there: turn those faces outward.
def face_outward():
    for body in (o for o in sc.objects if o.name.endswith('_New') and '_Body_' in o.name and o.type == 'MESH'):
        nb = bvh(verts(body), tris(body)); turned = {}
        for o in (o for o in sc.objects if o.name.startswith('fit_' + body.name[:-3]) and o.get('piece')):
            v = verts(o); polys = [p.vertices[:] for p in o.data.polygons]; own = BVHTree.FromPolygons([Vector(x) for x in v.tolist()], polys); flip = []
            for p in o.data.polygons:
                q, n, t, d = nb.find_nearest(p.center); away = p.center - q
                if d < .002 or p.normal.dot(away) > -.3 * d: continue
                h = own.ray_cast(p.center - p.normal * .0008, -p.normal, .05)
                if h[0] is None or h[1].dot(p.normal) > -.2: flip.append(p.index)
            for i in flip: o.data.polygons[i].flip()
            if flip: o.data.update(); turned[o['piece']] = len(flip)
        print(body.name, turned)
