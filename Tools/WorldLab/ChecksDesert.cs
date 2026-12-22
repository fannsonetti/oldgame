using System; using System.Collections.Generic; using Primal; using Primal.Planet; using Primal.WorldGen;

/// <summary>Deserts lie in the driest warm land, and nothing leafy stands in them away from water.</summary>
static class ChecksDesert
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        int dry = 0, green = 0, sand = 0, field = 0; double steep = 0, was = 0; var chunks = new HashSet<(int, int)>();
        for (int i = 0; i < p.Cells; i++)
        {
            if (p.IsSea(i)) continue; if (p.region[i] == Biomes.Desert) { sand++; int own = 0; for (int k = 0; k < 9; k++) if (p.region[p.Step(i, k % 3 - 1, k / 3 - 1)] == Biomes.Desert) own++; if (own > 6) field++; }
            int b = BiomeProfiles.Of(p.region[i]); if (b == BiomeProfiles.Desert && chunks.Count < 150) { var c = p.Centre(i); chunks.Add(((int)(c.x / 64), (int)(c.z / 64))); }
            if (p.temperature[i] < .58 * 255 || p.moisture[i] > .2 * 255 || p.Metres(i) > 150 || Near(p, p.start, i)) continue;
            dry++; if (b == BiomeProfiles.Meadow || b == BiomeProfiles.TemperateForest || b == BiomeProfiles.Rainforest || b == BiomeProfiles.Swamp) green++;
        }
        say(dry < 100 || green <= dry * .06, $"the driest warm land bears no meadow or wood ({green} of {dry} cells)");

        // The lie of the sand from cell to cell, whatever the dunes on it do.
        for (int i = 0; i < p.Cells; i++) if (!p.IsSea(i) && p.region[i] == Biomes.Desert) { var c = p.Centre(i); double Mean(double x, double z) { double s = 0; for (int k = -2; k <= 2; k++) s += g.Generated(x, z + k * 12, out _, out _); return s / 5; } double e = Mean(c.x + 24, c.z) - Mean(c.x - 24, c.z), n = Mean(c.x, c.z + 24) - Mean(c.x, c.z - 24); steep += WorldPlan.Degrees(Math.Sqrt(e * e + n * n) / 48); was += p.Slope(i); }
        say(sand < 150 || field >= sand * .4 && steep <= sand * 13, $"sand lies in whole, gentle fields ({100 * field / Math.Max(1, sand)}% of {sand} cells inside one, {steep / Math.Max(1, sand):0.0} degrees on average where the plan has {was / Math.Max(1, sand):0.0})");

        var home = p.Centre(p.start); var picker = new PlantPicker(g, home.x, home.z, Plant.Usual); var rocks = new List<OutcropRock>(); var found = new List<Picked>(); int thirsty = 0, palms = 0;
        foreach (var (x, z) in chunks)
        {
            rocks.Clear(); found.Clear(); picker.Outcrops(x, z, rocks); var land = picker.Land(x, z); picker.Chunk(x, z, land, default, rocks, found);
            foreach (var f in found)
            {
                var s = land[Math.Min(15, (int)(f.v * 16)) * 16 + Math.Min(15, (int)(f.u * 16))]; if (f.kind != PlantKind.Broadleaf || s.biome != BiomeProfiles.Desert || s.blend > .05f || s.coast != Coast.None) continue;
                palms++; if (s.bank <= 0 && s.canopy < .1f) thirsty++;
            }
        }
        say(thirsty <= 2 + palms * .03, $"palms of the desert stand by water ({thirsty} of {palms} do not)");
    }
    static bool Near(WorldPlan p, int a, int b) { var x = p.Centre(a); var y = p.Centre(b); return p.Surface.Distance(x.x, x.z, y.x, y.z) < 240; }
}
