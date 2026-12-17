using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Primal.WorldGen
{
    /// <summary>Small jobs on grids shared by the generator's stages.</summary>
    static class GridTools
    {
        /// <summary>Cells per unit of <see cref="Distance"/>.</summary>
        public const double Unit = .2;

        /// <summary>Runs one row at a time on all cores. A row may only write its own cells, so the order cannot matter.</summary>
        public static void Rows(int n, CancellationToken cancel, Action<int> row) =>
            Parallel.For(0, n, new ParallelOptions { CancellationToken = cancel }, row);

        /// <summary>Distance from each cell to the nearest marked one, 5 units per cell along the grid and 7 diagonally, across folds too.</summary>
        public static int[] Distance(WorldPlan p, bool[] marked)
        {
            // Cells are taken in order of distance from eight waiting lists, since no step is longer than seven units.
            const int far = 1 << 28; var d = new int[p.Cells]; var lists = new List<int>[8]; for (int k = 0; k < 8; k++) lists[k] = new List<int>(); int waiting = 0;
            for (int i = 0; i < d.Length; i++) { d[i] = marked[i] ? 0 : far; if (marked[i]) { lists[0].Add(i); waiting++; } }
            for (int at = 0; waiting > 0; at++)
            {
                var list = lists[at & 7];
                foreach (int i in list)
                {
                    waiting--; if (d[i] != at) continue;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dz == 0) continue;
                            int j = p.Step(i, dx, dz), to = at + (dx != 0 && dz != 0 ? 7 : 5); if (to >= d[j]) continue;
                            d[j] = to; lists[to & 7].Add(j); waiting++;
                        }
                }
                list.Clear();
            }
            return d;
        }

        /// <summary>Numbers the joined groups of cells that pass; -1 for the rest.</summary>
        public static int[] Groups(WorldPlan p, Func<int, bool> passes, out List<int> sizes)
        {
            var id = new int[p.Cells]; for (int i = 0; i < id.Length; i++) id[i] = -1; sizes = new List<int>(); var open = new Stack<int>();
            for (int s = 0; s < id.Length; s++)
            {
                if (id[s] >= 0 || !passes(s)) continue;
                int size = 0; open.Push(s); id[s] = sizes.Count;
                while (open.Count > 0)
                {
                    int i = open.Pop(); size++;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++) { int j = p.Step(i, dx, dz); if (id[j] < 0 && passes(j)) { id[j] = sizes.Count; open.Push(j); } }
                }
                sizes.Add(size);
            }
            return id;
        }

        public static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
        public static double Smooth(double from, double to, double v) { v = Clamp01((v - from) / (to - from)); return v * v * (3 - 2 * v); }
    }
}
