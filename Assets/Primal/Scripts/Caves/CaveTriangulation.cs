using System;
using System.Collections.Generic;

namespace Primal.Caves
{
    /// <summary>
    /// Fills a room's plan with triangles. The wall loops, holes included, are kept as edges and the loose points inside
    /// are all used. Floors and ceilings of irregular rooms are built on the result.
    /// </summary>
    public static class CaveTriangulation
    {
        struct Triangle { public int A, B, C; }

        /// <summary>
        /// Counter-clockwise triangles, three indices each, covering the inside of the loops. A loop is a list of indices
        /// into the points. The outer loop comes first and every other loop is a hole.
        /// </summary>
        public static List<int> Fill(IList<CaveVec2> points, List<int[]> loops)
        {
            int n = points.Count;
            var p = new CaveVec2[n + 3];
            var min = points[0];
            var max = points[0];
            foreach (var q in points)
            {
                min = new CaveVec2(Math.Min(min.X, q.X), Math.Min(min.Y, q.Y));
                max = new CaveVec2(Math.Max(max.X, q.X), Math.Max(max.Y, q.Y));
            }
            // Near the origin, so nothing is lost to rounding in a cave far from it.
            var middle = (min + max) * 0.5;
            double span = Math.Max(max.X - min.X, max.Y - min.Y) + 1.0;
            for (int i = 0; i < n; i++) p[i] = points[i] - middle;
            p[n] = new CaveVec2(-40 * span, -30 * span);
            p[n + 1] = new CaveVec2(40 * span, -30 * span);
            p[n + 2] = new CaveVec2(0, 50 * span);

            var tris = new List<Triangle> { new Triangle { A = n, B = n + 1, C = n + 2 } };
            var rim = new Dictionary<long, int[]>();
            for (int i = 0; i < n; i++) Insert(p, tris, i, rim);

            var walls = new HashSet<long>();
            foreach (var loop in loops)
                for (int i = 0; i < loop.Length; i++)
                {
                    int a = loop[i], b = loop[(i + 1) % loop.Length];
                    Force(p, tris, a, b);
                    walls.Add(Key(a, b));
                }
            return Inside(tris, walls, n);
        }

        static long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

        static double Cross(CaveVec2 o, CaveVec2 a, CaveVec2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);

        static bool InCircle(CaveVec2 a, CaveVec2 b, CaveVec2 c, CaveVec2 d)
        {
            double ax = a.X - d.X, ay = a.Y - d.Y, bx = b.X - d.X, by = b.Y - d.Y, cx = c.X - d.X, cy = c.Y - d.Y;
            double a2 = ax * ax + ay * ay, b2 = bx * bx + by * by, c2 = cx * cx + cy * cy;
            return ax * (by * c2 - b2 * cy) - ay * (bx * c2 - b2 * cx) + a2 * (bx * cy - by * cx) > 0;
        }

        /// <summary>Takes out every triangle whose circle holds the point, and joins the hole's rim to it.</summary>
        static void Insert(CaveVec2[] p, List<Triangle> tris, int at, Dictionary<long, int[]> rim)
        {
            rim.Clear();
            for (int i = tris.Count - 1; i >= 0; i--)
            {
                var t = tris[i];
                if (!InCircle(p[t.A], p[t.B], p[t.C], p[at])) continue;
                Toggle(rim, t.A, t.B);
                Toggle(rim, t.B, t.C);
                Toggle(rim, t.C, t.A);
                tris[i] = tris[tris.Count - 1];
                tris.RemoveAt(tris.Count - 1);
            }
            foreach (var e in rim.Values) tris.Add(new Triangle { A = e[0], B = e[1], C = at });
        }

        static void Toggle(Dictionary<long, int[]> rim, int a, int b)
        {
            long k = Key(a, b);
            if (!rim.Remove(k)) rim.Add(k, new[] { a, b });
        }

        /// <summary>Flips the edges that cross a-b until a-b is an edge itself.</summary>
        static void Force(CaveVec2[] p, List<Triangle> tris, int a, int b)
        {
            for (int guard = 0; guard < 400; guard++)
            {
                var owners = new Dictionary<long, int>();
                bool found = false, flipped = false;
                for (int i = 0; i < tris.Count && !found && !flipped; i++)
                {
                    var t = tris[i];
                    for (int e = 0; e < 3; e++)
                    {
                        int u = e == 0 ? t.A : e == 1 ? t.B : t.C, v = e == 0 ? t.B : e == 1 ? t.C : t.A, w = e == 0 ? t.C : e == 1 ? t.A : t.B;
                        long k = Key(u, v);
                        if (k == Key(a, b)) { found = true; break; }
                        if (!owners.TryGetValue(k, out int other)) { owners.Add(k, i); continue; }
                        if (u == a || u == b || v == a || v == b) continue;
                        if (Cross(p[a], p[b], p[u]) * Cross(p[a], p[b], p[v]) >= 0 || Cross(p[u], p[v], p[a]) * Cross(p[u], p[v], p[b]) >= 0) continue;
                        var o = tris[other];
                        int x = o.A != u && o.A != v ? o.A : o.B != u && o.B != v ? o.B : o.C;
                        // Only a quad without a dent can be flipped. Another crossing edge goes first otherwise.
                        if (Cross(p[x], p[v], p[w]) <= 0 || Cross(p[w], p[u], p[x]) <= 0) continue;
                        if (guard % 3 == 2 && i % 2 == 0) continue;
                        tris[i] = new Triangle { A = x, B = v, C = w };
                        tris[other] = new Triangle { A = w, B = u, C = x };
                        flipped = true;
                        break;
                    }
                }
                if (found) return;
            }
            throw new InvalidOperationException("Cave floor: a wall edge could not be kept.");
        }

        /// <summary>Floods in from outside. Each wall crossed switches between outside and inside.</summary>
        static List<int> Inside(List<Triangle> tris, HashSet<long> walls, int n)
        {
            var owners = new Dictionary<long, List<int>>();
            for (int i = 0; i < tris.Count; i++)
                foreach (long k in new[] { Key(tris[i].A, tris[i].B), Key(tris[i].B, tris[i].C), Key(tris[i].C, tris[i].A) })
                {
                    if (!owners.TryGetValue(k, out var list)) owners.Add(k, list = new List<int>(2));
                    list.Add(i);
                }
            var side = new int[tris.Count];
            for (int i = 0; i < side.Length; i++) side[i] = -1;
            var open = new Stack<int>();
            int first = tris.FindIndex(t => t.A >= n || t.B >= n || t.C >= n);
            side[first] = 0;
            open.Push(first);
            while (open.Count > 0)
            {
                int i = open.Pop();
                foreach (long k in new[] { Key(tris[i].A, tris[i].B), Key(tris[i].B, tris[i].C), Key(tris[i].C, tris[i].A) })
                    foreach (int j in owners[k])
                    {
                        if (side[j] >= 0) continue;
                        side[j] = walls.Contains(k) ? 1 - side[i] : side[i];
                        open.Push(j);
                    }
            }
            var result = new List<int>();
            for (int i = 0; i < tris.Count; i++)
                if (side[i] == 1) { result.Add(tris[i].A); result.Add(tris[i].B); result.Add(tris[i].C); }
            return result;
        }
    }
}
