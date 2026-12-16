"""Elbow deformation fix for the PS1 player bodies (all six share the arm topology).

Cause: each elbow had a single 6-vertex ring weighted 50/50 UpperArm/LowerArm, with the nearest rings rigid
(100% one bone) 20+ cm away. Linear blend skinning collapses a lone 50/50 ring toward the bone midpoint when
the elbow bends, and the long rigid triangles on either side fold into a sharp V on the inner elbow.
Fix: one supporting ring on each side of the joint, with a weight gradient across the three rings.
New vertices are appended, so existing indices (hand/fist topology) are unchanged.

Usage in Blender: exec(open(path).read()); add_elbow_loops(mesh_obj)"""
import bmesh

UPPER_T, FORE_T = 0.72, 0.40     # new ring position: fraction from the shoulder-side ring / from the joint ring
UPPER_W, FORE_W = 0.18, 0.82     # LowerArm weight on the new upper / forearm ring (joint ring stays 0.5)


def _rings(bm, dl, gs, gu, gl):
    """Index sets of the upper (shoulder-side), joint and forearm rings."""
    bm.verts.ensure_lookup_table()
    W = lambda v, g: v[dl].get(g, 0.0)
    joint = {v.index for v in bm.verts if 0.45 <= W(v, gl) <= 0.55 and W(v, gu) + W(v, gl) > 0.99}
    upper = {v.index for v in bm.verts if 0.75 <= W(v, gu) <= 0.85 and W(v, gs) > 0.1 and W(v, gl) == 0}
    near = {e.other_vert(bm.verts[i]).index for i in joint for e in bm.verts[i].link_edges}
    fore = {i for i in near if set(bm.verts[i][dl].keys()) == {gl}}
    assert len(joint) == len(upper) == 6, (len(upper), len(joint))
    return upper, joint, fore


def _cut(bm, dl, a, b, t, weights):
    """Insert a ring between index rings a and b at fraction t from a, weighted {group: w}."""
    bm.verts.ensure_lookup_table()
    faces = [f for f in bm.faces if all(v.index in a or v.index in b for v in f.verts)
             and any(v.index in a for v in f.verts)]
    # ponytail: this join ignores UV seams (it smeared the male left elbow, see scripts/fix_bicep_uv.py). Before
    # reusing on knees, check UV spans on the new faces and re-map any that cross a seam.
    bmesh.ops.join_triangles(bm, faces=faces,angle_face_threshold=3.15, angle_shape_threshold=3.15)
    bm.verts.index_update()
    edges = [e for e in bm.edges if {e.verts[0].index in a, e.verts[1].index in a} == {True, False}
             and (e.verts[0].index in b or e.verts[1].index in b)]
    assert len(edges) == len(a), len(edges)
    targets = []
    for e in edges:
        va, vb = (e.verts[0], e.verts[1]) if e.verts[0].index in a else (e.verts[1], e.verts[0])
        targets.append(((va.co + vb.co) / 2, va.co.lerp(vb.co, t)))
    n = len(bm.verts)
    res = bmesh.ops.subdivide_edges(bm, edges=edges, cuts=1, use_grid_fill=True)
    bm.verts.ensure_lookup_table()
    assert len(bm.verts) - n == len(targets), len(bm.verts) - n
    for i in range(n, len(bm.verts)):
        v = bm.verts[i]
        v.co = min(targets, key=lambda m: (m[0] - v.co).length)[1].copy()
        d = v[dl]
        d.clear()
        for g, w in weights.items():
            d[g] = w
    quads = [f for f in res['geom'] if isinstance(f, bmesh.types.BMFace) and len(f.verts) > 3]
    bmesh.ops.triangulate(bm, faces=quads, quad_method='BEAUTY')
    bm.verts.index_update()


def add_elbow_loops(ob):
    names = {g.name: g.index for g in ob.vertex_groups}
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    dl = bm.verts.layers.deform.verify()
    n0 = len(bm.verts)
    for s in ('L', 'R'):
        gs, gu, gl = names[f'Shoulder.{s}'], names[f'UpperArm.{s}'], names[f'LowerArm.{s}']
        upper, joint, fore = _rings(bm, dl, gs, gu, gl)
        assert len(fore) == 6, len(fore)
        _cut(bm, dl, joint, fore, FORE_T, {gu: 1 - FORE_W, gl: FORE_W})
        upper, joint, _ = _rings(bm, dl, gs, gu, gl)
        _cut(bm, dl, upper, joint, UPPER_T, {gu: 1 - UPPER_W, gl: UPPER_W})
    bm.to_mesh(ob.data)
    ob.data.update()
    bm.free()
    return len(ob.data.vertices) - n0


TWIST = 'LowerArmTwist.'


def add_forearm_twist(rig, ob):
    """Forearm pronation belongs to the wrist end of the forearm, not the elbow. Adds LowerArmTwist.<s> (child of
    LowerArm, sibling of Hand, so existing bone paths stay valid; same orientation as LowerArm, head at mid-forearm)
    and moves the forearm and wrist rings onto it: mid ring LowerArm/Twist 0.5/0.5, wrist ring Twist/Hand as the
    old LowerArm/Hand split. Clips that never key the twist bone deform exactly as before."""
    import bpy
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT'); eb = rig.data.edit_bones
    for s in 'LR':
        la = eb['LowerArm.' + s]; b = eb.get(TWIST + s) or eb.new(TWIST + s)
        b.head = (la.head + la.tail) / 2; b.tail = la.tail.copy(); b.roll = la.roll
        b.parent = la; b.use_connect = False; b.use_deform = True
    bpy.ops.object.mode_set(mode='OBJECT')
    for s in 'LR':
        gl = ob.vertex_groups['LowerArm.' + s]; gh = ob.vertex_groups['Hand.' + s]
        gt = ob.vertex_groups.get(TWIST + s) or ob.vertex_groups.new(name=TWIST + s)
        mid = wrist = 0
        for v in ob.data.vertices:
            w = {g.group: g.weight for g in v.groups}
            lw = w.get(gl.index, 0)
            if lw > 0.99:
                # forearm ring nearer the wrist than the elbow gets half the twist
                c = rig.matrix_world.inverted() @ ob.matrix_world @ v.co
                bl = rig.data.bones['LowerArm.' + s]
                t = (c - bl.head_local).dot((bl.tail_local - bl.head_local).normalized()) / bl.length
                if t > 0.3:
                    gl.add([v.index], 0.5, 'REPLACE'); gt.add([v.index], 0.5, 'REPLACE'); mid += 1
            elif lw > 0.01 and gh.index in w:
                gl.remove([v.index]); gt.add([v.index], lw, 'REPLACE'); wrist += 1
        assert mid == 6 and wrist == 6, (s, mid, wrist)
