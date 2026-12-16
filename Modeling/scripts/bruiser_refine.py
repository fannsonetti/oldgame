"""Refine the existing approval mesh in place, retaining its appearance and UVs."""
import bpy, bmesh, math, shutil, json
import numpy as np
from pathlib import Path
from mathutils import Vector

ROOT = Path(r'D:\Vibecoded\OldGame\Modeling')
OUT = ROOT / 'Bruiser'
scene = bpy.data.scenes['Bruiser_Approval']
bpy.context.window.scene = scene
backup = ROOT / 'Bruiser_PS1_before_refinement.blend'
if not backup.exists():
    shutil.copy2(ROOT / 'Bruiser_PS1.blend', backup)
body = bpy.data.objects['Bruiser_Body']
assert not body.get('chest_refined'), 'Refinement already applied; reopen the saved baseline to repeat.'

def image_material(name, rgb):
    h, w = rgb.shape[:2]
    im = bpy.data.images.new(name + '_tex', width=w, height=h, alpha=False)
    rgba = np.concatenate([np.clip(rgb, 0, 255) / 255, np.ones((h, w, 1))], axis=2)
    im.pixels.foreach_set(rgba.astype(np.float32).ravel())
    im.filepath_raw = str(OUT / (name.lower() + '_tex.png'))
    im.file_format = 'PNG'
    im.save()
    im.pack()
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bs = mat.node_tree.nodes.get('Principled BSDF')
    bs.inputs['Roughness'].default_value = 1
    bs.inputs['Specular IOR Level'].default_value = 0
    tx = mat.node_tree.nodes.new('ShaderNodeTexImage')
    tx.image = im
    tx.interpolation = 'Closest'
    mat.node_tree.links.new(tx.outputs['Color'], bs.inputs['Base Color'])
    return mat

# Add only enough chest topology to describe two pecs and a sternum.
bm = bmesh.new()
bm.from_mesh(body.data)
region = bm.faces.layers.int.get('region')
edges = [e for e in bm.edges if all(f[region] == 0 for f in e.link_faces)
         and all(1.21 < v.co.z < 1.73 and abs(v.co.x) < .43 for v in e.verts)]
bmesh.ops.subdivide_edges(bm, edges=edges, cuts=1, use_grid_fill=True)
for v in bm.verts:
    x, y, z = v.co
    if y < -.045 and 1.17 < z < 1.76 and abs(x) < .44:
        front = min(1, max(0, (-y - .045) / .12))
        pec = math.exp(-((abs(x)-.19)/.145)**2 - ((z-1.49)/.118)**2)
        sternum = math.exp(-(x/.045)**2 - ((z-1.47)/.19)**2)
        lower = math.exp(-((z-1.36)/.027)**2 - ((abs(x)-.19)/.19)**2)
        v.co.y -= front * (.072*pec - .012*sternum - .008*lower)
bmesh.ops.triangulate(bm, faces=list(bm.faces))
bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
bm.to_mesh(body.data)
bm.free()
body.data.update()

# Paint the chest on a planar UV island, avoiding enlarged noisy skin texels.
rng = np.random.default_rng(77)
rgb = np.zeros((128,128,3), float)
for row in range(128):
    z = 1.02 + row/127*.77
    for col in range(128):
        x = (col/127-.5)*.96
        ax = abs(x)
        shade = .97 + .07*math.exp(-((ax-.18)/.14)**2-((z-1.50)/.12)**2)
        shade -= .20*math.exp(-((z-(1.365-.10*ax))/.018)**2)*math.exp(-((ax-.18)/.20)**4)
        shade -= .095*math.exp(-(x/.018)**2-((z-1.48)/.15)**2)
        shade -= .09*math.exp(-((z-1.68)/.021)**2)*math.exp(-(x/.21)**2)
        shade -= .07*math.exp(-((ax-.075)/.06)**2)*math.exp(-((z-1.22)/.16)**2)
        color = np.array((166,106,71))*shade + rng.integers(-4,5)
        if ((ax-.175)/.014)**2+((z-1.415)/.011)**2 < 1:
            color = np.array((125,73,49))
        # Three deliberate ochre finger strokes rather than a crosshatched patch.
        stripe = x + .30*(z-1.5)
        if 1.405 < z < 1.605 and any(abs(stripe-s)<.014 for s in (-.12,-.185,-.25)):
            color = np.array((142,40,26)) + rng.integers(-5,6)
        rgb[row,col] = np.floor(color/8)*8+4
chest_mat = image_material('Bruiser_Chest', rgb)
body.data.materials.append(chest_mat)
chest_index = len(body.data.materials)-1
uv = body.data.uv_layers.active.data
regions = body.data.attributes['region'].data
for p in body.data.polygons:
    c = p.center
    if regions[p.index].value == 0 and p.normal.y < -.2 and 1.07 < c.z < 1.76:
        p.material_index = chest_index
        for li in p.loop_indices:
            co = body.data.vertices[body.data.loops[li].vertex_index].co
            uv[li].uv = ((co.x/.96)+.5, (co.z-1.02)/.77)
body['chest_refined'] = True
for ob in scene.objects:
    if 'Fang' in ob.name or 'NecklaceCord' in ob.name:
        ob.location.y -= .065

# One isotropic fur texture, mapped in physical space, prevents the old narrow
# atlas tile from stretching into long stripes across the shoulder.
fur = np.zeros((128,128,3), float)
for y in range(128):
    for x in range(128):
        grain = rng.integers(-5,6)
        clump = 7*math.sin(x*.43+y*.17)*math.sin(y*.54-x*.13)
        fur[y,x] = np.array((69,46,31)) + grain + clump
for _ in range(1800):
    x, y = rng.integers(0,128,2)
    length = int(rng.integers(2,5))
    color = np.array((89,62,40)) if rng.random()>.4 else np.array((47,31,22))
    for dy in range(length):
        fur[(y+dy)%128,(x+dy//3)%128] = color
fur = np.floor(fur/8)*8+4
fur_mat = image_material('Bruiser_ShoulderFur', fur)
for ob in list(scene.objects):
    if ob.name.startswith(('Bruiser_ShoulderPelt','Bruiser_PeltFringe')):
        ob.data.materials.clear()
        ob.data.materials.append(fur_mat)
        uv = ob.data.uv_layers.active.data
        for p in ob.data.polygons:
            world_n = ob.matrix_world.to_3x3() @ p.normal
            axis = max(range(3), key=lambda i:abs(world_n[i]))
            # Equal world units per UV unit on both axes; wrap seamlessly.
            axes = [(1,2),(0,2),(0,1)][axis]
            for li in p.loop_indices:
                co = ob.matrix_world @ ob.data.vertices[ob.data.loops[li].vertex_index].co
                uv[li].uv = (co[axes[0]]*1.55,co[axes[1]]*1.55)

# Replace only the club's geometry: a continuous curved femur with an expanded
# joint and unequal condyles, instead of intersecting spherical knobs.
old_club = bpy.data.objects['Bruiser_BoneClub']
bpy.data.objects.remove(old_club, do_unlink=True)
bone_rgb = np.zeros((128,64,3), float)
for y in range(128):
    t = y/127
    for x in range(64):
        grain = rng.integers(-5,6)
        streak = 6*math.sin(x*.5)+3*math.sin(x*.9+y*.08)
        color = np.array((191,172,130)) + grain + streak
        if t>.76: color -= (t-.76)*30
        # A few restrained natural fissures toward the heavy joint.
        if t>.79 and abs(x-(15+3*math.sin(t*23)))<.8: color -= 45
        if .30<t<.50:
            color = np.array((88,55,31)) + grain + (10 if int(t*128)%4==0 else 0)
        bone_rgb[y,x] = np.floor(color/8)*8+4
bone_mat = image_material('Bruiser_ClubBone', bone_rgb)
grip = Vector((-1.035,-.015,1.015))
end = Vector((-1.48,-.035,.39))
direction = (end-grip).normalized()
start = grip-direction*.27
length = (end-start).length
u = Vector((0,1,0)).cross(direction).normalized()
v = direction.cross(u).normalized()
specs = [(0,.048),(.055,.058),(.16,.052),(.29,.055),(.47,.063),(.64,.075),(.74,.102),(.81,.158),(.88,.205),(.94,.19),(1,.125)]
verts, faces, uv_faces = [], [], []
N=12
for t,r in specs:
    center = start+direction*(length*t)+u*(.055*math.sin(t*math.pi))
    for j in range(N):
        a=2*math.pi*j/N
        lobes=1+(.20*math.cos(2*a) if t>.80 else .035*math.cos(3*a))
        co=center + u*(math.cos(a)*r*lobes)+v*(math.sin(a)*r*.76)
        verts.append(tuple(co))
for k in range(len(specs)-1):
    for j in range(N):
        nj=(j+1)%N
        faces.append((k*N+j,k*N+nj,(k+1)*N+nj,(k+1)*N+j))
        uv_faces.append(((j/N,specs[k][0]),((j+1)/N,specs[k][0]),((j+1)/N,specs[k+1][0]),(j/N,specs[k+1][0])))
faces.append(tuple(reversed(range(N))))
uv_faces.append(tuple((j/N,0) for j in reversed(range(N))))
faces.append(tuple((len(specs)-1)*N+j for j in range(N)))
uv_faces.append(tuple((j/N,1) for j in range(N)))
mesh=bpy.data.meshes.new('Bruiser_BoneClub_Refined')
mesh.from_pydata(verts,[],faces)
mesh.materials.append(bone_mat)
uv=mesh.uv_layers.new(name='BoneUV')
for p,coords in zip(mesh.polygons,uv_faces):
    for li,coord in zip(p.loop_indices,coords): uv.data[li].uv=coord
bm=bmesh.new(); bm.from_mesh(mesh)
bmesh.ops.triangulate(bm,faces=list(bm.faces))
bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
bm.to_mesh(mesh); bm.free()
club=bpy.data.objects.new('Bruiser_BoneClub',mesh)
scene.collection.objects.link(club)
club['asset_stage']='Model approval - no rig or animation'
club['style']='Primal PS1 / flat shaded / nearest pixel textures'

for ob in scene.objects:
    if ob.get('asset_stage'):
        assert ob.data.uv_layers.active is not None
        assert all(len(p.vertices)==3 for p in ob.data.polygons)
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'Bruiser_PS1.blend'))
print('Refined mesh and textures saved; ready for preview render.')
