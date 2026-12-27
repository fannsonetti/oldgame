using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Caves
{
    /// <summary>
    /// The entrance: a tunnel from the first room up to ground level, and the crag it opens in. The crag stands on the land
    /// in the front of the site's <see cref="CaveHill"/> and runs back until the hill covers it.
    /// </summary>
    public sealed partial class CaveRock
    {
        /// <summary>Points across the crag, and slices and rings along its back and its face.</summary>
        const int CragAcross = 24, CragSlices = 8, CragRings = 4;
        /// <summary>Height of the crag at its face, and how much wider than the opening it is on each side.</summary>
        const double CragHeight = 5.2, CragBeside = 3.4;
        /// <summary>How much the opening widens towards the open.</summary>
        const double Flare = 0.22;

        /// <summary>
        /// Rock of the tunnel and the crag of a site. It starts on the arch of the cave's entrance and ends on the land.
        /// <paramref name="mouth"/> is the land that joins it.
        /// </summary>
        /// <param name="ground">The land with the hill on it, see <see cref="CaveHillGround"/>.</param>
        public static CaveRock Entrance(CaveSite site, ICaveGround ground, out CaveMouth mouth)
        {
            var layout = site.Cave.Layout;
            var rock = new CaveRock(layout, layout.EntranceModule, true);
            mouth = new CaveMouth(site, ground, rock.Way(site, ground, layout.EntranceSocket));
            var loose = new CaveRock(layout, layout.EntranceModule, true);
            loose.Scatter(site, ground, layout.EntranceSocket);
            mouth.Boulders = loose;
            return rock;
        }

        /// <summary>Builds the tunnel and the crag. Returns the line where they meet the land, anticlockwise from above.</summary>
        List<CaveRockPoint> Way(CaveSite site, ICaveGround ground, int socket)
        {
            const int rows = CaveArch.Rows, across = CaveArch.Across;
            const double length = CaveSites.TunnelLength, porch = CaveSites.Porch;
            var e = module.Sockets[socket];
            CaveVec2 forward = CaveVec2.FromHeading(e.Heading), right = CaveVec2.FromHeading(e.Heading + 90.0);
            double half = CaveSpec.WidthMetres(e.Width) * 0.5, spring = CaveArch.Spring(e.Width), crown = CaveArch.Crown(e.Width);
            // From here on t is the way behind the threshold, and u the way to the right for someone walking out.
            CaveVec2 At(double t, double u) => e.Position + forward * (length - t) + right * u;
            double Land(CaveVec2 at) => CaveMouth.Surface(site, ground, at);
            double sill = e.Floor + CaveSites.TunnelDrop;

            // ---- the tunnel: up from the cave, then level through the crag, where it also takes in the land's tilt
            var slice = arches[socket];
            int steps = (int)Math.Round(length / WallStep);
            for (int i = 1; i <= steps; i++)
            {
                double t = length * (steps - i) / steps, free = Smooth((length - t) / 1.4), near = Smooth(1.0 - t / porch);
                double y = sill - CaveSites.TunnelDrop * Math.Max(0.0, t - porch) / (length - porch), wide = half * (1.0 + Flare * near), high = 1.0 + 0.12 * near;
                double Tilt(double u) => near * (Land(At(0, u)) - sill);
                var next = new CaveArch();
                Side(next.Left, At(t, -wide), right * -1.0, y + Tilt(-wide), spring * high, free);
                Side(next.Right, At(t, wide), right, y + Tilt(wide), spring * high, free);
                double shoulder = (next.Left[rows].At.y + next.Right[rows].At.y) * 0.5;
                for (int k = 1; k < across; k++)
                {
                    double u = 2.0 * k / across - 1.0;
                    CaveVec2 low = At(t, u * wide), top = next.Left[rows].Plan + (next.Right[rows].Plan - next.Left[rows].Plan) * ((double)k / across);
                    next.Floor[k] = new CaveRockPoint(low.X, y + Tilt(u * wide) + FloorAt(low, free * (1.0 - near)), low.Y, 1.0);
                    next.Roof[k] = new CaveRockPoint(top.X, shoulder + (CaveArch.Rise(u, spring, crown) - spring) * high + (0.12 + 0.16 * near) * free * Noise(top, 9.0, 1.7), top.Y, 0.72);
                }
                if (i == steps)
                {
                    // On the land exactly.
                    next.Left[0].At.y = (float)Land(next.Left[0].Plan);
                    next.Right[0].At.y = (float)Land(next.Right[0].Plan);
                    for (int k = 1; k < across; k++) next.Floor[k].At.y = (float)Land(next.Floor[k].Plan);
                }
                next.Weld();
                Join(slice, next);
                slice = next;
            }

            // ---- the crag, as slices from its face back into the hill
            double beside = half * (1.0 + Flare) + CragBeside;
            var crag = new CaveRockPoint[CragSlices + 1][];
            var outline = Outline(beside);
            for (int s = 0; s <= CragSlices; s++)
            {
                double back = (double)s / CragSlices;
                crag[s] = new CaveRockPoint[CragAcross + 1];
                for (int i = 0; i <= CragAcross; i++)
                {
                    double x = outline[i].X, round = outline[i].Y;
                    var end = At(3.0 * back, x < 0 ? -40.0 : 40.0);
                    double width = beside * (1.0 - 0.22 * back) + 0.5 * Noise(end, 3.0, 1.6);
                    // It leans back, and its rear edge is round.
                    double t = Mix(0.7 + 0.9 * round * round, CaveHill.RockDepth + 0.6 - 1.7 * x * x, back);
                    var at = At(t, x * width);
                    // Blocks of different heights stand side by side, lower towards the sides.
                    var block = At(0, x * width);
                    double lift = CragHeight * (1.0 - Math.Pow(back, 1.15)) * round * (1.0 - 0.3 * x * x) * (1.0 + 0.22 * Noise(block, 21.0, 2.1) + 0.12 * Noise(block, 22.0, 0.9));
                    crag[s][i] = Weather(at, Land(at), lift, forward, right * x);
                    // Never thin over the tunnel. At its rear edge the hill does that.
                    double roof = sill - CaveSites.TunnelDrop * Math.Max(0.0, t - porch) / (length - porch) + crown * 1.12 + 0.28;
                    if (back < 1.0 && Math.Abs(x * width) < half * (1.0 + Flare) + 0.4) crag[s][i].At.y = Mathf.Max(crag[s][i].At.y, (float)(roof + 0.8));
                }
            }
            for (int s = 0; s < CragSlices; s++)
                for (int i = 0; i < CragAcross; i++) Face(crag[s][i], crag[s][i + 1], crag[s + 1][i + 1], crag[s + 1][i], false);

            // ---- its face, in rings from the opening outwards
            var inside = Line(slice.Left, slice.Roof, slice.Right);
            var rings = new CaveRockPoint[CragRings + 1][];
            rings[CragRings] = crag[0];
            for (int r = 1; r < CragRings; r++)
            {
                double share = (double)r / CragRings;
                rings[r] = new CaveRockPoint[CragAcross + 1];
                for (int i = 0; i <= CragAcross; i++)
                {
                    Vector3 a = i % 2 == 0 ? inside[i / 2].At : (inside[i / 2].At + inside[i / 2 + 1].At) * 0.5f, m = Vector3.Lerp(a, crag[0][i].At, (float)share);
                    var at = new CaveVec2(m.x, m.z);
                    if (i == 0 || i == CragAcross) { rings[r][i] = new CaveRockPoint(at.X, Land(at), at.Y, 0.8); continue; }
                    // The rock over the opening stands out like a brow, and the sides like posts.
                    double up = Smooth((m.y - Land(at)) / 1.2), out_ = up * (0.45 + 0.35 * Noise(at, m.y, 1.3) + 0.15 * Noise(at, m.y, 0.6));
                    rings[r][i] = new CaveRockPoint(at.X + forward.X * out_, m.y + 0.2 * up * Noise(at, m.y + 50.0, 1.1), at.Y + forward.Y * out_, 0.95);
                }
            }
            for (int i = 0; i < inside.Count - 1; i++)
            {
                CaveRockPoint a = rings[1][2 * i], b = rings[1][2 * i + 1], c = rings[1][2 * i + 2];
                Triangle(inside[i], b, a, false);
                Triangle(inside[i], inside[i + 1], b, false);
                Triangle(inside[i + 1], c, b, false);
            }
            for (int r = 1; r < CragRings; r++)
                for (int i = 0; i < CragAcross; i++) Face(rings[r][i], rings[r][i + 1], rings[r + 1][i + 1], rings[r + 1][i], false);

            // From the opening's left foot round the crag to its right foot, and back over the threshold.
            var foot = new List<CaveRockPoint> { slice.Floor[0] };
            for (int r = 1; r < CragRings; r++) foot.Add(rings[r][0]);
            for (int s = 0; s < CragSlices; s++) foot.Add(crag[s][0]);
            foot.AddRange(crag[CragSlices]);
            for (int s = CragSlices - 1; s >= 0; s--) foot.Add(crag[s][CragAcross]);
            for (int r = CragRings - 1; r > 0; r--) foot.Add(rings[r][CragAcross]);
            for (int k = across; k > 0; k--) foot.Add(slice.Floor[k]);
            return foot;
        }

        /// <summary>The crag seen from the front, from its left foot over the top to its right one: steep sides and a flat top, in
        /// even steps. Across from -1 to 1, up from 0 to 1.</summary>
        static CaveVec2[] Outline(double beside)
        {
            const int fine = 400;
            CaveVec2 On(int n)
            {
                double angle = Math.PI * (1.0 - (double)n / fine), c = Math.Cos(angle);
                return new CaveVec2(Math.Sign(c) * Math.Pow(Math.Abs(c), 0.7), n == 0 || n == fine ? 0.0 : Math.Pow(Math.Sin(angle), 0.7));
            }
            double Step(int n) { var d = On(n) - On(n - 1); return Math.Sqrt(d.X * d.X * beside * beside + d.Y * d.Y * CragHeight * CragHeight); }
            double whole = 0, gone = 0;
            for (int n = 1; n <= fine; n++) whole += Step(n);
            var points = new CaveVec2[CragAcross + 1];
            points[0] = On(0);
            points[CragAcross] = On(fine);
            for (int n = 1, i = 1; n < fine && i < CragAcross; n++)
            {
                gone += Step(n);
                if (gone >= whole * i / CragAcross) points[i++] = On(n);
            }
            return points;
        }

        /// <summary>A point of the crag. Where it stands clear of the land it is pushed about: big blocks, small ones, and level ledges.</summary>
        static CaveRockPoint Weather(CaveVec2 at, double land, double lift, CaveVec2 forward, CaveVec2 aside)
        {
            double y = land + lift, clear = Smooth(lift / 1.5);
            if (clear > 0)
            {
                double out_ = clear * (0.45 * Noise(at, y, 1.5) + 0.2 * Noise(at, y, 0.7) + 0.22 * Noise(new CaveVec2(at.X * 0.1, at.Y * 0.1), y, 0.8));
                y += clear * (0.4 * Noise(at, y + 40.0, 1.4) + 0.12 * Noise(at, y + 40.0, 0.6));
                at = at + aside * out_ + forward * (0.5 * out_);
            }
            return new CaveRockPoint(at.X, y, at.Y, lift > 0 ? 1.0 : 0.8);
        }

        /// <summary>A wall of the tunnel. As <see cref="Column"/>, but free of any module's outline.</summary>
        void Side(CaveRockPoint[] column, CaveVec2 foot, CaveVec2 outward, double y, double spring, double free)
        {
            double lowest = 0;
            for (int j = 0; j <= CaveArch.Rows; j++)
            {
                double up = spring * j / CaveArch.Rows;
                double push = CaveArch.Ledge[j] + free * (Rough * Noise(foot, up, 1.9) + Bulge * Noise(foot, 60.0 + 0.4 * up, 3.7));
                push = Math.Max(-0.08, Math.Min(MaxOutward, push));
                if (j == 0) lowest = push = Math.Min(push, MaxOutward - CaveArch.Ledge[1]); // the foot slopes out, see Column
                else if (j == 1) push = Math.Max(push, lowest + CaveArch.Ledge[1]);
                var at = foot + outward * push;
                column[j] = new CaveRockPoint(at.X, y + up, at.Y, CaveArch.ShadeAt(j));
            }
        }

        /// <summary>Up the left side, over the top and down the right.</summary>
        static List<CaveRockPoint> Line(CaveRockPoint[] left, CaveRockPoint[] top, CaveRockPoint[] right)
        {
            var line = new List<CaveRockPoint>(left);
            for (int k = 1; k < top.Length - 1; k++) line.Add(top[k]);
            for (int j = right.Length - 1; j >= 0; j--) line.Add(right[j]);
            return line;
        }

        /// <summary>A quad whose corners may coincide.</summary>
        void Face(CaveRockPoint a, CaveRockPoint b, CaveRockPoint c, CaveRockPoint d, bool ground)
        {
            if (a.At == b.At || b.At == c.At) { if (c.At != d.At && a.At != c.At && a.At != d.At) Triangle(a, c, d, ground); }
            else if (c.At == d.At || d.At == a.At) { if (a.At != c.At) Triangle(a, b, c, ground); }
            else Quad(a, b, c, d, ground);
        }

        // ---- boulders

        /// <summary>Way behind the threshold, way to the side from the edge of the opening, and radius, of each boulder.</summary>
        static readonly double[,] Loose =
        {
            { -0.3, 3.0, 1.15 }, { -1.9, 2.1, 0.6 }, { 2.2, 3.7, 1.0 }, { -3.6, 3.0, 0.42 },
            { 0.1, -2.7, 0.95 }, { -1.3, -3.6, 0.7 }, { 3.4, -3.6, 1.2 }, { -2.9, -1.9, 0.38 },
            { 9.5, 3.4, 0.9 }, { 12.5, -4.2, 1.1 }, { 7.6, -5.4, 0.7 },
        };

        void Scatter(CaveSite site, ICaveGround ground, int socket)
        {
            var e = module.Sockets[socket];
            CaveVec2 forward = CaveVec2.FromHeading(e.Heading), right = CaveVec2.FromHeading(e.Heading + 90.0);
            var threshold = e.Position + forward * CaveSites.TunnelLength;
            double edge = CaveSpec.WidthMetres(e.Width) * 0.5 * (1.0 + Flare);
            // Half of all sites have them the other way round.
            double turn = Lattice((long)site.Mouth.X, 7, (long)site.Mouth.Y) < 0 ? -1.0 : 1.0;
            for (int i = 0; i < Loose.GetLength(0); i++)
            {
                double aside = Loose[i, 1], size = Loose[i, 2];
                var at = threshold - forward * Loose[i, 0] + right * (turn * (aside + Math.Sign(aside) * edge));
                size *= 1.0 + 0.2 * Noise(site.ToGround(at), 3.0, 1.0);
                // On a slope it stands in the ground on its lower side too.
                double low = double.MaxValue, high = double.MinValue;
                for (int n = 0; n < 8; n++)
                {
                    double y = CaveMouth.Surface(site, ground, at + CaveVec2.FromHeading(n * 45.0) * (0.8 * size));
                    low = Math.Min(low, y);
                    high = Math.Max(high, y);
                }
                Boulder(at, low + 0.3 * size - 0.25 * (high - low), size);
            }
        }

        /// <summary>A rough block: an icosahedron with every side split in four, squashed and dented.</summary>
        void Boulder(CaveVec2 at, double y, double size)
        {
            float g = (1f + Mathf.Sqrt(5f)) * 0.5f;
            var corners = new[]
            {
                new Vector3(-1, g, 0), new Vector3(1, g, 0), new Vector3(-1, -g, 0), new Vector3(1, -g, 0), new Vector3(0, -1, g), new Vector3(0, 1, g),
                new Vector3(0, -1, -g), new Vector3(0, 1, -g), new Vector3(g, 0, -1), new Vector3(g, 0, 1), new Vector3(-g, 0, -1), new Vector3(-g, 0, 1),
            };
            int[] sides =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            double wide = 1.0 + 0.25 * Noise(at, 11.0, 0.9), deep = 1.0 + 0.25 * Noise(at, 12.0, 0.9), high = 0.8 + 0.15 * Noise(at, 13.0, 0.9);
            CaveRockPoint Dent(Vector3 way)
            {
                way.Normalize();
                double r = size * (1.0 + 0.3 * Noise(new CaveVec2(at.X + way.x * 0.9, at.Y + way.z * 0.9), way.y * 0.9, 0.55));
                return new CaveRockPoint(at.X + way.x * r * wide, y + way.y * r * high, at.Y + way.z * r * deep, 0.8 + 0.2 * Smooth(way.y + 0.6));
            }
            for (int i = 0; i < sides.Length; i += 3)
            {
                Vector3 a = corners[sides[i]], b = corners[sides[i + 1]], c = corners[sides[i + 2]];
                CaveRockPoint pa = Dent(a), pb = Dent(b), pc = Dent(c), ab = Dent(a + b), bc = Dent(b + c), ca = Dent(c + a);
                Outward(pa, ab, ca); Outward(ab, pb, bc); Outward(ca, bc, pc); Outward(ab, bc, ca);
            }
            void Outward(CaveRockPoint a, CaveRockPoint b, CaveRockPoint c)
            {
                var middle = new Vector3((float)at.X, (float)y, (float)at.Y);
                if (Vector3.Dot(Vector3.Cross(b.At - a.At, c.At - a.At), a.At + b.At + c.At - middle * 3f) >= 0) Triangle(a, b, c, false);
                else Triangle(a, c, b, false);
            }
        }
    }
}
