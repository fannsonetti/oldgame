using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal.EditorTools
{
    /// <summary>
    /// Builds LOD1..LOD3 for every tree from its authored (LOD0) meshes, with the same materials and the same texel density:
    /// wood becomes thinner-sided tubes along the original limbs, foliage becomes fewer, slightly larger leaf cards. LOD0 is
    /// never touched. Re-runnable; writes the meshes to World/TreeLods and adds an LODGroup to the model and scatter prefabs.
    /// </summary>
    public static class TreeLodBuilder
    {
        const string MeshDir = "Assets/Primal/World/TreeLods";
        static readonly string[] TreeKinds = { "Pine", "Broadleaf", "Tall", "Acacia", "Dead" };

        /// <summary>Switch distances, in multiples of the tree's largest dimension, at a LOD bias of 1 and a 75 degree view
        /// (GameSettings keeps the bias between 0.8 and 1.5).</summary>
        static readonly float[] Distance = { 3, 5.5f, 8.5f };
        /// <summary>The same for trees of many hundred leaf cards (TreeModelBuilder), ten times as heavy up close.</summary>
        static readonly float[] DenseDistance = { .6f, 1.6f, 4 };
        const int DenseCards = 400;

        [MenuItem("PRIMAL/World/Build Tree LODs")]
        static void Menu() => Debug.Log(Run());

        public static string Run()
        {
            var paths = new List<string>();
            var models = TreeKinds.SelectMany(EnvironmentModels.Slots).Concat(new[] { "OldOak", "MootOak", "BrookOak", "TwinOak_Tall", "TwinOak_Scarred" });
            paths.AddRange(models.Select(m => "Assets/Primal/Resources/Vegetation/Environment/Prefabs/" + m + ".prefab"));
            foreach (var kind in TreeKinds)
                for (int n = 0; n < EnvironmentModels.Slots(kind).Length; n++) paths.Add("Assets/Primal/World/ScatterPrefabs/" + kind + "_" + n + ".prefab");
            paths.Add("Assets/Primal/World/GrasslandModels/Prefabs/Broken Oak Branches.prefab"); // the two great snags
            var built = new Dictionary<string, (Mesh mesh, Material[] materials)[]>(); var log = new System.Text.StringBuilder();
            foreach (var path in paths) log.Append(Apply(path, built));
            AssetDatabase.SaveAssets();
            return "Tree LODs on " + paths.Count + " prefabs, " + built.Count + " models:" + log;
        }

        public static string Apply(string path, Dictionary<string, (Mesh mesh, Material[] materials)[]> built = null)
        {
            if (!File.Exists(path)) return "\n missing " + path;
            built = built ?? new Dictionary<string, (Mesh, Material[])[]>();
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var old = root.GetComponent<LODGroup>(); if (old) Object.DestroyImmediate(old);
                for (int i = root.transform.childCount - 1; i >= 0; i--)
                    if (TreeLod.IsLod(root.transform.GetChild(i).name)) Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
                var full = root.GetComponentsInChildren<MeshRenderer>(true);
                var shape = root.GetComponent<TrunkShape>(); var trunk = root.transform.Find("Tree Bark");
                if (full.Length == 0 || !shape || !trunk) return "\n not a tree: " + path;
                var mesh = trunk.GetComponent<MeshFilter>().sharedMesh;
                string source = AssetDatabase.GetAssetPath(mesh), key = Path.GetFileNameWithoutExtension(source).Replace("_PS1", "");
                bool notable = source.Contains("/Notable/");
                var materials = new List<Material>();
                foreach (var r in full) foreach (var m in r.sharedMaterials) if (m && !materials.Contains(m)) materials.Add(m);
                if (!built.TryGetValue(key, out var levels))
                    built[key] = levels = new[] { 1, 2, 3 }.Select(level =>
                    {
                        var reduced = Reduce(root, shape, materials, level, notable, out var used);
                        return (Store(key, level, reduced), used);
                    }).ToArray();

                var lods = new LOD[4]; float view = 2 * Mathf.Tan(75 * .5f * Mathf.Deg2Rad);
                lods[0].renderers = full;
                for (int level = 1; level <= 3; level++)
                {
                    var go = new GameObject("LOD" + level, typeof(MeshFilter), typeof(MeshRenderer)); go.transform.SetParent(root.transform, false);
                    go.GetComponent<MeshFilter>().sharedMesh = levels[level - 1].mesh;
                    var r = go.GetComponent<MeshRenderer>(); r.sharedMaterials = levels[level - 1].materials;
                    r.shadowCastingMode = full[0].shadowCastingMode; r.receiveShadows = full[0].receiveShadows;
                    r.lightProbeUsage = full[0].lightProbeUsage; r.reflectionProbeUsage = full[0].reflectionProbeUsage;
                    lods[level].renderers = new Renderer[] { r };
                }
                var distance = source.Contains("/TreeModels/") ? DenseDistance : Distance;
                for (int i = 0; i < 4; i++)
                {
                    lods[i].screenRelativeTransitionHeight = i < 3 ? 1 / (view * distance[i]) : 0; // LOD3 never culls: streaming and the far plane do
                    lods[i].fadeTransitionWidth = .1f;
                }
                var group = root.AddComponent<LODGroup>();
                group.fadeMode = LODFadeMode.CrossFade; group.animateCrossFading = true;
                group.SetLODs(lods); group.RecalculateBounds();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                return "\n " + Path.GetFileNameWithoutExtension(path) + ": " + full.Sum(r => Tris(r.GetComponent<MeshFilter>().sharedMesh)) + " / " + string.Join(" / ", levels.Select(l => Tris(l.mesh).ToString()));
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static long Tris(Mesh m) => Enumerable.Range(0, m.subMeshCount).Sum(i => (long)m.GetIndexCount(i) / 3);

        static Mesh Store(string key, int level, Mesh mesh)
        {
            if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder("Assets/Primal/World", "TreeLods");
            string path = MeshDir + "/" + key + " LOD" + level + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            mesh.name = key + " LOD" + level;
            if (!existing) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
            // refilled in place (keeps every reference); EditorUtility.CopySerialized left meshes that drew wrongly
            existing.Clear();
            existing.name = mesh.name; existing.indexFormat = mesh.indexFormat;
            existing.vertices = mesh.vertices; existing.normals = mesh.normals; existing.uv = mesh.uv; existing.colors = mesh.colors;
            existing.subMeshCount = mesh.subMeshCount;
            for (int i = 0; i < mesh.subMeshCount; i++) existing.SetTriangles(mesh.GetTriangles(i), i);
            existing.RecalculateBounds(); EditorUtility.SetDirty(existing); Object.DestroyImmediate(mesh);
            return existing;
        }

        // ------------------------------------------------------------------ reduction
        sealed class Out
        {
            public readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<Color> c = new List<Color>();
            public List<int>[] t;
            public int Add(Vector3 p, Vector3 normal, Vector2 tex, Color col) { v.Add(p); n.Add(normal); uv.Add(tex); c.Add(col); return v.Count - 1; }
        }

        sealed class Source
        {
            public Vector3[] v, n; public Vector2[] uv; public Color[] c; public Matrix4x4 m;
            public int Copy(Out o, int i) => o.Add(m.MultiplyPoint3x4(v[i]), m.MultiplyVector(n[i]).normalized, uv[i], c.Length > i ? c[i] : Color.white);
        }

        /// <summary>A connected piece of one submesh (a limb, the trunk, a leaf card), joined by position.</summary>
        sealed class Piece { public readonly List<int> tris = new List<int>(); public int[] verts; public Vector3 centre, axis; public float length, radius; }

        static List<Piece> Pieces(Source s, int[] tris, bool byEdge = false)
        {
            var parent = new Dictionary<Vector3, Vector3>();
            Vector3 Key(int i) => new Vector3(Mathf.Round(s.v[i].x * 1000), Mathf.Round(s.v[i].y * 1000), Mathf.Round(s.v[i].z * 1000));
            Vector3 Find(Vector3 k) { if (!parent.TryGetValue(k, out var p)) { parent[k] = k; return k; } return p == k ? k : parent[k] = Find(p); }
            // wood joins wherever it touches; leaves only along an edge, so fronds that meet in one point stay separate
            for (int t = 0; t < tris.Length; t += 3)
            {
                var a = Find(Key(tris[t]));
                if (!byEdge) { parent[Find(Key(tris[t + 1]))] = a; parent[Find(Key(tris[t + 2]))] = a; }
            }
            var face = new int[tris.Length / 3];
            for (int f = 0; f < face.Length; f++) face[f] = f;
            int Top(int f) => face[f] == f ? f : face[f] = Top(face[f]);
            if (byEdge)
            {
                var owner = new Dictionary<(Vector3, Vector3), int>();
                for (int f = 0; f < face.Length; f++)
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 p = Key(tris[f * 3 + k]), q = Key(tris[f * 3 + (k + 1) % 3]);
                        if (owner.TryGetValue((p, q), out int other) || owner.TryGetValue((q, p), out other)) face[Top(f)] = Top(other);
                        else owner[(p, q)] = f;
                    }
            }
            var pieces = new Dictionary<(Vector3, int), Piece>();
            for (int t = 0; t < tris.Length; t += 3)
            {
                var root = byEdge ? (Vector3.zero, Top(t / 3)) : (Find(Key(tris[t])), 0);
                if (!pieces.TryGetValue(root, out var piece)) pieces[root] = piece = new Piece();
                piece.tris.Add(tris[t]); piece.tris.Add(tris[t + 1]); piece.tris.Add(tris[t + 2]);
            }
            foreach (var p in pieces.Values)
            {
                p.verts = p.tris.Distinct().ToArray();
                var points = p.verts.Select(i => s.m.MultiplyPoint3x4(s.v[i])).ToArray();
                p.centre = points.Aggregate(Vector3.zero, (a, b) => a + b) / points.Length;
                var far = points.OrderByDescending(q => (q - p.centre).sqrMagnitude).First();
                var other = points.OrderByDescending(q => (q - far).sqrMagnitude).First();
                p.length = Vector3.Distance(far, other); p.axis = (other - far).normalized;
                p.radius = points.Average(q => Vector3.ProjectOnPlane(q - p.centre, p.axis).magnitude);
            }
            return pieces.Values.ToList();
        }

        static Mesh Reduce(GameObject root, TrunkShape shape, List<Material> materials, int level, bool notable, out Material[] used)
        {
            materials = new List<Material>(materials);
            var o = new Out { t = Enumerable.Range(0, materials.Count + 1).Select(_ => new List<int>()).ToArray() }; // one spare: the shared far bark
            var renderers = root.GetComponentsInChildren<MeshRenderer>(true).Where(r => !TreeLod.IsLod(r.name)).ToArray();
            var all = renderers.Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
            float height = Mathf.Max(all.size.x, all.size.y, all.size.z);
            bool conifer = renderers.Any(r => r.name == "Pine Foliage"); // their limbs show as bare sticks at distance
            bool dense = AssetDatabase.GetAssetPath(renderers[0].GetComponent<MeshFilter>().sharedMesh).Contains("/TreeModels/");
            var oak = AssetDatabase.LoadAssetAtPath<Material>("Assets/Primal/Resources/Vegetation/Environment/Materials/bark_oak.mat");
            foreach (var r in renderers)
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh;
                var s = new Source { v = mesh.vertices, n = mesh.normals, uv = mesh.uv, c = mesh.colors, m = root.transform.worldToLocalMatrix * r.transform.localToWorldMatrix };
                bool isTrunk = r.name == "Tree Bark", isRoots = r.name == "Stump Roots";
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    var material = r.sharedMaterials[sub]; var tris = mesh.GetTriangles(sub); if (tris.Length == 0) continue;
                    // at the lowest level (and so in the far tier) all dark barks are drawn as one, to merge into one mesh
                    var drawn = level == 3 && material.name.StartsWith("bark_") && !material.name.StartsWith("bark_birch") && !material.name.StartsWith("bark_beech") ? oak : material;
                    if (!materials.Contains(drawn)) materials.Add(drawn);
                    var into = o.t[materials.IndexOf(drawn)];
                    bool leaves = material.name.Contains("foliage"), bark = material.name.ToLowerInvariant().Contains("bark");
                    if (leaves) Cards(o, into, s, Pieces(s, tris, true), level, notable);
                    else if (isRoots || !bark) { if (level == 1 || level == 2 && notable) Copy(o, into, s, tris); } // flares and cut ends: near only
                    else
                    {
                        var pieces = Pieces(s, tris);
                        var trunk = isTrunk ? pieces.Where(p => p.verts.Any(i => i < shape.trunkVerts)).ToList() : new List<Piece>();
                        foreach (var p in trunk)
                            if (level == 1) Tube(o, into, s, p, shape.rot * Vector3.up, 5, notable ? 7 : 3);
                            else Tube(o, into, s, p, shape.rot * Vector3.up, level == 2 ? 4 : 3, level == 2 ? (notable ? 6 : 3) : (notable ? 3 : 1));
                        var limbs = pieces.Except(trunk).Where(p => p.length > height * (level == 1 ? .09f : .14f)).OrderByDescending(p => p.length * p.radius);
                        foreach (var p in limbs.Take(level == 1 ? (dense ? 24 : int.MaxValue) : level == 2 ? (notable ? 24 : 8) : (notable ? 9 : conifer ? 0 : 2)))
                            Tube(o, into, s, p, p.axis, level == 1 && p.radius > height * .012f ? 4 : 3, level == 1 ? 2 : level == 2 ? 2 : 1);
                    }
                }
            }
            var result = new Mesh { indexFormat = o.v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            result.SetVertices(o.v); result.SetNormals(o.n); result.SetUVs(0, o.uv); result.SetColors(o.c);
            var filled = Enumerable.Range(0, materials.Count).Where(i => o.t[i].Count > 0).ToArray(); // an empty submesh would still cost a draw
            used = filled.Select(i => materials[i]).ToArray();
            result.subMeshCount = filled.Length;
            for (int i = 0; i < filled.Length; i++) result.SetTriangles(o.t[filled[i]], i);
            result.RecalculateBounds();
            return result;
        }

        static void Copy(Out o, List<int> into, Source s, IEnumerable<int> tris)
        {
            var map = new Dictionary<int, int>();
            foreach (int i in tris) { if (!map.TryGetValue(i, out int j)) map[i] = j = s.Copy(o, i); into.Add(j); }
        }

        /// <summary>A limb redrawn with fewer sides and rings: ring centres, radii, tint and bark coordinates are read off the original.</summary>
        static void Tube(Out o, List<int> into, Source s, Piece p, Vector3 axis, int sides, int segments)
        {
            if (p.tris.Count / 3 <= sides * segments * 2) { Copy(o, into, s, p.tris); return; } // already as light
            var points = p.verts.Select(i => s.m.MultiplyPoint3x4(s.v[i])).ToArray();
            var along = points.Select(q => Vector3.Dot(q - p.centre, axis)).ToArray();
            float low = along.Min(), span = Mathf.Max(.001f, along.Max() - low);
            float uLow = p.verts.Min(i => s.uv[i].x), uSpan = p.verts.Max(i => s.uv[i].x) - uLow;
            if (uSpan > .75f) { uLow = 0; uSpan = Mathf.Max(1, Mathf.Round(uSpan)); } // less: half of a sheet with two barks side by side
            var rings = new List<(Vector3 centre, float radius, float v, Color col)>();
            for (int k = 0; k <= segments; k++)
            {
                // the ends take only the end vertices, so the limb keeps its full length and stays joined
                float at = k / (float)segments, width = k == 0 || k == segments ? .12f : .5f / segments;
                var near = Enumerable.Range(0, points.Length).Where(i => Mathf.Abs((along[i] - low) / span - at) <= width).ToArray();
                if (near.Length < 3) continue;
                var centre = near.Aggregate(Vector3.zero, (a, i) => a + points[i]) / near.Length;
                float t = near.Average(i => along[i]);
                if (k == 0 || k == segments) centre += axis * (low + span * at - t);
                rings.Add((centre, near.Average(i => Vector3.ProjectOnPlane(points[i] - centre, axis).magnitude),
                    near.Average(i => s.uv[p.verts[i]].y),
                    near.Aggregate(new Color(0, 0, 0, 0), (a, i) => a + (s.c.Length > 0 ? s.c[p.verts[i]] : Color.white)) / near.Length));
            }
            if (rings.Count < 2) { Copy(o, into, s, p.tris); return; }
            var x = Vector3.Cross(axis, Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.right).normalized; var z = Vector3.Cross(x, axis);
            int first = o.v.Count;
            foreach (var ring in rings)
                for (int k = 0; k <= sides; k++)
                {
                    float a = k * Mathf.PI * 2 / sides; var d = x * Mathf.Cos(a) + z * Mathf.Sin(a);
                    // an inscribed polygon looks thinner than the round it replaces
                    o.Add(ring.centre + d * ring.radius * (sides == 3 ? 1.2f : 1.08f), d, new Vector2(uLow + k * uSpan / sides, ring.v), ring.col);
                }
            for (int r = 0; r + 1 < rings.Count; r++)
                for (int k = 0; k < sides; k++)
                {
                    int a = first + r * (sides + 1) + k, b = a + sides + 1;
                    Face(o, into, a, b, a + 1); Face(o, into, a + 1, b, b + 1);
                }
        }

        static void Face(Out o, List<int> into, int a, int b, int c)
        {
            if (Vector3.Dot(Vector3.Cross(o.v[b] - o.v[a], o.v[c] - o.v[a]), o.n[a] + o.n[b] + o.n[c]) < 0) { int swap = b; b = c; c = swap; }
            into.Add(a); into.Add(b); into.Add(c);
        }

        /// <summary>Fewer, larger leaf cards. Those kept are spread as far apart as possible, outermost first, so the outline holds;
        /// each grows about a point pulled toward the crown's middle, so the growth does not widen the tree.</summary>
        static void Cards(Out o, List<int> into, Source s, List<Piece> cards, int level, bool notable)
        {
            if (cards.Count == 0) return;
            var heart = cards.Aggregate(Vector3.zero, (a, p) => a + p.centre) / cards.Count;
            int keep = level == 1 ? Mathf.CeilToInt(cards.Count * .6f) : level == 2 ? Mathf.Max(Mathf.CeilToInt(cards.Count * .35f), Mathf.Min(cards.Count, 9)) : Mathf.Min(cards.Count, notable ? 64 : 8);
            bool dense = cards.Count > DenseCards;
            if (dense) keep = Mathf.CeilToInt(cards.Count * (level == 1 ? .32f : level == 2 ? .14f : .045f));
            float grow = Mathf.Min(dense ? 4 : level == 1 ? 1.2f : level == 2 ? 1.5f : 2.4f, Mathf.Sqrt(cards.Count / (float)keep));
            var chosen = new List<Piece>();
            if (cards[0].tris.Count > 18) // conifer boughs and fronds: thinned evenly from foot to top, so no stretch of trunk goes bare
            {
                var sorted = cards.OrderBy(p => p.centre.y).ToList();
                for (int n = 0; n < keep; n++) chosen.Add(sorted[Mathf.Min(sorted.Count - 1, Mathf.RoundToInt(n * (sorted.Count - 1f) / Mathf.Max(1, keep - 1)))]);
            }
            else
            {
                var gap = cards.Select(p => (p.centre - heart).sqrMagnitude).ToArray();
                for (int n = 0; n < keep; n++)
                {
                    int best = 0; for (int i = 1; i < gap.Length; i++) if (gap[i] > gap[best]) best = i;
                    var p = cards[best]; gap[best] = -1; chosen.Add(p);
                    for (int i = 0; i < gap.Length; i++)
                        if (gap[i] >= 0) gap[i] = n == 0 ? (cards[i].centre - p.centre).sqrMagnitude : Mathf.Min(gap[i], (cards[i].centre - p.centre).sqrMagnitude);
                }
            }
            foreach (var p in chosen)
            {
                var pivot = p.centre + (heart - p.centre).normalized * (grow - 1) * p.length * .2f;
                int first = o.v.Count;
                bool bough = p.tris.Count > 12; // a ridged conifer strip (8 triangles), not a flat or tented card
                if (p.tris.Count <= 6 || bough && level == 1) Copy(o, into, s, p.tris);
                else
                {
                    // the vertices at the corners of the card's patch of the atlas: a quad, or for a bough a folded pair
                    // along its ridge (flat, it would vanish when seen edge on)
                    Vector2 lo = s.uv[p.verts[0]], hi = lo;
                    foreach (int i in p.verts) { lo = Vector2.Min(lo, s.uv[i]); hi = Vector2.Max(hi, s.uv[i]); }
                    int At(float u, float v) { var c = new Vector2(Mathf.Lerp(lo.x, hi.x, u), Mathf.Lerp(lo.y, hi.y, v)); return s.Copy(o, p.verts.OrderBy(i => (s.uv[i] - c).sqrMagnitude).First()); }
                    var rows = bough ? new[] { 0f, .5f, 1 } : new[] { 0f, 1 };
                    var grid = rows.Select(v => new[] { At(0, v), At(1, v) }).ToArray();
                    for (int r = 0; r + 1 < grid.Length; r++)
                        into.AddRange(new[] { grid[r][0], grid[r][1], grid[r + 1][1], grid[r][0], grid[r + 1][1], grid[r + 1][0] });
                }
                for (int i = first; i < o.v.Count; i++) o.v[i] = pivot + (o.v[i] - p.centre) * grow;
            }
        }
    }
}
