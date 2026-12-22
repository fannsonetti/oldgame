using System; using System.Collections.Generic; using System.Linq;
using Primal; using Primal.Planet; using Primal.WorldGen;

/// <summary>Meadows are broad open fields with full grass. What a newcomer needs at the arrival is checked in <see cref="ChecksEcology"/>.</summary>
static class ChecksMeadow
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        var home = p.Centre(p.start); var picker = new PlantPicker(g, home.x, home.z, p.Settings.vegetation); int around = p.Surface.Period / 64, rows = around / 2, chunks = 0, all = 0, open = 0, full = 0, tall = 0, bloom = 0, stony = 0, most = 0; double grass = 0; var count = new Dictionary<PlantKind, int>();
        for (int cz = 0; cz < rows; cz++) for (int cx = 0; cx < around && chunks < 100; cx++)
        {
            int i = p.Index(cx * 64 + 32, cz * 64 + 32); if (p.IsSea(i) || BiomeProfiles.Of(p.region[i]) != BiomeProfiles.Meadow) continue;
            var land = picker.Land(cx, cz); if (land.Count(s => s.biome == BiomeProfiles.Meadow) < 200) continue; chunks++;
            foreach (var s in land)
            {
                if (s.biome != BiomeProfiles.Meadow || s.depth > 0) continue; all++; if (s.open < .8f) continue;
                open++; float d = picker.Grass(s, out _, out _); grass += Math.Min(.27, d); if (d >= .25f) full++; if (s.broad > .57f) tall++; if (s.bloom > .5f) bloom++; if (s.stone > .6f) stony++;
            }
            var found = new List<Picked>(); picker.Chunk(cx, cz, land, default, null, found); most = Math.Max(most, found.Count); foreach (var f in found) count[f.kind] = count.TryGetValue(f.kind, out int n) ? n + 1 : 1;
        }
        int ground = 0, own = 0, hill = 0; for (int i = 0; i < p.Cells; i++) { if (p.IsSea(i)) continue; ground++; if (p.region[i] != Biomes.Grassland) continue; own++; if (p.Slope(i) > 20) hill++; }
        say(own < 400 || own < .2 * ground && hill < .14 * own, $"meadow is gentle country and not what is left over ({100.0 * own / ground:0.0}% of the land, {100.0 * hill / Math.Max(1, own):0.0}% of it steeper than 20 degrees)");
        if (chunks < 8) return; // extreme climates leave hardly more than the arrival
        string S(int n) => $"{100.0 * n / open:0}%"; string H(PlantKind k) => $"{(count.TryGetValue(k, out int n) ? n : 0) / (chunks * .4096):0}";
        string seen = $"{chunks} chunks, open {100.0 * open / all:0}%, {grass / open:0.000} tufts per m², full {S(full)}, tall {S(tall)}, flowers {S(bloom)}, stony {S(stony)}; per hectare flowers {H(PlantKind.Flower)}, tall grass {H(PlantKind.TallGrass)}, stones {H(PlantKind.Rock)}, bushes {H(PlantKind.Bush)}, broadleaves {H(PlantKind.Broadleaf)}; at most {most} things a chunk";
        if (p.Settings.vegetation == Plant.Usual) say(grass / open > .15, "open meadow is full of grass: " + seen);
        say(open > .45 * all, "most of a meadow is open field: " + seen);
    }
}
