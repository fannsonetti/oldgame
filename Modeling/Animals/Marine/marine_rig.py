"""Rigs, animates and exports the marine creatures. One creature per run, from a background Blender:

    blender -b <source>.blend --python marine_rig.py -- <Name> [preview folder]

Sources: Saved Models/Marine_All.blend; Giant Squid: Humpback/Marine-Recovery-60964.blend. The sources are never saved.
Writes Rigged/<Name>.blend and Assets/Art/Wildlife/<Name>/<Name>.fbx + <name>_tex.png.

Every clip is a function of the frame giving each bone's rotation about the model's axes, baked to keys at 30 fps, in place.
Swimming references: carangiform tail wave (cod, mackerel) and thunniform tail (white shark): Sfakiotakis 1999; pectoral
undulation of a benthic ray: Rosenberger 2001; flipper lift stroke of a green turtle: Davenport 1984; fluke stroke: Fish 1993;
bell pulse with a quick contraction and a slow recovery: Costello 2008; squid and octopus jet mantle first; crab: sideways
alternating tetrapod gait (feet solved by IK to a sweep at the clip's speed, so they do not slide).
"""
import bpy, sys, os, re, math, heapq
import numpy as np
from mathutils import Vector, Quaternion, Matrix
from mathutils.kdtree import KDTree
from math import sin, cos, pi, radians, degrees

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
FPS = 30
X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))
M1, M3 = "Primal | Marine 01", "Primal | Marine 03"

# yaw: turn that puts the leading end on -Y. centre: source point that becomes the origin. spine: positions along the turned y
# (source units, before centring), nose first: Head | Body | Tail1... limbs: name -> (regex, bones, blend start, blend end, 'axis'/'path')
C = {
 "Cod": dict(scene=M1, prefix="Cod ", yaw=90, centre=(0, 0, .43), spine=[-.38, -.17, .02, .11, .20, .29, .38],
             limbs={"Pec": (r"Pectoral", 1, .0, .25, "axis")}),
 "Mackerel": dict(scene=M1, prefix="Mackerel ", yaw=90, centre=(0, 0, .11), spine=[-.17, -.09, .0, .045, .085, .12, .17],
             limbs={"Pec": (r"Pectoral", 1, .0, .25, "axis")}),
 "GreatWhite": dict(scene="Primal | Marine 02 • White revision", prefix="White |", yaw=90, centre=(0, 0, 0), spine=[-2.2, -1.0, .1, .65, 1.15, 1.6, 2.32],
             limbs={"Pec": (r"breast", 2, .0, .2, "axis")}),
 "Humpback": dict(scene="Primal | Humpback • Production", prefix="HB ", yaw=90, centre=(0, 0, 0), spine=[-7.5, -3.2, 0, 1.5, 3, 4.3, 5.5, 6.2, 7.5],
             skip=r"Keratin|Arched palate|Lingual floor|Pharyngeal|Buccal|Fauces", limbs={"Pec": (r"Pectoral", 3, .0, .15, "axis")}),
 "SeaTurtle": dict(scene="Primal | Green sea turtle • Revision", prefix="Green |", yaw=90, centre=(0, 0, 0), spine=[-.74, -.47, .33, .53],
             rigid=r"carapace|Plastron", limbs={"Fore": (r"fore|Shoulder", 3, .05, .3, "axis"), "Hind": (r"aft|Hind", 2, .05, .35, "axis")}),
 "Stingray": dict(scene="Primal | Southern stingray • Revision", prefix="Southern |", yaw=90, centre=(0, 0, -.09), spine=[-.75, -.6, .55, .85, 1.2, 1.6, 2.0, 2.39]),
 "Crab": dict(scene=M1, prefix="Crab ", yaw=-90, centre=(0, 0, -.22)),
 "Octopus": dict(scene=M3, prefix="03 ", yaw=180, centre=(.55, 0, .01), only=r"Mantle|Head|Arm |web|funnel",
             limbs={"Arm": (r"Arm 0", 4, .12, .32, "path")}),
 "Jellyfish": dict(scene=M3, prefix="03 ", yaw=0, centre=(-1.385, 0, 1.0), only=r"Mesoglea|Gastric|Oral|lip|Filament"),
 "GiantSquid": dict(scene="Primal | Architeuthis • Review", prefix="Arch ", yaw=90, centre=(-.6, 0, 0), scale=1.6,
             limbs={"Arm": (r"Arm\d", 3, .0, .15, "path"), "Tentacle": (r"Tendon", 6, .0, .08, "path")}),
}

def smooth(a, b, v):
    t = min(1, max(0, (v - a) / (b - a))); return t * t * (3 - 2 * t)

# ---------------------------------------------------------------- mesh and atlas
def gather(c):
    scene = bpy.data.scenes[c["scene"]]; bpy.context.window.scene = scene
    dg = bpy.context.evaluated_depsgraph_get()
    turn = Matrix.Scale(c.get("scale", 1), 4) @ Matrix.Rotation(radians(c["yaw"]), 4, "Z") @ Matrix.Translation(-Vector(c["centre"]))
    parts = []
    for o in scene.objects:
        if o.type != "MESH" or not o.name.startswith(c["prefix"]) or o.hide_render: continue
        name = o.name[len(c["prefix"]):].strip()
        if "skip" in c and re.search(c["skip"], name) or "only" in c and not re.search(c["only"], name): continue
        me = bpy.data.meshes.new_from_object(o.evaluated_get(dg), depsgraph=dg)
        m = turn @ o.matrix_world
        me.transform(m)
        if m.determinant() < 0: me.flip_normals()
        parts.append([name, me])
    if c["name"] == "Jellyfish":   # the review scene parks the filaments beside the bell: bring their ring under its margin
        top = [v.co for n, me in parts if n.startswith("Filament") for v in me.vertices if v.co.z > .05]
        off = Vector((sum(p.x for p in top), sum(p.y for p in top), 0)) / len(top)
        for n, me in parts:
            if n.startswith("Filament"): me.transform(Matrix.Translation(-off))
    return parts

def srgb(v): return 12.92 * v if v <= .0031308 else 1.055 * v ** (1 / 2.4) - .055

def pixels(mat):
    """(h, w, 4) of the material's base colour, bottom row first."""
    nodes = mat.node_tree.nodes if mat.node_tree else []
    img = next((n.image for n in nodes if n.type == "TEX_IMAGE" and n.image and n.image.size[0]), None)
    if img:
        a = np.empty(img.size[0] * img.size[1] * 4, dtype="f"); img.pixels.foreach_get(a)
        return a.reshape(img.size[1], img.size[0], 4)
    p = next((n for n in nodes if n.type == "BSDF_PRINCIPLED"), None)
    col = p.inputs["Base Color"].default_value if p else mat.diffuse_color
    a = np.ones((1, 1, 4), dtype="f"); a[0, 0, :3] = [srgb(v) for v in col[:3]]
    return a

def join(name, parts):
    """One mesh, one atlas: each material's used texture window (wrapped) is copied to its own block."""
    verts, faces, uvs, owner, used = [], [], [], [], {}
    for i, (n, me) in enumerate(parts):
        base = len(verts); verts += [v.co.copy() for v in me.vertices]; owner += [i] * len(me.vertices)
        layer = me.uv_layers.active.data
        for p in me.polygons:
            mat = me.materials[p.material_index]
            uv = [layer[l].uv.copy() for l in p.loop_indices]
            faces.append([base + v for v in p.vertices]); uvs.append((mat.name, uv)); used.setdefault(mat.name, []).extend(uv)
    blocks = {}
    for m, uv in used.items():
        px = pixels(bpy.data.materials[m]); h, w = px.shape[:2]
        if w * h <= 1: u0 = v0 = 0; bw = bh = 4
        else:
            u0 = math.floor(min(q.x for q in uv) * w) - 1; v0 = math.floor(min(q.y for q in uv) * h) - 1
            bw = math.ceil(max(q.x for q in uv) * w) + 1 - u0; bh = math.ceil(max(q.y for q in uv) * h) + 1 - v0
        blocks[m] = (px[np.arange(v0, v0 + bh) % h][:, np.arange(u0, u0 + bw) % w], u0, v0, w, h)
    order = sorted(blocks, key=lambda m: -blocks[m][0].shape[0])
    for size in [(a, b) for k in range(5, 12) for a, b in ((2 ** k, 2 ** k), (2 ** (k + 1), 2 ** k))]:
        x = y = row = 0; at = {}
        for m in order:
            h, w = blocks[m][0].shape[:2]
            if x + w > size[0]: x, y, row = 0, y + row, 0
            if x + w > size[0] or y + h > size[1]: break
            at[m] = (x, y); x += w; row = max(row, h)
        if len(at) == len(order): break
    else: raise SystemExit("atlas too big")
    sheet = np.ones((size[1], size[0], 4), dtype="f")
    for m, (x, y) in at.items():
        b = blocks[m][0]; sheet[y:y + b.shape[0], x:x + b.shape[1], :3] = b[..., :3]
    img = bpy.data.images.new(name + " atlas", size[0], size[1]); img.pixels.foreach_set(sheet.ravel()); img.update()
    out = os.path.join(PROJECT, "Assets", "Art", "Wildlife", name); os.makedirs(out, exist_ok=True)
    img.filepath_raw = os.path.join(out, name.lower() + "_tex.png"); img.file_format = "PNG"; img.save()

    me = bpy.data.meshes.new(name); me.from_pydata(verts, [], faces)
    layer = me.uv_layers.new(name="UVMap"); k = 0
    for m, uv in uvs:
        _, u0, v0, w, h = blocks[m]; x, y = at[m]; solid = w * h <= 1
        for q in uv:
            px = (x + 2, y + 2) if solid else (x + q.x * w - u0, y + q.y * h - v0)
            layer.data[k].uv = (px[0] / size[0], px[1] / size[1]); k += 1
    mat = bpy.data.materials.new(name); mat.use_nodes = True
    t = mat.node_tree.nodes.new("ShaderNodeTexImage"); t.image = img; t.interpolation = "Closest"
    p = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    mat.node_tree.links.new(t.outputs["Color"], p.inputs["Base Color"])
    me.materials.append(mat); me.validate(); me.update()
    return me, owner, size

# ---------------------------------------------------------------- skeleton and weights
class Rig:
    def __init__(self, name, me, owner, parts):
        self.name, self.me, self.owner, self.parts = name, me, owner, parts
        self.co = [v.co.copy() for v in me.vertices]
        self.bones = {}      # name -> (head, tail, parent)
        self.w = [dict() for _ in self.co]
        self.chains = {}     # limb -> bone names, base first
        self.bone("Root", (0, 0, 0), (0, 0, self.size() * .1), None)

    def size(self): return max(max(p[i] for p in self.co) - min(p[i] for p in self.co) for i in range(3))
    def bone(self, n, a, b, parent): self.bones[n] = (Vector(a), Vector(b), parent)
    def verts(self, pattern): return [i for i, o in enumerate(self.owner) if re.search(pattern, self.parts[o][0])]
    def set(self, i, w): self.w[i] = w
    def only(self, ids, bone):
        for i in ids: self.w[i] = {bone: 1}
    def dir(self, b): a, t, _ = self.bones[b]; return (t - a).normalized()

    def spine(self, at):
        """Head | Body | Tail1.. over y; weights fade between the segments' middles, so a detail moves with the skin under it."""
        names = ["Head", "Body"] + ["Tail%d" % i for i in range(1, len(at) - 2)]
        self.bone("Body", (0, at[1], 0), (0, at[2], 0), "Root")
        self.bone("Head", (0, at[1], 0), (0, at[0], 0), "Body")
        self.bone("Snout", (0, at[0], 0), (0, at[0] * 1.03, 0), "Head")   # carries no skin: the game's head hitbox reaches to it
        for i, n in enumerate(names[2:]): self.bone(n, (0, at[i + 2], 0), (0, at[i + 3], 0), names[i + 1])
        self.chains["Tail"] = names[2:]
        mid = [(a + b) / 2 for a, b in zip(at, at[1:])]
        for i, p in enumerate(self.co):
            k = 0
            while k < len(mid) - 2 and p.y > mid[k + 1]: k += 1
            t = smooth(mid[k], mid[k + 1], p.y)
            self.set(i, {names[k]: 1 - t, names[k + 1]: t})

    def limb(self, limb, ids, count, start, end, how, parent="Body", root=None):
        """A chain through the limb. t runs 0..1 from its root; the skin fades from what it rode before to the chain over start..end."""
        P = self.co
        main = ids
        if how == "path":
            near = {i: [] for i in ids}
            for e in self.me.edges:
                a, b = e.vertices
                if a in near and b in near: d = (P[a] - P[b]).length; near[a].append((b, d)); near[b].append((a, d))
            root = Vector(root or (0, 0, 0))
            first = min(ids, key=lambda i: (P[i] - root).length)
            r = (P[first] - root).length
            dist = {i: 0. for i in ids if (P[i] - root).length < r * 1.15 + 1e-6}; heap = [(0., i) for i in dist]
            while heap:
                d, i = heapq.heappop(heap)
                if d > dist[i]: continue
                for j, l in near[i]:
                    if d + l < dist.get(j, 1e9): dist[j] = d + l; heapq.heappush(heap, (d + l, j))
            main = list(dist); far = max(dist.values()); t = {i: d / far for i, d in dist.items()}
            tree = KDTree(len(main))
            for i in main: tree.insert(P[i], i)
            tree.balance()
            for i in ids:
                if i not in t: t[i] = t[tree.find(P[i])[1]]
        else:
            side = sorted(ids, key=lambda i: abs(P[i].x))[:max(4, len(ids) // 12)]
            a = sum((P[i] for i in side), Vector()) / len(side) if root is None else Vector(root)
            tip = max(ids, key=lambda i: (P[i] - a).length); ax = P[tip] - a; L = ax.length_squared
            t = {i: min(1, max(0, (P[i] - a).dot(ax) / L)) for i in ids}
        def centre(v):
            band = [i for i in main if abs(t[i] - v) < .5 / count / 2.5] or sorted(main, key=lambda i: abs(t[i] - v))[:6]
            return sum((P[i] for i in band), Vector()) / len(band)
        s0 = (start + end) / 2 if how == "path" and start > 0 else 0
        joints = [s0 + (1 - s0) * k / count for k in range(count + 1)]
        pts = [centre(max(.02, v)) if how == "path" else a + ax * v for v in joints]
        if how == "path": pts[-1] = P[max(main, key=lambda i: t[i])].copy()
        names = [limb if count == 1 else "%s_%d" % (limb, k + 1) for k in range(count)]
        for k, n in enumerate(names): self.bone(n, pts[k], pts[k + 1], parent if k == 0 else names[k - 1])
        mid = [(u + v) / 2 for u, v in zip(joints, joints[1:])]
        for i in ids:
            w = {}
            if count == 1: w[names[0]] = 1.
            else:
                k = 0
                while k < count - 2 and t[i] > mid[k + 1]: k += 1
                f = smooth(mid[k], mid[k + 1], t[i]); w = {names[k]: 1 - f, names[k + 1]: f}
            b = smooth(start, end, t[i]) if end > start else 1
            out = {n: v * b for n, v in w.items()}
            for n, v in (self.w[i] or {parent: 1}).items(): out[n] = out.get(n, 0) + v * (1 - b)
            self.w[i] = out
        self.chains[limb] = names
        return names

    def build(self):
        for ob in list(bpy.data.objects): bpy.data.objects.remove(ob)
        scene = bpy.data.scenes.new(self.name); bpy.context.window.scene = scene
        for s in list(bpy.data.scenes):
            if s != scene: bpy.data.scenes.remove(s)
        scene.render.fps = FPS; scene.unit_settings.scale_length = 1
        for a in list(bpy.data.actions): bpy.data.actions.remove(a)
        arm = bpy.data.objects.new(self.name + "_Rig", bpy.data.armatures.new(self.name + "_Rig")); scene.collection.objects.link(arm)
        bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode="EDIT")
        for n, (a, b, p) in self.bones.items():
            e = arm.data.edit_bones.new(n); e.head, e.tail = a, b; e.use_deform = True
            if p: e.parent = arm.data.edit_bones[p]
        bpy.ops.object.mode_set(mode="OBJECT")
        ob = bpy.data.objects.new(self.name, self.me); scene.collection.objects.link(ob); ob.parent = arm
        groups = {n: ob.vertex_groups.new(name=n) for n in self.bones}
        for i, w in enumerate(self.w):
            top = sorted(((v, n) for n, v in w.items() if v > .004), reverse=True)[:4]; total = sum(v for v, _ in top)
            assert total > 0, (self.name, "unweighted", i)
            for v, n in top: groups[n].add([i], v / total, "REPLACE")
        ob.modifiers.new("Rig", "ARMATURE").object = arm
        for b in arm.pose.bones: b.rotation_mode = "QUATERNION"
        self.arm, self.ob, self.scene = arm, ob, scene
        bpy.context.view_layer.update()

    # -------------------------------------------------------- posing: rotations about the model's axes, in the parent's frame
    def aim(self, pose, chain, dirs):
        """Point each bone of a chain along the given direction (in the frame of the chain's parent), without twisting it."""
        before = Quaternion()
        for n, d in zip(chain, dirs):
            q = self.dir(n).rotation_difference(d.normalized()); pose[n] = dict(q=before.inverted() @ q); before = q

    def bake(self, clip, frames, fn, loop):
        act = bpy.data.actions.new(clip); act.use_fake_user = True
        self.arm.animation_data_create().action = act
        last = {}; first = None
        for f in range(frames + 1):
            pose = fn((f % frames if loop else f) / FPS, f / frames)
            for b in self.arm.pose.bones:
                p = pose.get(b.name, {}); m = b.bone.matrix_local.to_3x3(); mi = m.inverted()
                q = (mi @ p.get("q", Quaternion()).to_matrix() @ m).to_quaternion()
                if b.name in last: q.make_compatible(last[b.name])
                last[b.name] = q
                b.rotation_quaternion = q; b.location = mi @ Vector(p.get("l", (0, 0, 0))); b.scale = p.get("s", (1, 1, 1))
                b.keyframe_insert("rotation_quaternion", frame=f)
                if b.name in ("Body", "Bell", "Mantle") or "l" in p or b.name.startswith("Filament"): b.keyframe_insert("location", frame=f); b.keyframe_insert("scale", frame=f)
        act.frame_range  # noqa: the exporter reads it
        self.clips.append((clip, frames, loop))

def R(axis, deg): return Quaternion(axis, radians(deg))

def keyed(keys, t):
    """Eased value between authored (time, value) poses."""
    if t <= keys[0][0]: return keys[0][1]
    for (a, u), (b, v) in zip(keys, keys[1:]):
        if t <= b: return u + (v - u) * smooth(a, b, t)
    return keys[-1][1]

# ---------------------------------------------------------------- the creatures
def rig_common(r, c):
    y0 = 0
    if "spine" in c: r.spine(c["spine"])
    if "rigid" in c: r.only(r.verts(c["rigid"]), "Body")
    for limb, (pattern, count, a, b, how) in c.get("limbs", {}).items():
        ids = r.verts(pattern)
        if how == "axis":
            for s, side in ((1, ".L"), (-1, ".R")):
                r.limb(limb + side, [i for i in ids if r.co[i].x * s > 0], count, a, b, how)

def fish(r, amps, lag, walk, run, vertical=False, gain=1.25):
    """The body wave: each joint swings a little later and further than the one before; the head yaws gently against it."""
    axis = X if vertical else Z
    def swim(frames, k, pec):
        T = frames / FPS
        def f(t, _):
            w = 2 * pi * t / T; p = {}
            for i, n in enumerate(r.chains["Tail"]): p[n] = dict(q=R(axis, k * amps[i] * sin(w - lag * i)))
            p["Body"] = dict(q=R(axis, -k * amps[0] * .45 * sin(w + .5)), l=((0, 0, 1) if vertical else (1, 0, 0)) and Vector((0, 0, 1) if vertical else (1, 0, 0)) * r.size() * .006 * k * sin(w + 1.2))
            p["Head"] = dict(q=R(axis, k * amps[0] * .5 * sin(w + .2)))
            for s, side in ((1, ".L"), (-1, ".R")):
                for j, n in enumerate(r.chains.get("Pec" + side, [])):
                    p[n] = dict(q=R(Y, s * pec * (.5 ** j) * sin(w * (1 if not vertical else 1) - .7 * j)) @ R(Z, -s * (12 if k > 1 and not vertical else 0)))
            return p
        return f
    r.bake("Idle", walk[0] * 2, swim(walk[0] * 2, .4, 9 if not vertical else 5), True)
    r.bake("Walk", walk[0], swim(walk[0], 1, 5), True)
    r.bake("Run", run[0], swim(run[0], gain, 3), True)

def roll_over(r, frames, turn, limp, vertical=False):
    """Death: a last shudder, then the animal rolls belly up and its tail and fins go slack."""
    def f(t, _):
        T = frames / FPS; p = {}; u = smooth(.15, 1, t / T); shake = sin(t * 22) * math.exp(-t * 4) * 10
        p["Body"] = dict(q=R(Y, turn * u))
        axis = X if vertical else Z
        for i, n in enumerate(r.chains.get("Tail", [])): p[n] = dict(q=R(axis, shake * (1 if not vertical else .4) + limp * u * (.5 + .25 * i)))
        for s, side in ((1, ".L"), (-1, ".R")):
            for limb in ("Pec", "Fore", "Hind"):
                for n in r.chains.get(limb + side, []): p[n] = dict(q=R(Y, -s * 14 * u))
        return p
    r.bake("Death", frames, f, False)

def cod(r, c): rig_common(r, c); r.build(); fish(r, [6, 11, 16, 20], .85, (24,), (10,)); roll_over(r, 45, 172, 7)
def mackerel(r, c): rig_common(r, c); r.build(); fish(r, [5, 9, 15, 20], .85, (16,), (8,)); roll_over(r, 40, 172, 6)

def great_white(r, c):
    rig_common(r, c)
    # the lower jaw: everything of the mouth's floor, fading to nothing at the hinge so the cheeks stretch over it
    hinge = Vector((0, -1.3, -.1)); r.bone("Jaw", hinge, (0, -2.0, -.22), "Head")
    for i in r.verts(r"mandible|lower teeth|floor|tongue|line$|cheek"):
        k = smooth(-1.3, -1.52, r.co[i].y)
        if re.search("cheek", r.parts[r.owner[i]][0]): k *= smooth(-.1, -.15, r.co[i].z)
        r.w[i] = {**{n: v * (1 - k) for n, v in r.w[i].items()}, "Jaw": k}
    r.build(); fish(r, [2.5, 5, 9, 15], .7, (44,), (20,), gain=1.35)
    jaw = [(0, 0), (.2, 6), (.4, 34), (.47, 34), (.54, 4), (.62, 2), (1, 0)]   # opens as the snout lifts, shuts on the bite at .5 s
    snout = [(0, 0), (.15, 3), (.4, -15), (.54, 5), (.75, 3), (1, 0)]
    lunge = [(0, 0), (.2, .12), (.5, -.42), (.7, -.3), (1, 0)]
    def bite(t, _):
        shake = 13 * sin((t - .54) * 2 * pi / .23) * smooth(.52, .58, t) * (1 - smooth(.78, .95, t)); p = {}
        p["Jaw"] = dict(q=R(X, keyed(jaw, t))); p["Head"] = dict(q=R(X, keyed(snout, t)) @ R(Z, shake))
        p["Body"] = dict(q=R(Z, -shake * .4), l=Vector((0, keyed(lunge, t), 0)))
        drive = sin(2 * pi * t / .5) * smooth(0, .1, t) * (1 - smooth(.85, 1, t))
        for i, n in enumerate(r.chains["Tail"]): p[n] = dict(q=R(Z, (4, 7, 11, 17)[i] * drive * 1.1 * (1 if i < 2 else .9)))
        for s, side in ((1, ".L"), (-1, ".R")):
            for n in r.chains["Pec" + side]: p[n] = dict(q=R(Y, s * keyed([(0, 0), (.35, 12), (.7, 6), (1, 0)], t)))
        return p
    r.bake("Attack", 30, bite, False)
    roll_over(r, 70, 168, 5)

def humpback(r, c):
    rig_common(r, c)
    pec = r.verts("Pectoral"); tree = KDTree(len(pec))
    for i in pec: tree.insert(r.co[i], i)
    tree.balance()
    for i, o in enumerate(r.owner):   # barnacles on the flippers ride the flippers
        if "Pectoral" not in r.parts[o][0] and abs(r.co[i].x) > 1.7 and r.co[i].y < 1:
            _, j, d = tree.find(r.co[i])
            if d < .25: r.w[i] = dict(r.w[j])
    r.build(); fish(r, [2, 4, 7, 9, 11, 14], .5, (120,), (60,), vertical=True, gain=1.2)
    def blow(t, _):
        """Attack, 60 frames: winds up away from the foe, then swings head and flippers through it at 1 s with the flukes driving, and rights itself."""
        turn = keyed([(0, 0), (.55, 16), (1.0, -20), (1.3, -14), (2, 0)], t); roll = keyed([(0, 0), (.55, -14), (1.0, 24), (1.35, 16), (2, 0)], t); p = {}
        p["Body"] = dict(q=R(Z, turn) @ R(Y, roll)); p["Head"] = dict(q=R(Z, turn * .55) @ R(X, keyed([(0, 0), (.55, -5), (1.0, 5), (2, 0)], t)))
        for i, n in enumerate(r.chains["Tail"]): p[n] = dict(q=R(Z, -turn * (.35, .35, .3, .25, .2, .2)[i]) @ R(X, (3, 5, 7, 9, 11, 12)[i] * sin(2 * pi * (t - .25) - .5 * i) * smooth(0, .3, t) * (1 - smooth(1.6, 2, t))))
        for s, side in ((1, ".L"), (-1, ".R")):
            for j, n in enumerate(r.chains["Pec" + side]): p[n] = dict(q=R(Y, s * keyed([(0, 0), (.55, -24), (1.0, 30), (1.35, 18), (2, 0)], t - .08 * j) * (1, .5, .35)[j]))
        return p
    r.bake("Attack", 60, blow, False); roll_over(r, 130, 165, 3, vertical=True)

def turtle(r, c):
    rig_common(r, c); r.build()
    def swim(frames, up, down, twist, hind):
        T = frames / FPS
        def f(t, _):
            w = 2 * pi * t / T; p = {}; m, a = (up - down) / 2, (up + down) / 2
            for s, side in ((1, ".L"), (-1, ".R")):
                F = r.chains["Fore" + side]
                for j, n in enumerate(F):   # the tip follows the shoulder; the leading edge pitches down on the downstroke
                    p[n] = dict(q=R(Y, -s * (m * (j == 0) + a * (1, .45, .3)[j] * cos(w - .55 * j))) @ R(X, twist * (.5, .3, .2)[j] * sin(w - .4 * j)) @ R(Z, -s * 9 * (j == 0) * sin(w)))
                for j, n in enumerate(r.chains["Hind" + side]): p[n] = dict(q=R(Y, s * hind * sin(w + .6 * j + (0 if s > 0 else .5))) )
            p["Body"] = dict(q=R(X, 1.5 * sin(w)), l=Vector((0, 0, -.018 * up / 35 * cos(w + .6))))
            p["Head"] = dict(q=R(X, -1.5 * sin(w)) @ R(Z, (5 if up < 20 else 0) * sin(w)))
            p["Tail1"] = dict(q=R(X, 4 * sin(w - .8)))
            return p
        return f
    r.bake("Idle", 120, swim(120, 12, 8, 8, 4), True)
    r.bake("Walk", 66, swim(66, 36, 26, 28, 4), True)
    r.bake("Run", 34, swim(34, 44, 34, 34, 3), True)
    roll_over(r, 80, 170, 4)

def stingray(r, c):
    rig_common(r, c)
    # the disc: four columns front to back on each side, each an inner and an outer bone, rippling from the snout to the rear
    cols = [-.5, -.22, .06, .34]
    for s, side in ((1, ".L"), (-1, ".R")):
        for k, y in enumerate(cols):
            a = "Wing%d%s" % (k + 1, side); b = "Tip%d%s" % (k + 1, side)
            r.bone(a, (s * .16, y, .07), (s * .5, y, .06), "Body"); r.bone(b, (s * .5, y, .06), (s * .86, y, .05), a)
    for i in r.verts(r"disc|pelvic"):
        p = r.co[i]; side = ".L" if p.x > 0 else ".R"; w = {}
        lift = smooth(.12, .42, abs(p.x)); tip = smooth(.36, .68, abs(p.x))
        k = 0
        while k < 2 and p.y > cols[k + 1]: k += 1
        f = smooth(cols[k], cols[k + 1], p.y)
        for col, v in ((k + 1, 1 - f), (k + 2, f)):
            w["Wing%d%s" % (col, side)] = v * lift * (1 - tip); w["Tip%d%s" % (col, side)] = v * lift * tip
        w["Body"] = 1 - lift; r.w[i] = w
    r.build()
    tail = r.chains["Tail"]
    def ripple(p, w, amp, lift=0):
        for s, side in ((1, ".L"), (-1, ".R")):
            for k in range(4):
                g = (.7, .95, 1.05, .8)[k]
                p["Wing%d%s" % (k + 1, side)] = dict(q=R(Y, -s * (lift + g * amp * sin(w - 1.05 * k))))
                p["Tip%d%s" % (k + 1, side)] = dict(q=R(Y, -s * (lift + g * amp * 1.15 * sin(w - 1.05 * k - .7))))
    def swim(frames, amp, sway):
        T = frames / FPS
        def f(t, _):
            w = 2 * pi * t / T; p = {}; ripple(p, w, amp)
            p["Body"] = dict(q=R(X, amp * .06 * sin(w - 1)), l=Vector((0, 0, amp * .0007 * sin(w - 2.2))))
            for i, n in enumerate(tail): p[n] = dict(q=R(Z, sway * sin(w - .6 * i)) @ R(X, sway * .3 * sin(w - .5 - .6 * i)))
            return p
        return f
    r.bake("Idle", 90, swim(90, 3, 1.5), True); r.bake("Walk", 40, swim(40, 15, 2.5), True); r.bake("Run", 20, swim(20, 20, 2.5), True)
    curl = [(0, 0), (.3, 1), (.5, 1.35), (.62, 1.2), (1, 0)]   # tail arcs up and over the back, the spine lands at .5 s
    def sting(t, _):
        p = {}; u = keyed(curl, t); ripple(p, 0, 0, keyed([(0, 0), (.35, -7), (.55, 6), (1, 0)], t))
        for i, n in enumerate(tail): p[n] = dict(q=R(X, (38, 42, 34, 26, 20)[i] * u))
        p["Body"] = dict(q=R(X, keyed([(0, 0), (.3, 5), (.5, -9), (.7, -5), (1, 0)], t)), l=Vector((0, keyed([(0, 0), (.3, .06), (.5, -.12), (1, 0)], t), .05 * u)))
        return p
    r.bake("Attack", 30, sting, False)
    def die(t, _):
        u = smooth(.1, 1.8, t); p = {}; ripple(p, t * 14, 14 * math.exp(-t * 3), -5 * u + 0)
        for i, n in enumerate(tail): p[n] = dict(q=R(Z, 7 * u))
        p["Body"] = dict(q=R(Y, 5 * u))
        return p
    r.bake("Death", 60, die, False)

def crab(r, c):
    r.bone("Body", (0, 0, .05), (0, -.1, .05), "Root")
    r.only(range(len(r.co)), "Body")
    names = [n for n, _ in r.parts]
    def tag(p, i): return p if i == 0 else "%s.%03d" % (p, i)
    def ids(p): return [i for i, o in enumerate(r.owner) if names[o] == p]
    def meet(a, b):   # the joint: middle of where two plates touch
        A, B = ids(a), ids(b); d = sorted(((r.co[i] - r.co[j]).length, i, j) for i in A for j in B)[:6]
        return sum((r.co[i] + r.co[j] for _, i, j in d), Vector()) / (2 * len(d))
    legs = []
    for i in range(8):
        P = [tag(p, i) for p in ("Merus", "Carpus", "Propodus", "Dactyl")]; B = ["%s%d" % (b, i + 1) for b in ("Thigh", "Shin", "Foot")]
        hip = min((r.co[k] for k in ids(P[0])), key=lambda v: Vector((v.x, v.y)).length); hip = Vector((hip.x, hip.y, .055))
        j = [hip, meet(P[0], P[1]), meet(P[2], P[3]), min((r.co[k] for k in ids(P[3])), key=lambda v: v.z).copy()]
        for k, b in enumerate(B): r.bone(b, j[k], j[k + 1], "Body" if k == 0 else B[k - 1])
        for p, b in zip(P, (B[0], B[1], B[1], B[2])): r.only(ids(p), b)
        r.chains["Leg%d" % (i + 1)] = B; legs.append((B, j))
    for i in range(2):
        P = [tag(p, i) for p in ("Cheliped", "Wrist", "Palm", "Fixed finger", "Movable finger")]; s = ".A" if i == 0 else ".B"
        root = min((r.co[k] for k in ids(P[0])), key=lambda v: Vector((v.x, v.y)).length)
        a, b = meet(P[0], P[1]), meet(P[2], P[4]); tip = max((r.co[k] for k in ids(P[4])), key=lambda v: (v - b).length)
        r.bone("Arm" + s, root, a, "Body"); r.bone("Claw" + s, a, b, "Arm" + s); r.bone("Finger" + s, b, tip, "Claw" + s)
        for p, n in zip(P, ("Arm", "Claw", "Claw", "Claw", "Finger")): r.only(ids(p), n + s)
    r.build()
    def reach(j, target):   # FABRIK from the rest shape
        q = [v.copy() for v in j]; L = [(b - a).length for a, b in zip(j, j[1:])]
        for _ in range(24):
            q[-1] = target.copy()
            for k in (2, 1, 0): q[k] = q[k + 1] + (q[k] - q[k + 1]).normalized() * L[k]
            q[0] = j[0].copy()
            for k in (0, 1, 2): q[k + 1] = q[k] + (q[k + 1] - q[k]).normalized() * L[k]
        return [b - a for a, b in zip(q, q[1:])]
    def step(p, w, sweep, lift, body):
        for i, (B, j) in enumerate(legs):
            u = ((w + (.5 if (i % 2) ^ (i // 4) else 0)) % 1); y = 0; z = 0
            if u < .5: y = sweep * (u * 2 - .5)                      # planted: carried back under the moving body
            else: v = (u - .5) * 2; y = sweep * (.5 - smooth(0, 1, v)); z = lift * sin(pi * v)
            r.aim(p, B, reach(j, j[3] + Vector((0, y, z)) - body))
    def claws(p, a, open_):
        for s, side in ((1, ".A"), (-1, ".B")): p["Arm" + side] = dict(q=R(X, 0) @ R(Y, a)); p["Finger" + side] = dict(q=R(Y, open_))
    def walk(frames, sweep, lift):
        T = frames / FPS
        def f(t, _):
            p = {}; w = t / T; b = Vector((0, 0, .004 * sin(4 * pi * w))); step(p, w, sweep, lift, b); p["Body"] = dict(l=b); claws(p, 2 * sin(2 * pi * w), 0); return p
        return f
    def idle(t, _):
        p = {}; w = 2 * pi * t / 3; b = Vector((0, 0, .003 * sin(w))); step(p, .25, 0, 0, b)
        for B, j in legs: r.aim(p, B, reach(j, j[3] - b))
        p["Body"] = dict(l=b); claws(p, 3 * sin(w), 5 * (sin(w * 2) ** 2)); return p
    r.bake("Idle", 90, idle, True); r.bake("Walk", 14, walk(14, .3 * 14 / 60, .022), True); r.bake("Run", 8, walk(8, .8 * 8 / 60, .026), True)
    def die(t, _):   # tips over the near legs onto its back, legs folding in
        u = smooth(.05, .8, t); k = smooth(.4, 1.5, t); p = {"Body": dict(q=R(Y, 178 * u), l=Vector((0, 0, .055 * sin(pi * u) + .012 * u)))}
        for B, j in legs:
            out = Vector((j[3].x, j[3].y, 0)).normalized(); r.aim(p, B, reach(j, j[3] - out * .06 * k + Vector((0, 0, -.012 * k + .02 * u * (1 - k)))))
        claws(p, 8 * k, 0); return p
    r.bake("Death", 50, die, False)

def trail(r, p, chain, base, w, amp, lag, up=Z):
    """A soft limb held along a direction, a slow wave running down it."""
    side = base.cross(up); side = side.normalized() if side.length > .01 else X
    top = side.cross(base).normalized()
    r.aim(p, chain, [base + side * amp * (k + 1) / len(chain) * sin(w - lag * k) + top * amp * .7 * (k + 1) / len(chain) * cos(w - lag * k) for k in range(len(chain))])

def sway(r, p, chain, w, amp, lag, bias=None):
    """The limb's own shape, with a wave added."""
    r.aim(p, chain, [r.dir(n) + (bias or Vector()) + Vector((sin(w - lag * k), cos(w - lag * k), 0)) * amp * (k + 1) / len(chain) for k, n in enumerate(chain)])

def octopus(r, c):
    r.bone("Body", (0, 0, .06), (0, -.12, .08), "Root"); r.only(range(len(r.co)), "Body")
    ids = r.verts("Mantle"); r.bone("Mantle", (0, -.06, .12), (0, -.3, .2), "Body")
    for i in ids: k = smooth(-.02, -.14, r.co[i].y); r.w[i] = {"Body": 1 - k, "Mantle": k}
    arms = []
    for n in range(1, 9): arms.append(r.limb("Arm%d" % n, r.verts("Arm %02d" % n), 4, .12, .32, "path", root=(0, 0, .06)))
    r.build()
    def pulse(w, k): s = max(0, sin(w)); return dict(s=(1 - k * s, 1 + k * .5 * s, 1 - k * s))
    def crawl(frames, reach, breath):
        T = frames / FPS
        def f(t, _):
            w = 2 * pi * t / T; p = {"Mantle": pulse(w * breath, .06), "Body": dict(q=R(X, 1.5 * sin(w)), l=Vector((0, 0, .006 * (1 + sin(w)))))}
            for i, A in enumerate(arms):   # arms take turns: reach forward low and pull back, tips curling after
                u = w + i * 2.36; r.aim(p, A, [r.dir(n) + Vector((0, -reach * (k + 1) / 4 * cos(u - .5 * k), reach * .5 * (k + 1) / 4 * max(0, sin(u - .5 * k)))) for k, n in enumerate(A)])
            return p
        return f
    r.bake("Idle", 120, crawl(120, .10, 2), True); r.bake("Walk", 48, crawl(48, .42, 1), True)
    def jet(t, _):   # mantle first; the arms stream behind, squeezed together as the mantle contracts
        w = 2 * pi * t / 1.0; p = {"Mantle": pulse(w, .15), "Body": dict(q=R(X, 6), l=Vector((0, -.03 * sin(w - .8), .08)))}; s = max(0, sin(w - .4))
        for i, A in enumerate(arms):
            d = r.dir(A[0]); out = Vector((d.x, 0, 0)).normalized() if abs(d.x) > .05 else X
            wide = [1.0, .5, .22, .12]
            r.aim(p, A, [Vector((out.x * wide[k] * (1 - .35 * s) * (1 if d.y < .3 else .6), 1, -.05 + .10 * sin(w - .6 * k + i))) if k or d.y > -.3 else Vector((out.x * 1.6, .25, -.05)) for k, n in enumerate(A)])
        return p
    r.bake("Run", 30, jet, True)
    def die(t, _):
        u = smooth(.1, 1.6, t); p = {"Mantle": dict(q=R(X, 0) @ R(Y, 16 * u), s=(1 + .08 * u, 1, 1 - .22 * u)), "Body": dict(q=R(Y, 5 * u))}
        for i, A in enumerate(arms): sway(r, p, A, i * 1.7 + 3 * smooth(0, 1, t), .35 * math.sin(pi * min(1, t)) * .5 + .3 * u, .9)
        return p
    r.bake("Death", 60, die, False)

def jellyfish(r, c):
    r.bone("Body", (0, 0, 0), (0, 0, .12), "Root"); r.only(range(len(r.co)), "Body")
    r.bone("Bell", (0, 0, .12), (0, 0, .21), "Body"); r.only(r.verts("Mesoglea|Gastric"), "Bell")
    arms, threads = [], []
    for k in range(1, 5):
        ids = r.verts(r"(Oral column|Ruffled lip) %d" % k); top = max(ids, key=lambda i: r.co[i].z)
        arms.append(r.limb("Arm%d" % k, ids, 4, 0, .12, "axis", root=r.co[top]))
    for k in range(1, 9):
        ids = r.verts("Filament %d$" % k); top = max(ids, key=lambda i: r.co[i].z)
        threads.append(r.limb("Filament%d" % k, ids, 4, 0, 0, "axis", root=r.co[top]))
    r.build()
    def swim(frames, k, tilt, amp):
        T = frames / FPS
        def f(t, _):
            u = t / T; w = 2 * pi * u; p = {}
            s = k * (smooth(0, .3, u) - smooth(.3, 1, u))              # quick squeeze, slow opening
            p["Body"] = dict(q=R(X, tilt), l=Vector((0, 0, .025 * k * 3 * (smooth(.05, .45, u) - smooth(.45, 1, u)))))
            # Bell's own axes: y runs up its bone
            p["Bell"] = dict(s=(1 - s, 1 + s * .55, 1 - s))
            for i, A in enumerate(arms): sway(r, p, A, w - .8 + i * .5, amp * .6, .8, Vector((0, tilt * .006, 0)))
            for i, A in enumerate(threads):
                sway(r, p, A, w - .4 + i * .35, amp, .9, Vector((0, tilt * .008, 0)))
                h = r.bones[A[0]][0]; p[A[0]]["l"] = Vector((-h.x * s, -h.y * s, 0))
            return p
        return f
    r.bake("Idle", 72, swim(72, .13, 0, .16), True); r.bake("Walk", 54, swim(54, .2, 14, .2), True); r.bake("Run", 36, swim(36, .26, 26, .24), True)
    def die(t, _):
        u = smooth(0, 2, t); p = {"Body": dict(q=R(X, 70 * u)), "Bell": dict(s=(1 + .1 * u, 1 - .3 * u, 1 + .1 * u))}
        for i, A in enumerate(arms + threads):   # hangs from the tipped bell
            sway(r, p, A, i * .9 + t, .12 + .1 * u, .8, Vector((0, .9 * u * .8, 0)))
        return p
    r.bake("Death", 70, die, False)

def squid(r, c):
    K = c["scale"]   # positions below are the source's metres
    r.bone("Body", (0, .75 * K, 0), (0, .3 * K, 0), "Root"); r.only(range(len(r.co)), "Body")
    r.bone("Mantle", (0, .6 * K, 0), (0, -2.4 * K, 0), "Body")
    r.bone("Tip", (0, -2.4 * K, 0), (0, -2.5 * K, 0), "Mantle")
    for i in r.verts("^Mantle|^Fin"): k = smooth(.62, .1, r.co[i].y / K); r.w[i] = {"Body": 1 - k, "Mantle": k}
    for s, side in ((1, ".L"), (-1, ".R")):   # fins: front and rear halves flap in turn
        ids = [i for i in r.verts("^Fin") if r.co[i].x * s > 0]
        r.bone("FinA" + side, (s * .1 * K, -2 * K, .03 * K), (s * .6 * K, -2 * K, .03 * K), "Mantle"); r.bone("FinB" + side, (s * .1 * K, -1.5 * K, .03 * K), (s * .6 * K, -1.5 * K, .03 * K), "Mantle")
        for i in ids:
            k = smooth(.06, .3, abs(r.co[i].x) / K); b = smooth(-2.1, -1.4, r.co[i].y / K); r.w[i] = {"Mantle": 1 - k, "FinA" + side: k * (1 - b), "FinB" + side: k * b}
    arms, tent = [], []
    cups = [i for i in r.verts("^Cup")]; clubs = r.verts("^Club")
    centre = (0, 1.25 * K, 0)
    for n in range(1, 9): arms.append(r.limb("Arm%d" % n, r.verts(r"^Arm%d$" % n), 3, 0, .15, "path", root=centre))
    for n in (1, 2):
        ids = r.verts(r"^Tendon%d$" % n); s = 1 if sum(r.co[i].x for i in ids) > 0 else -1
        tent.append(r.limb("Tentacle%d" % n, ids + [i for i in cups + clubs if r.co[i].x * s > 0], 6, 0, .08, "path", root=centre))
    r.build()
    def swim(frames, fin, squeeze, fold, amp):
        T = frames / FPS
        def f(t, _):
            u = t / T; w = 2 * pi * u; p = {}; s = squeeze * (smooth(0, .25, u) - smooth(.25, 1, u))
            p["Mantle"] = dict(s=(1 - s, 1 + s * .15, 1 - s)); p["Body"] = dict(l=Vector((0, -.25 * K * squeeze * sin(w - .8), .02 * K * sin(w))))
            for q, side in ((1, ".L"), (-1, ".R")):
                p["FinA" + side] = dict(q=R(Y, -q * (fin * sin(w * 2) - fold))); p["FinB" + side] = dict(q=R(Y, -q * (fin * sin(w * 2 - 1.3) - fold)))
            for i, A in enumerate(arms):
                r.aim(p, A, [r.dir(n) * (1 - .5 * (s / .15 if squeeze else 0) * .3) + Y * .3 * (s / .15) + Vector((sin(w - .7 * k + i), 0, cos(w - .7 * k + i))) * amp * (k + 1) / 3 for k, n in enumerate(A)])
            for i, A in enumerate(tent): r.aim(p, A, [r.dir(n) + Vector((sin(w - .7 * k + i * 2), 0, .7 * cos(w - .7 * k + i * 2))) * amp * 1.2 * (k + 1) / 6 for k, n in enumerate(A)])
            return p
        return f
    r.bake("Idle", 120, swim(120, 14, .04, 0, .10), True); r.bake("Walk", 80, swim(80, 24, .08, 0, .09), True); r.bake("Run", 36, swim(36, 7, .15, 38, .07), True)
    def die(t, _):
        u = smooth(.1, 2.4, t); p = {"Body": dict(q=R(Y, 60 * u)), "Mantle": dict(s=(1 - .06 * u, 1, 1 - .06 * u), q=R(X, 5 * u))}
        for q, side in ((1, ".L"), (-1, ".R")): p["FinA" + side] = p["FinB" + side] = dict(q=R(Y, q * 35 * u))
        for i, A in enumerate(arms + tent): sway(r, p, A, i * 1.3 + t * 1.5, .3 * u, .8)
        return p
    r.bake("Death", 80, die, False)
    def lash(t, _):
        """Attack, 48 frames: the arms flare open and the tentacles draw back; everything snaps shut round the quarry at .8 s, grips and wrenches, lets go."""
        open_ = smooth(0, .5, t) * (1 - smooth(.58, .8, t)); shut = smooth(.6, .8, t) * (1 - smooth(1.15, 1.55, t)); wrench = sin((t - .8) * 2 * pi / .32) * smooth(.8, .88, t) * (1 - smooth(1.05, 1.25, t)); p = {}
        p["Body"] = dict(q=R(Z, 5 * wrench) @ R(Y, 7 * wrench), l=Vector((0, K * (-.18 * open_ + .5 * shut), 0)))
        s = .12 * (smooth(.5, .62, t) - smooth(.62, 1.1, t)); p["Mantle"] = dict(s=(1 - s, 1 + s * .15, 1 - s))
        for q, side in ((1, ".L"), (-1, ".R")): p["FinA" + side] = p["FinB" + side] = dict(q=R(Y, -q * (12 * sin(2 * pi * t / .8) * (1 - shut) - 25 * shut)))
        for i, A in enumerate(arms):
            h = r.bones[A[0]][0]; out = Vector((h[0], 0, h[2])).normalized()
            r.aim(p, A, [r.dir(n) + out * (open_ * (1.1, .8, .1)[k] + shut * (.55, -.15, -.9)[k]) + Y * shut * .5 for k, n in enumerate(A)])
        for i, A in enumerate(tent):
            h = r.bones[A[0]][0]; out = Vector((h[0], 0, h[2])).normalized()
            r.aim(p, A, [r.dir(n) + out * open_ * (.9, 1.0, .3, -.6, -.9, -.6)[k] + Y * shut * 1.2 for k, n in enumerate(A)])
        return p
    r.bake("Attack", 48, lash, False)


MAKE = dict(Cod=cod, Mackerel=mackerel, GreatWhite=great_white, Humpback=humpback, SeaTurtle=turtle, Stingray=stingray, Crab=crab, Octopus=octopus, Jellyfish=jellyfish, GiantSquid=squid)

# ---------------------------------------------------------------- checks, export, contact sheet
def deformed(r):
    dg = bpy.context.evaluated_depsgraph_get(); e = r.ob.evaluated_get(dg); a = np.empty(len(e.data.vertices) * 3, dtype="f")
    e.data.vertices.foreach_get("co", a); return a.reshape(-1, 3)

def check(r):
    edges = np.array([e.vertices[:] for e in r.me.edges]); rest = np.array([v.co[:] for v in r.me.vertices])
    L = np.linalg.norm(rest[edges[:, 0]] - rest[edges[:, 1]], axis=1); keep = L > r.size() * .004; ok = True
    for clip, frames, loop in r.clips:
        r.arm.animation_data.action = bpy.data.actions[clip]; worst = 0; prev = first = None; jump = 0; low = 9
        for f in range(frames + 1):
            r.scene.frame_set(f); p = deformed(r)
            worst = max(worst, float(np.percentile((np.linalg.norm(p[edges[:, 0]] - p[edges[:, 1]], axis=1) / np.maximum(L, 1e-9))[keep], 99.7)))
            if prev is not None: jump = max(jump, float(np.abs(p - prev).max()))
            prev = p; first = p if first is None else first; low = min(low, float(p[:, 2].min()))
        seam = float(np.abs(prev - first).max()) if loop else 0
        good = seam < 1e-4 * r.size() and worst < 2.2; ok &= good
        print("CHECK %s %-6s frames %3d stretch99.7 %.2f step/frame %.1f%% low %.3f seam %.5f %s" % (r.name, clip, frames, worst, 100 * jump / r.size(), low, seam, "" if good else "<-- LOOK"))
    return ok

def sheet(r, folder):
    s = r.scene; s.render.engine = "BLENDER_WORKBENCH"; s.display.shading.light = "STUDIO"; s.display.shading.color_type = "TEXTURE"; s.display.shading.show_backface_culling = False
    s.render.film_transparent = False; s.render.resolution_x, s.render.resolution_y = 380, 260; s.render.resolution_percentage = 100
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); s.collection.objects.link(cam); s.camera = cam; cam.data.type = "ORTHO"; cam.data.clip_end = 1000
    size = r.size(); rows = []
    mid = Vector([(max(p[i] for p in r.co) + min(p[i] for p in r.co)) / 2 for i in range(3)])
    for clip, frames, loop in r.clips:
        r.arm.animation_data.action = bpy.data.actions[clip]
        for view in ((1, -.55, .35), (0, .02, 1)) if clip in ("Walk", "Run", "Attack") else ((1, -.55, .35),):
            row = []
            for k in range(6):
                s.frame_set(round(frames * k / (6 if loop else 5)))
                d = Vector(view).normalized(); cam.location = mid + d * size * 5; cam.rotation_euler = d.to_track_quat("Z", "Y").to_euler(); cam.data.ortho_scale = size * (1.12 if view[2] < 1 else 1.55)
                if view[2] == 1: cam.rotation_euler = (0, 0, pi / 2)
                s.render.filepath = os.path.join(folder, "_%s.png" % r.name); bpy.ops.render.render(write_still=True)
                im = bpy.data.images.load(s.render.filepath); a = np.empty(380 * 260 * 4, dtype="f"); im.pixels.foreach_get(a); row.append(a.reshape(260, 380, 4)); bpy.data.images.remove(im)
            rows.append(np.concatenate(row, 1))
    a = np.concatenate(rows[::-1], 0); im = bpy.data.images.new("sheet", a.shape[1], a.shape[0]); im.pixels.foreach_set(a.ravel())
    im.filepath_raw = os.path.join(folder, r.name + ".png"); im.file_format = "PNG"; im.save(); bpy.data.images.remove(im); bpy.data.objects.remove(cam)

def main():
    args = sys.argv[sys.argv.index("--") + 1:]; name = args[0]; c = dict(C[name], name=name)
    parts = gather(c); me, owner, size = join(name, parts)
    r = Rig(name, me, owner, parts); r.clips = []; MAKE[name](r, c)
    lo = [min(p[i] for p in r.co) for i in range(3)]; hi = [max(p[i] for p in r.co) for i in range(3)]
    print("RIG", name, "verts", len(r.co), "tris", sum(len(p.vertices) - 2 for p in me.polygons), "bones", len(r.bones), "atlas", size, "bounds", [round(v, 2) for v in lo], [round(v, 2) for v in hi])
    ok = check(r)
    if len(args) > 1: sheet(r, args[1])
    r.arm.animation_data.action = bpy.data.actions["Idle"]; r.scene.frame_set(0)
    os.makedirs(os.path.join(HERE, "Rigged"), exist_ok=True)
    bpy.ops.outliner.orphans_purge(do_recursive=True)
    bpy.ops.object.select_all(action="DESELECT"); r.arm.select_set(True); r.ob.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(PROJECT, "Assets", "Art", "Wildlife", name, name + ".fbx"), use_selection=True, object_types={"ARMATURE", "MESH"},
        add_leaf_bones=False, bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=True, bake_anim_simplify_factor=0,
        mesh_smooth_type="FACE", use_tspace=False, colors_type="NONE", axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_ALL")
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "Rigged", name + ".blend"), compress=True)
    print("DONE", name, "ok" if ok else "with checks to look at")

main()
