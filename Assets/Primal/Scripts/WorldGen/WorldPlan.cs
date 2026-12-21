using System;
using System.Threading;

namespace Primal.WorldGen
{
    /// <summary>
    /// A whole generated world at one cell per 16 m: the preview, the map and the playable ground all come from it. Cells run west
    /// to east, then south to north (index z * N + x). A square world is a plain grid whose edges are sea. A planet's cells cover
    /// the canonical half of <see cref="Surface"/>, and <see cref="Step"/> finds neighbours across its folds. Results are whole numbers so that two machines can compare <see cref="Checksum"/>.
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

        /// <summary>The planet's ground; null for a square world.</summary>
        public readonly PlanetSurface Surface;
        /// <summary>True for a square world.</summary>
        public bool Flat => Surface == null;
        /// <summary>Metres that one unit of <see cref="dirX"/> stands for: the radius of a globe with the world's area.</summary>
        internal readonly double Globe;
        /// <summary>Columns, rows, and all cells.</summary>
        public readonly int N, Rows, Cells;
        public readonly int Seed;
        public readonly WorldSettings Settings;

        /// <summary>Each cell's place on the unit sphere; on a square world, its place on a level sheet cut through the same noise.</summary>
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
        /// <summary><see cref="marine"/> on land.</summary>
        public const byte NoMarine = 255;
        /// <summary>Sea ice, 0 (open water) to 255, and the sea's index into <see cref="MarineRules.All"/>. Null except on Procedural planets.</summary>
        public byte[] ice, marine;
        /// <summary>Overworld planets only, null on all others. Values of <see cref="Rock"/>, <see cref="Landform"/>, <see cref="Surface"/> cover and <see cref="Coast"/>;
        /// drainage wetness (0 dry ridge to 255 waterlogged) and tree canopy (0 open to 255 closed). See docs/superpowers/specs/2026-12-21-overworld-contracts.md.</summary>
        public byte[] rock, landform, cover, coast, wetness, canopy;
        /// <summary>Overworld planets, while they are made: height on the continents' elevation field above the waterline, negative at sea.</summary>
        internal double[] lift;
        /// <summary>The cell where players arrive.</summary>
        public int start;

        internal WorldPlan(int seed, WorldSettings settings, CancellationToken cancel)
        {
            Seed = seed; Settings = settings;
            if (settings.Round) { Surface = new PlanetSurface(settings.sizeKm2); N = Surface.Period / Cell; Rows = N / 2; Globe = Surface.Radius; }
            else { N = Rows = settings.Side / Cell; Globe = settings.Side * .28209479177387814; }
            Cells = N * Rows; height = new short[Cells];
            dirX = new double[Cells]; dirY = new double[Cells]; dirZ = new double[Cells];
            GridTools.Rows(Rows, cancel, z =>
            {
                for (int i = z * N; i < (z + 1) * N; i++) { var (x, zz) = Centre(i); (dirX[i], dirY[i], dirZ[i]) = Flat ? (x / Globe, zz / Globe, .4142) : Surface.Direction(x, zz); }
            });
        }

        public double Metres(int i) => height[i] / (double)Steps;
        public bool IsSea(int i) => height[i] < 0;
        public bool IsLake(int i) => water[i] != Dry && river[i] == 0;
        public double ShoreMetres(int i) => shore[i] * GridTools.Unit * Cell;
        /// <summary>-1 at the south pole or edge, 0 in the middle, 1 at the north pole or edge.</summary>
        public double Latitude(int i) => Flat ? (i / N + .5) / Rows * 2 - 1 : dirZ[i];
        /// <summary>Metres over the ground between two places.</summary>
        public double Distance(double ax, double az, double bx, double bz) => Flat ? Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz)) : Surface.Distance(ax, az, bx, bz);
        /// <summary>Metres from a place to the nearest edge of a square world.</summary>
        internal double Edge(double x, double z) => Math.Min(Math.Min(x, N * (double)Cell - x), Math.Min(z, Rows * (double)Cell - z));

        internal static short Quantise(double metres)
        {
            double v = Math.Floor(metres * Steps + .5);
            return (short)(v < -32000 ? -32000 : v > 32000 ? 32000 : v);
        }

        /// <summary>The cell at a position. On a planet it may lie on any copy of the ground; beyond a square world it is the nearest cell.</summary>
        public int Index(double x, double z)
        {
            if (Flat) return At((int)Math.Floor(x / Cell), (int)Math.Floor(z / Cell));
            var f = Surface.Fold(x, z); int cx = (int)Math.Floor(f.x / Cell), cz = (int)Math.Floor(f.z / Cell);
            return Math.Min(cz, Rows - 1) * N + Math.Min(cx, N - 1);
        }
        public (double x, double z) Centre(int i) => ((i % N + .5) * Cell, (i / N + .5) * Cell);

        /// <summary>The cell a few steps east and north of another, across folds if need be; the edge cell where a square world ends.</summary>
        public int Step(int i, int dx, int dz) => At(i % N + dx, i / N + dz);

        /// <summary>The canonical cell at plane column x and row z, which may lie on any copy of the ground.</summary>
        public int At(int x, int z)
        {
            if (x >= 0 && z >= 0 && x < N && z < Rows) return z * N + x;
            if (Flat) return Math.Min(Math.Max(z, 0), Rows - 1) * N + Math.Min(Math.Max(x, 0), N - 1);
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
                if (marine != null) for (int i = 0; i < Cells; i++) Add(ref h, ice[i] << 8 | marine[i]);
                if (rock != null) for (int i = 0; i < Cells; i++) { Add(ref h, rock[i] << 24 | landform[i] << 16 | cover[i] << 8 | coast[i]); Add(ref h, wetness[i] << 8 | canopy[i]); }
                Add(ref h, start); checksum = h; summed = true; return h;
            }
        }

        static void Add(ref ulong h, int v)
        {
            unchecked { for (int b = 0; b < 4; b++) { h ^= (byte)(v >> b * 8); h *= 1099511628211; } }
        }
    }
}
