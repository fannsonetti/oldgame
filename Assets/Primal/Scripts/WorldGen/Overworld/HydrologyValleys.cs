using System;
using System.Collections.Generic;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>What water does to the land: deltas, valleys and flood plains, banks, and how wet the ground is.</summary>
    static partial class HydrologyStage
    {
        sealed partial class Work
        {
            /// <summary>Fall of the water per metre over the next few cells.</summary>
            double Grade(int i) { int e = i, n = 0; while (n < 4 && Land(e) && !p.IsLake(e)) { e = p.down[e]; n++; } return n == 0 ? 0 : Math.Max(0, bed[i] - (Land(e) ? bed[e] : 0)) / (double)(n * Cell * Metre); }

            /// <summary>The stream or lake that feeds a cell most, or -1.</summary>
            int Main(int i)
            {
                int best = -1; for (int k = 0; k < 9; k++) { int j = p.Step(i, k % 3 - 1, k / 3 - 1); if (j != i && Land(j) && p.down[j] == i && p.water[j] != Dry && (best < 0 || p.flow[j] > p.flow[best])) best = j; }
                return best;
            }

            /// <summary>A larger river that comes over low land to a shallow sea parts into arms among marshes.</summary>
            public void Deltas()
            {
                int seed = GenNoise.Stream(p.Seed, Mouths); var delta = new List<int>(); var ends = new List<int>(); for (int k = 0; k < land; k++) if (!Land(p.down[order[k]]) && p.river[order[k]] >= 8) ends.Add(order[k]);
                foreach (int end in ends)
                {
                    int shallow = 0, sea = 0; for (int dz = -5; dz <= 5; dz++) for (int dx = -5; dx <= 5; dx++) { int j = p.Step(end, dx, dz); if (!Land(j)) { sea++; if (p.height[j] > -7 * Metre) shallow++; } }
                    if (shallow * 2 < sea) continue;
                    var trunk = new List<int> { end }; int length = 5 + p.river[end] / 2; while (trunk.Count < length) { int up = Main(trunk[trunk.Count - 1]); if (up < 0 || p.river[up] == 0 || p.water[up] > Metre || ground[up] > 5 * Metre) break; trunk.Add(up); }
                    if (trunk.Count < 4) continue; int arms = 0; delta.AddRange(trunk);
                    for (int k = trunk.Count - 1; k >= 3 && arms < 3; k -= 2)
                    {
                        var arm = Arm(trunk[k], trunk[k - 1], seed, length * 2); if (arm == null) continue;
                        int width = Math.Max(3, p.river[trunk[k]] * 45 / 100), water = p.water[trunk[k]];
                        for (int n = 0; n < arm.Count; n++)
                        {
                            int i = arm[n]; if (n > 0) water = Math.Max(Mouth, Math.Min(water, ground[i] - Metre / 2)); p.river[i] = (byte)width; p.water[i] = (short)water; bed[i] = water; wash[i] = false; if (n + 1 < arm.Count) p.down[i] = arm[n + 1];
                        }
                        delta.AddRange(arm); arms++;
                    }
                }
                foreach (int i in delta)
                    for (int dz = -4; dz <= 4; dz++)
                        for (int dx = -4; dx <= 4; dx++)
                        {
                            int j = p.Step(i, dx, dz), d2 = dx * dx + dz * dz; if (d2 > 18 || !Land(j) || p.IsLake(j) || ground[j] > 6 * Metre) continue;
                            ground[j] = Math.Min(ground[j], Math.Max((int)p.water[i], Mouth) + Metre / 3 + d2 * Metre / 24); p.landform[j] = (byte)Landform.Delta;
                        }
            }

            /// <summary>A way for a second arm from a river cell to the sea, clear of other water; null if there is none.</summary>
            List<int> Arm(int from, int next, int seed, int most)
            {
                var way = new List<int>(); int at = from;
                while (way.Count < most)
                {
                    int best = -1; double least = double.MaxValue;
                    for (int k = 0; k < 9; k++)
                    {
                        int j = p.Step(at, k % 3 - 1, k / 3 - 1); if (j == at || way.Contains(j)) continue;
                        if (!Land(j)) { if (way.Count < 3) continue; p.down[at] = j; return way; }
                        if (p.water[j] != Dry || ground[j] > 4 * Metre || p.shore[j] > p.shore[at] + 5) continue;
                        int crowd = 0; for (int n = 0; n < 9; n++) { int o = p.Step(j, n % 3 - 1, n / 3 - 1); if (o != from && p.water[o] != Dry || way.Count > 0 && o != at && way.Contains(o)) crowd++; }
                        if (crowd > (way.Count == 0 ? 2 : way.Count == 1 ? 1 : 0)) continue;
                        double cost = p.shore[j] + 6 * GenNoise.Unit(seed, j, 1) + 8 * crowd; if (cost < least) { least = cost; best = j; }
                    }
                    if (best < 0) return null; way.Add(best); at = best;
                }
                return null;
            }

            /// <summary>Lowers the land beside streams into valleys: a flat floor where the river is slow, steep sides where it is quick. Dry channels are cut the same way.</summary>
            public void Valleys()
            {
                int seed = GenNoise.Stream(p.Seed, Plains); var was = (int[])ground.Clone();
                for (int k = 0; k < land; k++)
                {
                    int i = order[k]; if (p.river[i] == 0 && !wash[i]) continue; double grade = Grade(i), level = 1 - Smooth(.012, .07, grade), w = 1 + .55 * p.river[i]; // more than this and rivers undermine the ranges they pass
                    double floor = wash[i] ? 3 : w / 2 + 3 + level * w * Math.Max(.6, 2.6 + 2.4 * Noise(seed, i, 260, 2)), reach = wash[i] ? 40 : 40 + 3.4 * w; int r = Math.Min(14, (int)((floor + reach) / Cell) + 1), rise = Metre * 3 / 10;
                    bool plain = level > .5 && p.river[i] >= 8 && p.water[i] != Dry;
                    for (int dz = -r; dz <= r; dz++)
                        for (int dx = -r; dx <= r; dx++)
                        {
                            double d = Math.Sqrt(dx * dx + dz * dz) * Cell, x = Math.Max(0, d - floor); if (x > reach) continue; int j = p.Step(i, dx, dz); if (!Land(j) || p.water[j] != Dry && j != i) continue;
                            double far = x / reach; int to = bed[i] + rise + (int)((x * (.05 + .42 * (1 - level) + .004 * x) + 30 * far * far * far * far) * Metre); if (ground[j] > to) ground[j] = to;
                            var form = (Landform)p.landform[j]; if (form == Landform.Delta || form == Landform.Floodplain || was[j] > to + 40 * Metre) continue;
                            if (plain && x <= 0 && ground[j] < bed[i] + 2 * Metre) p.landform[j] = (byte)Landform.Floodplain;
                            else if (x <= 16 && grade > .1 && was[j] - bed[i] > 3 * Metre) p.landform[j] = (byte)Landform.Ravine;
                            else if (x <= (p.river[i] < 6 ? 10 : 24) && form != Landform.Ravine && (d < Cell || was[j] - bed[i] < 12 * Metre)) p.landform[j] = (byte)Landform.Valley;
                        }
                }
                // Shores slope gently into a lake for some way instead of standing round it like the wall of a pit.
                for (int i = 0; i < cells; i++) if (Land(i) && p.IsLake(i)) for (int dz = -4; dz <= 4; dz++) for (int dx = -4; dx <= 4; dx++)
                        {
                            double d = Math.Sqrt(dx * dx + dz * dz) - 1; int j = p.Step(i, dx, dz); if (d > 3.2 || !Land(j) || p.water[j] != Dry) continue; d = Math.Max(0, d); ground[j] = Math.Min(ground[j], p.water[i] + (int)((.5 + .9 * d + 1.3 * d * d) * Metre));
                        }
                for (int i = 0; i < cells; i++) if (Land(i) && (p.IsLake(i) || hollow[i] && p.landform[i] <= (byte)Landform.Rolling)) p.landform[i] = (byte)Landform.Basin;
            }

            /// <summary>Shallow pools of one to three cells over the wet floors of basins, deltas, flood plains and level valleys, where it is mild or hot. Each spills through a short creek into water that is already there, so it has an outlet like any lake.</summary>
            public void Pools()
            {
                if (density == 0) return; int seed = GenNoise.Stream(p.Seed, Swamps); var way = new List<int>(); var pool = new List<int>();
                bool Floor(int i) => Land(i) && p.water[i] == Dry && !Ice(i) && p.landform[i] is (byte)Landform.Basin or (byte)Landform.Delta or (byte)Landform.Floodplain or (byte)Landform.Valley or (byte)Landform.Plain or (byte)Landform.Rolling;
                // Free of all water but what is named: other pools and streams keep their own banks.
                bool Clear(int i, int but) { for (int n = 0; n < 9; n++) { int j = p.Step(i, n % 3 - 1, n / 3 - 1); if (!Land(j) || p.water[j] != Dry && j != but) return false; } return true; }
                for (int i = 0; i < cells; i++)
                {
                    if (!Floor(i) || p.temperature[i] < 97 || GenNoise.Unit(seed, i, 0) > .3 || !Clear(i, -1)) continue;
                    way.Clear(); int end = p.down[i]; while (way.Count < 5 && Land(end) && p.water[end] == Dry) { way.Add(end); end = p.down[end]; }
                    if (way.Count == 0 || !Land(end) || p.water[end] == Dry) continue;
                    double above = Math.Max(0, ground[i] - p.water[end]) / (double)Metre, away = way.Count * Cell; if ((.22 + .78 / (1 + away * away / 14000)) / (1 + above * above / 9) * (.45 + .55 * Smooth(20, 150, p.rain[i])) < .6) continue; // as Wet will find it, before the pool itself wets the ground
                    int low = int.MaxValue, high = 0; for (int n = 0; n < 9; n++) { int j = p.Step(i, n % 3 - 1, n / 3 - 1); low = Math.Min(low, ground[j]); high = Math.Max(high, ground[j]); }
                    int level = Math.Max(p.water[end], low - Metre / 8); bool free = high - low < 2 * Metre && level - p.water[end] < 2 * Metre;
                    for (int k = 0; k < way.Count && free; k++) free = k + 1 < way.Count ? Clear(way[k], -1) : Clears(way[k], end); if (!free) continue;
                    pool.Clear(); pool.Add(i); int size = 1 + (int)(3 * GenNoise.Unit(seed, i, 1)), turn = (int)(4 * GenNoise.Unit(seed, i, 2));
                    for (int k = 0; k < 4 && pool.Count < size; k++) { int q = k + turn & 3, j = p.Step(i, q == 0 ? 1 : q == 2 ? -1 : 0, q == 1 ? 1 : q == 3 ? -1 : 0); if (Floor(j) && !way.Contains(j) && Clear(j, -1) && Math.Abs(ground[j] - level) < Metre) pool.Add(j); }
                    foreach (int j in pool) { if (j != i) p.down[j] = i; p.water[j] = (short)level; bed[j] = level; wash[j] = false; ground[j] = level - Metre * 3 / 10 - (int)(Metre / 5 * GenNoise.Unit(seed, j, 3)); }
                    int water = level;
                    for (int k = 0; k < way.Count; k++)
                    {
                        int j = way[k]; bool beside = false; for (int n = 0; n < 9; n++) beside |= pool.Contains(p.Step(j, n % 3 - 1, n / 3 - 1)); // level with the pool while it runs beside it
                        if (!beside) water = Math.Max(p.water[end], Math.Min(water, ground[j] - Metre / 2)); p.river[j] = (byte)(p.river[end] == 0 ? 3 : Math.Min(3, (int)p.river[end])); p.water[j] = (short)water; bed[j] = water; wash[j] = false;
                    }
                }
            }

            /// <summary>Whether the last cell of a creek touches no water but the cells round its end, and does not cut across a stream to reach it.</summary>
            bool Clears(int i, int end)
            {
                int x = 0, z = 0; for (int n = 0; n < 9; n++) if (p.Step(i, n % 3 - 1, n / 3 - 1) == end) { x = n % 3 - 1; z = n / 3 - 1; }
                if (x != 0 && z != 0 && p.water[p.Step(i, x, 0)] != Dry && p.water[p.Step(i, 0, z)] != Dry) return false;
                for (int n = 0; n < 9; n++) { int j = p.Step(i, n % 3 - 1, n / 3 - 1); if (!Land(j)) return false; if (p.water[j] != Dry && p.water[j] > p.water[end] + Metre / 2) return false; if (p.water[j] != Dry && p.IsLake(j) && j != end && !p.IsLake(end)) return false; }
                return true;
            }

            /// <summary>Lowest that ground may be beside water.</summary>
            int[] Least()
            {
                var least = new int[cells];
                for (int i = 0; i < cells; i++)
                {
                    if (p.water[i] == Dry) continue; bool lake = p.IsLake(i); int r = lake ? 2 : 1;
                    for (int dz = -r; dz <= r; dz++)
                        for (int dx = -r; dx <= r; dx++)
                        {
                            bool near = dx * dx + dz * dz <= 2; int j = p.Step(i, dx, dz); if (p.water[j] != Dry) continue;
                            // The second ring keeps a lake's shore from falling away again, except where its outlet leaves.
                            if (!near) { bool stream = false; for (int n = 0; n < 9 && !stream; n++) stream = p.river[p.Step(j, n % 3 - 1, n / 3 - 1)] != 0; if (stream) continue; }
                            least[j] = Math.Max(least[j], p.water[i] + (!near ? Metre / 8 : lake ? Metre / 2 : Metre / 4));
                        }
                }
                return least;
            }
            int[] least;

            public void Banks() { least = Least(); for (int i = 0; i < cells; i++) if (Land(i) && p.water[i] == Dry) ground[i] = Math.Max(ground[i], least[i]); }

            /// <summary>Wears down the walls that cutting left to slopes that rock can hold, about 50 degrees. Escarpments may stand steeper, and banks stay above their water.</summary>
            public void Slump()
            {
                const int step = 19 * Metre, across = 26 * Metre; var open = new Queue<int>(); for (int i = 0; i < cells; i++) if (Land(i) && ground[i] < p.height[i]) open.Enqueue(i);
                while (open.Count > 0)
                {
                    int i = open.Dequeue();
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int j = p.Step(i, dx, dz); if (!Land(j) || p.water[j] != Dry) continue; int most = Math.Max(least[j], ground[i] + (dx != 0 && dz != 0 ? across : step) * (p.landform[j] == (byte)Landform.Escarpment ? 3 : 1)); if (ground[j] <= most) continue;
                            ground[j] = most; open.Enqueue(j);
                        }
                }
            }

            public void Finish()
            {
                for (int i = 0; i < cells; i++) if (Land(i)) p.height[i] = (short)Math.Max(0, p.river[i] != 0 ? Math.Min(ground[i], p.water[i] - Metre / 4 - p.river[i] * Metre / 16) : p.IsLake(i) ? Math.Min(ground[i], p.water[i] - Metre * 3 / 10) : ground[i]);
            }

            /// <summary>Wetness from the height above the water that a cell drains to, the distance to it, the ground drained through the cell, its slope and the rain.</summary>
            public void Wet(CancellationToken cancel)
            {
                var fresh = new bool[cells]; bool any = false; for (int i = 0; i < cells; i++) any |= fresh[i] = p.water[i] != Dry; var far = any ? Distance(p, fresh) : null; var drain = new int[cells]; var wet = new double[cells];
                for (int k = 0; k < land; k++) { int i = order[k], d = p.down[i]; drain[i] = p.water[i] != Dry ? p.water[i] : Land(d) ? drain[d] : 0; }
                Rows(p.Rows, cancel, row =>
                {
                    for (int i = row * p.N; i < (row + 1) * p.N; i++)
                    {
                        if (!Land(i)) continue; if (fresh[i]) { wet[i] = 1; continue; }
                        double above = Math.Max(0, p.height[i] - drain[i]) / (double)Metre, away = far == null ? 1e6 : far[i] * Unit * Cell, slope = p.Slope(i) / 45, low = 1 / (1 + above * above / 9);
                        double soak = low * (.22 + .78 / (1 + away * away / 9000)), gather = area[i] / (area[i] + 14.0) * .66 / (1 + 60 * slope * slope), marsh = p.landform[i] == (byte)Landform.Delta ? .85 : 0;
                        wet[i] = Math.Max(marsh, (1 - (1 - soak) * (1 - gather)) * (.45 + .55 * Smooth(20, 150, p.rain[i])));
                    }
                });
                Rows(p.Rows, cancel, row => // a little even, or the ways of the water show as lines
                {
                    for (int i = row * p.N; i < (row + 1) * p.N; i++)
                    {
                        if (!Land(i)) continue; double sum = wet[i] * 4, all = 4; for (int k = 0; k < 9; k++) { int j = p.Step(i, k % 3 - 1, k / 3 - 1); if (j != i && Land(j)) { sum += wet[j]; all++; } }
                        p.wetness[i] = (byte)(255 * Clamp01(fresh[i] ? 1 : sum / all));
                    }
                });
            }
        }
    }
}
