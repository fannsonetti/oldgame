using System;
using System.Threading;
using System.Threading.Tasks;

namespace Primal.WorldGen
{
    /// <summary>Small jobs on square grids shared by the generator's stages.</summary>
    static class GridTools
    {
        /// <summary>Cells per unit of <see cref="Distance"/>.</summary>
        public const double Unit = .2;

        /// <summary>Runs one row at a time on all cores. A row may only write its own cells, so the order cannot matter.</summary>
        public static void Rows(int n, CancellationToken cancel, Action<int> row) =>
            Parallel.For(0, n, new ParallelOptions { CancellationToken = cancel }, row);

        /// <summary>Distance from each cell to the nearest marked one, 5 units per cell along the grid and 7 diagonally.</summary>
        public static int[] Distance(int n, bool[] marked)
        {
            const int far = 1 << 28; var d = new int[n * n];
            for (int i = 0; i < d.Length; i++) d[i] = marked[i] ? 0 : far;
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int i = z * n + x, best = d[i];
                    if (x > 0) best = Math.Min(best, d[i - 1] + 5);
                    if (z > 0)
                    {
                        best = Math.Min(best, d[i - n] + 5);
                        if (x > 0) best = Math.Min(best, d[i - n - 1] + 7);
                        if (x < n - 1) best = Math.Min(best, d[i - n + 1] + 7);
                    }
                    d[i] = best;
                }
            for (int z = n - 1; z >= 0; z--)
                for (int x = n - 1; x >= 0; x--)
                {
                    int i = z * n + x, best = d[i];
                    if (x < n - 1) best = Math.Min(best, d[i + 1] + 5);
                    if (z < n - 1)
                    {
                        best = Math.Min(best, d[i + n] + 5);
                        if (x < n - 1) best = Math.Min(best, d[i + n + 1] + 7);
                        if (x > 0) best = Math.Min(best, d[i + n - 1] + 7);
                    }
                    d[i] = best;
                }
            return d;
        }

        public static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
        public static double Smooth(double from, double to, double v) { v = Clamp01((v - from) / (to - from)); return v * v * (3 - 2 * v); }
    }
}
