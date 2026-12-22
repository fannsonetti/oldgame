using System;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>
    /// Landforms and bedrock. Writes height, rock and landform from <see cref="WorldPlan.lift"/>. Noise only says what kind of country lies
    /// where and what it is built of: plains, hills, tables, scarps, ranges. Running water then cuts it (<see cref="TerrainErosion"/>), which
    /// gives valleys that join up and reach the sea, spurs between them and passes above. Last, each rock shapes what is left.
    /// </summary>
    static class TerrainStage
    {
        // Feature streams, 1100 to 1199. Append only: a new number leaves the old features where they were.
        const int Country = 1100, Range = 1101, RangeBelt = 1102, Pass = 1103, Hill = 1104, Crest = 1105, Table = 1106, Ramp = 1107, Scarp = 1108, Strata = 1109, Volcanic = 1110, Highland = 1111,
            Dome = 1112, CliffCoast = 1113, Bedding = 1114, Hollow = 1115, Cone = 1116, Wobble = 1117, Tall = 1118, Shelf = 1120, Slope = 1122, Floor = 1123, SeaRidge = 1126, Trench = 1127, TrenchBelt = 1128, Crag = 1129;
        internal const int Uneven = 1130; const int Knoll = 1131;

        public static void Run(WorldPlan p, CancellationToken cancel)
        {
            var land = new Ground(p); land.Compose(cancel); land.Cones();
            TerrainErosion.Run(p, land.h, land.soft, land.ranges, cancel);
            land.Finish(cancel); TerrainForms.Run(p, cancel);
        }

        sealed class Ground
        {
            readonly WorldPlan p; readonly double globe, rough, wide;
            /// <summary>Metres above the sea, how easily water cuts, and how strongly bedding shows as steps.</summary>
            public readonly double[] h; public readonly float[] soft; readonly float[] steps;
            /// <summary>0 in open country to 1 on the crest of a range or a volcano.</summary>
            public readonly float[] ranges;
            public Ground(WorldPlan plan)
            {
                p = plan; globe = p.Globe; rough = p.Settings.roughness / 100.0; wide = Math.Min(1200, globe * .95);
                h = new double[p.Cells]; soft = new float[p.Cells]; steps = new float[p.Cells]; ranges = new float[p.Cells];
            }

            int S(int k) => GenNoise.Stream(p.Seed, k);

            public void Compose(CancellationToken cancel)
            {
                int country = S(Country), range = S(Range), belt = S(RangeBelt), pass = S(Pass), hill = S(Hill), crest = S(Crest), table = S(Table), ramp = S(Ramp), scarp = S(Scarp), strata = S(Strata), volcanic = S(Volcanic),
                    highland = S(Highland), dome = S(Dome), cliff = S(CliffCoast), wobble = S(Wobble), tall = S(Tall), knoll = S(Knoll);
                double mountains = p.Settings.mountains / 100.0, peak = (110 + 160 * mountains) * Math.Min(1.15, .8 + globe / 9000), apart = Math.Max(480, Math.Min(1700, globe * .6)), width = 330 / apart, relief = .15 + 1.1 * rough, stand = .3 + .95 * rough;
                Rows(p.Rows, cancel, row =>
                {
                    for (int i = row * p.N; i < (row + 1) * p.N; i++)
                    {
                        double x = p.dirX[i] * globe, y = p.dirY[i] * globe, z = p.dirZ[i] * globe, d = p.ShoreMetres(i);
                        double N(int s, double wave, int layers) => GenNoise.Fbm(s, x / wave, y / wave, z / wave, layers);
                        if (p.lift[i] < 0) { h[i] = SeaFloor(N, d); continue; }
                        double worn = 1 - .45 * Smooth(.75, .93, Math.Abs(p.dirZ[i])); // old ice has ground the poles down
                        double inland = Smooth(10, 190, d), heart = Smooth(0, 52, p.lift[i]), kind = N(country, wide, 2) + .01 + .14 * mountains * heart, calm = Smooth(.12, -.08, kind), high = Smooth(-.02, .28, kind);

                        // Ranges follow long lines inside belts. Along the line the crest rises to summits and sinks to passes.
                        double m = 0, line = 1;
                        if (mountains > 0)
                        {
                            double inside = Smooth(.4 - .42 * mountains, .57 - .42 * mountains, GenNoise.Fbm(belt, x / apart * .5, y / apart * .5, z / apart * .5, 3) + .1 * heart) * Math.Min(1, .1 + d / 330);
                            line = Math.Abs(GenNoise.Fbm(range, x / apart, y / apart, z / apart, 4)); m = Math.Max(0, 1 - line / width) * inside;
                        }

                        // Bedrock in provinces some hundred metres to a kilometre wide. Weights fade across borders, so shapes do too.
                        double shake = .05 * N(wobble, 120, 2), layer = N(strata, wide * .8, 2) + shake, old = N(highland, wide * .9, 2) + shake, fire = Math.Abs(N(volcanic, wide * 1.5, 2)) + shake * .6 + .06;
                        double basalt = Smooth(.105, .075, fire) * (1 - Smooth(.45, .7, m)), granite = Math.Max(Smooth(.3, .46, m), Smooth(.2, .28, old)) * (1 - basalt);
                        double bedded = Math.Max(Smooth(-.12, -.02, kind), Smooth(.04, .16, m)) * (1 - basalt) * (1 - granite), sand = bedded * Smooth(-.03, .03, layer), lime = bedded - sand, loose = 1 - basalt - granite - bedded;
                        p.rock[i] = (byte)(basalt > .5 ? Rock.Basalt : granite > .5 ? Rock.Granite : loose > Math.Max(sand, lime) ? Rock.Sediment : sand >= lime ? Rock.Sandstone : Rock.Limestone);

                        double v = .6 + 12 * (1 - 1 / (1 + d / 260)) + 13 * heart * inland;
                        // Knolls and dips to hide behind, less in the plains.
                        double lump = N(knoll, 105, 2); v += inland * (relief * (1 - .55 * calm) * 5 + 26 * m) * lump;
                        // Tables: irregular outlines, sheer in some places and a walkable ramp in others.
                        double gentle = Smooth(.06, .26, N(ramp, 260, 2)), firm = Math.Max(basalt, Math.Max(sand, .8 * lime)), edge = N(table, wide * .55, 4) + .1 * firm;
                        double top = Smooth(.09 - .15 * gentle, .12 + .13 * gentle, edge) * (.25 + .75 * firm) * (1 - calm * .75) * (1 - .8 * granite);
                        v += inland * stand * worn * top * (30 + 34 * N(tall, 600, 2));
                        // Hills of a few hundred metres, and long low ridge lines with saddles in them.
                        double roll = N(hill, 290, 2), back = Math.Max(0, 1 - Math.Abs(N(crest, 430, 3)) / .2);
                        v += inland * relief * (1 - .8 * top) * ((6 + 24 * high * (1 - .4 * bedded)) * (roll + .25) + 34 * high * back * back * Clamp01(.5 + 1.6 * N(crest + 7, 330, 2)));
                        // Scarps: a long gentle back that breaks off along a line.
                        double tilt = N(scarp, wide * .75, 4) + .02, face = .03 + .16 * gentle;
                        double cuesta = tilt < 0 ? Smooth(-.42, 0, tilt) : Smooth(face, 0, tilt);
                        v += inland * stand * worn * cuesta * cuesta * (.35 + .65 * bedded) * (1 - top) * (1 - .9 * calm) * (1 - Smooth(.1, .4, m)) * Math.Max(0, 34 + 46 * N(tall + 3, 420, 2));
                        // Old granite stands in rounded domes.
                        if (granite > 0) { double b = Clamp01((N(dome, 175, 2) - .02) / .4); v += inland * granite * relief * 26 * b * (2 - b); }
                        // Foothills climb in steps before the slope to the crest.
                        if (m > 0) v += peak * worn * (.13 * Smooth(.02, .14, m + .12 * roll * (1 - m)) + .15 * Smooth(.24, .36, m + .14 * roll) + .72 * m * m) * (.8 + .75 * N(pass, 330, 3));
                        // Hard rock and high ground meet the sea in cliffs and headlands, the rest shelves gently.
                        double hard = .95 * granite + basalt + .85 * lime + .6 * sand, bold = Smooth(.1, .32, N(cliff, 520, 3) + .34 * hard - .06 + .25 * m - .2 * calm);
                        v += bold * worn * (7 + 12 * hard) * (.7 + .5 * rough) * Smooth(2, 24, d);
                        h[i] = Math.Max(.5, v); ranges[i] = (float)m; soft[i] = (float)((1 + .55 * N(knoll + 5, 70, 1)) * (1.3 * loose + .95 * sand + .75 * lime + .62 * granite + .62 * basalt)); // patchy, so that streams bend
                        steps[i] = (float)((sand + .55 * lime + .9 * basalt) * Clamp01(.4 + rough) * Smooth(20, 90, d) * (1 - Smooth(.35, .6, m) * .6));
                    }
                });
            }

            /// <summary>A shelf of changing width, then the slope down, sheer in places, then the deep with its ridges and trenches.</summary>
            double SeaFloor(Func<int, double, int, double> N, double d)
            {
                int shelf = S(Shelf), slope = S(Slope), floor = S(Floor);
                double wideShelf = 30 + 160 * Smooth(-.35, .45, N(shelf, 1300, 4)), fall = 40 + 220 * Smooth(-.3, .35, N(slope, 1100, 3)); d *= 1 + .9 * N(shelf + 1, 420, 4); // or shelves would ring islands like ripples
                double edge = Math.Min(1, d / wideShelf), deep = Smooth(0, 1, (d - wideShelf) / fall), v = -1.5 - 11 * edge * (1 + .5 * N(floor, 300, 3));
                if (deep > 0)
                {
                    // Long ridges and trenches lie along the lines where a noise passes zero. Trenches keep to their own belts.
                    double up = Math.Max(0, 1 - Math.Abs(N(S(SeaRidge), 2100, 4)) / .075), down = Math.Max(0, 1 - Math.Abs(N(S(Trench), 2500, 3)) / .045) * Smooth(0, .16, N(S(TrenchBelt), 2300, 2));
                    v += deep * (24 * up * up * (1 - down) * (.7 + .5 * N(S(Crag), 260, 3)) - 52 * Smooth(0, .8, down) - 44 - 14 * N(floor + 1, 1000, 4) - 4 * N(floor + 2, 160, 3));
                }
                return Math.Max(-PlanetLand.Deepest, Math.Min(-.5, v));
            }

            /// <summary>A few volcanoes where the basalt is wide enough to hold them.</summary>
            public void Cones()
            {
                int cone = S(Cone), tries = p.Cells / 400;
                for (int k = 0; k < tries; k++)
                {
                    int c = (int)(GenNoise.Hash(cone, k, 0) % (uint)p.Cells); if (p.lift[c] < 0 || p.rock[c] != (byte)Rock.Basalt || p.ShoreMetres(c) < 110) continue;
                    double reach = 110 + 90 * GenNoise.Unit(cone, k, 1), tall = reach * (.38 + .14 * GenNoise.Unit(cone, k, 2)); int r = (int)(reach / WorldPlan.Cell) + 1; bool alone = true;
                    for (int dz = -2 * r; dz <= 2 * r && alone; dz += 2) for (int dx = -2 * r; dx <= 2 * r; dx += 2) if (steps[p.Step(c, dx, dz)] < 0) { alone = false; break; }
                    if (!alone) continue;
                    for (int dz = -r; dz <= r; dz++)
                        for (int dx = -r; dx <= r; dx++)
                        {
                            int j = p.Step(c, dx, dz); if (p.lift[j] < 0) continue;
                            double wander = 1 + .25 * GenNoise.Fbm(cone, p.dirX[j] * globe / 90, p.dirY[j] * globe / 90, p.dirZ[j] * globe / 90, 2), t = 1 - Math.Sqrt(dx * dx + dz * dz) * WorldPlan.Cell / reach * wander; if (t <= 0) continue;
                            // Concave flanks, and a shallow bowl on top that water has already breached.
                            h[j] += tall * (t < .8 ? t * (.45 + .55 * t / .8) : .8 - .9 * (t - .8)); steps[j] = -1; soft[j] = .5f; ranges[j] = 1; p.rock[j] = (byte)Rock.Basalt;
                        }
                }
            }

            public void Finish(CancellationToken cancel)
            {
                int bedding = S(Bedding), hollow = S(Hollow);
                Rows(p.Rows, cancel, row =>
                {
                    for (int i = row * p.N; i < (row + 1) * p.N; i++)
                    {
                        if (p.lift[i] >= 0)
                        {
                            double x = p.dirX[i] * globe, y = p.dirY[i] * globe, z = p.dirZ[i] * globe, v = h[i];
                            if (steps[i] > 0)
                            {
                                // Beds of unequal thickness, slightly tilted: the ground lies flat on a hard one and drops off its edge.
                                // Every height maps to a higher one, so water still finds its way out.
                                double thick = p.rock[i] == (byte)Rock.Basalt ? 17 : 12, lean = 14 * GenNoise.Fbm(bedding, x / 700, y / 700, z / 700, 2), at = (v + lean) / thick, bed = Math.Floor(at), t = at - bed;
                                v += steps[i] * (Smooth(.3, .82, t) - t) * thick * .85;
                            }
                            // Here and there a wide shallow bowl in the plains can hold a lake.
                            double bowl = GenNoise.Fbm(hollow, x / 380, y / 380, z / 380, 2) - .27;
                            if (bowl > 0 && v < 32) v -= Math.Min(6, bowl * 60) * Smooth(60, 160, p.ShoreMetres(i)) * Smooth(32, 22, v);
                            h[i] = Math.Max(.5, v);
                        }
                        p.height[i] = WorldPlan.Quantise(h[i]);
                    }
                });
            }
        }
    }
}
