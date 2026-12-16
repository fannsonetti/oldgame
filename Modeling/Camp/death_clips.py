"""Death lead-ins for the rabbit and wolf: the killing blow lands, the legs give, the body starts over onto its right side,
and the game's ragdoll takes over mid-fall (Animal.Collapse inherits the motion the clip had), so the carcass comes
to rest on whatever ground is under it. exec() inside the live Blender after camp_lib / items_lib / carcass_lib.

Authored on the appended rig copies (Src_<A>_Rig) and exported animation-only to Assets/Art/Wildlife/<A>/<A>_DeathFall.fbx,
so the living animals' own files are never touched. Bone paths match theirs (<A>_Rig/Root/...), so the clip drives them as is.
24 fps like the other wildlife clips; baked keys from key poses (clamped easing, no overshoot); in place, the Root bone
drops so the lowest point of the body stays on the ground (z = 0) until the ragdoll takes over.

Pose spec, armature axes (front -Y, up +Z, +X the animal's left), degrees relative to the rest pose:
(pitch, yaw, roll) about X, Z, Y. Pitch + drops a forward bone's tip / swings a hanging leg's lower end back;
roll + tips the top toward the left, so the body falls onto its right side with roll -.
Reference: footage of shot deer and dogs collapsing: the head jerks, the legs fold (hind first), the body drops and
rolls onto one side under its own weight; no theatrical stagger.
"""
from mathutils import Euler
FPS = 24

DEATH = {
    'Wolf': dict(frames=18, handoff=13, keys=[
        # standing, as the idle starts
        (0, {}),
        # struck: head snaps up and back, ears pin, back hunches, hind legs brace under
        (3, {'Neck': (-7, 0, 0), 'Head': (-3, 0, 0), 'Spine': (-5, 0, 0), 'Chest': (-3, 0, 0),
             'Ear.L': (-40, 0, 0), 'Ear.R': (-40, 0, 0), 'Tail1': (-10, 0, 0), 'Jaw': (6, 0, 0),
             'Thigh.L': (-6, 0, 0), 'Thigh.R': (-6, 0, 0)}),
        # legs give: stifles and elbows fold, the hips sink first, the body starts rolling right, head begins to droop
        (8, {'root': (4, 0, -14), 'Neck': (2, 0, 0), 'Head': (8, 0, 0), 'Spine': (2, 0, -3), 'Chest': (0, 0, -3), 'Jaw': (10, 0, 0),
             'Ear.L': (-25, 0, 0), 'Ear.R': (-25, 0, 0), 'Tail1': (-4, 0, 0), 'Tail2': (6, 0, 0),
             'Thigh.L': (-32, 0, 6), 'Shin.L': (48, 0, 0), 'Foot.L': (-20, 0, 0), 'Thigh.R': (-38, 0, -4), 'Shin.R': (56, 0, 0), 'Foot.R': (-24, 0, 0),
             'UpperArm.L': (18, 0, 6), 'Forearm.L': (-30, 0, 0), 'Paw.L': (10, 0, 0), 'UpperArm.R': (24, 0, -4), 'Forearm.R': (-40, 0, 0), 'Paw.R': (14, 0, 0)}),
        # going over (the ragdoll takes it from here): rolled well onto the right side, right legs crumpled under,
        # left legs lifting slack, head falling toward the ground, jaw hanging
        (13, {'root': (6, 0, -40), 'Neck': (14, 0, -6), 'Head': (14, 0, -4), 'Spine': (3, 0, -5), 'Chest': (2, 0, -5), 'Jaw': (16, 0, 0),
              'Ear.L': (-12, 0, 0), 'Ear.R': (-12, 0, 0), 'Tail1': (4, 0, 0), 'Tail2': (10, 0, 0),
              'Thigh.L': (-20, 0, 18), 'Shin.L': (36, 0, 0), 'Foot.L': (-10, 0, 0), 'Thigh.R': (-44, 0, -6), 'Shin.R': (64, 0, 0), 'Foot.R': (-26, 0, 0),
              'UpperArm.L': (10, 0, 16), 'Forearm.L': (-18, 0, 0), 'Paw.L': (8, 0, 0), 'UpperArm.R': (30, 0, -6), 'Forearm.R': (-48, 0, 0), 'Paw.R': (16, 0, 0)}),
        # the clip carries on in case physics is off: nearly on its side
        (18, {'root': (6, 0, -62), 'Neck': (18, 0, -8), 'Head': (12, 0, -6), 'Spine': (3, 0, -6), 'Chest': (2, 0, -6), 'Jaw': (18, 0, 0),
              'Ear.L': (-8, 0, 0), 'Ear.R': (-8, 0, 0), 'Tail1': (8, 0, 0), 'Tail2': (12, 0, 0),
              'Thigh.L': (-16, 0, 24), 'Shin.L': (30, 0, 0), 'Foot.L': (-8, 0, 0), 'Thigh.R': (-40, 0, -4), 'Shin.R': (58, 0, 0), 'Foot.R': (-22, 0, 0),
              'UpperArm.L': (8, 0, 22), 'Forearm.L': (-14, 0, 0), 'Paw.L': (6, 0, 0), 'UpperArm.R': (28, 0, -4), 'Forearm.R': (-44, 0, 0), 'Paw.R': (14, 0, 0)}),
    ]),
    'Rabbit': dict(frames=12, handoff=9, keys=[
        (0, {}),
        # struck: head jerks up, ears snap back flat, the body stiffens upright
        (2, {'Neck': (-14, 0, 0), 'Head': (-8, 0, 0), 'Spine': (-6, 0, 0), 'Ear.L': (-35, 0, 0), 'Ear.R': (-35, 0, 0),
             'EarTip.L': (-10, 0, 0), 'EarTip.R': (-10, 0, 0), 'Tail': (-15, 0, 0)}),
        # the death kick: hind legs shoot out behind, forelegs reach, the body pitches forward and tips right
        (6, {'root': (10, 0, -24), 'Neck': (-4, 0, 0), 'Head': (4, 0, 0), 'Spine': (4, 0, -4), 'Ear.L': (-30, 0, 6), 'Ear.R': (-30, 0, -6),
             'Thigh.L': (34, 0, 6), 'Shin.L': (14, 0, 0), 'Foot.L': (18, 0, 0), 'Thigh.R': (30, 0, -4), 'Shin.R': (12, 0, 0), 'Foot.R': (16, 0, 0),
             'UpperArm.L': (-26, 0, 6), 'Forearm.L': (-10, 0, 0), 'UpperArm.R': (-22, 0, -4), 'Forearm.R': (-8, 0, 0)}),
        # over on its right side (the ragdoll takes it from here): limbs going slack, head lolling, ears loose
        (9, {'root': (8, 0, -58), 'Neck': (10, 0, -6), 'Head': (10, 0, -4), 'Spine': (6, 0, -6), 'Ear.L': (-20, 0, 10), 'Ear.R': (-20, 0, -4),
             'Thigh.L': (24, 0, 12), 'Shin.L': (8, 0, 0), 'Foot.L': (10, 0, 0), 'Thigh.R': (20, 0, -2), 'Shin.R': (10, 0, 0), 'Foot.R': (12, 0, 0),
             'UpperArm.L': (-14, 0, 14), 'Forearm.L': (-4, 0, 0), 'UpperArm.R': (-10, 0, -2), 'Forearm.R': (-6, 0, 0), 'Tail': (6, 0, 0)}),
        (12, {'root': (6, 0, -80), 'Neck': (14, 0, -8), 'Head': (12, 0, -6), 'Spine': (6, 0, -6), 'Ear.L': (-14, 0, 12), 'Ear.R': (-14, 0, -4),
              'Thigh.L': (18, 0, 16), 'Shin.L': (6, 0, 0), 'Foot.L': (8, 0, 0), 'Thigh.R': (18, 0, -2), 'Shin.R': (10, 0, 0), 'Foot.R': (10, 0, 0),
              'UpperArm.L': (-10, 0, 18), 'Forearm.L': (-2, 0, 0), 'UpperArm.R': (-8, 0, -2), 'Forearm.R': (-6, 0, 0), 'Tail': (8, 0, 0)}),
    ]),
}


def _ease(keys, f):
    """Clamped cubic between key poses: smoothstep per span, so every channel eases in and out with no overshoot."""
    for (f0, a), (f1, b) in zip(keys, keys[1:]):
        if f0 <= f <= f1:
            t = (f - f0) / (f1 - f0); s = t * t * (3 - 2 * t)
            names = set(a) | set(b)
            return {n: tuple(x + (y - x) * s for x, y in zip(a.get(n, (0, 0, 0)), b.get(n, (0, 0, 0)))) for n in names}
    return dict(keys[-1][1])


def _local(rig, bone, pyr):
    rest = rig.data.bones[bone].matrix_local.to_quaternion()
    q = Euler([math.radians(v) for v in (pyr[0], pyr[2], pyr[1])], 'XYZ').to_quaternion()
    return rest.inverted() @ q @ rest


def author(animal):
    """Bakes <A>_DeathFall onto Src_<A>_Rig (FK on the deform bones; the copy's IK is muted) and returns the action."""
    rig = bpy.data.objects['Src_%s_Rig' % animal]; spec = DEATH[animal]
    for pb in rig.pose.bones:
        for c in pb.constraints: c.mute = True
        pb.rotation_mode = 'QUATERNION'; pb.rotation_quaternion = (1, 0, 0, 0); pb.location = (0, 0, 0)
    ad = rig.animation_data or rig.animation_data_create()
    name = animal + '_DeathFall'; old = bpy.data.actions.get(name)
    if old: bpy.data.actions.remove(old)
    act = bpy.data.actions.new(name); act.use_fake_user = True; ad.action = act
    deform = [b.name for b in rig.data.bones if b.use_deform]
    prev = {}
    for f in range(spec['frames'] + 1):
        p = _ease(spec['keys'], f)
        for b in deform:
            pb = rig.pose.bones[b]
            q = _local(rig, b, p.get('root' if b == 'Root' else b, (0, 0, 0)))
            if b in prev and prev[b].dot(q) < 0: q = -q   # hemisphere-continuous
            prev[b] = q; pb.rotation_quaternion = q; pb.location = (0, 0, 0)
        bpy.context.view_layer.update()
        # the body stays on the ground: drop the Root so the lowest bone point sits at z = 0
        M = rig.matrix_world
        low = min(min((M @ pb.head).z, (M @ pb.tail).z) for pb in rig.pose.bones if pb.bone.use_deform) - M.translation.z
        root = rig.pose.bones['Root']
        root.location = rig.data.bones['Root'].matrix_local.to_3x3().inverted() @ Vector((0, 0, -low))
        for b in deform:
            pb = rig.pose.bones[b]
            pb.keyframe_insert('rotation_quaternion', frame=f, group=b)
            if b == 'Root': pb.keyframe_insert('location', frame=f, group=b)
    act['handoff'] = spec['handoff'] / FPS   # seconds into the clip at which the ragdoll takes over
    return act


def export(animal):
    """Animation-only FBX: the rig copy named as the living rig, deform bones, this one action."""
    rig = bpy.data.objects['Src_%s_Rig' % animal]; act = bpy.data.actions[animal + '_DeathFall']
    rig.animation_data.action = act
    if hasattr(rig.animation_data, 'action_slot') and act.slots: rig.animation_data.action_slot = act.slots[0]
    old_name, loc = rig.name, rig.location.copy(); rig.name = animal + '_Rig'; rig.location = (0, 0, 0)
    sc = bpy.context.scene; fps, fr = sc.render.fps, (sc.frame_start, sc.frame_end)
    sc.render.fps = FPS; sc.frame_start, sc.frame_end = 0, DEATH[animal]['frames']
    bpy.ops.object.select_all(action='DESELECT'); rig.select_set(True); bpy.context.view_layer.objects.active = rig
    path = r'D:\Vibecoded\OldGame\Assets\Art\Wildlife\%s\%s_DeathFall.fbx' % (animal, animal)
    try:
        bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE'}, apply_scale_options='FBX_SCALE_ALL',
                                 add_leaf_bones=False, use_armature_deform_only=True, bake_anim=True, bake_anim_use_nla_strips=False,
                                 bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0)
    finally:
        rig.name = old_name; rig.location = loc; sc.render.fps = fps; sc.frame_start, sc.frame_end = fr
    return path
