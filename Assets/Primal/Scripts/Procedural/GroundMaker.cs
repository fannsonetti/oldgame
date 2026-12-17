using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Procedural
{
    /// <summary>Vertices and triangles of a water sheet, made on a worker thread.</summary>
    public sealed class SheetData
    {
        public readonly List<Vector3> points = new List<Vector3>();
        public readonly List<Color> colours = new List<Color>();
        public readonly List<Vector2> flows = new List<Vector2>();
        public readonly List<int> triangles = new List<int>();

        public int Add(double x, double y, double z, float speed, float foam, Vector2 flow)
        {
            points.Add(new Vector3((float)x, (float)y, (float)z)); colours.Add(new Color(1, 1 - foam, speed, 1)); flows.Add(flow);
            return points.Count - 1;
        }

        /// <summary>Corners as seen from above, clockwise.</summary>
        public void Quad(int a, int b, int c, int d) { triangles.Add(a); triangles.Add(b); triangles.Add(c); triangles.Add(a); triangles.Add(c); triangles.Add(d); }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(points); mesh.SetColors(colours); mesh.SetUVs(0, points.ConvertAll(p => new Vector2(p.x, p.z))); mesh.SetUVs(1, flows);
            mesh.SetTriangles(triangles, 0); mesh.SetNormals(points.ConvertAll(_ => Vector3.up)); mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>
    /// Turns a <see cref="WorldPlan"/> into ground to walk on: heights, biome paint, rivers and lakes, regions, and the plan of
    /// landmarks and zones. Everything here runs on worker threads and touches no Unity objects. The start lies at the world's
    /// origin, where the camp, the spawn points and the arrival meadow already are.
    /// </summary>
    public sealed class GroundMaker
    {
        /// <summary>The terrain's foot and height in metres.</summary>
        public const float Foot = -126, Tall = 600;
        const double Sea = WorldPlan.SeaLevel;
        const int Cell = WorldPlan.Cell;
        const int Rough = 80, Fine = 81, Border = 82, Shore = 83, Meander = 84, Warp = 86;

        public readonly WorldPlan Plan;
        /// <summary>Metres across, and where the south-west corner lies in the world.</summary>
        public readonly double Side, X0, Z0;
        /// <summary>Height samples and paint texels along one side.</summary>
        public readonly int Res, Paint;
        /// <summary>Fractions of <see cref="Tall"/>, from the south-west corner.</summary>
        public float[] heights;
        /// <summary>The terrain's control maps, four biomes to a texture.</summary>
        public readonly Color32[][] paint = new Color32[Biomes.ControlMaps][];
        public readonly WaterGrid water;
        public readonly byte[] regions;
        public SheetData rivers = new SheetData(), lakes = new SheetData(), ocean = new SheetData();
        public readonly GrasslandPlan features;

        readonly CancellationToken cancel;
        readonly double step;
        readonly float[] ground, slope;
        readonly int[] fresh;
        readonly bool[] nearLake;

        public GroundMaker(WorldPlan plan, CancellationToken stop = default)
        {
            Plan = plan; cancel = stop; Side = plan.N * Cell;
            var (sx, sz) = plan.Centre(plan.start); X0 = -sx; Z0 = -sz;
            // about a metre per height sample up to 16 km2 and two at 64, where the handcrafted map has one and a half
            Res = Side <= 2048 ? 2049 : 4097; Paint = Side <= 2048 ? 1024 : 2048; step = Side / (Res - 1);
            ground = new float[plan.Cells]; slope = new float[plan.Cells]; nearLake = new bool[plan.Cells]; fresh = ClimateStage.Fresh(plan);
            for (int i = 0; i < plan.Cells; i++)
            {
                ground[i] = (float)plan.Metres(i); slope[i] = (float)plan.Slope(i);
                if (plan.river[i] > 0) ground[i] = Math.Max(ground[i], (float)Level(i) + .35f); // the bed is cut later, along the smoothed line
                if (!plan.IsLake(i)) continue;
                for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) nearLake[plan.Step(i, dx, dz)] = true;
            }
            Trace();
            heights = new float[Res * Res]; Shape();
            int texels = Side <= 2048 ? 2048 : 4096;
            water = new WaterGrid { x0 = (float)X0, z0 = (float)Z0, width = texels, height = texels, cell = (float)(Side / texels), texels = new Color32[texels * texels] };
            Wet();
            regions = Regions();
            features = new FeaturePlacer(this).Place(cancel);
            for (int k = 0; k < paint.Length; k++) paint[k] = new Color32[Paint * Paint];
            Colour(); Sheets();
        }

        /// <summary>Lets go of what the terrain and the meshes now hold themselves.</summary>
        public void Uploaded() { heights = null; rivers = lakes = ocean = null; for (int k = 0; k < paint.Length; k++) paint[k] = null; }

        // ------------------------------------------------------------------ rivers as lines
        struct Reach { public double ax, az, bx, bz, la, lb, wa, wb; public float speed, foam; }
        readonly List<Reach> reaches = new List<Reach>();

        /// <summary>A river's middle at one cell: place, surface above the sea, width, direction and drop per metre.</summary>
        public struct Node { public int cell; public double x, z, level, width, dx, dz, fall; }
        public readonly List<Node> nodes = new List<Node>();

        double Level(int i) => Plan.water[i] / (double)WorldPlan.Steps;

        /// <summary>Joins river cells into smooth lines, with the lakes they leave and the water they end in.</summary>
        void Trace()
        {
            var p = Plan; var up = new int[p.Cells]; for (int i = 0; i < up.Length; i++) up[i] = -1;
            for (int i = 0; i < p.Cells; i++)
            {
                int d = p.down[i];
                if (p.river[i] > 0 && d >= 0 && p.river[d] > 0 && (up[d] < 0 || p.flow[i] > p.flow[up[d]])) up[d] = i;
            }
            var at = new Dictionary<int, (double x, double z)>(); (double x, double z) At(int i) => at.TryGetValue(i, out var q) ? q : p.Centre(i);
            var bends = new List<int>(); for (int i = 0; i < p.Cells; i++) if (p.river[i] > 0 && up[i] >= 0 && p.down[i] >= 0) bends.Add(i);
            for (int pass = 0; pass < 5; pass++) // the plan steps from cell to cell in eight directions; water does not
            {
                var next = new Dictionary<int, (double x, double z)>();
                foreach (int i in bends) { var a = At(up[i]); var c = At(i); var b = At(p.down[i]); next[i] = ((a.x + 2 * c.x + b.x) / 4, (a.z + 2 * c.z + b.z) / 4); }
                at = next;
            }
            int meander = GenNoise.Stream(p.Seed, Meander);
            foreach (int i in bends) if (p.river[p.down[i]] > 0) { var q = At(i); at[i] = (q.x + 14 * GenNoise.Gradient(meander, q.x / 58, q.z / 58), q.z + 14 * GenNoise.Gradient(meander + 1, q.x / 58, q.z / 58)); }
            for (int i = 0; i < p.Cells; i++)
            {
                int d = p.down[i]; bool outlet = !p.IsSea(i) && p.IsLake(i) && d >= 0 && p.river[d] > 0; if (p.river[i] == 0 && !outlet) continue;
                var a = At(i); var b = At(d);
                double la = Level(i), lb = p.IsSea(d) ? 0 : p.water[d] == WorldPlan.Dry ? la : Math.Min(la, Level(d));
                double wa = outlet ? p.river[d] : p.river[i], wb = p.river[d] > 0 ? p.river[d] : wa;
                double dx = b.x - a.x, dz = b.z - a.z, length = Math.Max(1, Math.Sqrt(dx * dx + dz * dz)), fall = (la - lb) / length;
                reaches.Add(new Reach { ax = a.x, az = a.z, bx = b.x, bz = b.z, la = la, lb = lb, wa = wa, wb = wb,
                    speed = (float)Math.Min(1, .22 + fall * 4), foam = (float)(GridTools.Smooth(.06, .35, fall) * .85) });
                if (!outlet) nodes.Add(new Node { cell = i, x = a.x, z = a.z, level = la, width = wa, dx = dx / length, dz = dz / length, fall = fall });
            }
        }

        /// <summary>The nearest river at each sample of a band of rows: metres from its edge (negative in the water), its surface, half its width, its speed.</summary>
        sealed class Band { public float[] edge, level, half, speed; }

        /// <summary>How far from a river its banks are shaped.</summary>
        const double Bank = 16;

        void Bands(int size, double pitch, double offset, Action<int, int, Band> use)
        {
            const int rows = 64; int bands = (size + rows - 1) / rows; var lists = new List<int>[bands]; for (int b = 0; b < bands; b++) lists[b] = new List<int>();
            for (int k = 0; k < reaches.Count; k++)
            {
                var r = reaches[k]; double w = Math.Max(r.wa, r.wb) / 2 + Bank;
                int from = (int)((Math.Min(r.az, r.bz) - w - offset) / pitch) / rows, to = (int)((Math.Max(r.az, r.bz) + w - offset) / pitch) / rows;
                for (int b = Math.Max(0, from); b <= Math.Min(bands - 1, to); b++) lists[b].Add(k);
            }
            Parallel.For(0, bands, new ParallelOptions { CancellationToken = cancel }, b =>
            {
                int z0 = b * rows, z1 = Math.Min(size, z0 + rows), n = (z1 - z0) * size;
                var band = new Band { edge = new float[n], level = new float[n], half = new float[n], speed = new float[n] };
                for (int i = 0; i < n; i++) band.edge[i] = 99;
                foreach (int k in lists[b])
                {
                    var r = reaches[k]; double w = Math.Max(r.wa, r.wb) / 2 + Bank, dx = r.bx - r.ax, dz = r.bz - r.az, inv = 1 / Math.Max(1e-6, dx * dx + dz * dz);
                    int x0 = Math.Max(0, (int)Math.Ceiling((Math.Min(r.ax, r.bx) - w - offset) / pitch)), x1 = Math.Min(size - 1, (int)Math.Floor((Math.Max(r.ax, r.bx) + w - offset) / pitch));
                    int a0 = Math.Max(z0, (int)Math.Ceiling((Math.Min(r.az, r.bz) - w - offset) / pitch)), a1 = Math.Min(z1 - 1, (int)Math.Floor((Math.Max(r.az, r.bz) + w - offset) / pitch));
                    for (int z = a0; z <= a1; z++)
                        for (int x = x0; x <= x1; x++)
                        {
                            double px = x * pitch + offset - r.ax, pz = z * pitch + offset - r.az, t = GridTools.Clamp01((px * dx + pz * dz) * inv), ex = px - dx * t, ez = pz - dz * t;
                            double half = (r.wa + (r.wb - r.wa) * t) / 2; float edge = (float)(Math.Sqrt(ex * ex + ez * ez) - half);
                            int i = (z - z0) * size + x; if (edge >= band.edge[i]) continue;
                            band.edge[i] = edge; band.level[i] = (float)(r.la + (r.lb - r.la) * t); band.half[i] = (float)half; band.speed[i] = r.speed;
                        }
                }
                use(z0, z1, band);
            });
        }

        /// <summary>Metres to the nearest lake cell (0 over one) and that lake's surface; 99 where no lake is near.</summary>
        double Lake(double x, double z, out double level)
        {
            level = 0; int cx = (int)(x / Cell), cz = (int)(z / Cell); if (!nearLake[Plan.At(cx, cz)]) return 99;
            double best = 99;
            for (int lz = Math.Max(0, cz - 1); lz <= Math.Min(Plan.Rows - 1, cz + 1); lz++)
                for (int lx = Math.Max(0, cx - 1); lx <= Math.Min(Plan.N - 1, cx + 1); lx++)
                {
                    int i = lz * Plan.N + lx; if (!Plan.IsLake(i)) continue;
                    double ex = Math.Max(0, Math.Max(lx * Cell - x, x - (lx + 1) * Cell)), ez = Math.Max(0, Math.Max(lz * Cell - z, z - (lz + 1) * Cell)), d = Math.Sqrt(ex * ex + ez * ez);
                    if (d < best) { best = d; level = Level(i); }
                }
            return best;
        }

        // ------------------------------------------------------------------ heights
        static double Curve(double a, double b, double c, double d, double t) => b + .5 * t * (c - a + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)));
        static int Clamp(int v, int most) => v < 0 ? 0 : v > most ? most : v;

        /// <summary>The plan's height between its cells, exact at their centres.</summary>
        double Smoothed(double x, double z)
        {
            double u = x / Cell - .5, v = z / Cell - .5; int i = (int)Math.Floor(u), j = (int)Math.Floor(v), n = Plan.N - 1; u -= i; v -= j;
            double Row(int r) { int k = Clamp(r, Plan.Rows - 1) * Plan.N; return Curve(ground[k + Clamp(i - 1, n)], ground[k + Clamp(i, n)], ground[k + Clamp(i + 1, n)], ground[k + Clamp(i + 2, n)], u); }
            return Curve(Row(j - 1), Row(j), Row(j + 1), Row(j + 2), v);
        }

        double Between(Func<int, double> cell, double x, double z)
        {
            double u = x / Cell - .5, v = z / Cell - .5; int i = (int)Math.Floor(u), j = (int)Math.Floor(v); u -= i; v -= j;
            double a = cell(Plan.At(i, j)), b = cell(Plan.At(i + 1, j)), c = cell(Plan.At(i, j + 1)), d = cell(Plan.At(i + 1, j + 1));
            return (a + (b - a) * u) * (1 - v) + (c + (d - c) * u) * v;
        }

        void Shape()
        {
            int warp = GenNoise.Stream(Plan.Seed, Warp), rough = GenNoise.Stream(Plan.Seed, Rough), fine = GenNoise.Stream(Plan.Seed, Fine); double character = .12 + .45 * Plan.Settings.roughness / 100.0;
            var (sx, sz) = Plan.Centre(Plan.start);
            Func<int, double> steep = i => slope[i], drink = i => fresh == null ? 99 : fresh[i] * GridTools.Unit;
            Bands(Res, step, 0, (z0, z1, band) =>
            {
                for (int zi = z0; zi < z1; zi++)
                    for (int xi = 0; xi < Res; xi++)
                    {
                        double x = Math.Min(xi * step, Side - .01), z = Math.Min(zi * step, Side - .01); int k = (zi - z0) * Res + xi;
                        // small bumps that the 16 m plan cannot hold; calm near water and at the camp, crags on steep ground
                        double camp = Math.Sqrt((x - sx) * (x - sx) + (z - sz) * (z - sz)), calm = GridTools.Smooth(.6, 3, Between(drink, x, z)) * (.2 + .8 * GridTools.Smooth(25, 90, camp));
                        // the plan's square cells are bent out of shape, or coasts and cliffs would show them
                        double h = calm <= 0 ? Smoothed(x, z) : Smoothed(x + calm * (15 * GenNoise.Gradient(warp, x / 47, z / 47) + 7 * GenNoise.Gradient(warp + 1, x / 17, z / 17)), z + calm * (15 * GenNoise.Gradient(warp + 2, x / 47, z / 47) + 7 * GenNoise.Gradient(warp + 3, x / 17, z / 17)));
                        if (calm > 0 && h > -3)
                            h += calm * (character + 1.5 * GridTools.Smooth(20, 45, Between(steep, x, z))) * (.7 * GenNoise.Gradient(rough, x / 21, z / 21) + .3 * GenNoise.Gradient(fine, x / 7.3, z / 7.3));
                        double lake = Lake(x, z, out double level); if (lake > 5 && lake < 24) h = Math.Max(h, level + Math.Min(.5, (lake - 5) * .05));
                        h = Channel(h, band, k, lake <= 0);
                        heights[zi * Res + xi] = (float)((h + Sea - Foot) / Tall);
                    }
            });
        }

        /// <summary>Cuts a river's bed and gives it banks that stand just above its surface.</summary>
        static double Channel(double h, Band band, int k, bool lake)
        {
            double e = band.edge[k]; if (e >= Bank) return h;
            double level = band.level[k], half = band.half[k];
            if (e < 0)
            {
                double s = 1 + e / half, bed = level - Math.Max(.12, (.5 + half / 10) * (1 - s * s * s));
                return lake ? Math.Min(h, bed) : h < bed - 1.5 ? h : bed;
            }
            double high = level - .12 + e * .34 + Math.Max(0, e - 5) * Math.Max(0, e - 5) * .12, low = e < 3 ? level - .12 + e * .22 : level + .54 - (e - 3) * .4;
            if (h > high) h = high + (h - high) * GridTools.Smooth(6, Bank, e);
            return lake || h < -.3 ? h : Math.Max(h, low);
        }

        /// <summary>Ground height in metres above the sea at a place on the plan.</summary>
        public double Height(double x, double z)
        {
            double u = GridTools.Clamp01(x / Side) * (Res - 1), v = GridTools.Clamp01(z / Side) * (Res - 1); int i = Math.Min((int)u, Res - 2), j = Math.Min((int)v, Res - 2), k = j * Res + i; u -= i; v -= j;
            return ((heights[k] * (1 - u) + heights[k + 1] * u) * (1 - v) + (heights[k + Res] * (1 - u) + heights[k + Res + 1] * u) * v) * Tall + Foot - Sea;
        }

        /// <summary>Ground slope in degrees over a couple of metres.</summary>
        public double Steep(double x, double z)
        {
            double e = Math.Max(step, 1.5), dx = (Height(x + e, z) - Height(x - e, z)) / (2 * e), dz = (Height(x, z + e) - Height(x, z - e)) / (2 * e);
            return WorldPlan.Degrees(Math.Sqrt(dx * dx + dz * dz));
        }

        /// <summary>Metres of fresh water over a place; negative where it is dry.</summary>
        public double Depth(double x, double z)
        {
            int i = Clamp((int)(x / water.cell), water.width - 1), j = Clamp((int)(z / water.cell), water.height - 1); var t = water.texels[j * water.width + i]; if (t.a == 0) return -100;
            return (t.r * 256 + t.g) / 65535.0 * WaterMap.LevelRange + WaterMap.LevelBase - Sea - Height(x, z);
        }

        // ------------------------------------------------------------------ fresh water
        void Wet()
        {
            int size = water.width; double pitch = Side / size;
            Bands(size, pitch, pitch / 2, (z0, z1, band) =>
            {
                for (int zi = z0; zi < z1; zi++)
                    for (int xi = 0; xi < size; xi++)
                    {
                        double x = (xi + .5) * pitch, z = (zi + .5) * pitch, lake = Lake(x, z, out double level), speed = 0; int k = (zi - z0) * size + xi; bool open;
                        if (lake > 0 && band.edge[k] < 4 && band.edge[k] < lake) { level = band.level[k]; speed = band.speed[k]; open = band.edge[k] < 1; }
                        else if (lake < 14) open = lake < 8;
                        else continue;
                        int v = (int)Math.Floor((level + Sea - WaterMap.LevelBase) / WaterMap.LevelRange * 65535 + .5);
                        water.texels[zi * size + xi] = new Color32((byte)(v >> 8), (byte)(v & 255), (byte)(speed * 255), (byte)(open ? 255 : 128));
                    }
            });
        }

        /// <summary>The sheets themselves: ribbons for rivers, level squares for lakes, and the sea out past the edges.</summary>
        void Sheets()
        {
            var p = Plan; var rows = new[] { new int[5], new int[5] }; double[] lanes = { -1, -.5, 0, .5, 1 };
            foreach (var r in reaches)
            {
                double dx = r.bx - r.ax, dz = r.bz - r.az, length = Math.Max(1e-3, Math.Sqrt(dx * dx + dz * dz)); dx /= length; dz /= length; var flow = new Vector2((float)dx, (float)dz);
                for (int end = 0; end < 2; end++)
                {
                    bool first = end == 0; double over = first ? -.6 : .6, x = (first ? r.ax : r.bx) + dx * over + X0, z = (first ? r.az : r.bz) + dz * over + Z0, y = (first ? r.la : r.lb) + Sea, half = (first ? r.wa : r.wb) / 2 + 1.2;
                    for (int l = 0; l < 5; l++) rows[end][l] = rivers.Add(x + dz * lanes[l] * half, y, z - dx * lanes[l] * half, r.speed, r.foam, flow);
                }
                for (int l = 0; l < 4; l++) rivers.Quad(rows[0][l], rows[1][l], rows[1][l + 1], rows[0][l + 1]);
            }
            for (int i = 0; i < p.Cells; i++)
            {
                if (!nearLake[i] || p.IsSea(i)) continue;
                double level;
                if (p.IsLake(i)) level = Level(i);
                else { var c = p.Centre(i); Lake(c.x, c.z, out level); if (p.river[i] > 0 && Level(i) < level - .15) continue; } // the river's own ribbon runs lower here
                double px = i % p.N * Cell, pz = i / p.N * Cell, y = level + Sea; bool whole = Under(px, pz, Cell, level, true); int parts = whole ? 1 : 8; double size = Cell / (double)parts;
                for (int k = 0; k < parts * parts; k++) // in small squares along the shore, so that the map draws its true line
                {
                    double qx = px + k % parts * size, qz = pz + k / parts * size, x = qx + X0, z = qz + Z0; if (!whole && !Under(qx, qz, size, level, false)) continue;
                    lakes.Quad(lakes.Add(x, y, z, 0, 0, Vector2.zero), lakes.Add(x, y, z + size, 0, 0, Vector2.zero), lakes.Add(x + size, y, z + size, 0, 0, Vector2.zero), lakes.Add(x + size, y, z, 0, 0, Vector2.zero));
                }
            }
            const int tile = 64, beyond = 24, per = tile / Cell; int across = (int)(Side / tile) + beyond * 2; var corner = new int[(across + 1) * (across + 1)]; for (int k = 0; k < corner.Length; k++) corner[k] = -1;
            int Corner(int x, int z)
            {
                int k = z * (across + 1) + x; if (corner[k] < 0) corner[k] = ocean.Add((x - beyond) * tile + X0, Sea, (z - beyond) * tile + Z0, 0, 0, Vector2.zero);
                return corner[k];
            }
            for (int z = 0; z < across; z++)
                for (int x = 0; x < across; x++)
                {
                    bool low = x < beyond || z < beyond || x >= across - beyond || z >= across - beyond; // no sheet under high ground
                    for (int dz = -1; dz <= per && !low; dz++) for (int dx = -1; dx <= per && !low; dx++) low = ground[p.At((x - beyond) * per + dx, (z - beyond) * per + dz)] < 2.5f;
                    if (low) ocean.Quad(Corner(x, z), Corner(x, z + 1), Corner(x + 1, z + 1), Corner(x + 1, z));
                }
        }

        /// <summary>Whether a square's corners and middle lie below a level: all of them, or any.</summary>
        bool Under(double x, double z, double size, double level, bool all)
        {
            for (int k = 0; k < 5; k++)
            {
                double at = k == 4 ? .5 : 0, u = k == 4 ? at : k & 1, v = k == 4 ? at : k >> 1; bool under = Height(x + u * size, z + v * size) < level + .05;
                if (under != all) return under;
            }
            return all;
        }

        // ------------------------------------------------------------------ regions and paint
        /// <summary>The land's climate without its beaches and cliffs, as on the handcrafted map: a riverbank in the grassland is still
        /// grassland. Weather, wildlife and the map's fog read this.</summary>
        byte[] Regions()
        {
            var p = Plan; int[] broad = { Biomes.Grassland, Biomes.Savanna, Biomes.Woodland, Biomes.Rainforest, Biomes.Swamp, Biomes.Tundra, Biomes.Snow, Biomes.Taiga, Biomes.Badlands, Biomes.Desert };
            var rules = BiomeRules.All.Where(r => Array.IndexOf(broad, r.paint) >= 0).ToArray(); var cell = new byte[p.Cells];
            for (int i = 0; i < cell.Length; i++)
            {
                cell[i] = p.region[i]; if (p.IsSea(i) || Array.IndexOf(broad, (int)p.region[i]) >= 0) continue;
                double best = double.MinValue;
                foreach (var rule in rules)
                {
                    double score = rule.Score(p.temperature[i] / 255.0, p.moisture[i] / 255.0, p.Metres(i), rule.slopeMin, 1e6);
                    if (score > best) { best = score; cell[i] = (byte)rule.paint; }
                }
            }
            const int size = WorldRegions.Res; var map = new byte[size * size];
            for (int k = 0; k < map.Length; k++) map[k] = cell[p.Index((k % size + .5) * Side / size, (k / size + .5) * Side / size)];
            return map;
        }

        public byte RegionAt(double x, double z)
        {
            const int size = WorldRegions.Res; return regions[Clamp((int)(z / Side * size), size - 1) * size + Clamp((int)(x / Side * size), size - 1)];
        }

        void Colour()
        {
            int border = GenNoise.Stream(Plan.Seed, Border), shore = GenNoise.Stream(Plan.Seed, Shore); double pitch = Side / Paint; var copses = features.zones.Where(z => z.kind == "copse").ToArray();
            Parallel.For(0, Paint, new ParallelOptions { CancellationToken = cancel }, zi =>
            {
                var w = new double[Biomes.Count]; var share = new int[Biomes.Count]; double z = (zi + .5) * pitch; var near = copses.Where(c => Math.Abs(c.z - Z0 - z) < c.r + 14).ToArray();
                void Cover(int layer, double part) { if (part <= 0) return; for (int l = 0; l < w.Length; l++) w[l] *= 1 - part; w[layer] += part; }
                for (int xi = 0; xi < Paint; xi++)
                {
                    double x = (xi + .5) * pitch; Array.Clear(w, 0, w.Length);
                    // borders wander and fray, so that the plan's cells never show
                    double wx = x + 11 * GenNoise.Gradient(border, x / 26, z / 26) + 6 * GenNoise.Gradient(border + 1, x / 7, z / 7), wz = z + 11 * GenNoise.Gradient(border + 2, x / 26, z / 26) + 6 * GenNoise.Gradient(border + 3, x / 7, z / 7);
                    double u = wx / Cell - .5, v = wz / Cell - .5; int i = (int)Math.Floor(u), j = (int)Math.Floor(v); u = GridTools.Smooth(.2, .8, u - i); v = GridTools.Smooth(.2, .8, v - j);
                    for (int k = 0; k < 4; k++)
                    {
                        int r = Plan.region[Plan.At(i + (k & 1), j + (k >> 1))];
                        w[r >= Biomes.Count ? Biomes.Sand : r] += ((k & 1) == 0 ? 1 - u : u) * ((k >> 1) == 0 ? 1 - v : v);
                    }
                    double h = Height(x, z), steep = Steep(x, z), depth = Depth(x, z);
                    foreach (var c in near)
                    {
                        double cx = c.x - X0 - x, cz = c.z - Z0 - z, d = Math.Sqrt(cx * cx + cz * cz) + 9 * GenNoise.Gradient(border + 4, x / 12, z / 12);
                        Cover(Biomes.Woodland, .95 * (1 - GridTools.Smooth(c.r - 7, c.r + 3, d)));
                    }
                    if (w[Biomes.Swamp] < .4) Cover(Biomes.Sand, 1 - GridTools.Smooth(.7, 1.7, h - .8 * GenNoise.Gradient(shore, x / 14, z / 14)));
                    if (h > .5) Cover(Biomes.Cliff, GridTools.Smooth(36, 43, steep));
                    Cover(Biomes.Riverbed, GridTools.Smooth(-.34, -.1, depth));
                    double total = 0; foreach (double s in w) total += s;
                    int at = zi * Paint + xi, left = 255, most = 0;
                    for (int l = 0; l < w.Length; l++) { share[l] = (int)(w[l] / total * 255); left -= share[l]; if (share[l] > share[most]) most = l; }
                    share[most] += left;
                    for (int c = 0; c < paint.Length; c++) paint[c][at] = new Color32((byte)share[c * 4], (byte)share[c * 4 + 1], (byte)share[c * 4 + 2], (byte)share[c * 4 + 3]);
                }
            });
        }
    }
}
