# Rebuilds the living chicken in Modeling/Chicken_PS1.blend: both meshes, the rig, both textures.
# exec() inside Blender with Chicken_PS1.blend open. Clips: chicken_clips.py afterwards.
import bpy
DIR = r'D:\Vibecoded\OldGame\Modeling\scripts\\'
sc = bpy.data.scenes['Chicken']
rig = bpy.data.objects.get('Chicken_Rig')
if rig and rig.animation_data: rig.animation_data.action = None
exec(open(DIR + 'chicken_build.py').read())
for nm, opt in (('Chicken_Hen', HEN), ('Chicken_Rooster', ROOSTER)):
    apply_fluff(build(nm, opt, sc))
exec(open(DIR + 'chicken_rig.py').read())
exec(open(DIR + 'chicken_paint.py').read())
for o in bpy.data.objects: o.hide_set(False)
paint_mesh(bpy.data.objects['Chicken_Hen'], 'chicken_hen_tex')
paint_mesh(bpy.data.objects['Chicken_Rooster'], 'chicken_rooster_tex')
