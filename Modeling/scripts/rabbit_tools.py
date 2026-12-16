# review helpers: show(action), ground(action) -> per-frame lowest vertex z
import bpy
sc = bpy.data.scenes['Rabbit']; ob = bpy.data.objects['Rabbit']


def show(name):
    rig = bpy.data.objects['Rabbit_Rig']; a = bpy.data.actions[name]
    rig.animation_data.action = a
    if hasattr(rig.animation_data, 'action_slot') and a.slots: rig.animation_data.action_slot = a.slots[0]
    sc.frame_start, sc.frame_end = int(a.frame_range[0]), int(a.frame_range[1])


def ground(name):
    show(name); a = bpy.data.actions[name]; mins = []
    for f in range(int(a.frame_range[0]), int(a.frame_range[1]) + 1):
        sc.frame_set(f); dg = bpy.context.evaluated_depsgraph_get(); e = ob.evaluated_get(dg); me = e.to_mesh()
        mins.append(round(min((ob.matrix_world @ v.co).z for v in me.vertices), 3)); e.to_mesh_clear()
    return mins
