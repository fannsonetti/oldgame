using System;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>Continuous climate: temperature and rain from the land's shape, then moisture once there is fresh water.</summary>
    static class ClimateFieldStage
    {
        const int Warmth = 60, Dampness = 62;

        public static void Run(WorldPlan p, CancellationToken cancel)
        {
            p.water = new short[p.Cells]; for (int i = 0; i < p.Cells; i++) p.water[i] = WorldPlan.Dry;
            p.temperature = new byte[p.Cells]; p.rain = WaterStage.Rainfall(p, cancel);
            int seed = GenNoise.Stream(p.Seed, Warmth); double globe = p.Globe, warm = p.Settings.temperatureOffset / 45.0;
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    double x = p.dirX[i] * globe / 1100, y = p.dirY[i] * globe / 1100, z = p.dirZ[i] * globe / 1100, s = p.dirZ[i];
                    p.temperature[i] = (byte)(255 * Clamp01(.95 - .98 * s * s + warm * .75 - Math.Max(0, p.Metres(i)) / 500 + .26 * GenNoise.Fbm(seed, x, y, z, 3)));
                }
            });
        }

        public static void Dampen(WorldPlan p, CancellationToken cancel)
        {
            p.moisture = new byte[p.Cells]; int damp = GenNoise.Stream(p.Seed, Dampness); double globe = p.Globe / 500;
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                    p.moisture[i] = (byte)(255 * Clamp01(p.rain[i] / 255.0 + .16 * p.wetness[i] / 255.0 + .08 * GenNoise.Fbm(damp, p.dirX[i] * globe, p.dirY[i] * globe, p.dirZ[i] * globe, 2)));
            });
        }
    }
}
