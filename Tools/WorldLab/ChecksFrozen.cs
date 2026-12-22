using System; using System.Collections.Generic; using Primal.Planet; using Primal.WorldGen;

/// <summary>The frozen waste: stones and flint lie on it, and deep in the snow nothing else but bones.</summary>
static class ChecksFrozen
{
    /// <summary>Snow on all sides: the picker reads its table up to a few metres away, so the very edge is ragged.</summary>
    static bool Deep(PlanetGround g, double x, double z)
    {
        for (int k = 0; k < 9; k++) { double a = x + 5 * (k % 3 - 1), b = z + 5 * (k / 3 - 1); var ice = g.FrozenGround(a, b, g.Generated(a, b, out _, out _), out float amount); if (ice != Surface.Snow && ice != Surface.Glacier && ice != Surface.IceSheet || amount < .97f) return false; }
        return true;
    }

    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        var home = p.Centre(p.start); var picker = new PlantPicker(g, home.x, home.z, Plant.Usual); var seen = new HashSet<(int, int)>(); int stones = 0, flint = 0, deadwood = 0, alive = 0, all = 0; double white = 0;
        // Shores are left out: driftwood lies there.
        for (int k = 0; k < p.Cells && seen.Count < 80; k++)
        {
            int i = (int)(k * 7919L % p.Cells); if (BiomeProfiles.Of(p.region[i]) != BiomeProfiles.Frozen || p.IsSea(i)) continue; var c = p.Centre(i); int x = (int)(c.x / 64), z = (int)(c.z / 64); if (!seen.Add((x, z))) continue;
            var land = picker.Land(x, z); foreach (var s in land) if (s.biome == BiomeProfiles.Frozen) white += .0016; // hectares
            var rocks = new List<OutcropRock>(); picker.Outcrops(x, z, rocks); var found = new List<Picked>(); picker.Chunk(x, z, land, g.Habitats?.Landmark(x, z) ?? default, rocks, found);
            foreach (var f in found)
            {
                double px = (x + f.u) * 64, pz = (z + f.v) * 64, h = g.Generated(px, pz, out double water, out _); if (h < 0 || h < water || p.coast[p.Index(px, pz)] != (byte)Coast.None) continue; var ice = g.FrozenGround(px, pz, h, out float amount);
                if (amount < .5f || ice != Surface.Snow && ice != Surface.Glacier && ice != Surface.IceSheet) continue; all++;
                if (f.kind == PlantKind.Rock) stones++; else if (f.kind == PlantKind.Flint) flint++; else if (f.kind == PlantKind.Stick || f.kind == PlantKind.Dead) { deadwood++; if (Deep(g, px, pz)) alive++; } else if (f.kind != PlantKind.Bone && Deep(g, px, pz)) alive++;
            }
        }
        if (white < 4) return; // a warm planet
        say(stones > 3 * white && flint > .8 * white, $"stones and flint lie on the snow ({stones / white:0.0} and {flint / white:0.0} a hectare, deadwood {deadwood / white:0.0})"); say(alive == 0, $"nothing grows deep in the snow ({alive} of {all})");
    }
}
