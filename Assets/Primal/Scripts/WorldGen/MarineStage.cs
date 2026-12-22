using System;
using System.Threading;
using UnityEngine;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>Where one marine biome likes to be. A place takes the rule that it strays from least, as with <see cref="BiomeRule"/>.</summary>
    public sealed class MarineRule
    {
        public string name;
        /// <summary>On maps.</summary>
        public Color color;
        /// <summary>Water temperature 0..1, depth in metres, slope in degrees, and sea bed from sand (0) to rock (1).</summary>
        public double tempMin, tempMax, shallowest, deepest, slopeMin, slopeMax, rockMin, rockMax;
        /// <summary>Least sunlight at the bottom, 0..1.</summary>
        public double light;
        public double weight;

        internal double Score(double temp, double depth, double slope, double rock, double sun) =>
            weight - 4 * (Over(temp, tempMin, tempMax) + Math.Max(0, light - sun)) - 2.5 * Over(rock, rockMin, rockMax) - Over(depth, shallowest, deepest) / 12 - Over(slope, slopeMin, slopeMax) / 12;

        static double Over(double v, double min, double max) => v < min ? min - v : v > max ? v - max : 0;
    }

    /// <summary>The generator's marine biomes. A new one is a new row; append only, since <see cref="WorldPlan.marine"/> holds row numbers.</summary>
    public static class MarineRules
    {
        static MarineRule R(string name, float r, float g, float b, double tempMin, double tempMax, double shallowest, double deepest, double slopeMin, double slopeMax, double rockMin, double rockMax, double light, double weight) =>
            new MarineRule { name = name, color = new Color(r, g, b), tempMin = tempMin, tempMax = tempMax, shallowest = shallowest, deepest = deepest, slopeMin = slopeMin, slopeMax = slopeMax, rockMin = rockMin, rockMax = rockMax, light = light, weight = weight };

        public static readonly MarineRule[] All =
        {
            //                                       temperature  depth      slope    rock     light weight
            R("Sandy Shallows",     .45f, .66f, .66f,  .15, 1,     0, 12,     0, 12,   0, .5,   .3,   .9),
            R("Seagrass Meadow",    .25f, .60f, .42f,  .35, .95,   2, 12,     0, 10,   0, .42,  .4,   1.0),
            R("Coral Reef",         .88f, .48f, .46f,  .70, 1,     1, 12,     0, 30,   .7, 1,   .45,  1.05),
            R("Kelp Forest",        .40f, .46f, .16f,  .16, .50,   4, 16,     0, 30,   .7, 1,   .35,  1.05),
            R("Rocky Reef",         .36f, .42f, .45f,  .12, 1,     2, 24,     4, 40,   .55, 1,  .2,   .9),
            R("Continental Shelf",  .22f, .44f, .55f,  .12, 1,     10, 26,    0, 14,   0, 1,    0,    .9),
            R("Underwater Cliff",   .30f, .28f, .36f,  0, 1,       8, 90,     24, 90,  0, 1,    0,    1.1),
            R("Continental Slope",  .14f, .31f, .46f,  0, 1,       22, 48,    4, 26,   0, 1,    0,    .95),
            R("Abyssal Plain",      .07f, .18f, .34f,  0, 1,       44, 74,    0, 12,   0, 1,    0,    .95),
            R("Ocean Ridge",        .40f, .34f, .46f,  0, 1,       26, 46,    0, 14,   0, 1,    0,    .85),
            R("Trench",             .03f, .06f, .16f,  0, 1,       76, 200,   0, 60,   0, 1,    0,    1.0),
            R("Polar Shallows",     .56f, .72f, .78f,  0, .14,     0, 26,     0, 40,   0, 1,    0,    1.05),
            R("Polar Deep",         .28f, .42f, .54f,  0, .1,      40, 80,    0, 24,   0, 1,    0,    .98),
        };
    }

    /// <summary>Sea ice and marine biomes of a Procedural planet, from water temperature, depth, slope, sea bed and sunlight.</summary>
    static class MarineStage
    {
        const int Floe = 150, Bed = 151, Patch = 152;

        public static void Run(WorldPlan p, CancellationToken cancel)
        {
            bool made = p.ice != null; if (!made) p.ice = new byte[p.Cells]; p.marine = new byte[p.Cells]; int floe = GenNoise.Stream(p.Seed, Floe), bed = GenNoise.Stream(p.Seed, Bed), patch = GenNoise.Stream(p.Seed, Patch); double globe = p.Globe;
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    p.marine[i] = WorldPlan.NoMarine; if (!p.IsSea(i)) continue;
                    double x = p.dirX[i] * globe, y = p.dirY[i] * globe, z = p.dirZ[i] * globe, t = p.temperature[i] / 255.0, depth = -p.Metres(i), slope = p.Slope(i);
                    // Ice reaches further where the sea is shallow and sheltered, so it clings to coasts and leaves open leads between.
                    double cold = .02 - t + .12 * GenNoise.Fbm(floe, x / 900, y / 900, z / 900, 5) + .035 * (1 - Smooth(0, 350, p.ShoreMetres(i)));
                    if (cold > 0 && !made) p.ice[i] = (byte)(1 + 254 * Clamp01(cold / .12));
                    double sun = (p.ice[i] != 0 ? .25 : 1) / (1 + depth * depth / 324), rock = Clamp01(.5 + .9 * GenNoise.Fbm(bed, x / 420, y / 420, z / 420, 3) + slope / 60 + (made ? Shore(p, i) : 0)), best = double.MinValue;
                    for (int k = 0; k < MarineRules.All.Length; k++)
                    {
                        // Each kind has a pattern of its own, which gathers it into colonies and meadows with clearings between.
                        double score = MarineRules.All[k].Score(t, depth, slope, rock, sun); if (score < best - .2) continue;
                        score += .18 * GenNoise.Fbm(patch + k * 31, x / 210, y / 210, z / 210, 3); if (score > best) { best = score; p.marine[i] = (byte)k; }
                    }
                }
            });
            if (made) Smoothed(p, cancel);
        }

        /// <summary>How the nearest shore changes the sea bed of an overworld planet: beaches and river mouths run on as sand, cliffs and headlands as rock, fading over a hundred metres.</summary>
        static double Shore(WorldPlan p, int i)
        {
            double d = p.ShoreMetres(i); if (d > 110) return 0; int r = (int)(d / WorldPlan.Cell + .5), hard = 0, soft = 0;
            for (int ring = Math.Max(1, r); ring <= r + 1; ring++)
                for (int k = 0; k < 9; k++)
                {
                    if (k == 4) continue; int j = p.Step(i, (k % 3 - 1) * ring, (k / 3 - 1) * ring); if (p.IsSea(j)) continue; var c = (Coast)p.coast[j];
                    if (c == Coast.Cliff || c == Coast.Rocky) hard++; else if (c == Coast.Sand || c == Coast.Wetland || p.river[j] != 0) soft++;
                }
            return hard + soft == 0 ? 0 : .24 * (hard - 1.5 * soft) / (hard + soft) * (1 - Smooth(45, 110, d));
        }

        /// <summary>A cell joins the bed that most of its neighbours have, so that no reef or meadow is a single square.</summary>
        static void Smoothed(WorldPlan p, CancellationToken cancel)
        {
            var from = p.marine; var to = new byte[p.Cells];
            Rows(p.Rows, cancel, row =>
            {
                Span<int> count = stackalloc int[MarineRules.All.Length];
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    byte own = to[i] = from[i]; if (own == WorldPlan.NoMarine) continue; count.Clear(); count[own] = 1;
                    for (int k = 0; k < 9; k++) { byte b = from[p.Step(i, k % 3 - 1, k / 3 - 1)]; if (b != WorldPlan.NoMarine) count[b]++; }
                    int best = own; for (int k = 0; k < count.Length; k++) if (count[k] > count[best]) best = k; to[i] = (byte)best;
                }
            });
            p.marine = to;
        }
    }
}
