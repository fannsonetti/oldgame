using System;

namespace Primal.WorldGen
{
    /// <summary>
    /// A whole generated world at one cell per 16 m: the menu preview draws it and the playable terrain is refined from it.
    /// Cells run west to east, then south to north (index z * N + x), centred on the world origin. Results are whole numbers so
    /// that two machines can compare <see cref="Checksum"/>.
    /// </summary>
    public sealed class WorldPlan
    {
        /// <summary>Metres per cell.</summary>
        public const int Cell = 16;
        /// <summary>Steps of <see cref="height"/> in one metre.</summary>
        public const int Steps = 32;
        /// <summary>World height of the sea, the same as on the preset map.</summary>
        public const double SeaLevel = -36;

        public readonly int N, Side, Seed;
        public readonly WorldSettings Settings;

        /// <summary>Ground height above the sea in 1/32 m. Land is never negative, sea always is.</summary>
        public readonly short[] height;
        /// <summary>Distance to the nearest coast in <see cref="GridTools.Distance"/> units, on land and at sea alike.</summary>
        internal int[] shore;
        /// <summary>Rainfall, 0..255.</summary>
        public byte[] rain;
        /// <summary>The cell that water leaves this one for; -1 in the sea.</summary>
        public int[] down;
        /// <summary>Rain gathered from everything upstream, this cell included.</summary>
        public int[] flow;
        /// <summary>Surface of a river or lake, in the units of <see cref="height"/>; short.MinValue where there is no fresh water.</summary>
        public short[] water;
        /// <summary>River width in metres; 0 where there is no river.</summary>
        public byte[] river;

        internal WorldPlan(int seed, WorldSettings settings)
        {
            Seed = seed; Settings = settings; Side = settings.Side; N = Side / Cell;
            height = new short[N * N];
        }

        public double Metres(int i) => height[i] / (double)Steps;
        public bool IsSea(int i) => height[i] < 0;
        public bool IsLake(int i) => water[i] != short.MinValue && river[i] == 0;
        public double ShoreMetres(int i) => shore[i] * GridTools.Unit * Cell;

        internal static short Quantise(double metres)
        {
            double v = Math.Floor(metres * Steps + .5);
            return (short)(v < -32000 ? -32000 : v > 32000 ? 32000 : v);
        }

        public int Index(double x, double z) => Along(z) * N + Along(x);
        int Along(double v) { double c = Math.Floor((v + Side * .5) / Cell); return c < 0 ? 0 : c >= N ? N - 1 : (int)c; }
        public (double x, double z) Centre(int i) => ((i % N + .5) * Cell - Side * .5, (i / N + .5) * Cell - Side * .5);

        /// <summary>Ground slope in degrees, from the neighbouring cells.</summary>
        public double Slope(int i)
        {
            int x = i % N, z = i / N, w = x > 0 ? 1 : 0, e = x < N - 1 ? 1 : 0, s = z > 0 ? N : 0, n = z < N - 1 ? N : 0;
            double dx = (Metres(i + e) - Metres(i - w)) / ((e + w) * Cell), dz = (Metres(i + n) - Metres(i - s)) / ((n + s) / N * Cell);
            return Degrees(Math.Sqrt(dx * dx + dz * dz));
        }

        /// <summary>Rise over run to degrees, within a quarter of a degree, without a library arctangent.</summary>
        internal static double Degrees(double rise) => rise <= 1 ? rise * (45 + 15.64 * (1 - rise)) : 90 - Degrees(1 / rise);

        /// <summary>Share of the world under the sea, 0..1.</summary>
        public double SeaShare { get { int c = 0; foreach (short h in height) if (h < 0) c++; return c / (double)height.Length; } }

        ulong checksum; bool summed;
        /// <summary>The same on every machine that made the same world.</summary>
        public ulong Checksum
        {
            get
            {
                if (summed) return checksum;
                ulong h = 14695981039346656037;
                for (int i = 0; i < height.Length; i++) { Add(ref h, height[i]); Add(ref h, rain[i]); Add(ref h, down[i]); Add(ref h, flow[i]); Add(ref h, water[i]); Add(ref h, river[i]); }
                checksum = h; summed = true; return h;
            }
        }

        static void Add(ref ulong h, int v)
        {
            unchecked { for (int b = 0; b < 4; b++) { h ^= (byte)(v >> b * 8); h *= 1099511628211; } }
        }
    }
}
