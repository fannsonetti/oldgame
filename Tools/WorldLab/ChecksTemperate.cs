using System; using System.Collections.Generic; using System.Linq; using Primal; using Primal.Planet; using Primal.WorldGen;

/// <summary>The inside of temperate forest: closed but affordable, undergrown, with finds in reach, and a dark floor.</summary>
static class ChecksTemperate
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        var home = p.Centre(p.start); var picker = new PlantPicker(g, home.x, home.z, Plant.Usual); int n = p.Surface.Period / 64; var trees = new List<double>(); var seen = new HashSet<int>(); int under = 0, sticks = 0, places = 0; double pale = 0; var part = new double[Biomes.Count];
        for (int k = 0; k < p.Cells && trees.Count < 40; k++)
        {
            int i = (int)(k * 7919L % p.Cells); if (p.IsSea(i) || BiomeProfiles.Of(p.region[i]) != BiomeProfiles.TemperateForest || p.canopy[i] < 230) continue;
            var c = p.Centre(i); int cx = Math.Min(n - 1, (int)(c.x / 64)), cz = Math.Min(n / 2 - 1, (int)(c.z / 64)); var land = picker.Land(cx, cz);
            if (land.Any(s => s.biome != BiomeProfiles.TemperateForest || s.interior < .9f || s.steep > 22 || s.depth > 0 || s.coast != Coast.None) || !seen.Add(cz * n + cx)) continue; // closed forest throughout, away from the sea
            var found = new List<Picked>(); var rocks = new List<OutcropRock>(); picker.Outcrops(cx, cz, rocks); picker.Chunk(cx, cz, land, default, rocks, found);
            trees.Add(found.Count(f => f.kind <= PlantKind.Dead) / 40.96); under += found.Count(f => f.kind == PlantKind.Fern || f.kind == PlantKind.Bush || f.kind == PlantKind.Berry); sticks += found.Count(f => f.kind == PlantKind.Stick);
            foreach (var s in land.Where((_, at) => at % 37 == 0)) { g.Ecology.Cover(s.x, s.z, s.metres, double.NaN, s.steep, 0, part); pale += part[Biomes.Limestone] + part[Biomes.Sand] + part[Biomes.DrySoil] + part[Biomes.Badlands]; places++; }
        }
        if (trees.Count < 6) return; // too little closed forest on this planet to judge
        double mean = trees.Average(); say(mean > .9 && mean < 1.6, $"closed temperate forest carries 0.9 to 1.6 trees on 100 m² ({mean:0.00}, from {trees.Min():0.0} to {trees.Max():0.0} in {trees.Count} chunks)");
        say(under / (40.96 * trees.Count) > 1.5 && sticks >= 10 * trees.Count, $"it is undergrown, with sticks ({under / (40.96 * trees.Count):0.0} and {sticks / (40.96 * trees.Count):0.0} on 100 m²)"); say(pale / places < .12, $"its floor is dark ({100 * pale / places:0}% pale ground)");
    }
}
