"""One connected, closed necklace mesh with a hanging front drape."""
import bpy,bmesh,math,shutil,json
from pathlib import Path
from mathutils import Vector
from mathutils.bvhtree import BVHTree
ROOT=Path(r'D:\Vibecoded\OldGame\Modeling')
scene=bpy.data.scenes['Bruiser_Approval']
bpy.context.window.scene=scene
if bpy.context.object and bpy.context.object.mode!='OBJECT':bpy.ops.object.mode_set(mode='OBJECT')
backup=ROOT/'Bruiser_PS1_before_necklace_loop.blend'
if not backup.exists():shutil.copy2(ROOT/'Bruiser_PS1.blend',backup)
body=bpy.data.objects['Bruiser_Body']
tree=BVHTree.FromPolygons([v.co for v in body.data.vertices],[list(p.vertices) for p in body.data.polygons],all_triangles=True)
def front(x,z):
    hit,*_=tree.ray_cast(Vector((x,-3,z)),Vector((0,1,0)),6)
    assert hit is not None,(x,z)
    return hit.y

# Catenary in the vertical plane: weight hangs below the neck rather than
# drawing a wide ring around the collarbone. Only collision clearance is fitted.
points=[]
for k in range(14):
    x=-.16+.32*k/13
    z=1.52+.22*(math.cosh(2.7*x/.16)-1)/(math.cosh(2.7)-1)
    free_y=-.066-.084*(1-(x/.16)**2)
    y=min(free_y,front(x,z)-.006)
    points.append(Vector((x,y,z)))
# Follow the sides and rear nape, closing back to the front without cut ends.
start_angle=math.atan2(points[-1].y,points[-1].x)
end_angle=math.pi-start_angle
for k in range(1,22):
    fraction=k/22
    angle=start_angle+(end_angle-start_angle)*fraction
    z=1.74+.028*math.sin(math.pi*fraction)
    radial=Vector((math.cos(angle),math.sin(angle),0))
    hit,*_=tree.ray_cast(Vector((0,0,z)),radial,.5)
    assert hit is not None
    points.append(hit+radial*.009)

verts=[];faces=[];materials=[];uvs=[]
def face(ids,mat,coords=None):
    faces.append(tuple(ids));materials.append(mat)
    uvs.append(coords if coords else [(0.25,0.25)]*len(ids))

# Shared four-sided rings make the entire leather loop a single watertight tube.
for k,p in enumerate(points):
    tangent=(points[(k+1)%len(points)]-points[(k-1)%len(points)]).normalized()
    if k<14:
        n=Vector((0,-1,0))
    else:
        n=Vector((p.x,p.y,0)).normalized()
    n=(n-tangent*n.dot(tangent)).normalized()
    down=tangent.cross(n).normalized()
    # Front + down, back + down, back + up, front + up.
    for a,b in [(1,1),(-1,1),(-1,-1),(1,-1)]:
        verts.append(tuple(p+.0048*(a*n+b*down)))

pendant_segments={1:0,3:1,6:2,9:3,11:4}
for k in range(len(points)):
    nk=(k+1)%len(points)
    for j in range(4):
        if k in pendant_segments and j==0:continue
        nj=(j+1)%4
        face((4*k+j,4*k+nj,4*nk+nj,4*nk+j),0)

for segment,idx in pendant_segments.items():
    p=points[segment].lerp(points[segment+1],.5)
    length=.16 if idx==2 else (.13 if idx in (1,3) else .10)
    width=.025 if idx==2 else .022
    opening=[segment*4,segment*4+1,(segment+1)*4+1,(segment+1)*4]
    rings=[]
    for t,scale in [(0,1),(.40,.78)]:
        cx=p.x+math.copysign(.012,p.x if p.x else 1)*t*t
        cz=p.z-.014-length*t
        # Slightly rounded front, while the back of the pendant rests on skin.
        cy=min(p.y-.005,front(cx,cz)-.013)
        ids=[]
        for dx,dy in [(-1,-1),(-1,1),(1,1),(1,-1)]:
            ids.append(len(verts))
            verts.append((cx+dx*width*scale,cy+dy*.007*scale,cz))
        rings.append(ids)
    # A short leather binding grows directly from the opening in the cord.
    for j in range(4):
        nj=(j+1)%4
        face((opening[j],opening[nj],rings[0][nj],rings[0][j]),0)
        face((rings[0][j],rings[0][nj],rings[1][nj],rings[1][j]),1,[(j/4,.85),(nj/4,.85),(nj/4,.5),(j/4,.5)])
    tip=len(verts)
    x=p.x+math.copysign(.012,p.x if p.x else 1)
    z=p.z-.014-length
    verts.append((x,front(x,z)-.006,z))
    for j in range(4):face((rings[1][j],rings[1][(j+1)%4],tip),1,[(.2,.5),(.6,.5),(.4,.1)])

me=bpy.data.meshes.new('Bruiser_Necklace_ConnectedMesh')
me.from_pydata(verts,[],faces)
me.materials.append(bpy.data.materials['Bruiser_NecklaceLeather'])
me.materials.append(bpy.data.materials['Bruiser_NecklaceBone'])
uv=me.uv_layers.new(name='NecklaceUV')
for p,mat,coords in zip(me.polygons,materials,uvs):
    p.material_index=mat
    for li,co in zip(p.loop_indices,coords):uv.data[li].uv=co
bm=bmesh.new();bm.from_mesh(me)
bmesh.ops.triangulate(bm,faces=list(bm.faces))
bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
# Joining objects alone does not weld the necklace: verify shared connectivity.
remaining=set(bm.verts);components=0
while remaining:
    components+=1;pending=[remaining.pop()]
    while pending:
        vertex=pending.pop()
        for edge in vertex.link_edges:
            other=edge.other_vert(vertex)
            if other in remaining:remaining.remove(other);pending.append(other)
boundary=sum(e.is_boundary for e in bm.edges)
nonmanifold=sum(not e.is_manifold for e in bm.edges)
assert components==1,components
assert boundary==0,boundary
assert nonmanifold==0,nonmanifold
bm.to_mesh(me);bm.free()
for old in list(scene.objects):
    if old.name.startswith(('Bruiser_Necklace','Bruiser_Fang_')):bpy.data.objects.remove(old,do_unlink=True)
ob=bpy.data.objects.new('Bruiser_Necklace',me)
bpy.data.collections['Bruiser_Asset'].objects.link(ob)
ob['asset_stage']='Model approval - no rig or animation'
ob['mesh_components']=1
ob['closed_loop']=True
ob['boundary_edges']=0
for p in me.polygons:p.use_smooth=False
bpy.ops.object.select_all(action='DESELECT');ob.select_set(True);bpy.context.view_layer.objects.active=ob
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'Bruiser_PS1.blend'))
print(json.dumps({'necklace_objects':1,'connected_mesh_components':components,'boundary_edges':boundary,'nonmanifold_edges':nonmanifold,'triangles':len(me.polygons)}))
