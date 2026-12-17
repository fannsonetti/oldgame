using System;
using System.Collections.Generic;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>
    /// Shapes the ground: which cells are land, then ranges, hills, plateaus, coasts and the sea floor. Land is the highest share
    /// of a "potential" made of continents, island chains and coastline noise, so the Sea Level setting gives the sea it promises.
    /// </summary>
    static class LandStage
    {
        // Feature streams. Append only: a new number leaves the old features where they were.
        const int Continent = 1, WarpX = 2, WarpZ = 3, Coast = 4, Chain = 5, Islet = 6, Rim = 7, Range = 8, BendX = 9, BendZ = 10, Crag = 11,
            Character = 12, Hill = 13, Plateau = 14, CliffCoast = 15, Detail = 16, Floor = 17, RangeNoise = 18, Valley = 19;

        public static void Run(WorldPlan p, CancellationToken cancel)
        {
            int n = p.N, seaCells = (int)((long)p.Settings.sea * n * n / 100);
            var potential = Continents(p, cancel);
            SinkEdges(p, potential);
            if (p.Settings.islands > 0) Islands(p, potential, Lowest(potential, seaCells, null), cancel);
            var sea = new bool[n * n]; Lowest(potential, seaCells, sea);
            cancel.ThrowIfCancellationRequested();

            var land = new bool[n * n]; for (int i = 0; i < land.Length; i++) land[i] = !sea[i];
            int[] toSea = Distance(n, sea), toLand = Distance(n, land);
            p.shore = new int[n * n]; for (int i = 0; i < sea.Length; i++) p.shore[i] = sea[i] ? toLand[i] : toSea[i];
            var ranges = Ranges(p, sea, cancel);
            Heights(p, sea, ranges, cancel);
        }

        /// <summary>Potentials below this belong to the outermost ring, which must stay sea.</summary>
        const double Rimmed = -50;

        static double Along(WorldPlan p, int c) => (c + .5) * WorldPlan.Cell - p.Side * .5;

        // ------------------------------------------------------------------ land and sea
        static double[] Continents(WorldPlan p, CancellationToken cancel)
        {
            int n = p.N, seed = GenNoise.Stream(p.Seed, Continent), count = 5 - (p.Settings.continents * 4 + 50) / 100;
            double side = p.Side;
            var cx = new double[count]; var cz = new double[count]; var ax = new double[count]; var az = new double[count]; var radius = new double[count];
            for (int c = 0; c < count; c++)
            {
                // The first continent is the main one, near the middle. The others take the emptiest of a few random places.
                double best = -1;
                for (int t = 0; t < (c == 0 ? 1 : 14); t++)
                {
                    double reach = c == 0 ? .24 : .74, x = (GenNoise.Unit(seed, c * 50 + t, 1) - .5) * reach * side, z = (GenNoise.Unit(seed, c * 50 + t, 2) - .5) * reach * side;
                    double room = 1e18; for (int o = 0; o < c; o++) room = Math.Min(room, Sq(x - cx[o]) + Sq(z - cz[o]));
                    if (room > best) { best = room; cx[c] = x; cz[c] = z; }
                }
                (ax[c], az[c]) = Direction(seed, c, 3);
                radius[c] = side * (.62 - .07 * count) * (c == 0 ? 1.3 : .72 + .2 * GenNoise.Unit(seed, c, 4));
            }

            int wx = GenNoise.Stream(p.Seed, WarpX), wz = GenNoise.Stream(p.Seed, WarpZ), coast = GenNoise.Stream(p.Seed, Coast);
            double wide = .42 * side, wave = Math.Max(600, Math.Min(2400, .34 * side));
            var potential = new double[n * n];
            Rows(n, cancel, row =>
            {
                double z = Along(p, row);
                for (int col = 0; col < n; col++)
                {
                    double x = Along(p, col);
                    double bx = x + GenNoise.Fbm(wx, x / wide, z / wide, 3) * .3 * side, bz = z + GenNoise.Fbm(wz, x / wide, z / wide, 3) * .3 * side;
                    double v = -2, second = -2;
                    for (int c = 0; c < count; c++)
                    {
                        double dx = bx - cx[c], dz = bz - cz[c], along = (dx * ax[c] + dz * az[c]) / 1.28, across = (dz * ax[c] - dx * az[c]) / .78;
                        double here = 1 - Math.Sqrt(along * along + across * across) / radius[c];
                        if (here > v) { second = v; v = here; } else if (here > second) second = here;
                    }
                    v -= 1.3 * (1 - Smooth(0, .34, v - second)); // straits between neighbouring continents
                    potential[row * n + col] = .85 * v + 1.25 * GenNoise.Fbm(coast, x / wave, z / wave, 6);
                }
            });
            return potential;
        }

        /// <summary>Broken chains of islands along one to six lines offshore. Each islet's outline is noise, never a circle.</summary>
        static void Islands(WorldPlan p, double[] potential, double waterline, CancellationToken cancel)
        {
            int n = p.N, seed = GenNoise.Stream(p.Seed, Chain), islet = GenNoise.Stream(p.Seed, Islet), lines = 1 + (p.Settings.islands * 5 + 50) / 100;
            var mask = new double[n * n];
            for (int line = 0; line < lines; line++)
            {
                cancel.ThrowIfCancellationRequested();
                double x = 0, z = 0; bool found = false;
                for (int t = 0; t < 60 && !found; t++)
                {
                    x = (GenNoise.Unit(seed, line * 100 + t, 1) - .5) * .8 * p.Side; z = (GenNoise.Unit(seed, line * 100 + t, 2) - .5) * .8 * p.Side;
                    double v = potential[p.Index(x, z)]; found = v < waterline - .15 && v > Rimmed;
                }
                if (!found) continue;
                var (dx, dz) = Direction(seed, line, 3); int steps = (int)(p.Side * (.2 + .3 * GenNoise.Unit(seed, line, 4)) / 80);
                for (int s = 0; s < steps; s++)
                {
                    Bend(ref dx, ref dz, GenNoise.Gradient(seed, s * .13, line * 7.3 + .5) * .35);
                    x += dx * 80; z += dz * 80;
                    if (GenNoise.Unit(seed, line * 1000 + s, 5) < .4) continue; // a gap between islets
                    double r = 70 + 190 * GenNoise.Unit(seed, line * 1000 + s, 6);
                    Stamp(p, x, z, r, (i, d) => mask[i] = Math.Max(mask[i], 1 - d / r));
                }
            }
            for (int i = 0; i < mask.Length; i++)
            {
                if (mask[i] <= 0 || potential[i] < Rimmed) continue;
                var (x, z) = p.Centre(i);
                double v = waterline - .3 + .75 * mask[i] + .6 * GenNoise.Fbm(islet, x / 240, z / 240, 4) * Math.Min(1, mask[i] * 3);
                if (v > potential[i]) potential[i] = v;
            }
        }

        /// <summary>Land fades out near the world's edge, unevenly, and the outermost 3 % is always sea.</summary>
        static void SinkEdges(WorldPlan p, double[] potential)
        {
            int n = p.N, seed = GenNoise.Stream(p.Seed, Rim);
            for (int i = 0; i < potential.Length; i++)
            {
                int x = i % n, z = i / n; double e = (Math.Min(Math.Min(x, n - 1 - x), Math.Min(z, n - 1 - z)) + .5) / n;
                if (e < .03) { potential[i] -= 100; continue; }
                // The rim wanders far in and out, and corners sink more, so the square edge does not show in the coasts.
                var (wx, wz) = p.Centre(i); double u = wx / (p.Side * .5), v = wz / (p.Side * .5), wave = .2 * p.Side;
                e += .3 * GenNoise.Fbm(seed, wx / wave, wz / wave, 4) - .015;
                potential[i] -= 2.2 * (1 - Smooth(-.02, .17, e)) + .8 * Smooth(.8, 1.3, Math.Sqrt(u * u + v * v));
            }
        }

        /// <summary>The potential below which <paramref name="count"/> cells lie. Marks those cells when given somewhere to.</summary>
        static double Lowest(double[] potential, int count, bool[] mark)
        {
            // Whole keys that end in the cell number: equal potentials cannot sort differently on another machine.
            var keys = new long[potential.Length];
            for (int i = 0; i < keys.Length; i++) keys[i] = (long)Math.Floor((potential[i] + 200) * 1048576) << 20 | (long)i;
            Array.Sort(keys);
            if (mark != null) for (int k = 0; k < count; k++) mark[(int)(keys[k] & 0xFFFFF)] = true;
            return (keys[count] >> 20) / 1048576.0 - 200;
        }

        // ------------------------------------------------------------------ mountains
        /// <summary>How deep inside a mountain range each cell lies, 0..1.</summary>
        static double[] Ranges(WorldPlan p, bool[] sea, CancellationToken cancel)
        {
            int n = p.N; var depth = new double[n * n]; if (p.Settings.mountains == 0) return depth;
            int seed = GenNoise.Stream(p.Seed, Range), bx = GenNoise.Stream(p.Seed, BendX), bz = GenNoise.Stream(p.Seed, BendZ);
            double side = p.Side, radius = 220 + .045 * side;
            int count = Math.Max(1, (int)((1 + (p.Settings.mountains * 5 + 50) / 100) * Math.Min(1, Math.Max(.5, side / 4000)) + .5));
            // Every cell is measured from a shifted place, which makes the foothills ragged.
            var px = new double[n * n]; var pz = new double[n * n];
            Rows(n, cancel, row =>
            {
                double z = Along(p, row);
                for (int col = 0; col < n; col++)
                {
                    double x = Along(p, col);
                    px[row * n + col] = x + GenNoise.Fbm(bx, x / 380, z / 380, 2) * radius * .55; pz[row * n + col] = z + GenNoise.Fbm(bz, x / 380, z / 380, 2) * radius * .55;
                }
            });
            var spine = new List<(double x, double z)>();
            for (int r = 0; r < count; r++)
            {
                cancel.ThrowIfCancellationRequested();
                // Start well inland and away from the other ranges.
                double sx = 0, sz = 0, best = -1;
                for (int t = 0; t < 40; t++)
                {
                    double x = (GenNoise.Unit(seed, r * 100 + t, 1) - .5) * side, z = (GenNoise.Unit(seed, r * 100 + t, 2) - .5) * side; int i = p.Index(x, z);
                    if (sea[i]) continue;
                    double room = .3 * side; foreach (var s in spine) room = Math.Min(room, Math.Sqrt(Sq(x - s.x) + Sq(z - s.z)));
                    double score = Math.Min(p.ShoreMetres(i), 900) + room * .8;
                    if (score > best) { best = score; sx = x; sz = z; }
                }
                if (best < 0) continue;
                var (ax, az) = Direction(seed, r, 3); double half = side * (.13 + .13 * GenNoise.Unit(seed, r, 4)), strength = .78 + .22 * GenNoise.Unit(seed, r, 5);
                for (int way = -1; way <= 1; way += 2)
                {
                    double x = sx, z = sz, dx = ax * way, dz = az * way;
                    for (double gone = 0; gone < half; gone += 40)
                    {
                        Bend(ref dx, ref dz, GenNoise.Gradient(seed, gone / 420, r * 5.7 + way * 2.1) * .16);
                        double t = gone / half, env = strength * (1 - t * t * t) * (.84 + .16 * GenNoise.Gradient(seed, gone / 300, r * 3.3 + way + 40.5));
                        Stamp(p, x, z, radius * 1.4, (i, _) =>
                        {
                            double k = env * (1 - Math.Sqrt(Sq(px[i] - x) + Sq(pz[i] - z)) / radius);
                            if (k > depth[i]) depth[i] = k;
                        });
                        spine.Add((x, z)); x += dx * 40; z += dz * 40;
                        if (Math.Abs(x) > side * .5 || Math.Abs(z) > side * .5) break;
                    }
                }
            }
            return depth;
        }

        // ------------------------------------------------------------------ height
        static void Heights(WorldPlan p, bool[] sea, double[] ranges, CancellationToken cancel)
        {
            int n = p.N; int S(int k) => GenNoise.Stream(p.Seed, k);
            int crag = S(Crag), character = S(Character), hill = S(Hill), plateau = S(Plateau), cliff = S(CliffCoast), detail = S(Detail), floor = S(Floor), swell = S(RangeNoise), valley = S(Valley);
            double peak = 140 + p.Side * .01, rough = p.Settings.roughness / 100.0;
            Rows(n, cancel, row =>
            {
                double z = Along(p, row);
                for (int col = 0; col < n; col++)
                {
                    int i = row * n + col; double x = Along(p, col), d = p.ShoreMetres(i), h;
                    if (sea[i])
                    {
                        h = -1.5 - 34 * (1 - 1 / (1 + d / 420)) - 5 * Math.Min(1, d / 200) * (1 + GenNoise.Fbm(floor, x / 500, z / 500, 3));
                        p.height[i] = WorldPlan.Quantise(Math.Min(-.5, h)); continue;
                    }
                    double inland = Smooth(0, 320, d);
                    h = 24 * (1 - 1 / (1 + d / 380));
                    // Plains, rolling hills and plateaus are different country, not one noise everywhere.
                    double kind = GenNoise.Fbm(character, x / 1300, z / 1300, 2);
                    h += inland * (2.5 + (6 + 52 * rough) * Smooth(-.08, .42, kind)) * Clamp01(.45 + GenNoise.Fbm(hill, x / 430, z / 430, 4));
                    h += 30 * inland * Smooth(.2, .27, GenNoise.Fbm(plateau, x / 1500, z / 1500, 4)) * Smooth(.1, -.25, kind);
                    h += 17 * Smooth(.12, .34, GenNoise.Fbm(cliff, x / 900, z / 900, 2)) * Smooth(4, 42, d);
                    h += (.6 + 2 * rough) * inland * GenNoise.Fbm(detail, x / 90, z / 90, 2);
                    double m = ranges[i];
                    if (m > 0)
                    {
                        double rock = .6 + .4 * GenNoise.Ridged(crag, x / 420, z / 420, 4) + .12 * GenNoise.Fbm(swell, x / 160, z / 160, 2);
                        h += peak * m * (.45 + .75 * m) * rock * Math.Min(1, .25 + d / 260);
                    }
                    // Noise passes through zero along winding, joined-up lines: those become the valleys that gather rivers.
                    double v = Math.Abs(GenNoise.Fbm(valley, x / 1150, z / 1150, 4));
                    h *= 1 - .55 * (1 - Smooth(.02, .3, m)) * (1 - Smooth(0, .17, v));
                    p.height[i] = WorldPlan.Quantise(Math.Max(.5, h));
                }
            });
        }

        // ------------------------------------------------------------------ helpers
        static double Sq(double v) => v * v;

        static (double x, double z) Direction(int seed, int a, int b)
        {
            double x = GenNoise.Unit(seed, a, b * 31 + 7) - .5, z = GenNoise.Unit(seed, a, b * 31 + 8) - .5, l = Math.Sqrt(x * x + z * z);
            return l < 1e-6 ? (1, 0) : (x / l, z / l);
        }

        static void Bend(ref double x, ref double z, double by)
        {
            double nx = x - z * by, nz = z + x * by, l = Math.Sqrt(nx * nx + nz * nz); x = nx / l; z = nz / l;
        }

        static void Stamp(WorldPlan p, double x, double z, double r, Action<int, double> cell)
        {
            int n = p.N, x0 = Col(p, x - r), x1 = Col(p, x + r), z0 = Col(p, z - r), z1 = Col(p, z + r);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    double d = Math.Sqrt(Sq(Along(p, cx) - x) + Sq(Along(p, cz) - z));
                    if (d < r) cell(cz * n + cx, d);
                }
        }

        static int Col(WorldPlan p, double v) => p.Index(v, -1e9);
    }
}
