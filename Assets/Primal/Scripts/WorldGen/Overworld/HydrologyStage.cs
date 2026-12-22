using System;
using System.Collections.Generic;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>
    /// Drainage of overworld planets. As in <see cref="WaterStage"/>, water floods inward from the sea through the lowest rims, so every way
    /// down ends in the sea. Streams start where enough rain has gathered, join, widen, step down hills in pools and falls, and cut the
    /// valleys they run in. Any height field will do.
    /// </summary>
    static partial class HydrologyStage
    {
        const int Wander = 1200, Uneven = 1201, Keep = 1202, Ponds = 1203, Falls = 1204, Plains = 1205, Mouths = 1206, Swamps = 1209; // 1207, 1208 and 1210 are PlanetGroundRivers'
        const short Dry = WorldPlan.Dry;
        const int Metre = WorldPlan.Steps, Cell = WorldPlan.Cell;
        /// <summary>Lowest river surface, a little over the sea, so a river mouth stays above its bed.</summary>
        const int Mouth = 10;
        /// <summary>Water that runs off one cell in ordinary rain (128).</summary>
        const int Ordinary = 129;
        /// <summary>Cells a stream must be long, unless it comes from a lake.</summary>
        const int Shortest = 5;

        public static void Run(WorldPlan p, CancellationToken cancel)
        {
            var w = new Work(p); w.Slopes(cancel); w.Draw(); w.DigPonds();
            for (int pass = 0; ; pass++) { cancel.ThrowIfCancellationRequested(); w.Flood(); if (!w.Basins(pass >= 9)) break; }
            w.Downhill(); w.Gather(cancel); w.Surfaces(); w.Deltas(); cancel.ThrowIfCancellationRequested();
            w.Valleys(); w.Pools(); w.Banks(); w.Slump(); w.Finish(); cancel.ThrowIfCancellationRequested(); w.Wet(cancel);
        }

        /// <summary>One plan's drainage while it is worked out. Heights and levels are in steps of 1/32 m.</summary>
        sealed partial class Work
        {
            readonly WorldPlan p; readonly int cells, density; int land;
            /// <summary>The real ground, and the ground as water sees it: a little uneven, so that streams wander over plains.</summary>
            readonly int[] ground, route;
            /// <summary>Level water would stand at, land cells from the sea upward, and each one's place in that order. Water only ever goes to an earlier cell, so it cannot run in a circle.</summary>
            readonly int[] level, order, rank;
            /// <summary>Cells that drain through each one, whatever the rain; surfaces of streams and beds of dry channels.</summary>
            readonly int[] area, bed;
            /// <summary>Flow where a cell's water comes to the sea, and what its own flow counts for (<see cref="Weigh"/>).</summary>
            readonly int[] mouth, weight;
            readonly bool[] wash, dug, hollow;

            public Work(WorldPlan p)
            {
                this.p = p; cells = p.Cells; density = p.Settings.rivers; ground = new int[cells]; route = new int[cells]; level = new int[cells]; order = new int[cells]; rank = new int[cells];
                area = new int[cells]; bed = new int[cells]; mouth = new int[cells]; weight = new int[cells]; wash = new bool[cells]; dug = new bool[cells]; hollow = new bool[cells];
                p.down = new int[cells]; p.flow = new int[cells]; p.water = new short[cells]; p.river = new byte[cells]; for (int i = 0; i < cells; i++) p.water[i] = Dry;
            }

            bool Land(int i) => !p.IsSea(i);
            /// <summary>Ice sheets and glaciers. Water runs under them and comes out at their edge.</summary>
            bool Ice(int i) => p.cover[i] == (byte)Surface.IceSheet || p.cover[i] == (byte)Surface.Glacier;
            double Noise(int seed, int i, double metres, int octaves) { double s = p.Globe / metres; return GenNoise.Fbm(seed, p.dirX[i] * s, p.dirY[i] * s, p.dirZ[i] * s, octaves); }

            public void Slopes(CancellationToken cancel)
            {
                int seed = GenNoise.Stream(p.Seed, Wander);
                Rows(p.Rows, cancel, row =>
                {
                    for (int i = row * p.N; i < (row + 1) * p.N; i++) if (Land(i)) { ground[i] = p.height[i]; route[i] = Math.Max(0, ground[i] + (int)Math.Floor(2.2 * Metre * Noise(seed, i, 150, 3))); }
                });
            }

            /// <summary>Larger streams draw the land round them down a little, as water sees it, so that on gentle ground small ones turn to them instead of running to the sea side by side.</summary>
            public void Draw()
            {
                if (density == 0) return; Flood(); var dip = new int[cells];
                for (int k = land - 1; k >= 0; k--) { int i = order[k], d = p.down[i]; area[i]++; if (Land(d)) area[d] += area[i]; }
                for (int k = 0; k < land; k++)
                {
                    int i = order[k]; if (area[i] < 120) continue; double size = Math.Sqrt(area[i]), deep = Math.Min(3.5, size * .12) * Metre, far = Math.Min(10, 4 + size / 6); int r = (int)far;
                    for (int dz = -r; dz <= r; dz++)
                        for (int dx = -r; dx <= r; dx++) { double d = Math.Sqrt(dx * dx + dz * dz); if (d >= far) continue; int j = p.Step(i, dx, dz); dip[j] = Math.Max(dip[j], (int)(deep * (1 - d / far))); }
                }
                for (int i = 0; i < cells; i++) route[i] = Math.Max(0, route[i] - dip[i]);
            }

            /// <summary>Hollows for ponds and small lakes on level ground where it rains. The flood then fills them to their own rims, so each has one level and an outlet.</summary>
            public void DigPonds()
            {
                if (density == 0) return; int seed = GenNoise.Stream(p.Seed, Ponds);
                for (int i = 0; i < cells; i++)
                {
                    if (!Land(i) || Ice(i) || GenNoise.Unit(seed, i, 0) > .006 * Math.Min(1.6, density / 50.0) * Smooth(45, 150, p.rain[i])) continue;
                    double size = GenNoise.Unit(seed, i, 1), r = 1.8 + 5.5 * size * size * size; int far = (int)r + 2, low = int.MaxValue, high = 0; bool free = true;
                    for (int dz = -far; dz <= far && free; dz++)
                        for (int dx = -far; dx <= far; dx++)
                        {
                            double d = Math.Sqrt(dx * dx + dz * dz); if (d > r + 1.5) continue; int j = p.Step(i, dx, dz); if (!Land(j) || dug[j]) { free = false; break; }
                            if (d > r) { low = Math.Min(low, route[j]); high = Math.Max(high, route[j]); }
                        }
                    if (!free || low < 2 * Metre || high - low > (4 + r) * Metre) continue;
                    for (int dz = -far; dz <= far; dz++)
                        for (int dx = -far; dx <= far; dx++)
                        {
                            int j = p.Step(i, dx, dz); double q = Math.Sqrt(dx * dx + dz * dz) / (r * (.72 + .85 * Noise(seed, j, 75, 2))); if (q >= 1) continue;
                            int to = Math.Max(0, low - (int)((.7 + .55 * r) * Metre * (1 - q * q)) - Metre / 4); route[j] = Math.Min(route[j], to); ground[j] = Math.Min(ground[j], to); dug[j] = true;
                        }
                }
            }

            /// <summary>Visits land from the sea inward, lowest rim first. Fills in the way down, the level water would stand at and the order of visits.</summary>
            public void Flood()
            {
                int seed = GenNoise.Stream(p.Seed, Wander); land = 0; var heap = new Heap(p.N * 8); var seen = new bool[cells];
                const int bits = 21; // enough for the 2,000,000 cells of the largest world
                long Key(int i) => (long)level[i] << (bits + 20) | (long)(GenNoise.Hash(seed, i, 0) >> 12) << bits | (long)i;
                for (int i = 0; i < cells; i++) if (!Land(i)) { seen[i] = true; level[i] = 0; p.down[i] = -1; for (int k = 0; k < 9; k++) if (Land(p.Step(i, k % 3 - 1, k / 3 - 1))) { heap.Push(Key(i)); break; } }
                while (heap.Count > 0)
                {
                    int i = (int)(heap.Pop() & ((1L << bits) - 1)); if (Land(i)) { rank[i] = land; order[land++] = i; } else rank[i] = -1;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++) { int j = p.Step(i, dx, dz); if (seen[j]) continue; seen[j] = true; p.down[j] = i; level[j] = Math.Max(route[j], level[i]); heap.Push(Key(j)); }
                }
            }

            /// <summary>Turns each hollow into a lake, fills it, or cuts its rim lower. Returns true when a rim was cut, because the ways down have then changed.</summary>
            public bool Basins(bool last)
            {
                var seen = new bool[cells]; var basin = new List<int>(); var lakes = new List<int[]>(); bool cut = false; int seed = GenNoise.Stream(p.Seed, Keep), large = Math.Min(1953, cells / 40);
                for (int s = 0; s < cells; s++)
                {
                    if (seen[s] || !Land(s) || level[s] <= route[s]) continue;
                    basin.Clear(); basin.Add(s); seen[s] = true; int lowest = s; bool pond = false;
                    for (int k = 0; k < basin.Count; k++)
                    {
                        int i = basin[k]; if (route[i] < route[lowest]) lowest = i; pond |= dug[i];
                        for (int dz = -1; dz <= 1; dz++)
                            for (int dx = -1; dx <= 1; dx++) { int j = p.Step(i, dx, dz); if (seen[j] || !Land(j) || level[j] <= route[j]) continue; seen[j] = true; basin.Add(j); }
                    }
                    int depth = level[lowest] - route[lowest];
                    if (basin.Count < 4 || depth < Metre * 3 / 4 || level[lowest] < Metre || Ice(lowest)) { foreach (int i in basin) route[i] = level[i]; continue; }
                    // Dry country keeps few lakes; its hollows stand open and empty.
                    bool fits = basin.Count <= large && depth <= 10 * Metre, keep = pond || GenNoise.Unit(seed, lowest, 0) < .7 * Smooth(35, 110, p.rain[lowest]);
                    if (fits && keep || last) { lakes.Add(basin.ToArray()); continue; }
                    int to = route[lowest] + (keep ? Math.Min(8 * Metre, depth / 2) : 0); bool over = false; if (!keep) foreach (int i in basin) hollow[i] = true;
                    for (int i = lowest; i >= 0 && Land(i); i = p.down[i])
                    {
                        over |= level[i] <= route[i]; if (over && route[i] <= to) break;
                        if (route[i] > to) { route[i] = to; ground[i] = Math.Min(ground[i], to); }
                    }
                    cut = true;
                }
                if (cut) return true;
                foreach (var lake in lakes) foreach (int i in lake) { p.water[i] = (short)level[i]; ground[i] = Math.Min(Math.Min(ground[i], route[i]), level[i] - Metre * 3 / 10); }
                return false;
            }

            /// <summary>Sends each cell's water down its steepest slope rather than to its lowest neighbour. Slopes are judged a little unevenly, which keeps streams on smooth ground from running side by side. Lakes keep their one outlet.</summary>
            public void Downhill()
            {
                int seed = GenNoise.Stream(p.Seed, Uneven);
                for (int k = 0; k < land; k++)
                {
                    int i = order[k]; if (p.IsLake(i)) continue; double best = 0;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int j = p.Step(i, dx, dz); if (level[j] >= level[i]) continue; // lower means earlier in the order
                            double fall = (level[i] - level[j]) * (dx != 0 && dz != 0 ? .70710678118654757 : 1) * (.55 + .9 * GenNoise.Unit(seed, i, j)); if (fall > best) { best = fall; p.down[i] = j; }
                        }
                }
            }

            // ------------------------------------------------------------------ streams
            /// <summary>Gathers the rain and decides where it runs as a stream.</summary>
            public void Gather(CancellationToken cancel)
            {
                var runoff = new int[cells]; double all = 0;
                // Dry ground drinks most of its rain, and snow and ice hold theirs.
                Rows(p.Rows, cancel, row => { for (int i = row * p.N; i < (row + 1) * p.N; i++) runoff[i] = 1 + (int)(p.rain[i] * p.rain[i] / 128.0 * (.12 + .88 * Smooth(12, 40, p.temperature[i]))); });
                for (int k = 0; k < land; k++) all += runoff[order[k]];
                int enough = int.MaxValue; bool[] stream = null;
                for (int pass = 0; pass < 4; pass++)
                {
                    cancel.ThrowIfCancellationRequested(); for (int k = 0; k < land; k++) { p.flow[order[k]] = runoff[order[k]]; area[order[k]] = 1; }
                    for (int k = land - 1; k >= 0; k--) { int i = order[k], d = p.down[i]; if (Land(d)) { p.flow[d] += p.flow[i]; area[d] += area[i]; } }
                    Weigh(all / land * 400); if (density > 0 && land > 0) enough = Enough(all / land / Ordinary);
                    stream = Marked(enough); if (pass < 3) Capture(stream);
                }
                for (int i = 0; i < cells; i++)
                {
                    if (stream[i]) p.river[i] = (byte)Wide(p.flow[i] / (double)Ordinary * Cell * Cell / 1e6);
                    else wash[i] = Land(i) && !p.IsLake(i) && !Ice(i) && area[i] * 90L >= enough && p.flow[i] < area[i] * 45L; // dry country: water only after rain
                }
            }

            /// <summary>Metres across, by the km² of ordinary rain gathered: 4 m for a brook, 10 m and deep enough to swim from about a seventh of a km².</summary>
            static double Wide(double km) => Math.Min(36, 2 + 9 * Math.Sqrt(km) + 30 * km);

            /// <summary>What a cell's flow counts for when streams are chosen: more in a large river's basin, so that it has tributaries, and less in a small one that runs straight to the sea.</summary>
            void Weigh(double usual)
            {
                for (int k = 0; k < land; k++) { int i = order[k], d = p.down[i]; mouth[i] = Land(d) ? mouth[d] : p.flow[i]; weight[i] = (int)(p.flow[i] * Math.Max(.4, Math.Min(3, mouth[i] / usual))); }
            }

            /// <summary>The flow from which water runs all year, chosen so that the wanted length of stream comes out on any land: about 3 km for a km² at 50, less on a dry planet.</summary>
            int Enough(double climate)
            {
                double share = .064 * density / 50 * Math.Min(1.15, Math.Max(.2, climate)); var many = new int[4097]; const int bin = Ordinary / 2; int left = (int)(share * land), least = 5 * Ordinary;
                for (int k = 0; k < land; k++) if (!p.IsLake(order[k])) many[Math.Min(4096, weight[order[k]] / bin)]++;
                for (int b = 4096; b > 0; b--) if ((left -= many[b]) <= 0) return Math.Max(least, b * bin);
                return least;
            }

            /// <summary>Stream cells: enough water, not too short, and always from a lake's outlet on. Ice only carries on streams that come to it. Whatever has water passes it on, so no stream can stop on dry land.</summary>
            bool[] Marked(int enough)
            {
                var stream = new bool[cells]; var reach = new int[cells]; var main = new int[cells]; var whole = new int[cells]; for (int i = 0; i < cells; i++) main[i] = -1;
                for (int k = land - 1; k >= 0; k--) // upstream first: how far back each stream goes; a lake feeds one of any length
                {
                    int i = order[k], d = p.down[i]; if (p.IsLake(i)) reach[i] = Shortest; else if (stream[i] = weight[i] >= enough && !Ice(i)) reach[i]++; else continue;
                    if (reach[i] > reach[d]) { reach[d] = reach[i]; main[d] = i; }
                }
                for (int k = 0; k < land; k++)
                {
                    int i = order[k], d = p.down[i]; if (!stream[i]) continue;
                    whole[i] = Land(d) && stream[d] && main[d] == i ? whole[d] : reach[i]; if (whole[i] < Shortest) stream[i] = false;
                }
                for (int k = land - 1; k >= 0; k--) { int i = order[k], d = p.down[i]; if ((stream[i] || p.IsLake(i)) && Land(d) && !p.IsLake(d)) stream[d] = true; }
                return stream;
            }

            /// <summary>Lets streams that run side by side join, takes out corners that they would cut, and undoes crossings.</summary>
            void Capture(bool[] stream)
            {
                for (int k = 0; k < land; k++)
                {
                    int i = order[k]; if (!stream[i]) continue; int to = -1; long most = -1;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int j = p.Step(i, dx, dz); if (j == i || !Land(j) || rank[j] >= rank[i] || !stream[j] && !p.IsLake(j)) continue;
                            long size = p.IsLake(j) ? long.MaxValue : p.flow[j]; if (size > most) { most = size; to = j; }
                        }
                    if (to >= 0) p.down[i] = to;
                }
                for (int i = 0; i < cells; i++) // two streams over one corner of four cells
                    for (int side = -1; side <= 1; side += 2)
                    {
                        if (!stream[i]) break; int o = p.Step(i, side, 1), a = p.Step(i, side, 0), b = p.Step(i, 0, 1); if (!stream[o] || !stream[a] || !stream[b]) continue;
                        if (p.down[i] != o && p.down[o] != i || p.down[a] != b && p.down[b] != a) continue;
                        int u = p.down[i] == o ? i : o, v = p.down[a] == b ? a : b; if (rank[v] < rank[u]) p.down[u] = v; else p.down[v] = u;
                    }
            }

            /// <summary>Stream surfaces: under the ground, never above the cell they come from, level through pools and steep where hills step down.</summary>
            public void Surfaces()
            {
                var floor = new int[cells]; var above = new int[cells]; int seed = GenNoise.Stream(p.Seed, Falls);
                for (int k = 0; k < land; k++) // downstream first: water may not sink below a lake it has yet to reach, or one beside it
                {
                    int i = order[k], d = p.down[i]; above[i] = int.MaxValue; floor[i] = p.IsLake(i) ? p.water[i] : Math.Max(Mouth, Land(d) ? floor[d] : 0); if (p.river[i] == 0) continue;
                    for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) { int j = p.Step(i, dx, dz); if (Land(j) && p.IsLake(j)) floor[i] = Math.Max(floor[i], p.water[j]); }
                }
                for (int k = land - 1; k >= 0; k--) // upstream first
                {
                    int i = order[k], d = p.down[i]; if (p.IsLake(i)) bed[i] = p.water[i]; else if (p.river[i] == 0 && !wash[i]) continue;
                    else bed[i] = Math.Max(floor[i], Math.Min(above[i], ground[i] - Metre / 2 - p.river[i] * Metre / 30 - (wash[i] ? Metre : 0)));
                    if (Land(d)) above[d] = Math.Min(above[d], bed[i]);
                }
                for (int k = 0; k < land; k++) // downstream first: a pool reaches back until the ground has risen by a whole fall
                {
                    int i = order[k], d = p.down[i]; if (p.river[i] == 0) continue; int e = i, n = 0; while (n < 4 && Land(e) && !p.IsLake(e)) { e = p.down[e]; n++; }
                    double grade = (bed[i] - (Land(e) ? bed[e] : 0)) / (double)(n * Cell * Metre), fall = grade < .03 ? 0 : (1.2 + 3.6 * (.5 + .5 * Noise(seed, i, 120, 1))) * Smooth(.02, .09, grade);
                    int below = Land(d) ? bed[d] : Mouth; if (!Land(d) || p.IsLake(d)) fall = 1000; // a stream comes to the sea or a lake at its level, and falls over a cliff in the notch it has cut there
                    if (bed[i] - below < fall * Metre) bed[i] = Math.Max(floor[i], below);
                    bed[i] = Math.Max(floor[i], Math.Min(bed[i], below + 12 * Metre)); // higher falls wear back into a gorge of several
                    p.water[i] = (short)bed[i];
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
    }
}
