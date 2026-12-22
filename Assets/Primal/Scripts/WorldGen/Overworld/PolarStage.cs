using System;
using System.Collections.Generic;
using System.Threading;
using static Primal.WorldGen.GridTools;

namespace Primal.WorldGen
{
    /// <summary>
    /// Snow, ice and frozen ground, north and south each from their own land, sea and climate. Land ice is grown inward from its margin like
    /// real ice, which piles up with the square root of the way to its edge; so a pole on land gets a dome with tongues down its
    /// valleys, and a pole at sea gets pack ice. Patterns are read on the unit sphere where they should keep their share of a small planet, and in metres where a person sees them.
    /// </summary>
    static class PolarStage
    {
        const int Hemisphere = 1300, Lobe = 1301, Thick = 1302, Pack = 1303, Current = 1304, Open = 1305, Lead = 1306, Shelf = 1307, Drift = 1308, Frost = 1309, Bare = 1310, Oasis = 1311;
        /// <summary>Temperature (0..1) of the lasting snow line, and below which rock and soil stay frozen.</summary>
        const double SnowLine = .115, FrostLine = .2;
        /// <summary>Temperature byte up to which rivers and lakes are frozen: PlanetGround.Freezing.</summary>
        const int Freezing = 52;
        /// <summary><see cref="WorldPlan.ice"/> from which PlanetGround.Frozen lays ice over most of a cell, and under which it never does.</summary>
        internal const int Firm = 77, Loose = 34;
        /// <summary>Fewest cells of joined ice worth calling a glacier.</summary>
        const int Smallest = 14;

        /// <summary>Before drainage: ice that stands on the land. Raises <see cref="WorldPlan.height"/> and marks the ice in <see cref="WorldPlan.cover"/>, which <see cref="Cover"/> completes.</summary>
        public static void Shape(WorldPlan p, CancellationToken cancel)
        {
            int lobe = S(p, Lobe), oasis = S(p, Oasis), thick = S(p, Thick); double globe = p.Globe; var chill = Chill(p); var icy = new bool[p.Cells]; var valley = new bool[p.Cells];
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    double t = p.temperature[i] / 255.0 - Of(chill, p.dirZ[i]); if (p.IsSea(i) || t > SnowLine + .16) continue;
                    double x = p.dirX[i], y = p.dirY[i], z = p.dirZ[i]; Around(p, i, 5, out double hollow, out _);
                    // Snow gathers in hollows and blows off ridges, so ice reaches down valleys long after the ridges beside them are bare.
                    icy[i] = SnowLine - .02 - t - Mild(oasis, x, y, z) + .16 * (p.rain[i] / 255.0 - .35) + .11 * Math.Max(-1, Math.Min(1, hollow / 12)) + .17 * GenNoise.Fbm(lobe, x * 2.6, y * 2.6, z * 2.6, 5, .62) > 0; valley[i] = hollow > 7;
                }
            });
            var group = Groups(p, i => icy[i], out var sizes); int sheet = Math.Max(130, p.Cells / 900);

            // Ice floods inward, always from its lowest point, and each cell stands above the one it was reached from: no hollow can be left without a way out.
            var open = new SortedSet<long>(); var top = new int[p.Cells]; var way = new float[p.Cells];
            long Key(int i) => (long)top[i] << 24 | (long)i;
            for (int i = 0; i < p.Cells; i++)
            {
                if (group[i] < 0 || sizes[group[i]] < Smallest) { icy[i] = false; continue; }
                int least = int.MaxValue;
                for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) { int j = p.Step(i, dx, dz); if (!icy[j]) least = Math.Min(least, Math.Max((int)p.height[j], 0)); }
                if (least == int.MaxValue) { top[i] = int.MaxValue; continue; }
                way[i] = .6f; top[i] = Math.Max(p.height[i], least + Rise(0, .6)); open.Add(Key(i));
            }
            while (open.Count > 0)
            {
                long key = open.Min; open.Remove(key); int i = (int)(key & 0xFFFFFF);
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int j = p.Step(i, dx, dz); if (!icy[j] || top[j] != int.MaxValue) continue;
                        double from = way[i], to = from + (dx != 0 && dz != 0 ? 1.4142 : 1), uneven = Math.Max(.12, .85 + 1.5 * GenNoise.Fbm(thick, p.dirX[j] * globe / 190, p.dirY[j] * globe / 190, p.dirZ[j] * globe / 190, 2)); // thin over whole stretches, so that hills stand out of it
                        way[j] = (float)to; top[j] = Math.Max(p.height[j], top[i] + Math.Max(1, (int)(Rise(from, to) * uneven))); open.Add(Key(j));
                    }
            }
            for (int i = 0; i < p.Cells; i++)
            {
                if (!icy[i]) continue; int over = top[i] - p.height[i]; p.height[i] = (short)Math.Min(top[i], Math.Max((int)p.height[i], 380 * WorldPlan.Steps));
                // a sheet's tongues between valley walls are glaciers; what stands out of the ice is a peak, and Cover decides whether it holds snow
                if (over >= WorldPlan.Steps) p.cover[i] = (byte)(sizes[group[i]] >= sheet && Math.Abs(p.dirZ[i]) > .55 && !(valley[i] && way[i] < 7) ? Surface.IceSheet : Surface.Glacier);
            }
        }

        /// <summary>How much warmer dry, sheltered stretches behave: there the ground stays free of ice even near a pole. 0 over most of the land.</summary>
        static double Mild(int oasis, double x, double y, double z) => .3 * Smooth(.13, .33, GenNoise.Fbm(oasis, x * 3.4, y * 3.4, z * 3.4, 4, .58));

        /// <summary>Steps of height ice gains between two ways from its margin, in cells: 2.1 m times the root of the metres.</summary>
        static int Rise(double from, double to) => (int)(2.1 * 4 * WorldPlan.Steps * (Math.Sqrt(to) - Math.Sqrt(from)));

        /// <summary>After climate and drainage: what covers each cell, and sea ice. Reads the land ice that <see cref="Shape"/> marked. May run again whenever temperatures were changed.</summary>
        public static void Cover(WorldPlan p, CancellationToken cancel)
        {
            p.ice = new byte[p.Cells]; double globe = p.Globe; var chill = Chill(p); int pack = S(p, Pack), current = S(p, Current), hole = S(p, Open), lead = S(p, Lead), shelf = S(p, Shelf), drift = S(p, Drift), frost = S(p, Frost), bare = S(p, Bare), oasis = S(p, Oasis);
            var sheet = new bool[p.Cells]; bool any = false; for (int i = 0; i < sheet.Length; i++) any |= sheet[i] = p.cover[i] == (byte)Surface.IceSheet;
            var off = any ? Distance(p, sheet) : null; double reach = Math.Min(420, globe * .16); int octaves = globe < 800 ? 3 : globe < 2000 ? 4 : 5; // none finer than a cell
            double leads = Math.Max(2, Math.Min(6, globe / 420)), wide = 28 * leads / globe; // at least two cells across
            Rows(p.Rows, cancel, row =>
            {
                for (int i = row * p.N; i < (row + 1) * p.N; i++)
                {
                    double x = p.dirX[i], y = p.dirY[i], z = p.dirZ[i], mx = x * globe, my = y * globe, mz = z * globe, t = p.temperature[i] / 255.0 - Of(chill, z);
                    if (p.IsSea(i))
                    {
                        p.cover[i] = (byte)Surface.Ground; if (t > .4) continue; double shore = p.ShoreMetres(i), depth = -p.Metres(i);
                        if (off != null && off[i] * Unit * WorldPlan.Cell < reach * 1.6 && t < .13)
                        {
                            // Shelves float out from the sheet over shallow water, furthest in bays.
                            Around(p, i, 7, out _, out double land);
                            if (1 - off[i] * Unit * WorldPlan.Cell / reach - depth / 45 + 1.4 * land + .9 * GenNoise.Fbm(shelf, x * 5, y * 5, z * 5, 3) > 1.2) { p.ice[i] = 255; p.cover[i] = (byte)Surface.IceShelf; continue; }
                        }
                        // Warm and cold currents move the edge by a good part of the cap, coasts hold ice fast, and the wind tears it open.
                        double cold = .075 - t + .2 * GenNoise.Fbm(current, x * 1.6, y * 1.6, z * 1.6, 2) + .12 * GenNoise.Fbm(pack, x * 5, y * 5, z * 5, octaves, .62) + .04 * (1 - Smooth(0, 180, shore));
                        double torn = Smooth(20, 90, shore), crack = Math.Abs(GenNoise.Fbm(lead, x * leads, y * leads, z * leads, 2));
                        cold -= torn * (.26 * Smooth(.2, .42, GenNoise.Fbm(hole, x * 7, y * 7, z * 7, 2)) + .12 * (1 - Smooth(.3 * wide, wide, crack)));
                        int firm = (int)(255 * Clamp01(.3 + cold / .13)); if (firm < Loose) continue;
                        p.ice[i] = (byte)firm; if (firm >= Firm) p.cover[i] = (byte)Surface.SeaIce; continue;
                    }
                    if (p.water[i] != WorldPlan.Dry) { p.cover[i] = (byte)(p.temperature[i] <= Freezing ? Surface.FrozenWater : Surface.Ground); continue; }
                    if ((p.cover[i] == (byte)Surface.IceSheet || p.cover[i] == (byte)Surface.Glacier) && t < .3) continue; // eased towards grassland for the arrival, old ice is just a hill
                    p.cover[i] = (byte)Surface.Ground; if (t > FrostLine + .1) continue;
                    // Snow lies in lee hollows far past the line where it covers everything, and ridges and walls shed it.
                    Around(p, i, 3, out double hollow, out _); double steep = p.Slope(i), patch = GenNoise.Fbm(drift, mx / 210, my / 210, mz / 210, 4, .6), rough = GenNoise.Fbm(bare, mx / 120, my / 120, mz / 120, 3);
                    if (t < FrostLine + .03 * patch && steep + 14 * rough - 1.3 * Math.Max(-12, Math.Min(7, hollow)) > 27) p.cover[i] = (byte)Surface.Bedrock;
                    else if (SnowLine - t - Mild(oasis, x, y, z) + .075 * patch + .13 * GenNoise.Fbm(drift + 1, x * 2.6, y * 2.6, z * 2.6, 3) + .1 * (p.rain[i] / 255.0 - .4) + .035 * Math.Max(-1, Math.Min(1, hollow / 6)) > 0) p.cover[i] = (byte)Surface.Snow;
                    else if (FrostLine - t + .05 * GenNoise.Fbm(frost, mx / 300, my / 300, mz / 300, 3) > 0) p.cover[i] = (byte)(t < .09 && rough + .4 * patch > .06 ? Surface.Bedrock : Surface.Permafrost); // the coldest open ground is half stone
                }
            });
        }

        static int S(WorldPlan p, int stream) => GenNoise.Stream(p.Seed, stream);

        /// <summary>How much colder than its climate each pole is for ice, south then north: land holds the cold and the sea lets it go, and no two poles are alike.</summary>
        static (double south, double north) Chill(WorldPlan p)
        {
            int seed = S(p, Hemisphere);
            double One(int side)
            {
                int land = 0, all = 0; for (int i = 0; i < p.Cells; i++) if (p.dirZ[i] * side > .85) { all++; if (!p.IsSea(i)) land++; }
                return .07 * (land / (double)Math.Max(1, all) - .35) + .03 * (2 * GenNoise.Unit(seed, side, 0) - 1);
            }
            return (One(-1), One(1));
        }
        static double Of((double south, double north) chill, double z) => (z < 0 ? chill.south : chill.north) * Smooth(.4, .75, Math.Abs(z));

        /// <summary>How far a cell lies under the mean of a ring round it in metres, and the share of that ring on land.</summary>
        static void Around(WorldPlan p, int i, int r, out double hollow, out double land)
        {
            int sum = 0, dry = 0, d = (r * 7 + 5) / 10;
            void At(int dx, int dz) { int j = p.Step(i, dx, dz); if (p.height[j] >= 0) { dry++; sum += p.height[j]; } }
            At(r, 0); At(d, d); At(0, r); At(-d, d); At(-r, 0); At(-d, -d); At(0, -r); At(d, -d);
            hollow = sum / (8.0 * WorldPlan.Steps) - p.Metres(i); land = dry / 8.0;
        }
    }
}
