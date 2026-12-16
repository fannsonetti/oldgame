"""Light check for the building pieces. exec() inside the live Blender with Camp_PS1.blend open, then call check_all().
It puts huts together the way the game's sockets do (3 m cells, walls on the foundation's edges, roofs on the wall tops),
casts rays from inside in every direction and reports where any escape. A sealed hut reports 0. Nothing in the scene changes.
Every component is first nudged up to JITTER at random, as the PS1 shader's vertex snapping does: joints that only touch fail.
Coordinates are Unity's (x right, y up, z forward).
"""
import bpy, math, random, collections
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

JITTER = .006
F, TOP = .45, 2.85      # the foundation's deck, the wall tops standing on it


def hut(nx, nz, roof, walls=None):
    """Placements (id, x, y, z, yaw in quarter turns) of an nx by nz cell hut. walls: what to use instead of 'wall' by index."""
    W, D_ = nx * 3, nz * 3; out = []; ring = []
    for i in range(nx):
        for k in range(nz): out.append(('foundation', i * 3 + 1.5, 0, k * 3 + 1.5, 0))
    for i in range(nx): ring += [(i * 3 + 1.5, 0, 0), (i * 3 + 1.5, D_, 2)]
    for k in range(nz): ring += [(0, k * 3 + 1.5, 1), (W, k * 3 + 1.5, 3)]
    for n, (x, z, q) in enumerate(ring):
        w = (walls or {}).get(n, 'wall')
        if w == 'half_wall': out.append((w, x, F + 1.2, z, q))      # two, stacked
        if w == 'doorway': out.append(('door', x, F, z, q))
        out.append((w, x, F, z, q))
    if roof == 'storey':     # a floor on the walls, as the ceiling
        out += [('floor', i * 3 + 1.5, TOP, k * 3 + 1.5, 0) for i in range(nx) for k in range(nz)]
    if roof == 'flat':
        out += [('roof_flat', i * 3 + 1.5, TOP, k * 3 + 1.5, 0) for i in range(nx) for k in range(nz)]
    if roof == 'hip':        # 2 cells deep; corners at the ends, slopes between
        out += [('roof_corner', 1.5, TOP, 1.5, 0), ('roof_corner', 1.5, TOP, D_ - 1.5, 1), ('roof_corner', W - 1.5, TOP, D_ - 1.5, 2), ('roof_corner', W - 1.5, TOP, 1.5, 3)]
        out += [p for i in range(1, nx - 1) for p in (('roof_slope', i * 3 + 1.5, TOP, 0, 0), ('roof_slope', i * 3 + 1.5, TOP, D_, 2))]
    if roof == 'gable':
        out += [p for i in range(nx) for p in (('roof_slope', i * 3 + 1.5, TOP, 0, 0), ('roof_slope', i * 3 + 1.5, TOP, D_, 2))]
        out += [p for x in (0, W) for p in (('gable', x, TOP, 1.5, 3), ('gable', x, TOP, 4.5, 1))]
    return out


def tree(places):
    verts, faces = [], []; rnd = random.Random(1)
    for pid, x, y, z, q in places:
        # a quarter turn about Unity's up takes +z to +x
        m = Matrix.Translation((x, z, y)) @ Matrix.Rotation(-q * math.pi / 2, 4, 'Z')
        for o in bpy.data.objects:
            if o.type != 'MESH' or not o.name.startswith(pid + '_c') or not o.name[len(pid) + 2:].isdigit(): continue
            b = len(verts); j = Vector([rnd.uniform(-JITTER, JITTER) for _ in range(3)]); verts += [m @ v.co + j for v in o.data.vertices]
            faces += [[b + i for i in p.vertices] for p in o.data.polygons]
    return BVHTree.FromPolygons(verts, faces)


def blocked(t, e, d):
    """Whether a face turned toward the ray stops it. Back faces do not: Unity culls them, for the eye and for shadows."""
    for _ in range(80):
        at, n, _i, _d = t.ray_cast(e, d)
        if at is None: return False
        if n.dot(d) < 0: return True
        e = at + d * 1e-4
    return False


def blocked_in(t, e, d):
    far = e + d * 30
    while True:
        at, n, _i, _d = t.ray_cast(far, -d, (far - e).length)
        if at is None: return False
        if n.dot(-d) < 0: return True
        far = at - d * 1e-4


def leaks(nx, nz, roof, walls=None, rays=60000, skip=None):
    """Escaping rays, as the point each leaves the hut's outline. skip(p): an opening that is meant to be there."""
    t = tree(hut(nx, nz, roof, walls)); W, D_ = nx * 3, nz * 3; out = []; fired = 0
    eyes = [Vector((W * a, D_ * b, F + c)) for a, b, c in ((.5, .5, 1.6), (.2, .25, .4), (.8, .7, 2.0), (.15, .8, 1.2), (.85, .15, 1.0), (.5, .12, .25), (.12, .5, 2.2))]
    for e in eyes:
        for i in range(rays):
            h = 1 - 2 * (i + .5) / rays; a = i * 2.399963; r = math.sqrt(1 - h * h); d = Vector((r * math.cos(a), r * math.sin(a), h)); fired += 1
            # seen from inside, and lit from outside: the same line walked inward from beyond the hut
            if blocked(t, e, d) and blocked_in(t, e, d): continue
            ts = [((W if d.x > 0 else 0) - e.x) / d.x if d.x else 99, ((D_ if d.y > 0 else 0) - e.y) / d.y if d.y else 99]
            p = e + d * min(ts); p = Vector((p.x, p.z, p.y))
            if not (skip and skip(p)): out.append(p)
    return out, fired


def where(p, W, D_):
    """A name for the seam a ray left by."""
    along = p.x if min(abs(p.z), abs(p.z - D_)) < .01 else p.z; edge = abs((along + 1.5) % 3 - 1.5); y = p.y - F
    if y > 2.45: return 'roof, %.1f above the plate' % (round((y - 2.4) * 5) / 5)
    if y > 2.1: return 'under the wall plate'
    if y < .05: return 'wall foot'
    if edge < .06: return 'between walls'
    if edge < .32: return 'post to wattle'
    return 'in the panel, y %.1f' % y


def check_all(rays=60000):
    mixed = {0: 'doorway', 1: 'half_wall', 2: 'window_frame'}
    for name, nx, nz, roof, walls in (('1x1 flat', 1, 1, 'flat', None), ('2x2 flat', 2, 2, 'flat', None), ('2x2 mixed', 2, 2, 'flat', mixed), ('2x2 storey', 2, 2, 'storey', None),
                                      ('2x2 hipped', 2, 2, 'hip', None), ('3x2 hipped', 3, 2, 'hip', None), ('2x2 gable', 2, 2, 'gable', None)):
        # the window's own opening (wall 2 of the 2x2 hut: the second cell of the z = 0 side)
        window = (lambda p: p.z < .01 and abs(p.x - 4.5) < .52 and F + 1.0 < p.y < F + 1.93) if walls else None
        out, fired = leaks(nx, nz, roof, walls, rays, window)
        print('%-11s %5d of %d escape' % (name, len(out), fired), dict(collections.Counter(where(p, nx * 3, nz * 3) for p in out).most_common(9)))
