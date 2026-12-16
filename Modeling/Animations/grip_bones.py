"""Fingers.L/R and Thumb.L/R grip bones for the mitten body rigs (children of Hand.L/R).

Curl: rotate Fingers.X or Thumb.X about its local X axis by a negative angle (about -85 deg fingers,
-50 deg thumb closes a fist). Hand.X stays the palm.

All six bodies share one hand topology: per hand 19 consecutive vertices (wrist ring, knuckle ring,
fingertip ring, tip) and 8 consecutive thumb vertices (base pair first, tip pair last). The bone lengths
do not follow the mesh on every body, so vertices are classified by that topology and the bones are
placed from the mesh itself.
"""
import bpy
from mathutils import Vector

GROUPS = ('Hand', 'Fingers', 'Thumb')


def _hand_verts(body, s):
    gids = {body.vertex_groups[g + '.' + s].index for g in GROUPS if g + '.' + s in body.vertex_groups}
    ids = sorted(v.index for v in body.data.vertices if any(x.group in gids and x.weight > 0 for x in v.groups))
    if len(ids) != 27: raise RuntimeError(f'{body.name} {s}: {len(ids)} hand vertices, expected 27')
    a, t = ids[:19], ids[19:]
    if a != list(range(a[0], a[0] + 19)) or t != list(range(t[0], t[0] + 8)):
        raise RuntimeError(f'{body.name} {s}: hand vertices are not the expected two blocks')
    return a, t


def add(rig, body):
    vs = body.data.vertices; out = {}; plan = {}
    for s in 'LR':
        a, t = _hand_verts(body, s)
        c = lambda ids: sum((vs[i].co for i in ids), Vector()) / len(ids)
        plan[s] = dict(a=a, t=t, bones=[('Fingers.' + s, c(a[6:12]), vs[a[18]].co.copy()),
                                         ('Thumb.' + s, c(t[0:2]), c(t[6:8]))])
    view = bpy.context.view_layer; prev = view.objects.active
    view.objects.active = rig; bpy.ops.object.mode_set(mode='EDIT'); eb = rig.data.edit_bones
    inv = rig.matrix_world.inverted()
    for s, p in plan.items():
        hand = eb['Hand.' + s]
        for n, h, tl in p['bones']:
            b = eb.get(n) or eb.new(n); b.head = inv @ (body.matrix_world @ h); b.tail = inv @ (body.matrix_world @ tl)
            b.align_roll(hand.z_axis); b.parent = hand; b.use_connect = False; b.use_deform = True
    bpy.ops.object.mode_set(mode='OBJECT'); view.objects.active = prev
    for s, p in plan.items():
        g = {k: body.vertex_groups.get(k + '.' + s) or body.vertex_groups.new(name=k + '.' + s) for k in GROUPS}
        a, t = p['a'], p['t']
        for k in ('Fingers', 'Thumb'): g[k].remove(a[6:] + t)
        g['Hand'].remove(a[6:] + t)  # the wrist ring a[:6] keeps its palm/forearm blend
        g['Fingers'].add(a[6:12], .35, 'REPLACE'); g['Hand'].add(a[6:12], .65, 'REPLACE')   # knuckle ring
        g['Fingers'].add(a[12:19], 1., 'REPLACE')                                            # fingertips
        g['Thumb'].add(t[0:2], .5, 'REPLACE'); g['Hand'].add(t[0:2], .5, 'REPLACE')          # thumb base
        g['Thumb'].add(t[2:8], 1., 'REPLACE')
        out[s] = (a[0], t[0])
    return out
