using System;
using System.Collections.Generic;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>Temperature, moisture and biomes, then the grassland where players arrive.</summary>
    static class ClimateStage
    {
        const int Warmth = 60, Border = 61, Dampness = 62;
        /// <summary>Cells of joined grassland a start needs: a fifth of a square kilometre.</summary>
        const int Meadow = 780;

        public static void Run(WorldPlan p, BiomeRule[] rules, CancellationToken cancel)
        {
            p.temperature = new byte[p.Cells]; p.moisture = new byte[p.Cells]; p.region = new byte[p.Cells];
            var fresh = Fresh(p); int seed = GenNoise.Stream(p.Seed, Warmth), damp = GenNoise.Stream(p.Seed, Dampness);
            double globe = p.Globe, warm = p.Settings.Hybrid ? .5 + p.Settings.temperatureOffset / 45.0 : p.Settings.temperature / 100.0; // 60 °C from coldest to hottest
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    double x = p.dirX[i] * globe, y = p.dirY[i] * globe, z = p.dirZ[i] * globe, s = p.dirZ[i];
                    double t = (p.Flat ? .56 - .3 * p.Latitude(i) : .95 - .98 * s * s) + (warm - .5) * .75 - Math.Max(0, p.Metres(i)) / 500 + (p.Flat ? .3 : p.Settings.Hybrid ? .26 : .12) * GenNoise.Fbm(seed, x / 1100, y / 1100, z / 1100, 3);
                    double m = p.rain[i] / 255.0 + .08 * GenNoise.Fbm(damp, x / 500, y / 500, z / 500, 2); if (fresh != null) m += .16 / (1 + fresh[i] * Unit * WorldPlan.Cell / 60);
                    p.temperature[i] = (byte)(Clamp01(t) * 255); p.moisture[i] = (byte)(Clamp01(m) * 255);
                }
            });
            for (int i = 0; i < p.Cells; i++) if (p.IsSea(i)) p.region[i] = WorldPlan.SeaRegion;
            Name(p, rules, cancel);
        }

        /// <summary>Distance from every cell to the nearest river or lake; null where a world has none.</summary>
        internal static int[] Fresh(WorldPlan p)
        {
            var wet = new bool[p.Cells]; bool any = false; for (int i = 0; i < wet.Length; i++) any |= wet[i] = p.water[i] != WorldPlan.Dry;
            return any ? Distance(p, wet) : null;
        }

        internal static void Name(WorldPlan p, BiomeRule[] rules, CancellationToken cancel)
        {
            int border = GenNoise.Stream(p.Seed, Border); double globe = p.Globe;
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    if (p.IsSea(i)) continue;
                    double t = p.temperature[i] / 255.0, m = p.moisture[i] / 255.0, h = p.Metres(i), slope = p.Slope(i), shore = p.ShoreMetres(i), best = double.MinValue;
                    // Borders wander a little, so that they are not contour lines of the climate.
                    double x = p.dirX[i] * globe / 260, y = p.dirY[i] * globe / 260, z = p.dirZ[i] * globe / 260; t += .035 * GenNoise.Fbm(border, x, y, z, 3); m += .05 * GenNoise.Fbm(border + 1, x, y, z, 3);
                    foreach (var rule in rules)
                    {
                        double score = rule.Score(t, m, h, slope, shore);
                        if (score > best) { best = score; p.region[i] = (byte)rule.paint; }
                    }
                }
            });
        }

        // ------------------------------------------------------------------ the start
        /// <summary>Picks gentle, low ground near fresh water on a large landmass, in grassland if there is a good meadow. If there is
        /// none, the climate around the best place is eased towards grassland.</summary>
        internal static void Arrive(WorldPlan p, BiomeRule[] rules, CancellationToken cancel)
        {
            var fresh = Fresh(p); var landmass = Groups(p, i => !p.IsSea(i), out var landSize); int most = 0; foreach (int size in landSize) most = Math.Max(most, size);
            for (int pass = 0; ; pass++)
            {
                cancel.ThrowIfCancellationRequested();
                var meadow = Groups(p, i => p.region[i] == Biomes.Grassland, out var meadowSize); int best = -1; double bestScore = double.MinValue; bool good = false;
                for (int i = 0; i < p.Cells; i++)
                {
                    if (p.IsSea(i) || p.water[i] != WorldPlan.Dry || landSize[landmass[i]] * 3 < most) continue;
                    double slope = p.Slope(i), shore = p.ShoreMetres(i), h = p.Metres(i), water = fresh == null ? 400 : fresh[i] * Unit * WorldPlan.Cell;
                    if (slope > 6 || shore < 60 || h > 90 || fresh != null && water > 420) continue;
                    bool here = meadow[i] >= 0 && meadowSize[meadow[i]] >= Meadow; if (good && !here) continue;
                    double score = -slope * 6 - Math.Abs(water - 90) * .15 - Math.Max(0, 200 - shore) * .2 - h * .2 - Math.Abs(p.temperature[i] / 255.0 - .55) * 120 - Math.Abs(p.moisture[i] / 255.0 - .48) * 120;
                    if (p.Settings.Habitats)
                    {
                        score -= Math.Max(0, water - 125) * .65 + Math.Max(0, 55 - water) * 1.4;
                        // Prefer a gentle building site with a rise visible across the clearing.
                        double rise = 0;
                        for (int z = -6; z <= 6; z += 6)
                            for (int x = -6; x <= 6; x += 6)
                                rise = Math.Max(rise, p.Metres(p.Step(i, x, z)) - h);
                        score += Math.Min(12, rise);
                    }
                    if (here && !good) { good = true; bestScore = double.MinValue; }
                    if (score > bestScore) { bestScore = score; best = i; }
                }
                if (best < 0) best = Fallback(p, landmass, landSize, most);
                p.start = best;
                if (good || pass == 3)
                {
                    p.region[best] = Biomes.Grassland;
                    if (p.Settings.Habitats && (fresh == null || fresh[best] * Unit * WorldPlan.Cell > 165))
                        StartStage.Dig(p, best);
                    return;
                }
                Ease(p, best, 420 + 260 * pass); Name(p, rules, cancel);
            }
        }

        /// <summary>Very broken worlds may have no place that meets every wish: take the least steep dry cell of a large landmass.</summary>
        static int Fallback(WorldPlan p, int[] landmass, List<int> size, int most)
        {
            int best = 0; double least = 1e9;
            for (int i = 0; i < p.Cells; i++)
                if (!p.IsSea(i) && p.water[i] == WorldPlan.Dry && size[landmass[i]] * 3 >= most) { double s = p.Slope(i) + Math.Max(0, 48 - p.ShoreMetres(i)); if (s < least) { least = s; best = i; } }
            return best;
        }

        internal static void Ease(WorldPlan p, int centre, double reach)
        {
            var (cx, cz) = p.Centre(centre);
            for (int i = 0; i < p.Cells; i++)
            {
                var (x, z) = p.Centre(i); double d = p.Distance(cx, cz, x, z); if (d > reach * 1.6) continue;
                double k = 1 - Smooth(reach * .7, reach * 1.6, d);
                p.temperature[i] = (byte)(p.temperature[i] + (.55 * 255 - p.temperature[i]) * k); p.moisture[i] = (byte)(p.moisture[i] + (.47 * 255 - p.moisture[i]) * k);
            }
        }
    }
}
