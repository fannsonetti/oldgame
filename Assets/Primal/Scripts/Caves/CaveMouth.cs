using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Caves
{
    /// <summary>
    /// The land round the rocks of a cave's mouth. The terrain leaves out whole square metres there, and this surface fills
    /// what the rocks do not cover. Its outer edge lies on the terrain's own points and its inner edge on
    /// the foot of the rocks, so nothing gapes. Points are in the cave's plan, like the rock.
    /// </summary>
    public sealed class CaveMouth
    {
        /// <summary>South-west corners of the square metres the terrain leaves out, in the land.</summary>
        public readonly List<KeyValuePair<int, int>> Holes = new List<KeyValuePair<int, int>>();
        public readonly List<Vector3> Points = new List<Vector3>(), Normals = new List<Vector3>();
        /// <summary>Clockwise from above, as Unity draws them.</summary>
        public readonly List<int> Triangles = new List<int>();
        /// <summary>The first points are the edge along the terrain, in order.</summary>
        public int EdgePoints;
        /// <summary>Loose boulders before the mouth and on the hill. They are whole, and stand a little way in the ground.</summary>
        public CaveRock Boulders;

        /// <summary>Least width of land between the terrain's edge and the rocks.</summary>
        const double Margin = 0.35;

        readonly CaveSite site;
        readonly ICaveGround ground;

        /// <param name="rim">The foot of the rocks and the threshold, anticlockwise from above.</param>
        internal CaveMouth(CaveSite site, ICaveGround ground, List<CaveRockPoint> rim)
        {
            this.site = site;
            this.ground = ground;
            var edge = Edge(rim);
            EdgePoints = edge.Count;
            var plan = new List<CaveVec2>();
            foreach (var corner in edge)
            {
                var at = site.ToPlan(corner);
                plan.Add(at);
                Points.Add(new Vector3((float)at.X, (float)(ground.Height(corner, out _) - site.Base), (float)at.Y));
            }
            foreach (var p in rim) { plan.Add(p.Plan); Points.Add(p.At); }
            foreach (var p in plan) Normals.Add(Upward(p));

            Fill(plan, edge.Count);
        }

        /// <summary>
        /// Fills the ring between the terrain's edge and the rocks' by cutting off corners, the best shaped first. The
        /// triangulation of the rooms cannot do this: too many points of the terrain's lattice lie on one line or circle.
        /// </summary>
        /// <param name="outer">How many of the points belong to the outer edge. Both edges run anticlockwise.</param>
        void Fill(List<CaveVec2> plan, int outer)
        {
            const double nothing = 1e-6;
            double Turned(CaveVec2 a, CaveVec2 b, CaveVec2 c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            int n = plan.Count, inner = n - outer, from = 0, to = outer;
            // The two edges become one along their shortest link. Nothing can lie across that.
            for (int i = 0; i < outer; i++)
                for (int j = outer; j < n; j++)
                    if (CaveVec2.Distance(plan[i], plan[j]) < CaveVec2.Distance(plan[from], plan[to])) { from = i; to = j; }
            var line = new List<int>();
            for (int i = 0; i <= outer; i++) line.Add((from + i) % outer);
            for (int j = 0; j <= inner; j++) line.Add(outer + (to - outer - j + inner) % inner);

            while (line.Count > 2)
            {
                int best = -1;
                double shape = 0;
                for (int i = 0; i < line.Count; i++)
                {
                    int ia = line[(i + line.Count - 1) % line.Count], ib = line[i], ic = line[(i + 1) % line.Count];
                    CaveVec2 a = plan[ia], b = plan[ib], c = plan[ic];
                    double area = Turned(a, b, c);
                    if (area < nothing) continue;
                    double ab = CaveVec2.Distance(a, b), bc = CaveVec2.Distance(b, c), ca = CaveVec2.Distance(c, a), good = area / (ab * ab + bc * bc + ca * ca);
                    if (good <= shape) continue;
                    bool free = true;
                    foreach (int k in line)
                    {
                        if (k == ia || k == ib || k == ic) continue;
                        if (Turned(a, b, plan[k]) > -nothing && Turned(b, c, plan[k]) > -nothing && Turned(c, a, plan[k]) > -nothing) { free = false; break; }
                    }
                    if (free) { best = i; shape = good; }
                }
                if (best < 0) throw new InvalidOperationException("The land round the mouth in cell " + site.Cell + " could not be filled.");
                Triangles.Add(line[(best + line.Count - 1) % line.Count]);
                Triangles.Add(line[(best + 1) % line.Count]);
                Triangles.Add(line[best]);
                line.RemoveAt(best);
            }
        }

        /// <summary>Height of the terrain over the cave's zero, as it is drawn: straight between points a metre apart.</summary>
        public static double Surface(CaveSite site, ICaveGround ground, CaveVec2 plan)
        {
            var at = site.ToGround(plan);
            double x = Math.Floor(at.X), y = Math.Floor(at.Y), u = at.X - x, v = at.Y - y;
            double H(double a, double b) => ground.Height(new CaveVec2(x + a, y + b), out _);
            return (H(0, 0) * (1 - u) + H(1, 0) * u) * (1 - v) + (H(0, 1) * (1 - u) + H(1, 1) * u) * v - site.Base;
        }

        Vector3 Upward(CaveVec2 plan)
        {
            double x = Surface(site, ground, plan - new CaveVec2(1, 0)) - Surface(site, ground, plan + new CaveVec2(1, 0));
            double z = Surface(site, ground, plan - new CaveVec2(0, 1)) - Surface(site, ground, plan + new CaveVec2(0, 1));
            return new Vector3((float)x, 2f, (float)z).normalized;
        }

        /// <summary>Picks the squares to leave out and gives the edge round them, in the land.</summary>
        List<CaveVec2> Edge(List<CaveRockPoint> rim)
        {
            var line = rim.ConvertAll(p => site.ToGround(p.Plan)).ToArray();
            CaveVec2 low = line[0], high = line[0];
            foreach (var p in line)
            {
                low = new CaveVec2(Math.Min(low.X, p.X), Math.Min(low.Y, p.Y));
                high = new CaveVec2(Math.Max(high.X, p.X), Math.Max(high.Y, p.Y));
            }
            int x0 = (int)Math.Floor(low.X) - 2, y0 = (int)Math.Floor(low.Y) - 2, w = (int)Math.Ceiling(high.X) + 2 - x0, d = (int)Math.Ceiling(high.Y) + 2 - y0;
            var open = new bool[w, d];
            for (double y = low.Y - Margin; y <= high.Y + Margin; y += 0.1)
                for (double x = low.X - Margin; x <= high.X + Margin; x += 0.1)
                {
                    var at = new CaveVec2(x, y);
                    if (CaveGeometry.PointInPolygon(at, line) || CaveGeometry.BoundaryDistance(at, line) < Margin) open[(int)Math.Floor(x) - x0, (int)Math.Floor(y) - y0] = true;
                }
            // Two squares that touch only at a corner would pinch the edge.
            for (bool again = true; again;)
            {
                again = false;
                for (int j = 0; j < d - 1; j++)
                    for (int i = 0; i < w - 1; i++)
                        if (open[i, j] == open[i + 1, j + 1] && open[i + 1, j] == open[i, j + 1] && open[i, j] != open[i + 1, j]) again = open[i, j] = open[i + 1, j] = true;
            }

            // Every side of a square that has no neighbour, anticlockwise.
            var next = new Dictionary<int, int>();
            bool Is(int i, int j) => i >= 0 && j >= 0 && i < w && j < d && open[i, j];
            int Id(int i, int j) => j * (w + 1) + i;
            for (int j = 0; j < d; j++)
                for (int i = 0; i < w; i++)
                {
                    if (!open[i, j]) continue;
                    Holes.Add(new KeyValuePair<int, int>(x0 + i, y0 + j));
                    if (!Is(i, j - 1)) next.Add(Id(i, j), Id(i + 1, j));
                    if (!Is(i + 1, j)) next.Add(Id(i + 1, j), Id(i + 1, j + 1));
                    if (!Is(i, j + 1)) next.Add(Id(i + 1, j + 1), Id(i, j + 1));
                    if (!Is(i - 1, j)) next.Add(Id(i, j + 1), Id(i, j));
                }
            var edge = new List<CaveVec2>();
            int first = Id(Holes[0].Key - x0, Holes[0].Value - y0), at0 = first;
            do { edge.Add(new CaveVec2(x0 + at0 % (w + 1), y0 + at0 / (w + 1))); at0 = next[at0]; } while (at0 != first);
            if (edge.Count != next.Count) throw new InvalidOperationException("The mouth of the cave in cell " + site.Cell + " has more than one edge.");
            return edge;
        }
    }
}
