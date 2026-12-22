using System; using System.Collections.Generic; using System.Linq; using Primal; using Primal.Planet; using Primal.WorldGen;

/// <summary>The sea floors: coral in warm water and kelp in cold, crowded shallows and a bare deep.</summary>
static class ChecksCoastal
{
    static bool Forest(Spot s) => s.metres < -4.5f && s.metres > -14 && s.marine < MarineRules.All.Length && MarineRules.All[s.marine].name == "Kelp Forest";

    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        var home = p.Centre(p.start); var picker = new PlantPicker(g, home.x, home.z, Plant.Usual); int n = p.Surface.Period / 64, icy = 0, hot = 0; double shallow = 0, deep = 0; int inShallow = 0, inDeep = 0, kelp = 0, tall = 0, soft = 0, coral = 0, bare = 0; var full = new int[3];
        for (int k = 0, forests = 0; k < 4000 && (k < 200 || forests < 60); k++) // 200 chunks from anywhere, then only kelp forests until there are enough of them
        {
            int x = (int)(GenNoise.Hash(13, k, 0) % (uint)n), z = (int)(GenNoise.Hash(13, k, 1) % (uint)(n / 2)); byte at = p.marine[p.Index(x * 64 + 32, z * 64 + 32)]; bool forest = at < MarineRules.All.Length && MarineRules.All[at].name == "Kelp Forest"; if (forest) forests++; else if (k >= 200) continue;
            var land = picker.Land(x, z); shallow += land.Count(s => s.metres < -2 && s.metres > -10 && s.temperature > .16f); deep += land.Count(s => s.metres < -50);
            var found = new List<Picked>(); picker.Chunk(x, z, land, default, new List<OutcropRock>(), found);
            // kelp by squares of 8 m, on those that lie in a forest of the right depth: none (lanes and clearings), some, close
            var stems = new int[64]; foreach (var f in found) if (f.kind == PlantKind.Kelp) stems[(int)(f.v * 8) * 8 + (int)(f.u * 8)]++;
            for (int q = 0; q < 64; q++) { var a = land[q / 8 * 32 + q % 8 * 2]; var b = land[q / 8 * 32 + 16 + q % 8 * 2 + 1]; if (Forest(a) && Forest(b)) full[Math.Min(2, stems[q])]++; }
            foreach (var f in found)
            {
                var s = land[Math.Min(15, (int)(f.v * 16)) * 16 + Math.Min(15, (int)(f.u * 16))]; if (s.metres > -10 && s.metres < -2 && s.temperature > .16f) inShallow++; else if (s.metres < -50) inDeep++;
                if (f.kind == PlantKind.Coral && s.temperature < .4f) icy++; if (f.kind == PlantKind.Kelp && s.temperature > .65f) hot++;
                if (f.kind == PlantKind.Kelp) { kelp++; if (new[] { 3, 5, 8, 12 }[f.variant] * f.scale > .7 * -g.Generated((x + f.u) * 64.0, (z + f.v) * 64.0, out _, out _)) tall++; if (s.marine <= 1) soft++; }
                if (f.kind == PlantKind.Coral) { coral++; if (s.marine <= 1 && s.patch < .5f) bare++; }
            }
        }
        say(icy == 0 && hot == 0, $"coral keeps to warm water and kelp to cold ({icy} and {hot} do not)");
        int squares = Math.Max(1, full.Sum()); say(kelp < 300 || full[2] > squares * .3 && full[0] > squares * .15 && full[0] < squares * .6 && tall > kelp * .4 && tall < kelp * .85, $"kelp stands close, with lanes, and most of it reaches for the surface ({100 * full[2] / squares}% of 8 m squares close, {100 * full[0] / squares}% free, {100 * tall / Math.Max(1, kelp)}% of {kelp} tall)");
        say(soft <= kelp * .06 && bare <= coral * .06, $"kelp and coral stand on hard ground ({soft} of {kelp} and {bare} of {coral} on open sand)"); // a point may lie a few metres beside the place that was looked at
        say(shallow < 500 || deep < 500 || inShallow / shallow > 8 * inDeep / deep, $"the shallows are full of life and the deep is bare ({inShallow / Math.Max(1, shallow) / .16:0.0} and {inDeep / Math.Max(1, deep) / .16:0.00} things on 100 m2)");
    }
}
