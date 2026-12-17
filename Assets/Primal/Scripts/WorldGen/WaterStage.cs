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
        const short Dry = short.MinValue;
        const int Metre = WorldPlan.Steps;
        /// <summary>Lowest river surface, a little over the sea, so a river mouth stays above its bed.</summary>
        const int Mouth = 10;
        const int SmallLake = 8, LargeLake = 1953, ShallowLake = Metre, DeepLake = 10 * Metre;

        public static void Run(WorldPlan p, CancellationToken cancel)
        {
            int cells = p.N * p.N;
            p.rain = Rainfall(p, cancel);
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
            for (int i = 0; i < cells; i++) if (!p.IsSea(i)) p.height[i] = (short)Math.Max(0, ground[i]);
        }

        // ------------------------------------------------------------------ rain
        /// <summary>A west wind picks up water over the sea and drops it inland, most of all where the ground rises.</summary>
        static byte[] Rainfall(WorldPlan p, CancellationToken cancel)
        {
            int n = p.N, seed = GenNoise.Stream(p.Seed, Rain); var wet = new double[n * n];
            Rows(n, cancel, z =>
            {
                double air = 1;
                for (int x = 0; x < n; x++)
                {
                    int i = z * n + x;
                    if (p.IsSea(i)) { air = Math.Min(1, air + .05); wet[i] = air; continue; }
                    double rise = x > 0 ? Math.Max(0, p.Metres(i) - Math.Max(0, p.Metres(i - 1))) : 0;
                    wet[i] = air * .85 + Math.Min(.35, rise * .05);
                    air = Math.Max(.1, air - .0021 - rise * .0065);
                }
            });
            for (int pass = 0; pass < 2; pass++) { Blur(n, wet, 7, 1, n, cancel); Blur(n, wet, 7, n, 1, cancel); }
            double humidity = p.Settings.humidity / 100.0; var rain = new byte[n * n];
            Rows(n, cancel, row =>
            {
                for (int i = row * n; i < (row + 1) * n; i++)
                {
                    var (x, z) = p.Centre(i);
                    double v = .06 + .62 * wet[i] + .16 * (1 - Math.Min(1, p.ShoreMetres(i) / 900)) + .3 * GenNoise.Fbm(seed, x / 1400, z / 1400, 3) + (humidity - .5) * 1.1;
                    rain[i] = (byte)(Clamp01(v) * 255);
                }
            });
            return rain;
        }

        /// <summary>Box blur along lines: cells of one line are <paramref name="step"/> apart, lines start <paramref name="next"/> apart.</summary>
        static void Blur(int n, double[] v, int r, int step, int next, CancellationToken cancel) => Rows(n, cancel, line =>
        {
            var copy = new double[n]; int start = line * next; double sum = 0;
            for (int k = 0; k < n; k++) copy[k] = v[start + k * step];
            for (int k = -r; k <= r; k++) sum += copy[Math.Max(0, k)];
            for (int k = 0; k < n; k++)
            {
                v[start + k * step] = sum / (2 * r + 1);
                sum += copy[Math.Min(n - 1, k + r + 1)] - copy[Math.Max(0, k - r)];
            }
        });

        // ------------------------------------------------------------------ the way down
        /// <summary>Visits land from the sea inward, lowest rim first. Fills in <see cref="WorldPlan.down"/>, the level water would
        /// stand at, and the order of visits. Returns how many land cells there are.</summary>
        static int Flood(WorldPlan p, int[] ground, int[] level, int[] order)
        {
            int n = p.N, count = 0, seed = GenNoise.Stream(p.Seed, Wander); var heap = new Heap(n * 8); var seen = new bool[n * n];
            // Equal levels are taken in a hashed order, so rivers wander over flat ground instead of running straight.
            long Key(int i) => (long)level[i] << 40 | (long)(GenNoise.Hash(seed, i, 0) >> 12) << 20 | (long)i;
            for (int i = 0; i < seen.Length; i++) if (p.IsSea(i)) { seen[i] = true; level[i] = 0; p.down[i] = -1; heap.Push(Key(i)); }
            while (heap.Count > 0)
            {
                int i = (int)(heap.Pop() & 0xFFFFF), x = i % n, z = i / n;
                if (!p.IsSea(i)) order[count++] = i;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, nz = z + dz; if (nx < 0 || nz < 0 || nx >= n || nz >= n) continue;
                        int j = nz * n + nx; if (seen[j]) continue;
                        seen[j] = true; p.down[j] = i; level[j] = Math.Max(ground[j], level[i]); heap.Push(Key(j));
                    }
            }
            return count;
        }

        /// <summary>Turns each hollow into a lake, fills it, or cuts its rim lower when the lake would be too big or too deep.
        /// Returns true when a rim was cut, because the ways down have then changed.</summary>
        static bool Basins(WorldPlan p, int[] ground, int[] level, bool last)
        {
            int n = p.N; var seen = new bool[n * n]; var basin = new List<int>(); bool cut = false; var lakes = new List<int[]>();
            for (int s = 0; s < seen.Length; s++)
            {
                if (seen[s] || p.IsSea(s) || level[s] <= ground[s]) continue;
                basin.Clear(); basin.Add(s); seen[s] = true; int lowest = s;
                for (int k = 0; k < basin.Count; k++)
                {
                    int i = basin[k], x = i % n, z = i / n; if (ground[i] < ground[lowest]) lowest = i;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx, nz = z + dz; if (nx < 0 || nz < 0 || nx >= n || nz >= n) continue;
                            int j = nz * n + nx; if (seen[j] || p.IsSea(j) || level[j] <= ground[j]) continue;
                            seen[j] = true; basin.Add(j);
                        }
                }
                int depth = level[lowest] - ground[lowest];
                if (basin.Count < SmallLake || depth < ShallowLake) { foreach (int i in basin) ground[i] = level[i]; continue; }
                // Most hollows drain through their rims into a longer river; about a third stay lakes.
                bool fits = basin.Count <= LargeLake && depth <= DeepLake, keep = GenNoise.Unit(GenNoise.Stream(p.Seed, Keep), lowest, 0) < .35;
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
            // A river starts once 0.3 km² (density 1) to 0.022 km² (density 100) drains into it. Flow counts rain in 1/255ths, so half rain over one cell is about 128.
            double area = 1 / (1 / .3 + (1 / .022 - 1 / .3) * (density - 1) / 99), enough = area * 1e6 / (WorldPlan.Cell * WorldPlan.Cell) * 128;
            int n = p.N; var floor = new int[n * n]; var above = new int[n * n];
            for (int k = 0; k < land; k++) // downstream first: water may not sink below a lake it has yet to reach, or one beside it
            {
                int i = order[k], d = p.down[i]; above[i] = int.MaxValue;
                floor[i] = p.IsLake(i) ? p.water[i] : Math.Max(Mouth, p.IsSea(d) ? 0 : floor[d]);
                if (p.IsLake(i) || p.flow[i] < enough) continue;
                p.river[i] = (byte)Math.Min(40, 2 + 1.6 * Math.Sqrt(p.flow[i] / enough));
                int x = i % n, z = i / n;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, nz = z + dz; if (nx < 0 || nz < 0 || nx >= n || nz >= n) continue;
                        int j = nz * n + nx; if (p.IsLake(j)) floor[i] = Math.Max(floor[i], p.water[j]);
                    }
            }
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

        /// <summary>Lowers the land beside rivers into valleys, then makes sure every bank stands above its water.</summary>
        static void Valleys(WorldPlan p, int[] ground)
        {
            int n = p.N;
            for (int i = 0; i < p.river.Length; i++)
            {
                if (p.river[i] == 0) continue;
                int x = i % n, z = i / n, r = Math.Min(14, 3 + p.river[i] / 2);
                for (int dz = -r; dz <= r; dz++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        int nx = x + dx, nz = z + dz; if (nx < 0 || nz < 0 || nx >= n || nz >= n || dx * dx + dz * dz > r * r) continue;
                        int j = nz * n + nx; if (p.IsSea(j) || p.water[j] != Dry) continue;
                        double d = Math.Sqrt(dx * dx + dz * dz), rise = d * WorldPlan.Cell * (.03 + .5 * (d / r) * (d / r)) * Metre;
                        ground[j] = Math.Min(ground[j], p.water[i] + (int)rise);
                    }
            }
            for (int i = 0; i < p.water.Length; i++)
            {
                if (p.water[i] == Dry) continue;
                int x = i % n, z = i / n;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, nz = z + dz; if (nx < 0 || nz < 0 || nx >= n || nz >= n) continue;
                        int j = nz * n + nx; if (!p.IsSea(j) && p.water[j] == Dry) ground[j] = Math.Max(ground[j], p.water[i] + Metre / 4);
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
            int n = p.N, seed = GenNoise.Stream(p.Seed, Uneven);
            for (int k = 0; k < land; k++)
            {
                int i = order[k], x = i % n, z = i / n; double best = 0;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, nz = z + dz; if (nx < 0 || nz < 0 || nx >= n || nz >= n) continue;
                        int j = nz * n + nx; if (level[j] >= level[i]) continue; // lower means nearer the sea, so this cannot make a loop
                        double fall = (level[i] - level[j]) * (dx != 0 && dz != 0 ? .70710678118654757 : 1) * (.6 + .8 * GenNoise.Unit(seed, i, j));
                        if (fall > best) { best = fall; p.down[i] = j; }
                    }
            }
        }
}
}
