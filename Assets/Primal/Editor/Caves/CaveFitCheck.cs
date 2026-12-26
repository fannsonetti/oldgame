using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Caves.EditorTools
{
    /// <summary>
    /// Checks that the rock of a whole cave fits together. The pieces are joined where their corners have exactly the same
    /// coordinates, with no tolerance, and must then form one closed surface with a single hole: the entrance. No rock may
    /// pass through other rock.
    /// </summary>
    public static class CaveFitCheck
    {
        public sealed class Result
        {
            public int Triangles, Joints, OpenEdges, DoubleEdges, Slivers, Crossings;
            public double Outward;
            public readonly List<string> Problems = new List<string>();
        }

        public static Result Run(CaveLayout layout)
        {
            var r = new Result();
            var points = new List<Vector3>();
            var ids = new Dictionary<Vector3Int, int>();
            var corner = new List<int>();
            var piece = new List<int>();
            var edges = new Dictionary<long, int>();
            foreach (var m in layout.Modules)
            {
                var rock = CaveRock.Build(layout, m.Index);
                for (int i = 0; i < rock.Points.Count; i++)
                {
                    var p = rock.Points[i];
                    var key = new Vector3Int(Bits(p.x), Bits(p.y), Bits(p.z));
                    if (!ids.TryGetValue(key, out int id)) { ids.Add(key, id = points.Count); points.Add(p); }
                    corner.Add(id);
                    var at = new CaveVec2(p.x, p.z);
                    if (!CaveGeometry.PointInPolygon(at, m.Outline)) r.Outward = Math.Max(r.Outward, CaveGeometry.BoundaryDistance(at, m.Outline));
                }
                for (int i = 0; i < rock.Points.Count / 3; i++) piece.Add(m.Index);
            }
            r.Triangles = piece.Count;
            r.Joints = layout.Links.Count;

            var owner = new Dictionary<long, int>();
            for (int t = 0; t < piece.Count; t++)
            {
                Vector3 a = points[corner[3 * t]], b = points[corner[3 * t + 1]], c = points[corner[3 * t + 2]];
                if (Vector3.Cross(b - a, c - a).magnitude < 2e-4f) { r.Slivers++; Note(r, "sliver in " + layout.Modules[piece[t]].Def.Id + " at " + a); }
                for (int e = 0; e < 3; e++)
                {
                    long k = Key(corner[3 * t + e], corner[3 * t + (e + 1) % 3]);
                    edges.TryGetValue(k, out int n);
                    edges[k] = n + 1;
                    owner[k] = piece[t];
                }
            }
            var entrance = layout.Modules[layout.EntranceModule].Sockets[layout.EntranceSocket];
            int hole = 0;
            foreach (var e in edges)
            {
                int a = (int)(e.Key >> 32), b = (int)(e.Key & 0xffffffff);
                if (e.Value > 1) { r.DoubleEdges++; Note(r, "edge used twice in " + layout.Modules[owner[e.Key]].Def.Id + " at " + points[a]); }
                if (edges.ContainsKey(Key(b, a))) continue;
                if (AtEntrance(entrance, points[a]) && AtEntrance(entrance, points[b])) { hole++; continue; }
                r.OpenEdges++;
                Note(r, "open edge in " + layout.Modules[owner[e.Key]].Def.Id + " at " + points[a] + " to " + points[b]);
            }
            if (hole != 2 * (CaveArch.Rows + CaveArch.Across)) Note(r, "the entrance has " + hole + " edges");

            Crossings(layout, r, points, corner, piece);
            return r;
        }

        static void Crossings(CaveLayout layout, Result r, List<Vector3> p, List<int> corner, List<int> piece)
        {
            const float cell = 0.8f;
            var cells = new Dictionary<Vector3Int, List<int>>();
            var seen = new HashSet<long>();
            for (int t = 0; t < piece.Count; t++)
            {
                Vector3 a = p[corner[3 * t]], b = p[corner[3 * t + 1]], c = p[corner[3 * t + 2]];
                Vector3 lo = Vector3.Min(a, Vector3.Min(b, c)) / cell, hi = Vector3.Max(a, Vector3.Max(b, c)) / cell;
                for (int x = Floor(lo.x); x <= Floor(hi.x); x++)
                    for (int y = Floor(lo.y); y <= Floor(hi.y); y++)
                        for (int z = Floor(lo.z); z <= Floor(hi.z); z++)
                        {
                            var k = new Vector3Int(x, y, z);
                            if (!cells.TryGetValue(k, out var list)) cells.Add(k, list = new List<int>());
                            foreach (int o in list)
                            {
                                if (!seen.Add(((long)o << 32) | (uint)t) || Touch(corner, o, t)) continue;
                                if (!Cuts(p, corner, o, t) && !Cuts(p, corner, t, o)) continue;
                                r.Crossings++;
                                Note(r, "rock crosses: " + layout.Modules[piece[o]].Def.Id + " (" + piece[o] + ") and " + layout.Modules[piece[t]].Def.Id + " (" + piece[t] + ") at " + a);
                            }
                            list.Add(t);
                        }
            }
        }

        static bool Touch(List<int> corner, int a, int b)
        {
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) if (corner[3 * a + i] == corner[3 * b + j]) return true;
            return false;
        }

        /// <summary>Whether an edge of triangle s passes through triangle t.</summary>
        static bool Cuts(List<Vector3> p, List<int> corner, int s, int t)
        {
            Vector3 a = p[corner[3 * t]], u = p[corner[3 * t + 1]] - a, v = p[corner[3 * t + 2]] - a;
            for (int e = 0; e < 3; e++)
            {
                Vector3 from = p[corner[3 * s + e]], way = p[corner[3 * s + (e + 1) % 3]] - from;
                var h = Vector3.Cross(way, v);
                double det = Vector3.Dot(u, h);
                if (Math.Abs(det) < 1e-4 * u.magnitude * v.magnitude * way.magnitude) continue; // as good as parallel
                var q = from - a;
                double x = Vector3.Dot(q, h) / det;
                if (x < 0 || x > 1) continue;
                var w = Vector3.Cross(q, u);
                double y = Vector3.Dot(way, w) / det;
                if (y < 0 || x + y > 1) continue;
                double d = Vector3.Dot(v, w) / det;
                if (d >= 0 && d <= 1) return true;
            }
            return false;
        }

        static bool AtEntrance(CaveSocketInstance s, Vector3 p)
        {
            var d = new CaveVec2(p.x, p.z) - s.Position;
            return Math.Abs(CaveVec2.Dot(d, CaveVec2.FromHeading(s.Heading))) < 1e-3 && d.Length < CaveSpec.WidthMetres(s.Width) * 0.5 + CaveRock.MaxOutward;
        }

        static void Note(Result r, string text) { if (r.Problems.Count < 200) r.Problems.Add(text); }
        static int Floor(float v) => (int)Math.Floor(v);
        static int Bits(float v) => v == 0f ? 0 : BitConverter.ToInt32(BitConverter.GetBytes(v), 0);
        static long Key(int a, int b) => ((long)a << 32) | (uint)b;
    }
}
