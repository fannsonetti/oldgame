using System;
using System.Collections.Generic;
using Primal.WorldGen;

namespace Primal.Planet
{
    /// <summary>One rock of an outcrop. Stand the model at (x, z) on its canonical ground, <see cref="sink"/> metres below the surface.</summary>
    public readonly struct OutcropRock
    {
        public readonly double x, z;
        /// <summary>Scale of the model, turn about the world's up axis in degrees (the model's long side is its x axis), and metres to lower it.</summary>
        public readonly float size, yaw, sink;
        /// <summary>Index into EnvironmentModels.Rock.</summary>
        public readonly byte slot;
        public OutcropRock(double x, double z, float size, float yaw, float sink, byte slot) { this.x = x; this.z = z; this.size = size; this.yaw = yaw; this.sink = sink; this.slot = slot; }
    }

    /// <summary>
    /// Where bedrock breaks through an overworld planet's ground: beds along the brink of scarps, tors on granite, broken crests, scree under
    /// cliffs and boulders in ravines. It follows from the plan and the ground as the seed made them, so every machine gets the same rocks.
    /// </summary>
    public sealed class OutcropField
    {
        public const int Side = 64, Most = 40;
        const int Cells = Side / WorldPlan.Cell, Place = 1150, Patch = 1151;
        // slot ranges of EnvironmentModels.Rock
        const int Boulder = 0, Large = 5, Sandstone = 8, Limestone = 10, Basalt = 12;
        /// <summary>Half the length of a rock model at scale 1, and of a large boulder, and how far their undersides reach below their origin.</summary>
        const double Half = 1.2, LargeHalf = 2.5, Under = .3;
        readonly PlanetGround ground; readonly WorldPlan plan; readonly int place, patch;
        public OutcropField(PlanetGround ground) { this.ground = ground; plan = ground.Plan; place = GenNoise.Stream(plan.Seed, Place); patch = GenNoise.Stream(plan.Seed, Patch); }

        /// <summary>Adds the rocks of one canonical 64 m chunk, the largest first. Safe on any thread.</summary>
        public void Chunk(int cx, int cz, List<OutcropRock> into)
        {
            if (plan.rock == null) return; int first = into.Count; double x0 = cx * (double)Side, z0 = cz * (double)Side;
            for (int j = 0; j < Cells; j++) for (int i = 0; i < Cells; i++) Cell(cx * Cells + i, cz * Cells + j, into);
            // Large rocks take their places first; smaller ones that would stand inside them, or outside this chunk, go.
            into.Sort(first, into.Count - first, BySize); int kept = first;
            for (int k = first; k < into.Count && kept - first < Most; k++)
            {
                var r = into[k]; bool free = r.x >= x0 && r.z >= z0 && r.x < x0 + Side && r.z < z0 + Side;
                for (int o = first; o < kept && free; o++) { double dx = into[o].x - r.x, dz = into[o].z - r.z, near = .62 * (Reach(into[o]) + Reach(r)); free = dx * dx + dz * dz > near * near; }
                if (free) into[kept++] = r;
            }
            into.RemoveRange(kept, into.Count - kept);
        }

        static double Reach(in OutcropRock r) => r.size * (r.slot >= Large && r.slot < Sandstone ? LargeHalf : Half);
        static readonly IComparer<OutcropRock> BySize = Comparer<OutcropRock>.Create((a, b) => { int c = Reach(b).CompareTo(Reach(a)); if (c == 0) c = a.x.CompareTo(b.x); return c != 0 ? c : a.z.CompareTo(b.z); });

        void Cell(int gx, int gz, List<OutcropRock> into)
        {
            int c = plan.At(gx, gz); if (plan.IsSea(c) || plan.water[c] != WorldPlan.Dry) return;
            var cover = (Surface)plan.cover[c]; if (cover == Surface.IceSheet || cover == Surface.Glacier || cover == Surface.IceShelf) return;
            double here = plan.Metres(c), low = 0, high = 0, sum = 0;
            for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++) { double h = Math.Max(0, plan.Metres(plan.Step(c, dx, dz))) - here; low = Math.Min(low, h); high = Math.Max(high, h); sum += h; }
            // The way down, along the plane's own axes, because the rocks are asked for in canonical places.
            double fx = Math.Max(0, plan.Metres(plan.Step(c, -1, 0))) - Math.Max(0, plan.Metres(plan.Step(c, 1, 0))), fz = Math.Max(0, plan.Metres(plan.Step(c, 0, -1))) - Math.Max(0, plan.Metres(plan.Step(c, 0, 1))), l = Math.Sqrt(fx * fx + fz * fz), rise = l / (2 * WorldPlan.Cell);
            if (l < 1e-6) { fx = 1; fz = 0; } else { fx /= l; fz /= l; }
            var rock = BiomeProfiles.Of(plan.region[c]) == BiomeProfiles.Volcanic ? Rock.Basalt : (Rock)plan.rock[c]; var form = (Landform)plan.landform[c]; double roll = GenNoise.Unit(place, c, 0), s = plan.Globe / 85, many = GenNoise.Fbm(patch, plan.dirX[c] * s, plan.dirY[c] * s, plan.dirZ[c] * s, 2); // rocks come in stretches with bare ground between
            double x = (gx + .5) * WorldPlan.Cell, z = (gz + .5) * WorldPlan.Cell; bool solid = rock != Rock.Sediment;

            if (plan.region[c] == Biomes.Desert && many < .3) return; // sand has buried nearly all of it
            if (solid && low < -6.5 && high < 5 && sum < -18 && many > -.12) Brink(c, rock, x, z, fx, fz, into);
            else if (rock == Rock.Granite && rise < .4 && sum < -5 && many > .05 && roll < .3) Tor(c, x, z, fx, fz, into);
            else if (solid && form == Landform.Ridge && many > 0 && roll < .6) Heap(c, rock, x, z, -fz, fx, 3, 1.1, 1.9, 5, into);
            else if (high > 7.5 && rise < .75 && low > -5 && many > -.06) Heap(c, rock, x, z, -fz, fx, solid ? 6 : 3, .5, 1.35, 7.5, into);
            else if (form == Landform.Ravine && rise < .45 && many > -.1 && roll < .7) Heap(c, rock, x, z, -fz, fx, 3, .7, solid ? 1.9 : 1.2, 6, into);
        }

        /// <summary>A row of beds along the edge where the ground breaks away.</summary>
        void Brink(int c, Rock rock, double x, double z, double fx, double fz, List<OutcropRock> into)
        {
            for (int k = 0; k < 4; k++)
            {
                double along = (k - 1.5) * 4.4 + 1.6 * (GenNoise.Unit(place, c, 10 + k) - .5), px = x - fz * along, pz = z + fx * along, best = .35, at = 0, back = Level(px - fx * 10, pz - fz * 10), mid = Level(px - fx * 7, pz - fz * 7);
                for (int t = -4; t <= 10; t += 3) { double next = Level(px + fx * t, pz + fz * t), bend = 2 * mid - back - next; if (bend > best) { best = bend; at = t - 3; } back = mid; mid = next; }
                if (best <= .35) continue;
                Stand(c, 30 + k, rock, px + fx * (at - .8), pz + fz * (at - .8), 1.25 + 1.35 * GenNoise.Unit(place, c, 20 + k), -fz, fx, 14, into);
            }
        }

        /// <summary>One or two large granite blocks of unlike size, with smaller ones leaning about them.</summary>
        void Tor(int c, double x, double z, double fx, double fz, List<OutcropRock> into)
        {
            double a = .7 + .55 * GenNoise.Unit(place, c, 44), b = GenNoise.Unit(place, c, 45), apart = 3.2 + 2.6 * GenNoise.Unit(place, c, 46), side = b < .3 ? -1 : 1;
            Stand(c, 40, Rock.Granite, x, z, a, fx, fz, 180, into, true); if (b < .6) Stand(c, 41, Rock.Granite, x - fz * apart * side, z + fx * apart * side, .45 + .4 * GenNoise.Unit(place, c, 47), fx, fz, 180, into, true);
            Heap(c, Rock.Granite, x, z, fx, fz, 5, .8, 1.7, 6.5, into);
        }

        /// <summary>Loose rocks about a cell's middle, few of them large.</summary>
        void Heap(int c, Rock rock, double x, double z, double ax, double az, int count, double small, double big, double reach, List<OutcropRock> into)
        {
            for (int k = 0, draw = 80; k < count; k++, draw += 4)
            {
                double u = (2 * GenNoise.Unit(place, c, draw) - 1) * reach, v = (2 * GenNoise.Unit(place, c, draw + 1) - 1) * reach * .7, s = GenNoise.Unit(place, c, draw + 2);
                Stand(c, draw + 3, rock, x + ax * u - az * v, z + az * u + ax * v, small + (big - small) * s * s, ax, az, 50, into);
            }
        }

        /// <summary>Beds a rock with its long side along (ax, az), give or take some degrees, deep enough to leave no gap below. Leaves it out where the ground is too steep to hold it.</summary>
        void Stand(int c, int draw, Rock rock, double x, double z, double size, double ax, double az, double turn, List<OutcropRock> into, bool large = false)
        {
            double mid = Level(x, z, out double water); if (mid < .4 || !double.IsNaN(water)) return;
            double r = (large ? LargeHalf : Half) * size, under = Math.Min(Math.Min(Level(x + ax * r, z + az * r), Level(x - ax * r, z - az * r)), Math.Min(Level(x - az * r * .8, z + ax * r * .8), Level(x + az * r * .8, z - ax * r * .8)));
            for (int k = 0; k < 4; k++) { double a = (k & 1) == 0 ? .6 * r : -.6 * r, b = k < 2 ? .6 * r : -.6 * r; under = Math.Min(under, Level(x + ax * a - az * b, z + az * a + ax * b)); } // and at its corners, which may lie further down the slope
            double sink = Math.Max(.1 * size, mid - under - Under * size * .6); if (sink > .72 * size * (large ? 2 : 1)) return;
            uint pick = GenNoise.Hash(place, c, draw + 500);
            int slot = large ? Large + (pick % 6 < 3 ? 0 : pick % 6 < 5 ? 2 : 1) : // the second one is a stack of three, and known again at once
                 rock == Rock.Sandstone ? Sandstone + (int)(pick % 2) : rock == Rock.Limestone ? Limestone + (int)(pick % 2) : rock == Rock.Basalt ? Basalt + (int)(pick % 2) : Boulder + (int)(pick % 5);
            double yaw = Math.Atan2(-az, ax) * 180 / Math.PI + turn * (2 * GenNoise.Unit(place, c, draw + 900) - 1); yaw = Math.Floor((yaw + 720) % 360);
            into.Add(new OutcropRock(x, z, (float)size, (float)yaw, (float)sink, (byte)slot));
        }

        double Level(double x, double z) => ground.Generated(x, z, out _, out _);
        double Level(double x, double z, out double water) => ground.Generated(x, z, out water, out _);
    }
}
