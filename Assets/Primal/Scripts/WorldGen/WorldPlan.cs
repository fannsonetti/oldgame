using System;
using System.Threading;

namespace Primal.WorldGen
{
    /// <summary>
    /// A whole generated planet at one cell per 16 m: the globe, the map and the playable ground all come from it. Cells cover the
    /// canonical half of <see cref="Surface"/>, west to east, then south to north (index z * N + x); <see cref="Step"/> finds
    /// neighbours across its folds. Results are whole numbers so that two machines can compare <see cref="Checksum"/>.
    /// </summary>
    public sealed class WorldPlan
    {
        /// <summary>Metres per cell.</summary>
        public const int Cell = 16;
        /// <summary>Steps of <see cref="height"/> in one metre.</summary>
        public const int Steps = 32;
        /// <summary>World height of the sea, the same as on the preset map.</summary>
        public const double SeaLevel = -36;
        /// <summary><see cref="region"/> of the sea, as in WorldRegions.</summary>
        public const byte SeaRegion = 255;
        /// <summary><see cref="water"/> where there is no fresh water.</summary>
        public const short Dry = short.MinValue;

        public readonly PlanetSurface Surface;
        /// <summary>Cells around the planet, cells from fold to fold, and all of them.</summary>
        public readonly int N, Rows, Cells;
        public readonly int Seed;
        public readonly WorldSettings Settings;

        /// <summary>Each cell's place on the unit sphere.</summary>
        internal readonly double[] dirX, dirY, dirZ;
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
        /// <summary>Surface of a river or lake, in the units of <see cref="height"/>; <see cref="Dry"/> where there is no fresh water.</summary>
        public short[] water;
        /// <summary>River width in metres; 0 where there is no river.</summary>
        public byte[] river;
        /// <summary>Climate, 0..255.</summary>
        public byte[] temperature, moisture;
        /// <summary>Index into <see cref="Biomes.All"/>, or <see cref="SeaRegion"/>.</summary>
        public byte[] region;
        /// <summary>The cell where players arrive.</summary>
        public int start;

        internal WorldPlan(int seed, WorldSettings settings, CancellationToken cancel)
        {
            Seed = seed; Settings = settings; Surface = new PlanetSurface(settings.sizeKm2);
            N = Surface.Period / Cell; Rows = N / 2; Cells = N * Rows; height = new short[Cells];
            dirX = new double[Cells]; dirY = new double[Cells]; dirZ = new double[Cells];
            GridTools.Rows(Rows, cancel, z =>
            {
                for (int i = z * N; i < (z + 1) * N; i++) { var (x, zz) = Centre(i); (dirX[i], dirY[i], dirZ[i]) = Surface.Direction(x, zz); }
            });
        }

        public double Metres(int i) => height[i] / (double)Steps;
        public bool IsSea(int i) => height[i] < 0;
        public bool IsLake(int i) => water[i] != Dry && river[i] == 0;
        public double ShoreMetres(int i) => shore[i] * GridTools.Unit * Cell;
        /// <summary>-1 at the south pole, 0 at the equator, 1 at the north pole.</summary>
        public double Latitude(int i) => dirZ[i];

        internal static short Quantise(double metres)
        {
            double v = Math.Floor(metres * Steps + .5);
            return (short)(v < -32000 ? -32000 : v > 32000 ? 32000 : v);
        }

        /// <summary>The cell at a position, which may lie on any copy of the ground.</summary>
        public int Index(double x, double z)
        {
            var f = Surface.Fold(x, z); int cx = (int)Math.Floor(f.x / Cell), cz = (int)Math.Floor(f.z / Cell);
            return Math.Min(cz, Rows - 1) * N + Math.Min(cx, N - 1);
        }
        public (double x, double z) Centre(int i) => ((i % N + .5) * Cell, (i / N + .5) * Cell);

        /// <summary>The cell a few steps east and north of another, across folds if need be.</summary>
        public int Step(int i, int dx, int dz) => At(i % N + dx, i / N + dz);

        /// <summary>The canonical cell at plane column x and row z, which may lie on any copy of the ground.</summary>
        public int At(int x, int z)
        {
            if (x >= 0 && z >= 0 && x < N && z < Rows) return z * N + x;
            z = Mod(z, N); if (z >= Rows) { z = N - 1 - z; x = -1 - x; }
            return z * N + Mod(x, N);
        }
        static int Mod(int v, int n) { v %= n; return v < 0 ? v + n : v; }

        /// <summary>Ground slope in degrees, from the neighbouring cells.</summary>
        public double Slope(int i)
        {
            double dx = (Metres(Step(i, 1, 0)) - Metres(Step(i, -1, 0))) / (2 * Cell), dz = (Metres(Step(i, 0, 1)) - Metres(Step(i, 0, -1))) / (2 * Cell);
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
                for (int i = 0; i < Cells; i++)
                {
                    Add(ref h, height[i]); Add(ref h, rain[i]); Add(ref h, down[i]); Add(ref h, flow[i]); Add(ref h, water[i]); Add(ref h, river[i]);
                    Add(ref h, temperature[i] << 16 | moisture[i] << 8 | region[i]);
                }
                Add(ref h, start); checksum = h; summed = true; return h;
            }
        }

        static void Add(ref ulong h, int v)
        {
            unchecked { for (int b = 0; b < 4; b++) { h ^= (byte)(v >> b * 8); h *= 1099511628211; } }
        }
    }
}
