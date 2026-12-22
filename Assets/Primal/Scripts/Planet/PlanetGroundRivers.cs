using System;
using System.Collections.Generic;
using Primal.WorldGen;

namespace Primal.Planet
{
    /// <summary>Rivers and lakes of overworld planets at one metre: streams bend through the plan's cells instead of joining their centres with straight lines.</summary>
    public sealed partial class PlanetGround
    {
        const int Shift = 1207, Pools = 1208, Bends = 1210, Parts = 5;
        /// <summary>Metres beside fresh water that know its level. A 4 m square that holds any water must find it at all its corners.</summary>
        const double Aware = 6.5;

        /// <summary>One bend of a stream, from the edge of a cell to the next edge, in metres from the cell's centre.</summary>
        sealed class Reach
        {
            public readonly double[] x = new double[Parts], z = new double[Parts];
            /// <summary>Widths and surfaces at both ends, the share of the length over which the surface falls, how sharply it bends (positive with the deep side to the right of the stream), length, speed on level water, and extra depth under a fall.</summary>
            public double wide0, wide1, level0, level1, ramp, bend, length, speed, plunge;
        }

        /// <summary>Plan heights with the ground at stream cells raised to their banks, since the bed is cut by the metre. Null on older planets.</summary>
        short[] banks;
        Reach[][] reaches; int pools;

        // ------------------------------------------------------------------ courses
        /// <summary>The canonical cell some steps away, and whether it lies there half-turned.</summary>
        int Beside(int i, int dx, int dz, out bool turned) => At(i % Plan.N + dx, i / Plan.N + dz, out turned);

        /// <summary>Where a neighbouring cell's stream point lies, seen from a cell's centre.</summary>
        (double x, double z) From(int i, int dx, int dz, double[] ox, double[] oz) { int j = Beside(i, dx, dz, out bool turned); double s = turned ? -1 : 1; return (dx * WorldPlan.Cell + s * ox[j], dz * WorldPlan.Cell + s * oz[j]); }

        /// <summary>Lays every stream as a chain of quadratic curves from cell edge to cell edge. Tributaries run into the same edge as their river, so they meet it at a slant and at one level.</summary>
        void Trace()
        {
            var p = Plan; pools = GenNoise.Stream(p.Seed, Pools); int seed = GenNoise.Stream(p.Seed, Shift), cells = p.Cells; var river = new List<int>(); var ox = new double[cells]; var oz = new double[cells]; banks = (short[])p.height.Clone(); reaches = new Reach[cells][];
            for (int i = 0; i < cells; i++) if (!p.IsSea(i) && p.river[i] != 0) { river.Add(i); banks[i] = (short)(p.water[i] + WorldPlan.Steps * 3 / 10); }
            // the way down and the main way up, as steps
            var down = new (int x, int z)[cells]; var up = new (int x, int z)[cells];
            foreach (int i in river)
            {
                int main = -1, arm = -1; (int x, int z) from = default, split = default;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue; int j = p.Step(i, dx, dz); if (j == p.down[i]) down[i] = (dx, dz); if (p.IsSea(j)) continue;
                        if (p.down[j] == i && p.water[j] != WorldPlan.Dry && (main < 0 || p.flow[j] > p.flow[main])) { main = j; from = (dx, dz); }
                        if (p.down[j] != i && j != p.down[i] && p.river[j] > p.river[i] && p.water[j] == p.water[i]) { arm = j; split = (dx, dz); } // an arm of a delta leaves its river here
                    }
                up[i] = main >= 0 ? from : arm >= 0 ? split : default;
            }
            // Small slow streams wander; wide ones and quick ones run smoothly.
            foreach (int i in river)
            {
                int d = p.down[i]; double fall = Math.Max(0, p.water[i] - (p.IsSea(d) ? 0 : (int)p.water[d])) / (double)WorldPlan.Steps, a = 5.5 / (1 + fall * .8) * Math.Max(.15, 1 - p.river[i] / 22.0); bool still = p.IsSea(d) || p.IsLake(d) || Lake(i, up[i]);
                if (still) a = 0; ox[i] = a * (2 * GenNoise.Unit(seed, i, 0) - 1); oz[i] = a * (2 * GenNoise.Unit(seed, i, 1) - 1);
            }
            for (int pass = 0; pass < 4; pass++)
            {
                var nx = new double[river.Count]; var nz = new double[river.Count];
                for (int k = 0; k < river.Count; k++)
                {
                    int i = river[k]; nx[k] = ox[i]; nz[k] = oz[i]; var u = up[i]; var d = down[i]; if (p.river[i] < 5 + 2 * pass || u == default || d == default || Lake(i, u) || Lake(i, d) || p.IsSea(p.down[i])) continue;
                    var a = From(i, u.x, u.z, ox, oz); var b = From(i, d.x, d.z, ox, oz); double x = (2 * ox[i] + a.x + b.x) / 4, z = (2 * oz[i] + a.z + b.z) / 4, l = Math.Sqrt(x * x + z * z); if (l > 9) { x *= 9 / l; z *= 9 / l; } nx[k] = x; nz[k] = z;
                }
                for (int k = 0; k < river.Count; k++) { ox[river[k]] = nx[k]; oz[river[k]] = nz[k]; }
            }
            Meander(river, up, down, ox, oz); var list = new List<Reach>();
            foreach (int i in river)
            {
                list.Clear(); int d = p.down[i]; double level = p.water[i] / (double)WorldPlan.Steps, wide = p.river[i], cx = ox[i], cz = oz[i]; bool sea = p.IsSea(d), lake = !sea && p.IsLake(d); (double x, double z) end = From(i, down[i].x, down[i].z, ox, oz), exit = ((cx + end.x) / 2, (cz + end.z) / 2); bool fed = false;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue; int j = p.Step(i, dx, dz); bool main = (dx, dz) == up[i], from = !p.IsSea(j) && p.down[j] == i && p.water[j] != WorldPlan.Dry; if (!main && !(from && p.river[j] != 0)) continue; // a lake leaves by one mouth
                        var a = From(i, dx, dz, ox, oz); double ax = (a.x + cx) / 2, az = (a.z + cz) / 2, own = p.river[j] == 0 ? wide : p.river[j], above = p.water[j] / (double)WorldPlan.Steps; if (main && !from) own = wide; fed = true;
                        if (p.river[j] == 0 || main && !from) list.Add(Straight(a.x, a.z, ax, az, own, own, above, above));
                        if (p.river[j] == 0 && from) Open(list, i, j, dx, dz, own);
                        list.Add(Curve(ax, az, cx, cz, exit.x, exit.z, own, main ? wide : own, above, level));
                    }
                if (!fed) list.Add(Straight(cx, cz, exit.x, exit.z, wide * .6, wide, level, level)); // a spring
                if (sea) list.Add(Straight(exit.x, exit.z, end.x, end.z, wide, wide * 1.5, level, .1)); else if (lake) list.Add(Straight(exit.x, exit.z, end.x, end.z, wide, wide * 1.2, level, p.water[d] / (double)WorldPlan.Steps));
                if (lake) Open(list, i, d, down[i].x, down[i].z, wide * 1.2);
                reaches[i] = list.ToArray();
            }
        }

        /// <summary>Carries a stream's bed on from the lake cell it meets towards the deepest one beyond, or a lake that ends in a narrow corner would pinch its mouth shut.</summary>
        void Open(List<Reach> list, int i, int lake, int dx, int dz, double wide)
        {
            var p = Plan; int best = -1; (int x, int z) to = default;
            for (int z = dz - 1; z <= dz + 1; z++)
                for (int x = dx - 1; x <= dx + 1; x++)
                {
                    if (Math.Max(Math.Abs(x), Math.Abs(z)) < 2) continue; int j = p.Step(i, x, z); if (p.IsSea(j) || !p.IsLake(j) || p.water[j] != p.water[lake]) continue;
                    if (best < 0 || p.height[j] < p.height[best]) { best = j; to = (x, z); }
                }
            if (best < 0) return; double level = p.water[lake] / (double)WorldPlan.Steps, c = WorldPlan.Cell; list.Add(Straight(dx * c, dz * c, (dx * .4 + to.x * .6) * c, (dz * .4 + to.z * .6) * c, wide, wide, level, level));
        }

        /// <summary>Swings slow streams from side to side along their course. Where the water falls they run straight.</summary>
        void Meander(List<int> river, (int x, int z)[] up, (int x, int z)[] down, double[] ox, double[] oz)
        {
            var p = Plan; int seed = GenNoise.Stream(p.Seed, Bends); var along = new int[p.Cells]; var way = new List<int>(); double s = globe / 170;
            foreach (int i in river)
            {
                way.Clear(); int e = i; while (!p.IsSea(e) && p.river[e] != 0 && along[e] == 0) { way.Add(e); e = p.down[e]; }
                int n = !p.IsSea(e) && p.river[e] != 0 ? along[e] : 0; for (int k = way.Count - 1; k >= 0; k--) along[way[k]] = ++n;
            }
            foreach (int i in river)
            {
                var u = up[i]; var d = down[i]; int to = p.down[i]; if (u == default || d == default || p.IsSea(to) || p.IsLake(to) || Lake(i, u)) continue;
                double fall = (p.water[i] - p.water[to]) / (double)WorldPlan.Steps, x = d.x - u.x, z = d.z - u.z, l = Math.Sqrt(x * x + z * z); if (l < 1) continue;
                double t = along[i] / 5.0 + .7 * GenNoise.Fbm(seed, p.dirX[i] * s, p.dirY[i] * s, p.dirZ[i] * s, 2); t -= Math.Floor(t); double swing = t < .5 ? 16 * t * (.5 - t) : -16 * (t - .5) * (1 - t);
                swing *= 6.5 * (1 - GridTools.Smooth(.25, 1.2, fall)) / l; x = ox[i] - z * swing; z = oz[i] + (d.x - u.x) * swing; l = Math.Sqrt(x * x + z * z); if (l > 8) { x *= 8 / l; z *= 8 / l; } ox[i] = x; oz[i] = z;
            }
        }

        /// <summary>Sea cliffs take the fine relief of the land. Only low shores, and any whose smoothed ground would move the coast, follow the plan exactly.</summary>
        void Cliffs()
        {
            var p = Plan; for (int i = 0; i < p.Cells; i++)
            {
                if ((near[i] & 1) == 0) continue; bool sea = p.IsSea(i), low = false; double smooth = 0;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int j = p.Step(i, dx, dz); smooth += banks[j] * (dx == 0 ? 4 : 1) * (dz == 0 ? 4 : 1); if (p.IsSea(j)) continue;
                        low |= p.IsLake(j) || p.river[j] != 0 || p.height[j] < 4 * WorldPlan.Steps;
                    }
                smooth /= 36.0 * WorldPlan.Steps; if (!low && (sea ? smooth < -1 : smooth > 2)) near[i] &= 0xFE;
            }
        }

        bool Lake(int i, (int x, int z) step) { if (step == default) return false; int j = Plan.Step(i, step.x, step.z); return !Plan.IsSea(j) && Plan.IsLake(j); }
        static Reach Straight(double ax, double az, double bx, double bz, double wide0, double wide1, double level0, double level1) => Curve(ax, az, (ax + bx) / 2, (az + bz) / 2, bx, bz, wide0, wide1, level0, level1);

        static Reach Curve(double ax, double az, double mx, double mz, double bx, double bz, double wide0, double wide1, double level0, double level1)
        {
            var r = new Reach { wide0 = wide0, wide1 = wide1, level0 = level0, level1 = level1 };
            for (int k = 0; k < Parts; k++) { double t = k / (Parts - 1.0), s = 1 - t; r.x[k] = s * s * ax + 2 * s * t * mx + t * t * bx; r.z[k] = s * s * az + 2 * s * t * mz + t * t * bz; if (k > 0) r.length += Math.Sqrt((r.x[k] - r.x[k - 1]) * (r.x[k] - r.x[k - 1]) + (r.z[k] - r.z[k - 1]) * (r.z[k] - r.z[k - 1])); }
            double px = mx - ax, pz = mz - az, qx = bx - mx, qz = bz - mz, l = Math.Sqrt((px * px + pz * pz) * (qx * qx + qz * qz)), drop = Math.Max(0, level0 - level1);
            r.bend = l < 1e-9 ? 0 : (px * qz - pz * qx) / l; // positive when it turns left, which wears the bank on the right
            // A small fall is spread over the whole bend. A large one drops at its start, into a pool; no steeper than the 4 m squares of the water can follow.
            double run = Math.Max(.1, r.length); r.ramp = drop < .5 ? 1 : Math.Min(1, Math.Max(8, 1.8 * drop) / run); r.speed = Math.Min(.9, (drop < .5 ? .15 + 12 * drop / run : .3) / (1 + Math.Max(0, wide1 - 10) / 40)); r.plunge = drop < .5 ? 0 : Math.Min(1.2, .15 + .2 * drop); return r;
        }

        // ------------------------------------------------------------------ one place
        /// <summary><see cref="Generated"/> on an overworld planet.</summary>
        double Overworld(double x, double z, out double water, out Stream stream)
        {
            var f = surface.Fold(x, z); x = f.x; z = f.z; water = double.NaN; stream = default;
            double gx = x / WorldPlan.Cell - .5, gz = z / WorldPlan.Cell - .5, fx = Math.Floor(gx), fz = Math.Floor(gz); int ix = (int)fx, iz = (int)fz; double u = gx - fx, v = gz - fz;
            double smooth = 0, exact = 0, calm = 0, lake = 0, shore = double.NaN;
            for (int j = -1; j <= 2; j++)
            {
                double wz = Spline(j - v);
                for (int i = -1; i <= 2; i++)
                {
                    int k = Plan.At(ix + i, iz + j); double h = banks[k]; smooth += h * wz * Spline(i - u); if ((near[k] & 1) == 0) continue;
                    bool inner = (i & ~1) == 0 && (j & ~1) == 0; if (inner) calm += (i == 0 ? 1 - u : u) * (j == 0 ? 1 - v : v);
                    if (Plan.IsSea(k) || !Plan.IsLake(k)) continue; if (inner) { water = Plan.water[k] / (double)WorldPlan.Steps; lake += (i == 0 ? 1 - u : u) * (j == 0 ? 1 - v : v); } else shore = Plan.water[k] / (double)WorldPlan.Steps;
                }
            }
            if (calm > 0) for (int c = 0; c < 4; c++) exact += banks[Plan.At(ix + (c & 1), iz + (c >> 1))] * ((c & 1) == 0 ? 1 - u : u) * ((c >> 1) == 0 ? 1 - v : v);
            double height = (smooth + (exact - smooth) * calm) / WorldPlan.Steps;
            if (calm < .999 && height > 0)
            {
                var d = surface.Direction(x, z); double px = d.x * globe, py = d.y * globe, pz = d.z * globe, high = Math.Min(1, height / 120);
                height += (1 - calm) * Detail(x, z, height, px, py, pz, high);
            }
            else if (calm < .999 && height < -1.5) { var d = surface.Direction(x, z); height += (1 - calm) * GridTools.Smooth(1.5, 5, -height) * SeaBed(x, z, height, d.x * globe, d.y * globe, d.z * globe); }
            if (lake > 0) { var d = surface.Direction(x, z); double s = globe / 13; height += 2 * lake * (1 - lake) * (GenNoise.Gradient(pools, d.x * s, d.y * s, d.z * s) + 1.5 * GenNoise.Gradient(pools, d.x * s * .4, d.y * s * .4, d.z * s * .4)); } // a ragged shore, still inside its banks
            int cx = (int)Math.Floor(x / WorldPlan.Cell), cz = (int)Math.Floor(z / WorldPlan.Cell);
            if ((near[Plan.At(cx, cz)] & 2) != 0) height = Carve(x, z, cx, cz, height, ref water, ref stream);
            // Beyond its own squares a lake only lends its level to the shore. Ground that falls away behind the shore is dry.
            if (double.IsNaN(water) && height >= shore) water = shore;
            return height;
        }

        /// <summary>Cuts the beds of the stream reaches near a place and shapes their banks. Where reaches meet, their surfaces flow into each other.</summary>
        double Carve(double x, double z, int cx, int cz, double height, ref double water, ref Stream stream)
        {
            // lean (the bend) and wide are means like the level, or banks would tear where another reach comes nearest
            double best = 1e6, sum = 0, levels = 0, spray = 0, gorge = 1e6, deep = 0, lean = 0, wide = 0, flat = 0, pace = 0, white = 0; var run = default(Stream);
            for (int j = -3; j <= 3; j++)
                for (int i = -3; i <= 3; i++)
                {
                    int k = At(cx + i, cz + j, out bool turned); var list = reaches[k]; if (list == null) continue;
                    double px = x - (cx + i + .5) * WorldPlan.Cell, pz = z - (cz + j + .5) * WorldPlan.Cell; if (turned) { px = -px; pz = -pz; }
                    if (px * px + pz * pz > 72 * 72) continue;
                    foreach (var r in list)
                    {
                        double near2 = 1e12, along = 0, side = 0, dirX = 0, dirZ = 0;
                        for (int n = 0; n < Parts - 1; n++)
                        {
                            double ex = r.x[n + 1] - r.x[n], ez = r.z[n + 1] - r.z[n], qx = px - r.x[n], qz = pz - r.z[n], l2 = ex * ex + ez * ez; if (l2 < 1e-9) continue;
                            double t = Math.Max(0, Math.Min(1, (qx * ex + qz * ez) / l2)), ox = qx - t * ex, oz = qz - t * ez, d2 = ox * ox + oz * oz, a = (n + t) / (Parts - 1), part = Bank + (r.wide0 + (r.wide1 - r.wide0) * a) / 2 - Math.Sqrt(d2);
                            if (part > 0) { double across = r.wide0 + (r.wide1 - r.wide0) * a; part *= part; part *= part; sum += part; wide += part * across; lean += part * r.bend * 4 * a * (1 - a) * (qx * ez - qz * ex < 0 ? -1 : 1); levels += part * (r.level0 + (r.level1 - r.level0) * Math.Min(1, a / r.ramp)); spray += part * r.plunge; pace += part * r.speed;
                                if (r.plunge > 0) white = Math.Max(white, .9 * GridTools.Smooth(0, 1.2, r.level0 - r.level1) * (1 - GridTools.Smooth(2, 9, Math.Max(0, Bank - Math.Sqrt(Math.Sqrt(part))) + Math.Max(0, a - r.ramp) * r.length))); } // a fall is white, and the water calms over some metres round it. Every piece counts, so that the surface has no seam on the inside of a bend
                            if (d2 >= near2) continue;
                            near2 = d2; along = (n + t) / (Parts - 1); side = qx * ez - qz * ex; dirX = ex; dirZ = ez; // side: positive to the right of the stream
                        }
                        double d = Math.Sqrt(near2), w = r.wide0 + (r.wide1 - r.wide0) * along, edge = d - w / 2; if (edge > 24) continue;
                        double fallen = Math.Min(1, along / r.ramp), level = r.level0 + (r.level1 - r.level0) * fallen, off = Math.Max(0, edge), far = off / 22;
                        gorge = Math.Min(gorge, level + .4 + 1.6 * off + 24 * far * far * far * far);
                        double bend = r.bend * 4 * along * (1 - along) * (side < 0 ? -1 : 1);
                        if (edge < 0) { double q = d / (w / 2), foot = r.plunge * Math.Min(1, 3 * along) * Math.Max(0, 1 - Math.Max(0, along - r.ramp) * r.length / 9); deep = Math.Max(deep, (.4 + w / 10) * (1 - q * q) * (1 + .7 * bend * q) + foot * Math.Min(1, 3 * (1 - q))); }
                        if (edge >= best) continue; best = edge; flat = r.level0 - r.level1 < .5 ? 1 : 0; double l = Math.Sqrt(dirX * dirX + dirZ * dirZ); if (turned) l = -l;
                        run = new Stream { x = (float)(dirX / l), z = (float)(dirZ / l) };
                    }
                }
            // The bed's sand and mud follow the speed, so it may not jump from one reach to the next, nor where a stream comes to rest in a lake.
            if (best < Bank) { run.speed = (float)(Math.Max(pace / sum, white) * (1 - GridTools.Smooth(3, Bank, best))); if (!double.IsNaN(water)) stream = run; }
            if (sum > 0) { lean /= sum; wide /= sum; }
            double from = double.IsNaN(water) ? 0 : Math.Max(0, water), under = Math.Max(0, Math.Min(1, (from - height) / .8)); bool drowned = height < 0 || height < water; // the bed of the sea or of a lake: cut into it, and raise it no more than meets the bank
            height = Math.Min(height, gorge); if (best >= Aware && !drowned && height < water) { water = double.NaN; stream = default; } // a lake's outlet has cut its shore below the lake: the lake ends at that shore
            if (best >= Bank) return height; double top = levels / sum;
            under *= 1 - GridTools.Smooth(.3, 1.2, top - from); // where the stream comes down high over the sea or a lake, rock carries it and its banks out to the foot of the fall
            if (best < 0)
            {
                var g = surface.Direction(x, z); double s = globe / 28, bed = top - .04 - deep * (1 + .35 * GenNoise.Gradient(pools, g.x * s, g.y * s, g.z * s)); // pools and riffles
                double floor = drowned ? height > bed ? bed : height + (bed - height) * (1 - under) : bed; if (drowned && !(double.IsNaN(water) && (height > -1.6 || top > .5))) return floor; water = top; // over the first of the sea's bed the two waters overlap
                stream = run; return floor;
            }
            // The outer bank of a bend stands steep, the inner one is a low bar. Wide slow rivers build a levee.
            double rise = top - .04 + (.16 + .38 * spray / sum) * Math.Min(2, best) + Math.Min(.4, Math.Max(0, wide - 8) * .03) * GridTools.Smooth(1, 5, best) * (1 - GridTools.Smooth(6, Bank, best)), q1 = best / Bank, quick = q1 * (2 - q1), slow = q1 * q1 * (3 - 2 * q1), k2 = GridTools.Smooth(Aware + 1, Bank, best);
            double to = height > rise ? rise + (height - rise) * (quick + (slow - quick) * Math.Max(0, Math.Min(1, .35 - lean))) : rise + (height - rise) * k2;
            if (best < Aware && (!drowned || double.IsNaN(water) && (height > -1.6 || top > .5))) { water = top; stream = run; }
            return drowned && to > height ? height + (to - height) * (1 - under) : to;
        }
    }
}
