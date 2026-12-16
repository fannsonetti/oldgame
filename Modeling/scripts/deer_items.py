# PRIMAL white-tailed deer: the game's carcass and item models, packed from Deer_PS1.blend into Resources/Items (as horse_items.py).
#   blender -b Modeling/Deer_PS1.blend --python Modeling/scripts/deer_items.py      (the .blend is not saved)
# Per sex: <Sex>Whole_PS1 + <Sex>WholeFur.png (the stag's wears its antlers: they come off with the hide), <Sex>Skinned_PS1
# (8 cuts + Hang marker), <Sex>Pelt_PS1 + <Sex>PeltFur.png. And Antler_PS1 + DeerAntler.png, one antler.
import bpy, os, shutil
src = open(r'D:\Vibecoded\OldGame\Modeling\scripts\sheep_items.py').read()
exec(src[:src.index('ONLY = ')].replace("bpy.data.scenes['Sheep']", 'bpy.context.scene'))   # px, fresh, pack, export, export_group
DEER = r'D:\Vibecoded\OldGame\Modeling\Deer'
bpy.context.view_layer.update()

for sex in ('Stag', 'Doe'):
    source = bpy.data.objects[sex + 'WholeCarcass_PS1']; source.location = (0, 0, 0)
    bpy.context.view_layer.update()
    whole = fresh(sex + 'Whole_PS1', source); horns = []
    for c in source.children:
        a = fresh('_' + c.name, c); a.data.transform(c.matrix_basis); horns.append(a)
    assert len(horns) == (2 if sex == 'Stag' else 0)
    if horns:
        with bpy.context.temp_override(active_object=whole, object=whole, selected_editable_objects=[whole] + horns, selected_objects=[whole] + horns): bpy.ops.object.join()
    used = {p.material_index for p in whole.data.polygons}; print('ITEMS', whole.name, [m.name for m in whole.data.materials], used, [round(x, 2) for x in whole.dimensions])
    print('ITEMS', pack(whole, os.path.join(ITEMS, sex + 'WholeFur.png'))); export(whole, os.path.join(ITEMS, sex + 'Whole_PS1.fbx'))
    pelt = fresh(sex + 'PeltItem', bpy.data.objects[sex + 'Pelt_PS1'])
    print('ITEMS pelt', [m.name for m in pelt.data.materials], pack(pelt, os.path.join(ITEMS, sex + 'PeltFur.png'))); export(pelt, os.path.join(ITEMS, sex + 'Pelt_PS1.fbx'))
    root = bpy.data.objects[sex + 'Skinned']; root.location = (0, 0, 0)
    for c in root.children:
        if c.type == 'MESH': c.location = (0, 0, 0)
    export_group(root, os.path.join(ITEMS, sex + 'Skinned_PS1.fbx'))
    for c in root.children: print('ITEMS', c.name, [round(x, 2) for x in c.dimensions], tuple(round(x, 2) for x in c.location))

antler = fresh('AntlerItem', bpy.data.objects['Antler_L']); export(antler, os.path.join(ITEMS, 'Antler_PS1.fbx'))
shutil.copyfile(DEER + r'\deer_antler.png', os.path.join(ITEMS, 'DeerAntler.png')); print('ITEMS antler', [round(x, 2) for x in antler.dimensions])
