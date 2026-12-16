"""Rig the approved bruiser, preserving the model and its source weights."""
import bpy, math, shutil, json
from pathlib import Path
from mathutils import Vector as V
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform

ROOT = Path(r'D:\Vibecoded\OldGame\Modeling')
scene = bpy.data.scenes['Bruiser_Approval']
bpy.context.window.scene = scene
if bpy.context.object and bpy.context.object.mode != 'OBJECT':
    bpy.ops.object.mode_set(mode='OBJECT')
assert not any(o.type == 'ARMATURE' for o in scene.objects), 'Already rigged'
backup = ROOT / 'Bruiser_PS1_before_rig.blend'
if not backup.exists():
    bpy.ops.wm.save_as_mainfile(filepath=str(backup), copy=True)
body = bpy.data.objects['Bruiser_Body']
assets = [o for o in scene.objects if o.type == 'MESH' and o.get('asset_stage')]
before = {o.name: [o.matrix_world @ v.co for v in o.data.vertices] for o in assets}

# Recover explicit anatomical weights from the same topology in an isolated scene.
temp = bpy.data.scenes.new('Bruiser_WeightSource_Temp')
bpy.context.window.scene = temp
source = (ROOT / 'scripts/build.py').read_text().replace('for o in list(bpy.data.objects):', 'for o in list(bpy.context.scene.objects):')
ns = {'__name__': '__main__'}
exec(compile(source, 'build.py', 'exec'), ns)
src = ns['ob']
assert len(src.data.vertices) == len(body.data.vertices)
assert [tuple(p.vertices) for p in src.data.polygons] == [tuple(p.vertices) for p in body.data.polygons], 'Source topology mismatch'
weights = [{src.vertex_groups[g.group].name: g.weight for g in v.groups} for v in src.data.vertices]
bpy.context.window.scene = scene
src_mesh = src.data
bpy.data.objects.remove(src, do_unlink=True)
bpy.data.meshes.remove(src_mesh)
bpy.data.scenes.remove(temp)

def ss(a,b,x):
    t=max(0,min(1,(x-a)/(b-a)))
    return t*t*(3-2*t)

def fit(p, arm=False):
    x,y,z=p
    if arm:
        x*=1.34; y=.02+(y-.02)*1.4
    else:
        x*=1.48 if z<1.51 else 1.20
        y*=1.4 if z<1.52 else 1.17
        if z>1.5:y-=.035
    z*=1.13
    axial=1-ss(.19,.40,abs(x)); head=ss(1.70,1.86,z)*axial
    y+=.105*head+.014*ss(1.24,1.62,z)*axial*(1-head)
    if y>.055 and abs(x)<.38:
        y=.055+(y-.055)*(1-.56*math.exp(-((z-1.60)/.14)**2)*axial)
    z+=.012*head
    if z<.91:x+=math.copysign(.025*(1-ss(.20,.91,z)),x)
    return V((x,y,z))

J = {
    'Root': (V((0,0,0)),V((0,0,.22))),
    'Hips': (fit((0,.01,.84)),fit((0,.015,1.04))),
    'Spine': (fit((0,.015,1.04)),fit((0,.03,1.22))),
    'Chest': (fit((0,.03,1.22)),fit((0,.02,1.50))),
    'Neck': (fit((0,.02,1.50)),fit((0,-.035,1.60))),
    'Head': (fit((0,-.035,1.60)),V((0,-.028,2.10))),
}
parents={'Hips':'Root','Spine':'Hips','Chest':'Spine','Neck':'Chest','Head':'Neck'}
for s,S in ((1,'L'),(-1,'R')):
    sp=V((s*.28,.04,1.45)); d=V((s*.74,0,-.67)).normalized()
    sh=fit(sp,True); elbow=fit(sp+d*.29,True); wrist=fit(sp+d*.53,True)
    hand=fit(sp+d*.77+V((0,0,-.03)),True)
    hip=fit((s*.11,0,.84)); knee=fit((s*.135,-.015,.47)); ankle=fit((s*.145,.03,.11))
    ball=fit((s*.15,-.09,.025)); toe=fit((s*.15,-.19,.025))
    J.update({'Shoulder.'+S:(fit((s*.06,.03,1.45)),sh),
              'UpperArm.'+S:(sh,elbow),'LowerArm.'+S:(elbow,wrist),'Hand.'+S:(wrist,hand),
              'UpperLeg.'+S:(hip,knee),'LowerLeg.'+S:(knee,ankle),
              'Foot.'+S:(ankle,ball),'Toes.'+S:(ball,toe),
              'Foot_IK.'+S:(ankle,ball),'Knee_Pole.'+S:(knee+V((0,-.65,0)),knee+V((0,-.65,.15)))})
    parents.update({'Shoulder.'+S:'Chest','UpperArm.'+S:'Shoulder.'+S,
                    'LowerArm.'+S:'UpperArm.'+S,'Hand.'+S:'LowerArm.'+S,
                    'UpperLeg.'+S:'Hips','LowerLeg.'+S:'UpperLeg.'+S,
                    'Foot.'+S:'LowerLeg.'+S,'Toes.'+S:'Foot.'+S,
                    'Foot_IK.'+S:'Root','Knee_Pole.'+S:'Root'})
club=bpy.data.objects['Bruiser_BoneClub']
grip=club.matrix_world@V(club['grip_center_local'])
J['Weapon.R']=(grip,grip+V((0,0,.16)))
parents['Weapon.R']='Hand.R'
arm=bpy.data.armatures.new('Bruiser_Skeleton')
rig=bpy.data.objects.new('Bruiser_Rig',arm)
bpy.data.collections['Bruiser_Asset'].objects.link(rig)
bpy.ops.object.select_all(action='DESELECT');rig.select_set(True)
bpy.context.view_layer.objects.active=rig
bpy.ops.object.mode_set(mode='EDIT')
for name,(h,t) in J.items():
    b=arm.edit_bones.new(name);b.head=h;b.tail=t
    b.use_deform=name not in ['Root','Weapon.R'] and not name.startswith(('Foot_IK','Knee_Pole'))
    b.align_roll(V((0,0,1)) if name.startswith(('Shoulder','UpperArm','LowerArm','Hand')) else V((0,-1,0)))
for name,parent in parents.items():
    b=arm.edit_bones[name];b.parent=arm.edit_bones[parent]
    b.use_connect=(b.head-b.parent.tail).length<.00001
bpy.ops.object.mode_set(mode='OBJECT')
arm.display_type='STICK';rig.show_in_front=True
for name in ('Controls','Deform','Attachments'):arm.collections.new(name)
for b in arm.bones:
    category='Deform' if b.use_deform else ('Attachments' if b.name=='Weapon.R' else 'Controls')
    arm.collections[category].assign(b)
    b.color.palette='THEME04' if category=='Controls' else ('THEME03' if category=='Attachments' else 'THEME01')
for S in 'LR':
    ik=rig.pose.bones['LowerLeg.'+S].constraints.new('IK')
    ik.name='Foot IK';ik.target=rig;ik.subtarget='Foot_IK.'+S;ik.chain_count=2
    # The native bend plane is preserved; pole controls are calibrated below.
    ik.pole_target=rig;ik.pole_subtarget='Knee_Pole.'+S
    ik.use_stretch=False
    foot=rig.pose.bones['Foot.'+S].constraints.new('COPY_ROTATION')
    foot.name='Foot orientation';foot.target=rig;foot.subtarget='Foot_IK.'+S
    foot.target_space='WORLD';foot.owner_space='WORLD'
    rig.pose.bones['UpperLeg.'+S].ik_stretch=0
    rig.pose.bones['LowerLeg.'+S].ik_stretch=0
    # Choose the pole angle giving the closest rest joint position.
    best=(1e10,0)
    for angle in (0,math.pi/2,-math.pi/2,math.pi):
        ik.pole_angle=angle;bpy.context.view_layer.update()
        error=(rig.pose.bones['LowerLeg.'+S].head-J['LowerLeg.'+S][0]).length
        if error<best[0]:best=(error,angle)
    for step in (.03,.003,.0003,.00003):
        center=best[1]
        for k in range(-10,11):
            angle=center+k*step
            ik.pole_angle=angle;bpy.context.view_layer.update()
            error=(rig.pose.bones['LowerLeg.'+S].head-J['LowerLeg.'+S][0]).length
            if error<best[0]:best=(error,angle)
    ik.pole_angle=best[1]
    assert best[0]<.01,('Pole alignment',S,best)

def bind(ob,wlist):
    ob.vertex_groups.clear()
    for name in sorted({n for w in wlist for n in w}):ob.vertex_groups.new(name=name)
    for i,w in enumerate(wlist):
        total=sum(w.values())
        assert total>0
        for n,v in w.items():
            if v>1e-7:ob.vertex_groups[n].add([i],v/total,'REPLACE')
    world=ob.matrix_world.copy();ob.parent=rig;ob.matrix_world=world
    mod=ob.modifiers.new('Bruiser skin','ARMATURE');mod.object=rig
    ob['asset_stage']='Rigged - approved model'

bind(body,weights)
polys=[list(p.vertices) for p in body.data.polygons]
pts=[body.matrix_world@v.co for v in body.data.vertices]
tree=BVHTree.FromPolygons(pts,polys,all_triangles=True)
def skin_weights(p):
    hit,normal,index,dist=tree.find_nearest(p)
    ids=polys[index]
    bary=barycentric_transform(hit,*[pts[i] for i in ids],V((1,0,0)),V((0,1,0)),V((0,0,1)))
    out={}
    for i,f in zip(ids,bary):
        for n,w in weights[i].items():out[n]=out.get(n,0)+max(0,f)*w
    return {n:w for n,w in out.items() if w>.00001}

for ob in assets:
    if ob==body:continue
    if ob==club:
        # Rigid weapon socket; keep the club removable for gameplay.
        world=ob.matrix_world.copy();ob.parent=rig;ob.parent_type='BONE';ob.parent_bone='Weapon.R';ob.matrix_world=world
        ob['asset_stage']='Rigged - rigid weapon socket'
        continue
    wlist=[]
    for v in ob.data.vertices:
        p=ob.matrix_world@v.co
        if ob.name=='Bruiser_Necklace':
            # Pendants remain rigid on the chest; the upper cord follows the neck.
            neck=.65*ss(1.69,1.77,p.z)
            w={'Chest':1-neck,'Neck':neck}
        else:w=skin_weights(p)
        wlist.append(w)
    bind(ob,wlist)

bpy.context.view_layer.update()
dg=bpy.context.evaluated_depsgraph_get()
max_rest_delta=0
for ob in assets:
    ev=ob.evaluated_get(dg);mesh=ev.to_mesh()
    for original,v in zip(before[ob.name],mesh.vertices):
        max_rest_delta=max(max_rest_delta,(original-ev.matrix_world@v.co).length)
    ev.to_mesh_clear()
assert max_rest_delta<.0001,('Rest appearance changed',max_rest_delta)
for ob in assets:
    if ob==club:continue
    assert all(v.groups and abs(sum(g.weight for g in v.groups)-1)<.0001 for v in ob.data.vertices)
    assert all(g.name in arm.bones for g in ob.vertex_groups)
rig['instructions']='Move Root for placement; Hips/Spine/Chest/Neck/Head and arms use FK. Move Foot_IK.L/R for feet, rotate them for foot orientation. Knee_Pole.L/R aim knees. Toes use FK. Weapon.R carries removable club.'
rig['model_height_m']=2.116
rig['rig_validation']=json.dumps({'rest_max_delta_m':max_rest_delta,'unweighted_vertices':0,'bones':len(arm.bones)})
bpy.ops.object.select_all(action='DESELECT');rig.select_set(True);bpy.context.view_layer.objects.active=rig
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'Bruiser_PS1.blend'))
print(json.dumps({'rig':rig.name,'bones':len(arm.bones),'rest_max_delta_m':max_rest_delta,'bound_meshes':len(assets)-1,'weapon_socket':'Weapon.R'}))
