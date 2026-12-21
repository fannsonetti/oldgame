using System;
using System.Collections.Generic;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>
    /// Continents, islands, bays and inland seas. Writes <see cref="WorldPlan.lift"/> and the distance to the coast. One elevation field on
    /// the sphere, folded by other noise into capes and gulfs, is cut at the height that gives the share of land asked for.
    /// </summary>
    static class ContinentStage
    {
        // Feature streams. Append only: a new number leaves the old features where they were.
        const int Shape = 1000, Broad = 1001, WarpX = 1002, WarpY = 1003, WarpZ = 1004, Strait = 1005, Facing = 1006, FoldSea = 1007, Arc = 1008, Isle = 1009, Coastline = 1010, Lean = 1011;

        /// <summary>Cells of the smallest sea without a way to the ocean, of the smallest island, and of ground that players can start on (a quarter of a square kilometre).</summary>
        const int Pond = 400, Speck = 24, Home = 1000;
        /// <summary>Metres of lift for one unit of the noise.</summary>
        const double Scale = 100;

        public static void Run(WorldPlan p, CancellationToken cancel)
        {
            var field = new Field(p).Fill(out var gulf, cancel); var sorted = (double[])field.Clone(); Array.Sort(sorted);
            double share = LandShare(p.Settings.sea) * (.92 + .16 * GenNoise.Unit(GenNoise.Stream(p.Seed, Lean), 0, 0)), level; bool[] sea; double[] raised; int home = Math.Min(Home, p.Cells / 24);
            for (int pass = 0; ; pass++, share *= 1.25) // a drowned planet gets more land until one of its islands can hold a camp
            {
                cancel.ThrowIfCancellationRequested();
                level = sorted[(int)((1 - Math.Min(.9, share)) * (p.Cells - 1))]; if (Cut(p, raised = Arcs(p, field, level, cancel), gulf, level, out sea) >= home || pass == 6) break;
            }
            var land = new bool[p.Cells]; for (int i = 0; i < land.Length; i++) land[i] = !sea[i];
            int[] toSea = Distance(p, sea), toLand = Distance(p, land); p.shore = new int[p.Cells]; p.lift = new double[p.Cells];
            var soft = new float[p.Cells]; for (int i = 0; i < soft.Length; i++) soft[i] = (float)((raised[i] - level) * Scale); foreach (int reach in new[] { 1, 2, 3, 4 }) soft = Blur(p, soft, reach, cancel);
            for (int i = 0; i < sea.Length; i++)
            {
                // The way to the coast keeps a filled pond above the water and a removed speck below it, without a step at either, and brings the lift down to nothing at every coast.
                p.shore[i] = sea[i] ? toLand[i] : toSea[i]; double d = p.ShoreMetres(i), least = 9 * d / (d + 220), v = soft[i] * Smooth(0, 110, d);
                p.lift[i] = sea[i] ? -Wider(-v, least) : Wider(v, least);
            }
        }

        /// <summary>The larger of two, without a crease where they cross.</summary>
        static double Wider(double a, double b) { double d = a - b, k = Math.Min(2, b); return .5 * (a + b + Math.Sqrt(d * d + k * k)); }

        /// <summary>Share of land for the Sea Level setting, 0..1.</summary>
        static double LandShare(int sea)
        {
            int[] at = { 15, 20, 35, 48, 60, 75, 80 }; double[] land = { .73, .67, .47, .31, .18, .08, .06 }; int k = 1; while (k < at.Length - 1 && sea > at[k]) k++;
            return land[k - 1] + (land[k] - land[k - 1]) * Clamp01((sea - at[k - 1]) / (double)(at[k] - at[k - 1]));
        }

        /// <summary>Floods what lies below the level, and clears ponds and specks. Returns the cells of the largest landmass.</summary>
        static int Cut(WorldPlan p, double[] field, bool[] gulf, double level, out bool[] sea)
        {
            var wet = new bool[p.Cells]; for (int i = 0; i < wet.Length; i++) wet[i] = gulf[i] || field[i] < level; int pond = Math.Min(Pond, p.Cells / 150), speck = Math.Max(Speck, Math.Min(130, p.Cells / 1300)), most = 0;
            var waters = Groups(p, i => wet[i], out List<int> size); for (int i = 0; i < wet.Length; i++) if (wet[i] && size[waters[i]] < pond) wet[i] = false; // hollows there may still turn into lakes
            var lands = Groups(p, i => !wet[i], out size); for (int i = 0; i < wet.Length; i++) if (!wet[i] && size[lands[i]] < speck) wet[i] = true;
            foreach (int one in size) most = Math.Max(most, one); sea = wet; return most;
        }

        /// <summary>The field with island chains: where a noise passes zero in open water, its line rises in peaks. The sea floor climbs towards them.</summary>
        static double[] Arcs(WorldPlan p, double[] field, double level, CancellationToken cancel)
        {
            int arc = GenNoise.Stream(p.Seed, Arc), isle = GenNoise.Stream(p.Seed, Isle); double many = p.Settings.islands / 100.0, fine = Math.Max(3, p.Globe / 420); if (many <= 0) return field;
            var raised = new double[p.Cells];
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    raised[i] = field[i]; if (field[i] >= level) continue;
                    double x = p.dirX[i], y = p.dirY[i], z = p.dirZ[i], line = Math.Abs(GenNoise.Fbm(arc, x * 1.6, y * 1.6, z * 1.6, 3));
                    raised[i] = Math.Max(field[i], level + .7 * (GenNoise.Fbm(isle, x * fine, y * fine, z * fine, 3) - .40 + .42 * many - line * 3));
                }
            });
            return raised;
        }

        /// <summary>The mean of nine cells a few steps apart.</summary>
        internal static float[] Blur(WorldPlan p, float[] from, int reach, CancellationToken cancel)
        {
            var to = new float[p.Cells];
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++) { double sum = 0; for (int z = -1; z <= 1; z++) for (int x = -1; x <= 1; x++) sum += from[p.Step(i, x * reach, z * reach)]; to[i] = (float)(sum / 9); }
            });
            return to;
        }

        static double FoldRadius(WorldPlan p) => Math.Max(128, Math.Min(800, p.Surface.Period * .09));

        /// <summary>The elevation field.</summary>
        sealed class Field
        {
            readonly WorldPlan p; readonly int seed, broad, warpX, warpY, warpZ, strait, fold, coast, octaves; readonly double pitch, size, broken, warp;
            // Rows of the turn from the globe to the noise.
            double ax = 1, ay, az, bx, by = 1, bz, cx, cy, cz = 1;

            public Field(WorldPlan plan)
            {
                p = plan; int S(int k) => GenNoise.Stream(p.Seed, k); var s = p.Settings;
                seed = S(Shape); broad = S(Broad); warpX = S(WarpX); warpY = S(WarpY); warpZ = S(WarpZ); strait = S(Strait); fold = S(FoldSea); coast = S(Coastline);
                pitch = .25 + s.continentScale / 30.0; // noise cells along the planet's radius
                size = s.continentSize / 100.0; size *= .4 + 2 * size; broken = s.fragmentation / 100.0; warp = .22 + .26 * broken;
                octaves = 3; for (double wave = p.Globe / pitch / 8; wave > 60 && octaves < 9; wave /= 2) octaves++; // down to coves of about 60 m
                Face();
            }

            /// <summary>Tries many ways to turn the noise and keeps the one with the deepest sea at its shallowest fold point, so that hardly any sea has to be cut there.</summary>
            void Face()
            {
                int facing = GenNoise.Stream(p.Seed, Facing); double half = p.Surface.Half, ring = FoldRadius(p) * 1.4, best = 1e9; var keep = (ax, ay, az, bx, by, bz, cx, cy, cz);
                var at = new (double x, double y, double z)[16];
                for (int k = 0; k < 16; k++) { int f = k / 4, a = k % 4; at[k] = p.Surface.Direction((f & 1) * half + (a == 1 ? ring : a == 3 ? -ring : 0), (f >> 1) * half + (a == 2 ? ring : 0)); } // half a turn goes all the way round a fold point
                for (int t = 0; t < 160; t++)
                {
                    Turn(facing, t); double worst = -1e9;
                    for (int f = 0; f < 4; f++) { double sum = 0; for (int k = 0; k < 4; k++) { var d = at[f * 4 + k]; sum += Base(d.x, d.y, d.z, 3); } worst = Math.Max(worst, sum); }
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
                double wx = GenNoise.Fbm(warpX, x * 1.3, y * 1.3, z * 1.3, 3) * warp, wy = GenNoise.Fbm(warpY, x * 1.3, y * 1.3, z * 1.3, 3) * warp, wz = GenNoise.Fbm(warpZ, x * 1.3, y * 1.3, z * 1.3, 3) * warp;
                // Some coasts are smooth and some are full of coves: finer layers count for more in some regions than in others.
                double gain = .34 + .08 * broken + .12 * Smooth(-.25, .3, GenNoise.Fbm(coast, x * .9, y * .9, z * .9, 2));
                double v = GenNoise.Fbm(seed, x + wx, y + wy, z + wz, layers, gain);
                // Continent size gathers land into fewer, wider masses. It leaves the share of land alone.
                v = (v + size * GenNoise.Fbm(broad, x * .5 + wx * .5, y * .5 + wy * .5, z * .5 + wz * .5, 2)) / Math.Sqrt(1 + size * size);
                // Winding channels where another noise passes zero break continents apart.
                if (broken > 0) v -= broken * broken * broken * .34 * (1 - Smooth(0, .12, Math.Abs(GenNoise.Fbm(strait, x * .9 + wy, y * .9 + wz, z * .9 + wx, 3))));
                return v;
            }

            /// <summary>The field, and the ground around the fold points that is sea whatever it says.</summary>
            public double[] Fill(out bool[] gulf, CancellationToken cancel)
            {
                var v = new double[p.Cells]; var open = gulf = new bool[p.Cells]; double ring = FoldRadius(p), half = p.Surface.Half;
                Rows(p.Rows, cancel, row =>
                {
                    for (int i = row * p.N; i < (row + 1) * p.N; i++)
                    {
                        v[i] = Base(p.dirX[i], p.dirY[i], p.dirZ[i], octaves);
                        var (x, z) = p.Centre(i); double fx = x - half * Math.Floor(x / half + .5), fz = z - half * Math.Floor(z / half + .5), r = Math.Sqrt(fx * fx + fz * fz); if (r >= ring * 3.2) continue;
                        // The sea at a fold point has a wandering, sloping rim, so that it reads as a gulf and not as a hole.
                        double wander = r * (1 + .9 * GenNoise.Fbm(fold, p.dirX[i] * 5, p.dirY[i] * 5, p.dirZ[i] * 5, 5));
                        v[i] -= .7 * (1 - Smooth(.45 * ring, 2.4 * ring, wander)); open[i] = r < .62 * ring;
                    }
                });
                return v;
            }
        }
    }
}
