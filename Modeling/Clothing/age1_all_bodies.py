"""Fits the four Age I sets (fiber, hide, wood, fur) to the four bodies that have none yet, using each set's own
piece functions unchanged, then exports one FBX per set per body for the game (like HeavyAssault_<Body>.fbx).
The Avg pieces already in Clothing_PS1.blend are kept exactly as they are; the extra bodies come from
HeavyAssault_PS1.blend. The result is saved beside the source as Clothing_PS1_AllBodies.blend (the source is not
touched). Run headless:
  blender -b Clothing_PS1.blend --python age1_all_bodies.py"""
import os, sys
import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import hide_lib as H, hide_test as HT, hide_pieces as HP, fiber_pieces as FI, wood_pieces as WO, fur_pieces as FU

OUT = os.path.normpath(os.path.join(HERE, '..', '..', 'Assets', 'Resources', 'Characters', 'Armor'))
SOURCE = os.path.join(HERE, 'HeavyAssault_PS1.blend')
NEW = ('Male_Body_Lean', 'Male_Body_Stocky', 'Female_Body_Lean', 'Female_Body_Broad')
ALL = ('Male_Body_Avg', 'Female_Body_Avg') + NEW
SETS = ('Fiber', 'Hide', 'Wood', 'Fur')


def bring_bodies():
    want = [n for b in NEW for n in (b, b + '_Rig', 'Loincloth_' + b) if n not in bpy.data.objects]
    with bpy.data.libraries.load(SOURCE, link=False) as (src, dst):
        dst.objects = [n for n in src.objects if n in want]
    col = bpy.data.collections['Bodies']
    for ob in dst.objects:
        if ob: col.objects.link(ob)


def hide(body):
    out = []
    for fn, piece in ((HP.breeches, 'Breeches'), (HP.torso_wrap, 'Wrap'), (HP.footwraps, 'Footwraps'),
                      (HP.armwraps, 'ArmWraps'), (HP.cap, 'Cap')):
        ob = fn(body); HT.skin(ob, body, piece); out.append(ob)
    return out


def build(name):
    body = bpy.data.objects[name]
    hide(body)
    FI.build_all((name,))
    for fn in (WO.chest, WO.shoulders, WO.bracers, WO.legguards, WO.helmet): fn(body)   # wood build_all clears the Avg pieces
    FU.build_all((name,))


def export(body_name, set_name):
    for c in ('Bodies', set_name):                      # hidden collections are skipped by the exporter
        bpy.data.collections[c].hide_viewport = False
        lc = bpy.context.view_layer.layer_collection.children[c]; lc.exclude = False; lc.hide_viewport = False
    rig = bpy.data.objects[body_name + '_Rig']
    pieces = [o for o in bpy.data.collections[set_name].objects if o.name.startswith(body_name + '_' + set_name)]
    bpy.ops.object.select_all(action='DESELECT')
    for o in [rig] + pieces: o.hide_set(False); o.select_set(True)
    bpy.context.view_layer.objects.active = rig
    path = os.path.join(OUT, '%s_%s.fbx' % (set_name, body_name))
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'ARMATURE', 'MESH'}, add_leaf_bones=False,
                             bake_anim=False, path_mode='STRIP', embed_textures=False)
    print('EXPORTED', path, len([o for o in pieces if o.select_get()]), 'of', len(pieces))


EXPORT_ONLY = bpy.data.filepath.endswith('Clothing_PS1_AllBodies.blend')   # re-export without rebuilding
if not EXPORT_ONLY:
    bring_bodies()
    for n in NEW: build(n)
for c in SETS:
    for n in ALL:
        count = sum(1 for o in bpy.data.collections[c].objects if o.name.startswith(n + '_'))
        print('PIECES', c, n, count)
if not EXPORT_ONLY: bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, 'Clothing_PS1_AllBodies.blend'), copy=True)
for n in ALL:
    for c in SETS: export(n, c)
