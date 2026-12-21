using System;
using System.Collections.Generic;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>
    /// Rain, lakes and rivers. Water floods inward from the sea, always through the lowest rim, which gives every cell the way
    /// its water leaves. Rivers follow those ways, so each one runs downhill and ends in the sea, through lakes if need be.
    /// </summary>
    static class WaterStage
    {
        const int Rain = 40, Wander = 41, Uneven = 42, Keep = 43;
        const short Dry = WorldPlan.Dry;
        const int Metre = WorldPlan.Steps;
        /// <summary>Lowest river surface, a little over the sea, so a river mouth stays above its bed.</summary>
        const int Mouth = 10;
        const int SmallLake = 8, LargeLake = 1953, ShallowLake = Metre, DeepLake = 10 * Metre;

        public static void Run(WorldPlan p, CancellationToken cancel)
        {
            int cells = p.Cells;
            p.rain ??= Rainfall(p, cancel); // the overworld brings its own
            p.down = new int[cells]; p.flow = new int[cells]; p.water = new short[cells]; p.river = new byte[cells];
            for (int i = 0; i < cells; i++) p.water[i] = Dry;

            var ground = new int[cells]; for (int i = 0; i < cells; i++) ground[i] = p.height[i];
            var level = new int[cells]; var order = new int[cells]; int land = 0;
            for (int pass = 0; ; pass++)
            {
                cancel.ThrowIfCancellationRequested();
                land = Flood(p, ground, level, order);
                if (!Basins(p, ground, level, pass >= 12)) break;
            }
            Steepen(p, level, order, land);
            Accumulate(p, order, land);
            Rivers(p, ground, order, land);
            Valleys(p, ground);
            Slump(p, ground);
            for (int i = 0; i < cells; i++) if (!p.IsSea(i)) p.height[i] = (short)Math.Max(0, ground[i]);
        }

        // ------------------------------------------------------------------ rain
        /// <summary>Wet near the sea and on slopes that face the wind, dry behind mountains. As on Earth, air rises and rains at the
        /// equator and in middle latitudes, and the wind comes from the east in the tropics and from the west beyond them.</summary>
        internal static byte[] Rainfall(WorldPlan p, CancellationToken cancel)
        {
            int seed = GenNoise.Stream(p.Seed, Rain); double globe = p.Globe, humidity = (p.Settings.Hybrid ? 50 + p.Settings.moistureOffset : p.Settings.humidity) / 100.0; var rain = new byte[p.Cells];
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    double x = p.dirX[i], y = p.dirY[i], z = p.dirZ[i], north = Math.Abs(z), here = Math.Max(0, p.Metres(i)), above = 0, climb = 0;
                    // East on the plane: how much longitude one step along each axis brings.
                    int e = p.Step(i, 1, 0), n = p.Step(i, 0, 1); double ex = x * p.dirY[e] - y * p.dirX[e], ez = x * p.dirY[n] - y * p.dirX[n], l = Math.Sqrt(ex * ex + ez * ez);
                    if (p.Flat) { ex = -1; ez = 0; l = 1; } // the wind blows from the west all over a square world
                    if (l > 1e-9 && !p.IsSea(i))
                    {
                        if (!p.Flat) { double side = Smooth(.42, .58, north) * 2 - 1; ex *= -side / l; ez *= -side / l; } // the way the wind comes from
                        for (int k = 1; k <= 10; k++)
                        {
                            double h = p.Metres(p.Step(i, (int)Math.Floor(ex * k * 5 + .5), (int)Math.Floor(ez * k * 5 + .5))); if (h < 0) break;
                            above = Math.Max(above, (h - here) * (1 - k * .06)); if (k < 5) climb = Math.Max(climb, here - h);
                        }
                    }
                    double band = p.Flat ? 0 : .14 * (1 - Smooth(0, .3, north)) - .15 * (1 - Smooth(0, .22, Math.Abs(north - .45))) + .07 * (1 - Smooth(0, .25, Math.Abs(north - .78))) - .06 * Smooth(.88, 1, north);
                    double coast = 1 / (1 + p.ShoreMetres(i) / 900), v = .27 + .34 * coast + band + Math.Min(.2, climb * .004) - Math.Min(.38, above * .0045)
                        + (p.Flat || p.Settings.Hybrid ? .62 : .34) * GenNoise.Fbm(seed, x * globe / 1400, y * globe / 1400, z * globe / 1400, 3) + (humidity - .5) * 1.0;
                    rain[i] = (byte)(Clamp01(v) * 255);
                }
            });
            return rain;
        }

        // ------------------------------------------------------------------ the way down
        /// <summary>Visits land from the sea inward, lowest rim first. Fills in <see cref="WorldPlan.down"/>, the level water would
        /// stand at, and the order of visits. Returns how many land cells there are.</summary>
        static int Flood(WorldPlan p, int[] ground, int[] level, int[] order)
        {
            int count = 0, seed = GenNoise.Stream(p.Seed, Wander); var heap = new Heap(p.N * 8); var seen = new bool[p.Cells];
            // Equal levels are taken in a hashed order, so rivers wander over flat ground instead of running straight.
            // The 512 km² surface has 2,000,000 cells. Truncating their ids can create cycles in down[].
            const int indexBits = 21;
            long Key(int i) => (long)level[i] << (indexBits + 20) | (long)(GenNoise.Hash(seed, i, 0) >> 12) << indexBits | (long)i;
            for (int i = 0; i < seen.Length; i++) if (p.IsSea(i)) { seen[i] = true; level[i] = 0; p.down[i] = -1; heap.Push(Key(i)); }
            while (heap.Count > 0)
            {
                int i = (int)(heap.Pop() & ((1L << indexBits) - 1));
                if (!p.IsSea(i)) order[count++] = i;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int j = p.Step(i, dx, dz); if (seen[j]) continue;
                        seen[j] = true; p.down[j] = i; level[j] = Math.Max(ground[j], level[i]); heap.Push(Key(j));
                    }
            }
            return count;
        }

        /// <summary>Turns each hollow into a lake, fills it, or cuts its rim lower when the lake would be too big or too deep.
        /// Returns true when a rim was cut, because the ways down have then changed.</summary>
        static bool Basins(WorldPlan p, int[] ground, int[] level, bool last)
        {
            var seen = new bool[p.Cells]; var basin = new List<int>(); bool cut = false; var lakes = new List<int[]>();
            for (int s = 0; s < seen.Length; s++)
            {
                if (seen[s] || p.IsSea(s) || level[s] <= ground[s]) continue;
                basin.Clear(); basin.Add(s); seen[s] = true; int lowest = s;
                for (int k = 0; k < basin.Count; k++)
                {
                    int i = basin[k]; if (ground[i] < ground[lowest]) lowest = i;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int j = p.Step(i, dx, dz); if (seen[j] || p.IsSea(j) || level[j] <= ground[j]) continue;
                            seen[j] = true; basin.Add(j);
                        }
                }
                int depth = level[lowest] - ground[lowest];
                if (basin.Count < (p.Settings.Habitats ? 5 : SmallLake) || depth < ShallowLake) { foreach (int i in basin) ground[i] = level[i]; continue; }
                // Most hollows drain through their rims into a longer river; about a third stay lakes.
                bool fits = basin.Count <= LargeLake && depth <= DeepLake, keep = GenNoise.Unit(GenNoise.Stream(p.Seed, Keep), lowest, 0) < (p.Settings.Habitats ? .54 : .35);
                if (fits && keep || last) { lakes.Add(basin.ToArray()); continue; }
                int to = ground[lowest] + (keep ? Math.Min(8 * Metre, depth / 2) : 0); bool over = false;
                for (int i = lowest; i >= 0 && !p.IsSea(i); i = p.down[i])
                {
                    over |= level[i] <= ground[i];
                    if (over && ground[i] <= to) break;
                    if (ground[i] > to) ground[i] = to;
                }
                cut = true;
            }
            if (cut) return true;
            foreach (var lake in lakes) foreach (int i in lake) p.water[i] = (short)level[i];
            return false;
        }

        static void Accumulate(WorldPlan p, int[] order, int land)
        {
            for (int k = land - 1; k >= 0; k--)
            {
                int i = order[k], d = p.down[i]; p.flow[i] += p.rain[i];
                if (!p.IsSea(d)) p.flow[d] += p.flow[i];
            }
        }

        // ------------------------------------------------------------------ rivers
        static void Rivers(WorldPlan p, int[] ground, int[] order, int land)
        {
            int density = p.Settings.rivers; if (density == 0) return;
            // A river starts once 0.2 km² (density 1) to 0.012 km² (density 100) drains into it. Flow counts rain in 1/255ths, so half rain over one cell is about 128.
            double area = 1 / (1 / .2 + (1 / .012 - 1 / .2) * (density - 1) / 99), enough = area * 1e6 / (WorldPlan.Cell * WorldPlan.Cell) * 128;
            if (p.Settings.Habitats) enough *= .78;
            var floor = new int[p.Cells]; var above = new int[p.Cells];
            for (int k = 0; k < land; k++) // downstream first: water may not sink below a lake it has yet to reach, or one beside it
            {
                int i = order[k], d = p.down[i]; above[i] = int.MaxValue;
                floor[i] = p.IsLake(i) ? p.water[i] : Math.Max(Mouth, p.IsSea(d) ? 0 : floor[d]);
                if (p.IsLake(i) || p.flow[i] < enough) continue;
                p.river[i] = (byte)Math.Min(40, 2 + 1.6 * Math.Sqrt(p.flow[i] / enough));
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int j = p.Step(i, dx, dz); if (p.IsLake(j)) floor[i] = Math.Max(floor[i], p.water[j]);
                    }
            }
            if (p.Flat || p.Settings.Hybrid) Prune(p, order, land);
            for (int k = land - 1; k >= 0; k--) // upstream first: a surface is never above the one it comes from
            {
                int i = order[k], d = p.down[i];
                if (p.river[i] != 0)
                {
                    int surface = Math.Max(floor[i], Math.Min(above[i], ground[i] - Metre * 2 / 5));
                    p.water[i] = (short)surface; ground[i] = Math.Max(0, Math.Min(ground[i], surface - Metre / 2 - p.river[i] * Metre / 20));
                }
                if (p.water[i] != Dry) above[d] = Math.Min(above[d], p.water[i]);
            }
        }

        /// <summary>Takes out streams too short to look like anything but a ditch beside the river they join.</summary>
        static void Prune(WorldPlan p, int[] order, int land)
        {
            const int shortest = 8; var reach = new int[p.Cells]; var main = new int[p.Cells]; var whole = new int[p.Cells]; for (int i = 0; i < main.Length; i++) main[i] = -1;
            for (int k = land - 1; k >= 0; k--) // upstream first: how far back each stream goes; a lake feeds one of any length
            {
                int i = order[k], d = p.down[i]; if (p.IsLake(i)) reach[i] = shortest; else if (p.river[i] != 0) reach[i]++; else continue;
                if (reach[i] > reach[d]) { reach[d] = reach[i]; main[d] = i; }
            }
            for (int k = 0; k < land; k++)
            {
                int i = order[k], d = p.down[i]; if (p.river[i] == 0) continue;
                whole[i] = !p.IsSea(d) && p.river[d] != 0 && main[d] == i ? whole[d] : reach[i]; if (whole[i] < shortest) p.river[i] = 0;
            }
        }

        /// <summary>Lowers the land beside rivers into valleys, then makes sure every bank stands above its water.</summary>
        static void Valleys(WorldPlan p, int[] ground)
        {
            for (int i = 0; i < p.river.Length; i++)
            {
                if (p.river[i] == 0) continue;
                int r = Math.Min(14, 3 + p.river[i] / 2);
                for (int dz = -r; dz <= r; dz++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (dx * dx + dz * dz > r * r) continue;
                        int j = p.Step(i, dx, dz); if (p.IsSea(j) || p.water[j] != Dry) continue;
                        double d = Math.Sqrt(dx * dx + dz * dz), rise = d * WorldPlan.Cell * (.03 + .5 * (d / r) * (d / r)) * Metre;
                        ground[j] = Math.Min(ground[j], p.water[i] + (int)rise);
                    }
            }
            for (int i = 0; i < p.water.Length; i++)
            {
                if (p.water[i] == Dry) continue;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int j = p.Step(i, dx, dz); if (!p.IsSea(j) && p.water[j] == Dry) ground[j] = Math.Max(ground[j], p.water[i] + Metre / 4);
                    }
            }
        }

        /// <summary>Wears walls down to slopes that rock can hold, about 50 degrees. Banks stay above their water.</summary>
        static void Slump(WorldPlan p, int[] ground)
        {
            const int step = 19 * Metre, across = 26 * Metre; var open = new Queue<int>(); for (int i = 0; i < ground.Length; i++) open.Enqueue(i);
            var least = new int[ground.Length];
            for (int i = 0; i < ground.Length; i++)
                if (p.water[i] != Dry) for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) { int j = p.Step(i, dx, dz); least[j] = p.water[j] != Dry ? int.MaxValue : Math.Max(least[j], p.water[i] + Metre / 4); }
            while (open.Count > 0)
            {
                int i = open.Dequeue();
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int j = p.Step(i, dx, dz), most = Math.Max(least[j], ground[i] + (dx != 0 && dz != 0 ? across : step)); if (ground[j] <= most || p.IsSea(j)) continue;
                        ground[j] = most; open.Enqueue(j);
                    }
            }
        }

        /// <summary>A binary heap of whole keys, smallest first.</summary>
        sealed class Heap
        {
            long[] a; public int Count;
            public Heap(int size) => a = new long[Math.Max(16, size)];

            public void Push(long v)
            {
                if (Count == a.Length) Array.Resize(ref a, Count * 2);
                int i = Count++;
                while (i > 0) { int up = (i - 1) / 2; if (a[up] <= v) break; a[i] = a[up]; i = up; }
                a[i] = v;
            }

            public long Pop()
            {
                long top = a[0], v = a[--Count]; int i = 0;
                while (true)
                {
                    int c = 2 * i + 1; if (c >= Count) break;
                    if (c + 1 < Count && a[c + 1] < a[c]) c++;
                    if (a[c] >= v) break;
                    a[i] = a[c]; i = c;
                }
                a[i] = v; return top;
            }
        }
    

        /// <summary>Sends each cell's water down a steep slope rather than to its lowest neighbour. Slopes are judged a little
        /// unevenly, which keeps streams on smooth ground from running straight and side by side.</summary>
        static void Steepen(WorldPlan p, int[] level, int[] order, int land)
        {
            int seed = GenNoise.Stream(p.Seed, Uneven);
            for (int k = 0; k < land; k++)
            {
                int i = order[k]; double best = 0;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int j = p.Step(i, dx, dz); if (level[j] >= level[i]) continue; // lower means nearer the sea, so this cannot make a loop
                        double fall = (level[i] - level[j]) * (dx != 0 && dz != 0 ? .70710678118654757 : 1) * (.6 + .8 * GenNoise.Unit(seed, i, j));
                        if (fall > best) { best = fall; p.down[i] = j; }
                    }
            }
        }
}
}
