"""Review helpers for Primal_CombatAnims.blend: pose probes, contact sheets, 2x2 grid videos, weapon attachment."""
import math
import os
import shutil

import bpy
import numpy as np

import combat_rig as cr

BASE = r'D:\Vibecoded\OldGame\Modeling\Animations\Review'
RIGS = (('Male_Body_Avg_Rig', '.M', ''), ('Female_Body_Avg_Rig', '.F', '.F'))


def probe(rig_name, spec, weapons=(), prop='R'):
    """Solves one key pose; returns wrist reports, grip/shaft of Prop.<prop>, elbow bends and close mesh gaps."""
    obj = bpy.data.objects[rig_name]; ad = obj.animation_data; ad.action = None; ad.use_nla = False
    rig = cr.Rig(obj); rep = cr.solve_key(rig, spec); body = cr._body(obj)
    gaps = cr.surface_gaps(obj, body, cr._owner(body), list(weapons))
    M = obj.matrix_world @ obj.pose.bones['Prop.' + prop].matrix; y = M.col[1].to_3d().normalized()
    pb = obj.pose.bones
    bend = lambda s: round(math.degrees((pb['UpperArm.' + s].tail - pb['UpperArm.' + s].head).angle(pb['LowerArm.' + s].tail - pb['LowerArm.' + s].head)))
    hand = {s: tuple(round(c, 3) for c in obj.matrix_world @ pb['Hand.' + s].tail) for s in 'LR'}
    ad.use_nla = True
    return dict(rep=rep, grip=tuple(round(c, 3) for c in M.translation), shaft=tuple(round(c, 2) for c in y),
                face=tuple(round(c, 2) for c in M.col[0].to_3d().normalized()), bend=(bend('L'), bend('R')), hand=hand,
                gaps={k: round(v, 3) for k, v in gaps.items() if (v < .08 if not k.startswith('elbow') else v < .4)})


def attach(weapons):
    """weapons: {(weapon object name, side)}. Shows exactly these weapons on both rigs (copies for the female)."""
    keep = set()
    for name, side in weapons:
        for rig_name, _, sfx in RIGS:
            src = bpy.data.objects[name]; nm = name + sfx + ('' if side == 'R' else '.' + side)
            o = bpy.data.objects.get(nm)
            if o is None:
                o = src.copy(); o.name = nm; bpy.data.collections['Review'].objects.link(o)
            cr.hold(o, bpy.data.objects[rig_name], side); o.hide_render = o.hide_viewport = False; keep.add(o.name)
    for o in bpy.data.objects:
        if o.type == 'MESH' and o.parent and o.parent.name.endswith('_Rig') and o.parent_type == 'BONE' and o.name not in keep:
            o.hide_render = o.hide_viewport = True


def review(seq):
    """seq: [(clip, start, optional end frame)] on both rigs. Returns the end frame."""
    end = 0
    for rig_name, suf, _ in RIGS:
        obj = bpy.data.objects[rig_name]; obj.animation_data.action = None; obj.animation_data.use_nla = True
        end = cr.review_track(obj, [(a + suf,) + tuple(x) for a, *x in seq])
    return int(end)


def sheet(frames, cams, path, size=300):
    sc = bpy.data.scenes['Scene']; bpy.context.window.scene = sc; r = sc.render
    old = (r.resolution_x, r.resolution_y, r.filepath, sc.camera); r.resolution_x = r.resolution_y = size
    tmp = os.path.join(BASE, '_tile.png'); rows = []
    for cam in cams:
        row = []
        for f in frames:
            sc.frame_set(f); sc.camera = bpy.data.objects[cam]; r.filepath = tmp; bpy.ops.render.render(write_still=True)
            im = bpy.data.images.load(tmp); row.append(np.array(im.pixels[:]).reshape(size, size, 4)); bpy.data.images.remove(im)
        rows.append(np.concatenate(row, axis=1))
    grid = np.concatenate(rows[::-1], axis=0); h, w, _ = grid.shape
    out = bpy.data.images.new('sheet', w, h, alpha=True); out.pixels = grid.ravel(); out.filepath_raw = path; out.file_format = 'PNG'
    out.save(); bpy.data.images.remove(out); os.remove(tmp)
    r.resolution_x, r.resolution_y, r.filepath, sc.camera = old
    return path


CAMS = ('Front34', 'Side', 'Top', 'Back34')


def videos(folder, f_end, slow_range):
    """Renders the four review cameras (normal 0..f_end, and slow_range at 4x) and the two 2x2 grid MP4s."""
    sc = bpy.data.scenes['Scene']; bpy.context.window.scene = sc; r = sc.render; d0 = os.path.join(BASE, folder)
    os.makedirs(d0, exist_ok=True)
    for tag, (f0, f1), k in (('normal', (0, f_end), 1), ('slow', slow_range, 4)):
        for cam in CAMS:
            d = os.path.join(d0, f'{tag}_{cam}'); shutil.rmtree(d, ignore_errors=True); os.makedirs(d)
            r.resolution_x = r.resolution_y = 640; r.frame_map_old = 1; r.frame_map_new = k
            sc.frame_start, sc.frame_end = f0 * k, f1 * k; sc.camera = bpy.data.objects['Cam_' + cam]
            r.image_settings.file_format = 'PNG'; r.filepath = os.path.join(d, ''); bpy.ops.render.render(animation=True)
        r.frame_map_new = 1
    out = []
    for tag, label in (('normal', 'NormalSpeed'), ('slow', 'SlowMotion_4x')):
        g = bpy.data.scenes['ReviewGrid_' + tag]; se = g.sequence_editor
        for s in list(se.strips_all): se.strips.remove(s)
        n = 0
        for i, cam in enumerate(CAMS):
            d = os.path.join(d0, f'{tag}_{cam}'); files = sorted(os.listdir(d)); n = len(files)
            st = se.strips.new_image(cam, os.path.join(d, files[0]), i + 1, 1)
            for f in files[1:]: st.elements.append(f)
            st.transform.offset_x = -320 + (i % 2) * 640; st.transform.offset_y = 320 - (i // 2) * 640; st.blend_type = 'ALPHA_OVER'
        g.frame_start, g.frame_end = 1, n
        g.render.filepath = os.path.join(d0, f'{folder}_Review_{label}.mp4'); bpy.context.window.scene = g
        bpy.ops.render.render(animation=True); out.append(g.render.filepath)
    bpy.context.window.scene = sc
    return out


def validate(clips, weapons, rigs=RIGS, contact=None):
    """check_clip2 on every clip and rig; returns {rig: {clip: summary}} (empty summary = pass)."""
    res = {}
    for rig_name, suf, _ in rigs:
        obj = bpy.data.objects[rig_name]
        for n in clips:
            bad, worst = cr.check_clip2(obj, bpy.data.actions[n + suf], weapons, contact=(contact or {}).get(n))
            res.setdefault(rig_name[:6], {})[n] = cr.summarize(bad)
    return res


def bake(clips):
    for rig_name, suf, _ in RIGS:
        obj = bpy.data.objects[rig_name]; obj.animation_data.use_nla = True
        cr.bake_all(obj, clips, suf)
