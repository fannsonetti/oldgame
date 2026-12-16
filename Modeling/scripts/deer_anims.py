"""White-tailed deer clips (30 fps, in place), baked to FK keys on Stag_Rig and Doe_Rig. Headless:

  blender -b Modeling/Deer_PS1.blend --python Modeling/scripts/deer_anims.py -- [--rig] [--save] [--export] [--sheet DIR f=.. v=..] [sex=Doe] [clips]

--rig builds the skinned meshes and rigs first (deer_lib.build_rig). The pose format, leg solver, baking and checks are
horse_anims.py's, loaded from its source; this file holds only what a deer does. Pose offsets (pel, foot dx dy dz) are in
units of BODY_SCALE metres, gait numbers in stag metres; the doe uses the same clips at .875.

References (rules, section 0): Muybridge's deer and antelope plates; field descriptions of white-tails: walk in lateral
sequence; flight is a bounding gallop, both hinds thrown past the fores, long gathered float, tail flagged straight up with
the white side showing; alarm is a stock-still high neck and a foreleg stamp; ruminants lie down knees first and rise HIND end first
(the horse does the opposite).

Timing for the game: Hit 16 frames; Death 40, ragdoll may take over at frame 11; Alert stamps at frames 40 and 52.
"""
import bpy, os, sys
HERE = r'D:\Vibecoded\OldGame\Modeling\scripts'
sys.path.insert(0, HERE)
_src = open(HERE + r'\horse_anims.py', encoding='utf8').read(); _src = _src[:_src.rindex('\nmain()')]
for a, b in (("'Horse_Rig|'", "NAME + '_Rig|'"), ("['Horse_Rig']", "[NAME + '_Rig']"), ("['Horse']", '[NAME]'), ("('Saddle', 'Bit')", 'SOCKETS'),
             ("for o in (self.ob, self.mesh): o.hide", "for o in [self.ob, self.mesh] + [a for a in self.ob.children if a.parent_type == 'BONE']: o.hide"),
             # a deer's elbow lies higher against the chest: on buckling forelegs it kneels sooner, or the elbow would fold above the shoulder
             ("buckle = pose(gather, pel=(0, -.02, -.17), Pelvis=6, Chest=6, Neck1=34, FL=foot('FL', dy=.10, heel=46, pastern=44, bend=52, scap=4), FR=foot('FR', dy=.08, heel=46, pastern=44, bend=52, scap=3))",
              "buckle = pose(gather, pel=(0, -.02, -.12), Pelvis=5, Chest=4, Neck1=34, FL=foot('FL', dy=.12, heel=52, pastern=48, bend=84, scap=4), FR=foot('FR', dy=.10, heel=52, pastern=48, bend=84, scap=3))"),
             ("o not in (self.mesh, g)", "o not in (self.mesh, g) and not (NAME == 'Stag' and o.name.startswith('Antler'))")):
    assert a in _src, a
    _src = _src.replace(a, b)
NAME, SOCKETS = 'Stag', ()
exec(compile(_src, 'horse_anims.py (deer)', 'exec'))

BODY_SCALE = .72
BODY = [b for b in BODY if b != 'Tail3']          # poses may still name Tail3; the deer has no such bone
_Rig = Rig


class Rig(_Rig):
    def __init__(self):
        super().__init__(); self.k = .875 if NAME == 'Doe' else 1.; self.s = BODY_SCALE * self.k
        self.FLOOR = tuple(h * self.s for h in _Rig.FLOOR)
    def body(self, p): super().body(dict(p, pel=tuple(c * self.s for c in p['pel'])))
    def apply(self, sampled, f, prev):
        p, *rest = sampled if isinstance(sampled, tuple) else (sampled,)
        p = dict(p, **{k: (p[k][0],) + tuple(c * self.s for c in p[k][1:4]) + p[k][4:] for k in LEGS})
        return super().apply((p, *rest) if rest else p, f, prev)


def antlers_low(rig, name):
    """Lowest point of the stag's antlers over a clip (the body's own check does not see them)."""
    low = (9, 0); rig.play(name)
    for f in range(CLIPS[name][0] + 1):
        bpy.context.scene.frame_set(f); bpy.context.view_layer.update()
        low = min([low] + [((a.matrix_world @ v.co).z, f) for a in (bpy.data.objects['Antler_L'], bpy.data.objects['Antler_R']) for v in a.data.vertices])
    rig.ob.animation_data.action = None; print('      antlers low %+.3f@%d' % low)


def sized(g, k): return dict(g, speed=g['speed'] * k, legs={n: (t, d, c * k, x) for n, (t, d, c, x) in g['legs'].items()})


# ---------------------------------------------------------------- gaits
WALK = dict(n=30, speed=.95, heel=40, sink=8, scap=8, lift=18, legs={
    'HL': (0., .58, -.07, 30), 'FL': (.25, .58, -.08, 70), 'HR': (.5, .58, -.07, 30), 'FR': (.75, .58, -.08, 70)})
RUN = dict(n=15, speed=7., heel=54, sink=20, scap=13, lift=34, legs={          # fores land, then the hinds overreach them and throw it
    'FL': (0., 3/15, -.02, 104), 'FR': (2/15, 3/15, -.02, 104), 'HL': (6/15, 3/15, -.10, 34), 'HR': (7/15, 3/15, -.10, 34)})
WALK_INJ = dict(n=32, speed=.65, heel=28, sink=6, scap=6, lift=14, legs={
    'HL': (0., .66, -.05, 30), 'FL': (.25, .70, -.06, 64), 'HR': (.5, .66, -.05, 30), 'FR': (.80, .44, -.08, 70)})
RUN_INJ = dict(n=18, speed=3.2, heel=40, sink=12, scap=9, lift=24, legs={
    'HL': (0., 6/18, -.07, 28), 'HR': (4/18, 6/18, -.07, 28), 'FL': (5/18, 6/18, -.04, 88), 'FR': (10/18, 4/18, -.04, 92)})


def walk_body(u):
    # "picks its feet up and sets them down with care; neck carried up and forward, a small nod as each fore lands; tail hangs"
    hind, fore = wave(u, .30, 2), wave(u, .55, 2); side, fs = wave(u, .30), wave(u, .55)
    return pose(pel=(.012 * side, 0, -.048 + .009 * hind), Pelvis=(.8 * hind - .8 * fore, -2.2 * wave(u, 0), -2 * side),
                Spine=(0, 1.3 * wave(u, 0), 1.2 * side), Chest=(0, wave(u, .02), .8 * side - fs),
                Neck1=(16 + 3.2 * wave(u, .31, 2), wave(u, .5), 0), Neck2=(5 + 1.2 * wave(u, .34, 2), 0, 0),
                Head=(-12 - 2.6 * wave(u, .33, 2), -.8 * wave(u, .5), 0), Ear_L=3 * wave(u, .35, 2), Ear_R=-3 * wave(u, .35, 2),
                Tail1=(2 + 2 * wave(u, .4, 2), 0, 4 * wave(u, .45)), Tail2=(1, 0, 5 * wave(u, .55)))

def run_body(u):
    # "fores take the landing and pole-vault over; the back rounds and the hinds swing in past them; hinds drive, the back opens
    #  and the forehand is thrown up into a long float, neck up, tail flagged"
    gather = wave(u, .42); air = cyc(u, .835, .22); land = wave(u, .10)
    return pose(pel=(0, .02 * wave(u, .5), -.115 + .13 * air), Pelvis=(-6 * gather - 8 * air, 0, 1.2 * wave(u, .1)),
                Spine=(6 * gather, 0, 0), Chest=(3 * land + 1.5 * gather, 0, -wave(u, .1)), Neck1=(8 + 7 * land, 0, 0), Neck2=(2 + 2 * land, 0, 0),
                Head=(-5 - 6 * land, 0, 0), Ear_L=-16, Ear_R=-16, Tail1=(142 + 10 * air, 0, 5 * wave(u, .2)), Tail2=(14 - 9 * wave(u, .95), 0, 7 * wave(u, .35)))

def walk_inj_body(u):
    # "the head is thrown up as the sore right fore takes weight and drops onto the sound left; tail clamped"
    sore, sound = cyc(u, .95, .30), cyc(u, .45, .34); hind = wave(u, .33, 2); side = wave(u, .33)
    return pose(pel=(.012 * side + .006, 0, -.034 + .007 * hind - .012 * sound + .008 * sore), Pelvis=(.6 * hind, -1.6 * wave(u, 0), -1.6 * side),
                Spine=(0, wave(u, 0), side), Chest=(1.6 * sound - 1.6 * sore, .8 * wave(u, 0), 1.5 * sound - .8 * sore),
                Neck1=(26 + 9 * sound - 9 * sore, 0, 0), Neck2=(6 + 2 * sound - 2 * sore, 0, 0), Head=(-12 - 5 * sound + 4 * sore, 0, 0), Ear_L=-14, Ear_R=-14,
                Tail1=(-6, 0, 2 * wave(u, .45)), Tail2=(-4, 0, 3 * wave(u, .55)))

def run_inj_body(u):
    sore, sound = cyc(u, .67, .28), cyc(u, .44, .30); g = wave(u, .02)
    return pose(pel=(.006, 0, -.088 + .022 * wave(u, .88)), Pelvis=(-3.2 * wave(u, .15) - 2 * g, 0, 1.5 * wave(u, .15)), Spine=(3 * g, 0, 0),
                Chest=(1.2 * sound, 0, 1.2 * sound - sore), Neck1=(20 + 8 * sound - 8 * sore, 0, 0), Neck2=5, Head=(-12 - 5 * sound + 5 * sore, 0, 0),
                Ear_L=-18, Ear_R=-18, Tail1=34 - 5 * wave(u, .9), Tail2=6 - 4 * wave(u, .05))


# ---------------------------------------------------------------- standing
def idle(f):        # 5 s: "square, neck up and easy, two breaths, a glance left, each ear swivels on its own, two quick tail flicks"
    u = f / 150; look = math.sin(2 * math.pi * u); sw = blip(u, .62, .10); flick = lambda at: math.sin(8 * math.pi * (u - at)) * sw
    return add(breathe(STAND, math.sin(4 * math.pi * u)), pel=(.006 * look, 0, -.004 + .004 * wave(u)), Pelvis=(0, 0, -.6 * look), Chest=(0, 0, .4 * look),
               Neck1=(3 + 1.5 * wave(u, .35), 5 * look, 0), Neck2=(1, 4 * look, 0), Head=(-2 - 1.5 * wave(u, .4), 5 * look, 1.5 * look),
               Ear_L=(0, 20 * blip(u, .3, .07), 0), Ear_R=(0, -24 * blip(u, .78, .06), 0), Tail1=(2 + 10 * sw, 0, 12 * flick(.49)), Tail2=(0, 0, 14 * flick(.51)))

# "left fore a step ahead, forehand low, neck down, muzzle in the grass"
GRAZE = pose(pel=(0, -.015, -.055), Pelvis=2, Spine=2, Chest=8, Neck1=78, Neck2=10, Head=-28, Ear_L=-4, Ear_R=-4, Tail1=2, FL=foot('FL', dy=-.26, scap=-9))

# "stock still, weight forward, neck straight up, ears cupped at the danger, tail half raised; then one forefoot stamps twice"
ALERT = pose(pel=(0, -.012, .002), Pelvis=-.8, Chest=-2, Neck1=-14, Neck2=-5, Head=17, Ear_L=10, Ear_R=10, Tail1=38, Tail2=8)
def alert_keys():
    raised = lambda: pose(ALERT, pel=(-.008, -.008, 0), FL=foot('FL', dy=-.05, dz=.13, heel=20, pastern=30, bend=58, scap=-5))
    still = lambda s=0, e=0: add(ALERT, Neck1=(0, 1.2 * s, 0), Head=(0, 2 * s, 0), Ear_L=(0, e, 0), Spine=(-.3 * s, 0, 0), Chest=(.3 * s, 0, 0))
    return [(0, still()), (16, still(1)), (30, still(0)), (36, raised()), (40, still()), (44, still()), (48, raised()), (52, still()), (68, still(-1, 16)), (80, still(-.6)), (90, still())]

def hit_keys():     # "the back hunches, it drops on its hocks and shies from the blow, head flung up; gathers itself"
    s = idle(0)
    flinch = pose(pel=(.03, .05, -.075), Pelvis=(-6, 0, -4), Spine=6, Chest=(-3, 4, 0), Neck1=(-10, 9, 0), Neck2=(-4, 5, 0), Head=(12, 6, 5), Ear_L=-24, Ear_R=-24,
                  Tail1=30, Tail2=8, FR=foot('FR', dy=-.04, dz=.10, heel=30, pastern=34, bend=52, scap=-3))
    return [(0, s), (4, flinch), (9, pose(mix(flinch, s, .6), pel=(.006, .014, -.04), Neck1=6, Neck2=3, Head=-2, FR=foot('FR'))), (16, s)]


# ---------------------------------------------------------------- down
REST = pose(pel=(0, 0, -.665), Pelvis=(-1, 0, -8), Spine=(0, 0, 3), Chest=(0, 0, 4), Neck1=4, Neck2=1, Head=-3, Tail1=20, Tail2=12,
            FL=fold('FL', 5, -14, -32, -74, 78, 92, 105), FR=fold('FR', 5, -14, -32, -74, 78, 92, 105),
            HL=fold('HL', 6, -35, 14, -70, -42, -28), HR=fold('HR', -6, -35, 14, -70, -42, -28))

def stand_up_keys():
    # "the neck dips and swings forward, the haunches heave up first while it still kneels, then one forefoot is planted, then the other"
    L = lie_down_keys(); key = dict(L); gather, buckle, kneel, low, sink = (key[f] for f in (16, 28, 40, 49, 59)); s = idle(0)
    rock = add(REST, pel=(0, -.03, .01), Neck1=14, Head=-4)
    heave = pose(kneel, Pelvis=11, Neck1=30, pel=(0, -.05, -.25)); one = pose(buckle, pel=(0, -.02, -.14), Pelvis=5, Chest=1, Neck1=20, Neck2=3, Head=-4, FL=foot('FL', dy=-.26, scap=-8))
    reach = pose(mix(heave, one, .6), FL=foot('FL', dy=-.20, dz=.09, heel=20, pastern=30, bend=70, scap=-7))
    both = pose(gather, pel=(0, -.01, -.06), Neck1=16, Neck2=3, Head=-5, FL=foot('FL', dy=-.26, scap=-8), FR=foot('FR', dy=.04, scap=2))
    sq = {k: foot(k) for k in LEGS}; mid = lambda k, dy: foot(k, dy=dy, dz=.055, heel=18, pastern=20, bend=28 if k[0] == 'F' else 0, scap=0)
    at = lambda t, **legs: dict(mix(both, s, t), **legs)
    return [(0, rest(0)), (9, rock), (18, sink), (26, low), (35, heave), (42, reach), (49, one), (56, both), (62, at(.3, HL=both['HL'], HR=both['HR'], FR=both['FR'], FL=mid('FL', -.08))),
            (68, at(.45, HL=both['HL'], HR=both['HR'], FR=both['FR'], FL=sq['FL'])), (73, at(.6, HL=mid('HL', -.08), HR=both['HR'], FR=sq['FR'], FL=sq['FL'])),
            (78, at(.75, HL=sq['HL'], HR=both['HR'], FR=sq['FR'], FL=sq['FL'])), (83, at(.9, HL=sq['HL'], HR=mid('HR', -.06), FR=sq['FR'], FL=sq['FL'])), (88, s)]

SIDE = pose(SIDE, pel=(-.10, .02, -.80), Neck1=(22, -15, -2), Neck2=(6, -8, -2), Head=(-10, 8, -3), Ear_R=(0, 0, 50), Tail1=8, Tail2=(6, 6, 0))
def side_for(sex):
    """The stag cannot lay its cheek flat: the lower antler props the head, chin tucked, so it lies on the beam."""
    return SIDE if sex == 'Doe' else pose(SIDE, Neck1=(12, -14, 2), Neck2=(6, -8, 2), Head=(-12, 8, 4))

def clips():
    return {'Idle': (150, True, idle), 'Walk': (30, True, gait(WALK, walk_body)), 'Run': (15, True, gait(RUN, run_body)),
            'Graze': (246, True, graze_keys), 'Alert': (90, True, alert_keys), 'Hit': (16, False, hit_keys), 'Death': (40, False, death_keys),
            'LieDown': (78, False, lie_down_keys), 'Rest': (150, True, rest), 'StandUp': (88, False, stand_up_keys),
            'WalkInjured': (32, True, gait(WALK_INJ, walk_inj_body)), 'RunInjured': (18, True, gait(RUN_INJ, run_inj_body)),
            'Collapse': (76, False, collapse_keys), 'DownedIdle': (150, True, downed_idle)}

SEAMS = [(a, fa if a != 'StandUp' or not fa else 88, b, fb) for a, fa, b, fb in SEAMS if a != 'Hit'] + [('Hit', 0, 'Idle', 0), ('Hit', 16, 'Idle', 0)]
ZOOM[:] = [float(x) for x in next((a[2:].split(',') for a in ARGS if a.startswith('z=')), (0, -.25, .62, 2.3))]


def main():
    global NAME, SOCKETS, WALK, RUN, WALK_INJ, RUN_INJ, GAITS, CLIPS, SIDE
    opt = lambda k: next((a[len(k) + 1:].split(',') for a in ARGS if a.startswith(k + '=')), None); sc = bpy.context.scene; sc.render.fps = FPS; sc.render.fps_base = 1
    base = (WALK, RUN, WALK_INJ, RUN_INJ); lying = SIDE; sexes = opt('sex') or ['Stag', 'Doe']
    if '--rig' in ARGS:
        import deer_lib as D
        for s in sexes: D.build_rig(s)
    for NAME in sexes:
        k = .875 if NAME == 'Doe' else 1.; SOCKETS = ('Antler.L', 'Antler.R') if NAME == 'Stag' else ()
        WALK, RUN, WALK_INJ, RUN_INJ = (sized(g, k) for g in base); GAITS = {'Walk': WALK, 'Run': RUN, 'WalkInjured': WALK_INJ, 'RunInjured': RUN_INJ}
        SIDE = lying; SIDE = side_for(NAME); CLIPS = clips(); names = [a for a in ARGS if a in CLIPS] or list(CLIPS)
        rig = Rig(); rig.ob.location = (0, 0, 0); print('=====', NAME)
        for n in names: rig.reset(); rig.bake(n); rig.reset(); rig.check(n); NAME == 'Stag' and antlers_low(rig, n)
        if names == list(CLIPS):
            for s in SEAMS + [(n, 0, n, c[0]) for n, c in CLIPS.items() if c[1]]: rig.seam(*s)
        rig.reset(); sc.frame_start, sc.frame_end = 0, 150; sc.frame_set(0)
        if '--export' in ARGS: rig.export(ROOT + r'\Deer\%s_Rigged.fbx' % NAME)
        if '--sheet' in ARGS:
            out = ARGS[ARGS.index('--sheet') + 1] + '\\' + NAME; os.makedirs(out, exist_ok=True)
            for n in names: rig.sheet(n, out, opt('f') and [int(x) for x in opt('f')], [VIEWS[x] for x in opt('v') or ['side']])
        rig.ob.location = (0, 0, 0) if NAME == 'Stag' else (1.2, 0, 0)
    if '--butcher' in ARGS:
        import deer_lib as D
        for i, s in enumerate(sexes):
            made = D.butcher(s); D.export_butchery(s, made); bpy.data.objects[s + '_Rig'].location = (1.2 * i, 0, 0)
            for j, o in enumerate(made[1:]): o.location = (2.4 + 1.2 * j, 2.2 * i, 0)
    if '--save' in ARGS:
        for o in [o for o in bpy.data.objects if o.name in ('_ground', '_cam')]: bpy.data.objects.remove(o)
        bpy.context.preferences.filepaths.save_version = 0; bpy.ops.wm.save_mainfile(); print('SAVED')


if __name__ == '__main__': main()
