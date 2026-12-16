"""Restore the original torso and refine the actual chest bone ornaments."""
import bpy, bmesh, math, json
import numpy as np
from pathlib import Path
from mathutils import Vector
ROOT=Path(r'D:\Vibecoded\OldGame\Modeling')
scene=bpy.data.scenes['Bruiser_Approval']
bpy.context.window.scene=scene
body=bpy.data.objects['Bruiser_Body']
with bpy.data.libraries.load(str(ROOT/'Bruiser_PS1_before_refinement.blend'),link=False) as (src,dst):
    dst.objects=['Bruiser_Body']
reference=dst.objects[0]
body.data=reference.data.copy()
body.data.name='Bruiser_Body_Mesh'
body.pop('chest_refined',None)
bpy.data.objects.remove(reference,do_unlink=True)
for ob in list(scene.objects):
    if ob.name.startswith(('Bruiser_Fang','Bruiser_NecklaceCord','Bruiser_NecklaceTie')):
        bpy.data.objects.remove(ob,do_unlink=True)

# Small square ivory texture keeps consistent pixels over the pendant surfaces.
rng=np.random.default_rng(104)
pixels=np.ones((64,64,4),np.float32)
for y in range(64):
    for x in range(64):
        streak=4*math.sin(x*.5)+rng.integers(-4,5)
        root_stain=max(0,(y/63-.65)/.35)*30
        pixels[y,x,:3]=np.clip((np.array((201,182,140))+streak-root_stain)//8*8+4,0,255)/255
im=bpy.data.images.new('Bruiser_NecklaceBone_tex',64,64,alpha=False)
im.pixels.foreach_set(pixels.ravel())
im.filepath_raw=str(ROOT/'Bruiser/bruiser_necklacebone_tex.png')
im.file_format='PNG'; im.save(); im.pack()
mat=bpy.data.materials.new('Bruiser_NecklaceBone')
mat.use_nodes=True
bs=mat.node_tree.nodes.get('Principled BSDF')
bs.inputs['Roughness'].default_value=1
bs.inputs['Specular IOR Level'].default_value=0
tx=mat.node_tree.nodes.new('ShaderNodeTexImage')
tx.image=im; tx.interpolation='Closest'
mat.node_tree.links.new(tx.outputs['Color'],bs.inputs['Base Color'])
leather=bpy.data.materials.new('Bruiser_NecklaceLeather')
leather.diffuse_color=(.105,.055,.025,1)
leather.use_nodes=True
bs=leather.node_tree.nodes.get('Principled BSDF')
bs.inputs['Base Color'].default_value=leather.diffuse_color
bs.inputs['Roughness'].default_value=1

def finish(ob,material):
    ob.data.materials.append(material)
    bm=bmesh.new(); bm.from_mesh(ob.data)
    bmesh.ops.triangulate(bm,faces=list(bm.faces))
    bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
    bm.to_mesh(ob.data); bm.free()
    ob['asset_stage']='Model approval - no rig or animation'
    for p in ob.data.polygons: p.use_smooth=False
    return ob

def cord(a,b,r=.009,name='Bruiser_NecklaceCord'):
    a,b=Vector(a),Vector(b)
    bpy.ops.mesh.primitive_cylinder_add(vertices=6,radius=r,depth=(a-b).length,location=(a+b)/2)
    ob=bpy.context.object
    ob.name=name
    ob.rotation_euler=(b-a).to_track_quat('Z','Y').to_euler()
    finish(ob,leather)

# A continuous U-shaped rawhide cord sits above the chest, not across the teeth.
points=[(-.18,-.13,1.78),(-.235,-.20,1.70),(-.195,-.252,1.64),(-.10,-.282,1.59),(0,-.29,1.57),(.10,-.282,1.59),(.195,-.252,1.64),(.235,-.20,1.70),(.18,-.13,1.78)]
for a,b in zip(points,points[1:]): cord(a,b)

for idx,(x,y,z) in enumerate(points[2:7]):
    center=idx==2
    length=.17 if center else (.14 if idx in (1,3) else .105)
    radius=.030 if center else .026
    vertices=[]; faces=[]; texcoords=[]
    rings=[(0,.65),(.08,1.0),(.30,.91),(.58,.68),(.82,.39),(1,.04)]
    N=8
    for t,width in rings:
        # Rounded stained root; curved, flattened ivory fang with a clear point.
        cx=x+math.copysign(.022,x if x else 1)*t*t
        cy=y-.016-.038*t*t
        cz=z-.017-length*t
        for j in range(N):
            a=2*math.pi*j/N
            vertices.append((cx+radius*width*math.cos(a),cy+radius*.62*width*math.sin(a),cz))
    for k in range(len(rings)-1):
        for j in range(N):
            nj=(j+1)%N
            faces.append((k*N+j,k*N+nj,(k+1)*N+nj,(k+1)*N+j))
            texcoords.append(((j/N,1-rings[k][0]),((j+1)/N,1-rings[k][0]),((j+1)/N,1-rings[k+1][0]),(j/N,1-rings[k+1][0])))
    faces.extend([tuple(reversed(range(N))),tuple((len(rings)-1)*N+j for j in range(N))])
    texcoords.extend([tuple((j/N,1) for j in reversed(range(N))),tuple((j/N,0) for j in range(N))])
    me=bpy.data.meshes.new('Bruiser_Fang_Mesh')
    me.from_pydata(vertices,[],faces)
    uv=me.uv_layers.new(name='FangUV')
    for p,coords in zip(me.polygons,texcoords):
        for li,co in zip(p.loop_indices,coords): uv.data[li].uv=co
    ob=bpy.data.objects.new('Bruiser_Fang_'+str(idx+1),me)
    scene.collection.objects.link(ob)
    finish(ob,mat)
    # Dark binding around the root makes the attachment readable.
    cord((x-.026,y-.016,z-.022),(x+.026,y-.016,z-.022),.008,'Bruiser_NecklaceTie')
    cord((x,y,z+.004),(x,y-.016,z-.022),.007,'Bruiser_NecklaceTie')

assert not body.get('chest_refined')
assert len(body.data.materials)==1
assert sum(o.name.startswith('Bruiser_Fang_') for o in scene.objects)==5
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'Bruiser_PS1.blend'))
print('Original torso restored; five curved bone pendants fitted to a hanging leather cord. Club and shoulder unchanged.')
