using System;
using Primal.WorldGen;
using static Primal.WorldGen.GridTools;

namespace Primal.Planet
{
    /// <summary>Shared by terrain paint, the resource grid and grass. All distances are metres on the folded surface.</summary>
    public sealed class PlanetHabitats
    {
        readonly WorldPlan plan;
        readonly int wood, patch, stone, bloom, marks;
        readonly byte[] waterDistance;
        readonly int homeMark;

        public struct Cover
        {
            public float grove, scrub, stone, flowers, bank, grass, soil;
            public int species;
        }

        public PlanetHabitats(WorldPlan plan)
        {
            this.plan = plan;
            wood = GenNoise.Stream(plan.Seed, 151);
            patch = GenNoise.Stream(plan.Seed, 152);
            stone = GenNoise.Stream(plan.Seed, 153);
            bloom = GenNoise.Stream(plan.Seed, 154);
            marks = GenNoise.Stream(plan.Seed, 155);
            // Only the first 38 m matter. Stamp a bounded band around wet cells instead of
            // running another whole-planet distance transform on the gameplay thread.
            waterDistance = new byte[plan.Cells];
            Array.Fill(waterDistance, (byte)15);
            for (int i = 0; i < plan.Cells; i++)
            {
                if (plan.water[i] == WorldPlan.Dry) continue;
                for (int z = -2; z <= 2; z++)
                    for (int x = -2; x <= 2; x++)
                    {
                        int j = plan.Step(i, x, z);
                        int a = Math.Abs(x), b = Math.Abs(z);
                        int cost = 5 * Math.Max(a, b) + 2 * Math.Min(a, b);
                        if (cost < waterDistance[j]) waterDistance[j] = (byte)cost;
                    }
            }
            homeMark = FindLookout();
        }

        internal double Fresh(double x, double z)
        {
            double u = x / WorldPlan.Cell - .5, v = z / WorldPlan.Cell - .5;
            int a = (int)Math.Floor(u), b = (int)Math.Floor(v);
            u -= a; v -= b;
            double Row(int j) => (1 - u) * waterDistance[plan.At(a, j)] + u * waterDistance[plan.At(a + 1, j)];
            return ((1 - v) * Row(b) + v * Row(b + 1)) * Unit * WorldPlan.Cell;
        }

        public Cover Sample(double x, double z)
        {
            var d = plan.Surface.Direction(x, z);
            double radius = plan.Surface.Radius;
            double Noise(int seed, double span)
            {
                double k = radius / span;
                return GenNoise.Gradient(seed, k * d.x, k * d.y, k * d.z);
            }
            double country = Noise(wood, 164), tuft = Noise(patch, 19);
            double bank = 1 - Smooth(7, 38, Fresh(x, z) + 6 * tuft);
            double rock = Smooth(.19, .52, Noise(stone, 73) + .25 * tuft) * (1 - .8 * bank);
            double canopy = Smooth(.03, .42, country + .65 * Noise(wood + 1, 38) + .27 * bank) * (1 - rock);
            double scrub = Smooth(.02, .45, tuft + .2 * canopy + .15 * bank) * (1 - .8 * rock);
            double petals = Noise(bloom, 48);
            double flowers = Smooth(.21, .49, petals + .31 * tuft) * (1 - canopy) * (1 - rock);
            double bare = Smooth(.22, .54, -tuft + .18 * rock) * (1 - bank);
            return new Cover
            {
                grove = (float)canopy, scrub = (float)scrub, stone = (float)rock,
                flowers = (float)flowers, bank = (float)bank, soil = (float)bare,
                grass = (float)((1 - .82 * rock) * (1 - .83 * bare) * (1 - .42 * canopy) * (.85 + .55 * scrub + .65 * flowers)),
                species = (int)(Clamp01(.5 + .85 * Noise(bloom + 1, 95)) * 3.999)
            };
        }

        // One candidate inside each 64 m chunk. Even the largest arch and its apron fit entirely inside its owner.
        public struct Site
        {
            public string kind;
            public int seed;
            public float x, z, size, yaw, radius;
            public bool Contains(float px, float pz, float margin = 0) =>
                kind != null && (px - x) * (px - x) + (pz - z) * (pz - z) < (radius + margin) * (radius + margin);
        }

        int Candidate(int cx, int cz)
        {
            int c = plan.At(cx * 4 + 1, cz * 4 + 1);
            return plan.Step(c, (int)(GenNoise.Hash(marks, c, 0) & 1), (int)(GenNoise.Hash(marks, c, 1) & 1));
        }

        bool Dry(int c)
        {
            if (plan.Metres(c) < 2 || plan.Slope(c) > 14) return false;
            for (int z = -1; z <= 1; z++)
                for (int x = -1; x <= 1; x++)
                {
                    int j = plan.Step(c, x, z);
                    if (plan.water[j] != WorldPlan.Dry || plan.Metres(j) < 1 || Math.Abs(plan.Metres(j) - plan.Metres(c)) > 6) return false;
                }
            return true;
        }

        int FindLookout()
        {
            var home = plan.Centre(plan.start);
            int best = -1;
            double score = double.MinValue;
            for (int z = -3; z <= 3; z++)
                for (int x = -3; x <= 3; x++)
                {
                    var f = plan.Surface.Fold(home.x + x * 64, home.z + z * 64);
                    int c = Candidate((int)f.x / 64, (int)f.z / 64);
                    var p = plan.Centre(c);
                    double distance = plan.Distance(home.x, home.z, p.x, p.z);
                    if (distance < 50 || distance > 180) continue;
                    bool compact = !Dry(c);
                    if (compact && (plan.Metres(c) < 1.5 || plan.Slope(c) > 15 || waterDistance[c] < 6 ||
                        plan.ShoreMetres(c) < 22)) continue;
                    double value = plan.Metres(c) - (compact ? 80 : 0) - .22 * Math.Abs(distance - 90) - plan.Slope(c);
                    var near = plan.Surface.Nearest(home.x, home.z, p.x, p.z);
                    for (int k = 1; k < 8; k++)
                    {
                        double t = k / 8.0;
                        int j = plan.Index(home.x + t * (near.x - home.x), home.z + t * (near.z - home.z));
                        double sight = (plan.Metres(plan.start) + 2) * (1 - t) + (plan.Metres(c) + 9) * t;
                        value -= 3 * Math.Max(0, plan.Metres(j) - sight);
                    }
                    if (value > score) { score = value; best = c; }
                }
            return best;
        }

        public Site Landmark(int cx, int cz)
        {
            int c = Candidate(cx, cz);
            var p = plan.Centre(c);
            var home = plan.Centre(plan.start);
            bool first = c == homeMark;
            if (!first)
            {
                double roll = GenNoise.Unit(marks, c, 2);
                if (roll > .24 || !Dry(c) || plan.Distance(home.x, home.z, p.x, p.z) < 132) return default;
                var field = Sample(p.x, p.z);
                if (roll > .062 + .14 * field.stone + .038 * field.bank) return default;
            }
            double pick = GenNoise.Unit(marks, c, 3);
            string kind = first ? (!Dry(c) ? "split" : pick < .5 ? "tor" : "arch") :
                plan.Slope(c) > 8 ? "erratics" : pick < .2 ? "split" : pick < .4 ? "shelter" :
                pick < .57 ? "arch" : pick < .74 ? "cave" : pick < .88 ? "erratics" : "tor";
            float size = (float)((first ? 1 : .76) + .36 * GenNoise.Unit(marks, c, 4));
            return new Site { kind = kind, seed = GenNoise.Stream(marks, c), x = (float)p.x, z = (float)p.z,
                size = size, yaw = (float)(360 * GenNoise.Unit(marks, c, 5)),
                radius = size * (kind == "shelter" ? 5 : kind == "split" ? 6 : kind == "arch" ? 14 : kind == "erratics" ? 16 : 11) };
        }
    }
}
