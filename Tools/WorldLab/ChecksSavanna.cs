using System; using System.Collections.Generic; using System.Linq; using Primal; using Primal.Planet; using Primal.WorldGen;

/// <summary>Savanna: golden grass over nearly all of it, trees in groups, stones and wood within reach.</summary>
static class ChecksSavanna
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        var chunks = new List<(int x, int z)>(); for (int i = 0; i < p.Cells; i++) { var c = p.Centre(i); int x = (int)(c.x / 64), z = (int)(c.z / 64); if (p.region[i] == Biomes.Savanna && c.x % 64 < 16 && c.z % 64 < 16) chunks.Add((x, z)); }
        if (chunks.Count < 30) return; // too little to judge
        var home = p.Centre(p.start); var picker = new PlantPicker(g, home.x, home.z, Plant.Usual); var part = new double[Biomes.Count]; var paint = new double[Biomes.Count]; var steep = new int[4];
        var forms = new int[32]; int spots = 0, full = 0, thin = 0, hollow = 0, acacia = 0, baobab = 0, empty = 0, wood = 0, stone = 0, looked = 0, most = 0; double grass = 0, pairs = 0;
        for (int k = 0; k < Math.Min(120, chunks.Count); k++)
        {
            var (x, z) = chunks[(int)(GenNoise.Hash(9, k, 0) % (uint)chunks.Count)]; var land = picker.Land(x, z); int own = 0;
            foreach (var s in land)
            {
                if (s.paint != Biomes.Savanna || s.depth > 0 || s.metres < 2.5) continue; own++; spots++; if (s.bank < .3f) forms[(int)s.landform]++; steep[s.steep < 6 ? 0 : s.steep < 15 ? 1 : s.steep < 28 ? 2 : 3]++;
                float d = Math.Min(.27f, picker.Grass(s, out _, out _)); grass += d; if (d >= .2f) full++; else if (d < .08f) thin++; if (s.wetness > .4f && s.bank < .3f) hollow++;
                g.Ecology.Cover(s.x, s.z, s.metres, double.NaN, s.steep, 0, part); for (int b = 0; b < part.Length; b++) paint[b] += part[b];
            }
            if (own < land.Length * .9) continue; looked++; var rocks = new List<OutcropRock>(); picker.Outcrops(x, z, rocks); var found = new List<Picked>(); picker.Chunk(x, z, land, g.Habitats?.Landmark(x, z) ?? default, rocks, found);
            int trees = found.Count(f => f.kind == PlantKind.Acacia && f.variant < 3); acacia += trees; pairs += trees * (double)trees; if (trees == 0) empty++; most = Math.Max(most, found.Count); wood += found.Count(f => f.kind == PlantKind.Stick); stone += found.Count(f => f.kind == PlantKind.Rock || f.kind == PlantKind.Flint);
        }
        double n = Math.Max(1, spots), m = Math.Max(1, looked);
        Console.WriteLine($"   savanna: grass {grass / n:0.00}/m2, full on {100 * full / n:0}%, thin on {100 * thin / n:0}%; slope <6 {100 * steep[0] / n:0}% <15 {100 * steep[1] / n:0}% <28 {100 * steep[2] / n:0}%; damp hollows {100 * hollow / n:0}%; a chunk has {acacia / m:0.0} acacias (none in {100 * empty / m:0}%, spread {pairs / m / Math.Max(1, acacia / m * acacia / m):0.0}), sticks {wood / m:0.0}, stones {stone / m:0.0}, at most {most} things; land " + string.Join(", ", forms.Select((v, i) => (v, i)).Where(t => t.v > .01 * n).Select(t => $"{(Landform)t.i} {100 * t.v / n:0}%")) + "; ground "
            + string.Join(", ", paint.Select((v, i) => (v, i)).Where(t => t.v > .01 * n).OrderByDescending(t => t.v).Select(t => $"{Biomes.All[t.i].name} {100 * t.v / n:0}%")));
        say(spots == 0 || grass / n > .15 && paint[Biomes.Savanna] > .6 * n, "savanna is grass, not bare earth"); say(looked < 20 || wood > 0 && stone > 0 && acacia > 0, "savanna has wood, stones and trees");
    }
}
