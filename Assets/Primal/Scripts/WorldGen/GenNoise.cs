using System;

namespace Primal.WorldGen
{
    /// <summary>
    /// The generator's own noise. Everything comes from an integer hash and plain double arithmetic, so the editor, a built game
    /// and every player's machine get the same values. Unity's and .NET's noise and random classes do not promise that.
    /// </summary>
    public static class GenNoise
    {
        public static uint Hash(int seed, int x, int z)
        {
            unchecked
            {
                uint h = (uint)seed * 0x9E3779B1u ^ 0x2545F491u;
                h = Mix(h ^ (uint)x * 0x85EBCA77u);
                return Mix(h ^ (uint)z * 0xC2B2AE3Du);
            }
        }

        static uint Mix(uint h)
        {
            unchecked
            {
                h ^= h >> 15; h *= 0x2C1B3C6Du;
                h ^= h >> 12; h *= 0x297A2D39u;
                return h ^ h >> 15;
            }
        }

        /// <summary>A seed for one feature, so that adding or changing a feature leaves the others where they were.</summary>
        public static int Stream(int seed, int index) => unchecked((int)Hash(seed, index, 0x5EED));

        /// <summary>0 up to, but not including, 1.</summary>
        public static double Unit(int seed, int x, int z) => Hash(seed, x, z) / 4294967296.0;

        const double D = 0.70710678118654757;
        static readonly double[] dirX = { 1, D, 0, -D, -1, -D, 0, D }, dirZ = { 0, D, 1, D, 0, -D, -1, -D };

        static double Corner(int seed, int x, int z, double dx, double dz)
        {
            uint h = Hash(seed, x, z) >> 29;
            return dirX[h] * dx + dirZ[h] * dz;
        }

        /// <summary>Smooth noise of about -1..1 with features one unit across.</summary>
        public static double Gradient(int seed, double x, double z)
        {
            double fx = Math.Floor(x), fz = Math.Floor(z); int ix = (int)fx, iz = (int)fz;
            x -= fx; z -= fz;
            double u = x * x * x * (x * (x * 6 - 15) + 10), v = z * z * z * (z * (z * 6 - 15) + 10);
            double a = Corner(seed, ix, iz, x, z), b = Corner(seed, ix + 1, iz, x - 1, z);
            double c = Corner(seed, ix, iz + 1, x, z - 1), d = Corner(seed, ix + 1, iz + 1, x - 1, z - 1);
            double low = a + (b - a) * u, high = c + (d - c) * u;
            return (low + (high - low) * v) * 1.4142135623730951;
        }

        /// <summary>Layered noise, -1..1. Each octave is turned as well as scaled, which hides the grid.</summary>
        public static double Fbm(int seed, double x, double z, int octaves)
        {
            double sum = 0, weight = 1, total = 0;
            for (int i = 0; i < octaves; i++)
            {
                sum += Gradient(seed + i * 1013, x, z) * weight; total += weight; weight *= .5;
                double t = (x * .8 - z * .6) * 2; z = (x * .6 + z * .8) * 2; x = t;
            }
            return sum / total;
        }

        /// <summary>Layered noise, 0..1, with sharp crests at 1.</summary>
        public static double Ridged(int seed, double x, double z, int octaves)
        {
            double sum = 0, weight = 1, total = 0;
            for (int i = 0; i < octaves; i++)
            {
                double r = 1 - Math.Abs(Gradient(seed + i * 1013, x, z));
                sum += r * r * weight; total += weight; weight *= .5;
                double t = (x * .8 - z * .6) * 2; z = (x * .6 + z * .8) * 2; x = t;
            }
            return sum / total;
        }

        // ------------------------------------------------------------------ solid noise
        public static uint Hash(int seed, int x, int y, int z) { unchecked { return Mix(Hash(seed, x, y) ^ (uint)z * 0x27D4EB2Fu); } }

        /// <summary>One of the twelve directions to the edges of a cube, four of them twice.</summary>
        static double Corner(int seed, int x, int y, int z, double dx, double dy, double dz)
        {
            uint h = Hash(seed, x, y, z) >> 28; double u = h < 8 ? dx : dy, v = h < 4 ? dy : h == 12 || h == 14 ? dx : dz;
            return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
        }

        /// <summary>Smooth solid noise of about -1..1 with features one unit across.</summary>
        public static double Gradient(int seed, double x, double y, double z)
        {
            double fx = Math.Floor(x), fy = Math.Floor(y), fz = Math.Floor(z); int ix = (int)fx, iy = (int)fy, iz = (int)fz; x -= fx; y -= fy; z -= fz;
            double u = x * x * x * (x * (x * 6 - 15) + 10), v = y * y * y * (y * (y * 6 - 15) + 10), w = z * z * z * (z * (z * 6 - 15) + 10), low = 0, high = 0;
            for (int k = 0; k < 2; k++)
            {
                double a = Corner(seed, ix, iy, iz + k, x, y, z - k), b = Corner(seed, ix + 1, iy, iz + k, x - 1, y, z - k);
                double c = Corner(seed, ix, iy + 1, iz + k, x, y - 1, z - k), d = Corner(seed, ix + 1, iy + 1, iz + k, x - 1, y - 1, z - k);
                a += (b - a) * u; c += (d - c) * u; a += (c - a) * v; if (k == 0) low = a; else high = a;
            }
            return low + (high - low) * w;
        }

        /// <summary>Layered solid noise, -1..1. Each octave is turned as well as scaled; <paramref name="gain"/> is how much finer layers count.</summary>
        public static double Fbm(int seed, double x, double y, double z, int octaves, double gain = .5)
        {
            double sum = 0, weight = 1, total = 0;
            for (int i = 0; i < octaves; i++)
            {
                sum += Gradient(seed + i * 1013, x, y, z) * weight; total += weight; weight *= gain; Twice(ref x, ref y, ref z);
            }
            double v = sum / total * 1.25; return v > 1 ? 1 : v < -1 ? -1 : v;
        }

        /// <summary>Layered solid noise, 0..1, with sharp crests at 1.</summary>
        public static double Ridged(int seed, double x, double y, double z, int octaves)
        {
            double sum = 0, weight = 1, total = 0;
            for (int i = 0; i < octaves; i++)
            {
                double r = 1 - Math.Min(1, Math.Abs(Gradient(seed + i * 1013, x, y, z)));
                sum += r * r * weight; total += weight; weight *= .5; Twice(ref x, ref y, ref z);
            }
            return sum / total;
        }

        /// <summary>Twice the size, turned about two axes.</summary>
        static void Twice(ref double x, ref double y, ref double z)
        {
            double a = (x * .8 - y * .6) * 2, b = (x * .6 + y * .8) * 2; x = a; y = b * .8 - z * 1.2; z = b * .6 + z * 1.6;
        }
    }
}
