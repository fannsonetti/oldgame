using System;

namespace Primal.WorldGen
{
    /// <summary>
    /// A planet as flat ground. The plane repeats by sliding one <see cref="Period"/> along x or z, and by half a turn about the
    /// origin; with both, it covers the sphere exactly once per half period (the square conformal projection of Émile Guyou).
    /// Angles are true everywhere and both poles are ordinary ground. The curvature sits in four fold points, at 45° N and S on
    /// the 90° meridians, where (0, 0), (Period/2, 0), (0, Period/2) and (Period/2, Period/2) lie on the plane.
    /// x runs east and z north around latitude 0, longitude 0, which is at (Period/4, Period/4).
    /// Uses plain arithmetic only, so that every machine gets the same numbers.
    /// </summary>
    public sealed class PlanetSurface
    {
        /// <summary>Metres along one ground tile; a period is always an even number of them.</summary>
        public const int Tile = 128;
        const double Pi = 3.14159265358979324, HalfRoot = .70710678118654752;
        /// <summary>The period in the projection's own units: sqrt(2) times the lemniscate constant.</summary>
        const double Turn = 3.70814935460274383;

        /// <summary>Metres until the ground repeats, east-west and north-south.</summary>
        public readonly int Period;
        public int Half => Period / 2;
        /// <summary>Radius in metres of the globe with the same area.</summary>
        public readonly double Radius;

        public PlanetSurface(int sizeKm2)
        {
            Period = 2 * Tile * (int)Math.Floor(1000 * Math.Sqrt(2.0 * sizeKm2) / (2 * Tile) + .5);
            Radius = Math.Sqrt((double)Period * Period / (8 * Pi));
        }

        /// <summary>A place's one canonical position: x in [0, Period), z in [0, Period/2]. Turned: headings there are reversed.</summary>
        public (double x, double z, bool turned) Fold(double x, double z)
        {
            x = Wrap(x); z = Wrap(z); bool turned = z > Half || (z == 0 || z == Half) && x > Half;
            return turned ? (Wrap(Period - x), Wrap(Period - z), true) : (x, z, false);
        }

        double Wrap(double v) { v -= Math.Floor(v / Period) * Period; return v >= Period ? 0 : v; }

        /// <summary>The copy of a place that lies closest to (fromX, fromZ). Turned: it is a half-turned copy of (x, z).</summary>
        public (double x, double z, bool turned) Nearest(double fromX, double fromZ, double x, double z)
        {
            double ax = x + Period * Math.Floor((fromX - x) / Period + .5), az = z + Period * Math.Floor((fromZ - z) / Period + .5);
            double bx = -x + Period * Math.Floor((fromX + x) / Period + .5), bz = -z + Period * Math.Floor((fromZ + z) / Period + .5);
            return Sq(ax - fromX) + Sq(az - fromZ) <= Sq(bx - fromX) + Sq(bz - fromZ) ? (ax, az, false) : (bx, bz, true);
        }

        /// <summary>Metres over the ground between two places, the shortest way round.</summary>
        public double Distance(double ax, double az, double bx, double bz) { var n = Nearest(ax, az, bx, bz); return Math.Sqrt(Sq(n.x - ax) + Sq(n.z - az)); }

        static double Sq(double v) => v * v;

        /// <summary>Where a place lies on the unit sphere: x towards latitude 0 longitude 0, y towards 90° E, z towards the north pole.</summary>
        public (double x, double y, double z) Direction(double x, double z)
        {
            Solve(x, z, out double nr, out double ni, out double dr, out double di, out _);
            double n = nr * nr + ni * ni, d = dr * dr + di * di, s = n + d;
            return ((d - n) / s, 2 * (nr * dr + ni * di) / s, 2 * (ni * dr - nr * di) / s);
        }

        /// <summary>Metres walked per metre on the globe: 0.68 at the middle of each face, 0.96 at the poles, unbounded at the four fold points.</summary>
        public double GroundScale(double x, double z)
        {
            Solve(x, z, out double nr, out double ni, out double dr, out double di, out double slope);
            return (nr * nr + ni * ni + dr * dr + di * di) / (2 * Math.Max(slope, 1e-9)) * Period / (Turn * Radius);
        }

        /// <summary>The point of the sphere as a fraction n/d on the plane touching it at latitude 0, longitude 0.</summary>
        void Solve(double x, double z, out double nr, out double ni, out double dr, out double di, out double slope)
        {
            var f = Fold(x, z); double u = (f.x / Period - .25) * Turn, v = (f.z / Period - .25) * Turn;
            if (u > Turn / 2) u -= Turn;
            // The lemniscate sine: its series for a sixteenth of the argument, then doubled four times.
            double ar = (u - v) * HalfRoot / 16, ai = (u + v) * HalfRoot / 16;
            Mul(ar, ai, ar, ai, out double r, out double i); Mul(r, i, r, i, out r, out i);
            Series(r, i, 1, -1 / 10.0, 1 / 120.0, -11 / 15600.0, 211 / 3536000.0, out double sr, out double si); Mul(sr, si, ar, ai, out sr, out si);
            Series(r, i, 1, -1 / 2.0, 9 / 120.0, -143 / 15600.0, 3587 / 3536000.0, out double cr, out double ci);
            for (int k = 0; ; k++)
            {
                Mul(sr, si, sr, si, out double qr, out double qi); Mul(qr, qi, qr, qi, out qr, out qi);
                Mul(sr, si, cr, ci, out nr, out ni); nr *= 2; ni *= 2; dr = 1 + qr; di = qi;
                Mul(qr, qi, qr, qi, out double er, out double ei); er += 1 - 6 * qr; ei -= 6 * qi;
                if (k == 3) { slope = Math.Sqrt(er * er + ei * ei); break; }
                Div(nr, ni, dr, di, out sr, out si); Mul(dr, di, dr, di, out double gr, out double gi); Div(er, ei, gr, gi, out cr, out ci);
            }
            // back from the turned argument
            double t = (nr + ni) * HalfRoot; ni = (ni - nr) * HalfRoot; nr = t;
        }

        static void Mul(double ar, double ai, double br, double bi, out double r, out double i) { double t = ar * br - ai * bi; i = ar * bi + ai * br; r = t; }
        static void Div(double ar, double ai, double br, double bi, out double r, out double i) { double s = br * br + bi * bi, t = (ar * br + ai * bi) / s; i = (ai * br - ar * bi) / s; r = t; }
        static void Series(double r, double i, double a, double b, double c, double d, double e, out double sr, out double si)
        {
            sr = e; si = 0;
            Mul(sr, si, r, i, out sr, out si); sr += d; Mul(sr, si, r, i, out sr, out si); sr += c;
            Mul(sr, si, r, i, out sr, out si); sr += b; Mul(sr, si, r, i, out sr, out si); sr += a;
        }

        // ------------------------------------------------------------------ the way back, for maps and the locate command
        const int Coarse = 64;
        (double x, double y, double z)[] table;

        /// <summary>The canonical place in a direction. Not used by the generator.</summary>
        public (double x, double z) Locate(double x, double y, double z)
        {
            if (table == null)
            {
                var fresh = new (double, double, double)[Coarse * Coarse / 2]; double step = (double)Period / Coarse;
                for (int k = 0; k < fresh.Length; k++) fresh[k] = Direction((k % Coarse + .5) * step, (k / Coarse + .5) * step);
                table = fresh;
            }
            int near = 0; double most = -2;
            for (int k = 0; k < table.Length; k++) { double dot = table[k].x * x + table[k].y * y + table[k].z * z; if (dot > most) { most = dot; near = k; } }
            double cell = (double)Period / Coarse, px = (near % Coarse + .5) * cell, pz = (near / Coarse + .5) * cell, left = Miss(px, pz, x, y, z);
            // Newton's method with measured slopes; near a fold point a step may overshoot, so it is halved until it helps.
            for (int turn = 0; turn < 60 && left > 1e-11; turn++)
            {
                const double h = .01; var a = Direction(px, pz); var ex = Direction(px + h, pz); var ez = Direction(px, pz + h);
                double xx = (ex.x - a.x) / h, xy = (ex.y - a.y) / h, xz = (ex.z - a.z) / h, zx = (ez.x - a.x) / h, zy = (ez.y - a.y) / h, zz = (ez.z - a.z) / h;
                double dx = (xx * (x - a.x) + xy * (y - a.y) + xz * (z - a.z)) / Math.Max(1e-30, xx * xx + xy * xy + xz * xz);
                double dz = (zx * (x - a.x) + zy * (y - a.y) + zz * (z - a.z)) / Math.Max(1e-30, zx * zx + zy * zy + zz * zz);
                bool better = false;
                for (int cut = 0; cut < 12 && !better; cut++, dx *= .5, dz *= .5)
                {
                    double now = Miss(px + dx, pz + dz, x, y, z);
                    if (now < left) { px += dx; pz += dz; left = now; better = true; }
                }
                if (!better) break;
            }
            var f = Fold(px, pz); return (f.x, f.z);
        }

        double Miss(double px, double pz, double x, double y, double z) { var d = Direction(px, pz); return Math.Sqrt(Sq(d.x - x) + Sq(d.y - y) + Sq(d.z - z)); }
    }
}
