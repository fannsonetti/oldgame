using System; using System.Collections.Generic; using System.Linq; using Primal; using Primal.Planet; using Primal.WorldGen;

/// <summary>The rainforest is closed overhead, full underfoot and dark on the ground, and does not ask for more than the picker can draw.</summary>
static class ChecksRainforest
{
    /// <summary>Metres across the crown at scale 1 (environment_manifest.json); 0 for what gives no shade.</summary>
    static double Crown(Picked f) => f.kind == PlantKind.Tall ? (f.variant < 2 ? 4.1 : f.variant == 2 ? 6.5 : f.variant == 3 ? 7.8 : 8.4) : f.kind == PlantKind.Broadleaf ? (f.variant < 3 ? 5.2 : f.variant < 6 ? 3.5 : f.variant < 8 ? 5.7 : 4.8) : 0;

    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        // chunks that are nearly all forest, from the whole planet; a cold or dry one may have none
        var home = p.Centre(p.start); var picker = new PlantPicker(g, home.x, home.z, Plant.Usual); int chunks = 0, grand = 0, giants = 0, tried = 0, best = -1; double shade = 0, trees = 0, low = 0, inside = 0, all = 0, bright = 0, green = 0, most = 0; var part = new double[Biomes.Count];
        for (int k = 0; k < p.Cells && chunks < 24 && tried < 90; k++)
        {
            int i = (int)(k * 7919L % p.Cells); if (p.IsSea(i) || p.region[i] != Biomes.Rainforest || p.canopy[i] < 90) continue;
            var c = p.Centre(i); int x = (int)(c.x / 64), z = (int)(c.z / 64); if (p.Surface.Distance(c.x, c.z, home.x, home.z) < 250) continue;
            tried++; var land = picker.Land(x, z); if (land.Count(s => s.biome != BiomeProfiles.Rainforest || s.depth > 0) > 12) continue;
            double here = land.Average(s => (double)s.interior); all++; inside += here; if (here < .85) continue;
            var found = new List<Picked>(); picker.Chunk(x, z, land, g.Habitats?.Landmark(x, z) ?? default, null, found); chunks++; if (here > most) { most = here; best = i; }
            trees += found.Count(f => Crown(f) > 0); int big = found.Count(f => f.kind == PlantKind.Tall && f.variant > 2); giants += big; if (big > 0) grand++; low += found.Count(f => f.slot >= PlantPicker.Points); shade += found.Sum(f => Math.PI / 4 * Math.Pow(Crown(f) * f.scale, 2));
            for (int n = 0; n < 64; n++)
            {
                double px = x * 64 + n % 8 * 8 + 4, pz = z * 64 + n / 8 * 8 + 4, h = g.Generated(px, pz, out double water, out _); g.Ecology.Cover(px, pz, h, water, land[n / 8 * 2 * 16 + n % 8 * 2].steep, 0, part);
                double r = 0, v = 0; for (int l = 0; l < part.Length; l++) { r += part[l] * Biomes.All[l].color.r; v += part[l] * Biomes.All[l].color.g; } bright += (r + v) / 2; green += v - r;
            }
        }
        if (chunks < 4) { say(true, $"too little rainforest to judge ({chunks} chunks)"); return; }
        double area = chunks * 40.96; trees /= area; low /= area; shade /= area * 100; bright /= chunks * 64; green /= chunks * 64;
        string at = $"(inside {inside / all:0.00} of the biome's chunks, looks well at cell {best})";
        say(trees >= 1.3 && trees <= 2.4 && shade >= .8, $"rainforest closes overhead: {trees:0.00} trees per 100 m², crowns {shade:0.00} times the ground in {chunks} chunks {at}");
        say(grand <= chunks * .7, $"rainforest giants keep to their stands: in {grand} of {chunks} chunks, {(double)giants / Math.Max(1, grand):0.0} together");
        say(low >= 4.5, $"rainforest is full underfoot: {low:0.0} small things per 100 m²"); say(bright < .3 && green < .1, $"rainforest floor is litter, not lawn: brightness {bright:0.00}, greener than red by {green:0.00}");
    }
}
