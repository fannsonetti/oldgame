"""Helpers for modelled hair and beards in the user's live Blender, run through the Blender MCP.
   ns={}; exec(open(r'<workspace>/tools/blender_work.py').read(), ns); W=ns['Work'](r'<workspace>', 'Work | Hair')
   Each agent owns ONE scene. The window's active scene, every other scene and every datablock outside it stay untouched."""
import bpy, json, math, os
from mathutils import Vector
OFF = {'M': -.5, 'F': .5}                       # heads stand side by side; object origins carry the offset, mesh data stays in rig space

class Work:
    def __init__(self, root, scene):
        self.root, self.tag = root.replace('\\', '/').rstrip('/'), scene
        self.scene = bpy.data.scenes.get(scene) or bpy.data.scenes.new(scene)
        self.models = json.load(open(self.root + '/data/models.json'))
        self.names = self.models['OriginalM']['names']

    def _mat(self, sex):
        n = f'{self.tag} | Head {sex}'
        m = bpy.data.materials.get(n)
        if not m:
            m = bpy.data.materials.new(n); m.use_nodes = True
            t = m.node_tree.nodes.new('ShaderNodeTexImage'); t.interpolation = 'Closest'
            b = next(x for x in m.node_tree.nodes if x.type == 'BSDF_PRINCIPLED'); b.inputs['Roughness'].default_value = 1
            m.node_tree.links.new(t.outputs['Color'], b.inputs['Base Color'])
        return m

    def atlas(self, sex, png):
        """show a PNG made by tools/atlas.js on the heads and hair of one sex"""
        n = f'{self.tag} | Atlas {sex}'; im = bpy.data.images.get(n)
        if im: im.filepath = png; im.reload()
        else: im = bpy.data.images.load(png); im.name = n
        node = next(x for x in self._mat(sex).node_tree.nodes if x.type == 'TEX_IMAGE'); node.image = im; self._mat(sex).node_tree.nodes.active = node

    def _object(self, name, part, sex, tris):
        old = bpy.data.objects.get(name)
        if old: me = old.data; bpy.data.objects.remove(old); bpy.data.meshes.remove(me)
        b = part['base']; me = bpy.data.meshes.new(name)
        me.from_pydata([b[i:i+3] for i in range(0, len(b), 3)], [], [t[:3] for t in tris])
        uv = me.uv_layers.new(name='UVMap').data
        for p, t in zip(me.polygons, tris):
            for c, li in enumerate(p.loop_indices): uv[li].uv = t[3+2*c:5+2*c]
        me.materials.append(self._mat(sex)); o = bpy.data.objects.new(name, me); o.location.x = OFF[sex]
        self.scene.collection.objects.link(o)
        for i, w in enumerate(part.get('weights', [])):
            for j in range(0, len(w), 2):
                g = self.names[w[j]]; (o.vertex_groups.get(g) or o.vertex_groups.new(name=g)).add([i], w[j+1], 'REPLACE')
        return o

    def body(self, sex, model='Original'):
        """reference head and torso, not to be edited"""
        p = self.models[model + sex]['parts']['Body']
        return self._object(f'{self.tag} | Body {sex}', p, sex, [t for k in p['tris'] for t in (p['tris'][k] if k == 'head' else [[*t[:3], *[.09, .79]*3] for t in p['tris'][k]])])

    def load(self, mesh, sex):
        """existing shape from the workspace's data/hair_meshes.json -> editable object"""
        h = json.load(open(self.root + '/data/hair_meshes.json'))[mesh][sex]
        return self._object(f'{self.tag} | {mesh} | {sex}', h, sex, h['tris']['head'])

    def new(self, mesh, sex, verts, faces, uvs, weights=None):
        """verts in rig space; faces any polygon; uvs per face corner (0-1 in the 128x64 atlas); weights [{bone: w}] or None = all Head"""
        tris = []
        for f, u in zip(faces, uvs):
            for k in range(1, len(f) - 1): tris.append([f[0], f[k], f[k+1], *u[0], *u[k], *u[k+1]])
        ws = weights or [{'Head': 1}] * len(verts)
        return self._object(f'{self.tag} | {mesh} | {sex}', {'base': [c for v in verts for c in v], 'weights': [[x for g, a in w.items() for x in (self.names.index(g), a)] for w in ws]}, sex, tris)

    def export(self, mesh, sexes='MF'):
        """objects -> data/hair_meshes.json of the workspace. Body and age keys are kept only if no vertex moved."""
        f = self.root + '/data/hair_meshes.json'; H = json.load(open(f)); out = []
        for s in sexes:
            o = bpy.data.objects[f'{self.tag} | {mesh} | {s}']; me = o.data; me.calc_loop_triangles(); uv = me.uv_layers.active.data
            base = [round(c, 5) for v in me.vertices for c in v.co]; w = []
            for v in me.vertices:
                g = [(o.vertex_groups[x.group].name, x.weight) for x in v.groups if x.weight > 1e-4]; t = sum(a for _, a in g)
                w.append([x for n, a in g for x in (self.names.index(n), round(a / t, 4))] if t else [self.names.index('Head'), 1])
            tris = [[*t.vertices, *[round(c, 5) for li in t.loops for c in uv[li].uv]] for t in me.loop_triangles]
            old = H.get(mesh, {}).get(s); same = old and len(old['base']) == len(base) and max(abs(a-b) for a, b in zip(old['base'], base)) < 2e-5
            H.setdefault(mesh, {})[s] = {'base': base, 'keys': old['keys'] if same else {}, 'weights': w, 'tris': {'head': tris}}; out.append((s, len(tris), 'keys kept' if same else 'keys cleared'))
        tmp = f + '.tmp'; json.dump(H, open(tmp, 'w'), separators=(',', ':')); os.replace(tmp, f); return out

    def show(self, *meshes):
        """only these shapes and the bodies are visible in renders"""
        for o in self.scene.collection.all_objects:
            if o.type == 'MESH': o.hide_render = not ('| Body ' in o.name or any(f'| {m} |' in o.name for m in meshes))

    def render(self, out, yaw=0, pitch=0, size=(900, 500), scale=1.6, z=1.53):
        """picture of this scene without touching the user's window; then look(image=out). yaw in degrees, 0 = front, 90 = side, 180 = back"""
        s = self.scene; n = self.tag + ' | Camera'; c = bpy.data.objects.get(n)
        if not c: c = bpy.data.objects.new(n, bpy.data.cameras.new(n)); s.collection.objects.link(c)
        # ponytail: one camera sees both heads side by side, so each head is turned instead of the camera
        for o in s.collection.all_objects:
            if o.type == 'MESH': o.rotation_euler.z = math.radians(yaw)
        c.data.type = 'ORTHO'; c.data.ortho_scale = scale; a = math.radians(pitch); c.location = (0, -4*math.cos(a), z + 4*math.sin(a)); c.rotation_euler = (math.pi/2 - a, 0, 0)
        s.camera = c; r = s.render; r.engine = 'BLENDER_WORKBENCH'; r.resolution_x, r.resolution_y = size; r.resolution_percentage = 100; r.filepath = out
        s.display.shading.light = 'STUDIO'; s.display.shading.show_specular_highlight = False; s.display.shading.color_type = 'TEXTURE'; s.display.render_aa = 'OFF'; s.view_settings.view_transform = 'Standard'
        bpy.ops.render.render(write_still=True, scene=s.name)
        for o in s.collection.all_objects:
            if o.type == 'MESH': o.rotation_euler.z = 0
        return out

    def save(self, path):
        """persist this scene alone; never saves the user's live file"""
        bpy.data.libraries.write(path, {self.scene}, fake_user=True)
