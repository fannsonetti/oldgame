using System; using System.Collections.Generic; using System.Linq; using Primal; using Primal.Planet; using Primal.WorldGen;

/// <summary>Biomes, shores, the arrival, and what the picker plants on them.</summary>
static class ChecksEcology
{
    static bool White(byte c) => c == (byte)Surface.Snow || c == (byte)Surface.Glacier || c == (byte)Surface.IceSheet;

    public static void Run(WorldPlan p, PlanetGround g, Action<bool, string> say)
    {
        int land = 0, wrong = 0, sand = 0, shore = 0, steep = 0; for (int i = 0; i < p.Cells; i++)
        {
            if (p.IsSea(i)) { if (p.region[i] != WorldPlan.SeaRegion) wrong++; continue; }
            land++; int b = BiomeProfiles.Of(p.region[i]); if (p.region[i] == Biomes.Sand || p.water[i] == WorldPlan.Dry && White(p.cover[i]) != (b == BiomeProfiles.Frozen)) wrong++;
            if (p.ShoreMetres(i) < 17) { shore++; if (p.coast[i] == (byte)Coast.Sand) { sand++; if (p.Slope(i) > 15) steep++; } }
        }
        say(wrong == 0, $"every cell has a biome, snow where it is white and no beaches ({wrong} cells do not)"); say(sand <= shore * .4 && steep <= sand * .05, $"sand is a minority of the shores, and gentle ({100 * sand / Math.Max(1, shore)}%, {steep} steep)");
        int small = 0; var seen = new bool[p.Cells]; var open = new Stack<int>(); for (int s = 0; s < p.Cells; s++)
        {
            if (seen[s] || p.IsSea(s)) continue; int own = BiomeProfiles.Of(p.region[s]), size = 0; bool coast = false; open.Push(s); seen[s] = true;
            while (open.Count > 0) { int i = open.Pop(); size++; for (int k = 0; k < 9; k++) { int j = p.Step(i, k % 3 - 1, k / 3 - 1); if (p.IsSea(j) || White(p.cover[j])) coast = true; else if (!seen[j] && BiomeProfiles.Of(p.region[j]) == own) { seen[j] = true; open.Push(j); } } }
            if (!coast && size < 6 && own != BiomeProfiles.Frozen) small += size;
        }
        say(small <= land * .004, $"biomes are regions, not specks ({small} cells in specks inland)");

        var home = p.Centre(p.start); int trees = 0; bool wet = false; for (int dz = -16; dz <= 16; dz++) for (int dx = -16; dx <= 16; dx++) { int j = p.Step(p.start, dx, dz); if (dx * dx + dz * dz <= 256 && p.canopy[j] > 120) trees++; if (dx * dx + dz * dz <= 156 && p.water[j] != WorldPlan.Dry) wet = true; }
        say(BiomeProfiles.Of(p.region[p.start]) == BiomeProfiles.Meadow && p.canopy[p.start] == 0 && !White(p.cover[p.start]), "players arrive on an open meadow"); say(wet, "fresh water lies within 200 m of the arrival"); say(trees >= 12, $"forest stands within 260 m of the arrival ({trees} cells)");

        // the picker: the arrival's surroundings, and chunks all over the planet
        var picker = new PlantPicker(g, home.x, home.z, Plant.Usual); int n = p.Surface.Period / 64; var near = new Dictionary<PlantKind, int>(); int far = 0, frozen = 0, drowned = 0, twice = 0, big = 0;
        List<Picked> Chunk(int x, int z, out Spot[] ground) { var rocks = new List<OutcropRock>(); picker.Outcrops(x, z, rocks); var found = new List<Picked>(); ground = picker.Land(x, z); picker.Chunk(x, z, ground, g.Habitats?.Landmark(x, z) ?? default, rocks, found); return found; }
        void Look(int x, int z, bool arrival)
        {
            var found = Chunk(x, z, out var ground); if (found.Select(f => f.slot).Distinct().Count() != found.Count || found.Any(f => f.slot > 506)) twice++;
            foreach (var f in found)
            {
                double px = (x + f.u) * 64, pz = (z + f.v) * 64, h = g.Generated(px, pz, out double water, out _), away = p.Surface.Distance(px, pz, home.x, home.z); bool find = f.kind == PlantKind.Rock || f.kind == PlantKind.Stick || f.kind == PlantKind.Flint || f.kind == PlantKind.Bone, marine = f.kind >= PlantKind.Kelp;
                if (arrival) { if (away < (f.kind <= PlantKind.Dead ? 110 : 62)) { var k = f.kind == PlantKind.Broadleaf ? PlantKind.Pine : f.kind; near[k] = near.TryGetValue(k, out int m) ? m + 1 : 1; } continue; }
                far++; if (!find && !marine && h > 0) { g.FrozenGround(px, pz, h, out float amount); var s = g.FrozenGround(px, pz, h, out _); if ((s == Surface.Snow || s == Surface.Glacier || s == Surface.IceSheet) && amount > .85f) frozen++; }
                bool wades = f.kind == PlantKind.Reed || f.kind == PlantKind.Cattail || f.kind == PlantKind.Sedge || f.kind == PlantKind.Lily || f.kind == PlantKind.Roots || f.kind == PlantKind.Dead || f.kind == PlantKind.Tall || f.kind == PlantKind.Broadleaf || find;
                if (marine ? h > -1 : !wades && (h < 0 || h < water)) drowned++; if (f.kind == PlantKind.Kelp && new[] { 3, 5, 8, 12 }[f.variant] * f.scale > -h) big++;
            }
        }
        int hx = (int)(home.x / 64), hz = (int)(home.z / 64); for (int z = -2; z <= 2; z++) for (int x = -2; x <= 2; x++) { int k = ((hx + x) % n + n) % n; if (hz + z >= 0 && hz + z < n / 2) Look(k, hz + z, true); }
        for (int k = 0; k < 160; k++) Look((int)(GenNoise.Hash(5, k, 0) % (uint)n), (int)(GenNoise.Hash(5, k, 1) % (uint)(n / 2)), false);
        say(twice == 0, $"every plant has its own number ({twice} chunks do not)"); say(frozen <= far * .001, $"nothing grows on lasting snow and ice ({frozen} of {far})"); say(drowned == 0 && big == 0, $"land plants stand dry and sea plants under water ({drowned}, and {big} kelps too tall)");
        // What older planets promise there: .13 sticks, .09 flint and as much again beside stones, .07 stones, .09 bushes with a share of thickets of which 3 in 10 bear berries, .08 trees per 100 m².
        int N(PlantKind k) => near.TryGetValue(k, out int m) ? m : 0;
        say(N(PlantKind.Stick) >= 14 && N(PlantKind.Flint) >= 13 && N(PlantKind.Rock) >= 7 && N(PlantKind.Bush) >= 14 && N(PlantKind.Berry) >= 9 && N(PlantKind.Pine) >= 25,
            $"the arrival has what a newcomer needs (sticks {N(PlantKind.Stick)}, flint {N(PlantKind.Flint)}, stones {N(PlantKind.Rock)}, bushes {N(PlantKind.Bush)}, berries {N(PlantKind.Berry)}, trees {N(PlantKind.Pine)})");
        var again = Chunk(hx, hz, out _); var twin = new PlantPicker(new PlanetGround(p), home.x, home.z, Plant.Usual); var other = new List<Picked>(); var stones = new List<OutcropRock>(); twin.Outcrops(hx, hz, stones); twin.Chunk(hx, hz, twin.Land(hx, hz), g.Habitats?.Landmark(hx, hz) ?? default, stones, other); say(again.SequenceEqual(other), "two machines plant the same");

        int uneven = 0; foreach (var (x, z) in new[] { (hx / 2, hz / 2), (0, 0), (3, n / 4 - 1) }) { var t = g.Build(x, z); for (int k = 0; k < t.Water.Length; k++) if (t.Control.Sum(c => c[k].r + c[k].g + c[k].b + c[k].a) != 255) uneven++; }
        say(uneven == 0, $"ground textures add up everywhere ({uneven} points do not)");
    }
}
