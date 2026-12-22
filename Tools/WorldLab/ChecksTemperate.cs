using System; using System.Collections.Generic; using System.Linq; using Primal; using Primal.Planet; using Primal.WorldGen;

/// <summary>The inside of temperate forest: stands of one kind, clusters whose crowns close with room between them, undergrowth, and a floor of litter.</summary>
static class ChecksTemperate
{
    /// <summary>Metres across the crown at scale 1 (environment_manifest.json).</summary>
    static double Crown(Picked f) => f.kind == PlantKind.Broadleaf ? f.variant < 3 ? 5.2 : f.variant < 6 ? 3.5 : 5.7 : f.kind == PlantKind.Pine ? 3.8 : 0;

    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        var home = p.Centre(p.start); var picker = new PlantPicker(g, home.x, home.z, Plant.Usual); int n = p.Surface.Period / 64; var trees = new List<double>(); var seen = new HashSet<int>(); int under = 0, sticks = 0, places = 0, main = 0, both = 0, astray = 0, mixed = 0; double pale = 0, red = 0, green = 0, blue = 0; var part = new double[Biomes.Count]; var shade = new List<double>();
        for (int k = 0; k < p.Cells && trees.Count < 40; k++)
        {
            int i = (int)(k * 7919L % p.Cells); if (p.IsSea(i) || BiomeProfiles.Of(p.region[i]) != BiomeProfiles.TemperateForest || p.canopy[i] < 230) continue;
            var c = p.Centre(i); int cx = Math.Min(n - 1, (int)(c.x / 64)), cz = Math.Min(n / 2 - 1, (int)(c.z / 64)); var land = picker.Land(cx, cz);
            if (land.Any(s => s.biome != BiomeProfiles.TemperateForest || s.steep > 26 || s.depth > 0 || s.coast != Coast.None) || land.Average(s => s.interior) < .93f || !seen.Add(cz * n + cx)) continue; // closed forest throughout, away from the sea
            var found = new List<Picked>(); var rocks = new List<OutcropRock>(); picker.Outcrops(cx, cz, rocks); picker.Chunk(cx, cz, land, default, rocks, found);
            trees.Add(found.Count(f => f.kind <= PlantKind.Dead) / 40.96); under += found.Count(f => f.kind == PlantKind.Fern || f.kind == PlantKind.Bush || f.kind == PlantKind.Berry); sticks += found.Count(f => f.kind == PlantKind.Stick);
            foreach (var square in found.Where(f => f.kind == PlantKind.Broadleaf && f.variant < 6).GroupBy(f => (int)(f.v * 2) * 2 + (int)(f.u * 2))) { int oaks = square.Count(f => f.variant < 3), all = square.Count(); if (all < 5) continue; main += Math.Max(oaks, all - oaks); both += all; }
            foreach (var f in found) { mixed += f.kind == PlantKind.Tall || f.kind == PlantKind.Acacia || f.kind == PlantKind.Broadleaf && f.variant > 7 ? 1 : 0; if (f.kind == PlantKind.Broadleaf && f.variant > 5 && land[Math.Min(15, (int)(f.v * 16)) * 16 + Math.Min(15, (int)(f.u * 16))].bank < .3f) astray++; }
            for (int q = 0; q < 16; q++) shade.Add(found.Where(f => (int)(f.v * 4) * 4 + (int)(f.u * 4) == q).Sum(f => Math.PI / 4 * Math.Pow(Crown(f) * f.scale, 2)) / 256);
            foreach (var s in land.Where((_, at) => at % 37 == 0))
            {
                g.Ecology.Cover(s.x, s.z, s.metres, double.NaN, s.steep, 0, part); pale += part[Biomes.Limestone] + part[Biomes.Sand] + part[Biomes.DrySoil] + part[Biomes.Badlands]; places++;
                for (int l = 0; l < part.Length; l++) { red += part[l] * Biomes.All[l].color.r; green += part[l] * Biomes.All[l].color.g; blue += part[l] * Biomes.All[l].color.b; }
            }
        }
        if (trees.Count < 6) return; // too little closed forest on this planet to judge
        shade.Sort(); double mean = trees.Average(), dense = shade.Skip(shade.Count * 3 / 4).Average(), airy = shade.Take(shade.Count / 4).Average(); red /= places; green /= places; blue /= places;
        say(mean > .7 && mean < 1.4, $"closed temperate forest carries 0.7 to 1.4 trees on 100 m² ({mean:0.00}, from {trees.Min():0.0} to {trees.Max():0.0} in {trees.Count} chunks)");
        say(dense > .6 && airy < .15, $"its crowns close in clusters with aisles between them ({dense:0.00} times the ground in the fullest quarter of its 16 m squares, {airy:0.00} in the emptiest)");
        say(main > both * .8 && astray == 0 && mixed == 0, $"one kind of tree makes a stand ({100 * main / Math.Max(1, both)}% of the trees of a 32 m square; {astray} willows away from water, {mixed} trees of other climates)");
        say(under / (40.96 * trees.Count) > 1.5 && sticks >= 10 * trees.Count, $"it is undergrown, with sticks ({under / (40.96 * trees.Count):0.0} and {sticks / (40.96 * trees.Count):0.0} on 100 m²)");
        say(pale / places < .12 && green > .3 && green < .42 && red > .82 * green && blue < red, $"its floor is brown-green litter, neither pale nor black ({100 * pale / places:0}% pale ground, colour {red:0.00} {green:0.00} {blue:0.00})");
    }
}
