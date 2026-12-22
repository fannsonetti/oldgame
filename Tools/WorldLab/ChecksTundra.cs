using System; using Primal; using Primal.Planet; using Primal.WorldGen;

/// <summary>Tundra is open: no tree stands on permafrost, and small plants are found on it.</summary>
static class ChecksTundra
{
    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> check)
    {
        if (!p.Settings.Overworld) return;
        var home = p.Centre(p.start); var picker = new PlantPicker(g, home.x, home.z, p.Settings.vegetation); int chunks = 0, trees = 0, small = 0, around = p.Surface.Period / 64;
        for (int k = 0; k < p.Cells && chunks < 12; k++)
        {
            int i = (int)(k * 7919L % p.Cells); if (p.region[i] != Biomes.Tundra || p.cover[i] != (byte)Surface.Permafrost) continue;
            bool whole = true; for (int j = -4; j <= 4; j++) for (int n = -4; n <= 4; n++) { int c = p.Step(i, n, j); whole &= !p.IsSea(c) && p.region[c] == Biomes.Tundra && p.cover[c] == (byte)Surface.Permafrost; }
            var at = p.Centre(i); int cx = (int)(at.x / 64), cz = (int)(at.z / 64); if (!whole || p.Surface.Distance(at.x, at.z, home.x, home.z) < 220) continue;
            var found = new System.Collections.Generic.List<Picked>(); picker.Chunk(cx, cz, picker.Land(cx, cz), default, null, found); chunks++;
            foreach (var f in found) if (f.kind == PlantKind.Pine || f.kind == PlantKind.Broadleaf || f.kind == PlantKind.Tall || f.kind == PlantKind.Dead) trees++; else if (f.kind == PlantKind.Sedge || f.kind == PlantKind.Bush || f.kind == PlantKind.Berry || f.kind == PlantKind.Shrub) small++;
        }
        if (chunks == 0) return; check(trees == 0, $"tundra: {trees} trees on permafrost in {chunks} chunks"); check(small >= 20 * chunks, $"tundra: only {small} low plants in {chunks} chunks");
    }
}
