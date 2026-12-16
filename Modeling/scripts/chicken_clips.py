# PRIMAL chicken clips. Each clip is a function frame -> pose, sampled every frame at 24 fps (the wildlife rate) and
# baked to keys. In place: locomotion feet slide back in the root frame at the clip's ground speed, so moving the
# animal at that speed leaves the planted feet still. exec() in Chicken_PS1.blend after chicken_make.py.
#
# Pose dict: 'Bone': (rx, ry, rz) degrees, local axes (local X == world X: rx bends in the side view);
#            'Bone@': (dx, dy, dz) metres in the root frame. Legs: FootCtl.* via plant(); Tarsus copies it, IK does
#            thigh and drumstick. Signs: +rx tips a forward bone's end down, an upward bone's end forward.
#            Wings: ry - lifts the left wing out from the flank, rz - spreads it; mirror() makes the right side.
# References: footage of free-range hens and junglefowl walking, scratching and pecking, and of startled birds
# bolting: the head holds still in space then thrusts forward each step (head bob); a startled bird drops, flicks its
# wings and pops up tall; a fleeing bird runs low with the neck stretched out and the wings beating for balance.
import bpy, math
from mathutils import Vector as V, Euler, Matrix

FPS = 24
GAME_SCALE = 1.25   # = chicken_build.GAME_SCALE: real-life size, applied at export only
rig = bpy.data.objects['Chicken_Rig']; PB = rig.pose.bones
REST = {b.name: b.matrix_local.to_3x3() for b in rig.data.bones}
HEAD0 = {b.name: b.head_local.copy() for b in rig.data.bones}
TAIL0 = {b.name: b.tail_local.copy() for b in rig.data.bones}
ANIMATED = [b.name for b in rig.data.bones]


def add(*poses):
    out = {}
    for p in poses:
        for k, v in p.items():
            o = out.get(k, (0, 0, 0)); out[k] = tuple(o[i] + v[i] for i in range(3))
    return out


def scale(p, k): return {b: tuple(x * k for x in v) for b, v in p.items()}
def lerp(a, b, t): return add(scale(a, 1 - t), scale(b, t))


def mirror(p):
    out = {}
    for k, v in p.items():
        n = k.replace('.L', '.#').replace('.R', '.L').replace('.#', '.R')
        out[n] = (-v[0], v[1], v[2]) if k.endswith('@') else (v[0], -v[1], -v[2])
    return out


def apply(p):
    for b in ANIMATED:
        pb = PB[b]; pb.rotation_mode = 'XYZ'; pb.rotation_euler = (0, 0, 0); pb.location = (0, 0, 0)
    for k, v in p.items():
        if k.endswith('@'): PB[k[:-1]].location = REST[k[:-1]].inverted() @ V(v)
        else: PB[k].rotation_euler = Euler([math.radians(a) for a in v], 'XYZ')


def sm(x): x = min(1, max(0, x)); return x * x * (3 - 2 * x)
def bump(f, a, b): return math.sin(math.pi * sm((f - a) / (b - a))) ** 2 if a <= f <= b else 0.0
def trap(f, a, b, c, d): return 0.0 if f <= a or f >= d else sm((f - a) / (b - a)) if f < b else 1.0 if f <= c else 1 - sm((f - c) / (d - c))
def wave(f, n, k=1, ph=0.0): return math.sin(2 * math.pi * (k * f / n + ph))


def holds(f, keys):
    """Stepwise value with quick moves: keys (frame, value); each change takes 2 frames (a bird's head snaps, then holds)."""
    v = keys[0][1]
    for (a, va), (b, vb) in zip(keys, keys[1:]):
        if f >= b: v = vb; continue
        if f >= a: v = va + (vb - va) * sm((f - (b - 2)) / 2) if f > b - 2 else va
        break
    return v


PIV = V((0, .040, .212))


def body(dy=0.0, dz=0.0, pitch=0.0, roll=0.0, dx=0.0):
    """moves/pitches the body about its middle (Pelvis carries everything above the legs)"""
    R = Matrix.Rotation(math.radians(pitch), 3, 'X'); ph = HEAD0['Pelvis']
    off = PIV - ph - R @ (PIV - ph) + V((dx, dy, dz))
    return {'Pelvis@': tuple(off), 'Pelvis': (pitch, roll, 0)}


def plant(S, d=(0, 0, 0), pitch=0.0, curl=0.0):
    """places FootCtl.S by its ankle (the toe joint): offset d from rest, the shank pitched about the ankle; toes stay
    flat on the ground unless curled (in the air)"""
    ctl = 'FootCtl.' + S; R = Matrix.Rotation(math.radians(pitch), 3, 'X')
    h0, t0 = HEAD0[ctl], TAIL0[ctl]
    nh = t0 + V(d) - R @ (t0 - h0)
    return {ctl + '@': tuple(nh - h0), ctl: (pitch, 0, 0), 'Toe.' + S: (-pitch + curl, 0, 0)}


def level_head(p, extra=0.0):
    """keeps the beak level whatever the neck does (a bird's head is stabilised), plus `extra` pitch"""
    n = p.get('Neck1', (0, 0, 0))[0] + p.get('Neck2', (0, 0, 0))[0]
    return add(p, {'Head': (-n + extra, 0, 0)})


def wings(lift=0.0, spread=0.0, tip=0.0, side='LR'):
    out = {}
    for S in side:
        s = 1 if S == 'L' else -1
        out['Wing.' + S] = (0, -lift * s, -spread * s); out['WingTip.' + S] = (0, 0, -tip * s)
    return out


def step(f, n, phase, stance, speed, h, lead=0.0):
    """One foot through a gait cycle: (dy, dz, pitch, curl). stance: share of the cycle on the ground."""
    t = ((f / n) - phase) % 1.0; st = stance * n / FPS   # seconds on the ground
    land = -speed * st / 2 + lead
    if t < stance:
        u = t / stance
        return land + speed * st * u, 0.0, 28 * u ** 2, 0.0
    u = (t - stance) / (1 - stance)
    y = land + speed * st - speed * st * sm(u)
    return y, h * math.sin(math.pi * u), 28 * (1 - sm(u * 1.6)) - 8 * bump(u, .3, 1), 45 * bump(u, 0, .9)


CLIPS = {}


def clip(name, n, loop, speed=0.0):
    def deco(fn): CLIPS[name] = (n, loop, fn, speed); return fn
    return deco


STAND = add(body(dz=-.006), plant('L'), plant('R'))


# ---------------------------------------------------------------- idle: breathing, quick looks, a ruffle
@clip('Idle', 96, True)
def idle(f):
    br = wave(f, 32)
    p = add(STAND, {'Spine': (.8 * br, 0, 0), 'Pelvis@': (0, 0, .0008 * br)})
    look = holds(f, [(0, 0), (14, 1), (30, -.6), (52, -.6), (60, .3), (78, 0), (96, 0)])
    tilt = holds(f, [(0, 0), (40, 0), (44, 1), (54, 0), (96, 0)])
    p = add(p, {'Neck1': (0, 10 * look, 0), 'Neck2': (0, 14 * look, 0), 'Head': (0, 22 * tilt, 0)})
    p = add(p, {'Tail': (8 * bump(f, 82, 90), 0, 0)}, wings(lift=6 * bump(f, 82, 90)))
    return level_head(p, 3 * bump(f, 64, 74))


# ---------------------------------------------------------------- walk: head bob, steady stride
WALK_N, WALK_V = 20, .30


@clip('Walk', WALK_N, True, WALK_V)
def walk(f):
    n = WALK_N; p = {}
    for S, ph in (('L', 0.0), ('R', .5)):
        y, z, pit, curl = step(f, n, ph, .6, WALK_V, .032)
        p = add(p, plant(S, (0, y, z), pit, curl))
    bob = math.cos(4 * math.pi * f / n)
    sway = math.sin(2 * math.pi * f / n)
    p = add(p, body(dz=-.008 + .004 * bob, pitch=2, roll=3 * sway, dx=-.004 * sway))
    # the head holds in space, then thrusts: two thrusts a cycle, each over 3 frames
    u = (f % (n / 2)) / (n / 2)
    thrust = sm(u / .25) if u < .25 else 1 - (u - .25) / .75
    p = add(p, {'Neck1': (-6 + 18 * thrust, 0, 0), 'Neck2': (4 * thrust, 0, 0), 'Tail': (3 * bob, 0, 0)})
    return level_head(p)


# ---------------------------------------------------------------- run (flee): low, neck out, wings beating
RUN_N, RUN_V = 8, 2.0


@clip('Run', RUN_N, True, RUN_V)
def run(f):
    n = RUN_N; p = {}
    for S, ph in (('L', 0.0), ('R', .5)):
        y, z, pit, curl = step(f, n, ph, .26, RUN_V, .038, lead=-.012)
        p = add(p, plant(S, (0, y, z), pit * 1.2, curl))
    bob = math.cos(4 * math.pi * f / n)
    p = add(p, body(dz=-.022 + .006 * bob, pitch=16))
    flap = .5 - .5 * math.cos(2 * math.pi * f / n)
    p = add(p, wings(lift=20 + 55 * flap, spread=20 + 25 * flap, tip=10 + 20 * flap))
    p = add(p, {'Neck1': (36, 0, 0), 'Neck2': (14, 0, 0), 'Tail': (-10 + 4 * bob, 0, 0)})
    return level_head(p, -6)


# ---------------------------------------------------------------- eat: pecking, a scratch, a look round
PECKS = (10, 16, 22, 54, 60, 88)
EAT = dict(pitch=32, neck1=72, neck2=46, jab=34, head=50)   # head down; jab: extra neck on each peck; head: beak tipped down


def down(): return add(body(dz=-.014, pitch=EAT["pitch"]), {'Neck1': (EAT["neck1"], 0, 0), 'Neck2': (EAT["neck2"], 0, 0), 'Tail': (-6, 0, 0)})


@clip('Eat', 96, True)
def eat(f):
    up = 1 - trap(f, 2, 7, 90, 95)                     # starts and ends standing, as Idle frame 0
    look = trap(f, 66, 70, 80, 84)                    # head up to look round mid-clip
    p = lerp(add(STAND, down()), STAND, max(up, look * .75))
    jab = sum(bump(f, k - 2, k + 3) for k in PECKS)
    p = add(p, {'Neck2': (EAT["jab"] * jab, 0, 0), 'Head': (10 * jab, 0, 0), 'Neck1': (0, 18 * look * holds(f, [(0, 0), (70, 1), (76, -1), (96, -1)]), 0)})
    # a scratch with the right foot: lift, rake back, rake back again, set down
    rake = trap(f, 28, 31, 44, 47)
    if rake:
        u = (f - 28) / 19
        y = .03 * rake * (1 if (u * 2) % 1 < .6 else -.4) + .02 * rake
        p = add(p, plant('R', (0, y, .012 * rake * abs(math.sin(u * math.pi * 4))), 10 * rake))
        p = add(p, body(dx=.006 * rake))
    head_p = -6 * up if up else 0
    return level_head(p, EAT["head"] * (1 - max(up, look * .75)))


# ---------------------------------------------------------------- alert: tall, still, head snapping round
ALERT = add(body(dz=.004, pitch=-8), plant('L'), plant('R'), {'Neck1': (-12, 0, 0), 'Neck2': (-6, 0, 0), 'Tail': (10, 0, 0)},
            wings(lift=5))


@clip('Alert', 48, True)
def alert(f):
    look = holds(f, [(0, 0), (6, 1), (18, -1), (30, .4), (40, 0), (48, 0)])
    p = add(ALERT, {'Neck1': (0, 14 * look, 0), 'Neck2': (0, 18 * look, 0), 'Head': (0, 10 * look, 0), 'Spine': (.6 * wave(f, 12), 0, 0)})
    return level_head(p, -4)


# ---------------------------------------------------------------- startle: Idle frame 0 -> drop, flick, pop up -> Alert frame 0
@clip('Startle', 14, False)
def startle(f):
    keys = [(0, STAND), (2, add(STAND, body(dz=-.014, pitch=6), {'Neck1': (-22, 0, 0), 'Neck2': (24, 0, 0), 'Tail': (-8, 0, 0)}, wings(lift=38, spread=14, tip=12))),
            (5, add(body(dz=.012, pitch=-10), plant('L', (0, 0, .018), 0, 25), plant('R', (0, 0, .018), 0, 25), {'Neck1': (-16, 0, 0), 'Neck2': (-4, 0, 0), 'Tail': (14, 0, 0)}, wings(lift=50, spread=24, tip=20))),
            (8, add(body(dz=-.004, pitch=-6), plant('L'), plant('R'), {'Neck1': (-14, 0, 0), 'Neck2': (-6, 0, 0), 'Tail': (12, 0, 0)}, wings(lift=14, spread=4))),
            (14, ALERT)]
    for (a, pa), (b, pb) in zip(keys, keys[1:]):
        if a <= f <= b: return level_head(lerp(pa, pb, sm((f - a) / (b - a))), -4 * sm((f - 5) / 9))
    return level_head(ALERT, -4)


# ---------------------------------------------------------------- death: struck, wings flare, legs give, over onto its side
DEATH_HANDOFF = 9


@clip('Death', 16, False)
def death(f):
    keys = [(0, STAND),
            (2, add(STAND, {'Neck1': (-18, 0, 0), 'Neck2': (-10, 0, 0), 'Head': (-10, 0, 0), 'Tail': (12, 0, 0)}, wings(lift=50, spread=25, tip=18))),
            (6, add(body(dz=-.03, pitch=10, roll=-8), plant('L', (0, .01, .02), 20, 30), plant('R', (0, .02, .03), 25, 35),
                    {'Neck1': (10, 0, -10), 'Neck2': (20, 0, 0), 'Head': (10, 0, 0), 'Tail': (-4, 0, 0)}, wings(lift=60, spread=30, tip=24))),
            (10, add(body(dz=-.05, pitch=14, roll=-30), plant('L', (.02, .03, .05), 35, 40), plant('R', (-.01, .03, .02), 30, 40),
                     {'Root': (0, -35, 0), 'Root@': (0, 0, .008), 'Neck1': (30, 0, -20), 'Neck2': (35, 0, -10), 'Head': (20, 0, 0)}, wings(lift=40, spread=18, tip=12))),
            (16, add(body(dz=-.06, pitch=12, roll=-36), plant('L', (.03, .04, .07), 45, 50), plant('R', (-.01, .03, .03), 35, 45),
                     {'Root': (0, -55, 0), 'Root@': (0, 0, .02), 'Neck1': (40, 0, -24), 'Neck2': (40, 0, -12), 'Head': (25, 0, 0)}, wings(lift=20, spread=8, tip=6)))]
    for (a, pa), (b, pb) in zip(keys, keys[1:]):
        if a <= f <= b: return lerp(pa, pb, sm((f - a) / (b - a)))
    return keys[-1][1]


# ---------------------------------------------------------------- baking, checks, export
def bake(name):
    n, loop, fn, speed = CLIPS[name]
    act = bpy.data.actions.get(name)
    if act: bpy.data.actions.remove(act)
    rig.animation_data_create(); act = bpy.data.actions.new(name); act.use_fake_user = True
    rig.animation_data.action = act
    for f in range(n + 1):
        apply(fn(f % n if loop else f))
        for b in ANIMATED:
            pb = PB[b]; pb.keyframe_insert('rotation_euler', frame=f, group=b)
            if b in ('Root', 'Pelvis') or 'Ctl' in b: pb.keyframe_insert('location', frame=f, group=b)
    act.frame_range = (0, n); act.use_frame_range = True
    act['loop'] = bool(loop); act['speed'] = speed
    if name == 'Death': act['handoff'] = DEATH_HANDOFF / FPS
    curves = [fc for l in act.layers for st in l.strips for cb in st.channelbags for fc in cb.fcurves] if hasattr(act, 'layers') else act.fcurves
    for fc in curves:
        for k in fc.keyframe_points: k.interpolation = 'LINEAR'   # every frame is a key: no overshoot between them
    return act


def check(name, mesh='Chicken_Hen'):
    """per frame: lowest vertex (ground), planted-ankle slip against the clip speed, knee/hock bend (no reversal)"""
    sc = bpy.context.scene; ob = bpy.data.objects[mesh]; act = bpy.data.actions[name]
    rig.animation_data.action = act
    n, loop, fn, speed = CLIPS[name]
    low, slip, bend = [], 0.0, []
    prev = {}
    for f in range(n + 1):
        sc.frame_set(f); dg = bpy.context.evaluated_depsgraph_get(); e = ob.evaluated_get(dg); me = e.to_mesh()
        low.append(min(v.co.z for v in me.vertices)); e.to_mesh_clear()
        for S in 'LR':
            a = rig.matrix_world @ PB['Tarsus.' + S].tail
            if a.z < .016 and S in prev and prev[S].z < .016:
                slip = max(slip, abs((a.y - prev[S].y) * FPS - speed))
            prev[S] = a
            th, sh = PB['Thigh.' + S], PB['Shin.' + S]
            bend.append(math.degrees((th.tail - th.head).angle(sh.tail - sh.head)))
    print('%-8s frames %3d  lowest %.3f..%.3f  planted slip %.3f m/s  knee %.0f..%.0f deg' % (name, n, min(low), max(low), slip, min(bend), max(bend)))
    return min(low), slip


def export(path):
    ad = rig.animation_data; ad.action = None; apply({})
    bpy.ops.object.select_all(action='DESELECT')
    for o in ('Chicken_Rig', 'Chicken_Hen', 'Chicken_Rooster'): bpy.data.objects[o].select_set(True)
    bpy.context.view_layer.objects.active = rig
    sc = bpy.context.scene; sc.render.fps = FPS
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'},
        apply_scale_options='FBX_SCALE_ALL', global_scale=GAME_SCALE, add_leaf_bones=False, use_armature_deform_only=True, mesh_smooth_type='FACE',
        bake_anim=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=True, bake_anim_force_startend_keying=True,
        bake_anim_simplify_factor=0.0, path_mode='STRIP')


def main(export_to=None):
    bpy.context.scene.render.fps = FPS
    for name in CLIPS: bake(name)
    for name in CLIPS: check(name)
    rig.animation_data.action = None; apply({})
    if export_to: export(export_to); print('EXPORTED', export_to)
