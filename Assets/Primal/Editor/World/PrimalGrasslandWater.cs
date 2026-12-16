using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal.EditorTools
{
    /// <summary>
    /// The grassland pass's waterways (2026-12-04): streams settled into their valleys with varying width and depth, pools on the
    /// bends and riffles on the steeps, cut banks and gravel bars, irregular ponds, one falls over a rock lip into its plunge pool,
    /// and the water itself as one terrain-clipped grid per kind, so streams, ponds and confluences meet without seams or overlaps.
    /// </summary>
    public static partial class PrimalWorldGenerator
    {
        /// <summary>One stream after layout: the centre line and, per point, the water surface, half-width, depth at the centre,
        /// signed curvature (+ turning left), ford share, flow speed and bank roughness. <c>lip</c>: the point at the top of the falls.</summary>
        sealed class Waterway
        {
            public string name; public List<Vector2> line; public float[] arc, surf, half, depth, bend, ford, speed, rough; public int lip = -1;
            public float Length => arc[arc.Length - 1];
            public Vector2 Tangent(int k) => (line[Mathf.Min(k + 1, line.Count - 1)] - line[Mathf.Max(k - 1, 0)]).normalized;
        }

        /// <summary>A point's relation to a stream: signed distance across (+ left of the flow), and the stream's values there.</summary>
        struct Reach { public int k; public float across, s, level, half, depth, bend, ford, speed, rough; public Vector2 dir; public bool beyondEnd; }

        static Reach Locate(Waterway w, int k, Vector2 p)
        {
            var best = new Reach { across = float.MaxValue };
            for (int a = k - 1; a <= k; a++)
            {
                int b = a + 1; if (a < 0 || b >= w.line.Count) continue;
                var ab = w.line[b] - w.line[a]; float len2 = ab.sqrMagnitude; if (len2 < 1e-6f) continue;
                float raw = Vector2.Dot(p - w.line[a], ab) / len2, u = Mathf.Clamp01(raw);
                var q = w.line[a] + ab * u; var off = p - q; float d = off.magnitude;
                if (d >= Mathf.Abs(best.across)) continue;
                float uv = a == w.lip ? (u < .5f ? 0 : 1) : u; // no slope across the falls: the step stands at the midpoint
                float side = ab.x * off.y - ab.y * off.x;
                best = new Reach
                {
                    k = u < .5f ? a : b, across = side >= 0 ? d : -d, dir = ab.normalized, s = w.arc[a] + u * Mathf.Sqrt(len2),
                    level = Mathf.Lerp(w.surf[a], w.surf[b], uv), half = Mathf.Lerp(w.half[a], w.half[b], u), depth = Mathf.Lerp(w.depth[a], w.depth[b], uv),
                    bend = Mathf.Lerp(w.bend[a], w.bend[b], u), ford = Mathf.Lerp(w.ford[a], w.ford[b], u), speed = Mathf.Lerp(w.speed[a], w.speed[b], u),
                    rough = Mathf.Lerp(w.rough[a], w.rough[b], u), beyondEnd = b == w.line.Count - 1 && raw > 1,
                };
            }
            return best;
        }

        /// <summary>How sharply the stream turns here: +1 hard left, -1 hard right (a 25 m radius counts as hard).</summary>
        static float Turn(float bend) => Mathf.Clamp(bend * 25, -1, 1);

        /// <summary>The ground a stream leaves at a point: a channel deeper under its outer bank, then the bank itself, steep and cut
        /// on the outside of a bend, a long gravel bar on the inside, gentle at a ford, and the valley side rising beyond.</summary>
        static float ChannelGround(Reach r, float valley)
        {
            float a = Mathf.Abs(r.across), turn = Turn(r.bend);
            if (a <= r.half)
            {
                float x = r.across / r.half, shape = (1 - x * x) * (1 - .5f * turn * x);
                return r.level - .05f - (r.depth - .05f) * Mathf.Max(0, shape);
            }
            float outer = -Mathf.Sign(r.across) * turn; // +1: this bank is on the outside of the bend
            float slope = outer > 0 ? Mathf.Lerp(.45f, 1.1f, outer) : Mathf.Lerp(.45f, .12f, -outer), shelf = outer > 0 ? Mathf.Lerp(1.4f, 1.1f, outer) : Mathf.Lerp(1.4f, 3.2f, -outer);
            slope = Mathf.Lerp(slope * r.rough, .14f, r.ford); shelf = Mathf.Lerp(shelf, 4, r.ford);
            float e = a - r.half;
            return r.level - .05f + Mathf.Min(e, shelf) * slope + Mathf.Max(0, e - shelf) * .22f + 4 * Sq(a / (r.half + valley));
        }

        /// <summary>A pond's outline: its radius at an angle, from a smooth wobble around the authored circle (sampled every 5 degrees).</summary>
        static float[] PondOutline(Pool pd, int index)
        {
            var radii = new float[72]; float wobble = pd.r < 10 ? .3f : .5f;
            for (int k = 0; k < radii.Length; k++)
            {
                float a = k * Mathf.PI * 2 / radii.Length, s = pd.r * .7f;
                float n = Fbm(pd.c.x + Mathf.Cos(a) * s, pd.c.y + Mathf.Sin(a) * s, 1 / Mathf.Max(6, pd.r * .9f), 2, 910 + index);
                radii[k] = pd.r * (1 - wobble * .45f + wobble * n);
            }
            return radii;
        }

        static float OutlineAt(float[] radii, Vector2 c, Vector2 p)
        {
            float a = Mathf.Atan2(p.y - c.y, p.x - c.x) / (Mathf.PI * 2) * radii.Length; if (a < 0) a += radii.Length;
            int i = (int)a % radii.Length; return Mathf.Lerp(radii[i], radii[(i + 1) % radii.Length], a - Mathf.Floor(a));
        }

        /// <summary>The deepest part of a pond sits off its centre, toward a seeded side.</summary>
        static Vector2 PondDeep(Pool pd, int index) { float a = index * 2.39f + 1.1f; return pd.c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * pd.r * .22f; }

        static float PondGround(Pool pd, float[] outline, Vector2 deep, float level, Vector2 p, float bank)
        {
            float d = Vector2.Distance(pd.c, p), rad = OutlineAt(outline, pd.c, p);
            if (d >= rad) return level + .22f + (d - rad) * bank;
            float shelf = S(rad, rad * .78f, d), bowl = S(rad * 1.05f, rad * .2f, Vector2.Distance(deep, p));
            return level - .08f - .22f * shelf - pd.depth * bowl;
        }

        // ================================================================ the water surfaces
        /// <summary>A water vertex's claim: which body owns it, its surface, flow and foam.</summary>
        struct Claim { public float level, speed, foam; public Vector2 flow, shift; public bool pond, snapped; public float rank; }

        /// <summary>Builds the stream and pond surfaces as one 1 m grid clipped by the carved ground: a quad is kept wherever any corner
        /// is under water, so the terrain draws every shoreline; quads spanning a step (the falls) are left to the falling sheet.</summary>
        static void WaterSurfaces(Waterway[] ways, Pool[] ponds, float[][] outlines, float[] pondLevel, float[] h, Rect2 hr,
            List<(Vector2 a, Vector2 b)> stones, Vector2[] impacts, System.Func<float, float, bool> inRiver, out Mesh streams, out Mesh pondMesh)
        {
            var claims = new Dictionary<long, Claim>();
            long Key(int i, int j) => ((long)j << 32) ^ (uint)i;
            void Offer(int i, int j, Claim c) { long key = Key(i, j); if (!claims.TryGetValue(key, out var old) || c.rank < old.rank) claims[key] = c; }
            for (int s = 0; s < ways.Length; s++)
            {
                var w = ways[s];
                // the falls mesh owns the water from FallsLead before the brink: vertices just past that line are pulled back onto it
                float brinkArc = w.lip >= 0 ? (w.arc[w.lip] + w.arc[w.lip + 1]) * .5f : float.MaxValue, cut = brinkArc - FallsLead;
                for (int k = 0; k < w.line.Count; k++)
                {
                    float reach = w.half[k] + 3.5f; var c = w.line[k];
                    for (int j = Mathf.FloorToInt(c.y - reach); j <= Mathf.CeilToInt(c.y + reach); j++)
                    for (int i = Mathf.FloorToInt(c.x - reach); i <= Mathf.CeilToInt(c.x + reach); i++)
                    {
                        var p = new Vector2(i, j); if ((p - c).sqrMagnitude > reach * reach) continue;
                        var r = Locate(w, k, p); if (r.beyondEnd || Mathf.Abs(r.across) > r.half + 3.5f || inRiver(i, j)) continue; // the river's own surface takes over
                        var shift = Vector2.zero; bool snapped = false;
                        if (r.s > cut && r.s < brinkArc + .01f)
                        {
                            if (r.s >= cut + 1) continue;
                            shift = r.dir * (cut - r.s); snapped = true;
                        }
                        float foam = .3f * r.ford + (r.speed > .65f && r.depth < .4f ? .2f : 0);
                        Offer(i, j, new Claim { level = r.level, speed = r.speed, flow = r.dir, foam = foam, rank = 10 + Mathf.Abs(r.across), shift = shift, snapped = snapped });
                    }
                }
            }
            for (int q = 0; q < ponds.Length; q++)
            {
                var pd = ponds[q]; float far = pd.r * 1.6f + 4;
                for (int j = Mathf.FloorToInt(pd.c.y - far); j <= Mathf.CeilToInt(pd.c.y + far); j++)
                for (int i = Mathf.FloorToInt(pd.c.x - far); i <= Mathf.CeilToInt(pd.c.x + far); i++)
                {
                    var p = new Vector2(i, j); float d = Vector2.Distance(pd.c, p), rad = OutlineAt(outlines[q], pd.c, p);
                    if (d > rad + 2.5f) continue;
                    // inside its outline a pond owns the water outright; on its margin a stream's own claim wins
                    Offer(i, j, new Claim { level = pondLevel[q], pond = true, rank = d < rad + .5f ? 0 : 20 + d - rad });
                }
            }
            var streamMesh = new WaterGrid(); var pondGrid = new WaterGrid();
            float Ground(float x, float z) => Grid(h, hr, x, z);
            foreach (var entry in claims)
            {
                int i = (int)(uint)(entry.Key & 0xffffffff), j = (int)(entry.Key >> 32);
                var corners = new long[] { Key(i, j), Key(i + 1, j), Key(i + 1, j + 1), Key(i, j + 1) };
                var c = new Claim[4]; bool whole = true, wet = false; float lo = float.MaxValue, hi = float.MinValue; int ponded = 0, snapped = 0;
                for (int n = 0; n < 4; n++)
                {
                    if (!claims.TryGetValue(corners[n], out c[n])) { whole = false; break; }
                    int ci = i + (n == 1 || n == 2 ? 1 : 0), cj = j + (n >= 2 ? 1 : 0);
                    if (c[n].level > Ground(ci, cj) + .01f) wet = true;
                    lo = Mathf.Min(lo, c[n].level); hi = Mathf.Max(hi, c[n].level); if (c[n].pond) ponded++; if (c[n].snapped) snapped++;
                }
                if (!whole || !wet || hi - lo > .35f || snapped == 4) continue; // four corners on the lead line: no water left there
                var target = ponded >= 2 ? pondGrid : streamMesh;
                var v = new int[4];
                for (int n = 0; n < 4; n++)
                {
                    int ci = i + (n == 1 || n == 2 ? 1 : 0), cj = j + (n >= 2 ? 1 : 0);
                    v[n] = target.Vertex(ci, cj, () =>
                    {
                        var cl = c[n]; var at = new Vector2(ci, cj); float foam = cl.foam, speed = cl.pond ? 0 : cl.speed; var flow = cl.pond ? Vector2.zero : cl.flow;
                        foreach (var f in impacts)
                        {
                            // a churn under the falls that breaks up as it spreads, the water pushed outward from the impact
                            float d = Vector2.Distance(f, at), ragged = d + (Noise(at.x * .55f, at.y * .55f) - .5f) * 2.6f;
                            foam = Mathf.Max(foam, .95f * (1 - S(.5f, 5.5f, ragged)));
                            float push = 1 - S(1, 8, d);
                            if (cl.pond && push > 0 && d > .01f) { flow = (at - f) / d * push; speed = Mathf.Max(speed, .85f * push); }
                        }
                        foreach (var st in stones) foam = Mathf.Max(foam, .65f * (1 - S(.5f, 1.6f, DistanceToSegment(at, st.a, st.b))));
                        float depth = cl.level - Ground(ci, cj);
                        return (new Vector3(ci + cl.shift.x, SeaY + cl.level, cj + cl.shift.y), new Color(Mathf.Clamp01(depth / 1.4f), 1 - Mathf.Clamp01(foam), speed, 1), flow);
                    });
                }
                target.Quad(v[0], v[3], v[2], v[1]);
            }
            streams = streamMesh.ToMesh("Grassland Streams"); pondMesh = pondGrid.ToMesh("Grassland Ponds");
        }

        /// <summary>The 1 m cells (keyed like the water grid) that a water mesh covers inside a rectangle, with its surface height there.</summary>
        static Dictionary<long, float> CoveredCells(MeshFilter filter, float x0, float z0, float x1, float z1)
        {
            var cells = new Dictionary<long, float>(); if (!filter || !filter.sharedMesh) return cells;
            var v = filter.sharedMesh.vertices; var t = filter.sharedMesh.triangles;
            for (int n = 0; n < v.Length; n++) v[n] = filter.transform.TransformPoint(v[n]);
            for (int n = 0; n < t.Length; n += 3)
            {
                Vector2 a = new Vector2(v[t[n]].x, v[t[n]].z), b = new Vector2(v[t[n + 1]].x, v[t[n + 1]].z), c = new Vector2(v[t[n + 2]].x, v[t[n + 2]].z);
                float lx = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), hx = Mathf.Max(a.x, Mathf.Max(b.x, c.x)), lz = Mathf.Min(a.y, Mathf.Min(b.y, c.y)), hz = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                if (hx < x0 || lx > x1 || hz < z0 || lz > z1) continue;
                float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x); if (Mathf.Abs(area) < 1e-6f) continue;
                for (int j = Mathf.CeilToInt(lz); j <= Mathf.FloorToInt(hz); j++)
                for (int i = Mathf.CeilToInt(lx); i <= Mathf.FloorToInt(hx); i++)
                {
                    var p = new Vector2(i, j);
                    float w0 = ((b.x - p.x) * (c.y - p.y) - (b.y - p.y) * (c.x - p.x)) / area, w1 = ((c.x - p.x) * (a.y - p.y) - (c.y - p.y) * (a.x - p.x)) / area;
                    if (w0 >= 0 && w1 >= 0 && w0 + w1 <= 1) cells[((long)j << 32) ^ (uint)i] = v[t[n]].y * w0 + v[t[n + 1]].y * w1 + v[t[n + 2]].y * (1 - w0 - w1);
                }
            }
            return cells;
        }

        /// <summary>The world's own river ribbons and lakes carry no flow: give the rivers their downstream direction (uv.y runs
        /// downstream, vertices come in left/right pairs) at an easy pace, and the lakes none, so the water shader reads them right.</summary>
        static void EncodeWorldWater(Transform water, bool flowing)
        {
            var filter = water ? water.GetComponent<MeshFilter>() : null; if (!filter || !filter.sharedMesh) return;
            var mesh = filter.sharedMesh; var v = mesh.vertices; var uv = mesh.uv; var flow = new Vector2[v.Length]; var colour = new Color[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                colour[i] = new Color(1, 1, flowing ? .45f : 0, 1);
                if (!flowing || uv.Length != v.Length) continue;
                bool ahead = i + 2 < v.Length && uv[i + 2].y > uv[i].y; int a = ahead ? i : i - 2, b = ahead ? i + 2 : i; // past a river's end, look back
                if (a >= 0 && uv[b].y > uv[a].y) flow[i] = new Vector2(v[b].x - v[a].x, v[b].z - v[a].z).normalized;
            }
            mesh.SetUVs(1, flow); mesh.colors = colour; UnityEditor.EditorUtility.SetDirty(mesh);
        }

        static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a; float u = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            return Vector2.Distance(p, a + ab * u);
        }

        /// <summary>Shared-vertex water mesh: position, colour (depth, 1 - foam, speed), flow direction in uv2, world xz in uv.</summary>
        sealed class WaterGrid
        {
            readonly Dictionary<long, int> index = new Dictionary<long, int>();
            readonly List<Vector3> v = new List<Vector3>(); readonly List<Color> c = new List<Color>();
            readonly List<Vector2> uv = new List<Vector2>(), flow = new List<Vector2>(); readonly List<int> t = new List<int>();
            public int Vertex(int i, int j, System.Func<(Vector3 p, Color col, Vector2 dir)> make)
            {
                long key = ((long)j << 32) ^ (uint)i;
                if (index.TryGetValue(key, out int n)) return n;
                var m = make(); v.Add(m.p); c.Add(m.col); flow.Add(m.dir); uv.Add(new Vector2(m.p.x, m.p.z));
                return index[key] = v.Count - 1;
            }
            public void Quad(int a, int b, int cc, int d) { t.Add(a); t.Add(b); t.Add(cc); t.Add(a); t.Add(cc); t.Add(d); }
            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(v); m.SetColors(c); m.SetUVs(0, uv); m.SetUVs(1, flow); m.SetTriangles(t, 0);
                var up = new Vector3[v.Count]; for (int k = 0; k < up.Length; k++) up[k] = Vector3.up; m.normals = up;
                m.RecalculateBounds(); return m;
            }
        }

        /// <summary>The stream grid stops this far before a falls' brink, on a line square to the flow; the falls mesh takes the
        /// water from that line, so the two share their edge vertex for vertex.</summary>
        const float FallsLead = 1.5f;

        /// <summary>Each falls, built after the rock that carries it (so a rebake of the landmarks rebuilds it too): it starts on the
        /// stream grid's last row of vertices, runs the lead to the brink, curls over it and pours down the rock face (never
        /// into it, never further out than the water's own throw), widening a little, and breaks into foam under the pool's
        /// surface; spray and roar at its foot.</summary>
        static void BakeFalls(Terrain terrain, Transform rocks, List<GrasslandPlan.Landmark> marks)
        {
            var waterRoot = GameObject.Find("Primal World/Water").transform;
            foreach (Transform old in new List<Transform>(waterRoot.Cast<Transform>()))
                if (old.name.StartsWith("Grassland Falls")) Object.DestroyImmediate(old.gameObject);
            var mat = WaterSurfaceMaterial("Waterfall", true);
            var surfaces = new List<Vector3>();
            foreach (string body in new[] { "Grassland Streams", "Grassland Ponds" })
            {
                var filter = waterRoot.Find(body)?.GetComponent<MeshFilter>(); if (!filter || !filter.sharedMesh) continue;
                foreach (var p in filter.sharedMesh.vertices) surfaces.Add(filter.transform.TransformPoint(p));
            }
            var faces = rocks.GetComponentsInChildren<MeshCollider>();
            int index = 0;
            foreach (var m in marks)
            {
                if (m.kind != "falls") continue;
                var dir = new Vector3(Mathf.Sin(m.yaw * Mathf.Deg2Rad), 0, Mathf.Cos(m.yaw * Mathf.Deg2Rad)); var side = new Vector3(-dir.z, 0, dir.x);
                var brink = new Vector3(m.x, m.y, m.z); var cut = brink - dir * FallsLead; float half = m.size;
                // the first row: the stream's own vertices on the cut line, across the channel
                var line = surfaces.FindAll(p => Mathf.Abs(Vector3.Dot(p - cut, dir)) < .05f && Mathf.Abs(Vector3.Dot(p - cut, side)) < half + 4 && Mathf.Abs(p.y - brink.y) < .6f);
                line.Sort((a, b) => Vector3.Dot(a - cut, side).CompareTo(Vector3.Dot(b - cut, side)));
                // only the water's own width: the wet vertices and the shore vertex either side (where the grid's last quads end)
                var top = new List<Vector3>();
                for (int l = 0; l < line.Count; l++)
                {
                    bool Wet(int q) => q >= 0 && q < line.Count && Ground(terrain, line[q]) < line[q].y - .02f;
                    if (Wet(l) || Wet(l - 1) || Wet(l + 1)) top.Add(line[l]);
                }
                if (top.Count < 2)
                {
                    Debug.LogWarning("[Primal] " + m.name + ": no stream edge on its lead line; the falls starts at its own width.");
                    top.Clear(); for (int l = 0; l <= 6; l++) top.Add(cut + side * Mathf.Lerp(-half, half, l / 6f));
                }
                var foot2 = new Vector3(m.x2, 0, m.z2); float pool = float.MaxValue, near = float.MaxValue;
                foreach (var p in surfaces)
                {
                    float d = (new Vector3(p.x, 0, p.z) - foot2).sqrMagnitude;
                    if (p.y < brink.y - 1 && d < near) { near = d; pool = p.y; }
                }
                if (pool == float.MaxValue) pool = Ground(terrain, foot2) + .4f;
                const float g = 9.81f, throwSpeed = 1.4f; const int drops = 12;
                float fall = Mathf.Sqrt(2 * Mathf.Max(brink.y - .2f - pool, .5f) / g);
                // the rows, as distance out from the brink and height, per lane (the rock face differs across the sheet)
                int lanes = top.Count;
                var rows = new List<Vector3[]>(); var shares = new List<float>();
                Vector3[] Row(System.Func<Vector3, float, Vector3> at) { var r = new Vector3[lanes]; for (int l = 0; l < lanes; l++) r[l] = at(top[l], l / (lanes - 1f) * 2 - 1); return r; }
                rows.Add(Row((p, x) => p)); shares.Add(0);
                rows.Add(Row((p, x) => p + dir * (FallsLead * .5f) + Vector3.up * (brink.y - p.y) * .5f)); shares.Add(0);
                rows.Add(Row((p, x) => new Vector3(p.x, brink.y, p.z) + dir * FallsLead)); shares.Add(.02f);
                rows.Add(Row((p, x) => new Vector3(p.x, brink.y - .06f, p.z) + dir * (FallsLead + .28f) + side * x * .03f)); shares.Add(.05f);
                var last = rows[rows.Count - 1];
                for (int n = 1; n <= drops; n++)
                {
                    float tau = fall * n / drops, y = brink.y - .2f - .5f * g * tau * tau, flung = .3f + throwSpeed * tau;
                    if (n == drops) y = pool - .35f;
                    var prev = last;
                    last = Row((p, x) =>
                    {
                        var lane = new Vector3(p.x, y, p.z) + dir * FallsLead + side * x * half * .25f * n / drops;
                        float rock = 0; // how far out the rock stands at this height: the water slides down its face
                        foreach (var face in faces)
                            if (face.Raycast(new Ray(lane + dir * 8, -dir), out var hit, 8 + 4)) rock = Mathf.Max(rock, Vector3.Dot(hit.point - lane, dir));
                        float outward = Mathf.Max(rock + .35f, .35f);
                        if (outward > flung + 2) outward = flung; // a rock that far out is not this falls' face
                        int l = Mathf.RoundToInt((x + 1) / 2 * (lanes - 1));
                        outward = Mathf.Max(outward, Vector3.Dot(prev[l] - lane, dir) - .25f); // never steps back toward the rock
                        return lane + dir * outward;
                    });
                    rows.Add(last); shares.Add((float)n / drops);
                }
                var v = new List<Vector3>(); var c = new List<Color>(); var uv = new List<Vector2>(); var t = new List<int>();
                var down = new float[lanes];
                for (int r = 0; r < rows.Count; r++)
                    for (int l = 0; l < lanes; l++)
                    {
                        if (r > 0) down[l] += Vector3.Distance(rows[r - 1][l], rows[r][l]);
                        float x = l / (lanes - 1f) * 2 - 1, across = Vector3.Dot(rows[r][l] - cut, side);
                        float thick = r < 3 ? 1 : Mathf.Lerp(1, .6f, Mathf.Abs(x)), foam = Mathf.Max(S(.55f, 1, shares[r]), r == 3 ? .3f : 0);
                        v.Add(rows[r][l]); c.Add(new Color(thick, 1 - foam, 1, 1)); uv.Add(new Vector2(across + half + 4, down[l]));
                    }
                for (int r = 0; r < rows.Count - 1; r++)
                    for (int l = 0; l < lanes - 1; l++)
                    {
                        int a = r * lanes + l, b = a + 1, d = a + lanes, e = d + 1;
                        t.Add(a); t.Add(d); t.Add(e); t.Add(a); t.Add(e); t.Add(b);
                    }
                var mesh = new Mesh { name = "Grassland Falls" };
                mesh.SetVertices(v); mesh.SetColors(c); mesh.SetUVs(0, uv); mesh.SetTriangles(t, 0);
                var normals = new Vector3[v.Count]; for (int k = 0; k < normals.Length; k++) normals[k] = -dir; mesh.normals = normals;
                mesh.RecalculateBounds();
                var falls = WaterMeshObject(waterRoot, index == 0 ? "Grassland Falls" : "Grassland Falls " + (index + 1), mesh, mat);
                var foot = (last[0] + last[lanes - 1]) * .5f; foot.y = pool;
                var spray = new GameObject("Falls Spray and Roar").transform; spray.SetParent(falls.transform, false);
                spray.position = foot; spray.rotation = Quaternion.LookRotation(dir);
                var fx = spray.gameObject.AddComponent<WaterfallFx>(); fx.width = 2 * half; fx.drop = brink.y - pool;
                index++;
            }
        }

        /// <summary>The surface material shared by the streams, ponds, rivers and lakes; the falls get their own with the sheet mode on.</summary>
        static Material WaterSurfaceMaterial(string name, bool falls)
        {
            string path = Folder + "/Water/" + name + ".mat";
            var mat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = Shader.Find("Primal/PS1 Water");
            if (!mat) { mat = new Material(shader); UnityEditor.AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader;
            mat.SetColor("_Color", new Color(.15f, .31f, .37f)); mat.SetColor("_Shallow", new Color(.12f, .24f, .24f)); mat.SetColor("_FoamColor", new Color(.86f, .92f, .94f));
            mat.SetFloat("_DepthRange", 1.8f); mat.SetFloat("_Texels", 6); // one texel density for the sheet and the water it pours from
            mat.SetFloat("_Flow", falls ? 1.4f : 1.2f); mat.SetFloat("_Falls", falls ? 1 : 0);
            mat.SetFloat("_Cull", (float)CullMode.Off); mat.SetFloat("_ZWrite", falls ? 0 : 1);
            SeeThrough(mat);
            UnityEditor.EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Shallow water shows its bed, and the surface is there from below as well.</summary>
        public static void SeeThrough(Material mat)
        {
            mat.SetVector("_Clarity", new Vector4(.44f, .88f, 0, 0)); mat.SetFloat("_Cull", (float)CullMode.Off);
            UnityEditor.EditorUtility.SetDirty(mat);
        }

        static GameObject WaterMeshObject(Transform parent, string name, Mesh mesh, Material mat)
        {
            string path = Folder + "/Water/" + name + ".asset";
            if (System.IO.File.Exists(path)) UnityEditor.AssetDatabase.DeleteAsset(path);
            UnityEditor.AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.GetComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }
    }
}
