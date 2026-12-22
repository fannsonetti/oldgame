using System;
using System.Threading;
using Primal.WorldGen;

namespace Primal.Planet
{
    /// <summary>Relief finer than the plan's 16 m cells.</summary>
    public sealed partial class PlanetGround
    {
        /// <summary>What a plan cell says about its fine relief: ground around it, which way it falls (as a step on the globe), and how strong each kind of relief is.</summary>
        struct Grain { public float low, high, fallX, fallY, fallZ, face, beds, ribs, mounds, hollows, dunes, tables, gullies, lava, sand, snow, ice, seabed; public bool drift; }
        const int Bed = 1140, Rib = 1141, Sink = 1142, Dune = 1143, Table = 1144, Lava = 1145;
        /// <summary>Metres between the ledges of bedded rock.</summary>
        const double Ledge = 3.4;
        /// <summary>Metres between the benches of badlands.</summary>
        const double Bench = 11;
        Grain[] grains; readonly object graining = new object(); int bed, rib, sink, dune, table, lava;

        /// <summary>Metres added to the smoothed ground at a canonical place, given its height above the sea and its place on the globe in metres.</summary>
        double Detail(double x, double z, double height, double px, double py, double pz, double high)
        {
            if (!Plan.Settings.Overworld) return (.5 + 3.5 * high) * GenNoise.Fbm(rough, px / 46, py / 46, pz / 46, 2) + (.12 + .5 * high) * GenNoise.Gradient(rougher, px / 9, py / 9, pz / 9);
            var all = Volatile.Read(ref grains) ?? Grains();
            double gx = x / WorldPlan.Cell - .5, gz = z / WorldPlan.Cell - .5, fx = Math.Floor(gx), fz = Math.Floor(gz), u = gx - fx, v = gz - fz; int ix = (int)fx, iz = (int)fz;
            double low = 0, top = 0, ax = 0, ay = 0, az = 0, face = 0, beds = 0, ribs = 0, mounds = 0, hollows = 0, dunes = 0, tables = 0, gullies = 0, flows = 0, snow = 0, ice = 0; bool drift = false;
            for (int k = 0; k < 4; k++)
            {
                double w = ((k & 1) == 0 ? 1 - u : u) * (k < 2 ? 1 - v : v); ref var g = ref all[Plan.At(ix + (k & 1), iz + (k >> 1))];
                low += w * g.low; top += w * g.high; ax += w * g.fallX; ay += w * g.fallY; az += w * g.fallZ; face += w * g.face; beds += w * g.beds; ribs += w * g.ribs; mounds += w * g.mounds; hollows += w * g.hollows; dunes += w * g.dunes; tables += w * g.tables; gullies += w * g.gullies; flows += w * g.lava; snow += w * g.snow; ice += w * g.ice; drift |= g.drift;
            }
            double add = mounds * GenNoise.Fbm(rough, px / 46, py / 46, pz / 46, 2) + (.05 + .1 * mounds) * GenNoise.Gradient(rougher, px / 9, py / 9, pz / 9);
            // Limestone country is pocked with shallow dry hollows.
            if (hollows > 0) add -= hollows * GridTools.Smooth(.15, .62, GenNoise.Gradient(sink, px / 34, py / 34, pz / 34));
            // Sand has filled the hollows under a dune field and buried its knolls. Smooth like the ground itself, or the plan's cells would show.
            if (drift) for (int j = -1; j <= 2; j++) for (int i = -1; i <= 2; i++) add += all[Plan.At(ix + i, iz + j)].sand * Spline(i - u) * Spline(j - v);
            // Dunes: ridges across the wind, which blows from pole to pole here. Two sets of them, unlike in spacing and course: where they cross, the higher one rules, so ridges fork and join.
            if (dunes > 0)
            {
                double wide = 46 * GenNoise.Gradient(dune + 2, px / 330, py / 330, pz / 330), bend = 30 * GenNoise.Fbm(dune, px / 140, py / 140, pz / 140, 2), crest = GenNoise.Gradient(dune + 1, px / 90, py / 90, pz / 90);
                double great = Drift((pz + wide + bend) / 58) * (.45 + .55 * GridTools.Smooth(-.35, .3, crest)), small = Drift((pz + .5 * wide - 1.1 * bend) / 36) * .62 * GridTools.Smooth(.25, -.2, crest);
                add += dunes * Math.Max(great, small);
            }
            add += Snowfield(px, py, pz, snow, ice);
            // Old lava: low broken ridges that wind through the ash.
            if (flows > 0) add += flows * (Crease(GenNoise.Fbm(lava, px / 62, py / 62, pz / 62, 2), .3) - .25 + .35 * Crease(GenNoise.Gradient(lava + 2, px / 17, py / 17, pz / 17), .35));
            // Gullies run down soft slopes: large ones, and small ones between them.
            if (gullies > 0)
            {
                double a = 0, b = 0; for (int k = -1; k <= 1; k++) { a += GenNoise.Gradient(rib + 1, (px + 2.2 * k * ax) / 36, (py + 2.2 * k * ay) / 36, (pz + 2.2 * k * az) / 36); b += GenNoise.Gradient(rib + 2, (px + k * ax) / 15, (py + k * ay) / 15, (pz + k * az) / 15); }
                add -= gullies * (Crease(a, .5) + .4 * Crease(b, .6));
            }
            // Ribs and gullies: noise drawn out along the fall of the slope.
            if (ribs > 0) { double s = 0; for (int k = -1; k <= 1; k++) s += GenNoise.Gradient(rib, (px + k * ax) / 13, (py + k * ay) / 13, (pz + k * az) / 13); add += ribs * (.45 - Math.Abs(s)); }
            // Badlands stand in benches: level on a hard bed, sheer below its edge. Gullies notch the edges, and here and there a slope is left to walk up.
            if (tables > 0)
            {
                double at = (height + add + 8 * GenNoise.Gradient(table, px / 260, py / 260, pz / 260)) / Bench, t = at - Math.Floor(at);
                add += tables * GridTools.Smooth(-.4, .05, GenNoise.Gradient(table + 1, px / 75, py / 75, pz / 75)) * (GridTools.Smooth(.36, .64, t) - t) * Bench;
            }
            // The plan spreads a cliff over two or three cells. Pull its foot and its edge apart, so the face between them stands steeper.
            if (face > 0 && top - low > 1) { double t = GridTools.Clamp01((height - low) / (top - low)); add += Math.Max(-5, Math.Min(5, face * (GridTools.Smooth(.2, .8, t) - t) * (top - low))); }
            // Ledges where harder beds come out of the slope, slightly tilted, here and there along a slope.
            if (beds > 0) { beds *= GridTools.Smooth(-.35, .3, GenNoise.Gradient(bed + 1, px / 38, py / 38, pz / 38)); double at = (height + add * .5 + 9 * GenNoise.Gradient(bed, px / 210, py / 210, pz / 210)) / Ledge, n = Math.Floor(at), t = at - n; add += beds * (.25 + GenNoise.Unit(bed, (int)n, 0)) * (GridTools.Smooth(.28, .8, t) - t) * Ledge; }
            return Math.Max(add, -height * .6);
        }

        /// <summary>Relief of the sea floor finer than the plan: ledges and gullies on rocky beds, low swells on sand. It never lifts a bed near the surface.</summary>
        double SeaBed(double x, double z, double height, double px, double py, double pz)
        {
            var all = Volatile.Read(ref grains) ?? Grains(); double gx = x / WorldPlan.Cell - .5, gz = z / WorldPlan.Cell - .5, fx = Math.Floor(gx), fz = Math.Floor(gz), u = gx - fx, v = gz - fz, hard = 0;
            for (int k = 0; k < 4; k++) hard += ((k & 1) == 0 ? 1 - u : u) * (k < 2 ? 1 - v : v) * all[Plan.At((int)fx + (k & 1), (int)fz + (k >> 1))].seabed;
            double ledge = .32 - Math.Abs(GenNoise.Gradient(rib, px / 24, py / 24, pz / 24));
            return Math.Min(-.3 * height, hard * (2.6 * GenNoise.Fbm(rough, px / 46, py / 46, pz / 46, 2) + 3.2 * ledge + .7 * GenNoise.Gradient(rougher, px / 9, py / 9, pz / 9)));
        }

        /// <summary>A dune in section, 0..1 over one step of its field: a long climb to a sharp crest, and a slip face.</summary>
        static double Drift(double at) { double t = at - Math.Floor(at), s = t / .76; return t < .76 ? s * s * (2 - s) : (1 - t) / .24; }
        /// <summary>1 where a noise passes zero, falling to 0 at the given value: a line that winds and forks.</summary>
        static double Crease(double n, double width) => Math.Max(0, 1 - Math.Abs(n) / width);

        /// <summary>Metres of sand laid on a cell, or blown off it, so that a dune field lies level whatever the rock below does. Nothing at the field's edge, beside water and by the sea.</summary>
        static double Sand(WorldPlan p, int i)
        {
            if (p.IsSea(i) || p.region[i] != Biomes.Desert) return 0; const int r = 7; double sum = 0, all = 0, away = r + 1;
            for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int j = p.Step(i, dx, dz); double d = Math.Sqrt(dx * dx + dz * dz); if (d > r + .5) continue;
                    if (p.IsSea(j) || p.water[j] != WorldPlan.Dry || p.region[j] != Biomes.Desert && d <= 2.5) away = Math.Min(away, p.region[j] == Biomes.DrySoil && p.water[j] == WorldPlan.Dry ? d + 1 : d);
                    double w = r + 1 - d; sum += w * Math.Max(0, p.Metres(j)); all += w;
                }
            return GridTools.Smooth(.5, 3.5, away) * Math.Max(-11, Math.Min(16, .95 * (sum / all - p.Metres(i))));
        }

        Grain[] Grains()
        {
            lock (graining)
            {
                if (grains != null) return grains; var p = Plan; var all = new Grain[p.Cells]; var laid = new float[p.Cells];
                bed = GenNoise.Stream(p.Seed, Bed); rib = GenNoise.Stream(p.Seed, Rib); sink = GenNoise.Stream(p.Seed, Sink); dune = GenNoise.Stream(p.Seed, Dune); table = GenNoise.Stream(p.Seed, Table); lava = GenNoise.Stream(p.Seed, Lava); double rugged = .55 + p.Settings.roughness / 100.0;
                GridTools.Rows(p.Rows, default, row => { for (int i = row * p.N; i < (row + 1) * p.N; i++) laid[i] = (float)Sand(p, i); });
                GridTools.Rows(p.Rows, default, row =>
                {
                    for (int i = row * p.N; i < (row + 1) * p.N; i++)
                    {
                        if (p.IsSea(i)) { string n = p.marine[i] == WorldPlan.NoMarine ? "" : MarineRules.All[p.marine[i]].name; all[i].seabed = n == "Coral Reef" || n == "Kelp Forest" || n == "Rocky Reef" || n == "Underwater Cliff" || n == "Ocean Ridge" ? 1 : n == "Polar Shallows" ? .6f : .2f; continue; }
                        double here = p.Metres(i), low = here, high = here, sx = 0, sy = 0, sz = 0; int sandy = 0, red = 0, black = 0; bool drift = false; // counts of nine cells, so that dunes sink away at the edge of the sand
                        for (int dz = -1; dz <= 1; dz++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int j = p.Step(i, dx, dz); double h = Math.Max(0, p.Metres(j)); if (p.region[j] == Biomes.Desert && p.water[j] == WorldPlan.Dry) sandy++; if (p.region[j] == Biomes.Badlands) red++; if (BiomeProfiles.Of(p.region[j]) == BiomeProfiles.Volcanic) black++; drift |= laid[j] != 0; low = Math.Min(low, h); high = Math.Max(high, h);
                                if (dx != 0 && dz != 0) continue; sx += (p.dirX[j] - p.dirX[i]) * (here - h); sy += (p.dirY[j] - p.dirY[i]) * (here - h); sz += (p.dirZ[j] - p.dirZ[i]) * (here - h);
                            }
                        double len = Math.Sqrt(sx * sx + sy * sy + sz * sz), rise = TerrainForms.Rise(p, i), steep = GridTools.Smooth(.3, .75, rise); int r = p.rock[i]; if (len > 0) len = 10 / len;
                        // Ice buries the rock, and wind smooths the ice.
                        double bare = p.cover[i] == (byte)Surface.IceSheet || p.cover[i] == (byte)Surface.Glacier || p.cover[i] == (byte)Surface.IceShelf ? 0 : 1;
                        bool sand = r == (int)Rock.Sandstone, lime = r == (int)Rock.Limestone, basalt = r == (int)Rock.Basalt, granite = r == (int)Rock.Granite, slate = r == (int)Rock.Slate; var form = (Landform)p.landform[i];
                        double bad = red / 9.0, soft = GridTools.Smooth(.05, .28, rise); // soft beds wear into benches and gullies on slopes where other rock keeps its soil
                        double L(int dx, int dz) { int j = p.Step(i, dx, dz); return Math.Max(0, p.Metres(j)) + laid[j]; } double lx = L(1, 0) - L(-1, 0), lz = L(0, 1) - L(0, -1), level = Math.Sqrt(lx * lx + lz * lz) / (2 * WorldPlan.Cell), field = sandy / 9.0; // the slope of the sand itself
                        all[i] = new Grain
                        {
                            snow = p.cover[i] == (byte)Surface.Snow ? 1 : 0, ice = p.cover[i] == (byte)Surface.IceSheet || p.cover[i] == (byte)Surface.Glacier ? 1 : 0,
                            sand = laid[i], drift = drift, tables = (float)(bare * bad * soft * (1 - .6 * GridTools.Smooth(.6, 1.2, rise))), gullies = (float)(bare * bad * soft * 3.6 * rugged), lava = (float)(bare * black / 9 * 2.6),
                            low = (float)low, high = (float)high, fallX = (float)(sx * len), fallY = (float)(sy * len), fallZ = (float)(sz * len),
                            face = (float)(bare * GridTools.Smooth(.4, .8, rise) * (r == (int)Rock.Sediment ? .35 : granite ? .6 : 1)),
                            beds = (float)(bare * Math.Max(steep, bad * soft) * (1 - .6 * bad * GridTools.Smooth(.5, 1, rise)) * (sand ? 1 : lime ? .8 : basalt ? .95 - .65 * black / 9 : granite ? .15 : slate ? .7 : 0)),
                            ribs = (float)(bare * steep * rugged * (granite ? 3 : basalt ? 1.8 + 1.2 * black / 9 : sand ? 1.7 : lime ? 2 : 2.4)),
                            mounds = (float)(Math.Max(.12, bare) * (1 - .8 * field) * (form == Landform.Plain || form == Landform.Floodplain || form == Landform.Delta ? .6 : form == Landform.Plateau ? .8 : 1.5 + .7 * steep) * (.5 + 1.1 * p.Settings.roughness / 100.0)),
                            hollows = (float)(lime ? bare * 1.7 * (1 - GridTools.Smooth(.12, .3, rise)) * GridTools.Smooth(4, 9, here) : 0),
                            dunes = (float)(sandy > 3 ? 8.5 * GridTools.Smooth(3, 9, sandy) * GridTools.Smooth(30, 80, p.ShoreMetres(i)) * (1 - GridTools.Smooth(.3, .55, p.wetness[i] / 255.0)) * (1 - .85 * GridTools.Smooth(.12, .42, level)) : 0),
                        };
                    }
                });
                Volatile.Write(ref grains, all); return all;
            }
        }
    }
}
