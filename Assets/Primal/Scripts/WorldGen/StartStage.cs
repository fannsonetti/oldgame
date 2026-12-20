using System;
using System.Collections.Generic;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>
    /// Where players arrive in a square world, and the repairs that make it a fair place to begin: level ground to camp on, a
    /// wide joined meadow, and fresh water close by. <see cref="Faults"/> says what is still missing.
    /// </summary>
    public static class StartStage
    {
        /// <summary>Cells of joined grassland around the start: 0.4 square kilometres.</summary>
        public const int Meadow = 1563;
        /// <summary>Furthest the first drink may be, in metres.</summary>
        public const double Drink = 250;
        const int Metre = WorldPlan.Steps;

        internal static void Run(WorldPlan p, BiomeRule[] rules, CancellationToken cancel)
        {
            var fresh = ClimateStage.Fresh(p); p.start = Choose(p, fresh, cancel);
            Level(p, p.start);
            if (Joined(p, p.start) < Meadow) { ClimateStage.Ease(p, p.start, 560); ClimateStage.Name(p, rules, cancel); }
            for (int dz = -5; dz <= 5; dz++)
                for (int dx = -5; dx <= 5; dx++) { int j = p.Step(p.start, dx, dz); if (dx * dx + dz * dz <= 25 && Dryland(p, j)) p.region[j] = Biomes.Grassland; }
            Spread(p, p.start);
            if (fresh == null || fresh[p.start] * Unit * WorldPlan.Cell > Drink - 30) Dig(p, p.start);
        }

        static bool Dryland(WorldPlan p, int i) => !p.IsSea(i) && p.water[i] == WorldPlan.Dry;

        /// <summary>Ground a person can cross: no lakes, wide rivers or cliffs.</summary>
        public static bool Walkable(WorldPlan p, int i) => !p.IsSea(i) && !p.IsLake(i) && p.river[i] <= 8 && p.Slope(i) < 34;

        /// <summary>Gentle, low ground near fresh water, on the main land and joined on foot to much of it. Wishes are given up one
        /// at a time, the least important first, until some place meets the rest.</summary>
        static int Choose(WorldPlan p, int[] fresh, CancellationToken cancel)
        {
            var mass = Groups(p, i => !p.IsSea(i), out var size); int land = 0, most = 0; foreach (int s in size) { land += s; most = Math.Max(most, s); }
            var walk = Groups(p, i => Walkable(p, i), out var reach);
            var meadow = Groups(p, i => p.region[i] == Biomes.Grassland, out var meadows);
            for (int wishes = 4; wishes >= 0; wishes--)
            {
                cancel.ThrowIfCancellationRequested(); int best = -1; double bestScore = double.MinValue;
                for (int i = 0; i < p.Cells; i++)
                {
                    if (!Dryland(p, i) || walk[i] < 0 || size[mass[i]] * 3 < land && size[mass[i]] < most) continue;
                    double slope = p.Slope(i), shore = p.ShoreMetres(i), h = p.Metres(i), water = fresh == null ? 1e6 : fresh[i] * Unit * WorldPlan.Cell;
                    if (wishes >= 1 && (shore < 110 || slope > 9 || reach[walk[i]] < Math.Min(2 * Meadow, land / 4))) continue;
                    if (wishes >= 2 && (h > 90 || slope > 6)) continue;
                    if (wishes >= 3 && (water < 60 || water > Drink - 30)) continue;
                    if (wishes >= 4 && (meadow[i] < 0 || meadows[meadow[i]] < Meadow)) continue;
                    double score = -slope * 8 - Math.Abs(Math.Min(water, 900) - 120) * .15 - Math.Max(0, 260 - shore) * .2 - h * .25
                        - Math.Abs(p.temperature[i] / 255.0 - .55) * 120 - Math.Abs(p.moisture[i] / 255.0 - .48) * 120;
                    if (score > bestScore) { bestScore = score; best = i; }
                }
                if (best >= 0) return best;
            }
            for (int i = 0; i < p.Cells; i++) if (Dryland(p, i)) return i;
            return p.At(p.N / 2, p.Rows / 2);
        }

        /// <summary>Levels the camp and grades it into the land around it. Banks keep their height, so no water escapes.</summary>
        static void Level(WorldPlan p, int at)
        {
            double sum = 0; int count = 0; const int reach = 10;
            for (int dz = -4; dz <= 4; dz++) for (int dx = -4; dx <= 4; dx++) { int j = p.Step(at, dx, dz); if (dx * dx + dz * dz <= 18 && Dryland(p, j)) { sum += p.height[j]; count++; } }
            double level = Math.Max(2.5 * Metre, sum / Math.Max(1, count));
            for (int dz = -reach; dz <= reach; dz++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    int j = p.Step(at, dx, dz); if (!Dryland(p, j)) continue;
                    bool bank = false; for (int bz = -1; bz <= 1; bz++) for (int bx = -1; bx <= 1; bx++) bank |= !Dryland(p, p.Step(j, bx, bz)); if (bank) continue;
                    double k = 1 - Smooth(4.5, reach, Math.Sqrt(dx * dx + dz * dz)) , to = level + (p.height[j] - level) * .12;
                    p.height[j] = (short)Math.Floor(p.height[j] + (to - p.height[j]) * k + .5);
                }
        }

        /// <summary>Cells of grassland joined to the start.</summary>
        static int Joined(WorldPlan p, int at)
        {
            if (p.region[at] != Biomes.Grassland) return 0;
            var id = Groups(p, i => p.region[i] == Biomes.Grassland, out var size); return size[id[at]];
        }

        /// <summary>Grows the meadow outwards from the start, nearest ground first, until it is large enough.</summary>
        static void Spread(WorldPlan p, int at)
        {
            if (Joined(p, at) >= Meadow) return;
            var (sx, sz) = p.Centre(at);
            // beaches and steeper hillsides are only taken when there is not enough better ground
            for (int pass = 0; pass < 3; pass++)
            {
                var seen = new bool[p.Cells]; var open = new SortedSet<(long far, int cell)>(); seen[at] = true; open.Add((0, at)); int got = 0;
                while (open.Count > 0 && got < Meadow)
                {
                    var next = open.Min; open.Remove(next); int i = next.cell; p.region[i] = Biomes.Grassland; got++;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int j = p.Step(i, dx, dz); if (seen[j]) continue; seen[j] = true;
                            if (p.IsSea(j) || p.IsLake(j) || p.Slope(j) > 24 + pass * 8 || pass < 2 && p.region[j] == Biomes.Sand) continue;
                            var (x, z) = p.Centre(j); open.Add(((long)((x - sx) * (x - sx) + (z - sz) * (z - sz)), j));
                        }
                }
                if (got >= Meadow) return;
            }
        }

        /// <summary>A pond a short walk from the start, for land without a river near.</summary>
        internal static void Dig(WorldPlan p, int at)
        {
            int best = -1; double least = 1e9;
            for (int dz = -12; dz <= 12; dz++)
                for (int dx = -12; dx <= 12; dx++)
                {
                    double d = Math.Sqrt(dx * dx + dz * dz) * WorldPlan.Cell; if (d < (p.Settings.Habitats ? 80 : 120) || d > (p.Settings.Habitats ? 144 : 190)) continue;
                    int c = p.Step(at, dx, dz), low = int.MaxValue, high = 0; bool fits = true;
                    for (int z = -3; z <= 3 && fits; z++) for (int x = -3; x <= 3; x++)
                    {
                        if (x * x + z * z > 10) continue; int j = p.Step(c, x, z); if (!Dryland(p, j)) { fits = false; break; }
                        low = Math.Min(low, p.height[j]); high = Math.Max(high, p.height[j]);
                    }
                    if (!fits || low < 5 * Metre / 2) continue;
                    double cost = (high - low) + d * .1; if (cost < least) { least = cost; best = c; }
                }
            if (best < 0)
            {
                // A narrow island may only have room for a spring between two ridges.
                if (p.Settings.Habitats) Spring(p, at);
                return;
            }
            int rim = int.MaxValue; for (int z = -3; z <= 3; z++) for (int x = -3; x <= 3; x++) if (x * x + z * z <= 10) rim = Math.Min(rim, p.height[p.Step(best, x, z)]);
            short level = (short)(rim - Metre / 4);
            for (int z = -2; z <= 2; z++) for (int x = -2; x <= 2; x++)
                if (x * x + z * z <= 2) { int j = p.Step(best, x, z); p.water[j] = level; p.height[j] = (short)Math.Max(0, level - (x == 0 && z == 0 ? 2 * Metre : 3 * Metre / 2)); }
        }

        static void Spring(WorldPlan p, int at)
        {
            int best = -1, rim = 0;
            double least = double.MaxValue;
            for (int dz = -9; dz <= 9; dz++)
                for (int dx = -9; dx <= 9; dx++)
                {
                    double d = Math.Sqrt(dx * dx + dz * dz) * WorldPlan.Cell;
                    if (d < 46 || d > 148) continue;
                    int c = p.Step(at, dx, dz), low = int.MaxValue, high = 0;
                    for (int z = -1; z <= 1; z++)
                        for (int x = -1; x <= 1; x++)
                        {
                            int j = p.Step(c, x, z);
                            low = Dryland(p, j) ? Math.Min(low, p.height[j]) : 0;
                            high = Math.Max(high, p.height[j]);
                        }
                    if (low < Metre) continue;
                    double cost = high - low + Math.Abs(80 - d);
                    if (cost >= least) continue;
                    best = c; rim = low; least = cost;
                }
            if (best < 0) return;
            p.water[best] = (short)(rim - Metre / 8);
            p.height[best] = (short)Math.Max(0, rim - 2 * Metre);
        }

        /// <summary>What the start still lacks, in words. Empty for a good world.</summary>
        public static List<string> Faults(WorldPlan p)
        {
            var faults = new List<string>(); int at = p.start; var (sx, sz) = p.Centre(at);
            if (p.region[at] != Biomes.Grassland || !Dryland(p, at)) faults.Add("the start is not on grassland");
            int meadow = Joined(p, at); if (meadow < Meadow) faults.Add($"the meadow is {meadow * .000256:0.00} km2");
            double steepest = 0, drink = 1e9; int reach = (int)(Drink / WorldPlan.Cell) + 1;
            for (int dz = -reach; dz <= reach; dz++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    int j = p.Step(at, dx, dz); var (x, z) = p.Centre(j); double d = p.Distance(sx, sz, x, z);
                    if (d <= 60) steepest = Math.Max(steepest, p.IsSea(j) ? 90 : p.Slope(j));
                    if (!p.IsSea(j) && p.water[j] != WorldPlan.Dry) drink = Math.Min(drink, d);
                }
            if (steepest >= 8) faults.Add($"the camp slopes {steepest:0.0} degrees");
            if (drink > Drink) faults.Add("no fresh water near");
            var mass = Groups(p, i => !p.IsSea(i), out var size); int land = 0; foreach (int s in size) land += s;
            if (mass[at] < 0 || size[mass[at]] * 3 < land) faults.Add("the start is on a minor island");
            int sites = Sites(p); if (sites < 5) faults.Add($"only {sites} other places to build");
            return faults;
        }

        /// <summary>Level, dry places for a camp within a kilometre of the start, at least 160 m apart, that can be walked to.</summary>
        public static int Sites(WorldPlan p)
        {
            int at = p.start, reach = 1000 / WorldPlan.Cell; var (sx, sz) = p.Centre(at); var walk = Groups(p, i => Walkable(p, i), out _); var found = new List<(double x, double z)>();
            for (int dz = -reach; dz <= reach; dz++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    if (dx * dx + dz * dz > reach * reach || dx * dx + dz * dz < 100) continue;
                    int i = p.Step(at, dx, dz); if (walk[i] < 0 || walk[i] != walk[at]) continue;
                    bool level = true; for (int z = -2; z <= 2 && level; z++) for (int x = -2; x <= 2; x++) { int j = p.Step(i, x, z); if (!Dryland(p, j) || p.Slope(j) > 8) { level = false; break; } }
                    if (!level) continue;
                    var (cx, cz) = p.Centre(i); bool apart = true; foreach (var f in found) if (p.Distance(f.x, f.z, cx, cz) < 160) { apart = false; break; }
                    if (apart) found.Add((cx, cz));
                }
            return found.Count;
        }
    }
}
