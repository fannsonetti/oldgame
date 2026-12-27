using System;

namespace Primal.Caves
{
    /// <summary>A point or direction on the cave floor, in metres. X runs east, Y runs north.</summary>
    public struct CaveVec2
    {
        public double X;
        public double Y;

        public CaveVec2(double x, double y) { X = x; Y = y; }

        public static CaveVec2 operator +(CaveVec2 a, CaveVec2 b) => new CaveVec2(a.X + b.X, a.Y + b.Y);
        public static CaveVec2 operator -(CaveVec2 a, CaveVec2 b) => new CaveVec2(a.X - b.X, a.Y - b.Y);
        public static CaveVec2 operator *(CaveVec2 a, double s) => new CaveVec2(a.X * s, a.Y * s);

        public double Length => Math.Sqrt(X * X + Y * Y);
        public static double Distance(CaveVec2 a, CaveVec2 b) => (a - b).Length;
        public static double Dot(CaveVec2 a, CaveVec2 b) => a.X * b.X + a.Y * b.Y;

        /// <summary>Unit direction of a heading in degrees. 0 is north (+Y), 90 is east (+X).</summary>
        public static CaveVec2 FromHeading(double degrees)
        {
            double r = degrees * Math.PI / 180.0;
            return new CaveVec2(Math.Sin(r), Math.Cos(r));
        }

        /// <summary>Rotates a vector so that every heading it represents grows by <paramref name="degrees"/>.</summary>
        public static CaveVec2 Turn(CaveVec2 v, double degrees)
        {
            double r = -degrees * Math.PI / 180.0;
            double c = Math.Cos(r), s = Math.Sin(r);
            return new CaveVec2(v.X * c - v.Y * s, v.X * s + v.Y * c);
        }

        public override string ToString() => "(" + X.ToString("0.00") + ", " + Y.ToString("0.00") + ")";
    }

    /// <summary>Heading helpers. Headings are degrees, normalised to (-180, 180].</summary>
    public static class CaveHeading
    {
        public static double Normalise(double degrees)
        {
            double d = degrees % 360.0;
            if (d > 180.0) d -= 360.0;
            if (d <= -180.0) d += 360.0;
            return d;
        }

        /// <summary>Absolute angle between two headings, 0 to 180.</summary>
        public static double Error(double a, double b) => Math.Abs(Normalise(a - b));
    }

    /// <summary>Planar geometry for cave outlines. Polygons are closed loops; the last point connects back to the first.</summary>
    public static class CaveGeometry
    {
        const double Eps = 1e-9;

        static double Cross(CaveVec2 o, CaveVec2 a, CaveVec2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);

        static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

        /// <summary>True when two segments cross at a point interior to both. Touching at an end does not count.</summary>
        public static bool SegmentsCross(CaveVec2 a, CaveVec2 b, CaveVec2 c, CaveVec2 d)
        {
            double d1 = Cross(a, b, c), d2 = Cross(a, b, d), d3 = Cross(c, d, a), d4 = Cross(c, d, b);
            return ((d1 > Eps && d2 < -Eps) || (d1 < -Eps && d2 > Eps))
                && ((d3 > Eps && d4 < -Eps) || (d3 < -Eps && d4 > Eps));
        }

        public static double PointSegmentDistance(CaveVec2 p, CaveVec2 a, CaveVec2 b)
        {
            var ab = b - a;
            double len2 = CaveVec2.Dot(ab, ab);
            double t = len2 <= Eps ? 0 : Clamp01(CaveVec2.Dot(p - a, ab) / len2);
            return CaveVec2.Distance(p, a + ab * t);
        }

        public static double SegmentDistance(CaveVec2 a, CaveVec2 b, CaveVec2 c, CaveVec2 d)
        {
            if (SegmentsCross(a, b, c, d)) return 0;
            return Math.Min(Math.Min(PointSegmentDistance(a, c, d), PointSegmentDistance(b, c, d)),
                            Math.Min(PointSegmentDistance(c, a, b), PointSegmentDistance(d, a, b)));
        }

        public static bool PointInPolygon(CaveVec2 p, CaveVec2[] poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                var a = poly[i];
                var b = poly[j];
                if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
                    inside = !inside;
            }
            return inside;
        }

        public static double BoundaryDistance(CaveVec2 p, CaveVec2[] poly)
        {
            double best = double.MaxValue;
            for (int i = 0; i < poly.Length; i++)
                best = Math.Min(best, PointSegmentDistance(p, poly[i], poly[(i + 1) % poly.Length]));
            return best;
        }

        /// <summary>True when the interiors overlap, or a wall of one crosses a wall of the other.</summary>
        public static bool Overlaps(CaveVec2[] a, CaveVec2[] b)
        {
            for (int i = 0; i < a.Length; i++)
                for (int j = 0; j < b.Length; j++)
                    if (SegmentsCross(a[i], a[(i + 1) % a.Length], b[j], b[(j + 1) % b.Length])) return true;
            for (int i = 0; i < a.Length; i++)
                if (PointInPolygon(a[i], b) && BoundaryDistance(a[i], b) > 0.05) return true;
            for (int j = 0; j < b.Length; j++)
                if (PointInPolygon(b[j], a) && BoundaryDistance(b[j], a) > 0.05) return true;
            return false;
        }

        /// <summary>Smallest wall-to-wall distance between two polygons. Zero when they cross.</summary>
        public static double MinDistance(CaveVec2[] a, CaveVec2[] b)
        {
            double best = double.MaxValue;
            for (int i = 0; i < a.Length; i++)
                for (int j = 0; j < b.Length; j++)
                    best = Math.Min(best, SegmentDistance(a[i], a[(i + 1) % a.Length], b[j], b[(j + 1) % b.Length]));
            return best;
        }

        /// <summary>True when two polygons that do not cross come closer to each other than the given gap.</summary>
        public static bool CloserThan(CaveVec2[] a, CaveVec2[] b, double gap)
        {
            for (int i = 0; i < a.Length; i++)
            {
                CaveVec2 p = a[i], q = a[(i + 1) % a.Length];
                double x0 = Math.Min(p.X, q.X) - gap, x1 = Math.Max(p.X, q.X) + gap, y0 = Math.Min(p.Y, q.Y) - gap, y1 = Math.Max(p.Y, q.Y) + gap;
                for (int j = 0; j < b.Length; j++)
                {
                    CaveVec2 c = b[j], d = b[(j + 1) % b.Length];
                    if (c.X < x0 && d.X < x0 || c.X > x1 && d.X > x1 || c.Y < y0 && d.Y < y0 || c.Y > y1 && d.Y > y1) continue;
                    if (SegmentDistance(p, q, c, d) < gap) return true;
                }
            }
            return false;
        }

        public static CaveVec2 Centroid(CaveVec2[] pts)
        {
            var c = new CaveVec2(0, 0);
            foreach (var p in pts) c = c + p;
            return pts.Length == 0 ? c : c * (1.0 / pts.Length);
        }

        public static double RadiusAbout(CaveVec2 centre, CaveVec2[] pts)
        {
            double r = 0;
            foreach (var p in pts) r = Math.Max(r, CaveVec2.Distance(centre, p));
            return r;
        }
    }
}
