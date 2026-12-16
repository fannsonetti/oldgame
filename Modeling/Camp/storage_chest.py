"""Storage chest for the camp furniture set (same language as the slatted storage rack: bark corner posts, split peeled-pole
boards, cord lashings, camp_tex at 40 texels/m). exec() camp_lib.py and building_lib.py first, then this, then chest().
Components follow PrimalBuildingCatalog.cs: c0 posts, c1 plank body and floor, c2 lashings, c3 lid (last, so the game
can swing it about its back edge: hinge at Unity (0, LID_Y, HINGE_Z)).
Unity frame: x right, y up, z away from the builder; the front (lid pull) faces -z.
"""
import random

W, DP, BODY = 1.0, .6, .5             # outer post spacing is W-.06 by DP-.06; the lid lies on the boards at BODY
PX, PZ, POST_R = .47, .27, .05
LID_Y, LID_T, LID_W, LID_D = BODY, .035, 1.06, .66
HINGE_Z = LID_D / 2
ROWS = ((.06, .21), (.21, .36), (.36, BODY))   # three hand-split boards to a wall, bottom to top
_AX = {'x': 'x', 'y': 'z', 'z': 'y'}          # Unity axis -> Blender axis


def board(o, c, size, grain, tilt=0.0, seed=0):
    """A split board, Unity-frame centre and size, grain along a Unity axis; tilt (deg) about the grain for a hand-split look."""
    rot = [0, 0, 0]; rot['xyz'.index(_AX[grain])] = tilt
    slab(o, U(*c), (size[0], size[2], size[1]), rot=tuple(rot), side=POLE, ends=END, grain=_AX[grain])


def chest():
    make = piece('storage_chest', 'Camp', camp=True)
    rnd = random.Random(7)
    j = lambda a: rnd.uniform(-a, a)

    posts = make(0)
    for i, (sx, sz) in enumerate(((-1, -1), (1, -1), (-1, 1), (1, 1))):
        pole(posts, (sx * PX, 0, sz * PZ), (sx * PX, BODY, sz * PZ), POST_R, POST_R * .9, seed=11 + i, twist=i * .4)

    body = make(1)
    for r, (y0, y1) in enumerate(ROWS):
        h, y = y1 - y0 - .004, (y0 + y1) / 2
        for sz in (-1, 1):   # front and back run between the posts' centres, their ends hidden in the bark
            board(body, (j(.01), y, sz * PZ + j(.004)), (PX * 2, h, .03), 'x', j(2), seed=r)
        for sx in (-1, 1):
            board(body, (sx * PX + j(.004), y, j(.01)), (.03, h, PZ * 2), 'z', j(2), seed=r + 5)
    for k in range(3):       # floor: three boards on the bottom row's lower edge, seen with the lid up
        board(body, (0, .075, (k - 1) * .17), (PX * 2 - .02, .03, .165), 'x', j(1.5), seed=20 + k)

    lash = make(2)
    for i, (sx, sz) in enumerate(((-1, -1), (1, -1), (-1, 1), (1, 1))):
        for y in (.135, .43):
            ring(lash, (sx * PX, y, sz * PZ), (0, 1, 0), POST_R * 1.12, width=.05, seed=i * 3 + int(y * 10))

    lid = make(3)
    for k in range(4):
        d = LID_D / 4
        board(lid, (j(.008), LID_Y + LID_T / 2, (k - 1.5) * d), (LID_W, LID_T, d - .006), 'x', j(1.5), seed=30 + k)
    for sx in (-1, 1):       # cleats across the boards hold them together
        board(lid, (sx * .34, LID_Y + LID_T + .015, 0), (.07, .03, LID_D - .04), 'z', 0, seed=40 + sx)
    for sx in (-1, 1):       # cord hinges wrapped round the lid's back edge
        ring(lid, (sx * .3, LID_Y + LID_T / 2, HINGE_Z - .02), (1, 0, 0), .035, width=.05, seed=50 + sx)
    ring(lid, (0, LID_Y + .005, -LID_D / 2 - .012), (1, 0, 0), .028, width=.03, seed=60)   # pull loop at the front

    for c in range(4): finish(bpy.data.objects['storage_chest_c%d' % c])
    return tris('storage_chest')
