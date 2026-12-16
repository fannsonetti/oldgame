"""Palisade wall and palisade gate: the defensive fence. Eight sharpened logs driven into the ground across the fence span
(end logs at x = +-1.43, shared with the neighbouring section like the fence posts), two rails lashed across the inside.
exec() camp_lib.py, then building_lib.py, then this, in one namespace. Components follow PrimalBuildingCatalog.cs
('palisade', 'palisade_gate'). Camp set: camp_tex, 'Camp' collection.
"""
PAL_PITCH = 2.86 / 7                    # eight log centres from -1.43 to +1.43
PAL_XS = [-1.43 + PAL_PITCH * i for i in range(8)]
PAL_SINK = .35                          # driven this deep
# (butt radius, shoulder height where the point starts, tip height): varied, but kept within a 0.2 m band
PAL_WALL = [(.175, 2.42, 2.78), (.165, 2.30, 2.62), (.170, 2.38, 2.71), (.160, 2.27, 2.58),
            (.172, 2.40, 2.74), (.163, 2.31, 2.63), (.168, 2.36, 2.68), (.175, 2.44, 2.80)]
PAL_LEAF = [(.148, 2.14, 2.42), (.142, 2.08, 2.34), (.150, 2.16, 2.45), (.144, 2.10, 2.37), (.149, 2.15, 2.43), (.141, 2.07, 2.33)]
PAL_RAILS, PAL_RZ, PAL_RR = (.6, 1.85), .24, .055


def stake(o, x, r, shoulder, tip, bottom, seed):
    """One upright log: bark from its buried butt to the shoulder, then an adze-cut point of bare wood."""
    pole(o, (x, bottom, 0), (x, shoulder, 0), r, r * .9, sides=7, seed=seed)
    pole(o, (x, shoulder, 0), (x + .01, tip, .01), r * .9, .015, sides=7, tile=POLE, caps=None, seed=seed + 50)


def rail_ties(o, xs, ys, z, rr, stakes):
    """Each rail lashed to every log it crosses: a wrap round the rail either side of the log and one diagonal turn
    (a lighter tie() so a run of palisade stays inside the PS1 triangle budget)."""
    for y in ys:
        for x, r in zip(xs, stakes):
            for s in (-1, 1): ring(o, (x + s * r * .55, y, z), (1, 0, 0), rr * 1.15, width=.04, sides=5)
            ring(o, (x, y, z - rr * .5), (.7, .7, 0), rr * 1.25, width=.035, sides=5)


def palisade():
    P = piece('palisade', 'Camp', camp=True)
    stake(P(0), PAL_XS[0], *PAL_WALL[0], -PAL_SINK, 201)
    stake(P(1), PAL_XS[7], *PAL_WALL[7], -PAL_SINK, 208)
    for i in range(1, 7): stake(P(i + 1), PAL_XS[i], *PAL_WALL[i], -PAL_SINK, 201 + i)
    for k, y in enumerate(PAL_RAILS): pole(P(8 + k), (-1.43, y, PAL_RZ), (1.43, y + .02 * (2 * k - 1), PAL_RZ), PAL_RR, PAL_RR * .92, sides=5, seed=220 + k)
    rail_ties(P(10), PAL_XS, PAL_RAILS, PAL_RZ, PAL_RR, [w[0] for w in PAL_WALL])


def palisade_gate():
    P = piece('palisade_gate', 'Camp', camp=True)
    # gate posts stand proud of the wall
    stake(P(0), PAL_XS[0], .185, 2.60, 2.98, -PAL_SINK, 231)
    stake(P(1), PAL_XS[7], .185, 2.62, 3.00, -PAL_SINK, 238)
    o = P(2)
    for i in range(1, 7): stake(o, PAL_XS[i], *PAL_LEAF[i - 1], .06, 240 + i)
    # two ledgers and a brace running up from the hinge side, on the inside face
    o = P(3); x0, x1, ys, z = PAL_XS[1] - .1, PAL_XS[6] + .1, (.45, 1.75), .2
    for y in ys: pole(o, (x0, y, z), (x1, y, z), .05, sides=5, seed=int(y * 10) + 250)
    pole(o, (x0 + .12, ys[0] + .05, z), (x1 - .12, ys[1] - .05, z), .045, sides=5, seed=253)
    o = P(4)
    rail_ties(o, PAL_XS[1:7], ys, z, .05, [l[0] for l in PAL_LEAF])
    for y in (.5, 1.7): ring(o, (-1.43, y, 0), (0, 1, 0), .2, width=.05)    # rope hinges round the hinge post
