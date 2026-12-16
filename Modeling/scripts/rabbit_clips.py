# PRIMAL rabbit clips. Each clip is a function frame -> pose, sampled every frame (24 fps).
# Locomotion is in place: planted paws slide backward in the root frame at the clip's ground speed,
# so moving the transform at that speed gives zero foot sliding. Speeds are printed and stored on the action.
import bpy, math
from mathutils import Vector as V, Euler, Matrix

exec(open(r"D:\Vibecoded\OldGame\Modeling\scripts\rabbit_anim.py").read())
WORLD_ROT = {'Root'} | {b.name for b in rig.data.bones if 'Ctl' in b.name}
HEAD0 = {b.name: b.head_local / K for b in rig.data.bones}  # unit space
TAIL0 = {b.name: b.tail_local / K for b in rig.data.bones}


def apply(p):  # override: Root/*Ctl rotations are given in root-frame axes
    for b in ANIMATED:
        pb = PB[b]; pb.rotation_euler = (0, 0, 0); pb.location = (0, 0, 0)
    for k, v in p.items():
        if k.endswith('@'):
            b = k[:-1]; PB[b].location = REST[b].inverted() @ (V(v) * K)
        elif k in WORLD_ROT:
            Rw = Euler([math.radians(a) for a in v], 'XYZ').to_matrix()
            PB[k].rotation_euler = (REST[k].inverted() @ Rw @ REST[k]).to_euler('XYZ')
        else:
            PB[k].rotation_euler = Euler([math.radians(a) for a in v], 'XYZ')


def sm(x): x = min(1, max(0, x)); return x * x * (3 - 2 * x)
def bump(f, a, b): return math.sin(math.pi * sm((f - a) / (b - a))) ** 2 if a <= f <= b else 0.0
def trap(f, a, b, c, d): return sm((f - a) / (b - a)) if f < c else 1 - sm((f - c) / (d - c))
def wave(f, n, k=1, ph=0.0): return math.sin(2 * math.pi * (k * f / n + ph))


def plant(ctl, d=(0, 0, 0), pitch=0.0, yaw=0.0):
    """place a leg control by its pivot (foot ball / paw tip): pivot offset d (root frame), rotation about it"""
    R = Euler((math.radians(pitch), 0, math.radians(yaw)), 'XYZ').to_matrix()
    h0, t0 = HEAD0[ctl], TAIL0[ctl]
    nh = t0 + V(d) - R @ (t0 - h0)
    out = {ctl + '@': tuple(nh - h0), ctl: (pitch, 0, yaw)}
    if ctl.startswith('FootCtl'):  # toes stay flat on the ground while the heel peels up; relax in the air
        out['Toe' + ctl[7:]] = (-pitch * (1.0 if d[2] < 0.006 else 0.4), 0, 0)
    return out


PIV = V((0, 0.045, 0.15))


def body(dy=0.0, dz=0.0, pitch=0.0):
    """move/pitch the whole body about its centre (Pelvis drives everything above the legs)"""
    R = Matrix.Rotation(math.radians(pitch), 3, 'X'); ph = HEAD0['Pelvis']
    off = PIV - ph - R @ (PIV - ph) + V((0, dy, dz))
    return {'Pelvis@': tuple(off), 'Pelvis': (pitch, 0, 0)}


def ears(rx=0.0, rz=0.0, tip=0.0, ry=0.0, side='LR'):
    out = {}
    for S in side:
        s = 1 if S == 'L' else -1
        out['Ear.' + S] = (rx, s * ry, s * rz); out['EarTip.' + S] = (tip, 0, 0)
    return out


def both(fn, *a, **k): return add(fn('L', *a, **k), mirror(fn('L', *a, **k)))


def swingcycle(f, n, land_f, stance_len, land_y, speed, h, f_ofs=0.0):
    """returns (dy, dz, u_swing or None). stance: pivot slides back at speed; swing: arcs forward."""
    t = (f - land_f - f_ofs) % n
    lift_y = land_y + speed * stance_len
    if t <= stance_len: return land_y + speed * t, 0.0, None
    u = (t - stance_len) / (n - stance_len)
    return lift_y + (land_y - lift_y) * sm(u), h * math.sin(math.pi * u), u


CLIPS = {}


def clip(name, n, loop, speed=0.0, root_motion=False):
    def deco(fn):
        CLIPS[name] = (n, loop, fn, speed, root_motion); return fn
    return deco


# ---------------------------------------------------------------- shared poses
SITB = SIT
CROUCH = lerp(Z, SIT, 0.6)
ALERT = add(SIT, body(dz=0.010, pitch=-8), {'Pelvis@': (0, 0, 0)}, {'Spine': (-4, 0, 0), 'Chest': (-6, 0, 0), 'Neck': (-16, 0, 0), 'Head': (14, 0, 0),
                                                                     'Tail': (-18, 0, 0)}, ears(rx=16, rz=4, tip=6),
            both(lambda S: {'FootCtl.%s@' % S: (0, -0.004, 0)}))
GRAZE = add(SIT, {'Pelvis': (6, 0, 0), 'Pelvis@': (0, 0, 0.006), 'Chest': (8, 0, 0), 'Neck': (30, 0, 0), 'Head': (22, 0, 0)},
            {'PawCtl.L@': (0, -0.012, 0), 'PawCtl.R@': (0, -0.004, 0)}, ears(rx=-34, rz=-8, tip=-6))


# ---------------------------------------------------------------- idle
@clip('Idle', 96, True)
def idle(f):
    br = wave(f, 24)
    p = add(SITB, {'Chest': (1.4 * br, 0, 0), 'Spine': (0.7 * br, 0, 0), 'Pelvis@': (0, 0, 0.0012 * br)})
    nose = (bump(f, 8, 22) + bump(f, 56, 66)) * wave(f, 3)
    p = add(p, {'Nose': (8 * nose, 0, 0), 'Jaw': (2 * abs(nose), 0, 0)})
    look = trap(f, 34, 42, 58, 68)
    p = add(p, {'Neck': (0, 0, 6 * look), 'Head': (-3 * look, 0, 4 * look)})
    p = add(p, ears(rx=2.5 * wave(f, 96, 1, .1) - 12 * bump(f, 28, 35), rz=-6 * bump(f, 28, 35), ry=8 * look, side='L'))
    p = add(p, ears(rx=2.0 * wave(f, 96, 2, .6) - 6 * bump(f, 72, 80), ry=22 * bump(f, 70, 82) + 8 * look, side='R'))
    return p


# ---------------------------------------------------------------- alert
@clip('Alert', 48, False)
def alert(f):
    u = sm(f / 7.0)
    p = lerp(SITB, ALERT, u)
    look = 0.0
    if f > 12:
        pts = [(12, 0), (19, 1), (25, 1), (32, -1), (38, -1), (45, 0), (48, 0)]
        for (a, va), (b, vb) in zip(pts, pts[1:]):
            if a <= f <= b: look = va + (vb - va) * sm((f - a) / (b - a))
    p = add(p, {'Neck': (0, 0, 16 * look), 'Head': (-4 * abs(look), 0, 8 * look)})
    p = add(p, ears(ry=-26 * look, side='L'), ears(ry=-18 * look + 10 * bump(f, 26, 32), side='R'))
    br = wave(f, 8) * u
    p = add(p, {'Chest': (0.8 * br, 0, 0), 'Nose': (6 * wave(f, 4) * bump(f, 20, 34), 0, 0)})
    return p


# ---------------------------------------------------------------- graze
@clip('Graze', 72, True)
def graze(f):
    sniff = bump(f, 28, 44)
    chew = 0.5 + 0.5 * wave(f, 8)
    p = add(GRAZE, {'Jaw': (7 * chew * (1 - sniff), 0, 0), 'Nose': (7 * sniff * wave(f, 3), 0, 0)})
    p = add(p, {'Neck': (3 * wave(f, 72, 2) + 5 * sniff, 0, 4 * wave(f, 72)), 'Head': (2 * sniff, 0, 2 * wave(f, 72))})
    p = add(p, ears(rx=-10 * bump(f, 18, 25), rz=-5 * bump(f, 18, 25), side='L'), ears(ry=20 * bump(f, 50, 58), side='R'))
    p = add(p, {'Chest': (0.8 * wave(f, 24), 0, 0)})
    return p


# ---------------------------------------------------------------- slow hop (in place)
HOP_N, HOP_STRIDE = 16, 0.20
HOP_V = HOP_STRIDE / HOP_N


@clip('Hop', HOP_N, True, speed=HOP_V * 24)
def hop(f):
    n = HOP_N
    p = dict(CROUCH)
    for S, ofs in (('L', 0.0), ('R', 0.8)):
        dy, dz, u = swingcycle(f, n, 7, 11, -0.07, HOP_V, 0.03, ofs)
        pitch = 45 * math.sin(math.pi * u) if u is not None else 0.0
        q = plant('PawCtl.L', (0, dy, dz), pitch)
        p = add(p, q if S == 'L' else mirror(q))
        dy, dz, u = swingcycle(f, n, 11, 9, -0.06, HOP_V, 0.028, ofs * 0.5)
        if u is None:
            t = (f - 11 - ofs * 0.5) % n
            pitch = 40 * sm((t - 6.5) / 2.5)  # heel rises before push-off
        else:
            pitch = 40 * (1 - sm(u))
        q = plant('FootCtl.L', (0, dy, dz), pitch)
        p = add(p, q if S == 'L' else mirror(q))
    lift = 0.022 * math.sin(math.pi * min(1, max(0, (f - 1) / 10)))
    pitch = 8 * math.sin(math.pi * min(1, max(0, (f - 2) / 9))) - 4 * bump(f, 11, 16)
    p = add(p, body(dz=lift, pitch=pitch))
    arch = bump(f, 8, 15)
    p = add(p, {'Spine': (7 * arch, 0, 0), 'Chest': (3 * arch, 0, 0), 'Neck': (-0.7 * pitch - 3 * arch, 0, 0), 'Head': (-0.3 * pitch, 0, 0)})
    p = add(p, ears(rx=-8 - 5 * wave(f, n, 1, -0.2), tip=-3 * wave(f, n, 1, -0.3)), {'Tail': (-6 * wave(f, n), 0, 0)})
    return p


# ---------------------------------------------------------------- run: half-bound gallop (in place)
RUN_N, RUN_STRIDE = 10, 0.62
RUN_V = RUN_STRIDE / RUN_N


@clip('Run', RUN_N, True, speed=RUN_V * 24)
def run(f):
    n = RUN_N
    p = ears(rx=-30, rz=-3, tip=-12)
    flex = math.cos(2 * math.pi * (f - 7) / n)       # +1 gathered (hind feet forward), -1 stretched
    p = add(p, body(dz=0.024 * math.cos(2 * math.pi * (f - 2.5) / n) - 0.004, pitch=-7 * flex))
    p = add(p, {'Spine': (13 * flex + 2, 0, 0), 'Chest': (6 * flex, 0, 0), 'Neck': (-6 * flex - 4, 0, 0), 'Head': (-4 * flex + 4, 0, 0),
                'Tail': (-20 + 8 * flex, 0, 0)})
    p = add(p, ears(rx=4 * math.cos(2 * math.pi * (f - 4) / n), tip=4 * math.cos(2 * math.pi * (f - 5) / n)))
    # hind feet bound together: land well forward under the chest, push off far behind
    for S, ofs in (('L', 0.0), ('R', 0.35)):
        dy, dz, u = swingcycle(f, n, 7, 4, -0.125, RUN_V, 0.05, ofs)
        if u is None:
            t = (f - 7 - ofs) % n; pitch = 55 * sm((t - 2) / 2) - 8 * (1 - sm(t / 1.5))
        else:
            pitch = 55 * (1 - sm(u * 1.2)) - 10 * sm((u - 0.7) / 0.3)
        q = plant('FootCtl.L', (0, dy, dz), pitch)
        p = add(p, q if S == 'L' else mirror(q))
    # front paws land one after the other (left leads), fold tightly in swing
    for S, land in (('L', 3), ('R', 4)):
        dy, dz, u = swingcycle(f, n, land, 3, -0.095, RUN_V, 0.045)
        pitch = 70 * math.sin(math.pi * u) - 18 * sm((u - 0.75) / 0.25) if u is not None else 0.0
        q = plant('PawCtl.L', (0, dy, dz), pitch)
        p = add(p, q if S == 'L' else mirror(q))
    return p


# ---------------------------------------------------------------- jump (ends airborne) + landing
JH = 0.14
AIR = add(ears(rx=-24, tip=-10), {'Spine': (-8, 0, 0), 'Chest': (-4, 0, 0), 'Neck': (-4, 0, 0), 'Tail': (-24, 0, 0)},
          both(lambda S: plant('FootCtl.' + S, (0, 0.095, 0.06), 80)), both(lambda S: plant('PawCtl.' + S, (0, -0.05, 0.005), -25)))


@clip('Jump', 14, False)
def jump(f):
    pre = add(SIT, body(dy=0.004, dz=-0.012, pitch=4), {'Neck': (6, 0, 0), 'Head': (-4, 0, 0)}, ears(rx=-10))
    if f <= 5:
        return lerp(SIT, pre, sm(f / 5))
    if f <= 8:  # takeoff: hind legs extend, heels peel off the ground, front end rises first
        u = sm((f - 5) / 3)
        take = add(Z, body(dz=0.05, pitch=-14), {'Spine': (-6, 0, 0), 'Neck': (-4, 0, 0)}, ears(rx=-18, tip=-6),
                   both(lambda S: plant('FootCtl.' + S, (0, 0.0, 0.0), 55)), both(lambda S: plant('PawCtl.' + S, (0, -0.01, 0.03), 40)))
        return lerp(pre, take, u)
    u = (f - 8) / 6
    take = add(Z, body(dz=0.05, pitch=-14), {'Spine': (-6, 0, 0), 'Neck': (-4, 0, 0)}, ears(rx=-18, tip=-6),
               both(lambda S: plant('FootCtl.' + S, (0, 0.0, 0.0), 55)), both(lambda S: plant('PawCtl.' + S, (0, -0.01, 0.03), 40)))
    air = add(AIR, body(dz=0.03, pitch=-4 + 10 * u))
    p = lerp(take, air, sm(u * 1.4))
    return add(p, {'Root@': (0, 0, JH * (1 - (1 - u) ** 2))})


@clip('Land', 16, False)
def land(f):
    if f <= 5:
        u = f / 5
        h = JH * (1 - u ** 2)                      # falling
        p = add(AIR, body(dz=0.03 - 0.02 * u, pitch=6 + 8 * sm(u)), {'Root@': (0, 0, h)})
        # front paws reach down to meet the ground at f4-5, hind legs still trailing
        p = add(p, both(lambda S: plant('PawCtl.' + S, (0, 0, -min(h, 0.03) * sm(u)), 22 * sm(u))))
        return p
    contact = add(Z, body(dy=-0.01, dz=-0.03, pitch=10), {'Chest': (8, 0, 0), 'Neck': (6, 0, 0)}, ears(rx=6, tip=6),
                  both(lambda S: plant('PawCtl.' + S, (0, -0.045, 0), 0)))
    if f <= 8:  # hind feet swing forward and land behind the front paws
        u = sm((f - 5) / 3)
        air_end = add(AIR, body(dz=0.01, pitch=14), both(lambda S: plant('PawCtl.' + S, (0, 0, 0), 22)))
        p = lerp(air_end, contact, u)
        hind = both(lambda S: plant('FootCtl.' + S, (0, 0.095 * (1 - u) - 0.01 * u, 0.06 * (1 - u)), 80 * (1 - u)))
        return add({k: v for k, v in p.items() if not k.startswith('FootCtl')}, hind)
    comp = add(SIT, body(dy=-0.005, dz=-0.012, pitch=4), {'Spine': (6, 0, 0), 'Neck': (8, 0, 0), 'Head': (-4, 0, 0)}, ears(rx=10, tip=8),
               both(lambda S: plant('PawCtl.' + S, (0, -0.045 + 0.0, 0), 0)), both(lambda S: plant('FootCtl.' + S, (0, -0.018, 0), 0)))
    contact = add({k: v for k, v in contact.items() if not k.startswith('FootCtl')}, both(lambda S: plant('FootCtl.' + S, (0, -0.01, 0), 0)))
    if f <= 11:
        return lerp(contact, comp, sm((f - 8) / 3))
    u = sm((f - 11) / 5)
    p = lerp(comp, SIT, u)
    # front paws shuffle back under the chest
    paw = both(lambda S: plant('PawCtl.' + S, (0, -0.045 * (1 - u) + 0.01 * u, 0.012 * math.sin(math.pi * u)), 0))
    return add({k: v for k, v in p.items() if not k.startswith('PawCtl')}, paw)


# ---------------------------------------------------------------- turn left / right (hop-turn, 45 deg, root motion)
TURN = 45.0


def rz(v, deg): return Matrix.Rotation(math.radians(deg), 3, 'Z') @ V(v)


@clip('TurnLeft', 16, False, root_motion=True)
def turn_left(f):
    p = dict(CROUCH)
    psi = TURN * sm((f - 6) / 6)                                   # root yaw (world, + = left)
    bend = TURN * sm(f / 6) - psi                                   # front of the body leads the turn
    p = add(p, {'Root': (0, 0, psi), 'Spine': (0, 0, -0.25 * bend), 'Chest': (0, 0, -0.3 * bend), 'Neck': (0, 0, -0.25 * bend), 'Head': (0, 0, -0.15 * bend)})
    for S, (a, b) in (('L', (0, 4)), ('R', (2, 6))):              # front paws step round first
        ctl = 'PawCtl.' + S
        piv0 = TAIL0[ctl] + V(CROUCH.get(ctl + '@', (0, 0, 0)))
        u = sm((f - a) / (b - a)); lift = 0.02 * math.sin(math.pi * u)
        world = rz(piv0, TURN * u) + V((0, 0, lift))
        local = rz(world, -psi)
        p = add({k: v for k, v in p.items() if not k.startswith(ctl)}, plant(ctl, tuple(local - TAIL0[ctl]), 25 * math.sin(math.pi * u), TURN * u - psi))
    for S, ofs in (('L', 0.0), ('R', 0.5)):                       # hind feet hop round while the root turns
        ctl = 'FootCtl.' + S
        piv0 = TAIL0[ctl] + V(CROUCH.get(ctl + '@', (0, 0, 0)))
        u = sm((f - 6 - ofs) / 6); lift = 0.025 * math.sin(math.pi * u)
        world = rz(piv0, TURN * u) + V((0, 0, lift))
        local = rz(world, -psi)
        p = add({k: v for k, v in p.items() if not k.startswith(ctl)}, plant(ctl, tuple(local - TAIL0[ctl]), 30 * math.sin(math.pi * u), TURN * u - psi))
    p = add(p, body(dz=0.014 * bump(f, 5, 13), pitch=3 * bump(f, 5, 11)), ears(rx=-6 * bump(f, 4, 12), ry=-14 * trap(f, 0, 4, 10, 15)))
    return p


@clip('TurnRight', 16, False, root_motion=True)
def turn_right(f): return mirror(turn_left(f))


# ---------------------------------------------------------------- hit reaction
FLINCH = add(SIT, body(dy=0.012, dz=0.010, pitch=-6), {'Spine': (-4, 0, -6), 'Chest': (-6, 0, -8), 'Neck': (-16, 0, -6), 'Head': (10, 0, -4), 'Tail': (-20, 0, 0)},
             {'Ear.L': (-40, 0, -10), 'Ear.R': (-40, 0, 10), 'EarTip.L': (-14, 0, 0), 'EarTip.R': (-14, 0, 0)},
             {'PawCtl.L@': (0, 0.004, 0.014), 'PawCtl.L': (30, 0, 0)})


@clip('Hit', 12, False)
def hit(f):
    if f <= 2: return lerp(SIT, FLINCH, sm(f / 2))
    if f <= 4: return add(FLINCH, {'Chest': (1.5 * wave(f, 2), 0, 0)})
    u = (f - 4) / 8
    return add(lerp(FLINCH, SIT, sm(u)), {'Neck': (3 * math.sin(math.pi * u), 0, 0)})


# ---------------------------------------------------------------- death
@clip('Death', 40, False)
def death(f):
    if f <= 3: return lerp(SIT, FLINCH, sm(f / 3))
    u = sm((f - 3) / 12)                                    # loses balance and rolls onto its right side
    fall = min(1, max(0, (f - 3) / 12)) ** 1.6
    roll = -84 * fall
    limp = sm((f - 12) / 20)
    p = lerp(FLINCH, add(SIT, body(dz=-0.012, pitch=-4)), u)
    p = add(p, {'Root': (0, roll, 0), 'Root@': (0.060 * fall, 0, 0.112 * fall)})
    # legs go slack: hind kick out, front reach forward, upper legs droop towards the ground (root -X)
    hind = both(lambda S: plant('FootCtl.' + S, (0, 0.04 * u, 0.02 * u), 35 * u))
    front = both(lambda S: plant('PawCtl.' + S, (0, -0.03 * u, 0.02 * u), -10 * u))
    p = add({k: v for k, v in p.items() if 'Ctl' not in k}, hind, front)
    p = add(p, {'FootCtl.L@': (-0.03 * limp, 0, -0.01 * limp), 'PawCtl.L@': (-0.03 * limp, 0, 0)})
    p = add(p, {'Neck': (14 * limp, 0, 6 * limp), 'Head': (-6 * limp, 0, 4 * limp), 'Spine': (6 * limp, 0, 0), 'Tail': (10 * limp, 0, 0)},
            ears(rx=-10 * limp, rz=-12 * limp, tip=-8 * limp))
    return p


# ---------------------------------------------------------------- build actions
def build(only=None):
    out = []
    prefs = bpy.context.preferences.edit
    old = prefs.keyframe_new_interpolation_type; prefs.keyframe_new_interpolation_type = 'LINEAR'
    for name, (n, loop, fn, speed, rm) in CLIPS.items():
        if only and name not in only: continue
        act = make_clip(name, [(f, fn(f)) for f in range(n + 1)], loop)
        act['speed'] = speed; act['root_motion'] = rm
        out.append(act)
    prefs.keyframe_new_interpolation_type = old
    return out
