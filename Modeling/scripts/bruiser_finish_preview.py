"""Blend the revised chest into the retained shoulder skin and round the club tip."""
import bpy, math, numpy as np
from pathlib import Path
ROOT=Path(r'D:\Vibecoded\OldGame\Modeling')
with bpy.data.libraries.load(str(ROOT/'Bruiser_PS1_before_refinement.blend'), link=False) as (src,dst):
    dst.objects=['Bruiser_Body']
reference=dst.objects[0]
old_image=next(n.image for n in reference.data.materials[0].node_tree.nodes if n.type=='TEX_IMAGE')
pixels=np.array(old_image.pixels[:]).reshape(old_image.size[1],old_image.size[0],4)
image=bpy.data.images['Bruiser_Chest_tex']
new=np.array(image.pixels[:]).reshape(128,128,4)
triangles=[]
uv=reference.data.uv_layers.active.data
for p in reference.data.polygons:
    if p.normal.y<-.18:
        coords=np.array([(reference.data.vertices[reference.data.loops[li].vertex_index].co.x,reference.data.vertices[reference.data.loops[li].vertex_index].co.z) for li in p.loop_indices])
        if coords[:,1].max()<1.06 or coords[:,1].min()>1.80: continue
        uvs=np.array([uv[li].uv[:] for li in p.loop_indices])
        mat=np.column_stack((coords[0]-coords[2],coords[1]-coords[2]))
        if abs(np.linalg.det(mat))>1e-8:
            triangles.append((coords,uvs,np.linalg.inv(mat)))
for row in range(128):
    z=1.02+row/127*.77
    for col in range(128):
        x=(col/127-.5)*.96
        for coords,uvs,inv in triangles:
            a,b=inv@(np.array((x,z))-coords[2]); c=1-a-b
            if min(a,b,c)<-.005: continue
            texcoord=a*uvs[0]+b*uvs[1]+c*uvs[2]
            old=pixels[int(texcoord[1]*old_image.size[1])%old_image.size[1],int(texcoord[0]*old_image.size[0])%old_image.size[0],:3]
            # Smoothly meet the original texels at shoulder and abdomen seams.
            mask=min(1,max(0,(.37-abs(x))/.13))*min(1,max(0,(1.74-z)/.10))*min(1,max(0,(z-1.11)/.13))
            mask=mask*mask*(3-2*mask)
            residual=np.clip(old-old.mean(),-.07,.07)*.20
            new[row,col,:3]=(new[row,col,:3]+residual)*mask+old*(1-mask)
            break
image.pixels.foreach_set(new.astype(np.float32).ravel())
image.save(); image.pack()
bpy.data.objects.remove(reference,do_unlink=True)

# Round the previously flat distal end without changing the grip or silhouette.
club=bpy.data.objects['Bruiser_BoneClub']
grip=np.array((-1.035,-.015,1.015)); end=np.array((-1.48,-.035,.39))
direction=(end-grip)/np.linalg.norm(end-grip)
start=grip-direction*.27
length=np.linalg.norm(end-start)
for v in club.data.vertices:
    co=np.array(v.co[:]); t=np.dot(co-start,direction)/length
    if t>.93:
        radial=co-(start+direction*(length*t))
        # A worn, convex joint surface rather than a broad planar cut.
        v.co=co+direction*(.045*(1-min(1,np.linalg.norm(radial)/.19)))
club.data.update()
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'Bruiser_PS1.blend'))
print('Chest transitions blended; club end rounded and saved.')
