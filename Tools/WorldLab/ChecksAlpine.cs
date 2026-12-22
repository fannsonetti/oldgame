using System; using System.Collections.Generic; using Primal; using Primal.Planet; using Primal.WorldGen;

/// <summary>High ground is alpine where the climate allows, its meadows lie on gentle ground, and no tree stands past its treeline.</summary>
static class ChecksAlpine
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        int high = 0, alpine = 0, meadow = 0, steep = 0; var chunks = new SortedSet<(int x, int z)>();
        for (int i = 0; i < p.Cells; i++)
        {
            if (p.IsSea(i)) continue; bool own = BiomeProfiles.Of(p.region[i]) == BiomeProfiles.Alpine; double t = p.temperature[i] / 255.0;
            if (p.Metres(i) > 120 && t > .14 && t < .5 && p.rock[i] == (byte)Rock.Granite && p.water[i] == WorldPlan.Dry && BiomeProfiles.Of(p.region[i]) != BiomeProfiles.Frozen) { high++; if (own) alpine++; }
            if (p.region[i] == Biomes.AlpineMeadow) { meadow++; if (p.Slope(i) > 26.01) steep++; }
            if (own && chunks.Count < 60) { var c = p.Centre(i); chunks.Add(((int)(c.x / 64), (int)(c.z / 64))); }
        }
        say(alpine >= high * .9, $"high ground is alpine ({alpine} of {high} cells)"); say(steep == 0, $"alpine meadows lie on gentle ground ({steep} of {meadow} cells do not)");
        var home = p.Centre(p.start); var picker = new PlantPicker(g, home.x, home.z, Plant.Usual); int past = 0, alien = 0, stones = 0;
        foreach (var (x, z) in chunks)
        {
            if (p.Surface.Distance((x + .5) * 64, (z + .5) * 64, home.x, home.z) < 200) continue; // the arrival has its own trees
            var land = picker.Land(x, z); bool all = true, bare = true; foreach (var s in land) { if (s.biome != BiomeProfiles.Alpine) all = false; if (s.stand > 0) bare = false; } if (!all) continue;
            var found = new List<Picked>(); picker.Chunk(x, z, land, default, null, found);
            foreach (var f in found) { if (f.kind == PlantKind.Rock) stones++; if (f.kind == PlantKind.Pine && bare) past++; if (f.kind == PlantKind.Broadleaf || f.kind == PlantKind.Tall || f.kind == PlantKind.Acacia || f.kind == PlantKind.Cactus) alien++; }
        }
        say(past == 0 && alien == 0, $"alpine ground bears dwarf pines only, and none past the treeline ({past} past it, {alien} of other kinds, {stones} stones)");
    }
}
