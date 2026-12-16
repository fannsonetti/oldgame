"""Fit accessories to real mesh surfaces and prepare an upright neutral pose."""
import bpy,bmesh,math,shutil,json
import numpy as np
from pathlib import Path
from mathutils import Vector
from mathutils.bvhtree import BVHTree
ROOT=Path(r'D:\Vibecoded\OldGame\Modeling')
scene=bpy.data.scenes['Bruiser_Approval']
bpy.context.window.scene=scene
if bpy.context.object and bpy.context.object.mode!='OBJECT':
    bpy.ops.object.mode_set(mode='OBJECT')
body=bpy.data.objects['Bruiser_Body']
assert not body.get('fit_corrected'), 'Fit correction already applied.'
backup=ROOT/'Bruiser_PS1_before_fit.blend'
if not backup.exists(): shutil.copy2(ROOT/'Bruiser_PS1.blend',backup)

def ss(a,b,x):
    t=max(0,min(1,(x-a)/(b-a)))
    return t*t*(3-2*t)

def posture(co):
    x,y,z=co
    axial=1-ss(.19,.40,abs(x))
    head=ss(1.70,1.86,z)*axial
    y+=.105*head+.014*ss(1.24,1.62,z)*axial*(1-head)
    if y>.055 and abs(x)<.38:
        hump=math.exp(-((z-1.60)/.14)**2)
        y=.055+(y-.055)*(1-.56*hump*axial)
    # Level the head over the hips and open the narrow ankle stance slightly.
    z+=.012*head
    if z<.91:
        x+=math.copysign(.025*(1-ss(.20,.91,z)),x)
    return Vector((x,y,z))

for v in body.data.vertices: v.co=posture(v.co)
body.data.update()
body['fit_corrected']=True
for ob in scene.objects:
    if ob.name.startswith(('Bruiser_ShoulderPelt','Bruiser_PeltFringe','Bruiser_BoneClasp','Bruiser_ShinWrap')):
        for v in ob.data.vertices:
            world=ob.matrix_world@v.co
            v.co=ob.matrix_world.inverted()@posture(world)
        ob.data.update()

def bvh_for(ob):
    return BVHTree.FromPolygons([ob.matrix_world@v.co for v in ob.data.vertices],[list(p.vertices) for p in ob.data.polygons],all_triangles=True)
body_bvh=bvh_for(body)
def front_y(x,z,tree=body_bvh):
    hit,n,index,dist=tree.ray_cast(Vector((x,-3,z)),Vector((0,1,0)),6)
    if hit is None: raise ValueError('Surface miss at '+str((x,z)))
    return hit.y

def finish_mesh(name,verts,faces,material,uvcoords=None):
    me=bpy.data.meshes.new(name+'_Mesh'); me.from_pydata(verts,[],faces)
    me.materials.append(material)
    uv=me.uv_layers.new(name='UVMap')
    for p in me.polygons:
        for j,li in enumerate(p.loop_indices):
            uv.data[li].uv=uvcoords[p.index][j] if uvcoords else ((j%2)*.15,.1+(j//2)*.15)
    bm=bmesh.new();bm.from_mesh(me)
    bmesh.ops.triangulate(bm,faces=list(bm.faces))
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.to_mesh(me);bm.free()
    ob=bpy.data.objects.new(name,me);scene.collection.objects.link(ob)
    ob['asset_stage']='Model approval - no rig or animation'
    for p in me.polygons:p.use_smooth=False
    return ob

def cylinder_between(name,a,b,r,material,sides=4):
    a,b=Vector(a),Vector(b);axis=(b-a).normalized()
    u=axis.cross(Vector((0,1,0))).normalized();v=axis.cross(u).normalized()
    verts=[tuple(c+r*(u*math.cos(j*2*math.pi/sides)+v*math.sin(j*2*math.pi/sides))) for c in (a,b) for j in range(sides)]
    faces=[tuple(reversed(range(sides))),tuple(range(sides,2*sides))]
    faces.extend((j,(j+1)%sides,(j+1)%sides+sides,j+sides) for j in range(sides))
    return finish_mesh(name,verts,faces,material)

# Replace misplaced solid wrist bands with surface-fitted open cuffs.
wrap_mat=next(o.data.materials[0] for o in scene.objects if o.name.startswith('Bruiser_WristWrap'))
for ob in list(scene.objects):
    if ob.name.startswith('Bruiser_WristWrap'): bpy.data.objects.remove(ob,do_unlink=True)
def arm_center(s,t):
    d=Vector((s*.74,0,-.67)).normalized()
    p=Vector((s*.28,.04,1.45))+d*t
    return Vector((p.x*1.34,.02+(p.y-.02)*1.40,p.z*1.13))
wrap_clearances=[]
for s in (-1,1):
    axis=(arm_center(s,.56)-arm_center(s,.45)).normalized()
    u=Vector((0,1,0));v=axis.cross(u).normalized()
    for band,t in enumerate((.485,.514,.543)):
        verts=[]
        for tt in (t-.013,t+.013):
            c=arm_center(s,tt)
            for j in range(8):
                a=j*2*math.pi/8;radial=u*math.cos(a)+v*math.sin(a)
                hit,n,index,dist=body_bvh.ray_cast(c,radial,.3)
                if hit is None:raise ValueError('Wrist surface missing')
                wrap_clearances.append(.004)
                verts.append(tuple(hit+radial*.004))
        faces=[(j,(j+1)%8,(j+1)%8+8,j+8) for j in range(8)]
        # Stay within the leather tile; similar texel size on each small face.
        uv=[((.52,.2),(.56,.2),(.56,.4),(.52,.4)) for j in range(8)]
        cuff=finish_mesh('Bruiser_WristWrap_'+('L' if s>0 else 'R')+'_'+str(band+1),verts,faces,wrap_mat,uv)
        cuff['surface_clearance_m']=.004

# Place all fang surfaces against the actual front torso, preserving fourteen tris.
fangs=[o for o in scene.objects if o.name.startswith('Bruiser_Fang_')]
for ob in fangs:
    for ring in (list(range(4)),list(range(4,8))):
        center_y=sum(ob.data.vertices[i].co.y for i in ring)/4
        for i in ring:
            v=ob.data.vertices[i]
            offset=v.co.y-center_y
            v.co.y=front_y(v.co.x,v.co.z)-.013+offset
    tip=ob.data.vertices[8]
    tip.co.y=front_y(tip.co.x,tip.co.z)-.007
    ob.data.update()

leather=bpy.data.materials['Bruiser_NecklaceLeather']
for ob in list(scene.objects):
    if ob.name.startswith(('Bruiser_NecklaceCord','Bruiser_NecklaceTie')):bpy.data.objects.remove(ob,do_unlink=True)
front_xz=[(-.11,1.75),(-.235,1.70),(-.195,1.64),(-.10,1.59),(0,1.57),(.10,1.59),(.195,1.64),(.235,1.70),(.11,1.75)]
points=[Vector((x,front_y(x,z)-.006,z)) for x,z in front_xz]
# Subdivide the drape along the body so long straight spans cannot hover.
cord_points=[]
for a,b in zip(points,points[1:]):
    for k in range(3):
        p=a.lerp(b,k/3);p.y=front_y(p.x,p.z)-.006;cord_points.append(p)
cord_points.append(points[-1])
for a,b in zip(cord_points,cord_points[1:]):cylinder_between('Bruiser_NecklaceCord',a,b,.007,leather)
# Continue the cord over the shoulders to a connected rear neck loop.
rear=[points[-1]]
for xx in (.08,0,-.08):
    hit,n,index,dist=body_bvh.ray_cast(Vector((xx,3,1.75)),Vector((0,-1,0)),6)
    assert hit is not None
    rear.append(hit+Vector((0,.006,0)))
rear.append(points[0])
for a,b in zip(rear,rear[1:]):cylinder_between('Bruiser_NecklaceCord_Back',a,b,.007,leather)
for ob in fangs:
    root=sum((ob.data.vertices[i].co for i in range(4)),Vector())/4
    anchor=Vector((root.x,front_y(root.x,root.z+.017)-.006,root.z+.017))
    cylinder_between('Bruiser_NecklaceTie',anchor,root,.006,leather)
    cylinder_between('Bruiser_NecklaceTie',root+Vector((-.027,-.003,-.004)),root+Vector((.027,-.003,-.004)),.006,leather)

# Lower fur density to match the coarse body texture, with a restrained palette.
fur=bpy.data.images['Bruiser_ShoulderFur_tex']
fur.scale(16,16)
rng=np.random.default_rng(57)
colors=np.array([(56,40,24),(64,48,32),(72,48,32),(80,56,40)],np.float32)/255
pixels=np.ones((16,16,4),np.float32)
for y in range(16):
    for x in range(16):pixels[y,x,:3]=colors[int(rng.integers(0,4))]
fur.pixels.foreach_set(pixels.ravel());fur.save();fur.pack()

# Embed the clasp in a leather mounting patch on the pelt's front surface.
pelt=bpy.data.objects['Bruiser_ShoulderPelt'];pelt_bvh=bvh_for(pelt)
clasp=bpy.data.objects['Bruiser_BoneClasp']
x,z=.43,1.66
surface=front_y(x,z,pelt_bvh)
# Existing clasp vertices include the small posture deformation; recenter them.
coords=[clasp.matrix_world@v.co for v in clasp.data.vertices]
center=sum(coords,Vector())/len(coords)
for vertex,world in zip(clasp.data.vertices,coords):
    local=world-center
    local.y*=.72
    vertex.co=local
clasp.location=(x,surface-.016,z);clasp.rotation_euler=(0,0,0)
clasp.data.materials.clear();clasp.data.materials.append(bpy.data.materials['Bruiser_NecklaceBone'])
for p in clasp.data.polygons:
    for li in p.loop_indices:clasp.data.uv_layers.active.data[li].uv=(.25,.25)
verts=[]
for zz in (1.57,1.66,1.73):
    for xx in (.397,.463):verts.append((xx,front_y(xx,zz,pelt_bvh)-.003,zz))
finish_mesh('Bruiser_ClaspMount',verts,[(0,1,3,2),(2,3,5,4)],leather)

# Place the club's existing wrapped grip in the middle of the hand.
club=bpy.data.objects['Bruiser_BoneClub']
club.location+=Vector((-.014,.025,.090))
body['neutral_pose']='Upright head over torso; reduced upper-back hump; symmetrical A-pose; feet planted'
assets=[o for o in scene.objects if o.get('asset_stage')]
assert all(all(len(p.vertices)==3 for p in o.data.polygons) for o in assets)
assert all(o.data.uv_layers.active for o in assets)
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'Bruiser_PS1.blend'))
print(json.dumps({'wrist_surface_gap_mm':4,'fur_texture':'16x16','fangs':len(fangs),'triangles':sum(len(o.data.polygons) for o in assets),'armatures':sum(o.type=='ARMATURE' for o in scene.objects),'saved':True}))
