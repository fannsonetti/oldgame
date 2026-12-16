using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal.EditorTools
{
    /// <summary>
    /// Fits the world's own rivers and lakes to their banks (2026-12-09). The river ribbons keep their left/right vertex pairs (the
    /// map, the water map and the grassland pass read them that way), but each edge vertex is moved along its cross line to the
    /// shoreline the terrain actually has, a little into the bank so the ground draws the edge, and pulled in on the inside of a
    /// bend so the ribbon never folds over itself. Lakes, ice and wetland pools become terrain-clipped grids flooded out from their
    /// old footprint, so their edges always end in the bank instead of hanging over lower ground. Repeatable: the river fit
    /// searches from the centre line each time and the lakes flood from the same levels.
    /// </summary>
    public static partial class PrimalWorldGenerator
    {
        const float ShoreOvershoot = .6f; // metres past the waterline that the mesh reaches into the bank
        const float RiverSeek = 40;       // metres either side of a ribbon's line searched for the terrain's own channel
        const float RiverFullDepth = 1.6f; // the most water a river carries over the lowest point of its bed

        [MenuItem("PRIMAL/World/Fit Water To Banks")]
        static void FitWaterMenu() => Debug.Log(FitWaterToBanks());

        public static string FitWaterToBanks()
        {
            var root = GameObject.Find("Primal World/Water"); if (!root) return "No Primal World/Water in the open scene.";
            var terrain = Terrain.activeTerrain; var log = new System.Text.StringBuilder("[Primal] Water fitted to its banks:");
            log.Append("\n  rivers: " + FitRivers(terrain, root.transform.Find("Rivers")));
            foreach (var (name, cell) in new[] { ("Lakes", 2f), ("Ice", 2f), ("Wetland Pools", 4f) })
                log.Append("\n  " + name + ": " + FloodFit(terrain, root.transform.Find(name), cell, name == "Lakes"));
            SeaMaterial(root.transform.Find("Ocean"));
            var fresh = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Water/Freshwater.mat"); if (fresh) SeeThrough(fresh);
            log.Append("\n  " + PrimalWaterMap.Bake());
            AssetDatabase.SaveAssets();
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(root.scene);
            return log.ToString();
        }

        static float GroundAt(Terrain t, float x, float z) => t.SampleHeight(new Vector3(x, 0, z)) + t.transform.position.y;

        /// <summary>The check: open edges of each fresh-water mesh that hang more than 8 cm over dry land (over the sea excepted).
        /// After a fit the grassland streams and ponds should show none over a metre; what remains is listed per body.</summary>
        [MenuItem("PRIMAL/World/Check Water Spills")]
        static void SpillMenu() => Debug.Log(WaterSpillReport());

        public static string WaterSpillReport()
        {
            var terrain = Terrain.activeTerrain; var log = new System.Text.StringBuilder("[Primal] Water edges over dry land:");
            foreach (var name in new[] { "Rivers", "Lakes", "Ice", "Wetland Pools", "Grassland Streams", "Grassland Ponds" })
            {
                var go = GameObject.Find("Primal World/Water/" + name); var mesh = go ? go.GetComponent<MeshFilter>()?.sharedMesh : null; if (!mesh) continue;
                var v = mesh.vertices; var t = mesh.triangles; var weld = new int[v.Length]; var at = new Dictionary<Vector3Int, int>();
                for (int i = 0; i < v.Length; i++) { var q = Vector3Int.RoundToInt(v[i] * 20); if (!at.TryGetValue(q, out weld[i])) at[q] = weld[i] = i; }
                var edges = new Dictionary<(int, int), int>();
                for (int i = 0; i < t.Length; i += 3) for (int e = 0; e < 3; e++)
                {
                    int a = weld[t[i + e]], b = weld[t[i + (e + 1) % 3]]; var key = a < b ? (a, b) : (b, a);
                    edges.TryGetValue(key, out int n); edges[key] = n + 1;
                }
                int spill = 0, big = 0; float worst = 0; var worstAt = Vector3.zero;
                foreach (var edge in edges)
                {
                    if (edge.Value != 1) continue;
                    var p = go.transform.TransformPoint((v[edge.Key.Item1] + v[edge.Key.Item2]) * .5f); float g = GroundAt(terrain, p.x, p.z);
                    if (g < SeaLevelWorld + .05f || p.y <= g + .08f) continue;
                    spill++; if (p.y - g > 1) big++; if (p.y - g > worst) { worst = p.y - g; worstAt = p; }
                }
                log.AppendFormat("\n  {0}: {1} edges ({2} over 1 m), worst {3:0.0} m at {4:0}", name, spill, big, worst, worstAt);
            }
            return log.ToString();
        }

        /// <summary>The body's geometry as the world generator made it, kept in Water/Sources the first time it is fitted, so every fit
        /// starts again from it. <paramref name="stillCurrent"/> says whether the kept copy still belongs to the scene's mesh; when the
        /// generator has rebuilt the body since, the new mesh becomes the source.</summary>
        static Mesh Source(MeshFilter filter, System.Func<Mesh, bool> stillCurrent)
        {
            string folder = Folder + "/Water/Sources", path = folder + "/" + filter.name + ".asset";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(Folder + "/Water", "Sources");
            var kept = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (kept && stillCurrent(kept)) return kept;
            if (kept) AssetDatabase.DeleteAsset(path);
            kept = Object.Instantiate(filter.sharedMesh); AssetDatabase.CreateAsset(kept, path);
            return kept;
        }

        // ================================================================ rivers
        static string FitRivers(Terrain terrain, Transform rivers)
        {
            var filter = rivers ? rivers.GetComponent<MeshFilter>() : null; if (!filter || !filter.sharedMesh) return "none";
            var mesh = filter.sharedMesh; var v = Source(filter, m => m.vertexCount == mesh.vertexCount).vertices; var uv = mesh.uv; if (uv.Length != v.Length) return "no uvs";
            int pairs = v.Length / 2, moved = 0, perched = 0, pinched = 0, recentred = 0, lowered = 0, folded = 0;
            var lips = new List<(Vector2 a, Vector2 b, Vector2 outward, float la, float lb)>();
            // runs of consecutive pairs (uv.y rises downstream; a drop or a jump starts the next river)
            var start = new List<int> { 0 };
            for (int k = 1; k < pairs; k++) if (uv[2 * k].y <= uv[2 * k - 2].y || (v[2 * k] + v[2 * k + 1] - v[2 * k - 2] - v[2 * k - 1]).magnitude * .5f > 20) start.Add(k); // centres, not edges: fitted edges can sit far apart
            start.Add(pairs);
            for (int r = 0; r + 1 < start.Count; r++)
            {
                int a = start[r], b = start[r + 1], n = b - a; if (n < 2) continue;
                var c = new Vector2[n]; var side = new Vector2[n]; var d = new float[2 * n]; var y = new float[n]; var halfOf = new float[n]; var shift = new float[n];
                for (int k = 0; k < n; k++)
                {
                    Vector3 l = rivers.TransformPoint(v[2 * (a + k)]), rr = rivers.TransformPoint(v[2 * (a + k) + 1]);
                    c[k] = new Vector2(l.x + rr.x, l.z + rr.z) * .5f; y[k] = (l.y + rr.y) * .5f;
                    side[k] = new Vector2(l.x - rr.x, l.z - rr.z).normalized; // toward the left vertex
                    halfOf[k] = Vector2.Distance(new Vector2(l.x, l.z), c[k]);
                    // where the terrain's own channel runs: the lowest ground across, a near point preferred over an equal far one
                    float best = float.MaxValue;
                    if (y[k] < GroundAt(terrain, c[k].x, c[k].y) + RiverFullDepth + .5f) continue; // sits in its channel: keep its line
                    for (float o = -RiverSeek; o <= RiverSeek; o += 1)
                    {
                        float g = GroundAt(terrain, c[k].x + side[k].x * o, c[k].y + side[k].y * o) + Mathf.Abs(o) * .04f;
                        if (g < best - .01f) { best = g; shift[k] = o; }
                    }
                }
                // the channel's line, smoothed so the river bends rather than zigzags, then the water no higher than a full channel over its bed
                var smooth = (float[])shift.Clone(); Smooth(smooth, 4);
                for (int k = 0; k < n; k++)
                {
                    c[k] += side[k] * smooth[k]; if (Mathf.Abs(smooth[k]) > 1) recentred++;
                    float bed = GroundAt(terrain, c[k].x, c[k].y);
                    if (y[k] > bed + RiverFullDepth) { y[k] = bed + RiverFullDepth; lowered++; }
                    if (k > 0 && y[k] > y[k - 1]) y[k] = y[k - 1]; // never runs uphill
                }
                for (int k = 0; k < n; k++)
                {
                    float half = halfOf[k];
                    if (GroundAt(terrain, c[k].x, c[k].y) >= y[k]) { d[2 * k] = d[2 * k + 1] = half; continue; } // a dry centre: nothing to fit to
                    for (int s = 0; s < 2; s++)
                    {
                        var dir = s == 0 ? side[k] : -side[k]; float found = -1, limit = half * 1.6f + 2;
                        // the first place out from the centre where the bank stands above the water (no further than a little past the
                        // river's own width: lower ground beyond that is a hillside below the river, which gets a bank instead)
                        for (float o = 0; o <= limit; o += .25f) if (GroundAt(terrain, c[k].x + dir.x * o, c[k].y + dir.y * o) >= y[k] + .02f) { found = o; break; }
                        if (found < 0) { d[2 * k + s] = half; perched++; continue; }
                        d[2 * k + s] = Mathf.Max(found + ShoreOvershoot, .75f);
                        if (Mathf.Abs(d[2 * k + s] - half) > .25f) moved++;
                    }
                }
                // each shore as one line: neighbouring vertices that found their bank at different distances would saw the edge into teeth
                for (int s = 0; s < 2; s++)
                {
                    var line = new float[n]; for (int k = 0; k < n; k++) line[k] = d[2 * k + s];
                    Smooth(line, 2); for (int k = 0; k < n; k++) d[2 * k + s] = line[k];
                }
                // a bend's inside: an edge vertex may not stand behind its neighbour along the flow, or the ribbon folds
                for (int pass = 0; pass < 6; pass++)
                    for (int k = 1; k < n; k++)
                        for (int s = 0; s < 2; s++)
                        {
                            float sg = s == 0 ? 1 : -1;
                            var tan = (c[k] - c[k - 1]).normalized; float step = Vector2.Distance(c[k], c[k - 1]);
                            var p0 = c[k - 1] + side[k - 1] * sg * d[2 * (k - 1) + s]; var p1 = c[k] + side[k] * sg * d[2 * k + s];
                            if (Vector2.Dot(p1 - p0, tan) >= step * .25f) continue;
                            // shrink whichever of the two reaches further out
                            int far = d[2 * k + s] >= d[2 * (k - 1) + s] ? 2 * k + s : 2 * (k - 1) + s; d[far] = Mathf.Max(.75f, d[far] * .85f); pinched++;
                        }
                // a line that doubles back on itself (where the generator joined two reaches) would sweep a sheet back over the
                // water: that section collapses onto the one before it
                for (int k = 2; k < n; k++)
                    if (Vector2.Dot(c[k] - c[k - 1], c[k - 1] - c[k - 2]) < 0)
                    { c[k] = c[k - 1]; side[k] = side[k - 1]; y[k] = y[k - 1]; d[2 * k] = d[2 * k - 2]; d[2 * k + 1] = d[2 * k - 1]; folded++; }
                for (int k = 0; k < n; k++)
                {
                    var l = c[k] + side[k] * d[2 * k]; var rr = c[k] - side[k] * d[2 * k + 1];
                    v[2 * (a + k)] = rivers.InverseTransformPoint(new Vector3(l.x, y[k], l.y));
                    v[2 * (a + k) + 1] = rivers.InverseTransformPoint(new Vector3(rr.x, y[k], rr.y));
                    // an edge with lower ground outside it (a river along a hillside): that bank gets a lip to hold the water
                    if (k == 0) continue;
                    for (int s = 0; s < 2; s++)
                    {
                        float sg = s == 0 ? 1 : -1;
                        var p0 = c[k - 1] + side[k - 1] * sg * d[2 * (k - 1) + s]; var p1 = c[k] + side[k] * sg * d[2 * k + s]; var mid = (p0 + p1) * .5f;
                        float level = (y[k - 1] + y[k]) * .5f, g = GroundAt(terrain, mid.x, mid.y);
                        if (g < level - .02f && g > SeaLevelWorld + .05f) lips.Add((p0, p1, (side[k - 1] + side[k]).normalized * sg, y[k - 1], y[k]));
                    }
                }
            }
            mesh.vertices = v; mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
            int raised = RaiseBanks(terrain, lips);
            return string.Format("{0} rivers; {4} sections moved onto their channel, {5} lowered into it; {1} edge vertices moved to the shoreline, {2} with no bank within reach, {3} pinched in on bends, {8} doubled-back sections collapsed; {6} low bank stretches given a lip ({7} terrain samples raised)",
                start.Count - 1, moved, perched, pinched, recentred, lowered, lips.Count, raised, folded);
        }

        const float SeaLevelWorld = -36; // the ocean surface (generator SeaY at 6 km)

        const float BankFlat = 2.5f, BankFall = .35f; // a bank's level top (two heightmap samples wide) and its back slope (about 19 degrees)

        /// <summary>Raises the ground just outside each low edge to the water's level: a level top, then a gentle fall into the
        /// existing slope. Only ever raises, so it is repeatable.</summary>
        static int RaiseBanks(Terrain terrain, List<(Vector2 a, Vector2 b, Vector2 outward, float la, float lb)> lips)
        {
            if (lips.Count == 0) return 0;
            var data = terrain.terrainData; var origin = terrain.transform.position; int res = data.heightmapResolution;
            float sx = data.size.x / (res - 1), sz = data.size.z / (res - 1); int raised = 0;
            foreach (var lip in lips)
            {
                float top = Mathf.Max(lip.la, lip.lb) + .12f, build = top - Mathf.Min(GroundAt(terrain, lip.a.x, lip.a.y), GroundAt(terrain, lip.b.x, lip.b.y));
                if (build > 1.5f) continue; // more than a natural levee: that would be a wall, not a bank (reported by the checks instead)
                float reach = BankFlat + build / BankFall;
                var ab = lip.b - lip.a;
                float x0 = Mathf.Min(lip.a.x, lip.b.x) - reach, x1 = Mathf.Max(lip.a.x, lip.b.x) + reach, z0 = Mathf.Min(lip.a.y, lip.b.y) - reach, z1 = Mathf.Max(lip.a.y, lip.b.y) + reach;
                int i0 = Mathf.Max(0, Mathf.FloorToInt((x0 - origin.x) / sx)), i1 = Mathf.Min(res - 1, Mathf.CeilToInt((x1 - origin.x) / sx));
                int j0 = Mathf.Max(0, Mathf.FloorToInt((z0 - origin.z) / sz)), j1 = Mathf.Min(res - 1, Mathf.CeilToInt((z1 - origin.z) / sz));
                var h = data.GetHeights(i0, j0, i1 - i0 + 1, j1 - j0 + 1); bool any = false;
                for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    var p = new Vector2(origin.x + i * sx, origin.z + j * sz);
                    if (Vector2.Dot(p - (lip.a + lip.b) * .5f, lip.outward) < -.3f) continue; // the water's side: left alone
                    float dist = DistanceToSegment(p, lip.a, lip.b); if (dist > reach) continue;
                    float u = Mathf.Clamp01(Vector2.Dot(p - lip.a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f)); // the bank follows the water's slope
                    float want = (Mathf.Lerp(lip.la, lip.lb, u) + .12f - Mathf.Max(0, dist - BankFlat) * BankFall - origin.y) / data.size.y;
                    if (want > h[j - j0, i - i0]) { h[j - j0, i - i0] = want; raised++; any = true; }
                }
                if (any) data.SetHeightsDelayLOD(i0, j0, h);
            }
            data.SyncHeightmap(); EditorUtility.SetDirty(data);
            return raised;
        }

        // ================================================================ lakes, ice, pools
        /// <summary>Rebuilds a flat water body (one level per connected sheet) as a grid of <paramref name="cell"/> metres: nodes are
        /// wet where the ground is under the level, flooded out from the old footprint (no further than 12 m past it), and a cell is
        /// kept when any corner is wet, so every edge ends on a dry node the terrain stands over.</summary>
        static string FloodFit(Terrain terrain, Transform body, float cell, bool waterShader)
        {
            var filter = body ? body.GetComponent<MeshFilter>() : null; if (!filter || !filter.sharedMesh) return "none";
            string current = AssetDatabase.GetAssetPath(filter.sharedMesh), fittedPath = Folder + "/Water/" + body.name + " (fitted).asset";
            var src = Source(filter, kept => current == fittedPath); var sv = src.vertices; var st = src.triangles;
            // the old footprint, per level: every node the old triangles cover
            var level = new Dictionary<long, float>(); var footprint = new HashSet<long>();
            long Key(int i, int j) => ((long)j << 32) ^ (uint)i;
            for (int n = 0; n < st.Length; n += 3)
            {
                Vector3 a = body.TransformPoint(sv[st[n]]), b = body.TransformPoint(sv[st[n + 1]]), c = body.TransformPoint(sv[st[n + 2]]);
                float area = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x); if (Mathf.Abs(area) < 1e-6f) continue;
                for (int j = Mathf.CeilToInt(Mathf.Min(a.z, b.z, c.z) / cell); j <= Mathf.FloorToInt(Mathf.Max(a.z, b.z, c.z) / cell); j++)
                for (int i = Mathf.CeilToInt(Mathf.Min(a.x, b.x, c.x) / cell); i <= Mathf.FloorToInt(Mathf.Max(a.x, b.x, c.x) / cell); i++)
                {
                    float x = i * cell, z = j * cell;
                    float u = ((b.x - x) * (c.z - z) - (b.z - z) * (c.x - x)) / area, s = ((c.x - x) * (a.z - z) - (c.z - z) * (a.x - x)) / area;
                    if (u < -.001f || s < -.001f || u + s > 1.001f) continue;
                    long k = Key(i, j); footprint.Add(k); level[k] = a.y;
                }
            }
            int reach = Mathf.CeilToInt(12 / cell); // the old square blocks miss the last metres of shore
            var wet = new Dictionary<long, float>(); var queue = new Queue<(int i, int j, float y, int far)>();
            foreach (var k in footprint)
            {
                int i = (int)(uint)(k & 0xffffffff), j = (int)(k >> 32); float y = level[k];
                if (GroundAt(terrain, i * cell, j * cell) < y && !wet.ContainsKey(k)) { wet[k] = y; queue.Enqueue((i, j, y, 0)); }
            }
            int leaks = 0;
            while (queue.Count > 0)
            {
                var q = queue.Dequeue();
                foreach (var (di, dj) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int i = q.i + di, j = q.j + dj; long k = Key(i, j); if (wet.ContainsKey(k)) continue;
                    if (GroundAt(terrain, i * cell, j * cell) >= q.y) continue;
                    int far = footprint.Contains(k) ? 0 : q.far + 1;
                    if (far > reach) { leaks++; continue; } // the basin is open here: report it rather than flood the land
                    wet[k] = q.y; queue.Enqueue((i, j, q.y, far));
                }
            }
            // cells with a wet corner; the dry corners take the level of a wet one
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var t = new List<int>(); var index = new Dictionary<(long, int), int>();
            var cells = new HashSet<long>();
            foreach (var k in wet.Keys) { int i = (int)(uint)(k & 0xffffffff), j = (int)(k >> 32); for (int a = -1; a <= 0; a++) for (int b = -1; b <= 0; b++) cells.Add(Key(i + a, j + b)); }
            foreach (var k in cells)
            {
                int i = (int)(uint)(k & 0xffffffff), j = (int)(k >> 32); float y = float.MinValue;
                var corner = new[] { Key(i, j), Key(i, j + 1), Key(i + 1, j + 1), Key(i + 1, j) };
                foreach (var ck in corner) if (wet.TryGetValue(ck, out float wy)) y = Mathf.Max(y, wy);
                var ids = new int[4];
                for (int n = 0; n < 4; n++)
                {
                    var ck = (corner[n], Mathf.RoundToInt(y * 100)); // sheets at different levels never share a vertex
                    if (!index.TryGetValue(ck, out ids[n]))
                    {
                        int ci = i + (n >= 2 ? 1 : 0), cj = j + (n == 1 || n == 2 ? 1 : 0);
                        var p = new Vector3(ci * cell, y, cj * cell); index[ck] = ids[n] = v.Count;
                        v.Add(body.InverseTransformPoint(p)); uv.Add(waterShader ? new Vector2(p.x, p.z) : new Vector2(p.x, p.z) * .1f);
                        col.Add(waterShader ? new Color(1, 1, 0, 1) : Color.white);
                    }
                }
                t.Add(ids[0]); t.Add(ids[1]); t.Add(ids[2]); t.Add(ids[0]); t.Add(ids[2]); t.Add(ids[3]);
            }
            var mesh = new Mesh { name = body.name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetColors(col); if (waterShader) mesh.SetUVs(1, new Vector2[v.Count]); mesh.SetTriangles(t, 0);
            var up = new Vector3[v.Count]; for (int n = 0; n < up.Length; n++) up[n] = Vector3.up; mesh.normals = up; mesh.RecalculateBounds();
            if (current.StartsWith(Folder + "/Water/") && current != fittedPath) AssetDatabase.DeleteAsset(current); // the generator's blocks: kept in Sources now
            AssetDatabase.DeleteAsset(fittedPath); AssetDatabase.CreateAsset(mesh, fittedPath); // replace outright: copying into the old asset leaves stale GPU buffers
            filter.sharedMesh = mesh; EditorUtility.SetDirty(filter);
            return string.Format("{0} -> {1} vertices, {2} wet nodes, {3} open-basin leaks held back", sv.Length, v.Count, wet.Count, leaks);
        }

        /// <summary>The sea gets the water shader too, so the coast fades from clear shallows to deep blue instead of a hard line.</summary>
        static void SeaMaterial(Transform ocean)
        {
            var r = ocean ? ocean.GetComponent<MeshRenderer>() : null; if (!r || !r.sharedMaterial) return;
            var mat = r.sharedMaterial; mat.shader = Shader.Find("Primal/PS1 Water");
            mat.SetColor("_Color", new Color(.12f, .27f, .37f)); mat.SetColor("_Shallow", new Color(.30f, .50f, .46f)); mat.SetColor("_FoamColor", new Color(.86f, .92f, .94f));
            mat.SetFloat("_DepthRange", 6); mat.SetFloat("_ShoreFade", 1.2f); mat.SetFloat("_Texels", 6); mat.SetFloat("_Flow", 1.2f); mat.SetFloat("_Falls", 0);
            mat.SetVector("_Clarity", new Vector4(.4f, .96f, 0, 0)); mat.SetFloat("_Cull", (float)CullMode.Off); mat.SetFloat("_ZWrite", 1);
            var filter = ocean.GetComponent<MeshFilter>(); var mesh = filter ? filter.sharedMesh : null;
            if (mesh) { var c = new Color[mesh.vertexCount]; for (int n = 0; n < c.Length; n++) c[n] = new Color(1, 1, 0, 1); mesh.colors = c; mesh.SetUVs(1, new Vector2[c.Length]); EditorUtility.SetDirty(mesh); }
            EditorUtility.SetDirty(mat);
        }
    }
}
