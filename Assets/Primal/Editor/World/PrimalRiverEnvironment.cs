using System.Collections.Generic;
using Primal.Gameplay;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// The river environment pass (2026-12-04), run inside the grassland pass so it is rebuilt from the kept grassland every time:
    /// every waterway of the Early Access region (the three streams, the ponds, the South Run and the grassland bank of the Glacier
    /// River) is split into reaches of its own character (rocky stream, calm pool, gravel beach, rock narrows, vegetated bank,
    /// rapids, open floodplain). Each reach shapes its banks (cut outer banks, shelving inner bars, floodplain flats, islands),
    /// paints them (gravel, sand, raw soil, rock, damp ground; grass elsewhere) and lays its features out as plan zones and
    /// landmarks (reed beds, lilies, sedge, ferns and bushes, waterside trees with roots, boulders, fallen trees, driftwood, gravel
    /// and flint deposits), keeping crossings, drinking places and building land clear.
    /// </summary>
    public static partial class PrimalWorldGenerator
    {
        enum RiverCharacter { Rocky, Pool, Gravel, Narrows, Vegetated, Rapids, Floodplain }
        /// <summary>Off only to lay the pre-river ground back down (e.g. before re-settling authored scatter); leave on.</summary>
        public static bool SculptRiverBanks = true;

        /// <summary>One waterway as the river pass sees it: centre line, half-width, surface (above SeaY), curvature, which banks
        /// belong to the grassland, and per point its reach character, beach side and the taper toward the reach's ends.</summary>
        sealed class RiverRun
        {
            public string name; public bool big; public Waterway way;
            public List<Vector2> line; public float[] arc, half, level, bend, edge; public bool[] bankL, bankR; public int[] beach;
            public RiverCharacter[] reach; public int lip = -1;
            public float Length => arc[arc.Length - 1];
            public Vector2 Tangent(int k) => (line[Mathf.Min(k + 1, line.Count - 1)] - line[Mathf.Max(k - 1, 0)]).normalized;
            public float Weight(int k) => S(0, 12, edge[k]);
            public int At(float a) { int k = System.Array.BinarySearch(arc, a); return k >= 0 ? k : Mathf.Clamp(~k, 0, arc.Length - 1); }
            public bool Owns(int k, float side) => side >= 0 ? bankL[k] : bankR[k];
        }

        struct Island { public Vector2 c, dir; public float length, width, level; public bool big; }

        // ================================================================ the waterways and their reaches
        static List<RiverRun> RiverRuns(Waterway[] ways, Terrain terrain)
        {
            var runs = new List<RiverRun>();
            foreach (var w in ways)
            {
                int n = w.line.Count; var all = new bool[n]; for (int k = 0; k < n; k++) all[k] = true;
                runs.Add(new RiverRun { name = w.name, way = w, line = w.line, arc = w.arc, half = w.half, level = w.surf, bend = w.bend, bankL = all, bankR = (bool[])all.Clone(), lip = w.lip });
            }
            runs.AddRange(BigRivers(terrain));
            for (int r = 0; r < runs.Count; r++) Characterise(runs[r], r);
            return runs;
        }

        /// <summary>The world's river ribbons where they border or cross the grassland: centre line from each left/right vertex
        /// pair (uv.y runs downstream), and per point which bank lies in the grassland region.</summary>
        static List<RiverRun> BigRivers(Terrain terrain)
        {
            var runs = new List<RiverRun>();
            var mf = GameObject.Find("Primal World/Water/Rivers")?.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) return runs;
            var v = mf.sharedMesh.vertices; var uv = mf.sharedMesh.uv;
            var pts = new List<(Vector2 c, float half, float level, Vector2 aSide, bool a, bool b)>();
            void Close()
            {
                if (pts.Count < 16) { pts.Clear(); return; }
                int n = pts.Count; var line = new List<Vector2>(); var half = new float[n]; var level = new float[n]; var L = new bool[n]; var R = new bool[n];
                for (int k = 0; k < n; k++) { line.Add(pts[k].c); half[k] = pts[k].half; level[k] = pts[k].level; }
                for (int k = 0; k < n; k++)
                {
                    var t = (line[Mathf.Min(k + 1, n - 1)] - line[Mathf.Max(k - 1, 0)]).normalized; var left = P(-t.y, t.x);
                    bool aLeft = Vector2.Dot(pts[k].aSide, left) > 0; L[k] = aLeft ? pts[k].a : pts[k].b; R[k] = aLeft ? pts[k].b : pts[k].a;
                }
                L = Majority(L, 3); R = Majority(R, 3);
                // keep the stretches with a grassland bank
                int start = -1;
                for (int k = 0; k <= n; k++)
                {
                    bool any = k < n && (L[k] || R[k]);
                    if (any && start < 0) start = k;
                    if (!any && start >= 0)
                    {
                        if (k - start >= 12)
                        {
                            int a = Mathf.Max(0, start - 3), b = Mathf.Min(n, k + 3), count = b - a;
                            var run = new RiverRun { big = true, line = line.GetRange(a, count), half = Slice(half, a, count), level = Slice(level, a, count), bankL = Slice(L, a, count), bankR = Slice(R, a, count) };
                            run.arc = Arc(run.line); run.bend = new float[count];
                            for (int q = 1; q < count - 1; q++)
                            {
                                var t0 = (run.line[q] - run.line[q - 1]).normalized; var t1 = (run.line[q + 1] - run.line[q]).normalized;
                                run.bend[q] = Mathf.Asin(Mathf.Clamp(t0.x * t1.y - t0.y * t1.x, -1, 1)) / Mathf.Max(.5f * (run.arc[q + 1] - run.arc[q - 1]), .1f);
                            }
                            Smooth(run.bend, 3);
                            var mid = run.line[count / 2]; run.name = string.Format("River at ({0:0}, {1:0})", mid.x, mid.y);
                            runs.Add(run);
                        }
                        start = -1;
                    }
                }
                pts.Clear();
            }
            for (int i = 0; i + 1 < v.Length; i += 2)
            {
                if (i > 0 && uv.Length == v.Length && uv[i].y < uv[i - 2].y) Close(); // the next river in the mesh
                var a = mf.transform.TransformPoint(v[i]); var b = mf.transform.TransformPoint(v[i + 1]);
                var c = P((a.x + b.x) / 2, (a.z + b.z) / 2);
                if (c.x < GX0 + 10 || c.x > GX1 - 10 || c.y < GZ0 + 10 || c.y > GZ1 - 10) { Close(); continue; }
                var span = P(a.x - b.x, a.z - b.z); float w = span.magnitude; if (w < .1f) continue; span /= w;
                float off = w / 2 + 10;
                bool ga = WorldRegions.At(terrain, new Vector3(c.x + span.x * off, 0, c.y + span.y * off)) == Biomes.Grassland;
                bool gb = WorldRegions.At(terrain, new Vector3(c.x - span.x * off, 0, c.y - span.y * off)) == Biomes.Grassland;
                pts.Add((c, w / 2, (a.y + b.y) / 2 - SeaY, span, ga, gb));
            }
            Close();
            return runs;
        }

        static T[] Slice<T>(T[] a, int start, int count) { var s = new T[count]; System.Array.Copy(a, start, s, 0, count); return s; }
        static bool[] Majority(bool[] a, int r)
        {
            var o = new bool[a.Length];
            for (int k = 0; k < a.Length; k++) { int yes = 0, all = 0; for (int q = -r; q <= r; q++) { int i = k + q; if (i < 0 || i >= a.Length) continue; all++; if (a[i]) yes++; } o[k] = yes * 2 > all; }
            return o;
        }

        /// <summary>Splits a waterway into reaches. Streams follow their own water first (quick, shallow runs become rapids or rocky
        /// riffles, slack bends become pools, the falls a rock narrows); the rest takes the next character from a seeded bag that
        /// never repeats the one before, so no two neighbouring reaches look alike.</summary>
        static void Characterise(RiverRun run, int index)
        {
            int n = run.line.Count; var rng = new System.Random(4401 + index * 97);
            run.reach = new RiverCharacter[n]; run.edge = new float[n]; run.beach = new int[n];
            var bag = run.big
                ? new[] { RiverCharacter.Vegetated, RiverCharacter.Gravel, RiverCharacter.Floodplain, RiverCharacter.Pool, RiverCharacter.Rocky, RiverCharacter.Vegetated, RiverCharacter.Narrows, RiverCharacter.Gravel, RiverCharacter.Floodplain }
                : new[] { RiverCharacter.Vegetated, RiverCharacter.Gravel, RiverCharacter.Pool, RiverCharacter.Floodplain, RiverCharacter.Rocky, RiverCharacter.Vegetated, RiverCharacter.Narrows, RiverCharacter.Pool, RiverCharacter.Gravel, RiverCharacter.Floodplain };
            int pick = rng.Next(bag.Length); var prev = (RiverCharacter)(-1); float total = run.Length;
            for (float at = 0; at < total;)
            {
                float len = run.big ? 70 + 90 * (float)rng.NextDouble() : 40 + 70 * (float)rng.NextDouble();
                if (total - (at + len) < 30) len = total - at;
                int k0 = run.At(at), k1 = run.At(at + len);
                float speed = 0, pool = 0, drop = run.level[k0] - run.level[k1]; int count = 0;
                for (int k = k0; k <= k1; k++)
                {
                    count++; if (run.way == null) continue;
                    speed += run.way.speed[k]; pool += run.way.depth[k] > .7f ? 1 : 0;
                }
                speed /= Mathf.Max(count, 1); pool /= Mathf.Max(count, 1);
                RiverCharacter c;
                if (run.lip >= 0 && run.arc[run.lip] > at - 25 && run.arc[run.lip] < at + len + 25) c = RiverCharacter.Narrows;
                else if ((run.way != null && speed > .62f || run.big && drop / Mathf.Max(len, 1) > .007f) && prev != RiverCharacter.Rapids && prev != RiverCharacter.Rocky)
                    c = run.big && drop / Mathf.Max(len, 1) < .012f ? RiverCharacter.Rocky : RiverCharacter.Rapids;
                else if (run.way != null && pool > .4f && prev != RiverCharacter.Pool) c = RiverCharacter.Pool;
                else { do c = bag[pick++ % bag.Length]; while (c == prev); }
                int side = rng.NextDouble() < .5 ? 1 : -1;
                for (int k = k0; k <= k1; k++) { run.reach[k] = c; run.edge[k] = Mathf.Min(run.arc[k] - at, at + len - run.arc[k]); run.beach[k] = side; }
                prev = c; at += len;
            }
            for (int k = 0; k < n; k++) run.edge[k] = Mathf.Min(run.edge[k], run.arc[k], total - run.arc[k]); // fade in and out at the ends
        }

        /// <summary>Nearest waterway point for every cell of a grid, by distance to the water's edge.</summary>
        static void NearestRiver(List<RiverRun> runs, Rect2 g, float reach, out float[] edgeDist, out int[] who, out int[] at)
        {
            int count = g.w * g.h; var best = new float[count]; var w = new int[count]; var a = new int[count];
            for (int k = 0; k < count; k++) best[k] = float.MaxValue;
            for (int r = 0; r < runs.Count; r++)
                for (int k = 0; k < runs[r].line.Count; k++)
                {
                    int rr = r, kk = k; float half = runs[r].half[k]; var c = runs[r].line[k];
                    ForGrid(g, c.x, c.y, half + reach, (cell, d) => { float e = d - half; if (e < best[cell]) { best[cell] = e; w[cell] = rr; a[cell] = kk; } });
                }
            edgeDist = best; who = w; at = a;
        }

        /// <summary>Points the pass keeps clear of bank work and clutter: crossings, the falls and the ponds.</summary>
        static float KeepAway(Vector2 p, List<Vector2> keep, float near, float far)
        {
            float m = 1; foreach (var q in keep) m = Mathf.Min(m, S(near, far, Vector2.Distance(p, q))); return m;
        }

        // ================================================================ banks
        static void SculptRivers(List<RiverRun> runs, float[] h, Rect2 hr, List<Vector2> keep, Pool[] ponds, float[][] outlines, List<Island> islands, System.Text.StringBuilder log)
        {
            NearestRiver(runs, hr, 28, out var edgeDist, out var who, out var at);
            var orig = (float[])h.Clone();
            System.Threading.Tasks.Parallel.For(0, hr.h, j =>
            {
                for (int i = 0; i < hr.w; i++)
                {
                    int cell = j * hr.w + i; if (edgeDist[cell] == float.MaxValue) continue;
                    var p = P(hr.x0 + i * hr.cell, hr.z0 + j * hr.cell);
                    float guard = KeepAway(p, keep, 9, 16); if (guard <= 0) continue;
                    for (int q = 0; q < ponds.Length; q++) guard = Mathf.Min(guard, S(2, 7, Vector2.Distance(p, ponds[q].c) - OutlineAt(outlines[q], ponds[q].c, p)));
                    if (guard <= 0) continue;
                    float g = orig[cell]; h[cell] = Mathf.Lerp(g, BankGround(runs[who[cell]], who[cell], at[cell], p, g, (x, z) => Grid(orig, hr, x, z)), guard);
                }
            });
            // islands: long, low and gravel-fringed, in the wide calm reaches
            var rng = new System.Random(20261206);
            for (int r = 0; r < runs.Count; r++)
            {
                var run = runs[r]; float last = -999;
                for (int k = 0; k < run.line.Count; k++)
                {
                    var ch = run.reach[k];
                    if (ch != RiverCharacter.Floodplain && ch != RiverCharacter.Gravel && ch != RiverCharacter.Pool || run.edge[k] < 25 || run.arc[k] - last < (run.big ? 160 : 260)) continue;
                    if (run.half[k] < (run.big ? 4.5f : 1.9f) || Mathf.Abs(Turn(run.bend[k])) > .5f || KeepAway(run.line[k], keep, 25, 26) <= 0) continue;
                    if (rng.NextDouble() > (run.big ? .5 : .3)) { last = run.arc[k] - (run.big ? 100 : 180); continue; }
                    last = run.arc[k];
                    var t = run.Tangent(k); var left = P(-t.y, t.x);
                    float shift = run.bankL[k] && !run.bankR[k] ? .25f : run.bankR[k] && !run.bankL[k] ? -.25f : 0;
                    var isl = new Island { c = run.line[k] + left * shift * run.half[k], dir = t, big = run.big, level = run.level[k],
                        length = run.big ? 10 + 16 * (float)rng.NextDouble() : 3.5f + 2.5f * (float)rng.NextDouble(), width = run.half[k] * (run.big ? .38f : .42f) };
                    islands.Add(isl);
                    ForGrid(hr, isl.c.x, isl.c.y, isl.length / 2 + 3, (cell, d) =>
                    {
                        var off = P(hr.x0 + cell % hr.w * hr.cell, hr.z0 + cell / hr.w * hr.cell) - isl.c;
                        float q = IslandShape(isl, off); if (q > 1.3f) return;
                        float top = isl.level + .22f + (isl.big ? .55f : .3f) * (1 - S(0, 1, q));
                        h[cell] = Mathf.Max(h[cell], Mathf.Lerp(h[cell], top, S(1.3f, .85f, q)));
                    });
                }
            }
            log.AppendFormat("\n  river banks: {0} islands", islands.Count);
        }

        /// <summary>0 at an island's centre, 1 on its shore (an ellipse along the flow, roughened).</summary>
        static float IslandShape(Island isl, Vector2 off)
        {
            float u = Vector2.Dot(off, isl.dir) / (isl.length / 2), v = Vector2.Dot(off, P(-isl.dir.y, isl.dir.x)) / isl.width;
            return Mathf.Sqrt(u * u + v * v) * (1 + .25f * (Fbm(isl.c.x + off.x, isl.c.y + off.y, 1 / 4f, 2, 951) - .5f));
        }

        /// <summary>A bank point's new ground: never-level bank tops; eroded, steeper banks on the outside of bends; long shelving
        /// bars of sediment on the inside; rock shoulders in the narrows; wide flats on the floodplains; rough beds in the rapids.</summary>
        static float BankGround(RiverRun run, int r, int k, Vector2 p, float g, System.Func<float, float, float> ground)
        {
            var t = run.Tangent(k); var left = P(-t.y, t.x); float across = Vector2.Dot(p - run.line[k], left), side = across >= 0 ? 1 : -1;
            if (!run.Owns(k, side)) return g; // the far bank belongs to another region
            float half = run.half[k], e = Mathf.Abs(across) - half, lvl = run.level[k], turn = Turn(run.bend[k]);
            float outer = Mathf.Max(0, -side * turn), inner = Mathf.Max(0, side * turn);
            var ch = run.reach[k]; float n1 = Fbm(p.x, p.y, 1 / 7f, 2, 931 + r), n2 = Fbm(p.x, p.y, 1 / 31f, 2, 937 + r), t2 = g;
            if (e >= 0)
            {
                t2 += .35f * (n1 - .5f) * S(.6f, 2, e) * (1 - S(8, 16, e));
                // cut banks and narrows: the land behind is carried out to the water's edge, so the bank stands steep; never
                // higher than that land (no levees), the narrows with a little rock shoulder
                var outward = left * side; var behind = run.line[k] + outward * (half + 9 + 5 * n2);
                float land = Mathf.Min(ground(behind.x, behind.y), t2 + (ch == RiverCharacter.Narrows ? 2 : 1.3f)); // a bank, not a cliff
                float cut = Mathf.Clamp01(outer * (ch == RiverCharacter.Narrows || ch == RiverCharacter.Rocky ? 1.6f : ch == RiverCharacter.Floodplain || ch == RiverCharacter.Gravel ? .5f : 1.1f));
                if (ch == RiverCharacter.Narrows) cut = Mathf.Max(cut, .75f);
                if (cut > .05f && land > t2) t2 = Mathf.Lerp(t2, land + (ch == RiverCharacter.Narrows ? .25f * n1 : 0), cut * S(0, 1.1f, e) * (.6f + .4f * n2));
                float bar = ch == RiverCharacter.Narrows ? 0 : Mathf.Max(inner * (ch == RiverCharacter.Gravel ? 1.3f : 1), ch == RiverCharacter.Gravel && side == run.beach[k] ? .8f : 0);
                if (bar > .15f)
                {
                    float width = (3 + 8 * Mathf.Min(bar, 1)) * (.7f + .6f * n2), shore = lvl + .1f + .55f * Mathf.Pow(Mathf.Clamp01(e / width), 1.5f);
                    t2 = Mathf.Lerp(t2, Mathf.Min(t2, shore), S(width + 4, width, e) * S(.15f, .5f, bar));
                }
                if (ch == RiverCharacter.Floodplain)
                {
                    float far = 8 + 18 * n2, flat = lvl + .3f + .3f * n1, m = S(far + 7, far, e) * S(0, 1.5f, e);
                    if (t2 > flat) t2 = Mathf.Lerp(t2, flat, m * .9f);
                }
                t2 = Mathf.Max(t2, Mathf.Min(g, lvl + .08f)); // the shore never sinks under the water beside it
            }
            else
            {
                float x = Mathf.Clamp01(-e / Mathf.Max(half, .1f)); // 0 at the edge, 1 mid-channel
                if (ch != RiverCharacter.Narrows && inner > .3f) t2 = Mathf.Max(t2, Mathf.Lerp(t2, lvl - .1f, (inner - .3f) / .7f * S(.45f, 0, x)));
                if (ch == RiverCharacter.Pool) t2 -= .25f * S(.3f, .7f, x);
                if (ch == RiverCharacter.Rapids || ch == RiverCharacter.Rocky) t2 = Mathf.Min(t2 + .3f * S(.55f, .85f, n1), Mathf.Max(t2, lvl + .04f));
            }
            return Mathf.Lerp(g, t2, run.Weight(k));
        }

        // ================================================================ paint
        static void PaintRivers(List<RiverRun> runs, float[,,] alpha, Rect2 ar, float[] h, Rect2 hr, List<Island> islands, Pool[] ponds, float[][] outlines, List<Vector2> keep)
        {
            NearestRiver(runs, ar, 26, out var edgeDist, out var who, out var at);
            int layers = alpha.GetLength(2);
            System.Threading.Tasks.Parallel.For(0, ar.h, j =>
            {
                var cur = new float[layers];
                for (int i = 0; i < ar.w; i++)
                {
                    int cell = j * ar.w + i; var p = P(ar.x0 + i * ar.cell, ar.z0 + j * ar.cell);
                    float gravel = 0, sand = 0, soil = 0, rock = 0, damp = 0, grass = 0; bool touched = false;
                    if (edgeDist[cell] != float.MaxValue)
                    {
                        var run = runs[who[cell]]; int k = at[cell];
                        var t = run.Tangent(k); var left = P(-t.y, t.x); float across = Vector2.Dot(p - run.line[k], left), side = across >= 0 ? 1 : -1;
                        if (run.Owns(k, side))
                        {
                            touched = true;
                            float half = run.half[k], e = Mathf.Abs(across) - half, turn = Turn(run.bend[k]), outer = Mathf.Max(0, -side * turn), inner = Mathf.Max(0, side * turn);
                            var ch = run.reach[k]; float wt = run.Weight(k); int r = who[cell];
                            float n1 = Fbm(p.x, p.y, 1 / 6f, 2, 961 + r), n2 = Fbm(p.x, p.y, 1 / 31f, 2, 937 + r), n3 = Fbm(p.x, p.y, 1 / 13f, 2, 967 + r);
                            bool stony = ch == RiverCharacter.Gravel || ch == RiverCharacter.Rocky || ch == RiverCharacter.Rapids;
                            float bar = ch == RiverCharacter.Narrows ? 0 : Mathf.Max(inner * (ch == RiverCharacter.Gravel ? 1.3f : 1), ch == RiverCharacter.Gravel && side == run.beach[k] ? .8f : 0);
                            float width = (3 + 8 * Mathf.Min(bar, 1)) * (.7f + .6f * n2);
                            float shore = bar > .15f ? S(.15f, .5f, bar) * S(width + 1, width * .55f, e) * S(-half * .5f, 0, e) : 0;
                            if (stony) gravel = Mathf.Max(gravel, shore * (.55f + .45f * n1));
                            else { sand = Mathf.Max(sand, shore * S(.42f, .6f, n3)); gravel = Mathf.Max(gravel, shore * .5f * (1 - S(.42f, .6f, n3))); }
                            if (stony) gravel = Mathf.Max(gravel, S(.45f, .7f, n1) * S(2.5f, .5f, e) * (ch == RiverCharacter.Gravel ? .6f : .8f));
                            if (e >= -.3f && outer > .25f) soil = Mathf.Max(soil, outer * S(2.8f, 1.1f, e) * S(.3f, .55f, n1));
                            if (ch == RiverCharacter.Narrows) rock = Mathf.Max(rock, S(4.5f, .8f, e) * S(.32f, .6f, n1));
                            if (e > -.3f && e < 6)
                            {
                                // a steep bank face shows its raw soil, or its rock in the rocky reaches
                                float dx = Grid(h, hr, p.x + 1, p.y) - Grid(h, hr, p.x - 1, p.y), dz = Grid(h, hr, p.x, p.y + 1) - Grid(h, hr, p.x, p.y - 1);
                                float face = S(.5f, .95f, .5f * Mathf.Sqrt(dx * dx + dz * dz)) * (.55f + .45f * n1);
                                if ((ch == RiverCharacter.Narrows || ch == RiverCharacter.Rocky) && n3 > .45f) rock = Mathf.Max(rock, face); else soil = Mathf.Max(soil, face * .85f);
                            }
                            if (ch == RiverCharacter.Rocky && outer > .25f) rock = Mathf.Max(rock, soil * S(.55f, .7f, n3));
                            if (ch == RiverCharacter.Vegetated || ch == RiverCharacter.Floodplain || ch == RiverCharacter.Pool)
                            {
                                float reach = ch == RiverCharacter.Floodplain ? 10 + 16 * n2 : 4 + 6 * n2;
                                damp = Mathf.Max(damp, S(.38f, .62f, n3) * S(reach, reach * .35f, e) * S(-.2f, 1, e) * (1 - shore));
                            }
                            gravel *= wt; sand *= wt; soil *= wt; rock *= wt; damp *= wt;
                            // a big river's even margin of riverbed paint gives way to grass on the dry bank, more on the soft reaches
                            if (run.big && e > .8f) grass = S(.8f, 2.5f, e) * (1 - S(18, 26, e)) * (ch == RiverCharacter.Vegetated || ch == RiverCharacter.Floodplain || ch == RiverCharacter.Pool ? .9f : .45f + .45f * n1) * (1 - shore);
                        }
                    }
                    foreach (var isl in islands)
                    {
                        if ((p - isl.c).sqrMagnitude > Sq(isl.length / 2 + 2)) continue;
                        float q = IslandShape(isl, p - isl.c); if (q > 1.2f) continue;
                        touched = true; float n1 = Fbm(p.x, p.y, 1 / 6f, 2, 971);
                        gravel = Mathf.Max(gravel, S(.6f, .9f, q) * S(1.2f, 1, q) * (.6f + .4f * n1)); grass = Mathf.Max(grass, S(.8f, .55f, q));
                        damp = Mathf.Max(damp, S(.75f, .5f, q) * S(.45f, .65f, n1));
                    }
                    for (int pd = 0; pd < ponds.Length; pd++)
                    {
                        if (ponds[pd].onStream || (p - ponds[pd].c).sqrMagnitude > Sq(ponds[pd].r * 1.6f + 12)) continue;
                        float e = Vector2.Distance(p, ponds[pd].c) - OutlineAt(outlines[pd], ponds[pd].c, p); if (e < .5f || e > 11) continue;
                        touched = true; float n3 = Fbm(p.x, p.y, 1 / 11f, 2, 975 + pd);
                        damp = Mathf.Max(damp, S(.4f, .62f, n3) * S(10, 3, e));
                    }
                    if (!touched) continue;
                    damp *= KeepAway(p, keep, 3, 6) * .5f + .5f;
                    for (int l = 0; l < layers; l++) cur[l] = alpha[j, i, l];
                    // other biomes' ground stays theirs
                    int most = 0; for (int l = 1; l < layers; l++) if (cur[l] > cur[most]) most = l;
                    if (most == Biomes.Savanna || most == Biomes.Sand || most == Biomes.Swamp || most == Biomes.Snow || most == Biomes.Tundra || cur[Biomes.Swamp] > .3f) continue;
                    if (grass > 0) { float give = cur[Biomes.Riverbed] * grass; cur[Biomes.Riverbed] -= give; cur[Biomes.Grassland] += give; }
                    Blend(cur, Biomes.Swamp, damp * .42f);
                    Blend(cur, Biomes.DrySoil, soil * .7f);
                    Blend(cur, Biomes.Cliff, rock * .65f);
                    Blend(cur, Biomes.Riverbed, gravel * .55f);
                    Blend(cur, Biomes.Limestone, gravel * .3f);
                    Blend(cur, Biomes.Sand, sand * .55f);
                    float total = 0; for (int l = 0; l < layers; l++) total += cur[l];
                    for (int l = 0; l < layers; l++) alpha[j, i, l] = cur[l] / Mathf.Max(total, 1e-4f);
                }
            });
        }

        // ================================================================ features
        static void RiverFeatures(List<RiverRun> runs, List<Island> islands, float[] h, Rect2 hr, List<Vector2> keep, Pool[] ponds, float[][] outlines, float[] pondLevel,
            List<GrasslandPlan.Landmark> marks, List<GrasslandPlan.Zone> zones, List<(Vector2 a, Vector2 b)> foam, System.Text.StringBuilder log)
        {
            var rng = new System.Random(20261205);
            float U(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
            bool Chance(double prob) => rng.NextDouble() < prob;
            var open = System.Array.FindAll(GrassZones, oz => oz.kind == "open");
            bool InOpen(Vector2 q) { foreach (var o in open) if (Vector2.Distance(q, P(o.x, o.z)) < o.r * .85f) return true; return false; }
            int firstMark = marks.Count; var tally = new Dictionary<string, int>();
            void Zone(string kind, Vector2 zp, float zr, float zy = 0)
            {
                zones.Add(new GrasslandPlan.Zone { kind = kind, x = zp.x, z = zp.y, r = zr, y = zy });
                tally[kind] = tally.TryGetValue(kind, out int tc) ? tc + 1 : 1;
            }
            void Boulder(Vector2 bp, float bs) { marks.Add(L("boulder", "River Boulder", bp.x, bp.y, U(0, 360), bs)); foam.Add((bp, bp)); }
            float Depth(RiverRun dr, int dk, Vector2 dp) => dr.level[dk] - Grid(h, hr, dp.x, dp.y);

            for (int r = 0; r < runs.Count; r++)
            {
                var run = runs[r]; float lastDrink = -120, lastFall = run.big ? -150 : -80, lastFish = -200, lastClay = -200; RiverCharacter seg = (RiverCharacter)(-1); float segStart = 0;
                for (float a = U(3, 9); a < run.Length - 5; a += run.big ? U(7, 15) : U(5, 11))
                {
                    int k = run.At(a); var c = run.line[k]; var t = run.Tangent(k); var left = P(-t.y, t.x);
                    if (KeepAway(c, keep, 12, 13) <= 0) continue;
                    var ch = run.reach[k]; if (ch != seg) { seg = ch; segStart = a; }
                    float half = run.half[k], turn = Turn(run.bend[k]), wt = run.Weight(k);
                    if (wt < .2f) continue;
                    // a bank this run may dress: the inner (or either) bank, if the grassland owns it
                    float innerSide = turn >= 0 ? 1 : -1; if (Mathf.Abs(turn) < .2f && Chance(.5)) innerSide = -innerSide;
                    if (!run.Owns(k, innerSide)) innerSide = -innerSide; if (!run.Owns(k, innerSide)) continue;
                    float outerSide = -innerSide; bool outerOwned = run.Owns(k, outerSide);
                    Vector2 Bank(float bs, float be) => c + left * bs * (half + be);
                    bool calm = run.way == null ? ch == RiverCharacter.Pool || ch == RiverCharacter.Floodplain : run.way.speed[k] < .5f;
                    bool settle = !InOpen(c);
                    switch (ch)
                    {
                        case RiverCharacter.Vegetated:
                            if (Chance(.75)) Zone("reedbed", Bank(innerSide, U(.2f, .9f)), U(1.8f, 3.4f));
                            if (outerOwned && Chance(.35)) Zone("reedbed", Bank(outerSide, U(.2f, .7f)), U(1.4f, 2.4f));
                            if (Chance(.45)) Zone("damp", Bank(Chance(.5) || !outerOwned ? innerSide : outerSide, U(2.5f, 6)), U(2.5f, 4.5f));
                            if (settle && Chance(.3)) Zone("riverbush", Bank(innerSide, U(4, 9)), U(3, 5));
                            if (settle && outerOwned && Chance(.14)) Zone("watertrees", Bank(outerSide, U(3, 6)), U(3.5f, 6));
                            if (calm && Chance(.15) && Depth(run, k, c) > .4f) Zone("lilies", c + left * innerSide * half * .45f, Mathf.Clamp(half * .6f, 1.3f, 3), SeaY + run.level[k]);
                            break;
                        case RiverCharacter.Pool:
                            if (calm && Chance(.5)) { var p = c + left * innerSide * half * U(.2f, .5f); if (Depth(run, k, p) > .35f) Zone("lilies", p, Mathf.Clamp(half * .65f, 1.5f, 4), SeaY + run.level[k]); }
                            if (Chance(.6)) Zone("reedbed", Bank(innerSide, U(.1f, .7f)), U(2, 3.6f));
                            if (Chance(.3)) Zone("sedge", Bank(innerSide, U(2, 5)), U(2.5f, 4));
                            if (a - lastFish > 140 && Chance(.4)) { lastFish = a; var p = Bank(outerOwned ? outerSide : innerSide, .9f); Zone("fishing", p, 2.5f); Zone("clear", p, 2.2f); }
                            break;
                        case RiverCharacter.Gravel:
                        {
                            float s = run.Owns(k, run.beach[k]) ? run.beach[k] : innerSide;
                            if (Chance(.6)) Zone("gravel", Bank(s, U(-.3f, 2.5f)), U(2.5f, 4.5f));
                            if (Chance(.16)) Zone("driftwood", Bank(s, U(1, 4)), U(2.5f, 4));
                            if (Chance(.2)) Zone("sedge", Bank(s, U(5, 9)), U(2.5f, 4));
                            if (a - lastDrink > 90) { lastDrink = a; var p = Bank(s, .6f); Zone("drink", p, 3); Zone("clear", p, 2.6f); }
                            break;
                        }
                        case RiverCharacter.Rocky:
                            if (Chance(.6)) Zone("bankstones", Bank(Chance(.5) || !outerOwned ? innerSide : outerSide, U(-.4f, .8f)), U(1.4f, 2.6f));
                            if (Chance(.2)) Boulder(c + left * innerSide * half * U(-.5f, .7f), U(.5f, .8f));
                            if (Chance(.22)) Zone("gravel", Bank(innerSide, U(-.2f, 1.8f)), U(2, 3.5f));
                            if (Chance(.15)) Zone("reedbed", Bank(innerSide, U(.3f, 1)), U(1.4f, 2.2f));
                            break;
                        case RiverCharacter.Rapids:
                            if (Chance(.4)) Boulder(c + left * U(-.65f, .65f) * half, U(.5f, .85f));
                            if (Chance(.5)) Zone("bankstones", Bank(Chance(.5) || !outerOwned ? innerSide : outerSide, U(-.5f, .5f)), U(1.5f, 2.6f));
                            if (Chance(.15)) Zone("gravel", Bank(innerSide, U(0, 1.5f)), U(2, 3));
                            break;
                        case RiverCharacter.Narrows:
                            if (Chance(.6)) Zone("bankstones", Bank(Chance(.5) || !outerOwned ? innerSide : outerSide, U(-.3f, 1.5f)), U(1.5f, 2.8f));
                            if (Chance(.16)) Boulder(Bank(Chance(.5) || !outerOwned ? innerSide : outerSide, U(.5f, 2.5f)), U(.5f, 1));
                            if (Chance(.12)) Boulder(c + left * U(-.5f, .5f) * half, U(.5f, .75f));
                            if (settle && Chance(.08)) Zone("stone", Bank(innerSide, U(4, 8)), U(4, 6));
                            break;
                        case RiverCharacter.Floodplain:
                            if (Chance(.5)) Zone("sedge", Bank(innerSide, U(2, 12)), U(4, 7));
                            if (outerOwned && Chance(.25)) Zone("sedge", Bank(outerSide, U(2, 8)), U(3, 5));
                            if (Chance(.4)) Zone("damp", Bank(innerSide, U(4, 14)), U(3, 5));
                            if (Chance(.35)) Zone("reedbed", Bank(innerSide, U(.1f, .8f)), U(1.8f, 3.2f));
                            if (calm && Chance(.12) && Depth(run, k, c) > .4f) Zone("lilies", c + left * innerSide * half * .4f, Mathf.Clamp(half * .6f, 1.3f, 3), SeaY + run.level[k]);
                            if (settle && Chance(.05)) Zone("watertrees", Bank(innerSide, U(10, 18)), U(4, 7));
                            if (a - lastClay > 160 && Chance(.35)) { lastClay = a; Zone("clay", Bank(outerOwned ? outerSide : innerSide, U(.5f, 2)), 3); }
                            if (a - lastDrink > 120) { lastDrink = a; var p = Bank(innerSide, .6f); Zone("drink", p, 3); Zone("clear", p, 2.6f); }
                            break;
                    }
                    // trees fall in from undercut outer banks; the current strands their wood on the bars below
                    float every = run.big ? 280 : 200;
                    if (outerOwned && Mathf.Abs(turn) > .2f && a - lastFall > every && KeepAway(c, keep, 25, 26) > 0 && settle && ch != RiverCharacter.Rapids)
                    {
                        lastFall = a; var root = Bank(outerSide, U(4, 7));
                        bool across = !run.big && half * 2 < 4.5f && Chance(.5);
                        var tip = across ? Bank(-outerSide, U(1.5f, 3)) : c + left * (-outerSide) * half * U(-.4f, .5f) + t * U(-3, 3);
                        float length = Vector2.Distance(root, tip); if (length < 6) tip = root + (tip - root).normalized * 6;
                        float size = Mathf.Clamp(Vector2.Distance(root, tip) / 12, .55f, 1.05f);
                        marks.Add(L("fallen", "Fallen Tree", root.x, root.y, 0, size, tip.x, tip.y));
                        Zone("watertrees", root + (root - c).normalized * 5, U(3, 5));
                        int down = run.At(a + U(15, 40));
                        if (down < run.line.Count - 2) { var dt = run.Tangent(down); Zone("driftwood", run.line[down] + P(-dt.y, dt.x) * innerSide * (run.half[down] + U(0, 1.5f)), U(2, 3.5f)); }
                    }
                    if (a - lastDrink > 200 && (ch == RiverCharacter.Vegetated || ch == RiverCharacter.Pool) && Mathf.Abs(turn) < .3f)
                    { lastDrink = a; var p = Bank(innerSide, .6f); Zone("drink", p, 3); Zone("clear", p, 2.6f); }
                }
            }
            foreach (var isl in islands)
            {
                Zone(isl.big ? "sedge" : "reedbed", isl.c, isl.width * .8f);
                if (isl.big && Chance(.5)) Zone("watertrees", isl.c, 2);
                if (Chance(.5)) Zone("driftwood", isl.c - isl.dir * isl.length * .45f, 1.5f);
            }
            // the calm ponds: lilies, sedge, a gravel shore and a place to drink
            for (int pd = 0; pd < ponds.Length; pd++)
            {
                var pond = ponds[pd]; if (pond.onStream || pond.r < 6) continue; float level = SeaY + pondLevel[pd];
                for (int q = 0, count = 2 + Mathf.RoundToInt(pond.r / 8); q < count; q++)
                {
                    var dir = Flat2(U(0, 360)); var p = pond.c + dir * OutlineAt(outlines[pd], pond.c, pond.c + dir) * U(.3f, .62f);
                    if (level - SeaY - Grid(h, hr, p.x, p.y) > .4f) Zone("lilies", p, Mathf.Clamp(pond.r * .18f, 1.5f, 4), level);
                }
                for (int q = 0; q < 3; q++) { var dir = Flat2(U(0, 360)); Zone("sedge", pond.c + dir * (OutlineAt(outlines[pd], pond.c, pond.c + dir) + U(2, 5)), U(2.5f, 4.5f)); }
                { var dir = Flat2(pd * 97 % 360); var p = pond.c + dir * (OutlineAt(outlines[pd], pond.c, pond.c + dir) + .4f); Zone("drink", p, 3); Zone("clear", p, 2.6f); }
                if (pond.name == "Hollow Pond") { var dir = Flat2(200); Zone("gravel", pond.c + dir * (OutlineAt(outlines[pd], pond.c, pond.c + dir) + .5f), 3.5f); }
            }
            // seeds and footprints for the new landmarks (appended after every earlier one, so theirs are unchanged)
            for (int k = firstMark; k < marks.Count; k++)
            {
                var m = marks[k]; m.seed = 7001 + k * 131; marks[k] = m;
                if (m.kind == "boulder") zones.Add(Z("clear", m.x, m.z, 2.4f * m.size));
                else
                {
                    var a = P(m.x, m.z); var b = P(m.x2, m.z2); float length = Vector2.Distance(a, b);
                    for (float t = 0; t <= length; t += 2.7f) { var p = Vector2.Lerp(a, b, t / Mathf.Max(length, .01f)); zones.Add(Z("clear", p.x, p.y, 1.8f)); }
                }
            }
            log.AppendFormat("\n  river features: {0} landmarks;", marks.Count - firstMark);
            foreach (var kv in tally) log.AppendFormat(" {0} {1},", kv.Value, kv.Key);
            foreach (var run in runs)
            {
                var len = new Dictionary<RiverCharacter, float>();
                for (int k = 1; k < run.line.Count; k++) { len.TryGetValue(run.reach[k], out float l); len[run.reach[k]] = l + run.arc[k] - run.arc[k - 1]; }
                log.AppendFormat("\n  {0} ({1:0} m):", run.name, run.Length); foreach (var kv in len) log.AppendFormat(" {0} {1:0} m,", kv.Key, kv.Value);
            }
        }

        static Vector2 Flat2(float deg) => P(Mathf.Sin(deg * Mathf.Deg2Rad), Mathf.Cos(deg * Mathf.Deg2Rad));

        /// <summary>Authored scatter (baked trees, bushes, rocks) stands at fixed heights: where the river pass moved the ground
        /// under one, it keeps its own offset from the ground. Call before the heights are written; the result moves them after.
        /// Repeatable: the offset is measured against the ground the item stood on when the pass started.</summary>
        static System.Func<int> SettleAuthoredScatter(Terrain terrain, float[] h, float[] preRiver, Rect2 hr)
        {
            var moves = new List<(ScatterAuthoringItem item, float offset, bool atOrigin)>();
            foreach (var item in Object.FindObjectsOfType<ScatterAuthoringItem>(true))
            {
                var p = item.transform.position; if (p.x < GX0 || p.x > GX1 || p.z < GZ0 || p.z > GZ1) continue;
                if (Mathf.Abs(Grid(h, hr, p.x, p.z) - Grid(preRiver, hr, p.x, p.z)) < .02f) continue;
                bool atOrigin = item.hasOriginalPosition && (item.originalPosition - p).sqrMagnitude < .0001f;
                moves.Add((item, p.y - (terrain.SampleHeight(p) + terrain.transform.position.y), atOrigin));
            }
            return () =>
            {
                foreach (var m in moves)
                {
                    var p = m.item.transform.position; p.y = terrain.SampleHeight(p) + terrain.transform.position.y + m.offset; m.item.transform.position = p;
                    if (m.atOrigin) m.item.originalPosition = p; // still where the generator put it
                    UnityEditor.EditorUtility.SetDirty(m.item);
                }
                return moves.Count;
            };
        }

        // ================================================================ the rivers' own water
        /// <summary>The river ribbons take their reach's character: white, quick water in the rapids and over rocks, slack in the pools.</summary>
        static void RiverWaterCharacter(List<RiverRun> runs, Transform rivers)
        {
            var filter = rivers ? rivers.GetComponent<MeshFilter>() : null; if (!filter || !filter.sharedMesh) return;
            var mesh = filter.sharedMesh; var v = mesh.vertices; var col = mesh.colors; if (col.Length != v.Length) return;
            for (int i = 0; i + 1 < v.Length; i += 2)
            {
                var a = filter.transform.TransformPoint(v[i]); var b = filter.transform.TransformPoint(v[i + 1]); var c = P((a.x + b.x) / 2, (a.z + b.z) / 2);
                if (c.x < GX0 || c.x > GX1 || c.y < GZ0 || c.y > GZ1) continue;
                foreach (var run in runs)
                {
                    if (!run.big) continue; int k = NearestOn(run.line, c); if ((run.line[k] - c).sqrMagnitude > 9) continue;
                    float wt = run.Weight(k), foam = 0, speed = .45f, depth = 1;
                    switch (run.reach[k])
                    {
                        case RiverCharacter.Rapids: foam = .5f; speed = .9f; depth = .45f; break;
                        case RiverCharacter.Rocky: foam = .22f; speed = .65f; depth = .65f; break;
                        case RiverCharacter.Narrows: foam = .18f; speed = .72f; depth = .8f; break;
                        case RiverCharacter.Gravel: speed = .5f; depth = .6f; break;
                        case RiverCharacter.Pool: speed = .18f; break;
                        case RiverCharacter.Floodplain: speed = .3f; depth = .8f; break;
                    }
                    for (int q = i; q <= i + 1; q++) col[q] = new Color(Mathf.Lerp(1, depth, wt), 1 - foam * wt, Mathf.Lerp(.45f, speed, wt), 1);
                    break;
                }
            }
            mesh.colors = col; UnityEditor.EditorUtility.SetDirty(mesh);
        }
    }
}
