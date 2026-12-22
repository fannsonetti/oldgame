using System; using System.Collections.Generic; using System.Linq; using Primal; using Primal.Planet; using Primal.WorldGen;

/// <summary>The boreal forest: conifers, mostly spruce, unevenly spread, and fewer and smaller towards its treelines.</summary>
static class ChecksBoreal
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        var home = p.Centre(p.start); var picker = new PlantPicker(g, home.x, home.z, Plant.Usual); var chunks = new HashSet<(int, int)>(); int cells = 0;
        for (int i = 0; i < p.Cells; i++) if (p.region[i] == Biomes.Taiga) { cells++; var c = p.Centre(i); if (p.Surface.Distance(c.x, c.z, home.x, home.z) > 220) chunks.Add(((int)(c.x / 64), (int)(c.z / 64))); }
        if (chunks.Count < 12) return; // hot planets have none
        var some = chunks.OrderBy(c => GenNoise.Hash(9, c.Item1, c.Item2)).Take(150).ToList();
        int spruce = 0, pine = 0, dwarf = 0, other = 0, dead = 0, logs = 0, stones = 0, berries = 0; double inside = 0, thin = 0, insideArea = 0, thinArea = 0, insideSize = 0, thinSize = 0; var clusters = new List<int>();
        foreach (var (x, z) in some)
        {
            var land = picker.Land(x, z); var rocks = new List<OutcropRock>(); picker.Outcrops(x, z, rocks); var found = new List<Picked>(); picker.Chunk(x, z, land, g.Habitats?.Landmark(x, z) ?? default, rocks, found); var quarter = new int[16];
            foreach (var s in land) if (s.biome == BiomeProfiles.BorealForest) { if (s.stand > .8f) insideArea += .0016; else if (s.stand < .55f) thinArea += .0016; } // hectares
            foreach (var f in found)
            {
                var s = land[Math.Min(15, (int)(f.v * 16)) * 16 + Math.Min(15, (int)(f.u * 16))]; if (s.biome != BiomeProfiles.BorealForest) continue;
                if (f.kind == PlantKind.Dead) dead++; else if (f.kind == PlantKind.Log) logs++; else if (f.kind == PlantKind.Rock) stones++; else if (f.kind == PlantKind.Berry) berries++;
                bool conifer = f.kind == PlantKind.Pine; if (!conifer) { if (f.kind == PlantKind.Broadleaf || f.kind == PlantKind.Tall || f.kind == PlantKind.Acacia) other++; continue; }
                if (f.variant < 3) spruce++; else if (f.variant < 6) pine++; else dwarf++; quarter[(int)(f.v * 4) * 4 + (int)(f.u * 4)]++;
                if (s.stand > .8f) { inside++; insideSize += f.scale; } else if (s.stand < .55f) { thin++; thinSize += f.scale; }
            }
            for (int q = 0; q < 16; q++) { bool whole = true; for (int k = 0; k < 16; k++) { var s = land[(q / 4 * 4 + k / 4) * 16 + q % 4 * 4 + k % 4]; whole &= s.biome == BiomeProfiles.BorealForest && s.interior > .7f && s.steep < 24; } if (whole) clusters.Add(quarter[q]); }
        }
        int trees = spruce + pine + dwarf + other; if (trees < 200) return;
        say(spruce > trees * .5 && other < trees * .12, $"the boreal forest is spruce ({100 * spruce / trees}%, Scots pine {100 * pine / trees}%, dwarf pine {100 * dwarf / trees}%, broadleaves {100 * other / trees}%; {dead} dead, {logs} logs, {stones} stones, {berries} berries in {some.Count} chunks)");
        if (insideArea > 4 && thinArea > 2 && thin > 0)
            say(thin / thinArea < .6 * inside / insideArea && thinSize / thin < .85 * insideSize / inside, $"it thins towards the treeline ({inside / insideArea:0} conifers a hectare of size {insideSize / inside:0.00}, then {thin / thinArea:0} of size {thinSize / thin:0.00})");
        if (clusters.Count >= 64) { double mean = clusters.Average(), spread = clusters.Average(c => (c - mean) * (c - mean)) / mean; say(spread > .8, $"its trees stand in clusters (16 m squares of closed forest hold {clusters.Min()} to {clusters.Max()}, mean {mean:0.0}, spread {spread:0.00}; a plain grid gives .5)"); }
    }
}
