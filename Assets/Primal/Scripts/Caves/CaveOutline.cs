using System;
using System.Collections.Generic;

namespace Primal.Caves
{
    /// <summary>
    /// Writes a room's wall loop point by point. Go round the room in one direction. <see cref="Mouth"/> adds the two
    /// points of an opening in that order and records its socket.
    /// </summary>
    public sealed class CaveOutline
    {
        readonly List<CaveVec2> points = new List<CaveVec2>();
        readonly List<CaveSocket> sockets = new List<CaveSocket>();
        readonly List<CaveVec2> pillarCentres = new List<CaveVec2>();
        readonly List<double> pillarRadii = new List<double>();
        readonly List<KeyValuePair<CaveVec2, CaveOreSize>> ores = new List<KeyValuePair<CaveVec2, CaveOreSize>>();

        /// <summary>A wall corner, in metres.</summary>
        public CaveOutline P(double x, double y)
        {
            points.Add(new CaveVec2(x, y));
            return this;
        }

        /// <summary>
        /// An opening centred on (x, y). Heading is the way out of the room: 0 north (+Y), 90 east (+X), 180 south, 270 west.
        /// The two mouth points are added in counter-clockwise order, so the whole loop must run counter-clockwise.
        /// </summary>
        public CaveOutline Mouth(double x, double y, double heading, CaveWidth width)
        {
            var centre = new CaveVec2(x, y);
            var along = CaveVec2.FromHeading(heading - 90.0) * (CaveSpec.WidthMetres(width) * 0.5);
            points.Add(centre - along);
            points.Add(centre + along);
            sockets.Add(new CaveSocket { Position = centre, Heading = CaveHeading.Normalise(heading), Width = width });
            return this;
        }

        /// <summary>A rock pillar standing in the room.</summary>
        public CaveOutline Pillar(double x, double y, double radius)
        {
            pillarCentres.Add(new CaveVec2(x, y));
            pillarRadii.Add(radius);
            return this;
        }

        /// <summary>A place for ore, on the wall nearest to (x, y), and the largest deposit that may be there.</summary>
        public CaveOutline Ore(double x, double y, CaveOreSize largest)
        {
            ores.Add(new KeyValuePair<CaveVec2, CaveOreSize>(new CaveVec2(x, y), largest));
            return this;
        }

        /// <summary>Moves a point onto the nearest wall, facing into the room.</summary>
        CaveOreSpot OnWall(CaveVec2 p, CaveOreSize largest)
        {
            var spot = new CaveOreSpot { Wall = p, Largest = largest };
            double least = double.MaxValue;
            for (int i = 0; i < points.Count; i++)
            {
                CaveVec2 a = points[i], along = points[(i + 1) % points.Count] - a;
                double t = Math.Max(0.0, Math.Min(1.0, CaveVec2.Dot(p - a, along) / CaveVec2.Dot(along, along)));
                double d = CaveVec2.Distance(p, a + along * t);
                if (d >= least) continue;
                least = d;
                spot.Wall = a + along * t;
                spot.Facing = CaveHeading.Normalise(Math.Atan2(-along.Y, along.X) * 180.0 / Math.PI); // the loop runs counter-clockwise
            }
            return spot;
        }

        public CaveModuleDef Build(string id, CaveModuleKind kind, double height, double weight)
        {
            return new CaveModuleDef
            {
                Id = id,
                Kind = kind,
                Height = height,
                Weight = weight,
                Outline = points.ToArray(),
                Sockets = sockets.ToArray(),
                PillarCentres = pillarCentres.ToArray(),
                PillarRadii = pillarRadii.ToArray(),
                OreSpots = ores.ConvertAll(o => OnWall(o.Key, o.Value)).ToArray(),
            };
        }

        /// <summary>
        /// Everything wrong with a module definition: a crossing wall loop, a clockwise loop, a socket without its mouth,
        /// a socket whose way out runs back through the room, or a pillar that blocks a wall gap or an opening.
        /// </summary>
        public static List<string> Problems(CaveModuleDef d)
        {
            var problems = new List<string>();
            var o = d.Outline;
            int n = o.Length;
            if (n < 3) { problems.Add("outline too short"); return problems; }

            double area2 = 0;
            for (int i = 0; i < n; i++)
            {
                var a = o[i];
                var b = o[(i + 1) % n];
                area2 += a.X * b.Y - b.X * a.Y;
                if (CaveVec2.Distance(a, b) < 0.05) problems.Add("wall " + i + " has no length");
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue;
                    if (CaveGeometry.SegmentsCross(a, b, o[j], o[(j + 1) % n])) problems.Add("walls " + i + " and " + j + " cross");
                }
            }
            if (area2 <= 0) problems.Add("outline must run counter-clockwise");

            for (int s = 0; s < d.Sockets.Length; s++)
            {
                var k = d.Sockets[s];
                if (MouthEdge(o, k.Position, k.Heading, k.Width) < 0) problems.Add("socket " + s + " has no mouth in the outline");
                var outward = CaveVec2.FromHeading(k.Heading);
                if (CaveGeometry.PointInPolygon(k.Position + outward * 0.1, o)) problems.Add("socket " + s + " faces into the room");
                var side = CaveVec2.FromHeading(k.Heading + 90.0) * (CaveSpec.WidthMetres(k.Width) * 0.5 - 0.02);
                for (int step = 1; step <= 40; step++)
                {
                    var at = k.Position + outward * (0.1 * step);
                    if (!CaveGeometry.PointInPolygon(at, o) && !CaveGeometry.PointInPolygon(at + side, o) && !CaveGeometry.PointInPolygon(at - side, o)) continue;
                    problems.Add("the way out of socket " + s + " runs back through the room");
                    break;
                }
            }

            for (int p = 0; p < d.PillarCentres.Length; p++)
            {
                var c = d.PillarCentres[p];
                double r = d.PillarRadii[p];
                if (!CaveGeometry.PointInPolygon(c, o)) problems.Add("pillar " + p + " is outside the room");
                else if (CaveGeometry.BoundaryDistance(c, o) < r + CaveSpec.PillarGap) problems.Add("pillar " + p + " is too close to a wall");
                for (int q = p + 1; q < d.PillarCentres.Length; q++)
                    if (CaveVec2.Distance(c, d.PillarCentres[q]) < r + d.PillarRadii[q] + CaveSpec.PillarGap) problems.Add("pillars " + p + " and " + q + " are too close");
            }
            return problems;
        }

        /// <summary>Index i of the outline edge (i, i+1) that is the mouth of this opening, or -1.</summary>
        public static int MouthEdge(CaveVec2[] outline, CaveVec2 position, double heading, CaveWidth width)
        {
            var along = CaveVec2.FromHeading(heading - 90.0) * (CaveSpec.WidthMetres(width) * 0.5);
            var a = position - along;
            var b = position + along;
            for (int i = 0; i < outline.Length; i++)
            {
                var p = outline[i];
                var q = outline[(i + 1) % outline.Length];
                if (Near(p, a) && Near(q, b) || Near(p, b) && Near(q, a)) return i;
            }
            return -1;
        }

        static bool Near(CaveVec2 a, CaveVec2 b) => CaveVec2.Distance(a, b) < 1e-3;
    }
}
