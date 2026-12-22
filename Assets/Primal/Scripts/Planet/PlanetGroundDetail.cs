using System;
using System.Threading;
using Primal.WorldGen;

namespace Primal.Planet
{
    /// <summary>Relief finer than the plan's 16 m cells.</summary>
    public sealed partial class PlanetGround
    {
        /// <summary>What a plan cell says about its fine relief: ground around it, which way it falls (as a step on the globe), and how strong each kind of relief is.</summary>
        struct Grain { public float low, high, fallX, fallY, fallZ, face, beds, ribs, mounds, hollows, dunes; }
        const int Bed = 1140, Rib = 1141, Sink = 1142, Dune = 1143;
        /// <summary>Metres between the ledges of bedded rock.</summary>
        const double Ledge = 3.4;
        Grain[] grains; readonly object graining = new object(); int bed, rib, sink, dune;

        /// <summary>Metres added to the smoothed ground at a canonical place, given its height above the sea and its place on the globe in metres.</summary>
        double Detail(double x, double z, double height, double px, double py, double pz, double high)
        {
            if (!Plan.Settings.Overworld) return (.5 + 3.5 * high) * GenNoise.Fbm(rough, px / 46, py / 46, pz / 46, 2) + (.12 + .5 * high) * GenNoise.Gradient(rougher, px / 9, py / 9, pz / 9);
            var all = Volatile.Read(ref grains) ?? Grains();
            double gx = x / WorldPlan.Cell - .5, gz = z / WorldPlan.Cell - .5, fx = Math.Floor(gx), fz = Math.Floor(gz), u = gx - fx, v = gz - fz; int ix = (int)fx, iz = (int)fz;
            double low = 0, top = 0, ax = 0, ay = 0, az = 0, face = 0, beds = 0, ribs = 0, mounds = 0, hollows = 0, dunes = 0;
            for (int k = 0; k < 4; k++)
            {
                double w = ((k & 1) == 0 ? 1 - u : u) * (k < 2 ? 1 - v : v); ref var g = ref all[Plan.At(ix + (k & 1), iz + (k >> 1))];
                low += w * g.low; top += w * g.high; ax += w * g.fallX; ay += w * g.fallY; az += w * g.fallZ; face += w * g.face; beds += w * g.beds; ribs += w * g.ribs; mounds += w * g.mounds; hollows += w * g.hollows; dunes += w * g.dunes;
            }
            double add = mounds * GenNoise.Fbm(rough, px / 46, py / 46, pz / 46, 2) + (.05 + .1 * mounds) * GenNoise.Gradient(rougher, px / 9, py / 9, pz / 9);
            // Limestone country is pocked with shallow dry hollows.
            if (hollows > 0) add -= hollows * GridTools.Smooth(.15, .62, GenNoise.Gradient(sink, px / 34, py / 34, pz / 34));
            // Dunes: ridges across the wind, which blows from pole to pole here. They climb gently, drop off a slip face, wander, and sink away in places.
            if (dunes > 0)
            {
                double at = (pz + 34 * GenNoise.Fbm(dune, px / 150, py / 150, pz / 150, 2)) / 52, t = at - Math.Floor(at);
                add += dunes * (.2 + .8 * GridTools.Smooth(-.3, .25, GenNoise.Gradient(dune + 1, px / 95, py / 95, pz / 95))) * (t < .7 ? GridTools.Smooth(0, .7, t) : (1 - t) / .3);
            }
            // Ribs and gullies: noise drawn out along the fall of the slope.
            if (ribs > 0) { double s = 0; for (int k = -1; k <= 1; k++) s += GenNoise.Gradient(rib, (px + k * ax) / 13, (py + k * ay) / 13, (pz + k * az) / 13); add += ribs * (.45 - Math.Abs(s)); }
            // The plan spreads a cliff over two or three cells. Pull its foot and its edge apart, so the face between them stands steeper.
            if (face > 0 && top - low > 1) { double t = GridTools.Clamp01((height - low) / (top - low)); add += Math.Max(-5, Math.Min(5, face * (GridTools.Smooth(.2, .8, t) - t) * (top - low))); }
            // Ledges where harder beds come out of the slope, slightly tilted, here and there along a slope.
            if (beds > 0) { beds *= GridTools.Smooth(-.35, .3, GenNoise.Gradient(bed + 1, px / 38, py / 38, pz / 38)); double at = (height + add * .5 + 9 * GenNoise.Gradient(bed, px / 210, py / 210, pz / 210)) / Ledge, n = Math.Floor(at), t = at - n; add += beds * (.25 + GenNoise.Unit(bed, (int)n, 0)) * (GridTools.Smooth(.28, .8, t) - t) * Ledge; }
            return Math.Max(add, -height * .6);
        }

        Grain[] Grains()
        {
            lock (graining)
            {
                if (grains != null) return grains; var p = Plan; var all = new Grain[p.Cells];
                bed = GenNoise.Stream(p.Seed, Bed); rib = GenNoise.Stream(p.Seed, Rib); sink = GenNoise.Stream(p.Seed, Sink); dune = GenNoise.Stream(p.Seed, Dune); double rugged = .55 + p.Settings.roughness / 100.0;
                GridTools.Rows(p.Rows, default, row =>
                {
                    for (int i = row * p.N; i < (row + 1) * p.N; i++)
                    {
                        if (p.IsSea(i)) continue; double here = p.Metres(i), low = here, high = here, sx = 0, sy = 0, sz = 0; int sandy = 0; // of nine cells, so that dunes sink away at the edge of the sand
                        for (int dz = -1; dz <= 1; dz++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int j = p.Step(i, dx, dz); double h = Math.Max(0, p.Metres(j)); if (p.region[j] == Biomes.Desert && p.water[j] == WorldPlan.Dry) sandy++; low = Math.Min(low, h); high = Math.Max(high, h);
                                if (dx != 0 && dz != 0) continue; sx += (p.dirX[j] - p.dirX[i]) * (here - h); sy += (p.dirY[j] - p.dirY[i]) * (here - h); sz += (p.dirZ[j] - p.dirZ[i]) * (here - h);
                            }
                        double len = Math.Sqrt(sx * sx + sy * sy + sz * sz), rise = TerrainForms.Rise(p, i), steep = GridTools.Smooth(.3, .75, rise); int r = p.rock[i]; if (len > 0) len = 10 / len;
                        // Ice buries the rock, and wind smooths the ice.
                        double bare = p.cover[i] == (byte)Surface.IceSheet || p.cover[i] == (byte)Surface.Glacier || p.cover[i] == (byte)Surface.IceShelf ? 0 : 1;
                        bool sand = r == (int)Rock.Sandstone, lime = r == (int)Rock.Limestone, basalt = r == (int)Rock.Basalt, granite = r == (int)Rock.Granite, slate = r == (int)Rock.Slate; var form = (Landform)p.landform[i];
                        all[i] = new Grain
                        {
                            low = (float)low, high = (float)high, fallX = (float)(sx * len), fallY = (float)(sy * len), fallZ = (float)(sz * len),
                            face = (float)(bare * GridTools.Smooth(.4, .8, rise) * (r == (int)Rock.Sediment ? .35 : granite ? .6 : 1)),
                            beds = (float)(bare * steep * (sand ? 1 : lime ? .8 : basalt ? .95 : granite ? .15 : slate ? .7 : 0)),
                            ribs = (float)(bare * steep * rugged * (granite ? 3 : basalt ? 1.8 : sand ? 1.7 : lime ? 2 : 2.4)),
                            mounds = (float)(Math.Max(.12, bare) * (form == Landform.Plain || form == Landform.Floodplain || form == Landform.Delta ? .6 : form == Landform.Plateau ? .8 : 1.5 + .7 * steep) * (.5 + 1.1 * p.Settings.roughness / 100.0)),
                            hollows = (float)(lime ? bare * 1.7 * (1 - GridTools.Smooth(.12, .3, rise)) * GridTools.Smooth(4, 9, here) : 0),
                            dunes = (float)(sandy > 3 ? 7 * GridTools.Smooth(3, 9, sandy) * GridTools.Smooth(30, 80, p.ShoreMetres(i)) * (1 - GridTools.Smooth(.3, .55, p.wetness[i] / 255.0)) * (1 - GridTools.Smooth(.05, .4, rise)) : 0),
                        };
                    }
                });
                Volatile.Write(ref grains, all); return all;
            }
        }
    }
}
