# Headless rebuild of the chicken carcass set (Blender may be in use by another session):
#   blender -b Modeling/Chicken_PS1.blend --python Modeling/Camp/chicken_carcass_run.py
import bpy
exec(open(r'D:\Vibecoded\OldGame\Modeling\Camp\chicken_carcass.py').read())
build(do_export=True)
bpy.ops.wm.save_mainfile()
print('SAVED', bpy.data.filepath)
