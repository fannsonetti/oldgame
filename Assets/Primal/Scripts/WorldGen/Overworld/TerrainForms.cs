using System;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>Names the shape of the land from the finished heights alone, whatever made them.</summary>
    static class TerrainForms
    {
        const int Ragged = 1135;

        public static void Run(WorldPlan p, CancellationToken cancel)
        {
            var h = new float[p.Cells]; for (int i = 0; i < h.Length; i++) h[i] = (float)p.Metres(i);
            var near = Around(p, h, 4, cancel, out var nearLow, out var nearHigh); var far = Around(p, h, 12, cancel, out var low, out var high);
            for (int k = 0; k < 2; k++) { low = Around(p, low, 5, cancel, out _, out _); high = Around(p, high, 5, cancel, out _, out _); } // or squares would show
            int ragged = GenNoise.Stream(p.Seed, Ragged);
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                    p.landform[i] = (byte)(h[i] < 0 ? Landform.Sea : Name(h[i], WorldPlan.Degrees(Rise(p, i)), near[i], nearLow[i], nearHigh[i], far[i], low[i], high[i], 1 + .22 * GenNoise.Gradient(ragged, p.dirX[i] * p.Globe / 130, p.dirY[i] * p.Globe / 130, p.dirZ[i] * p.Globe / 130)));
            });
        }

        static Landform Name(double h, double slope, double mean, double least, double most, double wideMean, double low, double high, double wander)
        {
            double close = most - least, relief = (high - low) * wander;
            if (h < mean - 4.5 && close > 20 && h - least < close * .22) return relief > 34 && slope < 9 ? Landform.Valley : Landform.Ravine;
            if (slope > 27 && relief < 95) return Landform.Escarpment;
            if (h > mean + 4 && close > 14 && most - h < 3) return Landform.Ridge;
            if (relief > 95) return h - low < relief * .22 && slope < 14 ? Landform.Valley : Landform.Mountain;
            if (slope < 9 && h - low > 15 && most - h < 7 && h > wideMean + 5) return Landform.Plateau;
            if (relief > 20 && h < wideMean - 4 && h - low < relief * .3 && slope < 14) return Landform.Valley;
            if (relief > 46) return Landform.Foothill;
            return relief > 22 || slope > 7 || relief > 13 && slope > 4 ? Landform.Rolling : Landform.Plain;
        }

        /// <summary>Steepness of the land at a cell, rise over run. The sea floor beside it does not count.</summary>
        internal static double Rise(WorldPlan p, int i)
        {
            double H(int dx, int dz) => Math.Max(0, p.Metres(p.Step(i, dx, dz))); double x = H(1, 0) - H(-1, 0), z = H(0, 1) - H(0, -1); return Math.Sqrt(x * x + z * z) / (2 * WorldPlan.Cell);
        }

        /// <summary>Mean, lowest and highest land within a square of <paramref name="r"/> cells each way, by rows and then by columns.</summary>
        static float[] Around(WorldPlan p, float[] h, int r, CancellationToken cancel, out float[] low, out float[] high)
        {
            float[] mean = new float[p.Cells], a = new float[p.Cells], lo = new float[p.Cells], hi = new float[p.Cells], la = new float[p.Cells], ha = new float[p.Cells]; int step = r > 6 ? 2 : 1, n = r / step * 2 + 1;
            Rows(p.Rows, cancel, z => { for (int x = 0; x < p.N; x++) { double s = 0, l = 1e9, t = -1e9; for (int k = -r; k <= r; k += step) { double v = Math.Max(0, h[p.At(x + k, z)]); s += v; l = Math.Min(l, v); t = Math.Max(t, v); } int i = z * p.N + x; a[i] = (float)(s / n); la[i] = (float)l; ha[i] = (float)t; } });
            Rows(p.Rows, cancel, z => { for (int x = 0; x < p.N; x++) { double s = 0, l = 1e9, t = -1e9; for (int k = -r; k <= r; k += step) { int j = p.At(x, z + k); s += a[j]; l = Math.Min(l, la[j]); t = Math.Max(t, ha[j]); } int i = z * p.N + x; mean[i] = (float)(s / n); lo[i] = (float)l; hi[i] = (float)t; } });
            low = lo; high = hi; return mean;
        }
    }
}
