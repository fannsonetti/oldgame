using System; using System.Linq; using Primal; using Primal.Planet; using Primal.WorldGen;

/// <summary>Volcanic waste is black rock and grey ash wherever one stands in it, also where a strip of another rock runs through.</summary>
static class ChecksVolcanic
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        int land = 0, basalt = 0, own = 0, ash = 0, strange = 0, steep = 0; var on = new int[BiomeProfiles.All.Length]; double dark = 0, points = 0, red = 0; var part = new double[Biomes.Count];
        for (int i = 0; i < p.Cells; i++)
        {
            if (p.IsSea(i)) continue; land++; int b = BiomeProfiles.Of(p.region[i]); if (p.rock[i] == (byte)Rock.Basalt) { basalt++; on[b]++; }
            if (b != BiomeProfiles.Volcanic) continue; own++; if (p.region[i] == Biomes.Ash) ash++; if (p.rock[i] != (byte)Rock.Basalt) strange++; if (p.Slope(i) > 25) steep++;
            bool inside = p.ShoreMetres(i) > 50; for (int k = 0; k < 9; k++) if (BiomeProfiles.Of(p.region[p.Step(i, k % 3 - 1, k / 3 - 1)]) != b) inside = false; if (!inside) continue;
            var c = p.Centre(i); double h = g.Height(c.x, c.z, out double water), ex = g.Height(c.x + 1, c.z, out _) - h, ez = g.Height(c.x, c.z + 1, out _) - h; if (h < water) continue;
            g.Ecology.Cover(c.x, c.z, h, water, Math.Atan(Math.Sqrt(ex * ex + ez * ez)) * 180 / Math.PI, 0, part); points++; dark += part[Biomes.Volcanic] + part[Biomes.Ash]; red += part[Biomes.Badlands] + part[Biomes.Limestone] + part[Biomes.MountainRock] + part[Biomes.Cliff];
        }
        string all = string.Join(", ", Enumerable.Range(0, on.Length).Where(k => on[k] > 0).OrderByDescending(k => on[k]).Select(k => $"{BiomeProfiles.All[k].name} {100 * on[k] / Math.Max(1, basalt)}"));
        say(red <= points * .015, $"volcanic ground hardly shows another rock ({100 * red / Math.Max(1, points):0.0}% does; {100 * dark / Math.Max(1, points):0}% is basalt or ash). It has {100.0 * own / land:0.0}% of the land, {100 * ash / Math.Max(1, own)}% of it ash, {100 * steep / Math.Max(1, own)}% steep, {100 * points / Math.Max(1, own):0}% away from its border, {100 * strange / Math.Max(1, own)}% not on basalt; basalt is {100.0 * basalt / land:0.0}%: {all}");
    }
}
