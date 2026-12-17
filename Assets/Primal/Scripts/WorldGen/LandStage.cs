using System;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>
    /// Shapes the ground: which cells are land, then ranges, hills, plateaus, coasts and the sea floor. All noise is solid and is
    /// read on the sphere, so nothing shows where the flat ground folds or at the poles. Land is the highest share of a
    /// "potential", so the Sea Level setting gives the sea it promises.
    /// </summary>
    static class LandStage
    {
        // Feature streams. Append only: a new number leaves the old features where they were.
        const int Continent = 1, WarpX = 2, WarpY = 3, WarpZ = 4, Strait = 5, Isle = 6, IsleGroup = 7, Facing = 8, Range = 9, RangeBelt = 10, Crag = 11,
            Character = 12, Hill = 13, Plateau = 14, CliffCoast = 15, Detail = 16, Floor = 17, Valley = 19, FoldSea = 20;

        /// <summary>Cells of the smallest sea that has no way to the ocean: 0.08 km².</summary>
        const int Pond = 300;

        public static void Run(WorldPlan p, CancellationToken cancel)
        {
            int seaCells = (int)((long)p.Settings.sea * p.Cells / 100);
            var potential = new Shape(p).Fill(cancel);
            if (p.Settings.islands > 0) Islands(p, potential, Lowest(potential, seaCells, null), cancel);
            // Pits in the land that the sea cannot reach become land; hollows there may still turn into lakes. The sea then rises a
            // little to make up for them, which can let it into other pits, so the closest of a few tries is kept.
            bool[] sea = null; int pond = Math.Min(Pond, p.Cells / 100);
            for (int pass = 0, level = seaCells, off = int.MaxValue; pass < 5 && off > p.Cells / 200; pass++)
            {
                var now = new bool[p.Cells]; Lowest(potential, Math.Max(0, Math.Min(level, p.Cells - 1)), now); int got = 0;
                var waters = Groups(p, i => now[i], out var size); for (int i = 0; i < now.Length; i++) if (now[i] && size[waters[i]] < pond) now[i] = false; else if (now[i]) got++;
                int miss = seaCells - got; if (Math.Abs(miss) < off) { off = Math.Abs(miss); sea = now; }
                level += miss;
            }
            cancel.ThrowIfCancellationRequested();

            var land = new bool[p.Cells]; for (int i = 0; i < land.Length; i++) land[i] = !sea[i];
            int[] toSea = Distance(p, sea), toLand = Distance(p, land);
            p.shore = new int[p.Cells]; for (int i = 0; i < sea.Length; i++) p.shore[i] = sea[i] ? toLand[i] : toSea[i];
            Heights(p, sea, cancel);
        }

        // ------------------------------------------------------------------ land and sea
        /// <summary>Continents as warped solid noise, turned so that the four fold points fall in an ocean.</summary>
        sealed class Shape
        {
            readonly WorldPlan p; readonly int seed, warpX, warpY, warpZ, strait, fold; readonly double pitch, gain, broken; readonly int octaves;
            // Rows of the turn from the globe to the noise.
            double ax = 1, ay, az, bx, by = 1, bz, cx, cy, cz = 1;

            public Shape(WorldPlan plan)
            {
                p = plan; int S(int k) => GenNoise.Stream(p.Seed, k);
                seed = S(Continent); warpX = S(WarpX); warpY = S(WarpY); warpZ = S(WarpZ); strait = S(Strait); fold = S(FoldSea);
                broken = p.Settings.fragmentation / 100.0; pitch = 2.9 - 2.1 * p.Settings.continents / 100.0; gain = .36 + .14 * broken;
                octaves = 3; for (double wave = p.Globe / pitch / 8; wave > 50 && octaves < 9; wave /= 2) octaves++; // down to coves of about 50 m
                if (!p.Flat) Face();
            }

            /// <summary>Tries a few dozen ways to turn the noise and keeps the one with the deepest sea at its shallowest fold point.</summary>
            void Face()
            {
                int facing = GenNoise.Stream(p.Seed, Facing); double q = p.Surface.Half, ring = FoldRadius(p), best = 1e9; var keep = (ax, ay, az, bx, by, bz, cx, cy, cz);
                for (int t = 0; t < 64; t++)
                {
                    Turn(facing, t); double worst = -1e9;
                    for (int f = 0; f < 4; f++)
                    {
                        double sum = 0;
                        for (int k = 0; k < 7; k++) // the point itself and six places around it (half a turn goes all the way round)
                        {
                            double r = k == 0 ? 0 : k % 2 == 1 ? ring : ring * 1.8, x = (f & 1) * q + r * Around[k], z = (f >> 1) * q + r * Around[(k + 5) % 7 + 7];
                            var d = p.Surface.Direction(x, z); sum += Base(d.x, d.y, d.z, 3);
                        }
                        worst = Math.Max(worst, sum);
                    }
                    if (worst < best) { best = worst; keep = (ax, ay, az, bx, by, bz, cx, cy, cz); }
                }
                (ax, ay, az, bx, by, bz, cx, cy, cz) = keep;
            }
            static readonly double[] Around = { 0, 1, .7, 0, -.7, .5, -.5, 0, 0, .7, 1, .7, .87, .87 };

            /// <summary>A random turn: two random directions made square to each other, and their cross product.</summary>
            void Turn(int s, int t)
            {
                Direction(s, t * 2, out ax, out ay, out az); Direction(s, t * 2 + 1, out bx, out by, out bz);
                double dot = ax * bx + ay * by + az * bz; bx -= dot * ax; by -= dot * ay; bz -= dot * az; double l = Math.Sqrt(bx * bx + by * by + bz * bz);
                if (l < 1e-3) { ax = by = cz = 1; ay = az = bx = bz = cx = cy = 0; return; }
                bx /= l; by /= l; bz /= l; cx = ay * bz - az * by; cy = az * bx - ax * bz; cz = ax * by - ay * bx;
            }

            static void Direction(int s, int k, out double x, out double y, out double z)
            {
                for (int t = 0; ; t++)
                {
                    x = GenNoise.Unit(s, k, t * 3) * 2 - 1; y = GenNoise.Unit(s, k, t * 3 + 1) * 2 - 1; z = GenNoise.Unit(s, k, t * 3 + 2) * 2 - 1;
                    double l = Math.Sqrt(x * x + y * y + z * z); if (l > 1 || l < .1) continue;
                    x /= l; y /= l; z /= l; return;
                }
            }

            double Base(double dx, double dy, double dz, int layers)
            {
                double x = (ax * dx + ay * dy + az * dz) * pitch, y = (bx * dx + by * dy + bz * dz) * pitch, z = (cx * dx + cy * dy + cz * dz) * pitch;
                double wx = GenNoise.Fbm(warpX, x * 1.3, y * 1.3, z * 1.3, 3) * .38, wy = GenNoise.Fbm(warpY, x * 1.3, y * 1.3, z * 1.3, 3) * .38, wz = GenNoise.Fbm(warpZ, x * 1.3, y * 1.3, z * 1.3, 3) * .38;
                double v = GenNoise.Fbm(seed, x + wx, y + wy, z + wz, layers, gain);
                // Winding channels where another noise passes zero break continents apart.
                if (broken > 0) v -= broken * .6 * (1 - Smooth(0, .2, Math.Abs(GenNoise.Fbm(strait, x * 1.25 + wy, y * 1.25 + wz, z * 1.25 + wx, 3))));
                return v;
            }

            public double[] Fill(CancellationToken cancel)
            {
                if (p.Flat) return Square(cancel);
                var potential = new double[p.Cells]; double ring = FoldRadius(p), half = p.Surface.Half;
                Rows(p.Rows, cancel, row =>
                {
                    for (int i = row * p.N; i < (row + 1) * p.N; i++)
                    {
                        double v = Base(p.dirX[i], p.dirY[i], p.dirZ[i], octaves);
                        var (x, z) = p.Centre(i); double fx = x - half * Math.Floor(x / half + .5), fz = z - half * Math.Floor(z / half + .5), r = Math.Sqrt(fx * fx + fz * fz);
                        if (r < ring * 2.2)
                        {
                            double wander = r * (1 + .45 * GenNoise.Fbm(fold, p.dirX[i] * 9, p.dirY[i] * 9, p.dirZ[i] * 9, 3));
                            v -= .9 * (1 - Smooth(.5 * ring, 2 * ring, wander)); if (r < .62 * ring) v -= 50;
                        }
                        potential[i] = v;
                    }
                });
                return potential;
            }

            /// <summary>A square world: the sea closes in around all four edges, and the middle leans towards land, so that there is
            /// always one main landmass to arrive on.</summary>
            double[] Square(CancellationToken cancel)
            {
                var potential = new double[p.Cells]; double side = p.N * (double)WorldPlan.Cell, rim = side * .03, shelf = Math.Max(150, side * .16);
                // a nearly drowned world would break into crumbs without a stronger pull to the middle
                double pull = .6 + .4 * Smooth(50, 80, p.Settings.sea);
                Rows(p.Rows, cancel, row =>
                {
                    for (int i = row * p.N; i < (row + 1) * p.N; i++)
                    {
                        var (x, z) = p.Centre(i); double edge = p.Edge(x, z), cx = x / side * 2 - 1, cz = z / side * 2 - 1;
                        double wander = edge + side * .16 * GenNoise.Fbm(fold, p.dirX[i] * 6, p.dirY[i] * 6, p.dirZ[i] * 6, 4);
                        double v = Base(p.dirX[i], p.dirY[i], p.dirZ[i], octaves) * 1.7 + pull * (1 - cx * cx - cz * cz) - .5 * cx * cx * cz * cz;
                        v -= .6 * (1 - Smooth(rim, rim + shelf, wander)) + 1.5 * (1 - Smooth(rim, rim + shelf * .3, edge)); if (edge < rim) v -= 50;
                        potential[i] = v;
                    }
                });
                return potential;
            }
        }

        /// <summary>Metres around a fold point that should be open sea.</summary>
        static double FoldRadius(WorldPlan p) => Math.Max(270, Math.Min(800, p.Surface.Period * .09));

        /// <summary>Groups of islands off the coasts. Their outlines are noise, never circles.</summary>
        static void Islands(WorldPlan p, double[] potential, double waterline, CancellationToken cancel)
        {
            int isle = GenNoise.Stream(p.Seed, Isle), group = GenNoise.Stream(p.Seed, IsleGroup); double many = p.Settings.islands / 100.0, r = p.Globe / 330;
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    if (potential[i] < -20 || potential[i] > waterline) continue;
                    double x = p.dirX[i], y = p.dirY[i], z = p.dirZ[i], near = GenNoise.Fbm(group, x * 2.6, y * 2.6, z * 2.6, 2);
                    double v = GenNoise.Fbm(isle, x * r, y * r, z * r, 5) - (.45 - .27 * many) - .5 * (1 - Smooth(-.35 * many, .3 - .35 * many, near));
                    if (v > -.1) potential[i] = Math.Max(potential[i], waterline + Math.Min(.2, v * 1.4));
                }
            });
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

        // ------------------------------------------------------------------ height
        static void Heights(WorldPlan p, bool[] sea, CancellationToken cancel)
        {
            int S(int k) => GenNoise.Stream(p.Seed, k);
            int range = S(Range), belt = S(RangeBelt), crag = S(Crag), character = S(Character), hill = S(Hill), plateau = S(Plateau), cliff = S(CliffCoast), detail = S(Detail), floor = S(Floor), valley = S(Valley);
            double globe = p.Globe, rough = p.Settings.roughness / 100.0, mountains = p.Settings.mountains / 100.0;
            double peak = (125 + 110 * mountains) * Math.Min(1.15, .8 + globe / 9000), apart = Math.Max(700, Math.Min(1500, globe * .75)), width = 250 / apart;
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    double x = p.dirX[i] * globe, y = p.dirY[i] * globe, z = p.dirZ[i] * globe, d = p.ShoreMetres(i), h;
                    double N(int s, double wave, int layers) => GenNoise.Fbm(s, x / wave, y / wave, z / wave, layers);
                    if (sea[i])
                    {
                        h = -1.5 - 34 * (1 - 1 / (1 + d / 420)) - 5 * Math.Min(1, d / 200) * (1 + N(floor, 500, 3));
                        p.height[i] = WorldPlan.Quantise(Math.Min(-.5, h)); continue;
                    }
                    double inland = Smooth(0, 320, d);
                    h = 24 * (1 - 1 / (1 + d / 380));
                    // Plains, rolling hills and plateaus are different country, not one noise everywhere.
                    double kind = N(character, 1300, 2);
                    h += inland * (2.5 + (5 + 44 * rough) * Smooth(-.08, .42, kind)) * Clamp01(.45 + N(hill, 430, 4));
                    h += 30 * inland * Smooth(.2, .27, N(plateau, 1500, 4)) * Smooth(.1, -.25, kind);
                    h += 17 * Smooth(.12, .34, N(cliff, 900, 2)) * Smooth(4, 42, d);
                    h += (.6 + 2 * rough) * inland * N(detail, 90, 2);

                    double m = 0;
                    if (mountains > 0)
                    {
                        // Ranges follow the long lines where a noise passes zero, inside belts; that joins peaks up instead of scattering them.
                        double line = Math.Abs(GenNoise.Fbm(range, x / apart, y / apart, z / apart, 3)), inside = Smooth(.33 - .5 * mountains, .48 - .5 * mountains, GenNoise.Fbm(belt, x / apart * .55, y / apart * .55, z / apart * .55, 2));
                        m = Math.Max(0, 1 - line / width) * inside * Math.Min(1, .15 + d / 300);
                        if (m > 0) h += peak * m * (1.5 - .35 * m) * (.66 + .42 * GenNoise.Ridged(crag, x / 420, y / 420, z / 420, 4));
                    }
                    // The same trick gives winding, joined-up valleys that gather rivers. They fade out inside mountains.
                    h *= 1 - .55 * (1 - Smooth(.02, .3, m)) * (1 - Smooth(0, .17, Math.Abs(N(valley, 1150, 4))));
                    p.height[i] = WorldPlan.Quantise(Math.Max(.5, h));
                }
            });
        }
    }
}
