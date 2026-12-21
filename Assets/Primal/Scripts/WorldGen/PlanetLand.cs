using System;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>
    /// The land and sea floor of a Procedural planet (<see cref="WorldSettings.Hybrid"/>). One elevation field on the sphere decides
    /// what is land; heights, ranges, shelves and trenches follow from it. <see cref="LandStage"/> is the older generator, kept as it
    /// was so that worlds made with it keep their land.
    /// </summary>
    static class PlanetLand
    {
        // Feature streams. Append only: a new number leaves the old features where they were.
        const int Continent = 120, Broad = 121, WarpX = 122, WarpY = 123, WarpZ = 124, Strait = 125, Facing = 126, FoldSea = 127, Arc = 128, Isle = 129,
            Range = 130, RangeBelt = 131, Crag = 132, Character = 133, Hill = 134, Plateau = 135, CliffCoast = 136, Detail = 137, Valley = 138, Spur = 139,
            Shelf = 140, Slope = 141, Floor = 142, Ridge = 143, Trench = 144, TrenchBelt = 145, Bench = 146, Cut = 147;

        /// <summary>Cells of the smallest sea without a way to the ocean, and of the smallest island.</summary>
        const int Pond = 300, Speck = 5;
        /// <summary>The deepest sea floor in metres.</summary>
        public const double Deepest = 115;

        public static void Run(WorldPlan p, CancellationToken cancel) { var field = Continents(p, out var sea, cancel); Heights(p, field, sea, p.Settings.sea, cancel); }

        /// <summary>Decides what is land and measures the way to the coast.</summary>
        internal static double[] Continents(WorldPlan p, out bool[] sea, CancellationToken cancel)
        {
            var field = new Field(p).Fill(cancel); double level = p.Settings.sea; Arcs(p, field, level, cancel);
            sea = new bool[p.Cells]; for (int i = 0; i < sea.Length; i++) sea[i] = field[i] < level; var wet = sea;
            var waters = Groups(p, i => wet[i], out var size); int pond = Math.Min(Pond, p.Cells / 100);
            for (int i = 0; i < sea.Length; i++) if (sea[i] && size[waters[i]] < pond) sea[i] = false; // hollows there may still turn into lakes
            var lands = Groups(p, i => !wet[i], out size); for (int i = 0; i < sea.Length; i++) if (!sea[i] && size[lands[i]] < Speck) sea[i] = true;
            cancel.ThrowIfCancellationRequested();

            var land = new bool[p.Cells]; for (int i = 0; i < land.Length; i++) land[i] = !sea[i];
            int[] toSea = Distance(p, sea), toLand = Distance(p, land);
            p.shore = new int[p.Cells]; for (int i = 0; i < sea.Length; i++) p.shore[i] = sea[i] ? toLand[i] : toSea[i];
            return field;
        }

        static double FoldRadius(WorldPlan p) => Math.Max(p.Settings.Habitats ? 128 : 270, Math.Min(800, p.Surface.Period * .09));

        // ------------------------------------------------------------------ continents
        /// <summary>The middle of the elevation field. The default sea level lies above it, so there is more sea than land.</summary>
        const double Average = 42;

        /// <summary>The elevation field, on the scale that the Sea Level setting is read on.</summary>
        sealed class Field
        {
            readonly WorldPlan p; readonly int seed, broad, warpX, warpY, warpZ, strait, fold, octaves; readonly double pitch, size, broken, gain, warp;
            // Rows of the turn from the globe to the noise.
            double ax = 1, ay, az, bx, by = 1, bz, cx, cy, cz = 1;

            public Field(WorldPlan plan)
            {
                p = plan; int S(int k) => GenNoise.Stream(p.Seed, k); var s = p.Settings;
                seed = S(Continent); broad = S(Broad); warpX = S(WarpX); warpY = S(WarpY); warpZ = S(WarpZ); strait = S(Strait); fold = S(FoldSea);
                pitch = s.continentScale / 20.0; // continent scale is in tenths and counts noise cells across the planet's diameter
                size = s.continentSize / 100.0; broken = s.fragmentation / 100.0; gain = .42 + .12 * broken; warp = .25 + .55 * broken;
                octaves = 3; for (double wave = p.Globe / pitch / 8; wave > 50 && octaves < 9; wave /= 2) octaves++; // down to coves of about 50 m
                Face();
            }

            /// <summary>Tries a few dozen ways to turn the noise and keeps the one with the deepest sea at its shallowest fold point.</summary>
            void Face()
            {
                int facing = GenNoise.Stream(p.Seed, Facing); double half = p.Surface.Half, ring = FoldRadius(p), best = 1e9; var keep = (ax, ay, az, bx, by, bz, cx, cy, cz);
                for (int t = 0; t < 64; t++)
                {
                    Turn(facing, t); double worst = -1e9;
                    for (int f = 0; f < 4; f++)
                    {
                        double sum = 0;
                        for (int k = 0; k < 4; k++) // half a turn goes all the way round a fold point
                        {
                            double r = k == 0 ? 0 : ring * 1.4, x = (f & 1) * half + (k == 1 ? r : k == 3 ? -r : 0), z = (f >> 1) * half + (k == 2 ? r : 0);
                            var d = p.Surface.Direction(x, z); sum += Base(d.x, d.y, d.z, 3);
                        }
                        worst = Math.Max(worst, sum);
                    }
                    if (worst < best) { best = worst; keep = (ax, ay, az, bx, by, bz, cx, cy, cz); }
                }
                (ax, ay, az, bx, by, bz, cx, cy, cz) = keep;
            }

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
                double wx = GenNoise.Fbm(warpX, x * 1.4, y * 1.4, z * 1.4, 4) * warp, wy = GenNoise.Fbm(warpY, x * 1.4, y * 1.4, z * 1.4, 4) * warp, wz = GenNoise.Fbm(warpZ, x * 1.4, y * 1.4, z * 1.4, 4) * warp;
                double v = GenNoise.Fbm(seed, x + wx, y + wy, z + wz, layers, gain);
                // Continent size gathers land into fewer, wider masses. It leaves their number of features to continent scale and the share of land to sea level.
                v = (v + size * GenNoise.Fbm(broad, x * .6 + wx * .5, y * .6 + wy * .5, z * .6 + wz * .5, 2)) / Math.Sqrt(1 + size * size);
                // Winding channels where another noise passes zero break continents apart.
                if (broken > 0) v -= broken * .22 * (1 - Smooth(0, .13, Math.Abs(GenNoise.Fbm(strait, x * 1.1 + wy, y * 1.1 + wz, z * 1.1 + wx, 4))));
                return v;
            }

            public double[] Fill(CancellationToken cancel)
            {
                var v = new double[p.Cells];
                Rows(p.Rows, cancel, row => { for (int i = row * p.N; i < (row + 1) * p.N; i++) v[i] = Base(p.dirX[i], p.dirY[i], p.dirZ[i], octaves); });
                double mean = 0; foreach (double one in v) mean += one; mean /= v.Length;
                double ring = FoldRadius(p), half = p.Surface.Half;
                Rows(p.Rows, cancel, row =>
                {
                    for (int i = row * p.N; i < (row + 1) * p.N; i++)
                    {
                        v[i] = Average + 100 * (v[i] - .6 * mean); // most of the seed's own lean is taken out, so no seed drowns, yet some have more land than others
                        var (x, z) = p.Centre(i); double fx = x - half * Math.Floor(x / half + .5), fz = z - half * Math.Floor(z / half + .5), r = Math.Sqrt(fx * fx + fz * fz); if (r >= ring * 2.2) continue;
                        double wander = r * (1 + .45 * GenNoise.Fbm(fold, p.dirX[i] * 9, p.dirY[i] * 9, p.dirZ[i] * 9, 3));
                        v[i] -= 90 * (1 - Smooth(.5 * ring, 2 * ring, wander)); if (r < .62 * ring) v[i] -= 1000;
                    }
                });
                return v;
            }
        }

        /// <summary>Island arcs: where a noise passes zero in open water, its line rises in peaks.</summary>
        static void Arcs(WorldPlan p, double[] field, double level, CancellationToken cancel)
        {
            int arc = GenNoise.Stream(p.Seed, Arc), isle = GenNoise.Stream(p.Seed, Isle); double many = p.Settings.islands / 100.0, fine = p.Globe / 300; if (many <= 0) return;
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    if (field[i] >= level || field[i] < -20) continue;
                    double x = p.dirX[i], y = p.dirY[i], z = p.dirZ[i], line = Math.Abs(GenNoise.Fbm(arc, x * 1.7, y * 1.7, z * 1.7, 3)); if (line > .09) continue;
                    double rise = GenNoise.Fbm(isle, x * fine, y * fine, z * fine, 5) - (.42 - .3 * many) - line * 3; if (rise > 0) field[i] = level + Math.Min(6, rise * 30);
                }
            });
        }

        // ------------------------------------------------------------------ height and depth
        internal static void Heights(WorldPlan p, double[] field, bool[] sea, double level, CancellationToken cancel)
        {
            int S(int k) => GenNoise.Stream(p.Seed, k);
            int bench = S(Bench), cut = S(Cut);
            int range = S(Range), belt = S(RangeBelt), crag = S(Crag), character = S(Character), hill = S(Hill), plateau = S(Plateau), cliff = S(CliffCoast), detail = S(Detail), valley = S(Valley), spur = S(Spur);
            int shelf = S(Shelf), slope = S(Slope), floor = S(Floor), ridge = S(Ridge), trench = S(Trench), trenchBelt = S(TrenchBelt);
            double globe = p.Globe, rough = p.Settings.roughness / 100.0, mountains = p.Settings.mountains / 100.0;
            double peak = (110 + 130 * mountains) * Math.Min(1.15, .8 + globe / 9000), apart = Math.Max(600, Math.Min(1900, globe * .6)), width = 320 / apart;
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    double x = p.dirX[i] * globe, y = p.dirY[i] * globe, z = p.dirZ[i] * globe, d = p.ShoreMetres(i), h;
                    double N(int s, double wave, int layers) => GenNoise.Fbm(s, x / wave, y / wave, z / wave, layers);
                    if (sea[i])
                    {
                        // A shelf of changing width, then the slope down, sheer in places, then the deep.
                        double wide = 30 + 160 * Smooth(-.35, .45, N(shelf, 1300, 4)), fall = 40 + 220 * Smooth(-.3, .35, N(slope, 1100, 3)); d *= 1 + .9 * N(shelf + 1, 420, 4); // or shelves would ring islands like ripples
                        double edge = Math.Min(1, d / wide), deep = Smooth(0, 1, (d - wide) / fall);
                        h = -1.5 - 11 * edge * (1 + .5 * N(floor, 300, 3)) - deep * (44 + 14 * N(floor + 1, 1000, 4) + 4 * N(floor + 2, 160, 3));
                        if (deep > 0)
                        {
                            // Long ridges and trenches, again along the lines where a noise passes zero. Trenches keep to their own belts.
                            double up = Math.Max(0, 1 - Math.Abs(N(ridge, 2100, 4)) / .075), down = Math.Max(0, 1 - Math.Abs(N(trench, 2500, 3)) / .045) * Smooth(0, .16, N(trenchBelt, 2300, 2));
                            h += deep * (24 * up * up * (1 - down) * (.7 + .5 * N(crag, 260, 3)) - 52 * Smooth(0, .8, down));
                        }
                        p.height[i] = WorldPlan.Quantise(Math.Max(-Deepest, Math.Min(-.5, h))); continue;
                    }
                    double inland = Smooth(0, 320, d), heart = Smooth(0, 30, field[i] - level);
                    h = 22 * (1 - 1 / (1 + d / 380)) + 26 * heart * inland;
                    // Plains, rolling hills and plateaus are different country, not one noise everywhere.
                    double kind = N(character, 1300, 2);
                    h += inland * (2.5 + (5 + 44 * rough) * Smooth(-.08, .42, kind)) * Clamp01(.45 + N(hill, 430, 4));
                    h += 30 * inland * Smooth(.2, .27, N(plateau, 1500, 4)) * Smooth(.1, -.25, kind);
                    h += 17 * Smooth(.12, .34, N(cliff, 900, 2)) * Smooth(4, 42, d);
                    h += (.6 + 2 * rough) * inland * N(detail, 90, 2);

                    double m = 0;
                    if (mountains > 0)
                    {
                        // Ranges follow long lines inside belts, highest along the middle, with lower spurs beside them.
                        double inside = Smooth(.35 - .42 * mountains, .55 - .42 * mountains, GenNoise.Fbm(belt, x / apart * .5, y / apart * .5, z / apart * .5, 3)) * Math.Min(1, .12 + d / 340);
                        double line = Math.Abs(GenNoise.Fbm(range, x / apart, y / apart, z / apart, 4)), side = Math.Abs(N(spur, apart * .45, 3));
                        m = Math.Max(Math.Max(0, 1 - line / width), .55 * Math.Max(0, 1 - side / (width * 1.3)) * Math.Max(0, 1 - line / (width * 3))) * inside;
                        m *= .3 + .7 * m; // wide foothills, steep only towards the crest
                        if (m > 0) h += peak * m * (1.5 - .35 * m) * (.66 + .42 * GenNoise.Ridged(crag, x / 420, y / 420, z / 420, 4));
                    }
                    // The same trick gives winding, joined-up valleys that gather rivers. They fade out inside mountains.
                    h *= 1 - .55 * (1 - Smooth(.02, .3, m)) * (1 - Smooth(0, .17, Math.Abs(N(valley, 1150, 4))));
                    // Sculpt before drainage. Wide flat shoulders alternate with narrow cuts that can carry headwaters.
                    if (p.Settings.Habitats && d > 24)
                    {
                        double relief = Smooth(24, 105, d) * (.35 + rough) * (1 - Smooth(.1, .55, m));
                        double shelfField = N(bench, 230, 2), seam = Math.Abs(N(cut, 315, 2));
                        double table = Smooth(.11, .28, shelfField), highland = Smooth(-.16, .22, kind);
                        double rolls = (5 + highland * 6) * N(hill, 145, 2) * (1 - table);
                        double ravine = (1 - Smooth(.012, .14, seam)) * highland * Math.Min(21, h * .62);
                        h += relief * (rolls + table * 16 - ravine);
                    }
                    p.height[i] = WorldPlan.Quantise(Math.Max(.5, h));
                }
            });
        }
    }
}
