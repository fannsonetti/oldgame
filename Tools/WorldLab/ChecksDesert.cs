using System; using System.Collections.Generic; using Primal; using Primal.Planet; using Primal.WorldGen;

/// <summary>Deserts lie in the driest warm land, and nothing leafy stands in them away from water.</summary>
static class ChecksDesert
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        int dry = 0, green = 0; var chunks = new HashSet<(int, int)>();
        for (int i = 0; i < p.Cells; i++)
        {
            if (p.IsSea(i)) continue; int b = BiomeProfiles.Of(p.region[i]); if (b == BiomeProfiles.Desert && chunks.Count < 150) { var c = p.Centre(i); chunks.Add(((int)(c.x / 64), (int)(c.z / 64))); }
            if (p.temperature[i] < .58 * 255 || p.moisture[i] > .2 * 255 || p.Metres(i) > 150 || Near(p, p.start, i)) continue;
            dry++; if (b == BiomeProfiles.Meadow || b == BiomeProfiles.TemperateForest || b == BiomeProfiles.Rainforest || b == BiomeProfiles.Swamp) green++;
        }
        say(dry < 100 || green <= dry * .06, $"the driest warm land bears no meadow or wood ({green} of {dry} cells)");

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
