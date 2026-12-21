using System;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// The walkable ground of a planet: the plan's 16 m cells smoothed, roughened by fine solid noise, and cut by river channels.
    /// A height depends on the canonical place alone, so tiles may be built in any order, on any thread and on any machine, and
    /// tiles on either side of a fold share their edges bit for bit. What players dig and heap up is laid over that (<see cref="PlanetEdits"/>).
    /// </summary>
    public sealed partial class PlanetGround
    {
        /// <summary>Height samples along a tile, one per metre, both edges included.</summary>
        public const int Samples = PlanetSurface.Tile + 1;
        /// <summary>Water samples along a tile, one per 4 m, and colours along it.</summary>
        public const int WaterSamples = PlanetSurface.Tile / 4 + 1, Colours = PlanetSurface.Tile / 4;
        /// <summary>Temperature (0..255) below which rivers and lakes are frozen over.</summary>
        const double Freezing = 52;
        /// <summary>Metres above the sea of the lowest height a tile can hold, and the range above it.</summary>
        public const double Lowest = -128, Range = 640;
        /// <summary>Metres above the mean sea up to which sea ice is laid, so that it reaches the shore when the tide lifts it.</summary>
        const double Washed = 1.5;
        const int Rough = 80, Rougher = 81, Edge = 82, Floes = 83, Bank = 12;

        public readonly WorldPlan Plan;
        public readonly PlanetHabitats Habitats;
        /// <summary>How far players have moved the ground. Every height here includes it, except <see cref="Generated"/>.</summary>
        public readonly PlanetEdits Edits;
        public int TilesAround => Plan.Surface.Period / PlanetSurface.Tile;
        readonly PlanetSurface surface; readonly int rough, rougher, edge, floes; readonly double globe;
        /// <summary>1 where the plan is followed exactly: coasts, lakes and their shores. 2 where a river may reach.</summary>
        readonly byte[] near;
        /// <summary>Which neighbour water leaves for, 0..8 as (dz + 1) * 3 + dx + 1.</summary>
        readonly byte[] way;

        public PlanetGround(WorldPlan plan)
        {
            Plan = plan; surface = plan.Surface; globe = surface.Radius; rough = GenNoise.Stream(plan.Seed, Rough); rougher = GenNoise.Stream(plan.Seed, Rougher); edge = GenNoise.Stream(plan.Seed, Edge); floes = GenNoise.Stream(plan.Seed, Floes);
            if (plan.Settings.Habitats) Habitats = new PlanetHabitats(plan);
            Edits = new PlanetEdits(surface);
            near = new byte[plan.Cells]; way = new byte[plan.Cells];
            for (int i = 0; i < plan.Cells; i++)
            {
                bool sea = plan.IsSea(i), river = plan.river[i] != 0;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int j = plan.Step(i, dx, dz); if (plan.IsSea(j) ? !sea : sea || plan.IsLake(j)) near[i] |= 1;
                        if (river && j == plan.down[i] && j != i) way[i] = (byte)((dz + 1) * 3 + dx + 1);
                    }
                if (river) for (int dz = -3; dz <= 3; dz++) for (int dx = -3; dx <= 3; dx++) near[plan.Step(i, dx, dz)] |= 2;
            }
            if (plan.Settings.Overworld) { Trace(); Cliffs(); }
        }

        // ------------------------------------------------------------------ one place
        /// <summary>Metres above the sea at a place, on any copy of the ground. <paramref name="water"/> is the surface of a river or lake here or close by, else NaN.</summary>
        public double Height(double x, double z, out double water) => Height(x, z, out water, out _);

        /// <summary>How river water runs at a place: its direction on the canonical ground, and its speed, 0 (still) to 1 (rapids).</summary>
        public struct Stream { public float x, z, speed; }

        /// <summary>As above, and how the water there runs.</summary>
        public double Height(double x, double z, out double water, out Stream stream)
        {
            double height = Generated(x, z, out water, out stream); if (!Edits.Any) return height;
            var f = surface.Fold(x, z); return height + Edits.At(f.x, f.z);
        }

        /// <summary>The ground as the world's seed made it, before anyone dug in it.</summary>
        public double Generated(double x, double z, out double water, out Stream stream)
        {
            if (banks != null) return Overworld(x, z, out water, out stream);
            var f = surface.Fold(x, z); x = f.x; z = f.z; water = double.NaN; stream = default;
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
                height += (1 - calm) * Detail(x, z, height, px, py, pz, high);
            }
            int cx = (int)Math.Floor(x / WorldPlan.Cell), cz = (int)Math.Floor(z / WorldPlan.Cell), here = Plan.At(cx, cz);
            if ((near[here] & 1) != 0)
                for (int j = -1; j <= 1; j++)
                    for (int i = -1; i <= 1; i++) { int k = Plan.At(cx + i, cz + j); if (Plan.IsLake(k)) water = Plan.water[k] / (double)WorldPlan.Steps; }
            if ((near[here] & 2) != 0) height = Channel(x, z, cx, cz, height, ref water, ref stream);
            return height;
        }

        /// <summary>The cubic B-spline.</summary>
        static double Spline(double t) { t = Math.Abs(t); return t < 1 ? (4 - 6 * t * t + 3 * t * t * t) / 6 : t < 2 ? (2 - t) * (2 - t) * (2 - t) / 6 : 0; }

        /// <summary>Cuts the bed of the closest river reach and lays its banks just above the water.</summary>
        double Channel(double x, double z, int cx, int cz, double height, ref double water, ref Stream stream)
        {
            double best = 1e6, level = 0, wide = 0, off = 0, gorge = 1e6; var run = default(Stream);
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
                    double length = Math.Max(1, Math.Sqrt(ex * ex + ez * ez)), fall = (from - to) / WorldPlan.Steps / length;
                    run = new Stream { x = (float)(ex / length), z = (float)(ez / length), speed = (float)Math.Min(.9, .15 + 12 * Math.Max(0, fall)) };
                }
            height = Math.Min(height, gorge);
            if (best >= Bank) return height;
            bool under = height < 0 || height < water; // the bed of the sea or of a lake: cut into it, but never raise it
            if (best < 0)
            {
                double r = off / (wide / 2), bed = level - .05 - (.5 + wide / 20) * (1 - r * r); if (under) return Math.Min(height, bed);
                water = level; stream = run; return bed;
            }
            if (under) return height;
            if (best < 4) { water = level; stream = run; }
            double rise = level + .1 * Math.Min(1, best), k2 = Math.Max(0, best - 5) / (Bank - 5); k2 = k2 * k2 * (3 - 2 * k2);
            return height > rise ? rise + (height - rise) * (best / Bank * (2 - best / Bank)) : rise + (height - rise) * k2;
        }

        int At(int x, int z, out bool turned)
        {
            int n = Plan.N; z %= n; if (z < 0) z += n; turned = z >= Plan.Rows; if (turned) { z = n - 1 - z; x = -1 - x; }
            x %= n; if (x < 0) x += n; return z * n + x;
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
            var t = new Tile(); double x0 = tx * (double)PlanetSurface.Tile, z0 = tz * (double)PlanetSurface.Tile; const int last = Samples - 1;
            Fill(t, x0, z0, 0, 0, last, last);
            for (int j = 0; j < WaterSamples; j++) for (int i = 0; i < WaterSamples; i++) Cover(t, x0, z0, i, j);
            if (t.Level != null) Margin(t, x0, z0, 0, 0, last, last);
            return t;
        }

        /// <summary>Metres round moved ground within which a tile's water, soil and slopes may look different.</summary>
        public const int Around = 4;

        /// <summary>Works a built tile over again where the ground was moved: samples i0..i1, j0..j1, with <see cref="Around"/> already added. Not while another thread builds it.</summary>
        public void Refresh(Tile t, int tx, int tz, int i0, int j0, int i1, int j1)
        {
            double x0 = tx * (double)PlanetSurface.Tile, z0 = tz * (double)PlanetSurface.Tile; const int last = Samples - 1;
            i0 = Math.Max(0, i0); j0 = Math.Max(0, j0); i1 = Math.Min(last, i1); j1 = Math.Min(last, j1); if (i1 < i0 || j1 < j0) return;
            Fill(t, x0, z0, i0, j0, i1, j1);
            for (int j = (j0 + 3) / 4; j <= j1 / 4; j++)
                for (int i = (i0 + 3) / 4; i <= i1 / 4; i++) { foreach (var c in t.Control) c[j * WaterSamples + i] = default; Cover(t, x0, z0, i, j); }
            if (t.Level != null) Margin(t, x0, z0, i0, j0, i1, j1);
        }

        void Fill(Tile t, double x0, double z0, int i0, int j0, int i1, int j1)
        {
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    double h = Height(x0 + i, z0 + j, out double water, out var stream); t.Heights[j * Samples + i] = (float)h;
                    if (banks != null) t.Wet |= h < water; // a creek may pass between the 4 m samples
                    if (!double.IsNaN(water) && i < PlanetSurface.Tile && j < PlanetSurface.Tile) (t.Level ??= new Color32[PlanetSurface.Tile * PlanetSurface.Tile])[j * PlanetSurface.Tile + i] = Texel(water + WorldPlan.SeaLevel, stream.speed, h < water);
                    if (i % 4 == 0 && j % 4 == 0)
                    {
                        int k = j / 4 * WaterSamples + i / 4; t.Water[k] = (float)water; t.Wet |= h < water; t.Streams[k] = stream;
                        t.Ice[k] = h < Washed || !double.IsNaN(water) ? Frozen(x0 + i, z0 + j, water) : -1; t.Icy |= t.Ice[k] > 0;
                    }
                    if (i % 4 == 2 && j % 4 == 2) t.Paint[j / 4 * Colours + i / 4] = Paint(x0 + i, z0 + j, h, water);
                }
        }

        /// <summary>Keeps fresh water's surroundings to a margin of 4 m and sinks its level there step by step, so the damp bank fades out instead of ending where a plan cell does.</summary>
        void Margin(Tile t, double x0, double z0, int i0, int j0, int i1, int j1)
        {
            const int n = PlanetSurface.Tile, m = 4; i0 = Math.Max(0, i0); j0 = Math.Max(0, j0); i1 = Math.Min(n - 1, i1); j1 = Math.Min(n - 1, j1); if (i1 < i0 || j1 < j0) return;
            int w = i1 - i0 + 1 + 2 * m; var open = new bool[w * (j1 - j0 + 1 + 2 * m)];
            for (int j = j0 - m; j <= j1 + m; j++)
                for (int i = i0 - m; i <= i1 + m; i++)
                    open[(j - j0 + m) * w + i - i0 + m] = i >= 0 && j >= 0 && i < n && j < n ? t.Level[j * n + i].a == 255 : Height(x0 + i, z0 + j, out double water) < water;
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    var c = t.Level[j * n + i]; if (c.a != 128) continue; int least = m * m + 1;
                    for (int b = -m; b <= m; b++) for (int a = -m; a <= m; a++) if (a * a + b * b < least && open[(j - j0 + b + m) * w + i - i0 + a + m]) least = a * a + b * b;
                    if (least > m * m) { t.Level[j * n + i] = default; continue; }
                    int v = Math.Max(0, (c.r << 8 | c.g) - (int)(.5 * Math.Sqrt(least) / m / WaterMap.LevelRange * 65535)); t.Level[j * n + i] = new Color32((byte)(v >> 8), (byte)(v & 255), c.b, c.a);
                }
        }

        /// <summary>A texel of fresh water as <see cref="WaterMap"/> keeps it.</summary>
        static Color32 Texel(double level, float speed, bool open)
        {
            int v = (int)(Math.Max(0, Math.Min(1, (level - WaterMap.LevelBase) / WaterMap.LevelRange)) * 65535 + .5); return new Color32((byte)(v >> 8), (byte)(v & 255), (byte)(speed * 255), open ? (byte)255 : (byte)128);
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
            /// <summary>Per metre, what <see cref="WaterMap"/> keeps about fresh water; null on a tile without any.</summary>
            public Color32[] Level;
            /// <summary>At the samples of <see cref="Water"/>: how it runs, and how firmly it or the sea is frozen (ice above 0).</summary>
            public readonly Stream[] Streams = new Stream[WaterSamples * WaterSamples];
            public readonly float[] Ice = new float[WaterSamples * WaterSamples];
            /// <summary>Whether any ice lies here.</summary>
            public bool Icy;
            /// <summary>The terrain shader's control maps, one point per 4 m with both edges included, four biomes to a map.</summary>
            public readonly Color32[][] Control = NewControl();
            static Color32[][] NewControl() { var c = new Color32[Biomes.ControlMaps][]; for (int k = 0; k < c.Length; k++) c[k] = new Color32[WaterSamples * WaterSamples]; return c; }

            /// <summary>Whether water shows anywhere in one 4 m square of the water's lattice, by the metre: a narrow creek may pass between its corners. Counted from the other end on a turned copy.</summary>
            public bool Open(int i, int j, bool turned = false)
            {
                if (turned) { i = WaterSamples - 2 - i; j = WaterSamples - 2 - j; }
                int k = j * WaterSamples + i; float a = Water[k], b = Water[k + 1], c = Water[k + WaterSamples], d = Water[k + WaterSamples + 1]; if (float.IsNaN(a + b + c + d)) return false;
                for (int z = 0; z <= 4; z++)
                    for (int x = 0; x <= 4; x++) { float near = a + (b - a) * x / 4, far = c + (d - c) * x / 4; if (Heights[(j * 4 + z) * Samples + i * 4 + x] < near + (far - near) * z / 4) return true; }
                return false;
            }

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
