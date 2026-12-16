"""Reduce each fang to fourteen flat triangles and simplify the leather cord."""
import bpy, math, json
import numpy as np
from pathlib import Path
ROOT=Path(r'D:\Vibecoded\OldGame\Modeling')
scene=bpy.data.scenes['Bruiser_Approval']
for ob in list(scene.objects):
    if not ob.name.startswith('Bruiser_Fang_'): continue
    old=ob.data
    idx=int(ob.name.rsplit('_',1)[1])-1
    x,y,z=[(-.195,-.252,1.64),(-.10,-.282,1.59),(0,-.29,1.57),(.10,-.282,1.59),(.195,-.252,1.64)][idx]
    length=.17 if idx==2 else (.14 if idx in (1,3) else .105)
    radius=.030 if idx==2 else .026
    vertices=[]
    for t,width in [(0,1),(.40,.78)]:
        cx=x+math.copysign(.022,x if x else 1)*t*t
        cy=y-.016-.038*t*t
        cz=z-.017-length*t
        # A shallow rectangular cross section gives four broad planes.
        for dx,dy in [(-1,-1),(1,-1),(1,1),(-1,1)]:
            vertices.append((cx+dx*radius*width,cy+dy*radius*.37*width,cz))
    vertices.append((x+math.copysign(.022,x if x else 1),y-.054,z-.017-length))
    faces=[(0,2,1),(0,3,2)]
    for j in range(4):
        n=(j+1)%4
        faces.extend([(j,n,4+n),(j,4+n,4+j),(4+j,4+n,8)])
    me=bpy.data.meshes.new(ob.name+'_LowPoly')
    me.from_pydata(vertices,[],faces)
    me.materials.append(old.materials[0])
    uv=me.uv_layers.new(name='FangUV')
    for p in me.polygons:
        for li in p.loop_indices:
            vi=me.loops[li].vertex_index
            uv.data[li].uv=((vi%4)/4,1 if vi<4 else (.6 if vi<8 else 0))
        p.use_smooth=False
    ob.data=me
    assert len(me.polygons)==14

# Plain ivory pixels keep the large planes readable instead of adding fine grain.
im=bpy.data.images['Bruiser_NecklaceBone_tex']
im.scale(8,8)
pixels=np.ones((8,8,4),np.float32)
for row in range(8):
    color=(192,176,136) if row<6 else (160,144,112)
    pixels[row,:,:3]=np.array(color)/255
im.pixels.foreach_set(pixels.ravel()); im.save(); im.pack()

for ob in list(scene.objects):
    if not ob.name.startswith(('Bruiser_NecklaceCord','Bruiser_NecklaceTie')): continue
    old=ob.data
    # The cylinders remain in their local construction coordinates.
    radius=max(v.co.x for v in old.vertices)
    lo=min(v.co.z for v in old.vertices); hi=max(v.co.z for v in old.vertices)
    verts=[(radius*math.cos(j*math.pi/2),radius*math.sin(j*math.pi/2),h) for h in (lo,hi) for j in range(4)]
    faces=[(0,2,1),(0,3,2),(4,5,6),(4,6,7)]
    for j in range(4):
        n=(j+1)%4
        faces.extend([(j,n,4+n),(j,4+n,4+j)])
    me=bpy.data.meshes.new(ob.name+'_LowPoly')
    me.from_pydata(verts,[],faces)
    me.materials.append(old.materials[0]); me.uv_layers.new(name='CordUV')
    ob.data=me

bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'Bruiser_PS1.blend'))
print(json.dumps({'fang_triangles_each':14,'fang_triangles_total':70,'fang_texture':'8x8','cord_sides':4}))
