using System;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>Snow, ice and frozen ground, north and south each from their own land and climate.</summary>
    static class PolarStage
    {
        const int Floe = 150;

        /// <summary>Before drainage: ice sheets that stand on the land.</summary>
        public static void Shape(WorldPlan p, CancellationToken cancel) { }

        /// <summary>After climate: what covers each cell, and sea ice.</summary>
        public static void Cover(WorldPlan p, CancellationToken cancel)
        {
            p.ice = new byte[p.Cells]; int floe = GenNoise.Stream(p.Seed, Floe); double globe = p.Globe / 900;
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    double t = p.temperature[i] / 255.0;
                    if (!p.IsSea(i)) { p.cover[i] = (byte)(t < .11 ? Surface.Snow : Surface.Ground); continue; }
                    double cold = .02 - t + .12 * GenNoise.Fbm(floe, p.dirX[i] * globe, p.dirY[i] * globe, p.dirZ[i] * globe, 5) + .035 * (1 - Smooth(0, 350, p.ShoreMetres(i)));
                    if (cold > 0) { p.ice[i] = (byte)(1 + 254 * Clamp01(cold / .12)); p.cover[i] = (byte)Surface.SeaIce; }
                }
            });
        }
    }
}
