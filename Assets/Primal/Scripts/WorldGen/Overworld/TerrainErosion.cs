using System;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>
    /// Running water cuts raw land. Each round sends the rain of every cell down to the sea, lets each stream sink towards the cell below it
    /// (faster the more land it drains), and lets slopes creep. Hollows are never left behind. Works in one fixed order, so every machine agrees.
    /// </summary>
    static class TerrainErosion
    {
        /// <summary>Cells that must drain through a place before water cuts there. It sets how far apart valleys lie.</summary>
        const int Rounds = 8, Source = 7;
        const double Cut = .045, Creep = .045;
        /// <summary>Rounds of soil creep, and the rise from cell to cell, in metres, that soil no longer smooths.</summary>
        const int Ages = 12; const double Holds = 3;

        public static void Run(WorldPlan p, double[] h, float[] soft, float[] range, CancellationToken cancel)
        {
            int cells = p.Cells, seed = GenNoise.Stream(p.Seed, TerrainStage.Uneven), land = 0; int[] order = new int[cells], down = new int[cells], area = new int[cells]; var next = new double[cells];
            for (int round = 0; round < Rounds; round++)
            {
                cancel.ThrowIfCancellationRequested(); land = Drain(p, h, order, down, seed);
                Array.Clear(area, 0, cells);
                for (int k = land - 1; k >= 0; k--) { int i = order[k]; area[down[i]] += ++area[i]; }
                for (int k = 0; k < land; k++)
                {
                    int i = order[k], d = down[i]; double floor = Math.Max(0, h[d]);
                    if (area[i] > Source) { double cut = Cut * soft[i] * Math.Sqrt(area[i] - Source) * (Diagonal(p, i, d) ? .70710678118654752 : 1); h[i] = (h[i] + cut * floor) / (1 + cut); }
                    if (h[i] < floor + .02) h[i] = floor + .02;
                }
                // Slopes creep downhill, softer rock more. Sea cells take no part, so cliffs stand.
                Rows(p.Rows, cancel, row =>
                {
                    for (int i = row * p.N; i < (row + 1) * p.N; i++)
                    {
                        next[i] = h[i]; if (h[i] < 0) continue; double pull = 0;
                        for (int k = 0; k < 4; k++) { double o = h[p.Step(i, k == 0 ? 1 : k == 1 ? -1 : 0, k == 2 ? 1 : k == 3 ? -1 : 0)]; if (o >= 0) pull += o - h[i]; }
                        next[i] = h[i] + pull * Creep * soft[i];
                    }
                });
                Array.Copy(next, h, cells);
            }
            Settle(p, h, range, cancel); Widen(p, h, order, area, land, soft);
        }

        /// <summary>
        /// Soil creeps for ages in open country: rises of a few metres from cell to cell even out into broad swells and level tops, while a drop too steep for soil stays, so the
        /// edges of tables and scarps stand out. Ranges keep their shape.
        /// </summary>
        static void Settle(WorldPlan p, double[] h, float[] range, CancellationToken cancel)
        {
            var next = new double[p.Cells]; var loose = new double[p.Cells];
            Rows(p.Rows, cancel, row => // judged once, over three cells, so that no lattice shows in the edges
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    if (h[i] < 0) continue; double x = 0, z = 0;
                    for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) { double v = Math.Max(0, h[p.Step(i, dx, dz)]) * (dx == 0 || dz == 0 ? 2 : 1); x += dx * v; z += dz * v; }
                    double q = (x * x + z * z) / (64 * Holds * Holds); loose[i] = (1 - Smooth(.03, .22, range[i])) / (1 + q * q);
                }
            });
            for (int round = 0; round < Ages; round++)
            {
                Rows(p.Rows, cancel, row =>
                {
                    for (int i = row * p.N; i < (row + 1) * p.N; i++)
                    {
                        next[i] = h[i]; if (h[i] < 0 || loose[i] <= 0) continue; double pull = 0;
                        for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) { int j = p.Step(i, dx, dz); if (h[j] >= 0) pull += (h[j] - h[i]) * (loose[i] + loose[j]) * (dx == 0 || dz == 0 ? 2 : 1); }
                        next[i] = h[i] + .06 * pull;
                    }
                });
                Array.Copy(next, h, p.Cells);
            }
        }

        static bool Diagonal(WorldPlan p, int i, int j) { int dx = Math.Abs(i % p.N - j % p.N), dz = Math.Abs(i / p.N - j / p.N); return dx == 1 && dz == 1; }

        /// <summary>Visits land from the sea inward, lowest first, through waiting lists one per 1/16 m. Each cell drains to the steepest neighbour visited before it.</summary>
        static int Drain(WorldPlan p, double[] h, int[] order, int[] down, int seed)
        {
            const int per = 16, most = 640 * per; var head = new int[most + 1]; for (int k = 0; k <= most; k++) head[k] = -1;
            var link = new int[p.Cells]; var level = new double[p.Cells]; var state = new byte[p.Cells]; int count = 0; // 1 waiting, 2 visited
            for (int i = 0; i < state.Length; i++)
            {
                if (h[i] >= 0) continue; state[i] = 2;
                for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) { int j = p.Step(i, dx, dz); if (h[j] >= 0 && state[j] == 0) Wait(j, h[j]); }
            }
            void Wait(int j, double v) { state[j] = 1; level[j] = v; int b = Math.Min(most, (int)(v * per)); link[j] = head[b]; head[b] = j; }
            for (int b = 0; b <= most; b++)
                while (head[b] >= 0)
                {
                    int i = head[b]; head[b] = link[i]; state[i] = 2; order[count++] = i; double best = -1e9;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dz == 0) continue; int j = p.Step(i, dx, dz); if (state[j] == 0) { Wait(j, Math.Max(h[j], level[i] + .001)); continue; }
                            if (state[j] != 2 || j == i) continue; double fall = level[i] - (h[j] < 0 ? -.5 : level[j]);
                            if (fall > 0) fall *= (dx != 0 && dz != 0 ? .70710678118654752 : 1) * (.7 + .6 * GenNoise.Unit(seed, i, j)); // uneven, or streams run straight on smooth ground
                            if (fall > best) { best = fall; down[i] = j; }
                        }
                }
            return count;
        }

        /// <summary>Gives the larger valleys a floor to walk along, wider downstream and in soft rock.</summary>
        static void Widen(WorldPlan p, double[] h, int[] order, int[] area, int land, float[] soft)
        {
            for (int k = 0; k < land; k++)
            {
                int i = order[k]; if (area[i] < 90) continue; double flat = Math.Min(3.2, .35 + Math.Sqrt(area[i]) * .035) * (.5 + .6 * soft[i]); int r = (int)flat + 3;
                for (int dz = -r; dz <= r; dz++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        double away = Math.Sqrt(dx * dx + dz * dz); if (away > r || away == 0) continue; int j = p.Step(i, dx, dz); if (h[j] < 0) continue;
                        double side = Math.Max(0, away - flat), top = h[i] + .35 * away + side * side * 3.4; if (h[j] > top) h[j] = top;
                    }
            }
        }
    }
}
