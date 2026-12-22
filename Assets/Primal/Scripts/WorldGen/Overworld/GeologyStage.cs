using System.Threading;

namespace Primal.WorldGen
{
    /// <summary>
    /// Which rock the climate has left. <see cref="TerrainStage"/> lays the beds before there is any weather and calls every sandy one sandstone; red beds only
    /// last where it is warm and dry, so everywhere else they are grey slate, and cold country has no pale limestone. Heights stay as they are.
    /// </summary>
    static class GeologyStage
    {
        // Feature streams, 1160 to 1169. Append only.
        const int Province = 1160;

        public static void Run(WorldPlan p, CancellationToken cancel)
        {
            int seed = GenNoise.Stream(p.Seed, Province); double g = p.Globe / 420;
            GridTools.Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    bool red = p.rock[i] == (byte)Rock.Sandstone; if (p.IsSea(i) || !red && p.rock[i] != (byte)Rock.Limestone) continue;
                    // Rain and not moisture: a stream's damp must not draw a grey line through a red canyon.
                    double n = GenNoise.Fbm(seed, p.dirX[i] * g, p.dirY[i] * g, p.dirZ[i] * g, 3), warm = p.temperature[i] / 255.0 + .06 * n, wet = p.rain[i] / 255.0 + .08 * n;
                    if (red ? warm < .43 || wet > .34 : warm < .33) p.rock[i] = (byte)Rock.Slate;
                }
            });
        }
    }
}
