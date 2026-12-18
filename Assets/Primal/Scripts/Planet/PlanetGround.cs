using System;
using Primal.WorldGen;

namespace Primal.Planet
{
    /// <summary>
    /// The walkable ground of a planet: the plan's 16 m cells smoothed, roughened by fine solid noise, and cut by river channels.
    /// A height depends on the canonical place alone, so tiles may be built in any order, on any thread and on any machine, and
    /// tiles on either side of a fold share their edges bit for bit.
    /// </summary>
    public sealed class PlanetGround
    {
        /// <summary>Height samples along a tile, one per metre, both edges included.</summary>
        public const int Samples = PlanetSurface.Tile + 1;
        /// <summary>Water samples along a tile, one per 4 m, and colours along it.</summary>
        public const int WaterSamples = PlanetSurface.Tile / 4 + 1, Colours = PlanetSurface.Tile / 4;
        /// <summary>Metres above the sea of the lowest height a tile can hold, and the range above it.</summary>
        public const double Lowest = -128, Range = 640;
        const int Rough = 80, Rougher = 81, Edge = 82, Bank = 12;

        public readonly WorldPlan Plan;
        public int TilesAround => Plan.Surface.Period / PlanetSurface.Tile;
        readonly PlanetSurface surface; readonly int rough, rougher, edge; readonly double globe;
        /// <summary>1 where the plan is followed exactly: coasts, lakes and their shores. 2 where a river may reach.</summary>
        readonly byte[] near;
        /// <summary>Which neighbour water leaves for, 0..8 as (dz + 1) * 3 + dx + 1.</summary>
        readonly byte[] way;

        public PlanetGround(WorldPlan plan)
        {
            Plan = plan; surface = plan.Surface; globe = surface.Radius; rough = GenNoise.Stream(plan.Seed, Rough); rougher = GenNoise.Stream(plan.Seed, Rougher); edge = GenNoise.Stream(plan.Seed, Edge);
            near = new byte[plan.Cells]; way = new byte[plan.Cells];
            for (int i = 0; i < plan.Cells; i++)
            {
                bool sea = plan.IsSea(i), river = plan.river[i] != 0;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int j = plan.Step(i, dx, dz); if (plan.IsSea(j) != sea || plan.IsLake(j)) near[i] |= 1;
                        if (river && j == plan.down[i] && j != i) way[i] = (byte)((dz + 1) * 3 + dx + 1);
                    }
                if (river) for (int dz = -3; dz <= 3; dz++) for (int dx = -3; dx <= 3; dx++) near[plan.Step(i, dx, dz)] |= 2;
            }
        }

        // ------------------------------------------------------------------ one place
        /// <summary>Metres above the sea at a place, on any copy of the ground. <paramref name="water"/> is the surface of a river or lake here or close by, else NaN.</summary>
        public double Height(double x, double z, out double water)
        {
            var f = surface.Fold(x, z); x = f.x; z = f.z; water = double.NaN;
            double gx = x / WorldPlan.Cell - .5, gz = z / WorldPlan.Cell - .5, fx = Math.Floor(gx), fz = Math.Floor(gz); int ix = (int)fx, iz = (int)fz; double u = gx - fx, v = gz - fz;
            double smooth = 0, exact = 0, calm = 0;
            for (int j = -1; j <= 2; j++)
            {
                double wz = Spline(j - v);
                for (int i = -1; i <= 2; i++)
                {
                    int k = Plan.At(ix + i, iz + j); double h = Plan.height[k]; smooth += h * wz * Spline(i - u);
                    if ((i & ~1) == 0 && (j & ~1) == 0) { double w = (i == 0 ? 1 - u : u) * (j == 0 ? 1 - v : v); exact += h * w; if ((near[k] & 1) != 0) calm += w; }
                }
            }
            double height = (smooth + (exact - smooth) * calm) / WorldPlan.Steps;
            if (calm < .999 && height > 0)
            {
                var d = surface.Direction(x, z); double px = d.x * globe, py = d.y * globe, pz = d.z * globe, high = Math.Min(1, height / 120);
                height += (1 - calm) * ((.5 + 3.5 * high) * GenNoise.Fbm(rough, px / 46, py / 46, pz / 46, 2) + (.12 + .5 * high) * GenNoise.Gradient(rougher, px / 9, py / 9, pz / 9));
            }
            int cx = (int)Math.Floor(x / WorldPlan.Cell), cz = (int)Math.Floor(z / WorldPlan.Cell), here = Plan.At(cx, cz);
            if ((near[here] & 1) != 0)
                for (int j = -1; j <= 1; j++)
                    for (int i = -1; i <= 1; i++) { int k = Plan.At(cx + i, cz + j); if (Plan.IsLake(k)) water = Plan.water[k] / (double)WorldPlan.Steps; }
            if ((near[here] & 2) != 0) height = Channel(x, z, cx, cz, height, ref water);
            return height;
        }

        /// <summary>The cubic B-spline.</summary>
        static double Spline(double t) { t = Math.Abs(t); return t < 1 ? (4 - 6 * t * t + 3 * t * t * t) / 6 : t < 2 ? (2 - t) * (2 - t) * (2 - t) / 6 : 0; }

        /// <summary>Cuts the bed of the closest river reach and lays its banks just above the water.</summary>
        double Channel(double x, double z, int cx, int cz, double height, ref double water)
        {
            double best = 1e6, level = 0, wide = 0, off = 0, gorge = 1e6;
            for (int j = -3; j <= 3; j++)
                for (int i = -3; i <= 3; i++)
                {
                    int k = At(cx + i, cz + j, out bool turned); if (Plan.river[k] == 0) continue;
                    int dx = way[k] % 3 - 1, dz = way[k] / 3 - 1; if (turned) { dx = -dx; dz = -dz; }
                    double ax = (cx + i + .5) * WorldPlan.Cell, az = (cz + j + .5) * WorldPlan.Cell, ex = dx * WorldPlan.Cell, ez = dz * WorldPlan.Cell;
                    double t = Math.Max(0, Math.Min(1, ((x - ax) * ex + (z - az) * ez) / (ex * ex + ez * ez))), ox = x - ax - t * ex, oz = z - az - t * ez, d = Math.Sqrt(ox * ox + oz * oz);
                    int down = Plan.down[k]; double w = Plan.river[k] + t * (Plan.river[down] == 0 ? 0 : Plan.river[down] - Plan.river[k]); 
                    double from = Plan.water[k], to = Plan.IsSea(down) ? Math.Min(from, WorldPlan.Steps * .1) : Plan.water[down], surfaceHere = (from + (to - from) * t) / WorldPlan.Steps;
                    // Gorges have sloping sides, which steepen to nothing before the last cell that looks for a river.
                    double side = Math.Max(0, d - w / 2), far = side / 22; gorge = Math.Min(gorge, surfaceHere + .4 + 1.6 * side + 24 * far * far * far * far);
                    if (d - w / 2 >= best) continue;
                    best = d - w / 2; off = d; wide = w; level = surfaceHere;
                }
            height = Math.Min(height, gorge);
            if (best >= Bank) return height;
            bool under = height < 0 || height < water; // the bed of the sea or of a lake: cut into it, but never raise it
            if (best < 0)
            {
                double r = off / (wide / 2), bed = level - .05 - (.5 + wide / 20) * (1 - r * r); if (under) return Math.Min(height, bed);
                water = level; return bed;
            }
            if (under) return height;
            if (best < 4) water = level;
            double rise = level + .1 * Math.Min(1, best), k2 = Math.Max(0, best - 5) / (Bank - 5); k2 = k2 * k2 * (3 - 2 * k2);
            return height > rise ? rise + (height - rise) * (best / Bank * (2 - best / Bank)) : rise + (height - rise) * k2;
        }

        int At(int x, int z, out bool turned)
        {
            int n = Plan.N; z %= n; if (z < 0) z += n; turned = z >= Plan.Rows; if (turned) { z = n - 1 - z; x = -1 - x; }
            x %= n; if (x < 0) x += n; return z * n + x;
        }

        /// <summary>The biome underfoot, with wandering borders: an index into <see cref="Biomes.All"/>. Beds and sea floors are riverbed and sand.</summary>
        public byte Paint(double x, double z, double height, double water)
        {
            if (!double.IsNaN(water) && height < water) return Biomes.Riverbed;
            var d = surface.Direction(x, z); double s = globe / 30, wander = 14;
            int k = Plan.Index(x + wander * GenNoise.Gradient(edge, d.x * s, d.y * s, d.z * s), z + wander * GenNoise.Gradient(edge + 1, d.x * s, d.y * s, d.z * s));
            byte r = Plan.region[k]; return r == WorldPlan.SeaRegion || height < 0 ? (byte)Biomes.Sand : r;
        }

        // ------------------------------------------------------------------ tiles
        /// <summary>The canonical tile at a tile position on any copy of the ground, and whether it lies there half-turned.</summary>
        public (int x, int z, bool turned) Key(int x, int z)
        {
            int n = TilesAround; z %= n; if (z < 0) z += n; bool turned = z >= n / 2; if (turned) { z = n - 1 - z; x = -1 - x; }
            x %= n; return (x < 0 ? x + n : x, z, turned);
        }

        /// <summary>Builds a canonical tile. Safe on any thread.</summary>
        public Tile Build(int tx, int tz)
        {
            var t = new Tile(); double x0 = tx * (double)PlanetSurface.Tile, z0 = tz * (double)PlanetSurface.Tile;
            for (int j = 0; j < Samples; j++)
                for (int i = 0; i < Samples; i++)
                {
                    double h = Height(x0 + i, z0 + j, out double water); t.Heights[j * Samples + i] = (float)h;
                    if (i % 4 == 0 && j % 4 == 0) { t.Water[j / 4 * WaterSamples + i / 4] = (float)water; t.Wet |= h < water; }
                    if (i % 4 == 2 && j % 4 == 2) t.Paint[j / 4 * Colours + i / 4] = Paint(x0 + i, z0 + j, h, water);
                }
            return t;
        }

        /// <summary>One 128 m square of ground in canonical orientation, rows from south to north.</summary>
        public sealed class Tile
        {
            /// <summary>Metres above the sea.</summary>
            public readonly float[] Heights = new float[Samples * Samples];
            /// <summary>Surface of fresh water in metres above the sea, or NaN.</summary>
            public readonly float[] Water = new float[WaterSamples * WaterSamples];
            public readonly byte[] Paint = new byte[Colours * Colours];
            /// <summary>Whether any fresh water shows.</summary>
            public bool Wet;

            /// <summary>Heights as Unity wants them, 0..1 over <see cref="Range"/>, turned half round for a turned copy.</summary>
            public float[,] Placed(bool turned)
            {
                var h = new float[Samples, Samples]; int last = Samples * Samples - 1;
                for (int j = 0, k = 0; j < Samples; j++) for (int i = 0; i < Samples; i++, k++) h[j, i] = (float)((Heights[turned ? last - k : k] - Lowest) / Range);
                return h;
            }
        }
    }
}
