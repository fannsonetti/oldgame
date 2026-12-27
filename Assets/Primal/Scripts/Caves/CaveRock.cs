using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal.Caves
{
    /// <summary>
    /// Rock walls, roof, floor and pillars of one placed module, as loose flat-shaded triangles facing into the cave.
    /// Passages are swept from arch to arch. Rooms have a wall round their outline and a domed roof over a triangulated
    /// plan. The unevenness fades out towards every opening, where the surface ends exactly on the opening's
    /// <see cref="CaveArch"/>.
    /// </summary>
    public sealed partial class CaveRock
    {
        /// <summary>Farthest the rock may stand outside the module's outline. Less than half the clearance between modules.</summary>
        public const double MaxOutward = 0.24;

        const double Rough = 0.15;      // sideways unevenness of the walls
        const double Bulge = 0.16;      // the same, over longer stretches
        const double WallStep = 0.65;   // spacing of wall points, metres
        const double FloorStep = 0.85;  // spacing of loose points inside a room
        const double Keep = 0.42;       // loose points stay this far from walls and pillars
        const double LowRoof = 2.1;     // lowest roof away from the openings

        const float WallShade = 1f, FloorShade = 0.9f; // no colour here: that is the stone's

        public readonly List<Vector3> Points = new List<Vector3>();
        public readonly List<Vector3> Normals = new List<Vector3>();
        public readonly List<Vector2> Uvs = new List<Vector2>();
        public readonly List<Color> Colours = new List<Color>();

        readonly CavePlacedModule module;
        readonly CaveArch[] arches;
        readonly bool roof;

        /// <summary>Farthest the walls may stand into the module. Narrow passages keep their width.</summary>
        double Inward => module.Def.Corridor != null && (module.Sockets[0].Width == CaveWidth.Narrow || module.Sockets[1].Width == CaveWidth.Narrow) ? 0.08 : 0.2;

        /// <param name="roof">False leaves the roof off, to look in from above.</param>
        public static CaveRock Build(CaveLayout layout, int index, bool roof = true)
        {
            var rock = new CaveRock(layout, index, roof);
            if (rock.module.Def.Corridor != null) rock.Passage();
            else rock.Room();
            return rock;
        }

        CaveRock(CaveLayout layout, int index, bool roof)
        {
            module = layout.Modules[index];
            this.roof = roof;
            arches = new CaveArch[module.Sockets.Length];
            for (int s = 0; s < arches.Length; s++) arches[s] = CaveArch.Of(layout, index, s);
        }

        // ---- passages

        void Passage()
        {
            var o = module.Outline;
            int n = o.Length / 2 - 1;
            var right = new CaveVec2[n + 1];
            var left = new CaveVec2[n + 1];
            for (int i = 0; i <= n; i++) { right[i] = o[i]; left[i] = o[2 * n + 1 - i]; }

            // Places for a slice, evenly spread between the authored corners, on smooth curves through them.
            var rights = new List<CaveVec2>();
            var lefts = new List<CaveVec2>();
            var bases = new List<double>();
            for (int i = 0; i < n; i++)
            {
                double length = CaveVec2.Distance((right[i] + left[i]) * 0.5, (right[i + 1] + left[i + 1]) * 0.5);
                int steps = Math.Max(2, (int)Math.Round(length / WallStep));
                for (int k = 0; k < steps; k++)
                {
                    rights.Add(Curve(right, i, (double)k / steps));
                    lefts.Add(Curve(left, i, (double)k / steps));
                    bases.Add(Mix(module.Floor[i], module.Floor[i + 1], (double)k / steps));
                }
            }
            rights.Add(right[n]);
            lefts.Add(left[n]);

            int last = rights.Count - 1;
            var along = new double[last + 1];
            for (int i = 1; i <= last; i++) along[i] = along[i - 1] + CaveVec2.Distance((rights[i] + lefts[i]) * 0.5, (rights[i - 1] + lefts[i - 1]) * 0.5);

            CaveWidth from = module.Sockets[0].Width, to = module.Sockets[1].Width;
            var slice = arches[0].Mirrored();
            for (int i = 1; i <= last; i++)
            {
                double way = along[i] / along[last];
                double free = Smooth(Math.Min(along[i], along[last] - along[i]) / 1.4);
                var next = i == last ? arches[1] : Slice(lefts[i], rights[i], bases[i], free,
                    Mix(CaveArch.Spring(from), CaveArch.Spring(to), way), Mix(CaveArch.Crown(from), CaveArch.Crown(to), way));
                Join(slice, next);
                slice = next;
            }
        }

        CaveArch Slice(CaveVec2 left, CaveVec2 right, double ground, double free, double spring, double crown)
        {
            const int rows = CaveArch.Rows, across = CaveArch.Across;
            var a = new CaveArch();
            var outward = (right - left) * (1.0 / CaveVec2.Distance(left, right));
            crown = Mix(crown, Math.Max(crown, module.Def.Height), free);
            Column(a.Left, left, outward * -1.0, ground, spring, free);
            Column(a.Right, right, outward, ground, spring, free);
            CaveVec2 l0 = a.Left[0].Plan, r0 = a.Right[0].Plan, l1 = a.Left[rows].Plan, r1 = a.Right[rows].Plan;
            for (int k = 1; k < across; k++)
            {
                double t = (double)k / across;
                var low = l0 + (r0 - l0) * t;
                var high = l1 + (r1 - l1) * t;
                a.Floor[k] = new CaveRockPoint(low.X, ground + FloorAt(low, free), low.Y, 1.0);
                a.Roof[k] = new CaveRockPoint(high.X, ground + CaveArch.Rise(2.0 * t - 1.0, spring, crown) + 0.16 * free * Noise(high, 9.0, 1.7), high.Y, 0.72);
            }
            a.Weld();
            return a;
        }

        /// <summary>The rock between two slices, one step along the passage.</summary>
        void Join(CaveArch a, CaveArch b)
        {
            for (int k = 0; k < CaveArch.Across; k++)
            {
                Quad(a.Floor[k], b.Floor[k], b.Floor[k + 1], a.Floor[k + 1], true);
                if (roof) Quad(a.Roof[k], a.Roof[k + 1], b.Roof[k + 1], b.Roof[k], false);
            }
            for (int j = 0; j < CaveArch.Rows; j++)
            {
                Quad(a.Right[j], b.Right[j], b.Right[j + 1], a.Right[j + 1], false);
                Quad(b.Left[j], a.Left[j], a.Left[j + 1], b.Left[j + 1], false);
            }
        }

        static CaveVec2 Curve(CaveVec2[] p, int i, double t)
        {
            CaveVec2 b = p[i], c = p[i + 1];
            var a = i > 0 ? p[i - 1] : b * 2.0 - c;
            var d = i + 2 < p.Length ? p[i + 2] : c * 2.0 - b;
            return (b * 2.0 + (c - a) * t + (a * 2.0 - b * 5.0 + c * 4.0 - d) * (t * t) + (b * 3.0 - a - c * 3.0 + d) * (t * t * t)) * 0.5;
        }

        // ---- rooms

        /// <summary>A point on a wall loop. Openings have loop points without a wall: only a floor and a roof.</summary>
        sealed class Post
        {
            public CaveRockPoint[] Column;
            public CaveRockPoint Floor, Roof;
            public Post(CaveRockPoint[] column) { Column = column; Floor = column[0]; Roof = column[CaveArch.Rows]; }
            public Post(CaveRockPoint floor, CaveRockPoint roof) { Floor = floor; Roof = roof; }
        }

        double ground, roomSpring, roomReach;
        readonly List<CaveVec2> wallLine = new List<CaveVec2>();
        readonly List<int> wallEnds = new List<int>();

        void Room()
        {
            var o = module.Outline;
            int n = o.Length;
            var mouth = new int[n];
            for (int i = 0; i < n; i++) mouth[i] = -1;
            int start = 0;
            for (int s = 0; s < module.Sockets.Length; s++)
            {
                var k = module.Sockets[s];
                int edge = CaveOutline.MouthEdge(o, k.Position, k.Heading, k.Width);
                if (edge < 0) throw new InvalidOperationException("Cave module " + module.Def.Id + ": opening " + s + " has no mouth.");
                mouth[edge] = s;
                start = edge;
            }

            // Round the outline from an opening: its arch, then the wall up to the next opening.
            var runs = new List<KeyValuePair<int, List<CaveVec2>>>();
            for (int i = 0; i < n; i++)
            {
                int e = (start + i) % n;
                if (mouth[e] >= 0) runs.Add(new KeyValuePair<int, List<CaveVec2>>(mouth[e], new List<CaveVec2> { o[(e + 1) % n] }));
                else
                {
                    var run = runs[runs.Count - 1].Value;
                    CaveVec2 a = o[e], b = o[(e + 1) % n];
                    int steps = Math.Max(1, (int)Math.Round(CaveVec2.Distance(a, b) / WallStep));
                    for (int k = 1; k <= steps; k++) run.Add(a + (b - a) * ((double)k / steps));
                }
            }
            foreach (var run in runs)
            {
                Round(run.Value);
                wallLine.AddRange(run.Value);
                wallEnds.Add(wallLine.Count);
            }

            ground = module.Floor[0];
            roomSpring = Math.Max(LowRoof, module.Def.Height * 0.58);
            roomReach = Math.Min(2.2, 0.85 * Deepest());

            var points = new List<CaveVec2>();
            var posts = new List<Post>();
            var loops = new List<int[]>();
            const int rows = CaveArch.Rows, across = CaveArch.Across;
            foreach (var run in runs)
            {
                var arch = arches[run.Key];
                posts.Add(new Post(arch.Right));
                for (int k = across - 1; k > 0; k--) posts.Add(new Post(arch.Floor[k], arch.Roof[k]));
                posts.Add(new Post(arch.Left));
                var line = run.Value;
                for (int i = 1; i < line.Count - 1; i++)
                {
                    var way = line[i + 1] - line[i - 1];
                    var column = new CaveRockPoint[rows + 1];
                    Column(column, line[i], new CaveVec2(way.Y, -way.X) * (1.0 / way.Length), ground, SpringAt(line[i], out double free), free);
                    posts.Add(new Post(column));
                }
            }
            loops.Add(Loop(posts, points, 0));

            for (int i = 0; i < module.PillarCentres.Length; i++)
            {
                int first = posts.Count;
                PillarPosts(module.PillarCentres[i], module.PillarRadii[i], posts);
                loops.Add(Loop(posts, points, first));
            }

            var floor = new List<CaveRockPoint>();
            var top = new List<CaveRockPoint>();
            foreach (var post in posts) { floor.Add(post.Floor); top.Add(post.Roof); }
            foreach (var at in LoosePoints())
            {
                points.Add(at);
                double height = RoofAt(at, out double free);
                floor.Add(new CaveRockPoint(at.X, ground + FloorAt(at, free), at.Y, 1.0));
                top.Add(new CaveRockPoint(at.X, ground + height, at.Y, 0.72));
            }

            var tris = CaveTriangulation.Fill(points, loops);
            for (int i = 0; i < tris.Count; i += 3)
            {
                Triangle(floor[tris[i]], floor[tris[i + 2]], floor[tris[i + 1]], true);
                if (roof) Triangle(top[tris[i]], top[tris[i + 1]], top[tris[i + 2]], false);
            }
            foreach (var loop in loops)
                for (int i = 0; i < loop.Length; i++)
                {
                    Post a = posts[loop[i]], b = posts[loop[(i + 1) % loop.Length]];
                    if (a.Column == null || b.Column == null) continue;
                    for (int j = 0; j < rows; j++) Quad(a.Column[j], b.Column[j], b.Column[j + 1], a.Column[j + 1], false);
                }
        }

        static int[] Loop(List<Post> posts, List<CaveVec2> points, int first)
        {
            var loop = new int[posts.Count - first];
            for (int i = 0; i < loop.Length; i++) { loop[i] = first + i; points.Add(posts[first + i].Floor.Plan); }
            return loop;
        }

        /// <summary>Takes the edge off the outline's corners. The ends, at the openings, stay.</summary>
        static void Round(List<CaveVec2> line)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                var old = line.ToArray();
                for (int i = 1; i < old.Length - 1; i++) line[i] = old[i] * 0.5 + (old[i - 1] + old[i + 1]) * 0.25;
            }
        }

        /// <summary>A pillar's posts, clockwise, because the room lies outside it. Wider at the foot and at the roof.</summary>
        void PillarPosts(CaveVec2 centre, double radius, List<Post> posts)
        {
            int sides = Math.Max(7, (int)Math.Round(2.0 * Math.PI * radius / WallStep));
            double height = RoofAt(centre, out _) - 0.25;
            double[] girth = { 1.0, 0.84, 0.76, 0.82, 1.0 };
            for (int k = 0; k < sides; k++)
            {
                var side = CaveVec2.FromHeading(k * 360.0 / sides);
                var column = new CaveRockPoint[CaveArch.Rows + 1];
                for (int j = 0; j <= CaveArch.Rows; j++)
                {
                    double y = height * j / CaveArch.Rows;
                    var at = centre + side * (radius * girth[j]);
                    at = at + side * (radius * 0.12 * (Noise(at, y, 1.1) - 1.0));
                    column[j] = new CaveRockPoint(at.X, ground + y, at.Y, CaveArch.ShadeAt(j));
                }
                posts.Add(new Post(column));
            }
        }

        /// <summary>Points for the floor and roof away from the walls: some just inside each opening, the rest spread evenly.</summary>
        List<CaveVec2> LoosePoints()
        {
            var found = new List<CaveVec2>();
            foreach (var s in module.Sockets)
            {
                double half = CaveSpec.WidthMetres(s.Width) * 0.5;
                var right = CaveVec2.FromHeading(s.Heading + 90.0);
                foreach (double u in new[] { 0.0, -0.55, 0.55 }) TryPoint(found, s.Position - CaveVec2.FromHeading(s.Heading) * 0.6 + right * (u * half), 0.3);
            }
            int row = 0;
            for (double y = module.Min.Y; y <= module.Max.Y; y += FloorStep * 0.87, row++)
                for (double x = module.Min.X + (row % 2) * FloorStep * 0.5; x <= module.Max.X; x += FloorStep)
                {
                    var at = new CaveVec2(x, y);
                    TryPoint(found, at + new CaveVec2(Noise(at, 3.0, 0.37), Noise(at, 7.0, 0.37)) * (FloorStep * 0.3), FloorStep * 0.6);
                }
            return found;
        }

        void TryPoint(List<CaveVec2> found, CaveVec2 at, double apart)
        {
            if (!CaveGeometry.PointInPolygon(at, module.Outline) || CaveGeometry.BoundaryDistance(at, module.Outline) < Keep || WallDistance(at) < Keep) return;
            for (int i = 0; i < module.PillarCentres.Length; i++)
                if (CaveVec2.Distance(at, module.PillarCentres[i]) < module.PillarRadii[i] + Keep) return;
            foreach (var other in found) if (CaveVec2.Distance(at, other) < apart) return;
            found.Add(at);
        }

        double WallDistance(CaveVec2 at)
        {
            double best = double.MaxValue;
            int first = 0;
            foreach (int end in wallEnds)
            {
                for (int i = first; i < end - 1; i++) best = Math.Min(best, CaveGeometry.PointSegmentDistance(at, wallLine[i], wallLine[i + 1]));
                first = end;
            }
            return best;
        }

        /// <summary>Distance from the wall of the spot farthest from it.</summary>
        double Deepest()
        {
            double best = 0.6;
            for (double y = module.Min.Y; y <= module.Max.Y; y += 0.5)
                for (double x = module.Min.X; x <= module.Max.X; x += 0.5)
                {
                    var at = new CaveVec2(x, y);
                    if (CaveGeometry.PointInPolygon(at, module.Outline)) best = Math.Max(best, WallDistance(at));
                }
            return best;
        }

        /// <summary>The nearest opening and how free of it a place is: 0 in the opening, 1 well away.</summary>
        CaveSocketInstance Nearest(CaveVec2 at, out double free)
        {
            CaveSocketInstance nearest = null;
            double best = double.MaxValue;
            foreach (var s in module.Sockets)
            {
                var along = CaveVec2.FromHeading(s.Heading + 90.0) * (CaveSpec.WidthMetres(s.Width) * 0.5);
                double d = CaveGeometry.PointSegmentDistance(at, s.Position - along, s.Position + along);
                if (d < best) { best = d; nearest = s; }
            }
            free = Smooth(best / 1.7);
            return nearest;
        }

        double SpringAt(CaveVec2 at, out double free)
        {
            var s = Nearest(at, out free);
            return Mix(CaveArch.Spring(s.Width), roomSpring, free);
        }

        /// <summary>A dome that starts from the walls, brought down to the arch near an opening.</summary>
        double RoofAt(CaveVec2 at, out double free)
        {
            var s = Nearest(at, out free);
            double up = Math.Min(1.0, WallDistance(at) / roomReach);
            double dome = roomSpring + (Math.Max(module.Def.Height, roomSpring + 0.4) - roomSpring) * Math.Sqrt(1.0 - (1.0 - up) * (1.0 - up)) + 0.25 * Noise(at, 9.0, 2.3);
            double across = CaveVec2.Dot(at - s.Position, CaveVec2.FromHeading(s.Heading + 90.0)) / (CaveSpec.WidthMetres(s.Width) * 0.5);
            return Mix(CaveArch.Rise(across, CaveArch.Spring(s.Width), CaveArch.Crown(s.Width)), Math.Max(LowRoof, dome), free);
        }

        // ---- shared

        /// <summary>One upright line of wall points, from the floor to where the roof starts.</summary>
        void Column(CaveRockPoint[] column, CaveVec2 foot, CaveVec2 outward, double ground, double spring, double free)
        {
            double lowest = 0, most = Outward(foot);
            for (int j = 0; j <= CaveArch.Rows; j++)
            {
                bool bottom = j == 0, top = j == CaveArch.Rows;
                double y = spring * j / CaveArch.Rows, row = spring / CaveArch.Rows;
                // Away from the openings the ledges come and go, and rise and fall, so they do not run on like planks.
                double ledge = CaveArch.Ledge[j] * Mix(1.0, 0.9 + 1.5 * Noise(foot, 40.0 + 3.0 * j, 1.6), free);
                double push = ledge + free * (Rough * Noise(foot, y, 1.9) + Bulge * Noise(foot, 60.0 + 0.4 * y, 3.7) - (top ? 0.10 : 0.0));
                push = Math.Max(push, -Inward);
                // The foot always slopes out. Beside a nearly upright foot, a character controller that brushes the wall
                // while climbing takes it for ground that is too steep, and stops dead.
                if (bottom) lowest = push = Math.Min(push, most - CaveArch.Ledge[1]);
                else if (j == 1) push = Math.Max(push, lowest + CaveArch.Ledge[1]);
                push = Math.Min(push, most);
                if (!bottom) y += free * row * (top ? 0.25 : 0.42) * Noise(foot, 20.0 + 2.0 * j, 1.5);
                var at = foot + outward * push;
                if (!CaveGeometry.PointInPolygon(at, module.Outline))
                {
                    double over = CaveGeometry.BoundaryDistance(at, module.Outline) - MaxOutward;
                    if (over > 0) at = at - outward * over;
                }
                column[j] = new CaveRockPoint(at.X, ground + y, at.Y, CaveArch.ShadeAt(j));
            }
        }

        /// <summary>
        /// How far a wall may stand outside the outline. Where a room curves forward round the start of the next module, only
        /// a thin wedge of rock lies between the two, so the room has to stay within its own outline there.
        /// </summary>
        double Outward(CaveVec2 foot)
        {
            foreach (var s in module.Sockets)
                if (CaveVec2.Dot(foot - s.Position, CaveVec2.FromHeading(s.Heading)) > 1e-3 && CaveVec2.Distance(foot, s.Position) < CaveSpec.WidthMetres(s.Width) * 0.5 + 1.5) return 0.0;
            return MaxOutward;
        }

        static double FloorAt(CaveVec2 at, double free) => 0.06 * free * Noise(at, 5.0, 2.1);

        static double Mix(double a, double b, double t) => a + (b - a) * t;

        static double Smooth(double t)
        {
            t = Math.Max(0.0, Math.Min(1.0, t));
            return t * t * (3.0 - 2.0 * t);
        }

        void Quad(CaveRockPoint a, CaveRockPoint b, CaveRockPoint c, CaveRockPoint d, bool ground)
        {
            // Split along the shorter diagonal, which follows the rock better.
            if ((a.At - c.At).sqrMagnitude <= (b.At - d.At).sqrMagnitude) { Triangle(a, b, c, ground); Triangle(a, c, d, ground); }
            else { Triangle(a, b, d, ground); Triangle(b, c, d, ground); }
        }

        void Triangle(CaveRockPoint a, CaveRockPoint b, CaveRockPoint c, bool ground)
        {
            var normal = Vector3.Cross(b.At - a.At, c.At - a.At);
            float size = normal.magnitude;
            normal = size > 1e-9f ? normal / size : Vector3.up;
            Point(a, normal, ground);
            Point(b, normal, ground);
            Point(c, normal, ground);
        }

        void Point(CaveRockPoint p, Vector3 normal, bool ground)
        {
            const float scale = 1f / 5f; // one texture every 5 m
            Points.Add(p.At);
            Normals.Add(normal);
            Uvs.Add((IsLevel(normal) ? new Vector2(p.At.x, p.At.z) : Mathf.Abs(normal.x) >= Mathf.Abs(normal.z) ? new Vector2(p.At.z, p.At.y) : new Vector2(p.At.x, p.At.y)) * scale);
            float shade = (ground ? FloorShade : WallShade) * p.Shade;
            Colours.Add(new Color(shade, shade, shade, 1f));
        }

        /// <summary>Faces up or down more than sideways.</summary>
        static bool IsLevel(Vector3 normal) => Mathf.Abs(normal.y) >= Mathf.Max(Mathf.Abs(normal.x), Mathf.Abs(normal.z));

        /// <summary>Smooth noise from -1 to 1. It belongs to the place, so a cave always gets the same rock.</summary>
        static double Noise(CaveVec2 at, double height, double size)
        {
            double x = at.X / size, y = height / size, z = at.Y / size;
            double fx = Math.Floor(x), fy = Math.Floor(y), fz = Math.Floor(z);
            double tx = Smooth(x - fx), ty = Smooth(y - fy), tz = Smooth(z - fz), sum = 0;
            for (int i = 0; i < 8; i++)
            {
                int a = i & 1, b = (i >> 1) & 1, c = i >> 2;
                sum += Lattice((long)fx + a, (long)fy + b, (long)fz + c) * (a == 1 ? tx : 1 - tx) * (b == 1 ? ty : 1 - ty) * (c == 1 ? tz : 1 - tz);
            }
            return sum;
        }

        static double Lattice(long x, long y, long z)
        {
            unchecked
            {
                ulong h = (ulong)x * 0x9E3779B97F4A7C15UL ^ (ulong)y * 0xC2B2AE3D27D4EB4FUL ^ (ulong)z * 0x165667B19E3779F9UL;
                h ^= h >> 31; h *= 0xBF58476D1CE4E5B9UL; h ^= h >> 29; h *= 0x94D049BB133111EBUL; h ^= h >> 32;
                return (h >> 11) * (2.0 / (1UL << 53)) - 1.0;
            }
        }

        /// <summary>Two parts, to go with <see cref="CaveStones.Of"/>: the sides, then the floors and roofs.</summary>
        public Mesh ToMesh()
        {
            var mesh = new Mesh { name = "Cave rock " + module.Def.Id };
            List<int> sides = new List<int>(), level = new List<int>();
            for (int i = 0; i < Points.Count; i++) (IsLevel(Normals[i]) ? level : sides).Add(i);
            if (Points.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(Points);
            mesh.SetNormals(Normals);
            mesh.SetUVs(0, Uvs);
            mesh.SetColors(Colours);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(sides, 0);
            mesh.SetTriangles(level, 1);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// The same rock for casting shadows only, set back into the rock and closed from both sides, so that no sunlight
        /// gets in. The visible rock cannot do this. Shadows are drawn with every corner pushed a little along its normal,
        /// which pulls flat-shaded triangles apart, and the light's bias leaves bright lines along the foot of the walls.
        /// </summary>
        public Mesh ToShadowMesh()
        {
            const float back = 0.12f;
            var ids = new Dictionary<Vector3, int>();
            var points = new List<Vector3>();
            var inward = new List<Vector3>();
            int corners = Points.Count;
            var triangles = new int[corners * 2];
            for (int i = 0; i < corners; i++)
            {
                if (!ids.TryGetValue(Points[i], out int id)) { ids.Add(Points[i], id = points.Count); points.Add(Points[i]); inward.Add(Vector3.zero); }
                inward[id] += Normals[i];
                triangles[i] = id;
                triangles[2 * corners - 1 - i] = id;
            }
            // Both modules at a joint must move its points alike: straight out from the middle of the opening.
            for (int k = 0; k < arches.Length; k++)
            {
                var s = module.Sockets[k];
                var middle = new Vector3((float)s.Position.X, (float)(s.Floor + CaveArch.Crown(s.Width) * 0.5), (float)s.Position.Y);
                foreach (var side in new[] { arches[k].Floor, arches[k].Roof, arches[k].Left, arches[k].Right })
                    foreach (var p in side) if (ids.TryGetValue(p.At, out int id)) inward[id] = middle - p.At;
            }
            var normals = new Vector3[points.Count];
            for (int i = 0; i < normals.Length; i++)
            {
                points[i] -= inward[i].normalized * back;
                normals[i] = Vector3.up;
            }
            var mesh = new Mesh { name = "Cave shadow " + module.Def.Id };
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
