using System;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>
    /// Continuous climate: temperature and rain from the land's shape, then moisture once there is fresh water. Regions are sized by the
    /// planet, not in metres, so a small and a large world both have a handful of climates and not a patchwork.
    /// </summary>
    static class ClimateFieldStage
    {
        // Feature streams. Append only.
        const int Warmth = 1050, Current = 1051, Tilt = 1052, Rain = 1053, Belt = 1054, Gust = 1055, Dampness = 1056;

        public static void Run(WorldPlan p, CancellationToken cancel)
        {
            p.water = new short[p.Cells]; for (int i = 0; i < p.Cells; i++) p.water[i] = WorldPlan.Dry;
            Warm(p, cancel); Wet(p, cancel);
        }

        /// <summary>Layers of noise that a grid of 16 m can hold, so that climate never changes at a step.</summary>
        static int Layers(WorldPlan p, double waves) { int layers = 1; for (double wave = p.Globe / waves; wave > 240 && layers < 5; wave /= 2) layers++; return layers; }

        // ------------------------------------------------------------------ temperature
        static void Warm(WorldPlan p, CancellationToken cancel)
        {
            p.temperature = new byte[p.Cells]; int warmth = GenNoise.Stream(p.Seed, Warmth), current = GenNoise.Stream(p.Seed, Current), tilt = GenNoise.Stream(p.Seed, Tilt);
            double offset = p.Settings.temperatureOffset / 60.0; // 60 °C from coldest to hottest
            // Each half of the planet has its own coldest place, some way off the pole, and one half is colder than the other.
            double U(int k) => GenNoise.Unit(tilt, k, 0) * 2 - 1; double nx = U(0) * .24, ny = U(1) * .24, sx = U(2) * .24, sy = U(3) * .24, lean = U(4) * .055; int fine = Layers(p, 1.5);
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    double x = p.dirX[i], y = p.dirY[i], z = p.dirZ[i], half = Smooth(-.5, .5, z), high = Math.Max(0, p.Metres(i) - 25), d = p.IsSea(i) ? 0 : p.ShoreMetres(i);
                    double s = z + (x * nx + y * ny) * half + (x * sx + y * sy) * (1 - half) + .16 * GenNoise.Fbm(tilt, x * 1.3, y * 1.3, z * 1.3, 3); s *= s;
                    double inner = .85 - .84 * s, shore = .79 - .70 * s + .14 * GenNoise.Fbm(current, x * 1.1, y * 1.1, z * 1.1, 2), near = .6 / (1 + d / 260); // the sea keeps its coasts mild, and its currents make some warmer than others
                    double t = inner + (shore - inner) * near + lean * (2 * half - 1) + offset + .24 * GenNoise.Fbm(warmth, x * 1.5, y * 1.5, z * 1.5, fine) - high / 480;
                    p.temperature[i] = (byte)(255 * Clamp01(t));
                }
            });
        }

        // ------------------------------------------------------------------ rain
        /// <summary>Steps upwind that air is followed, and the share of the planet's radius that one covers.</summary>
        const int Steps = 18; const double Stride = .075;

        /// <summary>Air takes up water over the sea and drops it over land, most of it where the ground rises, so the far side of mountains and
        /// the hearts of continents are dry. Belts by latitude and regional differences lie over that.</summary>
        static void Wet(WorldPlan p, CancellationToken cancel)
        {
            int rainy = GenNoise.Stream(p.Seed, Rain), belt = GenNoise.Stream(p.Seed, Belt), gust = GenNoise.Stream(p.Seed, Gust); var windX = new float[p.Cells]; var windZ = new float[p.Cells];
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    double x = p.dirX[i], y = p.dirY[i], z = p.dirZ[i], north = Math.Abs(z);
                    // East on the plane: how much longitude one step along each axis brings. North is a quarter turn from it.
                    int e = p.Step(i, 1, 0), n = p.Step(i, 0, 1); double ex = x * p.dirY[e] - y * p.dirX[e], ez = x * p.dirY[n] - y * p.dirX[n], l = Math.Sqrt(ex * ex + ez * ez); if (l < 1e-12) { ex = l = 1; ez = 0; }
                    // From the east in the tropics, from the west in middle latitudes, from the east again near the poles, and bent by the weather of each region.
                    double u = -1 + 2 * Smooth(.36, .6, north) - 1.6 * Smooth(.82, .95, north) + .9 * GenNoise.Fbm(gust, x * 1.4, y * 1.4, z * 1.4, 2), v = (z > 0 ? -1 : 1) * .5 * Smooth(0, .15, north) * (1 - 2 * Smooth(.36, .6, north)) + .9 * GenNoise.Fbm(gust + 1, x * 1.4, y * 1.4, z * 1.4, 2);
                    double wx = (ex * u - ez * v) / l, wz = (ez * u + ex * v) / l, w = Math.Sqrt(wx * wx + wz * wz) + 1e-9; windX[i] = (float)(wx / w); windZ[i] = (float)(wz / w);
                }
            });
            var air = new float[p.Cells]; double stride = Math.Max(WorldPlan.Cell, p.Globe * Stride);
            Rows(p.Rows, cancel, row =>
            {
                var path = new int[Steps + 1];
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    var (x, z) = p.Centre(i); int at = path[0] = i;
                    for (int k = 1; k <= Steps; k++) { var f = p.Surface.Fold(x - windX[at] * stride, z - windZ[at] * stride); x = f.x; z = f.z; path[k] = at = p.Index(x, z); } // winds are kept for the canonical ground, so a fold needs no turning
                    double water = .5, last = 0;
                    for (int k = Steps; k >= 0; k--)
                    {
                        double h = Math.Max(0, p.Metres(path[k])), climb = Math.Max(0, h - last); last = h;
                        if (p.IsSea(path[k])) water += (1 - water) * .2; else water -= water * (.045 + Math.Min(.4, climb * .006));
                    }
                    air[i] = (float)water;
                }
            });
            foreach (int reach in new[] { 1, 2, 4, 6 }) air = ContinentStage.Blur(p, air, reach, cancel); // the path jumps from cell to cell; weather does not
            var rain = new byte[p.Cells]; int fine = Layers(p, 1.5); double offset = p.Settings.moistureOffset / 100.0, soft = Math.Min(1, .5 + p.Globe / 2000); // belts are narrow on a small planet, so they are weaker there
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    double x = p.dirX[i], y = p.dirY[i], z = p.dirZ[i], north = Math.Abs(z + .42 * GenNoise.Fbm(belt, x * 1.4, y * 1.4, z * 1.4, Math.Min(3, fine)));
                    // Wet at the equator and in middle latitudes, dry between them and at the poles.
                    double band = soft * (.13 * (1 - Smooth(0, .26, north)) - .22 * (1 - Smooth(0, .2, Math.Abs(north - .36))) + .1 * (1 - Smooth(0, .28, Math.Abs(north - .7))) - .1 * Smooth(.85, 1, north));
                    double v = .235 + .52 * air[i] + band + .42 * GenNoise.Fbm(rainy, x * 1.5, y * 1.5, z * 1.5, fine) + offset;
                    rain[i] = (byte)(255 * Clamp01(v));
                }
            });
            p.rain = rain;
        }

        /// <summary>After drainage: rain, and the damp of rivers, lakes and low ground.</summary>
        public static void Dampen(WorldPlan p, CancellationToken cancel)
        {
            p.moisture = new byte[p.Cells]; int damp = GenNoise.Stream(p.Seed, Dampness); double globe = p.Globe / 500;
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                    p.moisture[i] = (byte)(255 * Clamp01(p.rain[i] / 255.0 + .14 * p.wetness[i] / 255.0 + .05 * GenNoise.Fbm(damp, p.dirX[i] * globe, p.dirY[i] * globe, p.dirZ[i] * globe, 2)));
            });
        }
    }
}
