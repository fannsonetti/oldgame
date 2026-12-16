# PRIMAL horse: the game's carcass models, packed from Horse_PS1.blend into Resources/Items the way sheep_items.py does.
#   blender -b Modeling/Horse_PS1.blend --python Modeling/scripts/horse_items.py      (saves the .blend after drop_ears)
# The game draws a whole carcass or a pelt with ONE texture, so the pelt's coat + items_tex slots are packed into one atlas.
#   HorseWhole_PS1 + HorseWholeFur.png, HorseSkinned_PS1 (8 cuts + the HorseSkinned_Hang marker), HorsePelt_PS1 + HorsePeltFur.png
import bpy, os
src = open(r'D:\Vibecoded\OldGame\Modeling\scripts\sheep_items.py').read()
exec(src[:src.index('ONLY = ')].replace("bpy.data.scenes['Sheep']", 'bpy.context.scene'))   # px, fresh, pack, export, export_group


def drop_ears():
    """The ears are islands of their own, which carcass_lib.split leaves floating off the skull (in the Loin cut):
    they come away with the hide, as the mane and tail hair do."""
    import bmesh
    n = 0
    for name in ('HorseSkinned_Loin', 'HorseSkinned_Head'):
        me = bpy.data.objects[name].data; bm = bmesh.new(); bm.from_mesh(me); seen = set(); islands = []
        for v in bm.verts:
            if v in seen: continue
            stack, isl = [v], []; seen.add(v)
            while stack:
                x = stack.pop(); isl.append(x)
                for e in x.link_edges:
                    o = e.other_vert(x)
                    if o not in seen: seen.add(o); stack.append(o)
            islands.append(isl)
        print('ITEMS', name, 'islands', [(len(i), round(min(v.co.y for v in i), 2), round(min(v.co.z for v in i), 2)) for i in islands])
        main = max(islands, key=len)
        ears = [v for i in islands if i is not main and max(v.co.y for v in i) < -1 for v in i]
        n += len(ears); bmesh.ops.delete(bm, geom=ears, context='VERTS'); bm.to_mesh(me); bm.free()
    return n


print('ITEMS ear verts dropped', drop_ears()); bpy.ops.wm.save_mainfile()

whole = fresh('HorseWhole_PS1', bpy.data.objects['HorseWholeCarcass_PS1'])
pack(whole, os.path.join(ITEMS, 'HorseWholeFur.png')); export(whole, os.path.join(ITEMS, 'HorseWhole_PS1.fbx'))
pelt = fresh('HorsePeltItem', bpy.data.objects['HorsePelt_PS1'])
print('ITEMS pelt atlas', pack(pelt, os.path.join(ITEMS, 'HorsePeltFur.png'))); export(pelt, os.path.join(ITEMS, 'HorsePelt_PS1.fbx'))

# cuts in the one model frame, and where the hocks are tied
root = bpy.data.objects['HorseSkinned']; root.location = (0, 0, 0)
for c in root.children: c.location = (0, 0, 0)
w = bpy.data.objects['HorseWholeCarcass_PS1']; pts = []
for v in w.data.vertices:
    g = {w.vertex_groups[x.group].name.split('.')[0]: x.weight for x in v.groups}
    if min(g.get('Shin', 0), g.get('HindCannon', 0)) > .3: pts.append(v.co)
hang = bpy.data.objects.new('HorseSkinned_Hang', None); COLL.objects.link(hang); hang.parent = root
hang.location = (0, sum(p.y for p in pts) / len(pts), sum(p.z for p in pts) / len(pts))
print('ITEMS hang', tuple(hang.location), len(pts))
export_group(root, os.path.join(ITEMS, 'HorseSkinned_PS1.fbx'))
for c in root.children:
    if c.type == 'MESH':
        ys = [v.co.y for v in c.data.vertices]; print('ITEMS', c.name, round(min(ys), 2), round(max(ys), 2))
        assert c.name != 'HorseSkinned_Loin' or min(ys) > -.2, 'ears still in the loin'
