using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal.EditorTools
{
    /// <summary>
    /// Turns the life-size trees modelled in Modeling/World/Vegetation (exported to World/TreeModels) into the game's tree prefabs, at the
    /// sizes in <see cref="Trees"/>. The models are unchanged but for what felling needs: extra rings across the notch band, the trunk's
    /// vertices first in "Tree Bark", its roots in a part of their own, and wind sway and crown shading in the vertex colours.
    /// Re-runnable: meshes and prefabs are refilled in place and tuned materials are kept.
    /// </summary>
    public static class TreeModelBuilder
    {
        const string Dir = "Assets/Primal/World/TreeModels/", Prefabs = "Assets/Primal/Resources/Vegetation/Environment/Prefabs/", Tuned = "Assets/Primal/Resources/Vegetation/Environment/";

        /// <summary>Each model at the size it was modelled (scale 1 is life size), and the scatter prefab slots it fills (see EnvironmentModels).</summary>
        static readonly (string name, float scale, string kind, int[] slots)[] Trees =
        {
            ("Oak_01", 1, "Broadleaf", new[] { 0, 1 }), ("Beech_01", 1, "Broadleaf", new[] { 2 }), ("Birch_01", 1, "Broadleaf", new[] { 3, 4, 5 }),
            ("Spruce_01", 1, "Pine", new[] { 0, 1, 2 }), ("Pine_01", 1, "Pine", new[] { 3, 4, 5 }),
        };

        /// <summary>How far the foot of the trunk reaches underground, so it never floats on a slope.</summary>
        const float Sunk = .5f;
        /// <summary>Where the game's straight trunk starts, as on the older trees: the notch band (TrunkShape.NotchLow..NotchHigh) is then measured from just under the ground, however deep the model's own foot goes.</summary>
        const float Base = .2f;

        [MenuItem("PRIMAL/World/Build Tree Models")]
        static void Menu() => Debug.Log(Run());

        public static string Run()
        {
            var log = new System.Text.StringBuilder("Tree models:");
            foreach (var t in Trees)
            {
                log.Append(Build(t.name, t.name, t.scale, t.kind == "Pine"));
                log.Append(TreeLodBuilder.Apply(Prefabs + t.name + ".prefab"));
                foreach (int slot in t.slots) EnvironmentModelIntegration.WriteSlot(t.kind, slot, t.name);
            }
            AssetDatabase.SaveAssets();
            return log.ToString();
        }

        sealed class Part
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>(); public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<Color> c = new List<Color>(); public readonly List<int> t = new List<int>();
            readonly Dictionary<(Vector3, Vector2), int> known = new Dictionary<(Vector3, Vector2), int>();
            public void Corner(Vector3 p, Vector2 u) { if (!known.TryGetValue((p, u), out int i)) { known[(p, u)] = i = v.Count; v.Add(p); uv.Add(u); } t.Add(i); }

            /// <summary>Round wood: normals averaged over every face that meets at a point.</summary>
            public void Smooth()
            {
                var sum = new Dictionary<Vector3, Vector3>();
                for (int i = 0; i < t.Count; i += 3)
                {
                    var face = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    for (int k = 0; k < 3; k++) { sum.TryGetValue(v[t[i + k]], out var s); sum[v[t[i + k]]] = s + face; }
                }
                n.Clear(); foreach (var p in v) n.Add(sum[p].sqrMagnitude > 0 ? sum[p].normalized : Vector3.up);
            }
        }

        static string Build(string name, string source, float scale, bool conifer)
        {
            string path = Dir + source + ".fbx"; var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            if (!importer.isReadable || importer.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription)
            { importer.isReadable = true; importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription; importer.importAnimation = false; importer.SaveAndReimport(); }
            string key = source.ToLowerInvariant();
            var bark = Mat("bark_" + key, "bark_oak"); var foliage = Mat("env_foliage_" + key, "env_foliage");
            bool paired = bark.mainTexture.width == bark.mainTexture.height || source == "Birch_01"; // trunk bark on the left half, limb bark on the right

            var trunk = new Part(); var limbs = new Part(); var roots = new Part(); var leaves = new Part();
            foreach (var f in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshFilter>())
            {
                var mesh = f.sharedMesh; var uv = mesh.uv; var m = Matrix4x4.Scale(Vector3.one * scale) * f.transform.localToWorldMatrix;
                var v = mesh.vertices.Select(m.MultiplyPoint3x4).ToArray(); bool flip = m.determinant < 0;
                bool leafy = !f.name.Contains("trunk") && !f.name.Contains("roots") && !f.name.Contains("limbs") && !f.name.Contains("boughs"), stem = f.name.Contains("trunk") || f.name.Contains("roots");
                var materials = f.GetComponent<MeshRenderer>().sharedMaterials; var top = stem ? Tallest(mesh.triangles, v) : null;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    var t = mesh.GetTriangles(sub); float half = !paired || leafy ? -1 : materials[sub].name.Contains("copper") ? 1 : 0;
                    float inset = 1f / bark.mainTexture.width;
                    Vector2 Uv(Vector2 u) => half < 0 ? u : new Vector2(half * .5f + Mathf.Lerp(inset, .5f - inset, u.x), u.y);
                    for (int i = 0; i < t.Length; i += 3)
                    {
                        var into = leafy ? leaves : !stem ? limbs : top.Contains(v[t[i]]) ? trunk : roots;
                        into.Corner(v[t[i]], Uv(uv[t[i]])); into.Corner(v[t[i + (flip ? 2 : 1)]], Uv(uv[t[i + (flip ? 2 : 1)]])); into.Corner(v[t[i + (flip ? 1 : 2)]], Uv(uv[t[i + (flip ? 1 : 2)]]));
                    }
                }
            }
            if (trunk.v.Count == 0 || limbs.v.Count == 0 || roots.v.Count == 0 || leaves.v.Count == 0) throw new System.InvalidOperationException(name + ": a part is missing");

            // the foot of the trunk goes underground
            float foot = trunk.v.Min(p => p.y);
            for (int i = 0; i < trunk.v.Count; i++) if (trunk.v[i].y < foot + .02f) trunk.v[i] = new Vector3(trunk.v[i].x, Mathf.Min(foot, -Sunk), trunk.v[i].z);
            foot = Mathf.Min(foot, -Sunk);

            // the straight, evenly tapering trunk the game cuts logs from, laid through the modelled one
            float tip = trunk.v.Max(p => p.y); var centres = new List<(Vector3 at, float radius)>();
            for (int k = 1; k < 20; k++)
            {
                float y = Mathf.Lerp(foot, tip, k / 20f), reach = (tip - foot) / 18; var near = trunk.v.Where(p => Mathf.Abs(p.y - y) < reach).ToArray(); if (near.Length < 5) continue;
                var c = near.Aggregate(Vector3.zero, (a, p) => a + p) / near.Length;
                centres.Add((c, near.Average(p => new Vector2(p.x - c.x, p.z - c.z).magnitude)));
            }
            // it passes through the middle of the trunk where blows land, whatever the trunk does above
            var level = Ringed(trunk, new Vector3(0, 0, 0), Quaternion.identity).v; var low = Vector3.zero;
            for (int k = 6; k <= 18; k++)
            {
                var ring = level.Where(p => Mathf.Abs(p.y - k * TrunkShape.Ring) < .003f).ToArray();
                low += new Vector3((ring.Max(p => p.x) + ring.Min(p => p.x)) / 2, k * TrunkShape.Ring, (ring.Max(p => p.z) + ring.Min(p => p.z)) / 2) / 13;
            }
            var along = centres.Where(c => c.at.y > 2).Aggregate(Vector3.zero, (a, c) => a + (c.at - low).normalized).normalized;
            float bottom = -Base; var origin = low + along * ((bottom - low.y) / along.y); var rot = Quaternion.FromToRotation(Vector3.up, along); float height = (tip - bottom) / along.y;
            var line = centres.Where(c => c.at.y > .3f).Select(c => (x: c.at.y - bottom, y: c.radius)).ToArray(); float mx = line.Average(p => p.x), my = line.Average(p => p.y);
            float slope = line.Sum(p => (p.x - mx) * (p.y - my)) / line.Sum(p => (p.x - mx) * (p.x - mx)), r0 = my - slope * mx, r1 = Mathf.Max(.03f, r0 + slope * (tip - bottom));

            // a crooked foot is eased onto that line through the notch band (a few centimetres), so the stump and the log stay where the trunk was
            var middles = Enumerable.Range(3, 19).Select(k =>
            {
                var ring = level.Where(p => Mathf.Abs(p.y - k * TrunkShape.Ring) < .003f).ToArray();
                return new Vector3((ring.Max(p => p.x) + ring.Min(p => p.x)) / 2, k * TrunkShape.Ring, (ring.Max(p => p.z) + ring.Min(p => p.z)) / 2);
            }).ToArray();
            Vector3 Eased(Vector3 p)
            {
                float at = Mathf.Clamp(p.y / TrunkShape.Ring - 3, 0, middles.Length - 1); int i = Mathf.Min((int)at, middles.Length - 2);
                var middle = Vector3.Lerp(middles[i], middles[i + 1], at - i); var wanted = low + along * ((middle.y - low.y) / along.y);
                return p + new Vector3(wanted.x - middle.x, 0, wanted.z - middle.z) * Mathf.SmoothStep(1, 0, Mathf.InverseLerp(2.1f, 3.4f, p.y));
            }
            foreach (var part in new[] { trunk, limbs, roots, leaves }) for (int i = 0; i < part.v.Count; i++) part.v[i] = Eased(part.v[i]);

            foreach (var p in new[] { trunk, limbs, roots }) p.Smooth(); // no rings needed: the notch is cut by the bark's shader (ResourceField.CarveShaded)
            var measured = Ringed(trunk, origin, rot); float offAxis = OffAxis(measured, measured.v.Count, origin, rot); // rings only to measure by

            // colours: tint, and in alpha how far the wind moves it. Leaf normals bend outward and up, so cards turned from the sun are dark, not black
            float sway = conifer ? .3f : .45f; float High(Vector3 p) => Mathf.Clamp01((p.y - foot) / (tip - foot));
            foreach (var p in trunk.v) { float k = Mathf.Lerp(.8f, .92f, High(p)); trunk.c.Add(new Color(k, k, k, sway * High(p))); }
            foreach (var p in limbs.v) limbs.c.Add(new Color(.82f, .82f, .82f, sway * High(p)));
            foreach (var p in roots.v) { float k = Mathf.Lerp(.5f, .8f, Mathf.InverseLerp(-.05f, .15f, p.y)); roots.c.Add(new Color(k, k, k, 0)); }
            var crown = new Bounds(leaves.v[0], Vector3.zero); foreach (var p in leaves.v) crown.Encapsulate(p);
            foreach (var p in leaves.v)
            {
                var q = p - crown.center; if (conifer && source == "Spruce_01") q.y = 0; var e = crown.extents;
                float outward = Mathf.Clamp01(new Vector3(q.x / e.x, q.y / e.y, q.z / e.z).magnitude), k = Mathf.Lerp(.55f, .95f, outward) * Mathf.Lerp(.85f, 1, High(p));
                leaves.n.Add((q.normalized * .8f + Vector3.up * .8f).normalized); leaves.c.Add(new Color(k, k, k, .7f));
            }

            int trunkVerts = trunk.v.Count;
            foreach (int i in limbs.t) trunk.t.Add(i + trunkVerts);
            trunk.v.AddRange(limbs.v); trunk.n.AddRange(limbs.n); trunk.uv.AddRange(limbs.uv); trunk.c.AddRange(limbs.c);

            string prefab = Prefabs + name + ".prefab"; var root = new GameObject(name);
            try
            {
                var shape = root.AddComponent<TrunkShape>();
                shape.basePos = origin; shape.rot = rot; shape.r0 = r0; shape.r1 = r1; shape.height = height; shape.sway = sway; shape.trunkVerts = trunkVerts;
                var heights = leaves.v.Select(p => p.y).OrderBy(y => y).ToArray(); shape.crownStart = heights[heights.Length / 20] - bottom;
                var body = root.AddComponent<CapsuleCollider>(); body.radius = r0; body.height = height; body.center = Vector3.up * (bottom + height * .5f);
                // the bark's file names the tree for its LODs
                Child(root, "Tree Bark", Store(name, trunk), bark); Child(root, conifer ? "Pine Foliage" : "Leaves", Store(name + " leaves", leaves), foliage);
                Child(root, "Stump Roots", Store(name + " roots", roots), bark);
                PrefabUtility.SaveAsPrefabAsset(root, prefab);
                return "\n" + name + ": " + tip.ToString("0.0") + " m tall, crown " + Mathf.Max(crown.size.x, crown.size.z).ToString("0.0") + " m, r " + r0.ToString("0.00") + "-" + r1.ToString("0.00") + ", crown from " + shape.crownStart.ToString("0.0")
                    + ", lean " + Vector3.Angle(Vector3.up, along).ToString("0.0") + ", notch band off axis " + offAxis.ToString("0.00");
            }
            finally { Object.DestroyImmediate(root); }
        }

        static float OffAxis(Part trunk, int count, Vector3 origin, Quaternion rot)
        {
            float worst = 0; var inverse = Quaternion.Inverse(rot); var local = trunk.v.Take(count).Select(p => inverse * (p - origin)).ToArray();
            for (int k = 4; k <= 20; k++)
            {
                var ring = local.Where(q => Mathf.Abs(q.y - k * TrunkShape.Ring) < .01f).ToArray(); if (ring.Length < 3) throw new System.InvalidOperationException("no ring to notch at " + k * TrunkShape.Ring);
                worst = Mathf.Max(worst, new Vector2((ring.Max(q => q.x) + ring.Min(q => q.x)) / 2, (ring.Max(q => q.z) + ring.Min(q => q.z)) / 2).magnitude);
            }
            return worst;
        }

        static void Child(GameObject root, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); go.transform.SetParent(root.transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh; go.GetComponent<MeshRenderer>().sharedMaterial = material;
        }

        /// <summary>Points of the connected piece that reaches highest: the trunk, without its separately modelled roots.</summary>
        static HashSet<Vector3> Tallest(int[] t, Vector3[] v)
        {
            var parent = new Dictionary<Vector3, Vector3>();
            Vector3 Find(Vector3 p) { if (!parent.TryGetValue(p, out var q)) { parent[p] = p; return p; } while (q != parent[q]) q = parent[q] = parent[parent[q]]; return q; }
            for (int i = 0; i < t.Length; i += 3) { var a = Find(v[t[i]]); parent[Find(v[t[i + 1]])] = a; parent[Find(v[t[i + 2]])] = a; }
            var top = Find(v.OrderByDescending(p => p.y).First());
            return new HashSet<Vector3>(v.Where(p => Find(p) == top));
        }

        /// <summary>The trunk with a ring of vertices at every step of the band a tree can be notched in. Its surface does not change.</summary>
        static Part Ringed(Part from, Vector3 origin, Quaternion rot)
        {
            var up = rot * Vector3.up; var faces = new List<(Vector3 p, Vector2 u)[]>();
            for (int i = 0; i < from.t.Count; i += 3) faces.Add(Enumerable.Range(i, 3).Select(k => (from.v[from.t[k]], from.uv[from.t[k]])).ToArray());
            for (int ring = 3; ring * TrunkShape.Ring <= TrunkShape.NotchHigh + .11f; ring++)
            {
                float at = ring * TrunkShape.Ring; float D((Vector3 p, Vector2 u) c) { float d = Vector3.Dot(c.p - origin, up) - at; return Mathf.Abs(d) < .002f ? 0 : d; }
                var next = new List<(Vector3, Vector2)[]>();
                foreach (var f in faces)
                {
                    if (f.All(c => D(c) >= 0) || f.All(c => D(c) <= 0)) { next.Add(f); continue; }
                    foreach (int side in new[] { 1, -1 })
                    {
                        var poly = new List<(Vector3 p, Vector2 u)>();
                        for (int k = 0; k < 3; k++)
                        {
                            var a = f[k]; var b = f[(k + 1) % 3]; float da = D(a) * side, db = D(b) * side;
                            if (da >= 0) poly.Add(a);
                            if (da * db >= 0) continue;
                            bool swap = da < 0; var x = swap ? b : a; var y = swap ? a : b; if (side < 0) { var z = x; x = y; y = z; } // the same way round from both faces, so they stay joined
                            float s = D(x) / (D(x) - D(y)); poly.Add((Vector3.Lerp(x.p, y.p, s), Vector2.Lerp(x.u, y.u, s)));
                        }
                        for (int k = 1; k + 1 < poly.Count; k++) next.Add(new[] { poly[0], poly[k], poly[k + 1] });
                    }
                }
                faces = next;
            }
            var result = new Part(); foreach (var f in faces) foreach (var c in f) result.Corner(c.p, c.u);
            return result;
        }

        static Mesh Store(string name, Part part)
        {
            string path = Dir + name + ".asset"; var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path); bool fresh = !mesh;
            if (fresh) mesh = new Mesh(); else mesh.Clear();
            mesh.name = name; mesh.indexFormat = part.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(part.v); mesh.SetNormals(part.n); mesh.SetUVs(0, part.uv); mesh.SetColors(part.c); mesh.SetTriangles(part.t, 0); mesh.RecalculateBounds();
            if (fresh) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        /// <summary>A copy of the existing species' tuned material and texture settings around the new texture.</summary>
        static Material Mat(string name, string like)
        {
            string path = Dir + name + ".mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path); if (m) return m;
            var importer = (TextureImporter)AssetImporter.GetAtPath(Dir + name + ".png"); var settings = new TextureImporterSettings();
            var model = (TextureImporter)AssetImporter.GetAtPath(Tuned + "Textures/" + like + ".png"); model.ReadTextureSettings(settings); importer.SetTextureSettings(settings);
            importer.textureCompression = model.textureCompression; importer.maxTextureSize = model.maxTextureSize; importer.SaveAndReimport();
            m = new Material(AssetDatabase.LoadAssetAtPath<Material>(Tuned + "Materials/" + like + ".mat")) { mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + name + ".png") };
            AssetDatabase.CreateAsset(m, path); return m;
        }
    }
}
