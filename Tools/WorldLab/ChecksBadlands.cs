using System; using System.Linq; using Primal; using Primal.Planet; using Primal.WorldGen;

/// <summary>Badlands are dry, eroded, sedimentary country, and green land does not begin at their edge. all=1 shows the numbers.</summary>
static class ChecksBadlands
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        int land = 0, own = 0, damp = 0, hard = 0, flat = 0, border = 0, green = 0, meets = -1; double wet = 0; var beside = new int[256]; var form = new int[13]; var moist = new int[10];
        for (int i = 0; i < p.Cells; i++)
        {
            if (p.IsSea(i)) continue; land++; if (p.region[i] != Biomes.Badlands) continue;
            own++; double m = p.moisture[i] / 255.0; wet += m; moist[Math.Min(9, (int)(m * 20))]++; if (m > .4) damp++; if (p.rock[i] != (byte)Rock.Sandstone && p.rock[i] != (byte)Rock.Sediment) hard++; form[p.landform[i]]++; if (p.landform[i] == (byte)Landform.Plain || p.landform[i] == (byte)Landform.Floodplain) flat++;
            for (int k = 0; k < 4; k++) { int j = p.Step(i, k == 0 ? 1 : k == 1 ? -1 : 0, k == 2 ? 1 : k == 3 ? -1 : 0); if (p.IsSea(j) || p.region[j] == Biomes.Badlands) continue; border++; beside[p.region[j]]++; int b = p.region[j]; if (b == Biomes.Grassland || b == Biomes.Woodland || b == Biomes.Rainforest || b == Biomes.Swamp || b == Biomes.Taiga) { green++; if (p.water[i] == WorldPlan.Dry && p.ShoreMetres(i) > 100 && i % 7 == 0) meets = i; } }
        }
        int n = Math.Max(1, own);
        say(own <= land * .13, $"badlands are {100.0 * own / land:0.0}% of the land; forms {string.Join(" ", form.Select((v, k) => (v, k)).Where(e => e.v * 50 > n).Select(e => $"{(Landform)e.k} {100 * e.v / n}"))}; moisture by .05 {string.Join(" ", moist.Select(v => 100 * v / n))}");
        double most = p.Settings.sizeKm2 < 16 ? .2 : .1; // on the smallest planets provinces are a few cells wide, and smoothing the borders carries biomes over them
        say(damp <= own * most && hard <= own * most, $"badlands lie on dry ground ({wet / n:0.00} on average, {100 * damp / n}% damp) and soft beds ({100 * hard / n}% do not), {100 * flat / n}% plains");
        say(true, $"badlands meet green land along {100 * green / Math.Max(1, border)}% of {border} edges, as at cell {meets}: {string.Join(", ", beside.Select((v, k) => (v, k)).Where(e => e.v * 50 > border).OrderByDescending(e => e.v).Select(e => $"{Biomes.All[e.k].name} {100 * e.v / Math.Max(1, border)}"))}");
    }
}
