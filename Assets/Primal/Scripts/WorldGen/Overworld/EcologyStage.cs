using System;
using System.Collections.Generic;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>
    /// Biomes, coasts, the arrival and how closed the forest is, from the profiles in <see cref="BiomeProfiles"/>. A cell takes the biome that
    /// suits it best; specks give way to their surroundings; then trees close over the land except where they cannot stand or a clearing lies.
    /// </summary>
    static class EcologyStage
    {
        // Feature streams, 1400 to 1499. Append only.
        const int Border = 1400, Wander = 1401, Groves = 1402, Sediment = 1403, Glade = 1404;
        /// <summary>Numbers of <see cref="GenNoise.Fbm(int,double,double,double,int,double)"/> with three layers spread like a bell curve of about this width.</summary>
        internal const double Spread = .29;

        public static void Run(WorldPlan p, BiomeRule[] rules, CancellationToken cancel)
        {
            p.region = new byte[p.Cells]; var slope = Slopes(p, cancel); var fresh = Fresh(p);
            Name(p, slope, fresh, cancel); Arrive(p, slope, fresh, cancel); Coasts(p, slope, cancel);
        }

        static float[] Slopes(WorldPlan p, CancellationToken cancel)
        {
            var slope = new float[p.Cells]; Rows(p.Rows, cancel, row => { for (int i = row * p.N; i < (row + 1) * p.N; i++) slope[i] = p.IsSea(i) ? 0 : (float)p.Slope(i); }); return slope;
        }

        /// <summary>Steps to the nearest stream or lake, up to 25 cells away; a planet's worth of long distances is not needed.</summary>
        static byte[] Fresh(WorldPlan p)
        {
            const byte far = 125; var d = new byte[p.Cells]; var lists = new List<int>[8]; for (int k = 0; k < 8; k++) lists[k] = new List<int>(); int waiting = 0;
            for (int i = 0; i < d.Length; i++) if (p.water[i] != WorldPlan.Dry) { lists[0].Add(i); waiting++; } else d[i] = far;
            for (int at = 0; waiting > 0; at++)
            {
                var list = lists[at & 7];
                foreach (int i in list)
                {
                    waiting--; if (d[i] != at) continue;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int to = at + (dx != 0 && dz != 0 ? 7 : 5); if (dx == 0 && dz == 0 || to >= far) continue;
                            int j = p.Step(i, dx, dz); if (to < d[j]) { d[j] = (byte)to; lists[to & 7].Add(j); waiting++; }
                        }
                }
                list.Clear();
            }
            return d;
        }
        static readonly int[] east = { 1, 1, 0, -1, -1, -1, 0, 1 }, north = { 0, 1, 1, 1, 0, -1, -1, -1 };
        static double Metres(byte steps) => steps * Unit * WorldPlan.Cell;

        // ------------------------------------------------------------------ biomes
        static bool White(byte cover) => cover == (byte)Surface.Snow || cover == (byte)Surface.Glacier || cover == (byte)Surface.IceSheet;

        /// <summary>What a cell offers the biomes. Null at sea and under permanent snow and ice, which are the frozen biome's alone.</summary>
        static bool Look(WorldPlan p, int i, float[] slope, byte[] fresh, int border, LandCell c)
        {
            if (p.IsSea(i) || White(p.cover[i])) return false;
            double g = p.Globe, x = p.dirX[i] * g, y = p.dirY[i] * g, z = p.dirZ[i] * g;
            c.temperature = p.temperature[i] / 255.0 + .035 * GenNoise.Fbm(border, x / 240, y / 240, z / 240, 3); c.moisture = p.moisture[i] / 255.0 + .05 * GenNoise.Fbm(border + 1, x / 240, y / 240, z / 240, 3);
            c.wetness = p.wetness[i] / 255.0; c.metres = p.Metres(i); c.slope = slope[i]; c.shore = p.ShoreMetres(i); c.fresh = Metres(fresh[i]);
            c.rock = (Rock)p.rock[i]; c.landform = (Landform)p.landform[i]; c.cover = (Surface)p.cover[i]; c.wander = 0;
            // how fast the ground rises towards the nearer pole: that slope looks at the equator
            int e = p.Step(i, 1, 0), w = p.Step(i, -1, 0), n = p.Step(i, 0, 1), s = p.Step(i, 0, -1); double ez = Math.Abs(p.dirZ[e]) - Math.Abs(p.dirZ[w]), nz = Math.Abs(p.dirZ[n]) - Math.Abs(p.dirZ[s]), l = Math.Sqrt(ez * ez + nz * nz);
            c.sunny = l < 1e-9 ? 0 : Math.Max(-1, Math.Min(1, ((p.Metres(e) - p.Metres(w)) * ez + (p.Metres(n) - p.Metres(s)) * nz) / l / (2 * WorldPlan.Cell) / .25));
            return true;
        }

        static void Name(WorldPlan p, float[] slope, byte[] fresh, CancellationToken cancel)
        {
            var all = BiomeProfiles.All; var biome = new byte[p.Cells]; int border = GenNoise.Stream(p.Seed, Border), wander = GenNoise.Stream(p.Seed, Wander); double g = p.Globe / 420;
            double most = 0; foreach (var b in all) most = Math.Max(most, b.wander);
            Rows(p.Rows, cancel, row =>
            {
                var c = new LandCell(); var fit = new double[all.Length];
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    if (!Look(p, i, slope, fresh, border, c)) { biome[i] = p.IsSea(i) ? WorldPlan.SeaRegion : (byte)BiomeProfiles.Frozen; continue; }
                    // The noise is dear: it is only asked where it could decide.
                    double best = double.MinValue; for (int k = 0; k < all.Length; k++) { fit[k] = k == BiomeProfiles.Frozen || k == BiomeProfiles.Coastal ? -99 : all[k].Fit(c); best = Math.Max(best, fit[k]); }
                    double top = double.MinValue;
                    for (int k = 0; k < all.Length; k++)
                    {
                        if (fit[k] < best - 2 * most) continue;
                        double v = fit[k] + all[k].wander * GenNoise.Fbm(wander + k * 7919, p.dirX[i] * g, p.dirY[i] * g, p.dirZ[i] * g, 3) / (2 * Spread); if (v > top) { top = v; biome[i] = (byte)k; }
                    }
                }
            });
            for (int pass = 0; pass < 2; pass++) biome = Smoothed(p, biome, cancel);
            Specks(p, biome);
            Rows(p.Rows, cancel, row =>
            {
                var c = new LandCell();
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    Paint(p, i, biome[i], slope, fresh, border, wander, c); int r = p.rock[i];
                    if (biome[i] == BiomeProfiles.Badlands && (r == (int)Rock.Slate || r == (int)Rock.Limestone)) p.rock[i] = (byte)Rock.Sandstone; // red land has red stones on it
                }
            });
        }

        /// <summary>Gives a cell one of its biome's paints.</summary>
        static void Paint(WorldPlan p, int i, int biome, float[] slope, byte[] fresh, int border, int wander, LandCell c)
        {
            if (biome == WorldPlan.SeaRegion) { p.region[i] = WorldPlan.SeaRegion; return; }
            var b = BiomeProfiles.All[biome]; p.region[i] = b.paints[0]; if (b.paint == null || !Look(p, i, slope, fresh, border, c)) return;
            double g = p.Globe / 420; c.wander = GenNoise.Fbm(wander + biome * 7919 + 500, p.dirX[i] * g, p.dirY[i] * g, p.dirZ[i] * g, 3) / (2 * Spread); p.region[i] = b.paint(c);
        }

        /// <summary>Every cell joins the biome that most of the 5 × 5 cells round it have. Snow follows the climate exactly and stays.</summary>
        static byte[] Smoothed(WorldPlan p, byte[] biome, CancellationToken cancel)
        {
            var next = new byte[p.Cells];
            Rows(p.Rows, cancel, row =>
            {
                var count = new int[BiomeProfiles.All.Length];
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    byte own = next[i] = biome[i]; if (own == WorldPlan.SeaRegion || own == BiomeProfiles.Frozen) continue;
                    // inside a biome nothing can change, and most cells lie there
                    if (biome[p.Step(i, 2, 0)] == own && biome[p.Step(i, -2, 0)] == own && biome[p.Step(i, 0, 2)] == own && biome[p.Step(i, 0, -2)] == own && biome[p.Step(i, 1, 1)] == own && biome[p.Step(i, -1, -1)] == own) continue;
                    Array.Clear(count, 0, count.Length); count[own] = 2;
                    for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++) { byte b = biome[p.Step(i, dx, dz)]; if (b < BiomeProfiles.Frozen || b == BiomeProfiles.Volcanic) count[b] += dx * dx + dz * dz <= 2 ? 2 : 1; }
                    int best = own; for (int k = 0; k < count.Length; k++) if (count[k] > count[best]) best = k;
                    next[i] = (byte)best;
                }
            });
            return next;
        }

        /// <summary>Patches smaller than their biome allows take the biome that surrounds them most.</summary>
        static void Specks(WorldPlan p, byte[] biome)
        {
            var seen = new bool[p.Cells]; var patch = new List<int>(); var round = new int[BiomeProfiles.All.Length];
            for (int start = 0; start < p.Cells; start++)
            {
                byte own = biome[start]; if (seen[start] || own == WorldPlan.SeaRegion || own == BiomeProfiles.Frozen) continue;
                patch.Clear(); patch.Add(start); seen[start] = true; Array.Clear(round, 0, round.Length);
                for (int at = 0; at < patch.Count; at++)
                    for (int k = 0; k < 9; k++)
                    {
                        int j = p.Step(patch[at], k % 3 - 1, k / 3 - 1); byte b = biome[j]; if (b == own) { if (!seen[j]) { seen[j] = true; patch.Add(j); } }
                        else if (b != WorldPlan.SeaRegion && b != BiomeProfiles.Frozen) round[b]++;
                    }
                if (patch.Count >= BiomeProfiles.All[own].smallest) continue;
                int best = -1; for (int k = 0; k < round.Length; k++) if (round[k] > 0 && (best < 0 || round[k] > round[best])) best = k;
                if (best >= 0) foreach (int i in patch) biome[i] = (byte)best; // a small island keeps what it has
            }
        }

        // ------------------------------------------------------------------ coasts
        /// <summary>The kind of every shore. Sand gathers on low, gentle shores in bays; rock and cliffs stand on headlands; fens lie where drainage ends at the sea.</summary>
        static void Coasts(WorldPlan p, float[] slope, CancellationToken cancel)
        {
            int seed = GenNoise.Stream(p.Seed, Sediment); double g = p.Globe / 330;
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    double shore = p.ShoreMetres(i); if (p.IsSea(i) || shore > 34) continue; // two cells
                    double low = p.Metres(i), steep = 0, high = 0; int sea = 0, ice = 0; for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) { int j = p.Step(i, dx, dz); steep = Math.Max(steep, slope[j]); high = Math.Max(high, p.Metres(j)); if (White(p.cover[j]) || p.cover[j] == (byte)Surface.IceShelf) ice++; }
                    if (White(p.cover[i]) || ice >= 4) { p.coast[i] = (byte)Coast.Ice; continue; }
                    // how open the shore lies: the share of sea on a ring of 80 m and one of 160 m
                    for (int k = 0; k < 8; k++) { if (p.IsSea(p.Step(i, east[k] * 5, north[k] * 5))) sea++; if (p.IsSea(p.Step(i, east[k] * 10, north[k] * 10))) sea++; }
                    double open = sea / 16.0, hard = p.rock[i] == (byte)Rock.Sediment ? 0 : p.rock[i] == (byte)Rock.Sandstone ? .4 : 1, wet = p.wetness[i] / 255.0, supply = GenNoise.Fbm(seed, p.dirX[i] * g, p.dirY[i] * g, p.dirZ[i] * g, 3) / Spread;
                    var form = (Landform)p.landform[i]; bool mouth = form == Landform.Delta || form == Landform.Floodplain; Coast kind;
                    if (steep > 20 && slope[i] < 15 && low < 4.5 && supply - 1.5 * (open - .4) > .35) kind = Coast.Sand; // a cove under cliffs
                    else if ((steep > 27 || high > 9 && steep > 21) && slope[i] > 15) kind = Coast.Cliff; // gentler ground beside one is a rocky shore
                    else if (steep < 9 && low < 3.5 && (mouth && wet > .5 || wet > .74 && open < .55 || form == Landform.Delta) && p.temperature[i] > 40) kind = Coast.Wetland;
                    else if (steep < 20 && slope[i] < 14 && low < 4.5 && supply + (mouth ? .5 : 0) - 1.5 * (open - .4) - .35 * hard - steep * .015 > -.35) kind = Coast.Sand;
                    else if (steep > 15 || hard + 1.3 * (open - .4) + steep * .035 + .35 * supply > .75) kind = Coast.Rocky;
                    else kind = Coast.None;
                    if (kind == Coast.Sand && p.region[i] == Biomes.Swamp) kind = Coast.Wetland;
                    p.coast[i] = (byte)kind;
                }
            });
            // A beach is as wide as its cell by the water, and a second one where the ground behind is still low. The land keeps its biome: only WorldPlan.coast knows of the sand.
            for (int i = 0; i < p.Cells; i++) if (p.coast[i] == (byte)Coast.Sand && p.ShoreMetres(i) >= 17 && p.Metres(i) >= 1.6) p.coast[i] = (byte)Coast.None;
        }

        // ------------------------------------------------------------------ the arrival
        /// <summary>Picks a gentle, low, dry place near fresh water on a large landmass, with forest and rising ground within a walk, and opens a
        /// meadow there. Only where no temperate place exists is the climate round it eased.</summary>
        static void Arrive(WorldPlan p, float[] slope, byte[] fresh, CancellationToken cancel)
        {
            var landmass = Groups(p, i => !p.IsSea(i), out var size); int most = 0; foreach (int s in size) most = Math.Max(most, s);
            var worth = new double[p.Rows]; var where = new int[p.Rows];
            Rows(p.Rows, cancel, row =>
            {
                worth[row] = double.MinValue; where[row] = -1;
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    if (p.IsSea(i) || p.water[i] != WorldPlan.Dry || size[landmass[i]] * 3 < most || White(p.cover[i])) continue;
                    double shore = p.ShoreMetres(i), h = p.Metres(i), water = Metres(fresh[i]), t = p.temperature[i] / 255.0, m = p.moisture[i] / 255.0; if (slope[i] > 6 || shore < 60 || h > 90) continue;
                    double score = -slope[i] * 6 - Math.Max(0, 200 - shore) * .2 - h * .2 - Math.Abs(water - 90) * .15 - Math.Max(0, water - 125) * .65 - Math.Max(0, 55 - water) * 1.4
                        - Math.Abs(t - .52) * 160 - 500 * Math.Max(0, Math.Abs(t - .52) - .17) - Math.Abs(m - .5) * 120 - 300 * Math.Max(0, .3 - m) - 40 * Math.Max(0, p.wetness[i] / 255.0 - .6);
                    if (score < worth[row]) continue; // what follows only takes more away, up to 45 for the best surroundings
                    int trees = 0, own = 0; double rise = 0, stone = 0;
                    for (int k = 0; k < 24; k++)
                    {
                        int ring = 5 + 5 * (k / 8), j = p.Step(i, east[k % 8] * ring, north[k % 8] * ring); if (p.IsSea(j)) continue;
                        byte b = BiomeProfiles.Of(p.region[j]); if (b == BiomeProfiles.TemperateForest || b == BiomeProfiles.BorealForest || b == BiomeProfiles.Rainforest) trees++; if (b == BiomeProfiles.Meadow) own++;
                        rise = Math.Max(rise, p.Metres(j) - h); stone = Math.Max(stone, slope[j]);
                    }
                    score += 1.8 * Math.Min(trees, 10) + 1.2 * Math.Min(own, 8) + Math.Min(10, rise * .8) + Math.Min(8, stone * .3) + (p.region[i] == Biomes.Grassland ? 12 : 0) - 57.6;
                    if (score > worth[row]) { worth[row] = score; where[row] = i; }
                }
            });
            int best = -1; double top = double.MinValue; for (int row = 0; row < p.Rows; row++) if (where[row] >= 0 && worth[row] > top) { top = worth[row]; best = where[row]; }
            if (best < 0) best = Fallback(p, slope, landmass, size, most);
            p.start = best; double warm = p.temperature[best] / 255.0, damp = p.moisture[best] / 255.0;
            if (warm < .3 || warm > .8 || damp < .22 || White(p.cover[best]))
            {
                // Kept small: from equator to pole a 4 km² planet measures 900 m, and its ice must last.
                ClimateStage.Ease(p, best, Math.Min(240, p.Globe * .21)); PolarStage.Cover(p, cancel);
                Name(p, slope, fresh, cancel);
            }
            Clear(p, slope, best);
            if (Metres(fresh[best]) > 165) StartStage.Dig(p, best);
        }

        /// <summary>A meadow of some 100 m round the arrival, longer along gentle ground, with a wandering edge.</summary>
        static void Clear(WorldPlan p, float[] slope, int start)
        {
            int glade = GenNoise.Stream(p.Seed, Glade); double g = p.Globe / 90; var (sx, sz) = p.Centre(start);
            for (int dz = -11; dz <= 11; dz++)
                for (int dx = -11; dx <= 11; dx++)
                {
                    int i = p.Step(start, dx, dz); if (p.IsSea(i) || p.IsLake(i) || White(p.cover[i])) continue; double d = Math.Sqrt(dx * dx + dz * dz) * WorldPlan.Cell;
                    if (d + slope[i] * 2.2 < 118 + 55 * GenNoise.Fbm(glade, p.dirX[i] * g, p.dirY[i] * g, p.dirZ[i] * g, 2)) p.region[i] = Biomes.Grassland;
                }
            p.region[start] = Biomes.Grassland;
        }

        /// <summary>Very broken worlds may have no place that meets every wish: take the least steep dry cell of a large landmass, clear of ice if there is one.</summary>
        static int Fallback(WorldPlan p, float[] slope, int[] landmass, List<int> size, int most)
        {
            int best = 0; double least = 1e9;
            for (int i = 0; i < p.Cells; i++)
                if (!p.IsSea(i) && p.water[i] == WorldPlan.Dry && size[landmass[i]] * 3 >= most) { double s = slope[i] + Math.Max(0, 48 - p.ShoreMetres(i)) + (White(p.cover[i]) ? 60 : 0); if (s < least) { least = s; best = i; } }
            return best;
        }

        // ------------------------------------------------------------------ trees
        static readonly double[] bell = { -2.6, -1.64, -1.28, -1.04, -.84, -.67, -.52, -.39, -.25, -.13, 0 };
        /// <summary>The value that a share of a bell curve's numbers lies under.</summary>
        internal static double Under(double share)
        {
            if (share > .5) return -Under(1 - share); double at = Math.Max(0, share) * 20; int k = Math.Min(9, (int)at); return bell[k] + (bell[k + 1] - bell[k]) * (at - k);
        }

        /// <summary>How closed the trees stand: whole forests with clearings in them, groves in open land, trees along streams, and thinning out towards treelines.</summary>
        public static void Grow(WorldPlan p, CancellationToken cancel)
        {
            int seed = GenNoise.Stream(p.Seed, Groves); var fresh = Fresh(p); var raw = new float[p.Cells]; double g = p.Globe; var (sx, sz) = p.Centre(p.start);
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    if (p.IsSea(i) || p.IsLake(i) || White(p.cover[i])) continue;
                    var b = BiomeProfiles.All[BiomeProfiles.Of(p.region[i])]; if (b.closed <= 0) continue;
                    double n = GenNoise.Fbm(seed, p.dirX[i] * g / b.grove, p.dirY[i] * g / b.grove, p.dirZ[i] * g / b.grove, 3) / Spread;
                    // Good places carry trees a little past the line and poor ones lose them before it, so a treeline runs in tongues and bays and not along a contour.
                    double stand = b.Stand(p.temperature[i] / 255.0 + .012 * n, p.moisture[i] / 255.0 + .012 * n, p.Metres(i) - 9 * n); if (stand <= 0) continue;
                    double near = 1 - Smooth(14, 62, Metres(fresh[i]));
                    // Towards a treeline clearings widen until only the best places still carry trees.
                    double open = 1 - (1 - b.clearing) * stand, over = n - Under(open) + 1.9 * b.corridor * near * stand;
                    double v = b.closed * Smooth(-.27, .27, over) * (.6 + .4 * stand) * (1 - Smooth(27, 40, p.Slope(i)));
                    var form = (Landform)p.landform[i]; if (form == Landform.Ridge || form == Landform.Escarpment) v *= .7;
                    raw[i] = (float)v;
                }
            });
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    if (p.IsSea(i) || White(p.cover[i])) continue; double sum = 0;
                    for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) sum += raw[p.Step(i, dx, dz)] * (2 - dx * dx) * (2 - dz * dz);
                    p.canopy[i] = (byte)(255 * Clamp01(sum / 16));
                }
            });
            for (int dz = -8; dz <= 8; dz++) for (int dx = -8; dx <= 8; dx++) { int i = p.Step(p.start, dx, dz); p.canopy[i] = (byte)(p.canopy[i] * Smooth(48, 112, Math.Sqrt(dx * dx + dz * dz) * WorldPlan.Cell)); } // room to build
        }
    }
}
