using System;
using System.Collections.Generic;
using System.Threading;
using Primal.WorldGen;

namespace Primal.Procedural
{
    /// <summary>
    /// Lays out a generated world's landmarks and zones in the handcrafted map's own terms (<see cref="GrasslandPlan"/>), at about
    /// its density: groves, thickets, meadows, deposits, warrens, dens and the growth along the water. WorldScatter, wildlife
    /// and GrasslandFeatures then treat them as they do the hand-placed ones.
    /// </summary>
    sealed class FeaturePlacer
    {
        const int Near = 500, Spread = 501, Waterside = 502, Stones = 503;
        /// <summary>Zone numbers take 4000 ids each; with this many, every id they lead to still fits a whole number.</summary>
        const int Most = 20000;
        /// <summary>Wolves den at least this far from the arrival, in metres.</summary>
        const double DenDistance = 360;

        readonly GroundMaker g; readonly WorldPlan p; readonly double sx, sz;
        readonly List<GrasslandPlan.Zone> zones = new List<GrasslandPlan.Zone>();
        readonly List<GrasslandPlan.Landmark> marks = new List<GrasslandPlan.Landmark>();

        public FeaturePlacer(GroundMaker ground) { g = ground; p = ground.Plan; (sx, sz) = p.Centre(p.start); }

        sealed class Dice
        {
            readonly int seed; int n;
            public Dice(int seed) { this.seed = seed; }
            public double Next() => GenNoise.Unit(seed, n++, 77);
            public double In(double a, double b) => a + (b - a) * Next();
        }

        /// <summary>rate: how many per square kilometre of the biomes it belongs to. away: metres from the arrival.</summary>
        sealed class Rule { public string kind; public double rate, small, large, steep = 14, away = 45; public int[] biomes; }

        static readonly int[] Meadow = { Biomes.Grassland }, Woods = { Biomes.Woodland, Biomes.Taiga, Biomes.Rainforest }, Mild = { Biomes.Grassland, Biomes.Woodland, Biomes.Taiga, Biomes.Savanna },
            Open = { Biomes.Grassland, Biomes.Savanna, Biomes.Tundra, Biomes.Badlands, Biomes.Desert },
            Land = { Biomes.Grassland, Biomes.Savanna, Biomes.Woodland, Biomes.Rainforest, Biomes.Tundra, Biomes.Taiga, Biomes.Badlands, Biomes.Desert, Biomes.Snow };

        // about what the handcrafted grassland holds on its two square kilometres
        static readonly Rule[] ZoneRules =
        {
            new Rule { kind = "open", rate = 2.5, small = 80, large = 130, biomes = Meadow, steep = 9, away = 0 },
            new Rule { kind = "copse", rate = 7, small = 26, large = 40, biomes = Meadow, away = 130 },
            new Rule { kind = "thicket", rate = 7, small = 9, large = 12, biomes = Mild },
            new Rule { kind = "flowers", rate = 5, small = 40, large = 60, biomes = Meadow },
            new Rule { kind = "mushrooms", rate = 6, small = 11, large = 18, biomes = Woods },
            new Rule { kind = "tallgrass", rate = 4.5, small = 25, large = 40, biomes = new[] { Biomes.Grassland, Biomes.Savanna } },
            new Rule { kind = "flint", rate = 3.5, small = 14, large = 26, biomes = Land, steep = 25 },
            new Rule { kind = "stone", rate = 4, small = 8, large = 30, biomes = Land, steep = 25 },
            new Rule { kind = "sticks", rate = 4, small = 23, large = 36, biomes = Woods },
            new Rule { kind = "warren", rate = 3.5, small = 12, large = 16, biomes = Meadow, away = 70 },
            new Rule { kind = "den", rate = 1, small = 6, large = 6, biomes = new[] { Biomes.Grassland, Biomes.Woodland, Biomes.Taiga }, away = DenDistance, steep = 20 },
        };
        static readonly Rule[] MarkRules =
        {
            new Rule { kind = "boulder", rate = 12, small = .55, large = 1.35, biomes = Land, steep = 25 },
            new Rule { kind = "carcass", rate = 2.5, small = .9, large = 1.3, biomes = Open, away = 120 },
            new Rule { kind = "shelter", rate = 1.2, small = .95, large = 1.2, biomes = Land, steep = 10, away = 120 },
            new Rule { kind = "cave", rate = .8, small = .95, large = 1.15, biomes = Land, steep = 14, away = 160 },
            new Rule { kind = "tor", rate = .9, small = .8, large = 1.2, biomes = Land, away = 140 },
            new Rule { kind = "arch", rate = .6, small = .8, large = 1.1, biomes = Land, steep = 12, away = 160 },
            new Rule { kind = "split", rate = .6, small = .9, large = 1.3, biomes = Land, away = 100 },
            new Rule { kind = "erratics", rate = .7, small = .9, large = 1.2, biomes = Land, away = 100 },
        };
        static readonly Dictionary<string, (string name, double reach)> Looks = new Dictionary<string, (string, double)>
        {
            ["tor"] = ("Tor", 11), ["arch"] = ("Stone Arch", 10), ["cave"] = ("Cave", 9), ["erratics"] = ("Scattered Stones", 8), ["shelter"] = ("Rock Shelter", 6),
            ["split"] = ("Split Rock", 5), ["carcass"] = ("Old Bones", 2.4), ["boulder"] = ("Boulder", 2.4), ["burrow"] = ("Burrow", 1),
        };

        public GrasslandPlan Place(CancellationToken cancel)
        {
            Arrival(); cancel.ThrowIfCancellationRequested();
            Scatter(MarkRules, Stones, Mark); cancel.ThrowIfCancellationRequested();
            Scatter(ZoneRules, Spread, Zone); cancel.ThrowIfCancellationRequested();
            Rivers(); Lakes(); if (zones.Count > Most) zones.RemoveRange(Most, zones.Count - Most);
            return new GrasslandPlan { landmarks = marks.ToArray(), zones = zones.ToArray() };
        }

        // ------------------------------------------------------------------ helpers
        static readonly double[] Cos = { 1, .7071067811865476, 0, -.7071067811865476, -1, -.7071067811865476, 0, .7071067811865476 };

        double FromStart(double x, double z) => Math.Sqrt((x - sx) * (x - sx) + (z - sz) * (z - sz));

        bool Dry(double x, double z, double room)
        {
            if (g.Depth(x, z) > -.2 || g.Height(x, z) < 1.2) return false;
            for (int k = 0; k < 8; k++) if (g.Depth(x + Cos[k] * room, z + Cos[(k + 6) % 8] * room) > -.2) return false;
            return true;
        }

        /// <summary>True when a landmark's footprint already lies here.</summary>
        bool Covered(double x, double z, double r)
        {
            foreach (var o in zones)
            {
                if (o.kind != "clear") continue;
                double dx = o.x - g.X0 - x, dz = o.z - g.Z0 - z, reach = o.r + r; if (dx * dx + dz * dz < reach * reach) return true;
            }
            return false;
        }

        void Add(string kind, double x, double z, double r, double y = 0) => zones.Add(new GrasslandPlan.Zone { kind = kind, x = (float)(x + g.X0), z = (float)(z + g.Z0), r = (float)r, y = (float)y });

        void Zone(Rule rule, double x, double z, Dice dice)
        {
            double r = dice.In(rule.small, rule.large); if (rule.kind != "open" && rule.kind != "flowers" && Covered(x, z, Math.Min(r, 6))) return;
            Add(rule.kind, x, z, r);
            if (rule.kind == "copse")
            {
                if (dice.Next() < .6) Add("sticks", x, z, r * .9);
                if (dice.Next() < .6) Add("mushrooms", x + dice.In(-.4, .4) * r, z + dice.In(-.4, .4) * r, dice.In(11, 16));
            }
            bool den = rule.kind == "den";
            if (den || rule.kind == "warren") for (int k = den ? 2 : 5; k > 0; k--) Single("burrow", x + dice.In(-.7, .7) * r, z + dice.In(-.7, .7) * r, dice.In(.8, 1.25) * (den ? 1.5 : 1), dice);
        }

        void Mark(Rule rule, double x, double z, Dice dice)
        {
            double size = dice.In(rule.small, rule.large), r = size * Looks[rule.kind].reach; if (Covered(x, z, r) || !Dry(x, z, r)) return;
            Single(rule.kind, x, z, size, dice); Add("clear", x, z, r); if (rule.kind == "carcass") Add("bones", x, z, dice.In(12, 14));
        }

        void Single(string kind, double x, double z, double size, Dice dice)
        {
            // mouths face downhill, so that a cave or shelter backs into the slope
            double yaw = dice.In(0, 360), east = g.Height(x + 4, z) - g.Height(x - 4, z), north = g.Height(x, z + 4) - g.Height(x, z - 4);
            if (Math.Abs(east) + Math.Abs(north) > .4) yaw = Math.Atan2(-east, -north) * 57.29577951308232;
            marks.Add(new GrasslandPlan.Landmark { kind = kind, name = Looks[kind].name, x = (float)(x + g.X0), z = (float)(z + g.Z0), yaw = (float)yaw, size = (float)size, seed = 1 + marks.Count * 37 + (p.Seed & 0xFFFF) });
        }

        // ------------------------------------------------------------------ close to the arrival
        /// <summary>What a first day needs, a short walk from where players wake, whatever the dice say elsewhere.</summary>
        void Arrival()
        {
            var dice = new Dice(GenNoise.Stream(p.Seed, Near)); Add("open", sx, sz, 85);
            Find("thicket", 70, 180, 11, dice); Find("copse", 115, 190, 30, dice); Find("sticks", 115, 190, 24, dice); Find("thicket", 120, 260, 10, dice);
            Find("flint", 130, 380, 18, dice); Find("stone", 130, 380, 18, dice); Find("warren", 200, 480, 14, dice); Find("flowers", 80, 300, 45, dice);
            Find("copse", 180, 340, 34, dice); Find("mushrooms", 180, 340, 13, dice);
        }

        /// <summary>Puts a zone on the gentlest free ground it can find between two distances from the arrival.</summary>
        void Find(string kind, double from, double to, double r, Dice dice)
        {
            double bx = 0, bz = 0, best = 1e9;
            for (int t = 0; t < 60; t++)
            {
                double x = sx + dice.In(-to, to), z = sz + dice.In(-to, to), d = FromStart(x, z); if (d < from || d > to || x < 0 || z < 0 || x > g.Side || z > g.Side || !Dry(x, z, Math.Min(r, 12))) continue;
                double cost = g.Steep(x, z) + dice.Next() * 8 + (g.RegionAt(x, z) == Biomes.Grassland ? 0 : 20);
                foreach (var o in zones)
                {
                    if (o.kind == "open") continue;
                    double dx = o.x - g.X0 - x, dz = o.z - g.Z0 - z, near = o.r + r; if (dx * dx + dz * dz < near * near) cost += 15;
                }
                if (cost < best) { best = cost; bx = x; bz = z; }
            }
            if (best < 1e9) Add(kind, bx, bz, r);
        }

        // ------------------------------------------------------------------ everywhere
        void Scatter(Rule[] rules, int stream, Action<Rule, double, double, Dice> place)
        {
            const double block = 128; int across = (int)Math.Ceiling(g.Side / block), seed = GenNoise.Stream(p.Seed, stream);
            for (int b = 0; b < across * across; b++)
            {
                var dice = new Dice(GenNoise.Stream(seed, b));
                foreach (var rule in rules)
                {
                    double expected = rule.rate * block * block / 1e6;
                    for (double roll = dice.Next(); roll < expected; roll += 1)
                    {
                        double x = (b % across + dice.Next()) * block, z = (b / across + dice.Next()) * block; if (x < 24 || z < 24 || x > g.Side - 24 || z > g.Side - 24) continue;
                        if (Array.IndexOf(rule.biomes, (int)g.RegionAt(x, z)) < 0 || FromStart(x, z) < rule.away || g.Steep(x, z) > rule.steep || !Dry(x, z, 4)) continue;
                        place(rule, x, z, dice);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ along the water
        static bool Barren(int region) => region == Biomes.Desert || region == Biomes.Snow || region == Biomes.Badlands;

        void Rivers()
        {
            int seed = GenNoise.Stream(p.Seed, Waterside); double keep = .8 * Math.Min(1, 8000.0 / Math.Max(1, g.nodes.Count));
            foreach (var n in g.nodes)
            {
                var dice = new Dice(GenNoise.Stream(seed, n.cell)); if (dice.Next() > keep) continue;
                double side = dice.Next() < .5 ? -1 : 1, half = n.width / 2, along = dice.In(-6, 6), x = n.x + n.dx * along, z = n.z + n.dz * along, roll = dice.Next();
                void Bank(string kind, double off, double r) => Add(kind, x - n.dz * side * (half + off), z + n.dx * side * (half + off), r);
                if (n.fall > .07 || Barren(g.RegionAt(n.x, n.z))) { if (roll < .6) Bank("bankstones", .6, dice.In(1.6, 2.8)); else Bank("gravel", .4, dice.In(2.4, 4)); continue; }
                if (roll < .24) Bank("reedbed", .3, dice.In(1.6, 3.4));
                else if (roll < .42) Bank("sedge", 1.6, dice.In(2, 6));
                else if (roll < .56) Bank("reeds", .4, dice.In(1.6, 3.2));
                else if (roll < .70) Bank("damp", 3, dice.In(2.6, 5));
                else if (roll < .80) Bank("gravel", .4, dice.In(2.2, 4));
                else if (roll < .85) Bank("driftwood", .8, dice.In(1.8, 3.4));
                else if (roll < .92) Bank("riverbush", 4, dice.In(3, 5));
                else if (roll < .97) Bank("watertrees", 4, dice.In(2.4, 5));
                else Bank("bankstones", .6, dice.In(1.6, 2.8));
                if (n.width > 7 && n.fall < .01 && dice.Next() < .25) Add("lilies", x - n.dz * side * half * .55, z + n.dx * side * half * .55, dice.In(1.4, 2.6), n.level + WorldPlan.SeaLevel);
            }
        }

        /// <summary>From a lake's outermost cells, out to where its shore really lies.</summary>
        void Lakes()
        {
            int seed = GenNoise.Stream(p.Seed, Waterside + 10);
            for (int i = 0; i < p.Cells; i++)
            {
                if (p.IsSea(i) || !p.IsLake(i)) continue;
                int dx = 0, dz = 0;
                for (int k = 0; k < 8; k += 2) { int ox = (int)Cos[k], oz = (int)Cos[(k + 6) % 8], j = p.Step(i, ox, oz); if (p.water[j] == WorldPlan.Dry && !p.IsSea(j)) { dx = ox; dz = oz; } }
                if (dx == 0 && dz == 0) continue;
                var dice = new Dice(GenNoise.Stream(seed, i)); if (dice.Next() > .75) continue;
                var (x, z) = p.Centre(i); double level = p.water[i] / (double)WorldPlan.Steps, slide = dice.In(-7, 7), shore = -1; x += dz * slide; z += dx * slide;
                for (double t = 0; t < 24 && shore < 0; t += .5) if (g.Height(x + dx * t, z + dz * t) > level) shore = t;
                if (shore < 0) continue;
                void Put(string kind, double off, double r, double y = 0) => Add(kind, x + dx * (shore + off), z + dz * (shore + off), r, y);
                if (Barren(g.RegionAt(x, z))) { Put("gravel", 0, dice.In(2.4, 4)); continue; }
                double roll = dice.Next();
                if (roll < .45) Put("reedbed", -.4, dice.In(2, 4)); else if (roll < .7) Put("sedge", 1.5, dice.In(2.5, 5)); else if (roll < .85) Put("reeds", -.3, dice.In(2, 3.5)); else Put("damp", 3, dice.In(2.5, 4.5));
                if (dice.Next() < .3) Put("lilies", -4, dice.In(1.8, 4), level + WorldPlan.SeaLevel);
            }
        }
    }
}
