"""Exercise the bruiser rig, render checks, reset and export the bind pose."""
import bpy, math, json
from pathlib import Path
from mathutils import Vector as V
ROOT=Path(r'D:\Vibecoded\OldGame\Modeling')
scene=bpy.data.scenes['Bruiser_Approval'];bpy.context.window.scene=scene
rig=bpy.data.objects['Bruiser_Rig'];body=bpy.data.objects['Bruiser_Body']
assets=[o for o in scene.objects if o.type=='MESH' and o.get('asset_stage')]
def reset():
    for p in rig.pose.bones:
        p.location=(0,0,0);p.rotation_mode='XYZ';p.rotation_euler=(0,0,0);p.scale=(1,1,1)
    bpy.context.view_layer.update()
def rotate(name,xyz):rig.pose.bones[name].rotation_euler=tuple(math.radians(x) for x in xyz)
def move(name,delta):
    b=rig.data.bones[name]
    rig.pose.bones[name].location=b.matrix_local.to_3x3().inverted()@V(delta)
camera=scene.camera
camera.location=(3,-6,2.9);camera.rotation_euler=(V((-.12,0,1.08))-camera.location).to_track_quat('-Z','Y').to_euler()
camera.data.ortho_scale=3.5
scene.render.resolution_x=900;scene.render.resolution_y=900
report=[]
for pose in ('step','brace'):
    reset()
    if pose=='step':
        rotate('UpperArm.R',(28,0,8));rotate('LowerArm.R',(42,0,55))
        rotate('UpperArm.L',(-12,0,5));rotate('LowerArm.L',(-16,0,35))
        rotate('Chest',(0,-10,0));rotate('Head',(0,12,0))
        move('Hips',(0,0,-.06));move('Foot_IK.L',(0,-.20,.15))
    else:
        rotate('UpperArm.R',(45,0,12));rotate('LowerArm.R',(35,0,65))
        rotate('UpperArm.L',(-40,0,15));rotate('LowerArm.L',(-25,0,65))
        rotate('Chest',(5,12,0));move('Hips',(0,0,-.16))
    bpy.context.view_layer.update()
    dg=bpy.context.evaluated_depsgraph_get()
    ev=body.evaluated_get(dg);mesh=ev.to_mesh()
    lengths=[]
    for edge in body.data.edges:
        a,b=edge.vertices
        original=(body.data.vertices[a].co-body.data.vertices[b].co).length
        if original>.005:lengths.append((mesh.vertices[a].co-mesh.vertices[b].co).length/original)
    assert all(math.isfinite(v.co.length) for v in mesh.vertices)
    ev.to_mesh_clear()
    feet={S:(rig.pose.bones['Foot.'+S].head-rig.pose.bones['Foot_IK.'+S].head).length for S in 'LR'}
    assert max(feet.values())<.002,feet
    club=bpy.data.objects['Bruiser_BoneClub']
    grip=club.matrix_world@V(club['grip_center_local'])
    socket=rig.matrix_world@rig.pose.bones['Weapon.R'].head
    assert (grip-socket).length<.0001,(grip,socket)
    report.append({'pose':pose,'foot_target_error_m':feet,'weapon_socket_error_m':(grip-socket).length,'max_edge_stretch':max(lengths)})
    scene.render.filepath=str(ROOT/'Bruiser'/('bruiser_rig_'+pose+'.png'))
    bpy.ops.render.render(write_still=True)
reset()
rig['pose_checks']=json.dumps(report)
scene.render.filepath=str(ROOT/'Bruiser'/'bruiser_rig_rest.png')
bpy.ops.render.render(write_still=True)
bpy.ops.object.select_all(action='DESELECT')
for ob in assets+[rig]:ob.select_set(True)
bpy.context.view_layer.objects.active=rig
bpy.ops.export_scene.fbx(filepath=str(ROOT/'Bruiser_PS1_Rigged.fbx'),use_selection=True,
    object_types={'ARMATURE','MESH'},add_leaf_bones=False,bake_anim=False,
    use_armature_deform_only=False,apply_scale_options='FBX_SCALE_UNITS',
    axis_forward='-Z',axis_up='Y',path_mode='COPY',embed_textures=True)
bpy.ops.object.select_all(action='DESELECT');rig.select_set(True)
bpy.context.view_layer.objects.active=rig
bpy.ops.object.mode_set(mode='POSE')
bpy.ops.pose.select_all(action='DESELECT')
rig.data.bones.active=rig.data.bones['Hips']
for screen in bpy.data.screens:
    for area in screen.areas:
        if area.type=='VIEW_3D':
            area.spaces.active.region_3d.view_perspective='CAMERA'
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'Bruiser_PS1.blend'))
(ROOT/'Bruiser'/'rig_check.json').write_text(json.dumps(report,indent=2))
print(json.dumps(report))
